using System.Globalization;
using SupplierPack.Api;
using SupplierPack.Application.Building;
using SupplierPack.Application.Ports;
using SupplierPack.Documents;
using SupplierPack.Images;
using SupplierPack.Sources.Abstractions;
using SupplierPack.Sources.Telegram;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<TelegramOptions>(builder.Configuration.GetSection(TelegramOptions.SectionName));
builder.Services.Configure<ImageReaderOptions>(builder.Configuration.GetSection(ImageReaderOptions.SectionName));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<TelegramOptions>>().Value;
    return new TelegramPublicPreviewSource(new HttpClient(), options);
});
builder.Services.AddSingleton<IChannelSource>(sp => sp.GetRequiredService<TelegramPublicPreviewSource>());
builder.Services.AddSingleton<IImageFetcher>(_ => new HttpImageFetcher(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }));
builder.Services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<ImageReaderOptions>>().Value;
    return options;
});
builder.Services.AddSingleton<TesseractOcr>();
builder.Services.AddSingleton<CornerStampDetector>();
builder.Services.AddSingleton<IProductImageReader, TesseractProductImageReader>();
builder.Services.AddSingleton<IPackWriter, PackWriter>();
builder.Services.AddSingleton<BuildSupplierPackHandler>();
builder.Services.AddSingleton<PackStore>();

var app = builder.Build();

if (args.Contains("--channel", StringComparer.Ordinal))
{
    return await CommandLine.RunAsync(app.Services, args).ConfigureAwait(false);
}

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));

app.MapPost("/api/packs", async (
    BuildPackRequestModel request,
    BuildSupplierPackHandler handler,
    PackStore store,
    CancellationToken cancellationToken) =>
{
    if (!SupplierPack.Domain.Channels.ChannelHandle.TryCreate(request.Channel, out var handle, out var reason))
    {
        return Results.BadRequest(new { error = reason });
    }

    var now = DateTimeOffset.UtcNow;
    var window = SupplierPack.Domain.Posts.ChannelPostWindow.LastDays(now, request.Days ?? 365, request.MaxPosts ?? 20000);
    var built = await handler.HandleAsync(new BuildPackRequest(handle, window, ReadPictures: request.ReadPictures ?? true), null, cancellationToken).ConfigureAwait(false);
    var id = store.Save(built);
    return Results.Ok(store.Summary(id, built));
}).WithName("CreatePack");

app.MapGet("/api/packs/{id}/pack.docx", (string id, PackStore store) => store.File(id, PackFormat.Docx));
app.MapGet("/api/packs/{id}/pack.pdf", (string id, PackStore store) => store.File(id, PackFormat.Pdf));

app.Run();
return 0;

internal sealed record BuildPackRequestModel(string? Channel, int? Days, int? MaxPosts, bool? ReadPictures);

internal static class CommandLine
{
    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        string? channel = null;
        string? output = null;
        var days = 365;
        var maxPosts = 20000;
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--channel")
            {
                channel = args[i + 1];
            }
            else if (args[i] == "--out")
            {
                output = args[i + 1];
            }
            else if (args[i] == "--days" && int.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var parsedDays))
            {
                days = parsedDays;
            }
            else if (args[i] == "--max-posts" && int.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var parsedMax))
            {
                maxPosts = parsedMax;
            }
        }

        if (channel is null || output is null)
        {
            Console.Error.WriteLine("usage: --channel <handle> --out <directory>");
            return 2;
        }

        if (!SupplierPack.Domain.Channels.ChannelHandle.TryCreate(channel, out var handle, out var reason))
        {
            Console.Error.WriteLine(reason);
            return 2;
        }

        var handler = services.GetRequiredService<BuildSupplierPackHandler>();
        var writer = services.GetRequiredService<IPackWriter>();
        var now = DateTimeOffset.UtcNow;
        var request = new BuildPackRequest(handle, SupplierPack.Domain.Posts.ChannelPostWindow.LastDays(now, days, maxPosts), ReadPictures: true);
        var progress = new Progress<PackProgress>(update => Console.Error.WriteLine($"[{update.Stage}] {update.Message} {update.Done}/{update.Total}"));

        var built = await handler.HandleAsync(request, progress, CancellationToken.None).ConfigureAwait(false);
        Directory.CreateDirectory(output);

        var docx = await writer.WriteAsync(built.Document, built.Pictures, PackFormat.Docx, CancellationToken.None).ConfigureAwait(false);
        var pdf = await writer.WriteAsync(built.Document, built.Pictures, PackFormat.Pdf, CancellationToken.None).ConfigureAwait(false);
        await File.WriteAllBytesAsync(Path.Combine(output, "pack.docx"), docx).ConfigureAwait(false);
        await File.WriteAllBytesAsync(Path.Combine(output, "pack.pdf"), pdf).ConfigureAwait(false);

        var stats = built.Document.Stats;
        var needsReview = built.Document.Products.Count(product => product.Status == SupplierPack.Domain.Catalogue.DataStatus.NeedsReview);
        var imageOnly = built.Document.Products.Count(product => product.Status == SupplierPack.Domain.Catalogue.DataStatus.ImageOnly);
        var readFromImage = built.Document.Products.Count(product => product.Status == SupplierPack.Domain.Catalogue.DataStatus.ImageRead);
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"supplier={built.Document.Supplier.Title} products={stats.Products} posts={stats.PostsRead} duplicates={stats.DuplicatesCollapsed} pictures={stats.PicturesRead} failed={stats.PictureReadFailures} needs_review={needsReview} image_only={imageOnly} read_from_image={readFromImage}"));
        return 0;
    }
}
