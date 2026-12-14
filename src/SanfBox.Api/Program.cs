using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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
builder.Services.AddSingleton<IPicturePreparer, SkiaPicturePreparer>();
builder.Services.AddSingleton<BuildSanfBoxHandler>();
builder.Services.AddSingleton<IStoreHttp, SanfBox.Infrastructure.Sources.StoreHttp>();
builder.Services.AddSingleton<IStoreProbe, SanfBox.Infrastructure.Sources.StoreProbe>();
builder.Services.AddSingleton<IStoreSource, SanfBox.Infrastructure.Sources.Shopify.ShopifyStoreSource>();
builder.Services.AddSingleton<IStoreSource, SanfBox.Infrastructure.Sources.WooCommerce.WooCommerceStoreSource>();
builder.Services.AddSingleton<IStoreSource, SanfBox.Infrastructure.Sources.Zid.ZidStoreSource>();
builder.Services.AddSingleton<IStoreSource, SanfBox.Infrastructure.Sources.EasyOrders.EasyOrdersStoreSource>();
builder.Services.AddSingleton<IStoreSource, SanfBox.Infrastructure.Sources.Custom.CustomStoreSource>();
builder.Services.AddSingleton<SanfBox.Application.Sources.StoreSourceOrchestrator>();
builder.Services.AddSingleton<BuildStorePackHandler>();
builder.Services.AddSingleton<PackStore>();

// Provider credentials live in the tool's own database. When no database is configured the endpoints
// say so plainly instead of throwing; nothing else in the API needs them.
var connectionString = builder.Configuration.GetConnectionString("SanfBox")
    ?? Environment.GetEnvironmentVariable("SANF_DB_CONNECTION");
var masterKey = builder.Configuration["Security:MasterKey"];
if (!string.IsNullOrWhiteSpace(connectionString) && !string.IsNullOrWhiteSpace(masterKey))
{
    builder.Services.AddDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>(options =>
        options.UseSqlServer(connectionString));
    builder.Services.AddSingleton(SanfBox.Infrastructure.Security.CredentialCipher.FromBase64(masterKey));
    builder.Services.AddSingleton<IProviderCredentialStore>(sp => new SanfBox.Infrastructure.Persistence.EfProviderCredentialStore(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
        sp.GetRequiredService<SanfBox.Infrastructure.Security.CredentialCipher>(),
        sp.GetRequiredService<TimeProvider>()));
}

var app = builder.Build();

// The screen and the packs run without secrets; persistence and provider credentials do not, so the
// API says what is missing once at startup instead of throwing on the first request that needs it.
var secretStatuses = SanfBox.Infrastructure.Configuration.SecretStatusReader.Read(app.Configuration);
if (SanfBox.Infrastructure.Configuration.SecretStatusReader.Missing(secretStatuses).Count > 0)
{
    app.Logger.LogWarning(
        "Configuration is incomplete. {Report}",
        SanfBox.Infrastructure.Configuration.SecretStatusReader.Report(secretStatuses));
}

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
    BuildSanfBoxHandler channelHandler,
    BuildStorePackHandler storeHandler,
    PackStore store,
    CancellationToken cancellationToken) =>
{
    // One endpoint for both kinds of input: a shop's link goes to the store handler, which routes it
    // to the right platform adapter; anything else is read as a Telegram channel.
    if (!string.IsNullOrWhiteSpace(request.Store))
    {
        if (!SanfBox.Domain.Sources.StoreAddress.TryCreate(request.Store, out var address, out var storeReason))
        {
            return Results.BadRequest(new { error = storeReason });
        }

        try
        {
            var fromStore = await storeHandler
                .HandleAsync(new StorePackRequest(address, ReadPictures: request.ReadPictures ?? true), null, cancellationToken)
                .ConfigureAwait(false);
            var storeId = store.Save(fromStore);
            return Results.Ok(store.Summary(storeId, fromStore));
        }
        catch (StoreSourceException error)
        {
            return Results.BadRequest(new { error = error.Message });
        }
    }

    if (!SanfBox.Domain.Channels.ChannelHandle.TryCreate(request.Channel, out var handle, out var reason))
    {
        return Results.BadRequest(new { error = reason });
    }

    var now = DateTimeOffset.UtcNow;
    var window = SanfBox.Domain.Posts.ChannelPostWindow.LastDays(now, request.Days ?? 365, request.MaxPosts ?? 20000);
    var built = await channelHandler.HandleAsync(new BuildPackRequest(handle, window, ReadPictures: request.ReadPictures ?? true), null, cancellationToken).ConfigureAwait(false);
    var id = store.Save(built);
    return Results.Ok(store.Summary(id, built));
}).WithName("CreatePack");

// The admin screen's Providers section. A stored credential is shown as its masked tail and never as
// the value: the API has no route that returns a secret, by design.
app.MapGet("/api/providers", async ([FromServices] IProviderCredentialStore? credentials, CancellationToken cancellationToken) =>
{
    if (credentials is null)
    {
        return Results.Json(new { error = "No database is configured, so provider credentials cannot be stored yet. Set ConnectionStrings:SanfBox and Security:MasterKey, then run sanfbox --check-secrets." }, statusCode: 503);
    }

    var stored = await credentials.ListAsync(cancellationToken).ConfigureAwait(false);
    return Results.Ok(stored.Select(state => new { provider = state.Provider, maskedTail = state.MaskedTail, updatedAt = state.UpdatedAt }));
});

app.MapPut("/api/providers/{provider}", async (
    string provider,
    ProviderSecretModel body,
    [FromServices] IProviderCredentialStore? credentials,
    CancellationToken cancellationToken) =>
{
    if (credentials is null)
    {
        return Results.Json(new { error = "No database is configured, so provider credentials cannot be stored yet. Set ConnectionStrings:SanfBox and Security:MasterKey, then run sanfbox --check-secrets." }, statusCode: 503);
    }

    if (!SanfBox.Application.Configuration.SecretCatalog.ProviderNames.Contains(provider, StringComparer.OrdinalIgnoreCase))
    {
        return Results.BadRequest(new { error = "Unknown provider." });
    }

    if (string.IsNullOrWhiteSpace(body.Secret) || body.Secret.Length < 8)
    {
        return Results.BadRequest(new { error = "That does not look like a key." });
    }

    await credentials.SaveAsync(provider, body.Secret.Trim(), cancellationToken).ConfigureAwait(false);
    var saved = await credentials.ListAsync(cancellationToken).ConfigureAwait(false);
    var row = saved.First(state => state.Provider == provider.ToLowerInvariant());
    return Results.Ok(new { provider = row.Provider, maskedTail = row.MaskedTail, updatedAt = row.UpdatedAt });
});

app.MapGet("/api/packs/{id}/pack.docx", (string id, PackStore store) => store.File(id, PackFormat.Docx));
app.MapGet("/api/packs/{id}/pack.pdf", (string id, PackStore store) => store.File(id, PackFormat.Pdf));

app.Run();
return 0;

internal sealed record ProviderSecretModel(string? Secret);

internal sealed record BuildPackRequestModel(string? Channel, string? Store, int? Days, int? MaxPosts, bool? ReadPictures);
