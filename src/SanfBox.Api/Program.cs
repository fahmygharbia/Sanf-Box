using Microsoft.Extensions.FileProviders;
using SanfBox.Api;
using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Documents;
using SanfBox.Infrastructure.Images;
using SanfBox.Infrastructure.Telegram;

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
builder.Services.AddSingleton<BuildSanfBoxHandler>();
builder.Services.AddSingleton<PackStore>();

var app = builder.Build();

// The screen lives at the repository root in frontend/, and the API serves it in development so
// there is one command to run: dotnet run --project src/SanfBox.Api, then open the printed URL.
// The built screen wins when it exists (npm run build in frontend/), otherwise the source folder is
// served so a quick look at the markup still works without a build.
var repositoryRoot = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", ".."));
var builtFrontend = Path.Combine(repositoryRoot, "frontend", "dist", "web", "browser");
var sourceFrontend = Path.Combine(repositoryRoot, "frontend");
var frontendRoot = Directory.Exists(builtFrontend) ? builtFrontend : sourceFrontend;
if (Directory.Exists(frontendRoot))
{
    var files = new PhysicalFileProvider(frontendRoot);
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
}

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));

app.MapPost("/api/packs", async (
    BuildPackRequestModel request,
    BuildSanfBoxHandler handler,
    PackStore store,
    CancellationToken cancellationToken) =>
{
    if (!SanfBox.Domain.Channels.ChannelHandle.TryCreate(request.Channel, out var handle, out var reason))
    {
        return Results.BadRequest(new { error = reason });
    }

    var now = DateTimeOffset.UtcNow;
    var window = SanfBox.Domain.Posts.ChannelPostWindow.LastDays(now, request.Days ?? 365, request.MaxPosts ?? 20000);
    var built = await handler.HandleAsync(new BuildPackRequest(handle, window, ReadPictures: request.ReadPictures ?? true), null, cancellationToken).ConfigureAwait(false);
    var id = store.Save(built);
    return Results.Ok(store.Summary(id, built));
}).WithName("CreatePack");

app.MapGet("/api/packs/{id}/pack.docx", (string id, PackStore store) => store.File(id, PackFormat.Docx));
app.MapGet("/api/packs/{id}/pack.pdf", (string id, PackStore store) => store.File(id, PackFormat.Pdf));

app.Run();
return 0;

internal sealed record BuildPackRequestModel(string? Channel, int? Days, int? MaxPosts, bool? ReadPictures);
