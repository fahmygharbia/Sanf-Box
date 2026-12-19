using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Documents;
using SanfBox.Infrastructure.Images;
using SanfBox.Infrastructure.Sources;
using SanfBox.Infrastructure.Telegram;
using SanfBox.Infrastructure.Vision;

// The command line host: a channel handle goes in, a pack comes out. Everything it needs is wired here
// and nowhere else, so the API host can stay purely HTTP.

string? channel = null;
string? store = null;
string? output = null;
string? dumpPosts = null;
var checkSecrets = false;
string? benchmarkDirectory = null;
var benchmarkWithVision = false;
var checkVision = false;
string? visionLive = null;
string? heldOutDirectory = null;
var useVision = false;
var days = 30;

// The same fallback the API uses. A cap below what the period holds silently truncates the read, which is
// how a period that holds hundreds of posts came back with a round number of them.
var maxPosts = SanfBox.Domain.Posts.ChannelPostWindow.DefaultMaxPosts;
var readPictures = true;

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--channel" when i + 1 < args.Length:
            channel = args[++i];
            break;
        case "--store" when i + 1 < args.Length:
            store = args[++i];
            break;
        case "--out" when i + 1 < args.Length:
            output = args[++i];
            break;
        case "--days" when i + 1 < args.Length && int.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var parsedDays):
            days = parsedDays;
            i++;
            break;
        case "--max-posts" when i + 1 < args.Length && int.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var parsedMax):
            maxPosts = parsedMax;
            i++;
            break;
        case "--dump-posts" when i + 1 < args.Length:
            dumpPosts = args[++i];
            break;
        case "--no-pictures":
            readPictures = false;
            break;
        case "--vision":
            useVision = true;
            break;
        case "--ocr-bench" when i + 1 < args.Length:
            benchmarkDirectory = args[++i];
            break;
        case "--ocr-bench-vision":
            benchmarkWithVision = true;
            break;
        case "--held-out" when i + 1 < args.Length:
            heldOutDirectory = args[++i];
            break;
        case "--vision-check":
            checkVision = true;
            break;
        case "--vision-live" when i + 1 < args.Length:
            visionLive = args[++i];
            checkVision = true;
            break;
        case "--check-secrets":
            checkSecrets = true;
            break;
        case "--help" or "-h":
            Console.WriteLine(Usage);
            return 0;
    }
}

if (!checkSecrets && !checkVision && heldOutDirectory is null && benchmarkDirectory is null && (output is null || (channel is null && store is null)))
{
    Console.Error.WriteLine(Usage);
    return 2;
}

// One entry point, two kinds of input: a Telegram handle or a shop's link. Which adapter reads a shop
// is decided later, by the orchestrator, from what the shop answers.
SanfBox.Domain.Channels.ChannelHandle handle = default;
SanfBox.Domain.Sources.StoreAddress address = null!;
if (benchmarkDirectory is not null)
{
    // The benchmark reads a local directory: no channel, no shop and no output path to validate.
}
else if (checkVision || heldOutDirectory is not null)
{
    // The vision check and the held-out run read a local path only: no channel, no shop, no output directory.
}
else if (checkSecrets)
{
    // Nothing else to validate: the status check reads configuration only.
}
else if (store is not null)
{
    if (!SanfBox.Domain.Sources.StoreAddress.TryCreate(store, out address, out var storeReason))
    {
        Console.Error.WriteLine(storeReason);
        return 2;
    }
}
else if (!SanfBox.Domain.Channels.ChannelHandle.TryCreate(channel, out handle, out var reason))
{
    Console.Error.WriteLine(reason);
    return 2;
}

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();

if (checkSecrets)
{
    // Names and set/not-set only: a value is never printed.
    var statuses = SanfBox.Infrastructure.Configuration.SecretStatusReader.Read(configuration);
    Console.WriteLine(SanfBox.Infrastructure.Configuration.SecretStatusReader.Report(statuses));
    return SanfBox.Infrastructure.Configuration.SecretStatusReader.Missing(statuses).Count == 0 ? 0 : 1;
}

// A pack needs no secrets, so a missing one is a warning with the reason, not a failure. The status
// check above is the command that fails, because asking about secrets is a request to be told.
var startupSecrets = SanfBox.Infrastructure.Configuration.SecretStatusReader.Read(configuration);
if (SanfBox.Infrastructure.Configuration.SecretStatusReader.Missing(startupSecrets).Count > 0)
{
    Console.Error.WriteLine("warning: " + SanfBox.Infrastructure.Configuration.SecretStatusReader.Report(startupSecrets).Split('\n')[^1]);
}

var services = new ServiceCollection();
services.Configure<TelegramOptions>(configuration.GetSection(TelegramOptions.SectionName));
services.Configure<ImageReaderOptions>(configuration.GetSection(ImageReaderOptions.SectionName));
services.AddSingleton(TimeProvider.System);
services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<TelegramOptions>>().Value;
    return new TelegramPublicPreviewSource(new HttpClient(), options);
});
services.AddSingleton<IChannelSource>(sp => sp.GetRequiredService<TelegramPublicPreviewSource>());
services.AddSingleton<IImageFetcher>(_ => new HttpImageFetcher(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }));
services.AddSingleton(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<ImageReaderOptions>>().Value);
services.AddSingleton<TesseractOcr>();
services.AddSingleton<CornerStampDetector>();
services.AddSingleton<IProductImageReader, TesseractProductImageReader>();
services.AddSingleton<IPackWriter, PackWriter>();
services.AddSingleton<IPicturePreparer, SanfBox.Infrastructure.Images.SkiaPicturePreparer>();
services.AddSingleton<BuildSanfBoxHandler>();
services.AddSingleton<IStoreHttp, SanfBox.Infrastructure.Sources.StoreHttp>();
services.AddSingleton<IStoreProbe, SanfBox.Infrastructure.Sources.StoreProbe>();
services.AddSingleton<IStoreSource, SanfBox.Infrastructure.Sources.Shopify.ShopifyStoreSource>();
services.AddSingleton<IStoreSource, SanfBox.Infrastructure.Sources.WooCommerce.WooCommerceStoreSource>();
services.AddSingleton<IStoreSource, SanfBox.Infrastructure.Sources.Zid.ZidStoreSource>();
services.AddSingleton<IStoreSource, SanfBox.Infrastructure.Sources.EasyOrders.EasyOrdersStoreSource>();
services.AddSingleton<IStoreSource, SanfBox.Infrastructure.Sources.Custom.CustomStoreSource>();
services.AddSingleton<SanfBox.Application.Sources.StoreSourceOrchestrator>();
services.AddSingleton<BuildStorePackHandler>();
services.Configure<VisionOptions>(configuration.GetSection(VisionOptions.SectionName));
services.AddSingleton(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<VisionOptions>>().Value);
services.AddSingleton<IProductVisionReader>(sp =>
{
    var options = sp.GetRequiredService<VisionOptions>();
    return new VisionReaderChain(
        [
            new GeminiVisionReader(sp.GetRequiredService<IStoreHttp>(), options),
            new CloudflareVisionReader(sp.GetRequiredService<IStoreHttp>(), options),
        ],
        order: options.Order,
        disabled: options.Disabled,
        budget: sp.GetService<SanfBox.Application.Building.ProviderBudget>());
});
// The CLI has no database of its own, so its budget is per run: the counters start at zero and the record is in memory.
// The API, which is what spends across restarts, persists both.
services.AddSingleton<SanfBox.Application.Building.ProviderBudget>(sp =>
{
    var vision = sp.GetRequiredService<VisionOptions>();
    return new SanfBox.Application.Building.ProviderBudget(
        new SanfBox.Application.Building.ProviderLimits(vision.MaxCallsPerDay, vision.MaxConcurrentCalls),
        sp.GetRequiredService<TimeProvider>());
});
services.AddSingleton<VisionPackBuilder>();

using var provider = services.BuildServiceProvider();

if (heldOutDirectory is not null)
{
    // The set is local and the reader is the same one a build uses; nothing here reaches the network.
    return await SanfBox.Cli.HeldOutCommand
        .RunAsync(heldOutDirectory, provider.GetRequiredService<IProductImageReader>(), Console.Out, CancellationToken.None)
        .ConfigureAwait(false);
}

if (checkVision)
{
    // The chain is resolved from the same configuration a build uses, so what this prints is what a build would do.
    return await SanfBox.Cli.VisionCheckCommand
        .RunAsync(
            provider.GetRequiredService<VisionOptions>(),
            provider.GetRequiredService<IProductVisionReader>(),
            Console.Out,
            visionLive,
            CancellationToken.None)
        .ConfigureAwait(false);
}

if (benchmarkDirectory is not null)
{
    // The vision reader is resolved only when the flag asked for it: a benchmark run without the flag touches no key
    // and no network.
    var benchVision = benchmarkWithVision ? provider.GetRequiredService<IProductVisionReader>() : null;
    return await SanfBox.Cli.OcrBenchCommand
        .RunAsync(benchmarkDirectory, provider.GetRequiredService<IProductImageReader>(), Console.Out, CancellationToken.None, benchVision)
        .ConfigureAwait(false);
}

var writer = provider.GetRequiredService<IPackWriter>();

var now = DateTimeOffset.UtcNow;
var progress = new Progress<PackProgress>(update => Console.Error.WriteLine($"[{update.Stage}] {update.Message} {update.Done}/{update.Total}"));

BuildPackResult built;
if (store is not null)
{
    var storeHandler = provider.GetRequiredService<BuildStorePackHandler>();
    built = await storeHandler
        .HandleAsync(new StorePackRequest(address, ReadPictures: readPictures), progress, CancellationToken.None)
        .ConfigureAwait(false);
}
else
{
    var channelHandler = provider.GetRequiredService<BuildSanfBoxHandler>();
    var request = new BuildPackRequest(handle, SanfBox.Domain.Posts.ChannelPostWindow.LastDays(now, days, maxPosts), ReadPictures: readPictures) { Mode = useVision ? SanfBox.Domain.Catalogue.PackMode.Vision : SanfBox.Domain.Catalogue.PackMode.Ocr };
    built = await channelHandler.HandleAsync(request, progress, CancellationToken.None).ConfigureAwait(false);
}
// Past the guard above, a build always has somewhere to write.
var target = output ?? throw new InvalidOperationException("no output directory was given");
Directory.CreateDirectory(target);

// A writer failure is reported as a sentence with the stage that failed, not as an unhandled crash that
// throws away the whole read: the same rule the API follows.
byte[] docx;
byte[] pdf;
try
{
    docx = await writer.WriteAsync(built.Document, built.Pictures, PackFormat.Docx, CancellationToken.None).ConfigureAwait(false);
    pdf = await writer.WriteAsync(built.Document, built.Pictures, PackFormat.Pdf, CancellationToken.None).ConfigureAwait(false);
}
catch (Exception error) when (error is not OperationCanceledException)
{
    Console.Error.WriteLine("البناء وقف في مرحلة كتابة الملفات: " + error.GetType().Name + " — " + error.Message);
    return 3;
}

await File.WriteAllBytesAsync(Path.Combine(target, "pack.docx"), docx).ConfigureAwait(false);
await File.WriteAllBytesAsync(Path.Combine(target, "pack.pdf"), pdf).ConfigureAwait(false);

var stats = built.Document.Stats;
var needsReview = built.Document.Products.Count(product => product.Status == SanfBox.Domain.Catalogue.DataStatus.NeedsReview);
var imageOnly = built.Document.Products.Count(product => product.Status == SanfBox.Domain.Catalogue.DataStatus.ImageOnly);
var readFromImage = built.Document.Products.Count(product => product.Status == SanfBox.Domain.Catalogue.DataStatus.ImageRead);
var rejectedPrice = built.Document.Products.Count(product => product.NameRejection == SanfBox.Domain.Extraction.ProductNameVerdict.PriceLine);
var rejectedAnnouncement = built.Document.Products.Count(product => product.NameRejection == SanfBox.Domain.Extraction.ProductNameVerdict.Announcement);
var rejectedBroken = built.Document.Products.Count(product => product.NameRejection == SanfBox.Domain.Extraction.ProductNameVerdict.BrokenCharacters);

if (dumpPosts is not null)
{
    // Every post as it arrived, one line each: what the channel actually published, before any rule
    // touches it. This is how a channel's shape gets diagnosed instead of assumed.
    var rows = built.Posts
        .Select(post => string.Join(
            '\t',
            post.Id.ToString(CultureInfo.InvariantCulture),
            post.PublishedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            post.Photos.Count.ToString(CultureInfo.InvariantCulture),
            post.HasText ? "text" : "no-text",
            (post.Text ?? string.Empty).Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", " ⏎ ", StringComparison.Ordinal)));
    await File.WriteAllLinesAsync(dumpPosts, rows).ConfigureAwait(false);
}

if (Environment.GetEnvironmentVariable("SANF_DUMP_NAMES") is not null)
{
    var lines = built.Document.Products.Select(product => string.Create(
        CultureInfo.InvariantCulture,
        $"{product.Position}\t{product.Status}\t{product.NameRejection?.ToString() ?? "-"}\t{product.Name ?? "—"}\t{(product.NameRejection is null ? string.Empty : "TEXT: " + product.Post.Text?.Replace("\n", " / ", StringComparison.Ordinal))}"));
    await File.WriteAllLinesAsync(Path.Combine(target, "names-review.txt"), lines).ConfigureAwait(false);
}

// Named and priced are the two numbers the table is judged by, so the tool reports them itself instead of
// leaving them to be counted by hand from a file.
var named = built.Document.Products.Count(product => !string.IsNullOrWhiteSpace(product.Name));
var priced = built.Document.Products.Count(product => product.UnitPrice is not null || product.CartonPrice is not null);
Console.WriteLine(string.Create(
    CultureInfo.InvariantCulture,
    $"supplier={built.Document.Supplier.Title} products={stats.Products} posts={stats.PostsRead} named={named} priced={priced} duplicates={stats.DuplicatesCollapsed} pictures={stats.PicturesRead} failed={stats.PictureReadFailures} needs_review={needsReview} image_only={imageOnly} read_from_image={readFromImage} rejected_price={rejectedPrice} rejected_announcement={rejectedAnnouncement} rejected_broken={rejectedBroken}"));
return 0;

static partial class Program
{
    public const string Usage = "usage: sanfbox (--channel <handle> | --store <https://shop>) --out <directory> [--days 365] [--max-posts 20000] [--no-pictures] [--vision] [--dump-posts <file>]\n       sanfbox --check-secrets\n       sanfbox --vision-check [--vision-live <image>]\n       sanfbox --held-out <dir>";
}
