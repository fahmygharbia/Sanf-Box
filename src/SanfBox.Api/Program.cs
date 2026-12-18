using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using SanfBox.Api.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using SanfBox.Api;
using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Documents;
using SanfBox.Infrastructure.Images;
using SanfBox.Infrastructure.Telegram;

// A supplier's PDF is read in a child process, never in this one. The worker branch is the first thing the
// executable does, so no request path can reach the parser.
if (SanfBox.Api.PdfWorker.IsInvocation(args))
{
    return SanfBox.Api.PdfWorker.Run(args);
}

var builder = WebApplication.CreateBuilder(args);

// The upload ceiling for imports, at the layer the framework owns: a multipart body past it is refused before the
// endpoint runs. The route adds the declared-length check and the body ceiling, and the read itself stops at the cap.
SanfBox.Api.ImportUpload.Configure(builder.Services, builder.Configuration.GetValue("Importing:MaxUploadBytes", SanfBox.Api.ImportUpload.DefaultCap));

// The document the API publishes for itself, in development only. It is how a person reads every route
// without opening the source, and the filter beside it writes down the two parts that are not obvious from
// the endpoints: the refusal every /api route answers until the settings exist, and the cookie that says who
// is signed in.
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "Sanf Box API",
            Version = "v1",
            Description = "The tool's HTTP surface: the pack build, the suppliers, the accounts and the admin "
                + "settings. Every /api route except /api/health answers 503 until ConnectionStrings:SanfBox, "
                + "Security:MasterKey and Accounts:OwnerEmail are set. Sign-in sets an HttpOnly cookie named "
                + "sanfbox, and the routes that need one say so.",
        });
        options.AddSecurityDefinition("cookie", new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Cookie,
            Name = "sanfbox",
            Description = "The cookie POST /api/auth/sign-in sets. The browser sends it back on its own.",
        });
        options.OperationFilter<SanfBoxOpenApi>();
    });
}

builder.Services.Configure<TelegramOptions>(builder.Configuration.GetSection(TelegramOptions.SectionName));
builder.Services.Configure<ImageReaderOptions>(builder.Configuration.GetSection(ImageReaderOptions.SectionName));
builder.Services.Configure<SanfBox.Application.Ports.VisionOptions>(builder.Configuration.GetSection(SanfBox.Application.Ports.VisionOptions.SectionName));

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
builder.Services.AddSingleton<SanfBox.Api.BuildProgressRegistry>();
builder.Services.AddSingleton<SanfBox.Api.ProviderProblems>();

// The build's progress channel: one socket per screen, and the server says what changed instead of being asked.
builder.Services.AddSignalR();

// The switches that keep unreleased commercial features dark, off unless an operator turns one on.
builder.Services.Configure<SanfBox.Api.Security.FeatureOptions>(
    builder.Configuration.GetSection(SanfBox.Api.Security.FeatureOptions.SectionName));
builder.Services.AddSingleton<SanfBox.Api.Security.AuthRateLimiter>();
builder.Services.AddSingleton<SanfBox.Api.AccountGateCache>();
builder.Services.AddSingleton<SanfBox.Api.BuildJobRunner>();
// The worker leases queued builds and runs them through the same runner the request path uses. With the request path still
// claiming its own job (step 1), the two cannot run the same build: a claimed job is Running, and the worker only takes
// Queued work or work whose lease has expired.
builder.Services.AddHostedService(sp => new SanfBox.Api.BuildWorker(
    sp.GetService<SanfBox.Application.Jobs.IJobQueue>(),
    sp.GetRequiredService<SanfBox.Api.BuildJobRunner>().RunAsync,
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<ILogger<SanfBox.Api.BuildWorker>>(),
    sp.GetService<SanfBox.Application.Settings.IAccountUsageStore>()));

builder.Services.AddSingleton(sp => new SanfBox.Api.BuildJobs(
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<SanfBox.Api.BuildProgressRegistry>(),
    sp.GetRequiredService<ILoggerFactory>(),
    sp.GetService<SanfBox.Application.Jobs.IJobQueue>()));
builder.Services.AddSingleton<SanfBox.Api.ChannelPostCounter>();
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
builder.Services.AddSingleton<SanfBox.Infrastructure.Storage.PackFileStore>(_ => SanfBox.Infrastructure.Storage.PackFileStore.BesideApp());
builder.Services.AddSingleton<PackStore>();

// Accounts and the one authorization rule. The owner is named in settings; nobody becomes the owner by
// arriving first.
builder.Services.Configure<SanfBox.Application.Accounts.AccountsOptions>(
    builder.Configuration.GetSection(SanfBox.Application.Accounts.AccountsOptions.SectionName));
builder.Services.AddSingleton(sp =>
    sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<SanfBox.Application.Accounts.AccountsOptions>>().Value);
builder.Services.AddSingleton<SanfBox.Application.Accounts.IPasswordHasher, SanfBox.Infrastructure.Security.Pbkdf2PasswordHasher>();
builder.Services.AddAuthentication(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax;
        options.Cookie.Name = "sanfbox";
        options.SlidingExpiration = false;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization(options => options.AddPolicy("Admin", policy =>
    policy.RequireRole(
        SanfBox.Application.Accounts.AccountRole.Owner.ToString(),
        SanfBox.Application.Accounts.AccountRole.Admin.ToString())));
builder.Services.AddSingleton<SanfBox.Application.Ports.VisionOptions>(sp =>
    sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<SanfBox.Application.Ports.VisionOptions>>().Value);

// One budget for the whole process: rebuilt per request, every request would count as the first one and no limit would
// ever be reached.
builder.Services.AddSingleton(sp =>
{
    var vision = sp.GetRequiredService<SanfBox.Application.Ports.VisionOptions>();
    return new SanfBox.Application.Building.ProviderBudget(
        new SanfBox.Application.Building.ProviderLimits(vision.MaxCallsPerDay, vision.MaxConcurrentCalls),
        sp.GetRequiredService<TimeProvider>(),
        sp.GetService<SanfBox.Application.Building.IProviderUsageStore>());
});
builder.Services.AddSingleton<SanfBox.Application.Ports.IModelCatalogue>(sp => new SanfBox.Infrastructure.Vision.ProviderModelCatalogue(
    sp.GetRequiredService<SanfBox.Application.Ports.IStoreHttp>(),
    sp.GetRequiredService<SanfBox.Application.Ports.VisionOptions>(),
    sp.GetService<SanfBox.Application.Ports.IProviderCredentialStore>()));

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
    builder.Services.AddSingleton(sp => new SanfBox.Infrastructure.Persistence.EfEmailSettingsStore(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
        sp.GetRequiredService<SanfBox.Infrastructure.Security.CredentialCipher>(),
        sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddSingleton<SanfBox.Application.Email.IEmailSettingsStore>(sp => sp.GetRequiredService<SanfBox.Infrastructure.Persistence.EfEmailSettingsStore>());
    builder.Services.AddSingleton<SanfBox.Application.Email.IEmailTemplateStore>(sp => sp.GetRequiredService<SanfBox.Infrastructure.Persistence.EfEmailSettingsStore>());
    builder.Services.AddSingleton<SanfBox.Application.Email.IOutboundEmailLog>(sp => new SanfBox.Infrastructure.Persistence.EfOutboundEmailLog(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext()));
    // Every send goes through the log, so "last email out" is a fact and not an inference.
    builder.Services.AddSingleton<SanfBox.Application.Email.IEmailSender>(sp => new SanfBox.Application.Email.LoggedEmailSender(
        new SanfBox.Infrastructure.Email.EmailSender(
            sp.GetRequiredService<SanfBox.Application.Email.IEmailSettingsStore>(),
            new HttpClient { Timeout = TimeSpan.FromSeconds(30) }),
        sp.GetRequiredService<SanfBox.Application.Email.IOutboundEmailLog>(),
        sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddSingleton<SanfBox.Application.Suppliers.IPackCacheStore>(sp => new SanfBox.Infrastructure.Persistence.EfPackCacheStore(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
        sp.GetRequiredService<TimeProvider>(),
        sp.GetRequiredService<SanfBox.Infrastructure.Storage.PackFileStore>()));
    builder.Services.AddSingleton<SanfBox.Application.Suppliers.ISupplierSignalProbe>(sp => new SanfBox.Infrastructure.Telegram.TelegramSignalProbe(
        new HttpClient(),
        sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<SanfBox.Infrastructure.Telegram.TelegramOptions>>().Value));
    builder.Services.AddSingleton<SanfBox.Application.Settings.IAppSettingsStore>(sp => new SanfBox.Infrastructure.Persistence.EfAppSettingsStore(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
        sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddSingleton<SanfBox.Application.Suppliers.ISupplierStore>(sp => new SanfBox.Infrastructure.Persistence.EfSupplierStore(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
        sp.GetRequiredService<TimeProvider>()));
    // The store carries the freshness writer: every offer written here records how fresh its fields are, under the id the
    // offers API hands back. Omitting it used to be possible and left the table empty in the running host.
    builder.Services.AddSingleton<SanfBox.Application.Catalogue.IOfferStore>(sp => new SanfBox.Infrastructure.Persistence.EfOfferStore(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
        sp.GetRequiredService<TimeProvider>(),
        sp.GetRequiredService<SanfBox.Application.Catalogue.IOfferFieldFreshness>()));
    // Importing: one reader per kind of file, the bytes kept between preview and commit, and the PDF read by a child
    // process rather than in this one.
    builder.Services.AddSingleton(sp => new SanfBox.Infrastructure.Importing.PdfWorkerOptions
    {
        Timeout = TimeSpan.FromSeconds(builder.Configuration.GetValue("Importing:PdfWorker:TimeoutSeconds", 60)),
        WorkerAssemblyPath = builder.Configuration["Importing:PdfWorker:AssemblyPath"],
    });
    builder.Services.AddSingleton(sp => new SanfBox.Infrastructure.Importing.ImportFileStoreOptions
    {
        Root = builder.Configuration["Importing:Files:Root"],
    });
    builder.Services.AddSingleton<SanfBox.Application.Importing.IPdfTextSource, SanfBox.Infrastructure.Importing.PdfWorkerTextSource>();
    builder.Services.AddSingleton<SanfBox.Application.Importing.IImportSheetReader, SanfBox.Infrastructure.Importing.CsvImportReader>();
    builder.Services.AddSingleton<SanfBox.Application.Importing.IImportSheetReader, SanfBox.Infrastructure.Importing.XlsxImportReader>();
    builder.Services.AddSingleton<SanfBox.Application.Importing.IImportSheetReader, SanfBox.Infrastructure.Importing.DocxImportReader>();
    builder.Services.AddSingleton<SanfBox.Application.Importing.IImportSheetReader>(sp => new SanfBox.Infrastructure.Importing.PdfImportReader(
        sp.GetRequiredService<SanfBox.Application.Importing.IPdfTextSource>()));
    builder.Services.AddSingleton<SanfBox.Application.Importing.IImportFileStore, SanfBox.Infrastructure.Importing.ImportFileStore>();
    builder.Services.AddSingleton<SanfBox.Application.Importing.IImportStore>(sp => new SanfBox.Infrastructure.Persistence.EfImportStore(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext()));
    builder.Services.AddSingleton<SanfBox.Application.Importing.ImportService>(sp => new SanfBox.Application.Importing.ImportService(
        sp.GetRequiredService<SanfBox.Application.Importing.IImportStore>(),
        sp.GetRequiredService<SanfBox.Application.Importing.IImportFileStore>(),
        sp.GetServices<SanfBox.Application.Importing.IImportSheetReader>(),
        sp.GetRequiredService<SanfBox.Application.Catalogue.IOfferStore>(),
        sp.GetRequiredService<TimeProvider>()));

    // A product's picture, read through the offer that points at it and served one at a time: the plan allows an individual
    // download, not a dump of every picture an account holds.
    // A product's picture is kept with the product, not with a build: it is what the viewer reads, and it is what lets a build
    // reuse the bytes instead of downloading them again.
    builder.Services.AddSingleton<SanfBox.Application.Catalogue.IProductPictures>(sp => new SanfBox.Infrastructure.Persistence.EfProductPictures(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
        sp.GetRequiredService<SanfBox.Application.Importing.IImportFileStore>(),
        sp.GetRequiredService<TimeProvider>()));

    builder.Services.AddSingleton<SanfBox.Application.Catalogue.IProductPictureReader>(sp => new SanfBox.Infrastructure.Persistence.EfProductPictureReader(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
        sp.GetRequiredService<SanfBox.Application.Importing.IImportFileStore>(),
        sp.GetService<SanfBox.Application.Catalogue.IProductPictures>()));

    // The contacts a page published, stored with the reading that found them: a contact on a screen has to be traceable to
    // the reading that produced it, which is the same rule the results table keeps.
    // The context factory every other store gets, built from the registered IDbContextFactory rather than resolved as a Func<>:
    // resolving a Func<> from the container is a dependency nothing provides, and it fails on the first request, not at build.
    builder.Services.AddSingleton<SanfBox.Application.Packaging.IPackageDraftStore>(sp => new SanfBox.Infrastructure.Persistence.EfPackageDrafts(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
        sp.GetRequiredService<TimeProvider>()));

    // Published packages, with the payload they were published with: a link that recomputed itself from a catalogue that has
    // moved on would show a merchant numbers we never published.
    builder.Services.AddSingleton<SanfBox.Application.Publishing.IPublicationStore>(sp => new SanfBox.Infrastructure.Persistence.EfPublications(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext()));

    builder.Services.AddSingleton<SanfBox.Application.Settings.IAccountUsageStore>(sp => new SanfBox.Infrastructure.Persistence.EfAccountUsage(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext()));

    builder.Services.AddSingleton<SanfBox.Application.Publishing.IPilotOrderStore>(sp => new SanfBox.Infrastructure.Persistence.EfPilotOrders(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext()));

    builder.Services.AddSingleton<SanfBox.Application.Suppliers.ISupplierContactStore>(sp => new SanfBox.Infrastructure.Persistence.EfSupplierContactStore(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext()));
    builder.Services.AddSingleton<SanfBox.Application.Suppliers.ISupplierDirectory>(sp => new SanfBox.Infrastructure.Persistence.EfSupplierDirectory(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
        sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddSingleton<SanfBox.Application.Accounts.IPasswordResetStore>(sp => new SanfBox.Infrastructure.Persistence.EfPasswordResetStore(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext()));
    builder.Services.AddSingleton(sp => new SanfBox.Application.Accounts.PasswordResetService(
        sp.GetRequiredService<SanfBox.Application.Accounts.IAccountStore>(),
        sp.GetRequiredService<SanfBox.Application.Accounts.IPasswordResetStore>(),
        sp.GetRequiredService<SanfBox.Application.Accounts.IPasswordHasher>(),
        sp.GetRequiredService<SanfBox.Application.Email.IEmailSender>(),
        sp.GetRequiredService<SanfBox.Application.Email.IEmailTemplateStore>(),
        sp.GetRequiredService<SanfBox.Application.Accounts.AccountsOptions>()));
    builder.Services.AddSingleton<SanfBox.Application.Accounts.IAccountStore>(sp => new SanfBox.Infrastructure.Persistence.EfAccountStore(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
        sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddSingleton(sp => new SanfBox.Application.Accounts.AccountService(
        sp.GetRequiredService<SanfBox.Application.Accounts.IAccountStore>(),
        sp.GetRequiredService<SanfBox.Application.Accounts.IPasswordHasher>(),
        sp.GetRequiredService<SanfBox.Application.Accounts.AccountsOptions>()));
    builder.Services.AddSingleton<IProviderCredentialStore>(sp => new SanfBox.Infrastructure.Persistence.EfProviderCredentialStore(
        () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
        sp.GetRequiredService<SanfBox.Infrastructure.Security.CredentialCipher>(),
        sp.GetRequiredService<TimeProvider>()));

    // The refresh path: one pass, shared by the admin route and the background worker, with the switch off by default.
    builder.Services.Configure<SanfBox.Application.Refresh.RefreshOptions>(builder.Configuration.GetSection(SanfBox.Application.Refresh.RefreshOptions.SectionName));
    builder.Services.AddSingleton(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<SanfBox.Application.Refresh.RefreshOptions>>().Value);
    // One freshness window for the whole product, taken from the configuration once: the cache below and the field table
    // further down resolve this same instance, so a screen that calls a field stale and a pass that decides to refresh it
    // cannot be working from two different windows.
    builder.Services.AddSingleton(sp => sp.GetRequiredService<SanfBox.Application.Refresh.RefreshOptions>().ToSettings().Freshness);
    builder.Services.AddSingleton(sp => new SanfBox.Application.Refresh.ReadingCache(
        sp.GetRequiredService<SanfBox.Application.Jobs.IContentCache>(),
        sp.GetRequiredService<SanfBox.Application.Refresh.FreshnessPolicy>(),
        sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddSingleton(sp => new SanfBox.Application.Refresh.RefreshWork(
        sp.GetRequiredService<SanfBox.Application.Refresh.ReadingCache>(),
        new SanfBox.Application.Refresh.SourceRefreshRules(
            sp.GetRequiredService<SanfBox.Application.Refresh.RefreshOptions>().ToSettings().Policy,
            SanfBox.Application.Refresh.FailureBackoff.Default),
        sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddSingleton(sp => new SanfBox.Application.Refresh.RefreshRunner(
        sp.GetRequiredService<SanfBox.Application.Refresh.ReadingCache>(),
        new SanfBox.Application.Refresh.SingleFlight(),
        sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddSingleton(sp => new SanfBox.Application.Refresh.ChannelReading(
        sp.GetRequiredService<SanfBox.Application.Ports.IChannelSource>()));
    builder.Services.AddSingleton(sp => new SanfBox.Application.Refresh.ChannelRefresh(
        sp.GetRequiredService<SanfBox.Application.Refresh.RefreshWork>(),
        sp.GetRequiredService<SanfBox.Application.Refresh.RefreshRunner>(),
        sp.GetRequiredService<SanfBox.Application.Refresh.ChannelReading>()));
    builder.Services.AddSingleton(sp => new SanfBox.Application.Refresh.RefreshPass(
        sp.GetRequiredService<SanfBox.Application.Refresh.RefreshWork>(),
        sp.GetRequiredService<SanfBox.Application.Refresh.RefreshRunner>(),
        sp.GetRequiredService<SanfBox.Application.Refresh.ChannelReading>(),
        sp.GetRequiredService<SanfBox.Application.Refresh.ReadingCache>(),
        sp.GetRequiredService<SanfBox.Application.Refresh.RefreshOptions>(),
        sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddSingleton<Func<CancellationToken, Task<IReadOnlyList<SanfBox.Application.Refresh.RefreshTarget>>>>(sp => RefreshTargets.From(sp));
    builder.Services.AddHostedService<RefreshWorker>();

    // Work that has to outlive the process: the queue's leases are rows, so a worker that dies leaves a job that comes
    // back rather than one that is stuck.
    builder.Services.AddSingleton<SanfBox.Application.Jobs.IContentCache>(sp =>
        new SanfBox.Infrastructure.Persistence.EfContentCache(
            () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext()));

    // Field-level freshness: one row per offer and field, and no row means unknown rather than stale.
    builder.Services.AddSingleton<SanfBox.Application.Catalogue.IOfferFieldFreshness>(sp =>
        new SanfBox.Infrastructure.Persistence.EfOfferFieldFreshness(
            () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
            sp.GetRequiredService<SanfBox.Application.Refresh.FreshnessPolicy>(),
            sp.GetRequiredService<TimeProvider>()));

    builder.Services.AddSingleton<SanfBox.Application.Jobs.IJobQueue>(sp =>
        new SanfBox.Infrastructure.Persistence.EfJobQueue(
            () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
            sp.GetRequiredService<TimeProvider>()));

    // What people decided about rows: kept in the database, because a correction that does not survive a restart is a
    // correction somebody will make twice.
    builder.Services.AddSingleton<SanfBox.Application.Building.IOperatorLedgerStore>(sp =>
        new SanfBox.Infrastructure.Persistence.EfOperatorLedgerStore(
            () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext()));

    // The day's counts live in the database, so a restart inside the day does not hand out a fresh allowance.
    builder.Services.AddSingleton<SanfBox.Application.Building.IProviderUsageStore>(sp =>
        new SanfBox.Infrastructure.Persistence.EfProviderUsageStore(
            () => sp.GetRequiredService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>().CreateDbContext(),
            sp.GetRequiredService<TimeProvider>()));
}

var app = builder.Build();


// Every change to a running build goes out on its own channel. The poll stays as the fallback for a screen
// whose socket dropped: a push that fails is the fallback's problem, never the build's.
{
    var buildRegistry = app.Services.GetRequiredService<SanfBox.Api.BuildProgressRegistry>();
    var buildHub = app.Services.GetRequiredService<Microsoft.AspNetCore.SignalR.IHubContext<SanfBox.Api.BuildHub>>();
    buildRegistry.Push = (id, snapshot) =>
        buildHub.Clients.Group(SanfBox.Api.BuildHub.GroupFor(id))
            .SendAsync("progress", id, SanfBox.Api.BuildProgressRegistry.Wire(snapshot));
}

// Migrations, when this deployment asks for them. The flag wins when it is set; when it is absent the
// environment decides, so a fresh clone in Development works without a manual step and anything else
// stays explicit. A failure here stops the host before it serves anything: a half-migrated database
// answering requests is worse than a host that refuses to start and says why.
var databaseOptions = builder.Configuration
    .GetSection(SanfBox.Infrastructure.Persistence.DatabaseOptions.SectionName)
    .Get<SanfBox.Infrastructure.Persistence.DatabaseOptions>() ?? new SanfBox.Infrastructure.Persistence.DatabaseOptions();
var autoMigrate = databaseOptions.AutoMigrate ?? app.Environment.IsDevelopment();
var databaseFactory = app.Services.GetService<IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>();

if (databaseFactory is null)
{
    app.Logger.LogWarning("No database is configured, so nothing is migrated at startup.");
}
else if (!autoMigrate)
{
    app.Logger.LogInformation(
        "Database:AutoMigrate is off, so nothing is migrated at startup. Apply them with: dotnet ef database update --project src/SanfBox.Infrastructure --context SqlServerSanfBoxDbContext");
}
else
{
    await using var database = await databaseFactory.CreateDbContextAsync().ConfigureAwait(false);

    try
    {
        var pending = (await database.Database.GetPendingMigrationsAsync().ConfigureAwait(false)).ToList();
        if (pending.Count == 0)
        {
            app.Logger.LogInformation("No migrations are pending; the database is already current.");
        }
        else
        {
            app.Logger.LogInformation(
                "Applying {Count} pending migration(s): {Migrations}",
                pending.Count,
                string.Join(", ", pending));
        }

        await database.Database.MigrateAsync().ConfigureAwait(false);

        var applied = (await database.Database.GetAppliedMigrationsAsync().ConfigureAwait(false)).ToList();
        app.Logger.LogInformation(
            "Migrations applied. The database is now on {Version}.",
            applied.Count == 0 ? "(no migrations)" : applied[^1]);
    }
    catch (Exception migrationFailure)
    {
        // Loud, with the error itself, and then out: the host must not answer a request against a
        // database it could not bring up to date.
        app.Logger.LogCritical(migrationFailure, "The database migration failed, so the API is not starting. Nothing has been served.");
        throw;
    }
}

// What was spent today is read once the schema is known to be current, and before any request can be served. A store
// that cannot be read leaves the allowance unestablished, which closes the paid path until it can: a ceiling nobody can
// check is not a ceiling, so this fails closed and the posts are read locally instead.
{
    var budget = app.Services.GetRequiredService<SanfBox.Application.Building.ProviderBudget>();
    try
    {
        await budget.HydrateAsync(CancellationToken.None);
    }
    catch (Exception error) when (error is not OperationCanceledException)
    {
        app.Services.GetRequiredService<ILoggerFactory>()
            .CreateLogger("SanfBox.ProviderBudget")
            .LogWarning(error, "today's provider usage could not be read; paid providers stay switched off until it can");
    }
}

// Nothing is served on the API without accounts: with no database, no master key or no owner email,
// sign-in cannot work, and an app that cannot check who is asking must not answer as if it could.
var ownerEmail = builder.Configuration[SanfBox.Application.Accounts.AccountsOptions.SectionName + ":" + nameof(SanfBox.Application.Accounts.AccountsOptions.OwnerEmail)];
var accountsConfigured = !string.IsNullOrWhiteSpace(connectionString)
    && !string.IsNullOrWhiteSpace(masterKey)
    && !string.IsNullOrWhiteSpace(ownerEmail);

app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    var isApi = path.StartsWithSegments("/api");
    var isHealth = path.StartsWithSegments("/api/health");

    if (!accountsConfigured && isApi && !isHealth)
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(new
        {
            error = "مفيش حسابات متظبطة، فالـ API مش بيشتغل. ظبّط التلاتة دول قبل ما تبدأ:\nConnectionStrings:SanfBox\nSecurity:MasterKey\nAccounts:OwnerEmail",
        }).ConfigureAwait(false);
        return;
    }

    await next(context).ConfigureAwait(false);
});

// Nothing leaves this app as an empty 500. Whatever throws - a service that cannot be built, a body that
// does not bind, a database that is down - is logged with its stack and its inner exception, and answered
// with a sentence the screen can show.
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var feature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>();
    var error = feature?.Error;
    var log = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("SanfBox.Unhandled");

    if (error is not null)
    {
        log.LogError(
            error,
            "Unhandled {Type} on {Method} {Path}; inner: {Inner}",
            error.GetType().Name,
            context.Request.Method,
            context.Request.Path,
            error.InnerException?.Message ?? "none");
    }

    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new
    {
        error = error is null
            ? "حصلت مشكلة في السيرفر من غير تفاصيل."
            : "حصلت مشكلة في السيرفر: " + error.GetType().Name + " — " + error.Message
              + (error.InnerException is { } inner ? " (" + inner.Message + ")" : string.Empty),
        path = context.Request.Path.Value,
    }).ConfigureAwait(false);
}));

// Two locks in front of the session: a state-changing request must come from this application's client, and
// the three routes a stranger can reach without a session are counted per address.
app.UseClientGuard();
app.UseAuthRateLimit();

app.UseAuthentication();
app.UseAuthorization();

app.MapHub<SanfBox.Api.BuildHub>("/hubs/build");

// A stopped account keeps the cookie it signed in with until the browser closes, so the door is not the
// only place to check: every authenticated request re-reads the row that cookie names. Without this,
// revoking somebody would stop their next sign-in and nothing else, and a build already open in their
// tab would keep spending tries.
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true)
    {
        var accounts = context.RequestServices.GetService<SanfBox.Application.Accounts.IAccountStore>();
        var gate = context.RequestServices.GetRequiredService<SanfBox.Api.AccountGateCache>();
        var accountId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var account = accounts is null || accountId is null
            ? null
            : await gate.ResolveAsync(
                accountId,
                token => accounts.FindByIdAsync(accountId, token),
                context.RequestAborted).ConfigureAwait(false);

        if (account is null || !account.IsActive)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "الصلاحية دي اتلغت. اعمل دخول تاني." }).ConfigureAwait(false);
            return;
        }
    }

    await next(context).ConfigureAwait(false);

    // Any change to the accounts empties the cache, so a revoke or a new role is felt on the next request
    // rather than when a five-second entry happens to expire.
    if (!HttpMethods.IsGet(context.Request.Method)
        && context.Request.Path.StartsWithSegments("/api/accounts", StringComparison.OrdinalIgnoreCase))
    {
        context.RequestServices.GetRequiredService<SanfBox.Api.AccountGateCache>().Clear();
    }
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/swagger/v1/swagger.json", "Sanf Box API"));
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}

// The screen and the packs run without secrets; persistence and provider credentials do not, so the
// API says what is missing once at startup instead of throwing on the first request that needs it.
var secretStatuses = SanfBox.Infrastructure.Configuration.SecretStatusReader.Read(app.Configuration);
if (SanfBox.Infrastructure.Configuration.SecretStatusReader.Missing(secretStatuses).Count > 0)
{
    app.Logger.LogWarning(
        "Configuration is incomplete. {Report}",
        SanfBox.Infrastructure.Configuration.SecretStatusReader.Report(secretStatuses));
}

// The API serves the API and nothing else. The screen is its own process: ng serve in development, a
// static host later, meeting the API at /api through frontend/proxy.conf.json. The API used to serve the
// built screen as well, which is what made one process carry two jobs and left a refresh on /login
// answering 404, because static files have no fallback to index.html.

// Liveness: the process is up and answering. This says nothing about what it can serve, and a deployment check that treats
// it as readiness will call a database-less instance healthy.
app.MapGet("/api/health/live", () => Results.Ok(new { status = "ok" }));

// Readiness: the three things this app cannot serve without. A missing database is not a degraded answer, it is not ready, and
// the body names every part that is missing so one restart fixes all of them instead of one per attempt.
app.MapGet("/api/health", async ([FromServices] IServiceProvider services, CancellationToken cancellationToken) =>
{
    var databaseAnswers = false;
    var factory = services.GetService<Microsoft.EntityFrameworkCore.IDbContextFactory<SanfBox.Infrastructure.Persistence.SqlServerSanfBoxDbContext>>();
    if (factory is not null)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            databaseAnswers = await db.Database.CanConnectAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // A database that throws is a database that did not answer; the reason is in the log, not in this answer.
            databaseAnswers = false;
        }
    }

    var packs = services.GetRequiredService<SanfBox.Infrastructure.Storage.PackFileStore>().Probe();
    var answer = SanfBox.Api.Readiness.Of(accountsConfigured, databaseAnswers, packs.Writable);

    return Results.Json(
        answer,
        statusCode: answer.Ready ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
});

// Sign-in. There is no registration: the owner email in settings, or an email an admin allowed.
app.MapPost("/api/auth/sign-in", async (
    SignInModel body,
    [FromServices] SanfBox.Application.Accounts.AccountService? accounts,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (accounts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة، فمفيش تسجيل دخول." }, statusCode: 503);
    }

    var result = await accounts.SignInAsync(body.Email, body.Password, cancellationToken).ConfigureAwait(false);
    switch (result.Outcome)
    {
        case SanfBox.Application.Accounts.SignInOutcome.SignedIn when result.Account is { } account:
            var identity = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, account.Id),
                    new Claim(ClaimTypes.Email, account.Email),
                    new Claim(ClaimTypes.Role, account.Role.ToString()),
                ],
                CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                new AuthenticationProperties { IsPersistent = false }).ConfigureAwait(false);
            return Results.Ok(new { email = account.Email, role = account.Role.ToString(), remaining = account.Remaining });

        case SanfBox.Application.Accounts.SignInOutcome.PasswordTooShort:
            return Results.BadRequest(new { error = "الباسورد لازم ٨ حروف على الأقل." });

        case SanfBox.Application.Accounts.SignInOutcome.Deactivated:
            return Results.Json(new { error = "الحساب ده متوقف." }, statusCode: 403);

        default:
            // One answer for "not allowed" and "wrong password": the form must not say who exists.
            return Results.Json(new { error = "الإيميل أو الباسورد مش صح." }, statusCode: 401);
    }
});

// Forgotten password: the answer never says whether the email is on the list. A missing sender is said
// plainly, because that is about the tool and not about the person asking.
app.MapPost("/api/auth/forgot", async (
    ForgotModel body,
    [FromServices] SanfBox.Application.Accounts.PasswordResetService? resets,
    [FromServices] SanfBox.Application.Accounts.AccountsOptions? settings,
    CancellationToken cancellationToken) =>
{
    if (resets is null || settings is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var result = await resets
        .RequestAsync(body.Email, settings.ResetLinkBase, DateTimeOffset.UtcNow, cancellationToken)
        .ConfigureAwait(false);

    return result.LinkCreated && result.Failure is not null
        ? Results.Ok(new { sent = false, error = result.Failure })
        : Results.Ok(new { sent = true });
});

app.MapPost("/api/auth/reset", async (
    ResetModel body,
    [FromServices] SanfBox.Application.Accounts.PasswordResetService? resets,
    CancellationToken cancellationToken) =>
{
    if (resets is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var outcome = await resets.CompleteAsync(body.Token, body.Password, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
    return outcome switch
    {
        SanfBox.Application.Accounts.ResetOutcome.Reset => Results.Ok(new { reset = true }),
        SanfBox.Application.Accounts.ResetOutcome.PasswordTooShort => Results.BadRequest(new { error = "الباسورد لازم ٨ حروف على الأقل." }),
        _ => Results.BadRequest(new { error = "اللينك ده مش صالح أو استخدم قبل كده. اطلب لينك جديد." }),
    };
});

app.MapPost("/api/auth/sign-out", async (HttpContext http) =>
{
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false);
    return Results.Ok(new { signedOut = true });
}).RequireAuthorization();

app.MapGet("/api/auth/me", async (
    HttpContext http,
    [FromServices] SanfBox.Application.Accounts.IAccountStore? accounts,
    CancellationToken cancellationToken) =>
{
    var id = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
    var account = accounts is null || id is null ? null : await accounts.FindByIdAsync(id, cancellationToken).ConfigureAwait(false);
    return Results.Ok(new
    {
        email = http.User.FindFirstValue(ClaimTypes.Email),
        role = http.User.FindFirstValue(ClaimTypes.Role),
        allowance = account?.Allowance,
        used = account?.Used,
        remaining = account?.Remaining,
    });
}).RequireAuthorization();

// The settings an admin owns: how much of the table is a sample, and whether an empty search spends a try.
// They live in the database, so a restart keeps them, and the build path reads them rather than a constant.
app.MapGet("/api/settings", async (
    [FromServices] SanfBox.Application.Settings.IAppSettingsStore? settings,
    [FromServices] Microsoft.Extensions.Options.IOptions<SanfBox.Application.Accounts.AccountsOptions> accounts,
    [FromServices] IConfiguration configuration,
    [FromServices] SanfBox.Application.Settings.IAccountUsageStore? usage,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (settings is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var current = await settings.ReadAsync(cancellationToken).ConfigureAwait(false);
    // The account's finite limits, with the range each accepts, so a screen can show what is in force and what it may be set to. They are
    // read from configuration and clamped, never unlimited: a limit that can be set to "no limit" is not a limit.
    var quotas = SanfBox.Application.Settings.AccountQuotas.For(
        configuration.GetValue<int?>("Quotas:Sources"),
        configuration.GetValue<int?>("Quotas:Rows"),
        configuration.GetValue<int?>("Quotas:Images"),
        configuration.GetValue<int?>("Quotas:ExportsPerHour"),
        configuration.GetValue<int?>("Quotas:ParallelBuilds"));

    return Results.Ok(new
    {
        tableSampleSize = current.TableSampleSize,
        countEmptySearches = current.CountEmptySearches,
        localOnly = current.LocalOnly,
        geminiEnabled = current.GeminiEnabled,
        cloudflareEnabled = current.CloudflareEnabled,
        quotas = new
        {
            // How much of the hour's export allowance is gone, so a screen can say what is left instead of a person finding out by being
            // refused. Read from the same counter the routes spend, through the same window rule.
            exportsUsedThisHour = AccountOf(http) is null || usage is null
                ? (int?)null
                : await usage.CountAsync(
                    AccountOf(http)!,
                    SanfBox.Application.Settings.AccountUsageWindow.Hour(
                        SanfBox.Application.Settings.AccountUsageWindow.ExportPrefix,
                        clock.GetUtcNow()),
                    cancellationToken).ConfigureAwait(false),
            sources = quotas.Sources,
            rows = quotas.Rows,
            images = quotas.Images,
            exportsPerHour = quotas.ExportsPerHour,
            parallelBuilds = quotas.ParallelBuilds,
            areDefaults = quotas.AreDefaults,
            ranges = new
            {
                sources = new { min = SanfBox.Application.Settings.AccountQuotas.MinSources, max = SanfBox.Application.Settings.AccountQuotas.MaxSources },
                rows = new { min = SanfBox.Application.Settings.AccountQuotas.MinRows, max = SanfBox.Application.Settings.AccountQuotas.MaxRows },
                images = new { min = SanfBox.Application.Settings.AccountQuotas.MinImages, max = SanfBox.Application.Settings.AccountQuotas.MaxImages },
                exportsPerHour = new { min = SanfBox.Application.Settings.AccountQuotas.MinExportsPerHour, max = SanfBox.Application.Settings.AccountQuotas.MaxExportsPerHour },
                parallelBuilds = new { min = SanfBox.Application.Settings.AccountQuotas.MinParallelBuilds, max = SanfBox.Application.Settings.AccountQuotas.MaxParallelBuilds },
            },
        },

        // Three numbers, because "which one is running" is the question a person actually has: what he set (null if he
        // never chose), the default this deployment is configured with, and the one the build obeys.
        supplierCacheHours = current.SupplierCacheHours,
        supplierCacheHoursDefault = accounts.Value.SupplierCacheHours,
        supplierCacheHoursInForce = current.CacheHoursInForce(accounts.Value.SupplierCacheHours),
        cacheHoursRange = new
        {
            min = SanfBox.Application.Settings.AppSettings.MinCacheHours,
            max = SanfBox.Application.Settings.AppSettings.MaxCacheHours,
        },
        sampleSizeRange = new
        {
            min = SanfBox.Application.Settings.AppSettings.MinSampleSize,
            max = SanfBox.Application.Settings.AppSettings.MaxSampleSize,
        },
    });
}).RequireAuthorization();

app.MapPut("/api/settings", async (
    SettingsModel body,
    [FromServices] SanfBox.Application.Settings.IAppSettingsStore? settings,
    CancellationToken cancellationToken) =>
{
    if (settings is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    if (body.TableSampleSize is null
        or < SanfBox.Application.Settings.AppSettings.MinSampleSize
        or > SanfBox.Application.Settings.AppSettings.MaxSampleSize)
    {
        return Results.BadRequest(new { error = "عدد المنتجات في الجدول لازم يكون من ١ لـ ٥٠٠." });
    }

    if (body.CountEmptySearches is null)
    {
        return Results.BadRequest(new { error = "حدد إذا كان البحث الفاضي بيتحسب ولا لأ." });
    }

    if (body.SupplierCacheHours is < SanfBox.Application.Settings.AppSettings.MinCacheHours
        or > SanfBox.Application.Settings.AppSettings.MaxCacheHours)
    {
        return Results.BadRequest(new { error = "مدة الكاش لازم تكون من ١ لـ ٧٢٠ ساعة. سيبها فاضية لو عايز الافتراضي." });
    }

    if (body.LocalOnly is null || body.GeminiEnabled is null || body.CloudflareEnabled is null)
    {
        return Results.BadRequest(new { error = "حدد مزود الخدمة شغال ولا مقفول، وهل البناء يستخدم موديل ولا قراءة محلية بس." });
    }

    var saved = await settings
        .SaveAsync(
            new SanfBox.Application.Settings.AppSettings(
                body.TableSampleSize.Value,
                body.CountEmptySearches.Value,
                body.LocalOnly.Value,
                body.GeminiEnabled.Value,
                body.CloudflareEnabled.Value,
                body.SupplierCacheHours),
            cancellationToken)
        .ConfigureAwait(false);

    return Results.Ok(new
    {
        tableSampleSize = saved.TableSampleSize,
        countEmptySearches = saved.CountEmptySearches,
        localOnly = saved.LocalOnly,
        geminiEnabled = saved.GeminiEnabled,
        cloudflareEnabled = saved.CloudflareEnabled,
        supplierCacheHours = saved.SupplierCacheHours,
    });
}).RequireAuthorization("Admin");

// SP-009: what a person decided about a row, and the record of it. Optional by design - a pack of rows nobody touched
// is the normal case - so nothing here gates a build. Admin-only: the same rule as the keys and the settings.
app.MapGet("/api/quality/actions", async (
    string? rowKey,
    [FromServices] SanfBox.Application.Building.IOperatorLedgerStore? ledger,
    CancellationToken cancellationToken) =>
{
    if (ledger is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    if (!string.IsNullOrWhiteSpace(rowKey))
    {
        var history = await ledger.HistoryAsync(rowKey, cancellationToken).ConfigureAwait(false);
        var state = new SanfBox.Application.Building.OperatorLedger(history).For(rowKey);

        return Results.Ok(new
        {
            rowKey,
            suppressed = state.Suppressed,
            approved = state.Approved,
            corrections = state.Corrections,
            history = history.Select(action => new
            {
                kind = action.Kind.ToString(),
                action.Operator,
                action.At,
                action.Reason,
                action.Field,
                action.OldValue,
                action.NewValue,
                action.Evidence,
            }),
        });
    }

    var all = await ledger.LedgerAsync(cancellationToken).ConfigureAwait(false);

    // Newest first across rows: what happened most recently is the question a queue answers first.
    return Results.Ok(new
    {
        actions = all.Actions
            .OrderByDescending(action => action.At)
            .Select(action => new
            {
                action.RowKey,
                kind = action.Kind.ToString(),
                action.Operator,
                action.At,
                action.Reason,
                action.Field,
                action.OldValue,
                action.NewValue,
                action.Evidence,
            }),
    });
}).RequireAuthorization("Admin");

app.MapPost("/api/quality/actions", async (
    OperatorActionModel body,
    HttpContext http,
    TimeProvider clock,
    [FromServices] SanfBox.Application.Building.IOperatorLedgerStore? ledger,
    CancellationToken cancellationToken) =>
{
    if (ledger is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    if (string.IsNullOrWhiteSpace(body.RowKey))
    {
        return Results.BadRequest(new { error = "الإجراء لازم يقول هو على أي صنف." });
    }

    if (!Enum.TryParse<SanfBox.Application.Building.OperatorActionKind>(body.Kind, ignoreCase: true, out var kind)
        || !Enum.IsDefined(kind))
    {
        return Results.BadRequest(new
        {
            error = "نوع الإجراء لازم يكون واحد من: "
                + string.Join("، ", Enum.GetNames<SanfBox.Application.Building.OperatorActionKind>()),
        });
    }

    // Who did it comes from the signed-in admin, not from the body: a name the caller types proves nothing.
    var who = http.User.FindFirstValue(ClaimTypes.Email) ?? http.User.FindFirstValue(ClaimTypes.Name);
    if (string.IsNullOrWhiteSpace(who))
    {
        return Results.BadRequest(new { error = "مش عارفين مين بيعمل الإجراء: الحساب مالوش بريد." });
    }

    var action = new SanfBox.Application.Building.OperatorAction(
        body.RowKey.Trim(),
        kind,
        who,
        clock.GetUtcNow(),
        body.Reason ?? string.Empty,
        body.Field,
        body.OldValue,
        body.NewValue,
        body.Evidence);

    try
    {
        await ledger.AppendAsync(action, cancellationToken).ConfigureAwait(false);
    }
    catch (ArgumentException refusal)
    {
        // The record is what makes an override checkable, so an action that would prove nothing is refused, not stored.
        return Results.BadRequest(new { error = refusal.Message });
    }

    var history = await ledger.HistoryAsync(action.RowKey, cancellationToken).ConfigureAwait(false);
    var state = new SanfBox.Application.Building.OperatorLedger(history).For(action.RowKey);

    return Results.Ok(new
    {
        recorded = new { action.RowKey, kind = action.Kind.ToString(), action.Operator, action.At, action.Reason },
        suppressed = state.Suppressed,
        approved = state.Approved,
        corrections = state.Corrections,
    });
}).RequireAuthorization("Admin");

// SP-009: the queue a person works from. Assembled from what each built pack already carries plus the decisions already
// recorded, so nothing is rebuilt to answer it. Admin-only: it spans every account's cached packs.
app.MapGet("/api/quality/queue", async (
    [FromServices] SanfBox.Application.Suppliers.IPackCacheStore? cache,
    [FromServices] SanfBox.Application.Building.IOperatorLedgerStore? ledger,
    CancellationToken cancellationToken) =>
{
    if (cache is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة، فالطابور مش موجود." }, statusCode: 503);
    }

    var entries = await cache.ListAsync(cancellationToken).ConfigureAwait(false);

    // Unknown rather than empty when it cannot be read: the queue says it could not read the decisions.
    var history = await SanfBox.Application.Building.OperatorHistory.ReadAsync(ledger, cancellationToken).ConfigureAwait(false);

    var page = SanfBox.Application.Building.QualityQueuePage.Of(
        entries.Select(entry => (entry.Id, (string?)entry.Value, entry.BuiltAt, entry.SummaryJson)),
        history);

    return Results.Ok(new
    {
        // What this answer is worth: whether the decisions were read, how many cached packs it could not read into the
        // queue, and whether the list stopped at the limit. Without these three, a partial page looks complete.
        historyKnown = page.HistoryKnown,
        count = page.Rows.Count,
        unreadablePacks = page.UnreadablePacks,
        truncated = page.Truncated,
        rows = page.Rows.Select(row => new
        {
            packId = row.PackId,
            source = row.Source,
            builtAt = row.BuiltAt,
            rowKey = row.RowKey,
            position = row.Position,
            name = row.Name,
            status = row.Status,
            sentence = row.Sentence,
            reasons = row.Reasons,
            suppressed = row.Suppressed,
            approved = row.Approved,
            corrections = row.Corrections,
        }),
    });
}).RequireAuthorization("Admin");

// SP-010: one refresh pass, run on demand. Admin-only, and it reports every source with the reason it was skipped, because a
// pass that quietly did nothing and a pass that is broken look the same without it. With Refresh:Enabled false it reads
// nothing at all and says so per source.
app.MapPost("/api/refresh", async (
    [FromServices] SanfBox.Application.Refresh.RefreshPass? pass,
    [FromServices] Func<CancellationToken, Task<IReadOnlyList<SanfBox.Application.Refresh.RefreshTarget>>>? targets,
    [FromServices] SanfBox.Application.Refresh.ReadingCache? reads,
    CancellationToken cancellationToken) =>
{
    if (pass is null || targets is null || reads is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة، فالقراءة الدورية مش متاحة." }, statusCode: 503);
    }

    // Through the shared entry point: the identity and the day's count are derived there, so this route and the worker
    // cannot end up reading under different accounts.
    var report = await SanfBox.Application.Refresh.RefreshRun
        .NowAsync(
            pass,
            reads,
            await targets(cancellationToken).ConfigureAwait(false),
            DateTimeOffset.UtcNow,
            cancellationToken)
        .ConfigureAwait(false);

    return Results.Ok(new
    {
        enabled = report.Enabled,
        refreshed = report.Refreshed,
        hits = report.Hits,
        failed = report.Failed,
        cleaned = report.Cleaned,
        elapsedMs = (long)report.Elapsed.TotalMilliseconds,
        refreshToHitRatio = Math.Round(report.RefreshToHitRatio, 2),
        count = report.Sources.Count,
        sources = report.Sources.Select(source => new
        {
            source = source.Source,
            decision = source.Decision.ToString(),
            refreshed = source.Refreshed,
            durationMs = (long)source.Duration.TotalMilliseconds,
            reason = source.Reason,
            retryAt = source.RetryAt,
        }),
    });
}).RequireAuthorization("Admin");

// SP-010: how fresh each field of one offer is, for the screen that has to say so. A field with no row is Unknown, which is
// a different answer from Stale, so the route returns the states rather than a single date for the row. It sits under the
// catalogue beside the offer it describes and resolves the account the same way: an id from the caller is not a permission,
// and an offer that is not this account's is a 404 rather than an empty list that would look like "nothing read yet".
app.MapGet("/api/catalogue/offers/{id}/freshness", async (
    string id,
    [FromServices] SanfBox.Application.Catalogue.IOfferStore? offers,
    [FromServices] SanfBox.Application.Catalogue.IOfferFieldFreshness? freshness,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (offers is null || freshness is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة، فحالة الحقول مش متاحة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var offer = await offers.FindOfferAsync(account, id, cancellationToken).ConfigureAwait(false);
    if (offer is null)
    {
        return Results.NotFound();
    }

    var states = await freshness.ReadAsync(offer.OfferId, cancellationToken).ConfigureAwait(false);

    return Results.Ok(new
    {
        offer = offer.OfferId,
        fields = states.Select(state => new
        {
            field = state.Field,
            state = state.State.ToString(),
            observedAt = state.ObservedAt,
            lastCheckedAt = state.LastCheckedAt,
        }),
    });
}).RequireAuthorization();

// SP-010: what is queued, what is running and what finished, for the screen that shows it. Admin-only, because it spans
// every account's work.
app.MapGet("/api/jobs", async (
    int? limit,
    [FromServices] SanfBox.Application.Jobs.IJobQueue? jobs,
    CancellationToken cancellationToken) =>
{
    if (jobs is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة، فالطابور مش موجود." }, statusCode: 503);
    }

    var list = await jobs.ListAsync(limit ?? 50, cancellationToken).ConfigureAwait(false);

    return Results.Ok(new
    {
        count = list.Count,
        jobs = list.Select(job => new
        {
            id = job.Id,
            kind = job.Kind,
            source = job.Source,
            status = job.Status,
            leaseOwner = job.LeaseOwner,
            leaseExpiresAt = job.LeaseExpiresAt,
            attempts = job.Attempts,
            progress = job.Progress,
            lastError = job.LastError,
        }),
    });
}).RequireAuthorization("Admin");

// The allowed list and the trial counter. Admin-only: the same rule as the keys.
app.MapGet("/api/accounts", async (
    [FromServices] SanfBox.Application.Accounts.IAccountStore? accounts,
    CancellationToken cancellationToken) =>
{
    if (accounts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var rows = await accounts.ListAsync(cancellationToken).ConfigureAwait(false);
    return Results.Ok(rows.Select(row => new
    {
        id = row.Id,
        email = row.Email,
        role = row.Role.ToString(),
        allowance = row.Allowance,
        used = row.Used,
        remaining = row.Remaining,
        hasPassword = !string.IsNullOrEmpty(row.PasswordHash),
        isActive = row.IsActive,
        lastSignInAt = row.LastSignInAt,
        createdAt = row.CreatedAt,
    }));
}).RequireAuthorization("Admin");

app.MapPost("/api/accounts", async (
    AllowAccountModel body,
    [FromServices] SanfBox.Application.Accounts.AccountService? service,
    CancellationToken cancellationToken) =>
{
    if (service is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var role = SanfBox.Api.RequestEnums.TryParseDefined<SanfBox.Application.Accounts.AccountRole>(body.Role, out var parsed)
        ? parsed
        : SanfBox.Application.Accounts.AccountRole.User;

    try
    {
        var account = await service.AllowAsync(body.Email, role, body.Allowance, cancellationToken).ConfigureAwait(false);
        return Results.Ok(new { id = account.Id, email = account.Email, role = account.Role.ToString(), allowance = account.Allowance, remaining = account.Remaining });
    }
    catch (ArgumentException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }
    catch (InvalidOperationException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }
}).RequireAuthorization("Admin");

app.MapPut("/api/accounts/{id}/allowance", async (
    string id,
    AllowanceModel body,
    [FromServices] SanfBox.Application.Accounts.IAccountStore? accounts,
    CancellationToken cancellationToken) =>
{
    if (accounts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    if (body.Allowance is null or < 0 or > 1_000_000)
    {
        return Results.BadRequest(new { error = "الحد لازم يكون من صفر لـ ١٠٠٠٠٠٠." });
    }

    var row = await accounts.FindByIdAsync(id, cancellationToken).ConfigureAwait(false);
    if (row is null)
    {
        return Results.NotFound(new { error = "الحساب ده مش موجود." });
    }

    // The owner has no counter, so there is no number to set: one row is enough to say so, and the same
    // answer the bulk action gives.
    if (row.Role == SanfBox.Application.Accounts.AccountRole.Owner)
    {
        return Results.BadRequest(new { error = "حساب المالك مش عليه كاونتر، فمفيش رقم يتحدد." });
    }

    await accounts.SetAllowanceAsync(id, body.Allowance.Value, cancellationToken).ConfigureAwait(false);
    row = (await accounts.FindByIdAsync(id, cancellationToken).ConfigureAwait(false))!;
    return Results.Ok(new { id = row.Id, allowance = row.Allowance, used = row.Used, remaining = row.Remaining });
}).RequireAuthorization("Admin");

app.MapPut("/api/accounts/{id}/role", async (
    string id,
    RoleModel body,
    [FromServices] SanfBox.Application.Accounts.IAccountStore? accounts,
    CancellationToken cancellationToken) =>
{
    if (accounts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    if (!SanfBox.Api.RequestEnums.TryParseDefined<SanfBox.Application.Accounts.AccountRole>(body.Role, out var role)
        || role == SanfBox.Application.Accounts.AccountRole.Owner)
    {
        return Results.BadRequest(new { error = "الدور ده مش متاح من هنا. المالك بيتحدد من الإعدادات." });
    }

    var before = await accounts.FindByIdAsync(id, cancellationToken).ConfigureAwait(false);
    if (before is null)
    {
        return Results.NotFound(new { error = "الحساب ده مش موجود." });
    }

    if (before.Role == SanfBox.Application.Accounts.AccountRole.Owner)
    {
        return Results.BadRequest(new { error = "حساب المالك مش بيتغير دوره." });
    }

    await accounts.SetRoleAsync(id, role, cancellationToken).ConfigureAwait(false);
    return Results.Ok(new { id, role = role.ToString() });
}).RequireAuthorization("Admin");

// The admin reset: clears the stored password, so the person's next sign-in sets a new one. No email
// needed, and the admin never learns the password.
app.MapPost("/api/accounts/{id}/reset-password", async (
    string id,
    [FromServices] SanfBox.Application.Accounts.IAccountStore? accounts,
    CancellationToken cancellationToken) =>
{
    if (accounts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var row = await accounts.FindByIdAsync(id, cancellationToken).ConfigureAwait(false);
    if (row is null)
    {
        return Results.NotFound(new { error = "الحساب ده مش موجود." });
    }

    await accounts.SetPasswordAsync(id, string.Empty, cancellationToken).ConfigureAwait(false);
    return Results.Ok(new { id, passwordCleared = true });
}).RequireAuthorization("Admin");

app.MapDelete("/api/accounts/{id}", async (
    string id,
    [FromServices] SanfBox.Application.Accounts.IAccountStore? accounts,
    CancellationToken cancellationToken) =>
{
    if (accounts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var removed = await accounts.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
    return removed
        ? Results.Ok(new { id, revoked = true })
        : Results.BadRequest(new { error = "الحساب ده مش موجود، أو إنه حساب المالك ومش بيتشال." });
}).RequireAuthorization("Admin");

// Stopping an account and removing it are two different things: a stop keeps the row, its counter and
// its history, and only closes the door. The owner is refused by both, server-side.
app.MapPost("/api/accounts/{id}/revoke", async (
    string id,
    [FromServices] SanfBox.Application.Accounts.IAccountStore? accounts,
    CancellationToken cancellationToken) =>
{
    if (accounts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var stopped = await accounts.SetActiveAsync(id, false, cancellationToken).ConfigureAwait(false);
    return stopped
        ? Results.Ok(new { id, isActive = false })
        : Results.BadRequest(new { error = "الحساب ده مش موجود، أو إنه حساب المالك ومش بيتوقف." });
}).RequireAuthorization("Admin");

app.MapPost("/api/accounts/{id}/reallow", async (
    string id,
    [FromServices] SanfBox.Application.Accounts.IAccountStore? accounts,
    CancellationToken cancellationToken) =>
{
    if (accounts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var restored = await accounts.SetActiveAsync(id, true, cancellationToken).ConfigureAwait(false);
    return restored
        ? Results.Ok(new { id, isActive = true })
        : Results.BadRequest(new { error = "الحساب ده مش موجود، أو إنه حساب المالك." });
}).RequireAuthorization("Admin");

// The access screen's bulk bar. One call for the whole selection, never a loop of single calls from the
// client, and the owner is refused here even if a client sends it.
app.MapPost("/api/accounts/bulk", async (
    BulkAccountsModel body,
    [FromServices] SanfBox.Application.Accounts.IAccountStore? accounts,
    CancellationToken cancellationToken) =>
{
    if (accounts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var action = (body.Action ?? string.Empty).Trim().ToLowerInvariant();
    if (action is not ("revoke" or "delete" or "allowance"))
    {
        return Results.BadRequest(new { error = "الإجراء لازم يكون revoke أو delete أو allowance." });
    }

    if (action == "allowance" && body.Allowance is null or < 0 or > 1_000_000)
    {
        return Results.BadRequest(new { error = "الكاونتر لازم يكون صفر أو أكتر." });
    }

    var ids = (body.Ids ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
    if (ids.Count == 0)
    {
        return Results.BadRequest(new { error = "اختار حساب واحد على الأقل." });
    }

    var rows = new List<SanfBox.Application.Accounts.AccountRecord>();
    foreach (var id in ids)
    {
        var row = await accounts.FindByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            continue;
        }

        // Nothing in a bulk action may touch the owner, whatever the client sent.
        if (row.Role == SanfBox.Application.Accounts.AccountRole.Owner)
        {
            return Results.BadRequest(new { error = "حساب المالك مش بيتوقف ومش بيتشال وكاونتره مش بيتغير. اقفل التحديد على غيره." });
        }

        rows.Add(row);
    }

    var applied = new List<string>();
    foreach (var row in rows)
    {
        var done = action switch
        {
            "revoke" => await accounts.SetActiveAsync(row.Id, false, cancellationToken).ConfigureAwait(false),
            "delete" => await accounts.DeleteAsync(row.Id, cancellationToken).ConfigureAwait(false),
            _ => await ApplyAllowanceAsync(accounts, row.Id, body.Allowance!.Value, cancellationToken).ConfigureAwait(false),
        };

        if (done)
        {
            applied.Add(row.Id);
        }
    }

    return Results.Ok(new { action, applied = applied.Count, skipped = ids.Count - applied.Count, ids = applied });
}).RequireAuthorization("Admin");

static async Task<bool> ApplyAllowanceAsync(
    SanfBox.Application.Accounts.IAccountStore accounts,
    string id,
    int allowance,
    CancellationToken cancellationToken)
{
    await accounts.SetAllowanceAsync(id, allowance, cancellationToken).ConfigureAwait(false);
    return true;
}

// How many posts the period he typed holds, asked on demand and answered cheaply: the counter stops at a
// hundred and says "at least", rather than reading a year of a busy channel before he has pressed anything.
app.MapGet("/api/channels/{handle}/count", async (
    string handle,
    int? days,
    SanfBox.Api.ChannelPostCounter counter,
    CancellationToken cancellationToken) =>
{
    if (!SanfBox.Domain.Channels.ChannelHandle.TryCreate(handle, out var channel, out var reason))
    {
        return Results.BadRequest(new { error = reason });
    }

    var counted = await counter.CountAsync(channel, days is > 0 and <= 3650 ? days.Value : 20, cancellationToken)
        .ConfigureAwait(false);

    return Results.Ok(new
    {
        estimated = counted.Estimated,
        postsPerDay = counted.PostsPerDay,
        atLeast = counted.AtLeast,
    });
}).RequireAuthorization().WithName("CountChannelPosts");

// What the running build is doing, so the screen can say which stage it is in and how far it has got.
// Stops a running build: the token the job watches is cancelled, so a closed page does not leave it running.
// A build belongs to the account that started it. Reading its progress or stopping it from another account answers
// 404, the same as a build that does not exist, so an id does not confirm that somebody else is building something.
app.MapPost("/api/packs/{id}/cancel", async (
    string id,
    SanfBox.Api.BuildProgressRegistry registry,
    [FromServices] SanfBox.Application.Jobs.IJobQueue? queue,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    // The build this process is running is stopped where it runs, and its job row follows from that.
    if (registry.OwnedBy(id, account) && registry.Cancel(id))
    {
        return Results.Ok(new { buildId = id, cancelled = true, where = "running" });
    }

    // Otherwise the record decides: a build queued or waiting - or one this process never saw, which is what a restart looks
    // like - is cancelled on its row, and only for the account that started it.
    if (queue is null)
    {
        return Results.Json(new { error = "مفيش بناء بالرقم ده." }, statusCode: 404);
    }

    var job = await queue.FindAsync(id, cancellationToken).ConfigureAwait(false);
    if (job is null || !string.Equals(job.AccountId, account, StringComparison.Ordinal))
    {
        return Results.Json(new { error = "مفيش بناء بالرقم ده." }, statusCode: 404);
    }

    // A build running under another process's lease is not something this process can stop by cancelling a token. Saying so is
    // the honest answer; reporting a cancel that did nothing is not.
    if (string.Equals(job.Status, "Running", StringComparison.OrdinalIgnoreCase))
    {
        return Results.Json(
            new { error = "البناء ده شغال في مكان تاني، ومقدرناش نوقفه من هنا. سيبه لحد ما يخلص، وبعدها ابدأه تاني لو محتاج.", status = job.Status },
            statusCode: StatusCodes.Status409Conflict);
    }

    var cancelled = await queue.CancelAsync(id, account, cancellationToken).ConfigureAwait(false);
    return cancelled
        ? Results.Ok(new { buildId = id, cancelled = true, where = "record" })
        : Results.Json(new { error = "البناء مش في حالة تسمح بالإلغاء.", status = job.Status }, statusCode: StatusCodes.Status409Conflict);
}).RequireAuthorization().WithName("CancelPack");

app.MapGet("/api/packs/progress/{id}", async (
    string id,
    SanfBox.Api.BuildProgressRegistry registry,
    [FromServices] SanfBox.Application.Jobs.IJobQueue? queue,
    [FromServices] TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    var account = AccountOf(http);
    var snapshot = registry.OwnedBy(id, account) ? registry.Read(id) : null;

    if (snapshot is not null)
    {
        return Results.Ok(SanfBox.Api.BuildProgressRegistry.Wire(snapshot));
    }

    // Nothing in memory: this process never saw the build, which is what a restart looks like. The job row is the record, and
    // it is only read for the account that started it - an id from the caller is not a permission.
    if (queue is null)
    {
        return Results.Json(new { error = "مفيش بناء بالرقم ده." }, statusCode: 404);
    }

    var job = await queue.FindAsync(id, cancellationToken).ConfigureAwait(false);
    if (job is null || !string.Equals(job.AccountId, account, StringComparison.Ordinal))
    {
        return Results.Json(new { error = "مفيش بناء بالرقم ده." }, statusCode: 404);
    }

    return Results.Ok(SanfBox.Api.BuildProgressRegistry.FromJob(job, clock.GetUtcNow()));
}).RequireAuthorization().WithName("PackProgress");

// The cache, in the open: what is stored, when it was built, which reader made it, and how big it is.
// Admin-only, because emptying it changes what every other person's next build does.
app.MapGet("/api/cache", async (
    [FromServices] SanfBox.Application.Suppliers.IPackCacheStore? cache,
    CancellationToken cancellationToken) =>
{
    if (cache is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة، فالكاش مش موجود." }, statusCode: 503);
    }

    var entries = await cache.ListAsync(cancellationToken).ConfigureAwait(false);
    return Results.Ok(entries.Select(entry => new
    {
        id = entry.Id,
        kind = entry.Kind.ToString(),
        source = entry.Value,
        builtAt = entry.BuiltAt,
        products = entry.ProductCount,
        reader = entry.Reader,
        docxBytes = entry.DocxBytes,
        pdfBytes = entry.PdfBytes,
        bytes = entry.DocxBytes + entry.PdfBytes,
    }));
}).RequireAuthorization("Admin").WithName("ListCache");

app.MapDelete("/api/cache/{id}", async (
    string id,
    [FromServices] SanfBox.Application.Suppliers.IPackCacheStore? cache,
    CancellationToken cancellationToken) =>
{
    if (cache is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة، فالكاش مش موجود." }, statusCode: 503);
    }

    await cache.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
    return Results.Ok(new { deleted = id });
}).RequireAuthorization("Admin").WithName("DeleteCacheEntry");

app.MapDelete("/api/cache", async (
    [FromServices] SanfBox.Application.Suppliers.IPackCacheStore? cache,
    CancellationToken cancellationToken) =>
{
    if (cache is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة، فالكاش مش موجود." }, statusCode: 503);
    }

    var removed = await cache.ClearAsync(cancellationToken).ConfigureAwait(false);
    return Results.Ok(new { cleared = removed });
}).RequireAuthorization("Admin").WithName("ClearCache");

// Which path a build takes, decided here and only here, so the line on the screen and the build itself
// cannot disagree. A key in the database or in configuration is enough; a model pick refines it.
// What the local reader can do here: the program, and each language the settings ask for. The screen says
// which of the two is missing, because a missing language and a missing program need different fixes.
app.MapGet("/api/ocr", async (SanfBox.Infrastructure.Images.ImageReaderOptions options, CancellationToken cancellationToken) =>
{
    var readiness = await new SanfBox.Infrastructure.Images.OcrProbe(options).CheckAsync(cancellationToken).ConfigureAwait(false);
    return Results.Ok(new
    {
        ready = readiness.Ready,
        binaryFound = readiness.BinaryFound,
        languages = readiness.Languages,
        missingLanguages = readiness.MissingLanguages,
        detail = readiness.Detail,
    });
}).RequireAuthorization().WithName("OcrReadiness");

app.MapGet("/api/packs/plan", async (IServiceProvider services, CancellationToken cancellationToken) =>
{
    var plan = await PackPlan.ResolveAsync(services, cancellationToken).ConfigureAwait(false);
    var vision = plan.Mode == SanfBox.Domain.Catalogue.PackMode.Vision;
    return Results.Ok(new
    {
        mode = vision ? "vision" : "ocr",
        provider = plan.Provider,
        model = vision ? plan.Model : null,
    });
}).RequireAuthorization().WithName("PackPlan");

// Every build request is logged on the way in and on the way out, with its status and its duration: a
// request that never reaches the handler (a 401, a 403, a body that does not bind) shows up here as such.
app.Use(async (context, next) =>
{
    if (!context.Request.Path.StartsWithSegments("/api/packs", StringComparison.OrdinalIgnoreCase))
    {
        await next(context).ConfigureAwait(false);
        return;
    }

    var log = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("SanfBox.Requests");
    var started = System.Diagnostics.Stopwatch.StartNew();
    log.LogInformation("{Method} {Path} received", context.Request.Method, context.Request.Path);

    try
    {
        await next(context).ConfigureAwait(false);
    }
    catch (Exception error)
    {
        log.LogError(error, "{Method} {Path} threw before a result was written", context.Request.Method, context.Request.Path);
        throw;
    }

    log.LogInformation(
        "{Method} {Path} answered {Status} in {Elapsed} ms",
        context.Request.Method,
        context.Request.Path,
        context.Response.StatusCode,
        started.ElapsedMilliseconds);
});

// A build is started, not performed: the answer is the build's id, and the work runs behind it. A client
// timeout, a proxy or a closed tab can no longer end a build that was still reading.
app.MapPost("/api/packs", async (
    BuildPackRequestModel request,
    SanfBox.Api.BuildJobs jobs,
    IServiceProvider services,
    [FromServices] SanfBox.Application.Settings.IAccountUsageStore? usage,
    [FromServices] SanfBox.Application.Suppliers.IPackCacheStore? cache,
    [FromServices] IConfiguration configuration,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    var requestLog = services.GetRequiredService<ILoggerFactory>().CreateLogger("SanfBox.PackBuild");
    requestLog.LogInformation(
        "Build request reached the handler: channel={Channel} store={Store} days={Days} maxPosts={MaxPosts} buildId={BuildId}",
        request.Channel,
        request.Store,
        request.Days,
        request.MaxPosts,
        request.BuildId);

    if (string.IsNullOrWhiteSpace(request.Channel) && string.IsNullOrWhiteSpace(request.Store))
    {
        return Results.Json(new { error = "اكتب اسم القناة أو لينك المتجر الأول." }, statusCode: StatusCodes.Status400BadRequest);
    }

    // A store address that points at this machine or a private network is refused here, with the reason, before
    // any job exists. The reader checks every hop as well; this is the answer the person can act on.
    if (!string.IsNullOrWhiteSpace(request.Store)
        && Uri.TryCreate(request.Store, UriKind.Absolute, out var storeAddress)
        && SanfBox.Infrastructure.Sources.EgressGuard.Refuse(storeAddress) is { } refusal)
    {
        return Results.Json(new { error = refusal }, statusCode: StatusCodes.Status400BadRequest);
    }

    var accountId = http.User.FindFirstValue(ClaimTypes.NameIdentifier);

    // The directory decides, not only the screen: a supplier an admin hid, or a source they denied or paused, stops the
    // build here with a sentence the person can act on. Both ways a build can name a source are checked, and each key
    // comes from the same parser the build itself uses, so a spelling the build accepts cannot look up nothing here.
    var buildKeys = new List<string>();

    if (services.GetService<SanfBox.Application.Suppliers.ISupplierDirectory>() is { } directory)
    {
        var keys = buildKeys;

        if (!string.IsNullOrWhiteSpace(request.Channel))
        {
            if (!SanfBox.Domain.Suppliers.SourceIdentity.TryChannelKey(request.Channel, out var channelKey, out var channelReason))
            {
                // Not a channel at all: the build could not read it either, and "unknown source" would be a lie.
                return Results.Json(new { error = channelReason }, statusCode: StatusCodes.Status400BadRequest);
            }

            keys.Add(channelKey);
        }

        if (!string.IsNullOrWhiteSpace(request.Store))
        {
            if (!SanfBox.Domain.Suppliers.SourceIdentity.TryWebsiteKey(request.Store, out var websiteKey, out var websiteReason))
            {
                return Results.Json(new { error = websiteReason }, statusCode: StatusCodes.Status400BadRequest);
            }

            keys.Add(websiteKey);
        }

        foreach (var key in keys)
        {
            var entry = await directory.FindBySourceAsync(key, cancellationToken).ConfigureAwait(false);
            if (entry is null)
            {
                continue;
            }

            if (entry.Visibility != SanfBox.Domain.Suppliers.SupplierVisibility.Visible)
            {
                return Results.Json(new { error = "المورد ده مقفول في الدليل، فمش هينفع نبني منه. رجّع ظهوره الأول." }, statusCode: StatusCodes.Status400BadRequest);
            }

            var source = entry.Sources.FirstOrDefault(candidate => string.Equals(candidate.IdentityKey, key, StringComparison.Ordinal));
            if (source is not null && !source.ReadableBy(accountId))
            {
                return Results.Json(new { error = "المصدر ده موقوف أو مرفوض، فمش هنقراه. راجع حالته في الدليل الأول." }, statusCode: StatusCodes.Status400BadRequest);
            }
        }
    }

    // The caps are finite: a request for ten years or a hundred thousand posts is answered with the ceiling the tool
    // works inside, not attempted.
    if (!SanfBox.Domain.Posts.PackLimits.TryNormalise(request.Days, request.MaxPosts, out var windowDays, out var maxPosts, out var limitsRefusal))
    {
        return Results.Json(new { error = limitsRefusal }, statusCode: StatusCodes.Status400BadRequest);
    }

    // The source ceiling, checked before a slot is taken so a refused build does not hold one while it is refused.
    if (accountId is not null
        && await SourceCeilingAsync(cache, accountId, buildKeys, QuotasOf(configuration).Sources, cancellationToken).ConfigureAwait(false) is { } sourceRefused)
    {
        return sourceRefused;
    }

    // One build slot, taken before any work starts. The release is not here: a queued build gives its slot back when the worker settles
    // it, and a build that runs in this process gives it back in BuildJobs' finally - both named where they happen, because a slot
    // released only on the happy path is an account that loses allowance on its first failure.
    var buildRefused = await TakeBuildSlotAsync(http, usage, QuotasOf(configuration).ParallelBuilds, services.GetRequiredService<TimeProvider>(), cancellationToken).ConfigureAwait(false);
    if (buildRefused is not null)
    {
        return buildRefused;
    }

    try
    {
        // The build is a job before it is work: the id the screen polls is the job's own id, so the queue's row is the record
        // a restart leaves behind and the progress route can answer from it when the in-memory registry has nothing.
        var queue = services.GetService<SanfBox.Application.Jobs.IJobQueue>();

        // No queue, no worker: a deployment without a database has nothing that could ever lease this job, so the request runs
        // the build itself exactly as it always did. This is the only place a build still starts inside a request, and it is the
        // one case where the alternative is a build that never runs.
        if (queue is null)
        {
            var started = jobs.Start(new SanfBox.Api.BuildJobs.BuildRequest(
                request.Channel,
                request.Store,
                windowDays,
                maxPosts,
                request.ReadPictures ?? true,
                request.Force ?? false,
                request.BuildId,
                accountId));

            requestLog.LogInformation("Build {BuildId} accepted and started in this process (no queue configured)", started);
            return Results.Json(new { buildId = started, status = "running" }, statusCode: StatusCodes.Status202Accepted);
        }

        // With a queue the request is a submitter: it writes the job and answers with its id. The worker leases it, runs it, and
        // settles it, so a restart mid-build leaves work that comes back instead of work that is lost.
        var id = await queue
            .EnqueueAsync(
                "build",
                string.IsNullOrWhiteSpace(request.Store) ? (request.Channel ?? string.Empty) : request.Store!,
                accountId,
                System.Text.Json.JsonSerializer.Serialize(request),
                cancellationToken)
            .ConfigureAwait(false);

        requestLog.LogInformation("Build {BuildId} accepted and queued for the worker", id);
        return Results.Json(new { buildId = id, status = "running" }, statusCode: StatusCodes.Status202Accepted);
    }
    catch (Exception error)
    {
        // A build that never started has no job and no worker to give its slot back, so the refusal path returns it here.
        if (usage is not null && AccountOf(http) is { } refusedAccount)
        {
            await usage.ReleaseAsync(refusedAccount, SanfBox.Application.Settings.AccountUsageWindow.Build, CancellationToken.None).ConfigureAwait(false);
        }

        // Even a failure to start answers with a sentence, and the sentence is logged with its stack.
        requestLog.LogError(error, "Build could not be started");
        return Results.Json(
            new { error = "البناء مبدأش: " + error.GetType().Name + " — " + error.Message },
            statusCode: StatusCodes.Status500InternalServerError);
    }
}).RequireAuthorization().WithName("CreatePack");

// A supplier's own download action: the same build, from the supplier's own row, and the same counter.
// The files come back as the two links the build screen already hands out.
app.MapPost("/api/suppliers/{id}/download", async (
    string id,
    [FromServices] SanfBox.Application.Suppliers.ISupplierStore? suppliers,
    BuildSanfBoxHandler channelHandler,
    BuildStorePackHandler storeHandler,
    PackStore store,
    IServiceProvider services,
    HttpContext http,
    [FromServices] SanfBox.Application.Accounts.IAccountStore? accounts,
    [FromServices] SanfBox.Application.Settings.IAccountUsageStore? usage,
    [FromServices] SanfBox.Application.Suppliers.IPackCacheStore? cache,
    [FromServices] IConfiguration configuration,
    TimeProvider clock,
    CancellationToken cancellationToken) =>
{
    if (suppliers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    // The ceilings come first, in the same order as the form route: a refusal never holds a slot, rather than holding one and releasing it.
    if (await suppliers.FindAsync(id, cancellationToken).ConfigureAwait(false) is { } supplierForCeilings
        && AccountOf(http) is { } builderAccount
        && !string.IsNullOrWhiteSpace(supplierForCeilings.Value)
        && await SourceCeilingAsync(cache, builderAccount, [SourceKeyOf(supplierForCeilings.Kind, supplierForCeilings.Value)], QuotasOf(configuration).Sources, cancellationToken).ConfigureAwait(false) is { } sourceRefused)
    {
        return sourceRefused;
    }

    var buildRefused = await TakeBuildSlotAsync(http, usage, QuotasOf(configuration).ParallelBuilds, clock, cancellationToken).ConfigureAwait(false);
    if (buildRefused is not null)
    {
        return buildRefused;
    }

    try
    {
        return await SupplierDownloadAsync(id, suppliers, channelHandler, storeHandler, store, services, http, accounts, cache, QuotasOf(configuration).Sources, cancellationToken).ConfigureAwait(false);
    }
    finally
    {
        // This build runs inside the request, so its slot is given back when the request ends, however it ended.
        if (usage is not null && AccountOf(http) is { } releasedAccount)
        {
            await usage.ReleaseAsync(releasedAccount, SanfBox.Application.Settings.AccountUsageWindow.Build, CancellationToken.None).ConfigureAwait(false);
        }
    }
}).RequireAuthorization();

/// <summary>The supplier's own download: the build from the supplier's row, answered as the two links the build screen hands out.</summary>
static async Task<IResult> SupplierDownloadAsync(
    string id,
    SanfBox.Application.Suppliers.ISupplierStore suppliers,
    BuildSanfBoxHandler channelHandler,
    BuildStorePackHandler storeHandler,
    PackStore store,
    IServiceProvider services,
    HttpContext http,
    SanfBox.Application.Accounts.IAccountStore? accounts,
    SanfBox.Application.Suppliers.IPackCacheStore? cache,
    int sourcesLimit,
    CancellationToken cancellationToken)
{
    var supplier = await suppliers.FindAsync(id, cancellationToken).ConfigureAwait(false);
    if (supplier is null)
    {
        return Results.NotFound(new { error = "المورد ده مش موجود." });
    }

    var isChannel = supplier.Kind == SanfBox.Application.Suppliers.SupplierKind.TelegramChannel;

    var outcome = await PackBuild
        .RunAsync(
            isChannel ? supplier.Value : null,
            isChannel ? null : supplier.Value,
            365,
            20000,
            readPictures: true,
            force: false,
            buildId: null,
            channelHandler,
            storeHandler,
            store,
            services,
            http.User.FindFirstValue(ClaimTypes.NameIdentifier),
            accounts,
            cancellationToken)
        .ConfigureAwait(false);

    return outcome.Error is null
        ? Results.Ok(outcome.Summary)
        : Results.Json(new { error = outcome.Error }, statusCode: outcome.Status);
}

// The admin screen's Providers section. A stored credential is shown as its masked tail and never as
// the value: the API has no route that returns a secret, by design.
app.MapGet("/api/providers", async ([FromServices] IProviderCredentialStore? credentials, CancellationToken cancellationToken) =>
{
    if (credentials is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة، فمفاتيح البروفايدرز مش هتتحفظ. ظبّط ConnectionStrings:SanfBox، Security:MasterKey، وبعدها شغّل sanfbox --check-secrets." }, statusCode: 503);
    }

    var stored = await credentials.ListAsync(cancellationToken).ConfigureAwait(false);
    return Results.Ok(stored.Select(state => new { provider = state.Provider, maskedTail = state.MaskedTail, selectedModel = state.SelectedModel, updatedAt = state.UpdatedAt }));
}).RequireAuthorization("Admin");

// The last thing a vision provider answered, for the admin screen only. A 404 here means the model that was
// picked does not exist at that provider: that is a configuration problem, and it is fixed here, not by the
// merchant whose pack came out from the post text.
app.MapGet("/api/providers/problem", (SanfBox.Api.ProviderProblems problems) =>
{
    // Who answered and how, and nothing else: the provider's own words are in the log, and a response body is
    // read by people.
    var problem = problems.Latest();
    return problem is null
        ? Results.Ok(new { reader = (string?)null, status = (int?)null, at = (DateTimeOffset?)null })
        : Results.Ok(new { reader = problem.Reader, status = problem.Status, at = problem.At });
}).RequireAuthorization("Admin");

// What the provider actually offers, asked with the key that was saved. Each entry says whether it
// reads pictures, and the answer says whether the list is live or the documented one.
app.MapGet("/api/providers/{provider}/models", async (
    string provider,
    SanfBox.Application.Ports.IModelCatalogue catalogue,
    CancellationToken cancellationToken) =>
{
    if (!SanfBox.Application.Configuration.SecretCatalog.ProviderNames.Contains(provider, StringComparer.OrdinalIgnoreCase))
    {
        return Results.BadRequest(new { error = "البروفايدر ده مش معروف." });
    }

    var models = await catalogue.ListAsync(provider.ToLowerInvariant(), cancellationToken).ConfigureAwait(false);
    return Results.Ok(models.Select(model => new
    {
        id = model.Id,
        label = model.Label,
        supportsVision = model.SupportsVision,
        source = model.Source == SanfBox.Application.Ports.ModelListSource.Live ? "live" : "documented",
    }));
}).RequireAuthorization("Admin");

app.MapPut("/api/providers/{provider}", async (
    string provider,
    ProviderSecretModel body,
    [FromServices] IProviderCredentialStore? credentials,
    SanfBox.Api.ProviderProblems problems,
    CancellationToken cancellationToken) =>
{
    if (credentials is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة، فمفاتيح البروفايدرز مش هتتحفظ. ظبّط ConnectionStrings:SanfBox، Security:MasterKey، وبعدها شغّل sanfbox --check-secrets." }, statusCode: 503);
    }

    if (!SanfBox.Application.Configuration.SecretCatalog.ProviderNames.Contains(provider, StringComparer.OrdinalIgnoreCase))
    {
        return Results.BadRequest(new { error = "البروفايدر ده مش معروف." });
    }

    if (string.IsNullOrWhiteSpace(body.Secret) || body.Secret.Length < 8)
    {
        return Results.BadRequest(new { error = "ده مش شكل مفتاح." });
    }

    await credentials.SaveAsync(provider, body.Secret.Trim(), cancellationToken).ConfigureAwait(false);
    problems.Clear();
    var saved = await credentials.ListAsync(cancellationToken).ConfigureAwait(false);
    var row = saved.First(state => state.Provider == provider.ToLowerInvariant());
    return Results.Ok(new { provider = row.Provider, maskedTail = row.MaskedTail, updatedAt = row.UpdatedAt });
}).RequireAuthorization("Admin");

// The model he picked for a provider. The choice is checked against the list the provider actually
// offers, so a model that is not in it cannot be stored by hand.
app.MapPut("/api/providers/{provider}/model", async (
    string provider,
    ModelChoiceModel body,
    [FromServices] IProviderCredentialStore? credentials,
    [FromServices] SanfBox.Application.Ports.IModelCatalogue catalogue,
    CancellationToken cancellationToken) =>
{
    if (credentials is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة، فالموديل مش هيتحفظ." }, statusCode: 503);
    }

    if (!SanfBox.Application.Configuration.SecretCatalog.ProviderNames.Contains(provider, StringComparer.OrdinalIgnoreCase))
    {
        return Results.BadRequest(new { error = "البروفايدر ده مش معروف." });
    }

    var name = provider.ToLowerInvariant();
    if (string.IsNullOrWhiteSpace(body.Model))
    {
        return Results.BadRequest(new { error = "اختار موديل الأول." });
    }

    var models = await catalogue.ListAsync(name, cancellationToken).ConfigureAwait(false);
    var chosen = models.FirstOrDefault(model => string.Equals(model.Id, body.Model.Trim(), StringComparison.OrdinalIgnoreCase));
    if (chosen is null)
    {
        return Results.BadRequest(new { error = "الموديل ده مش من ضمن اللي البروفايدر بيعرضه." });
    }

    await credentials.SaveSelectedModelAsync(name, chosen.Id, cancellationToken).ConfigureAwait(false);
    var stored = await credentials.ListAsync(cancellationToken).ConfigureAwait(false);
    var row = stored.FirstOrDefault(state => state.Provider == name);
    return Results.Ok(new { provider = name, selectedModel = row?.SelectedModel, supportsVision = chosen.SupportsVision });
}).RequireAuthorization("Admin");

// The email provider and the reset template. Admin-only, and the secret only ever comes back masked.
app.MapGet("/api/email/providers", async (
    [FromServices] SanfBox.Application.Email.IEmailSettingsStore? email,
    CancellationToken cancellationToken) =>
{
    if (email is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var rows = await email.ListAsync(cancellationToken).ConfigureAwait(false);
    return Results.Ok(rows.Select(row => new
    {
        id = row.Id,
        kind = row.Kind == SanfBox.Application.Email.EmailProviderKind.Smtp ? "smtp" : "token",
        name = row.Name,
        host = row.Host,
        port = row.Port,
        userName = row.UserName,
        fromAddress = row.FromAddress,
        hasSecret = row.HasSecret,
        maskedTail = row.MaskedTail,
        isActive = row.IsActive,
        updatedAt = row.UpdatedAt,
    }));
}).RequireAuthorization("Admin");

app.MapGet("/api/email/last-sent", async (
    [FromServices] SanfBox.Application.Email.IOutboundEmailLog? log,
    CancellationToken cancellationToken) =>
{
    if (log is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var last = await log.LatestAsync(cancellationToken).ConfigureAwait(false);
    return Results.Ok(last is null ? null : new { recipient = last.Recipient, subject = last.Subject, sentAt = last.SentAt });
}).RequireAuthorization("Admin");

app.MapPut("/api/email/providers", async (
    EmailProviderModel body,
    [FromServices] SanfBox.Application.Email.IEmailSettingsStore? email,
    CancellationToken cancellationToken) =>
{
    if (email is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبططة." }, statusCode: 503);
    }

    var kind = string.Equals(body.Kind, "token", StringComparison.OrdinalIgnoreCase)
        ? SanfBox.Application.Email.EmailProviderKind.ApiToken
        : SanfBox.Application.Email.EmailProviderKind.Smtp;

    if (string.IsNullOrWhiteSpace(body.Name) || string.IsNullOrWhiteSpace(body.FromAddress))
    {
        return Results.BadRequest(new { error = "اكتب اسم للإيميل وعنوان المرسل." });
    }

    if (kind == SanfBox.Application.Email.EmailProviderKind.Smtp && string.IsNullOrWhiteSpace(body.Host))
    {
        return Results.BadRequest(new { error = "السيرفر مطلوب للإيميل من نوع SMTP." });
    }

    var saved = await email.SaveAsync(
        new SanfBox.Application.Email.EmailSettingsDraft(
            kind,
            body.Name,
            body.Host,
            body.Port,
            body.UserName,
            body.Secret,
            body.FromAddress,
            body.IsActive ?? true),
        cancellationToken).ConfigureAwait(false);

    return Results.Ok(new { id = saved.Id, name = saved.Name, isActive = saved.IsActive, maskedTail = saved.MaskedTail });
}).RequireAuthorization("Admin");

app.MapDelete("/api/email/providers/{id}", async (
    string id,
    [FromServices] SanfBox.Application.Email.IEmailSettingsStore? email,
    CancellationToken cancellationToken) =>
{
    if (email is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var removed = await email.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
    return removed ? Results.Ok(new { id, removed = true }) : Results.NotFound(new { error = "الإيميل ده مش موجود." });
}).RequireAuthorization("Admin");

app.MapGet("/api/email/template", async (
    [FromServices] SanfBox.Application.Email.IEmailTemplateStore? templates,
    CancellationToken cancellationToken) =>
{
    if (templates is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var template = await templates.GetAsync(cancellationToken).ConfigureAwait(false);
    return Results.Ok(new
    {
        subject = template.Subject,
        body = template.Body,
        buttonLabel = template.ButtonLabel,
        placeholders = SanfBox.Application.Email.EmailTemplate.Placeholders,
    });
}).RequireAuthorization("Admin");

app.MapPut("/api/email/template", async (
    EmailTemplateModel body,
    [FromServices] SanfBox.Application.Email.IEmailTemplateStore? templates,
    CancellationToken cancellationToken) =>
{
    if (templates is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    if (string.IsNullOrWhiteSpace(body.Subject) || string.IsNullOrWhiteSpace(body.Body))
    {
        return Results.BadRequest(new { error = "الموضوع والنص مطلوبين." });
    }

    var saved = await templates
        .SaveAsync(new SanfBox.Application.Email.EmailTemplate(body.Subject, body.Body, body.ButtonLabel ?? "اختار كلمة سر جديدة"), cancellationToken)
        .ConfigureAwait(false);

    return Results.Ok(new { subject = saved.Subject, buttonLabel = saved.ButtonLabel });
}).RequireAuthorization("Admin");

// Suppliers. Reads are open to any signed-in account; writes carry the Admin policy.
app.MapGet("/api/suppliers", async (
    string? kind,
    string? tag,
    string? q,
    [FromServices] SanfBox.Application.Suppliers.ISupplierStore? suppliers,
    CancellationToken cancellationToken) =>
{
    if (suppliers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    SanfBox.Application.Suppliers.SupplierKind? wanted = null;
    if (!string.IsNullOrWhiteSpace(kind))
    {
        if (!TryParseKind(kind, out var parsed))
        {
            return Results.BadRequest(new { error = "نوع المورد لازم يكون telegram أو website." });
        }

        wanted = parsed;
    }

    var rows = await suppliers.ListAsync(wanted, tag, q, cancellationToken).ConfigureAwait(false);
    return Results.Ok(rows.Select(SupplierView));
}).RequireAuthorization();

app.MapGet("/api/suppliers/{id}", async (
    string id,
    [FromServices] SanfBox.Application.Suppliers.ISupplierStore? suppliers,
    CancellationToken cancellationToken) =>
{
    if (suppliers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var row = await suppliers.FindAsync(id, cancellationToken).ConfigureAwait(false);
    return row is null ? Results.NotFound(new { error = "المورد ده مش موجود." }) : Results.Ok(SupplierView(row));
}).RequireAuthorization();

// The contacts a supplier's page published, as the newest reading found them. Two empty answers, not one: a supplier that
// was read and publishes nothing is a different fact from a supplier nobody has read yet, and the second is a reason to go
// read rather than a dead end. The link is built here from the stored value, so no screen composes one - and the same is
// true of the message a person types: `?text=` comes back as each contact's `compose` link, encoded in the one place the
// digits are, so the browser never re-derives the trunk-zero rule.
app.MapGet("/api/suppliers/{id}/contacts", async (
    string id,
    string? text,
    [FromServices] SanfBox.Application.Suppliers.ISupplierStore? suppliers,
    [FromServices] SanfBox.Application.Suppliers.ISupplierContactStore? contacts,
    CancellationToken cancellationToken) =>
{
    if (suppliers is null || contacts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var supplier = await suppliers.FindAsync(id, cancellationToken).ConfigureAwait(false);
    if (supplier is null)
    {
        return Results.NotFound(new { error = "المورد ده مش موجود." });
    }

    var reading = await contacts.ReadAsync(id, cancellationToken).ConfigureAwait(false);
    var typed = await contacts.TypedAsync(id, cancellationToken).ConfigureAwait(false);

    // A contact somebody recorded by hand sits beside what the page published, marked with where it came from: the two are both ways to reach
    // this supplier, and the operator needs to know which is which when one of them stops working.
    var published = (reading?.Contacts ?? []).Select(contact => new
    {
        kind = contact.Kind.ToString(),
        value = contact.Value,
        origin = "published",
        recordedBy = (string?)null,
        recordedAt = (DateTimeOffset?)null,
        link = SanfBox.Domain.Channels.ContactLink.For(contact),
        compose = SanfBox.Domain.Channels.ContactLink.Compose(contact, text),
    });

    var recorded = typed.Select(contact => new
    {
        kind = contact.Contact.Kind.ToString(),
        value = contact.Contact.Value,
        origin = "typed",
        recordedBy = (string?)contact.RecordedBy,
        recordedAt = (DateTimeOffset?)contact.RecordedAt,
        link = SanfBox.Domain.Channels.ContactLink.For(contact.Contact),
        compose = SanfBox.Domain.Channels.ContactLink.Compose(contact.Contact, text),
    });

    var all = published.Concat(recorded).ToList();

    // "Never read and nothing recorded" is different from "read and it publishes none", and both are different from having contacts.
    var state = reading is null
        ? (all.Count == 0 ? "never-read" : "typed-only")
        : "read";

    return Results.Ok(new
    {
        supplierId = id,
        state,
        readAt = reading?.ReadAt,
        source = reading?.SourceReference,
        contacts = all,
    });
}).RequireAuthorization().WithName("SupplierContacts");

// A contact the operator records by hand. Validated by the one rule in the domain, stored with who recorded it and when, and never
// replacing what a page published - a supplier whose page prints no number may still be reachable through one the operator knows.
app.MapPost("/api/suppliers/{id}/contacts", async (
    string id,
    TypedContactModel body,
    [FromServices] SanfBox.Application.Suppliers.ISupplierStore? suppliers,
    [FromServices] SanfBox.Application.Suppliers.ISupplierContactStore? contacts,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (suppliers is null || contacts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var supplier = await suppliers.FindAsync(id, cancellationToken).ConfigureAwait(false);
    if (supplier is null)
    {
        return Results.NotFound(new { error = "المورد ده مش موجود." });
    }

    if (!TryParseContactKind(body.Kind, out var kind))
    {
        return Results.BadRequest(new { error = "نوع جهة الاتصال لازم يكون phone أو whatsapp أو email أو username أو website أو other." });
    }

    if (!SanfBox.Domain.Channels.ContactValue.TryNormalise(kind, body.Value, out var value, out var reason))
    {
        return Results.BadRequest(new { error = reason });
    }

    var contact = new SanfBox.Domain.Channels.SupplierContact(kind, value);
    await contacts.AddTypedAsync(id, contact, account, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);

    return Results.Ok(new
    {
        supplierId = id,
        kind = kind.ToString(),
        value,
        origin = "typed",
        recordedBy = account,
        link = SanfBox.Domain.Channels.ContactLink.For(contact),
        compose = SanfBox.Domain.Channels.ContactLink.Compose(contact, null),
    });
}).RequireAuthorization("Admin").WithName("RecordSupplierContact");

// Removing one recorded by hand. A published contact is not removable here: the next read of the page would put it back, and pretending
// otherwise would let the screen say it was gone while the record still carried it.
app.MapDelete("/api/suppliers/{id}/contacts/{kind}/{value}", async (
    string id,
    string kind,
    string value,
    [FromServices] SanfBox.Application.Suppliers.ISupplierContactStore? contacts,
    CancellationToken cancellationToken) =>
{
    if (contacts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    if (!TryParseContactKind(kind, out var parsed))
    {
        return Results.BadRequest(new { error = "نوع جهة الاتصال مش معروف." });
    }

    var removed = await contacts.RemoveTypedAsync(id, parsed, value, cancellationToken).ConfigureAwait(false);
    return removed
        ? Results.Ok(new { supplierId = id, removed = true })
        : Results.NotFound(new { error = "جهة الاتصال دي مش موجودة، أو إنها جاية من قراءة الصفحة مش من إيدك." });
}).RequireAuthorization("Admin").WithName("RemoveSupplierContact");

app.MapPost("/api/suppliers", async (
    SupplierModel body,
    HttpContext http,
    [FromServices] SanfBox.Application.Suppliers.ISupplierStore? suppliers,
    CancellationToken cancellationToken) =>
{
    if (suppliers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    if (!TryParseKind(body.Kind, out var kind))
    {
        return Results.BadRequest(new { error = "نوع المورد لازم يكون telegram أو website." });
    }

    if (string.IsNullOrWhiteSpace(body.Title))
    {
        return Results.BadRequest(new { error = "اكتب اسم للمورد." });
    }

    // The supplier's own value and a directory source's value are canonicalised by the same function, so the two
    // entry points cannot disagree about what a handle or a shop address is written as.
    var sourceKind = kind == SanfBox.Application.Suppliers.SupplierKind.TelegramChannel
        ? SanfBox.Domain.Suppliers.SourceKind.TelegramChannel
        : SanfBox.Domain.Suppliers.SourceKind.Website;
    if (!SanfBox.Domain.Suppliers.SourceIdentity.TryCanonical(sourceKind, body.Value, out var value, out var reason))
    {
        return Results.BadRequest(new { error = reason });
    }

    try
    {
        var created = await suppliers
            .CreateAsync(kind, value, body.Title.Trim(), body.Tags ?? [], http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty, cancellationToken)
            .ConfigureAwait(false);
        return Results.Ok(SupplierView(created));
    }
    catch (Microsoft.EntityFrameworkCore.DbUpdateException)
    {
        return Results.Conflict(new { error = "المورد ده متضاف قبل كده." });
    }
}).RequireAuthorization("Admin");

app.MapPut("/api/suppliers/{id}", async (
    string id,
    SupplierModel body,
    [FromServices] SanfBox.Application.Suppliers.ISupplierStore? suppliers,
    CancellationToken cancellationToken) =>
{
    if (suppliers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    if (string.IsNullOrWhiteSpace(body.Title))
    {
        return Results.BadRequest(new { error = "اكتب اسم للمورد." });
    }

    var updated = await suppliers.UpdateAsync(id, body.Title.Trim(), body.Tags ?? [], cancellationToken).ConfigureAwait(false);
    return updated is null ? Results.NotFound(new { error = "المورد ده مش موجود." }) : Results.Ok(SupplierView(updated));
}).RequireAuthorization("Admin");

app.MapDelete("/api/suppliers/{id}", async (
    string id,
    [FromServices] SanfBox.Application.Suppliers.ISupplierStore? suppliers,
    [FromServices] SanfBox.Application.Suppliers.ISupplierDirectory? directory,
    CancellationToken cancellationToken) =>
{
    if (suppliers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    // A supplier that has been hidden, denied or edited has a trail. Deleting it would take that trail with it,
    // so the delete is refused while history exists; hiding it is the reversible way to take it out of the way.
    if (directory is not null)
    {
        var trail = await directory.AuditAsync(id, cancellationToken).ConfigureAwait(false);
        if (trail.Count > 0)
        {
            return Results.Json(
                new { error = "المورد ده ليه سجل تغييرات، فمش بنمسحه. اقفله بالظهور بدل المسح." },
                statusCode: StatusCodes.Status409Conflict);
        }
    }

    try
    {
        var removed = await suppliers.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
        return removed ? Results.Ok(new { id, removed = true }) : Results.NotFound(new { error = "المورد ده مش موجود." });
    }
    catch (DbUpdateException)
    {
        // The database holds the same rule as the check above, so a row that appeared in between is a refusal too.
        return Results.Json(
            new { error = "المورد ده ليه سجل تغييرات، فمش بنمسحه. اقفله بالظهور بدل المسح." },
            statusCode: StatusCodes.Status409Conflict);
    }
}).RequireAuthorization("Admin");

// The directory: every supplier with its sources, and the controls an admin has over them. These controls are
// enforced here, where a build asks, not only on a screen: hiding a supplier or denying a source changes what
// may be read.
app.MapGet("/api/directory", async (
    [FromServices] SanfBox.Application.Suppliers.ISupplierDirectory? directory,
    bool? visible,
    CancellationToken cancellationToken) =>
{
    if (directory is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var entries = await directory.ListAsync(visible ?? false, cancellationToken).ConfigureAwait(false);
    return Results.Ok(entries.Select(DirectoryView));
}).RequireAuthorization("Admin");

app.MapPost("/api/directory/{id}/sources", async (
    string id,
    DirectorySourceModel body,
    [FromServices] SanfBox.Application.Suppliers.ISupplierDirectory? directory,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (directory is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    if (!SanfBox.Api.RequestEnums.TryParseDefined<SanfBox.Domain.Suppliers.SourceKind>(body.Kind, out var kind))
    {
        return Results.BadRequest(new { error = "نوع المصدر مش معروف." });
    }

    if (!SanfBox.Api.RequestEnums.TryParseDefined<SanfBox.Domain.Suppliers.SourceStatus>(body.Status ?? "Proposed", out var status))
    {
        return Results.BadRequest(new { error = "حالة المصدر مش معروفة." });
    }

    var source = await directory
        .AddSourceAsync(id, kind, body.Value, status, body.ProposedBy, Actor(http), body.Reason, cancellationToken)
        .ConfigureAwait(false);

    return source is null
        ? Results.BadRequest(new { error = "المصدر ده مش صالح، أو المورد مش موجود." })
        : Results.Ok(new { kind = source.Kind.ToString(), value = source.Value, status = source.Status.ToString(), identityKey = source.IdentityKey });
}).RequireAuthorization("Admin");

app.MapPost("/api/directory/{id}/source-status", async (
    string id,
    DirectorySourceStatusModel body,
    [FromServices] SanfBox.Application.Suppliers.ISupplierDirectory? directory,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (directory is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    if (!SanfBox.Api.RequestEnums.TryParseDefined<SanfBox.Domain.Suppliers.SourceStatus>(body.Status, out var status))
    {
        return Results.BadRequest(new { error = "حالة المصدر مش معروفة." });
    }

    var changed = await directory
        .SetSourceStatusAsync(id, body.IdentityKey, status, Actor(http), body.Reason, cancellationToken)
        .ConfigureAwait(false);
    return changed ? Results.Ok(new { id, status = status.ToString() }) : Results.NotFound(new { error = "المصدر ده مش موجود على المورد ده." });
}).RequireAuthorization("Admin");

app.MapPost("/api/directory/{id}/visibility", async (
    string id,
    DirectoryVisibilityModel body,
    [FromServices] SanfBox.Application.Suppliers.ISupplierDirectory? directory,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (directory is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    if (!SanfBox.Api.RequestEnums.TryParseDefined<SanfBox.Domain.Suppliers.SupplierVisibility>(body.Visibility, out var visibility))
    {
        return Results.BadRequest(new { error = "الظهور مش معروف." });
    }

    var changed = await directory
        .SetVisibilityAsync(id, visibility, Actor(http), body.Reason, cancellationToken)
        .ConfigureAwait(false);

    return changed ? Results.Ok(new { id, visibility = visibility.ToString() }) : Results.NotFound(new { error = "المورد ده مش موجود." });
}).RequireAuthorization("Admin");

// The trail for one supplier: every change, with who did it and why. Read-only; nothing here is rewritten.
app.MapGet("/api/directory/{id}/audit", async (
    string id,
    [FromServices] SanfBox.Application.Suppliers.ISupplierDirectory? directory,
    CancellationToken cancellationToken) =>
{
    if (directory is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var trail = await directory.AuditAsync(id, cancellationToken).ConfigureAwait(false);
    return Results.Ok(trail.Select(row => new
    {
        action = row.Action,
        sourceIdentityKey = row.SourceIdentityKey,
        actor = row.Actor,
        reason = row.Reason,
        at = row.At,
    }));
}).RequireAuthorization("Admin");

// The catalogue: the offers one account holds, with their price revisions. Every route answers for the account that
// is signed in and nothing else. A row belonging to somebody else answers 404 rather than 403, so a wrong id does not
// confirm that an offer exists.
// The results screen's own route: the account's offers, narrowed by what the filters say, one page at a time, with where each
// row's numbers came from and when that reading was taken travelling with the row. It answers whether there was more, so the
// screen can say so and offer to narrow instead of showing a short list as if it were the whole catalogue.
// A package draft: the intention, before anything is written. It carries no rows and no prices - those are read from the
// catalogue when the package is built, through the same query the preview uses - so a draft cannot go stale about a price it
// never held. Admin-only, like the rest of the console, and scoped to the account that made it.
app.MapPost("/api/packages/drafts", async (
    PackageDraftModel body,
    [FromServices] SanfBox.Application.Packaging.IPackageDraftStore? drafts,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (drafts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var formats = SanfBox.Domain.Packaging.PackageFormats.Normalise(body.Formats);
    if (formats is null)
    {
        return Results.BadRequest(new
        {
            error = $"اختار صيغة واحدة على الأقل من: {string.Join("، ", SanfBox.Domain.Packaging.PackageFormats.Known)}.",
        });
    }

    if (body.RowCap is <= 0)
    {
        return Results.BadRequest(new { error = "عدد الصفوف لازم يكون أكبر من صفر، أو سيبه فاضي." });
    }

    var draft = await drafts
        .CreateAsync(account, string.IsNullOrWhiteSpace(body.SupplierId) ? null : body.SupplierId, formats, body.RowCap, cancellationToken)
        .ConfigureAwait(false);

    return Results.Ok(PackageDraftView(draft));
}).RequireAuthorization("Admin");

app.MapGet("/api/packages/drafts", async (
    [FromServices] SanfBox.Application.Packaging.IPackageDraftStore? drafts,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (drafts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var all = await drafts.ListAsync(account, cancellationToken).ConfigureAwait(false);
    return Results.Ok(all.Select(PackageDraftView));
}).RequireAuthorization("Admin");

app.MapGet("/api/packages/drafts/{id}", async (
    string id,
    [FromServices] SanfBox.Application.Packaging.IPackageDraftStore? drafts,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (drafts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    // Another account's draft is not found, not refused: the store never reaches it.
    var draft = await drafts.FindAsync(account, id, cancellationToken).ConfigureAwait(false);
    return draft is null
        ? Results.NotFound(new { error = "الباقة دي مش موجودة." })
        : Results.Ok(PackageDraftView(draft));
}).RequireAuthorization("Admin");

// Publishing a draft: the console's own rows, made readable by a link. The payload is written once and stored, so what a
// merchant opens is what was published rather than a fresh reading of a catalogue that has moved on since.
// The price the operator approved for this package. It is a decision a person makes, so it is recorded here and shown on the
// package; publishing refuses until it exists.
app.MapPost("/api/packages/drafts/{id}/price", async (
    string id,
    PackagePriceModel? body,
    [FromServices] SanfBox.Application.Packaging.IPackageDraftStore? drafts,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (drafts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    if (body?.Amount is not { } amount || body.Currency is not { Length: > 0 } currency)
    {
        return Results.BadRequest(new { error = "السعر المعتمد محتاج مبلغ وعملة." });
    }

    bool saved;
    try
    {
        saved = await drafts.SetApprovedPriceAsync(account, id, amount, currency, cancellationToken).ConfigureAwait(false);
    }
    catch (ArgumentException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }

    if (!saved)
    {
        return Results.NotFound(new { error = "المسودة دي مش موجودة." });
    }

    var draft = await drafts.FindAsync(account, id, cancellationToken).ConfigureAwait(false);
    return draft is null ? Results.NotFound(new { error = "المسودة دي مش موجودة." }) : Results.Ok(PackageDraftView(draft));
}).RequireAuthorization("Admin");

app.MapPost("/api/packages/drafts/{id}/publish", async (
    string id,
    [FromServices] SanfBox.Application.Packaging.IPackageDraftStore? drafts,
    [FromServices] SanfBox.Application.Publishing.IPublicationStore? publications,
    [FromServices] SanfBox.Application.Catalogue.IOfferStore? offers,
    [FromServices] SanfBox.Application.Suppliers.ISupplierDirectory? directory,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (drafts is null || publications is null || offers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var draft = await drafts.FindAsync(account, id, cancellationToken).ConfigureAwait(false);
    if (draft is null)
    {
        return Results.NotFound(new { error = "المسودة دي مش موجودة." });
    }

    // The plan's own wording is a manually approved price offer. A package with no approved price is not a sale, so publishing
    // refuses here and says what to set, rather than putting an offer sheet in front of a buyer with no amount on it.
    if (!draft.HasApprovedPrice)
    {
        return Results.BadRequest(new
        {
            error = "الباقة دي ملهاش سعر معتمد، ومفيش باقة بتتنشر من غير سعر. حدّد السعر المعتمد للباقة الأول، وبعدها انشرها.",
        });
    }

    // The console's own rows, through the same query the preview reads: what a published package shows is what the console shows.
    var result = await offers.SearchAsync(
        account,
        new SanfBox.Application.Catalogue.OfferSearch
        {
            SupplierId = draft.SupplierId,
            Cap = SanfBox.Application.Catalogue.OfferSearch.MaxCap,
        },
        cancellationToken).ConfigureAwait(false);

    // Nothing is published that was cut. A package larger than one page of the query is refused with a sentence rather than
    // published short, because a merchant cannot tell a short package from a complete one.
    if (result.More)
    {
        return Results.BadRequest(new
        {
            error = $"الباقة أكبر من {SanfBox.Domain.Exporting.ExportDates.Digits(SanfBox.Application.Catalogue.OfferSearch.MaxCap.ToString(System.Globalization.CultureInfo.InvariantCulture))} صف، والنشر دلوقتي بيقف عند الحد ده. ضيّق الباقة بمورد واحد الأول.",
        });
    }

    var title = "كل الموردين";
    if (draft.SupplierId is { Length: > 0 } supplierId && directory is not null)
    {
        var supplier = await directory.FindAsync(supplierId, cancellationToken).ConfigureAwait(false);
        title = supplier?.Title ?? title;
    }

    // The link alone opens nothing: a code is issued here, returned once, and delivered by the operator in a message of its own. It
    // is kept only as a hash, so it cannot be read back out of the database afterwards.
    var accessCode = SanfBox.Domain.Publishing.Publication.NewCode();
    var publication = SanfBox.Domain.Publishing.Publication.Publish(
        Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
        account,
        draft.Id,
        draft.Version,
        clock.GetUtcNow()).WithCode(accessCode, clock.GetUtcNow());

    var payload = SanfBox.Domain.Publishing.PublishedPackage.From(
        title,
        result.Rows.Select(SanfBox.Application.Publishing.PublishedRows.FromSearch).ToList(),
        publication,
        approvedPrice: new SanfBox.Domain.Catalogue.Money(draft.ApprovedPrice!.Value, draft.ApprovedPriceCurrency!));

    await publications.SaveAsync(
        publication,
        System.Text.Json.JsonSerializer.Serialize(payload, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)),
        cancellationToken).ConfigureAwait(false);

    return Results.Ok(new
    {
        token = publication.Token,
        version = publication.Version,
        publishedAt = publication.PublishedAt,
        expiresAt = publication.ExpiresAt,
        url = $"/p/{publication.Token}",

        // Shown once, here, and never again: the operator copies it into a message separate from the link.
        code = accessCode,
    });
}).RequireAuthorization("Admin");

// The pilot order: one package version sold once, for one amount, at a reference the buyer quotes back. Placing it records the
// price and delivers nothing; the download opens when somebody confirms a payment they checked by hand, because this milestone has
// no gateway and no card. Every move is scoped to the account that placed the order, so one account cannot confirm another's sale.
app.MapPost("/api/orders", async (
    PlaceOrderModel? request,
    [FromServices] SanfBox.Application.Publishing.IPilotOrderStore? orders,
    [FromServices] SanfBox.Application.Packaging.IPackageDraftStore? drafts,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (orders is null || drafts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    if (request?.DraftId is not { Length: > 0 } draftId || request.Amount is not { } amount || request.Currency is not { Length: > 0 } currency)
    {
        return Results.BadRequest(new { error = "الأوردر محتاج باقة وسعر وعملة." });
    }

    var draft = await drafts.FindAsync(account, draftId, cancellationToken).ConfigureAwait(false);
    if (draft is null)
    {
        return Results.NotFound(new { error = "الباقة دي مش موجودة." });
    }

    var now = clock.GetUtcNow();

    // The day's count is across accounts, so two accounts on one day cannot both place "the first order" and quote the same
    // reference to two different people.
    var sequence = await orders.CountPlacedOnAsync(DateOnly.FromDateTime(now.UtcDateTime), cancellationToken).ConfigureAwait(false) + 1;

    SanfBox.Domain.Publishing.PilotOrder order;
    try
    {
        order = SanfBox.Domain.Publishing.PilotOrder.Place(account, draft.Id, draft.Version, amount, currency, now, sequence, request.PackId);
    }
    catch (ArgumentException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }

    await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);
    return Results.Ok(PilotOrderViews.Of(order, now));
}).RequireAuthorization("Admin");

// The move that opens delivery. The settlement is what a person saw on a statement: its reference, the amount, and who looked.
// The order's own rule refuses a payment that is not the price, and that refusal is answered here rather than swallowed.
app.MapPost("/api/orders/{reference}/confirm", async (
    string reference,
    ConfirmOrderModel? request,
    [FromServices] SanfBox.Application.Publishing.IPilotOrderStore? orders,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (orders is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var order = await orders.FindAsync(reference, cancellationToken).ConfigureAwait(false);
    if (order is null || order.AccountId != account)
    {
        return Results.NotFound(new { error = "الأوردر ده مش موجود." });
    }

    if (request?.SettlementReference is not { Length: > 0 } settlementReference || request.Amount is not { } paid || request.VerifiedBy is not { Length: > 0 } verifiedBy)
    {
        return Results.BadRequest(new { error = "التأكيد محتاج رقم العملية والمبلغ واللي راجعه." });
    }

    var now = clock.GetUtcNow();
    try
    {
        order = order.Confirm(
            new SanfBox.Domain.Publishing.Settlement(settlementReference, paid, verifiedBy, now),
            now);
    }
    catch (InvalidOperationException error)
    {
        return Results.Conflict(new { error = error.Message });
    }
    catch (ArgumentException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }

    await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);
    return Results.Ok(PilotOrderViews.Of(order, now));
}).RequireAuthorization("Admin");

app.MapPost("/api/orders/{reference}/reject", async (
    string reference,
    RejectOrderModel? request,
    [FromServices] SanfBox.Application.Publishing.IPilotOrderStore? orders,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (orders is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var order = await orders.FindAsync(reference, cancellationToken).ConfigureAwait(false);
    if (order is null || order.AccountId != account)
    {
        return Results.NotFound(new { error = "الأوردر ده مش موجود." });
    }

    if (request?.Reason is not { Length: > 0 } reason)
    {
        return Results.BadRequest(new { error = "الرفض محتاج سبب." });
    }

    var now = clock.GetUtcNow();
    try
    {
        order = order.Reject(reason, now);
    }
    catch (InvalidOperationException error)
    {
        return Results.Conflict(new { error = error.Message });
    }
    catch (ArgumentException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }

    await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);
    return Results.Ok(PilotOrderViews.Of(order, now));
}).RequireAuthorization("Admin");

// Giving the money back. The sale stays on the record with what was returned and why: a reversal is a fact about the sale, not a
// deletion of it.
app.MapPost("/api/orders/{reference}/refund", async (
    string reference,
    RefundOrderModel? request,
    [FromServices] SanfBox.Application.Publishing.IPilotOrderStore? orders,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (orders is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var order = await orders.FindAsync(reference, cancellationToken).ConfigureAwait(false);
    if (order is null || order.AccountId != account)
    {
        return Results.NotFound(new { error = "الأوردر ده مش موجود." });
    }

    if (request?.Amount is not { } amount || request.Reason is not { Length: > 0 } reason || request.By is not { Length: > 0 } by)
    {
        return Results.BadRequest(new { error = "الرد محتاج المبلغ والسبب واللي عمله." });
    }

    var now = clock.GetUtcNow();
    try
    {
        order = order.GiveBack(amount, reason, by, now);
    }
    catch (InvalidOperationException error)
    {
        return Results.Conflict(new { error = error.Message });
    }
    catch (ArgumentException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }

    await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);
    return Results.Ok(PilotOrderViews.Of(order, now));
}).RequireAuthorization("Admin");

// Handing the buyer their link. The token is issued once, when the operator is ready to deliver, and the link it makes works once.
app.MapPost("/api/orders/{reference}/grant", async (
    string reference,
    [FromServices] SanfBox.Application.Publishing.IPilotOrderStore? orders,
    [FromServices] IConfiguration configuration,
    PackStore? packs,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (orders is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    // The buyer's page prints where the money goes and who to contact. Neither may be invented, so a link is not issued while either
    // is unset: the refusal names the setting rather than showing a placeholder a buyer might act on.
    var settings = PilotSettings.FromConfiguration(configuration);
    if (!settings.IsReady)
    {
        return Results.Conflict(new
        {
            error = $"صفحة المشتري مينفعش تتنشر قبل ما تحدد: {string.Join(" و", settings.Missing)}. حددهم في إعدادات الباقات وبعدها ابعت اللينك.",
            missing = settings.Missing,
        });
    }

    var order = await orders.FindAsync(reference, cancellationToken).ConfigureAwait(false);
    if (order is null || order.AccountId != account)
    {
        return Results.NotFound(new { error = "الأوردر ده مش موجود." });
    }

    var now = clock.GetUtcNow();

    // The buyer receives the pack the order was sold from, not a rebuild from a catalogue that may have moved since. The file is
    // attached before the link exists, so a link is never handed over for a delivery that cannot happen - and if the pack is not in
    // this session, nothing is spent: no file, no token, and the operator rebuilds and issues again.
    if (!order.HasFile)
    {
        var built = order.PackId is { Length: > 0 } packId ? packs?.TryFile(packId, SanfBox.Application.Ports.PackFormat.Xlsx, account) : null;
        if (built is null)
        {
            return Results.Conflict(new
            {
                error = "ملف الباقة مش موجود في الجلسة دي، فمفيش حاجة تتبعت. استخرج الباقة تاني من شاشة الباقات، وبعدها ابعت اللينك.",
            });
        }

        order = order.AttachFile(built.Value.Name, "xlsx", built.Value.Bytes, now);
        await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);
    }

    try
    {
        order = order.IssueGrant(Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture), now);
    }
    catch (InvalidOperationException error)
    {
        return Results.Conflict(new { error = error.Message });
    }

    await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);
    return Results.Ok(new
    {
        reference = order.Reference,
        downloadUrl = $"/api/orders/download/{order.GrantToken}",
        issuedAt = order.GrantIssuedAt,
        expiresAt = order.DownloadExpiresAt,
    });
}).RequireAuthorization("Admin");

// A new code, for a link whose code has been shared too widely. The old one stops working because only its hash was kept and this
// replaces it - which is the whole reason the code is not stored in the clear.
app.MapPost("/api/publications/{token}/code", async (
    string token,
    [FromServices] SanfBox.Application.Publishing.IPublicationStore? publications,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (publications is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var now = clock.GetUtcNow();
    var code = SanfBox.Domain.Publishing.Publication.NewCode();
    var replaced = await publications
        .ReplaceCodeAsync(token, account, SanfBox.Domain.Publishing.Publication.HashCode(code), now, cancellationToken)
        .ConfigureAwait(false);

    return replaced
        ? Results.Ok(new { token, code, issuedAt = now })
        : Results.NotFound(new { error = "اللينك ده مش موجود." });
}).RequireAuthorization("Admin");

// The operator delivers the file they built. A pack is built in the console, so the person who built it is the one who knows which
// artefact the buyer bought; this route takes that artefact and keeps it with the order exactly as it arrived.
app.MapPost("/api/orders/{reference}/file", async (
    string reference,
    HttpRequest request,
    [FromServices] SanfBox.Application.Publishing.IPilotOrderStore? orders,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (orders is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var order = await orders.FindAsync(reference, cancellationToken).ConfigureAwait(false);
    if (order is null || order.AccountId != account)
    {
        return Results.NotFound(new { error = "الأوردر ده مش موجود." });
    }

    if (!request.HasFormContentType)
    {
        return Results.BadRequest(new { error = "الملف لازم يتبعت مع الطلب." });
    }

    var form = await request.ReadFormAsync(cancellationToken).ConfigureAwait(false);
    var upload = form.Files.GetFile("file");
    if (upload is null || upload.Length == 0)
    {
        return Results.BadRequest(new { error = "مفيش ملف في الطلب." });
    }

    // A delivered pack is a document, and a cap keeps a mistake from filling the table.
    const long cap = 8L * 1024 * 1024;
    if (upload.Length > cap)
    {
        return Results.BadRequest(new { error = "الملف أكبر من الحد المسموح. الملفات اللي بتتبعت للمشتري مستندات، مش صور." });
    }

    var extension = System.IO.Path.GetExtension(upload.FileName).TrimStart('.').ToLowerInvariant();
    if (extension is not ("xlsx" or "pdf" or "docx"))
    {
        return Results.BadRequest(new { error = "الملف لازم يكون xlsx أو pdf أو docx." });
    }

    using var buffer = new MemoryStream();
    await upload.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);

    var now = clock.GetUtcNow();
    try
    {
        order = order.AttachFile(System.IO.Path.GetFileName(upload.FileName), extension, buffer.ToArray(), now);
    }
    catch (InvalidOperationException error)
    {
        return Results.Conflict(new { error = error.Message });
    }
    catch (ArgumentException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }

    await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);
    return Results.Ok(PilotOrderViews.Of(order, now));
}).RequireAuthorization("Admin").DisableAntiforgery();

// The capture environment's seeding path, and nothing else's: an order whose payment was verified a given number of days ago, so the
// closed window can be photographed rather than described. Off unless Pilot:FixtureSeeding is set, and 404 - not 403 - when it is
// off, because a route that can rewrite when a payment happened must not announce that it exists.
app.MapPost("/api/orders/fixture/backdated", async (
    BackdatedOrderModel? body,
    [FromServices] SanfBox.Application.Publishing.IPilotOrderStore? orders,
    [FromServices] SanfBox.Application.Packaging.IPackageDraftStore? drafts,
    [FromServices] IConfiguration configuration,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (!PilotSettings.FixtureSeedingEnabled(configuration))
    {
        return Results.NotFound();
    }

    if (orders is null || drafts is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    if (body?.DraftId is not { Length: > 0 } draftId || body.Amount is not { } amount || body.Currency is not { Length: > 0 } currency)
    {
        return Results.BadRequest(new { error = "الأوردر محتاج باقة وسعر وعملة." });
    }

    var days = body.DaysAgo is > 0 and <= 3650 ? body.DaysAgo.Value : 31;

    var draft = await drafts.FindAsync(account, draftId, cancellationToken).ConfigureAwait(false);
    if (draft is null)
    {
        return Results.NotFound(new { error = "الباقة دي مش موجودة." });
    }

    var now = clock.GetUtcNow();
    var sequence = await orders.CountPlacedOnAsync(DateOnly.FromDateTime(now.UtcDateTime), cancellationToken).ConfigureAwait(false) + 1;
    var order = SanfBox.Domain.Publishing.PilotOrder.Place(account, draft.Id, draft.Version, amount, currency, now, sequence);
    var verifiedAt = now.AddDays(-days);
    order = order.Confirm(
        new SanfBox.Domain.Publishing.Settlement("FIXTURE-" + sequence.ToString(System.Globalization.CultureInfo.InvariantCulture), amount, "fixture", verifiedAt),
        verifiedAt);

    await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);
    return Results.Ok(new { reference = order.Reference, confirmedAt = order.ConfirmedAt, downloadExpiresAt = order.DownloadExpiresAt });
}).RequireAuthorization("Admin");

// The buyer's page. It arrives with the token and no account, like the download itself, and it prints only what the order and the
// configuration hold: the amount, whether the file is ready, the two values the owner set, and nothing invented between them.
app.MapGet("/api/orders/page/{token}", async (
    string token,
    [FromServices] SanfBox.Application.Publishing.IPilotOrderStore? orders,
    [FromServices] IConfiguration configuration,
    TimeProvider clock,
    CancellationToken cancellationToken) =>
{
    if (orders is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var order = await orders.FindByGrantAsync(token, cancellationToken).ConfigureAwait(false);
    if (order is null)
    {
        return Results.NotFound(new { error = "اللينك ده مش موجود." });
    }

    var settings = PilotSettings.FromConfiguration(configuration);
    if (!settings.IsReady)
    {
        // A link is never issued without these, so this is a page whose configuration was removed after the fact. The buyer gets a
        // neutral sentence rather than an operator's instruction.
        return Results.Json(new { error = "الصفحة دي مش متاحة دلوقتي. كلّم اللي بعتهالك." }, statusCode: 410);
    }

    var now = clock.GetUtcNow();
    return Results.Ok(new
    {
        reference = order.Reference,
        state = order.State.ToString(),
        amount = order.Amount,
        currency = order.Currency,
        fileName = order.DeliveredFileName,
        ready = order.HasFile,
        canDownload = order.GrantIsOpenAt(now),
        downloadUsedAt = order.GrantUsedAt,
        downloadExpiresAt = order.DownloadExpiresAt,
        moneyDestination = settings.MoneyDestination,
        supportAddress = settings.SupportAddress,
    });
});

// The buyer's download. It arrives with the token and no account, because there is nothing to sign in to: the token is the whole of
// the buyer's identity here. The file is the one stored with the order rather than one rebuilt now, and the grant is spent before
// the bytes leave, so a link works once and the record says when.
app.MapGet("/api/orders/download/{token}", async (
    string token,
    [FromServices] SanfBox.Application.Publishing.IPilotOrderStore? orders,
    TimeProvider clock,
    CancellationToken cancellationToken) =>
{
    if (orders is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var now = clock.GetUtcNow();
    var order = await orders.FindByGrantAsync(token, cancellationToken).ConfigureAwait(false);
    if (order is null)
    {
        return Results.NotFound(new { error = "اللينك ده مش موجود." });
    }

    if (!order.HasFile)
    {
        return Results.Json(new { error = "الأوردر ده لسه ملهوش ملف. كلّم اللي باعهالك." }, statusCode: 410);
    }

    if (order.GrantUsedAt is not null)
    {
        return Results.Json(new { error = "اللينك ده اتستخدم قبل كده. التنزيل مرة واحدة بس." }, statusCode: 410);
    }

    if (!order.GrantIsOpenAt(now))
    {
        return Results.Json(
            new { error = "اللينك ده انتهت صلاحيته. التنزيل بيفضل مفتوح تلاتين يوم من تأكيد الدفع." },
            statusCode: 410);
    }

    var spent = order.ConsumeGrant(token, now);
    await orders.SaveAsync(spent, cancellationToken).ConfigureAwait(false);

    var contentType = string.Equals(order.DeliveredFormat, "pdf", StringComparison.OrdinalIgnoreCase)
        ? "application/pdf"
        : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    return Results.File(order.DeliveredBytes!, contentType, order.DeliveredFileName);
});

app.MapGet("/api/orders", async (
    [FromServices] SanfBox.Application.Publishing.IPilotOrderStore? orders,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (orders is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var now = clock.GetUtcNow();
    var mine = await orders.ListAsync(account, cancellationToken).ConfigureAwait(false);
    return Results.Ok(new { orders = mine.Select(order => PilotOrderViews.Of(order, now)).ToList() });
}).RequireAuthorization("Admin");

// Withdrawing a link. Scoped to the account that published it, and the moment is kept: a package somebody took down is a fact
// about the sale.
app.MapPost("/api/publications/{token}/unpublish", async (
    string token,
    [FromServices] SanfBox.Application.Publishing.IPublicationStore? publications,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (publications is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var withdrawn = await publications.UnpublishAsync(token, account, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
    return withdrawn
        ? Results.Ok(new { token, unpublished = true })
        : Results.NotFound(new { error = "اللينك ده مش موجود." });
}).RequireAuthorization("Admin");

// The public side: a link somebody can open with no account. It answers the stored payload only while the link is live, and a
// sentence otherwise - the state is read from the record and the clock every time, never from what the link was when it was made.
app.MapGet("/api/published/{token}", async (
    string token,
    [FromServices] SanfBox.Application.Publishing.IPublicationStore? publications,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (publications is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var found = await publications.FindAsync(token, cancellationToken).ConfigureAwait(false);

    // A token nobody published and a wrong code answer the same thing, in the same words and with the same status: a refusal must
    // not tell somebody holding a link whether the publication behind it exists.
    var refused = Results.NotFound(new { error = "اللينك ده مش موجود، أو الكود اللي دخّلته مش صح." });
    if (found is null)
    {
        return refused;
    }

    var (publication, payloadJson) = found.Value;
    var offered = http.Request.Headers["X-Sanf-Code"].ToString();
    if (!publication.MatchesCode(offered))
    {
        return refused;
    }

    return publication.StateAt(clock.GetUtcNow()) switch
    {
        SanfBox.Domain.Publishing.PublicationState.Live => Results.Content(payloadJson, "application/json; charset=utf-8"),
        SanfBox.Domain.Publishing.PublicationState.Unpublished => Results.Json(
            new { error = "الباقة دي اتشالت. لو محتاجها تاني كلّم اللي بعتهالك." },
            statusCode: 410),
        _ => Results.Json(
            new { error = "اللينك ده انتهت صلاحيته. الباقات بتفضل مفتوحة سبعة أيام من يوم نشرها." },
            statusCode: 410),
    };
});

app.MapGet("/api/catalogue/results", async (
    string? supplier,
    string? category,
    string? sku,
    string? name,
    string? unit,
    decimal? minPrice,
    decimal? maxPrice,
    int? cap,
    [FromServices] SanfBox.Application.Catalogue.IOfferStore? offers,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (offers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    if (minPrice is not null && maxPrice is not null && minPrice > maxPrice)
    {
        return Results.BadRequest(new { error = "أقل سعر أكبر من أعلى سعر. اقلبهم أو سيب واحد منهم فاضي." });
    }

    var search = new SanfBox.Application.Catalogue.OfferSearch
    {
        SupplierId = supplier,
        Category = category,
        Sku = sku,
        Name = name,
        Unit = unit,
        MinPrice = minPrice,
        MaxPrice = maxPrice,
        Cap = cap ?? SanfBox.Application.Catalogue.OfferSearch.DefaultCap,
    };

    var found = await offers.SearchAsync(account, search, cancellationToken).ConfigureAwait(false);

    return Results.Ok(new
    {
        cap = found.Cap,
        more = found.More,

        // How many of the account's offers carry no product: the filters that narrow on the product cannot see them, so the
        // screen has to be able to say so rather than return fewer rows than the person has.
        unlinked = found.Unlinked,
        rows = found.Rows.Select(row => new
        {
            offerId = row.OfferId,
            supplierId = row.SupplierId,
            productId = row.ProductId,
            title = row.Title,
            category = row.Category,
            sku = row.SourceSku,
            variant = row.VariantName,
            unit = row.SaleUnit,
            price = row.Price,
            currency = row.Currency,
            stock = row.Stock.ToString(),
            stockQuantity = row.StockQuantity,

            // The two facts the row may never lose: where the numbers came from, and when that reading was taken.
            readAt = row.ReadAt,
            source = row.SourceReference,
        }),
    });
}).RequireAuthorization().WithName("SearchOffers");

// The comparison: the rows a person picked on the results screen, side by side. It answers with the same row shape as the
// search, so a compared price always arrives with the source it was read from and the date it was read, and it is scoped the
// same way: an id belonging to another account comes back as not found, which reads exactly like an id that never existed.
app.MapGet("/api/catalogue/compare", async (
    string? ids,
    [FromServices] SanfBox.Application.Catalogue.IOfferStore? offers,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (offers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var comparison = new SanfBox.Application.Catalogue.OfferComparison
    {
        OfferIds = (ids ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
    };

    if (comparison.TooFew)
    {
        return Results.BadRequest(new { error = "اختار صفّين على الأقل عشان تقارنهم." });
    }

    if (comparison.TooMany)
    {
        return Results.BadRequest(new
        {
            error = $"المقارنة بتشيل {SanfBox.Application.Catalogue.OfferComparison.MaxRows} صفوف على الأكثر. امسح واحد أو اتنين وجرّب تاني.",
        });
    }

    var selection = comparison.Selection;
    var compared = await offers.CompareAsync(account, selection, cancellationToken).ConfigureAwait(false);
    var found = compared.Select(row => row.OfferId).ToHashSet(StringComparer.Ordinal);

    return Results.Ok(new
    {
        requested = selection.Count,
        found = compared.Count,

        // Named rather than dropped: a row that was picked and is not here has to be accounted for on the screen.
        missing = selection.Where(id => !found.Contains(id)).ToArray(),
        rows = compared.Select(row => new
        {
            offerId = row.OfferId,
            supplierId = row.SupplierId,
            productId = row.ProductId,
            title = row.Title,
            category = row.Category,
            sku = row.SourceSku,
            variant = row.VariantName,
            unit = row.SaleUnit,
            price = row.Price,
            currency = row.Currency,
            stock = row.Stock.ToString(),
            stockQuantity = row.StockQuantity,
            readAt = row.ReadAt,
            source = row.SourceReference,
        }),
    });
}).RequireAuthorization().WithName("CompareOffers");

// One product's picture, for one of the account's own offers. An offer that belongs to someone else is 404, and so is an offer whose
// product has no stored picture - the answer never says which of the two it was. `?download=1` answers as an attachment, which is the
// individual download the plan allows; there is no route that lists or bundles them.
app.MapGet("/api/catalogue/offers/{id}/picture", async (
    string id,
    string? download,
    [FromServices] SanfBox.Application.Catalogue.IProductPictureReader? pictures,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (pictures is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var picture = await pictures.ReadAsync(account, id, cancellationToken).ConfigureAwait(false);
    if (picture is null)
    {
        return Results.NotFound(new { error = "مفيش صورة محفوظة للصف ده." });
    }

    // The screen's own download link sends `?download=1`, and a bool parameter refuses "1" with a 400 - which is how this
    // route's download button was broken until the HTTP test asked for it. The flag is read as a word, so both spellings work.
    var asDownload = string.Equals(download?.Trim(), "1", StringComparison.Ordinal)
        || string.Equals(download?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    return asDownload
        ? Results.File(picture.Content, picture.ContentType, picture.FileName)
        : Results.File(picture.Content, picture.ContentType);
}).RequireAuthorization().WithName("OfferPicture");

app.MapGet("/api/catalogue/offers", async (
    [FromServices] SanfBox.Application.Catalogue.IOfferStore? offers,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (offers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var stored = await offers.ListOffersAsync(account, cancellationToken).ConfigureAwait(false);
    return Results.Ok(stored.Select(OfferView));
}).RequireAuthorization();

app.MapGet("/api/catalogue/offers/{id}", async (
    string id,
    [FromServices] SanfBox.Application.Catalogue.IOfferStore? offers,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (offers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var offer = await offers.FindOfferAsync(account, id, cancellationToken).ConfigureAwait(false);
    return offer is null ? Results.NotFound(new { error = "العرض ده مش موجود." }) : Results.Ok(OfferView(offer));
}).RequireAuthorization();

app.MapPost("/api/catalogue/offers", async (
    CatalogueOfferModel body,
    [FromServices] SanfBox.Application.Catalogue.IOfferStore? offers,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (offers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    if (string.IsNullOrWhiteSpace(body.SupplierId))
    {
        return Results.BadRequest(new { error = "اكتب المورد الأول." });
    }

    if (string.IsNullOrWhiteSpace(body.Title))
    {
        // Not defaulted and not stored nameless: a product always has a name, and an offer without one is invisible to every
        // filter that searches by name.
        return Results.BadRequest(new { error = "المنتج لازم يكون له اسم. اكتب اسم المنتج الأول." });
    }

    if (!SanfBox.Api.RequestEnums.TryParseDefined<SanfBox.Domain.Catalogue.StockState>(body.Stock ?? "Unknown", out var stock))
    {
        return Results.BadRequest(new { error = "حالة المخزون مش معروفة." });
    }

    try
    {
        var offer = new SanfBox.Domain.Catalogue.SupplierOffer(
            string.IsNullOrWhiteSpace(body.OfferId) ? Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture) : body.OfferId!,
            account,
            body.SupplierId!,
            body.Sku,
            body.Variant,
            body.SaleUnit,
            body.UnitsPerCarton,
            body.MinimumOrder ?? 1,
            stock,
            body.StockQuantity,
            [],
            minimumOrderSource: body.MinimumOrder is null ? SanfBox.Domain.Catalogue.FieldSource.None : SanfBox.Domain.Catalogue.FieldSource.Manual);

        // The offer is written against its product, and the product's identity is its supplier plus its name: the same name
        // from another supplier is another product, never a merge.
        var identity = SanfBox.Domain.Catalogue.ProductIdentity.For(body.SupplierId!, body.Title);
        var product = (await offers.ListProductsAsync(account, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(candidate => string.Equals(candidate.IdentityKey, identity, StringComparison.Ordinal));

        if (product is not null)
        {
            await offers.SaveOfferForProductAsync(account, product.ProductId, offer, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await offers
                .SaveBatchAsync(
                    account,
                    [
                        new SanfBox.Application.Catalogue.ProductWithOffer(
                            new SanfBox.Domain.Catalogue.CatalogueProduct(
                                Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
                                account,
                                identity,
                                body.Title!.Trim(),
                                titleInferred: false,
                                sourceCategory: null,
                                approvedCategory: null,
                                [],
                                DateTimeOffset.UtcNow),
                            offer,
                            []),
                    ],
                    cancellationToken)
                .ConfigureAwait(false);
        }

        return Results.Ok(OfferView(offer));
    }
    catch (ArgumentException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }
    catch (InvalidOperationException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }
}).RequireAuthorization();

// A price arrives as a revision: appended, never overwriting the one before it, with its own effective time.
app.MapPost("/api/catalogue/offers/{id}/prices", async (
    string id,
    CataloguePriceModel body,
    [FromServices] SanfBox.Application.Catalogue.IOfferStore? offers,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (offers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var stored = await offers.FindOfferAsync(account, id, cancellationToken).ConfigureAwait(false);
    if (stored is null)
    {
        return Results.NotFound(new { error = "العرض ده مش موجود." });
    }

    if (body.Tiers is null || body.Tiers.Length == 0)
    {
        return Results.BadRequest(new { error = "اكتب سعر واحد على الأقل." });
    }

    try
    {
        var tiers = new List<SanfBox.Domain.Catalogue.PriceTier>();
        foreach (var tier in body.Tiers)
        {
            if (!SanfBox.Api.RequestEnums.TryParseDefined<SanfBox.Domain.Catalogue.PriceKind>(tier.Kind ?? "Unit", out var kind))
            {
                throw new ArgumentException("نوع السعر مش معروف.");
            }

            if (tier.Amount is null)
            {
                throw new ArgumentException("اكتب المبلغ.");
            }

            tiers.Add(new SanfBox.Domain.Catalogue.PriceTier(
                kind,
                new SanfBox.Domain.Catalogue.Money(tier.Amount.Value, string.IsNullOrWhiteSpace(tier.Currency) ? null : tier.Currency),
                tier.MinimumQuantity ?? 1,
                tier.MaximumQuantity,
                tier.Audience,
                tier.SaleUnit,
                tier.Calculated ?? false));
        }

        // An omitted date means "now", which is what a person entering a price today means. A date that was supplied
        // and does not parse is not "now": treating it that way would make an old price look current, which is the
        // silent freshness error this milestone exists to prevent.
        DateTimeOffset effective;
        if (string.IsNullOrWhiteSpace(body.EffectiveAt))
        {
            effective = DateTimeOffset.UtcNow;
        }
        else if (DateTimeOffset.TryParse(body.EffectiveAt, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed))
        {
            effective = parsed;
        }
        else
        {
            return Results.BadRequest(new { error = "التاريخ ده مش مفهوم. اكتبه بصيغة ISO 8601، زي 2026-12-10T00:00:00Z." });
        }

        var revision = new SanfBox.Domain.Catalogue.OfferPriceRevision(
            Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
            tiers,
            effective,
            DateTimeOffset.UtcNow,
            SanfBox.Domain.Catalogue.FieldSource.Manual,
            body.SourceReference);

        var withRevision = new SanfBox.Domain.Catalogue.SupplierOffer(
            stored.OfferId,
            stored.AccountId,
            stored.SupplierId,
            stored.SourceSku,
            stored.VariantName,
            stored.SaleUnit,
            stored.UnitsPerCarton,
            stored.MinimumOrderQuantity,
            stored.StockState,
            stored.StockQuantity,
            [.. stored.Prices, revision],
            stored.SourceUpdatedAt,
            stored.MinimumOrderSource);

        await offers.SaveOfferAsync(withRevision, cancellationToken).ConfigureAwait(false);
        var current = withRevision.CurrentPrice(DateTimeOffset.UtcNow);
        return Results.Ok(new
        {
            revisionId = revision.RevisionId,
            effectiveAt = revision.EffectiveAt,
            freshness = current.State.ToString(),
            tiers = current.Tiers.Select(TierView),
        });
    }
    catch (ArgumentException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }
}).RequireAuthorization();

app.MapGet("/api/catalogue/products", async (
    [FromServices] SanfBox.Application.Catalogue.IOfferStore? offers,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (offers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var products = await offers.ListProductsAsync(account, cancellationToken).ConfigureAwait(false);
    return Results.Ok(products.Select(product => new
    {
        id = product.ProductId,
        title = product.Title,
        titleInferred = product.TitleInferred,
        sourceCategory = product.SourceCategory,
        approvedCategory = product.ApprovedCategory,
        category = product.CategoryForDisplay,
        variants = product.VariantNames,
    }));
}).RequireAuthorization();

// The builds this account can sell from. A pack belongs to the account that built it, and this is a list - so it answers only that
// account's builds, through the one function that decides it, and a build with no recorded owner is never returned.
// The manifest of an issued pack: every file with its size and its SHA-256, the supplier, the version and the day it was built. It is
// what turns "we sent you a pack" into "this is the pack we sent" - without it, a buyer and an operator arguing about a file have
// nothing to compare.
// The consolidated bundle: every supplier this account has built, in one archive, each keeping its own manifest rather than dissolving
// into one flat list. Two suppliers can both have a file called pack.docx, and a checksum with no supplier against it settles nothing.
app.MapGet("/api/packs/bundle.zip", async (
    PackStore store,
    [FromServices] SanfBox.Application.Suppliers.IPackCacheStore? cache,
    [FromServices] SanfBox.Application.Settings.IAccountUsageStore? usage,
    [FromServices] IConfiguration configuration,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (cache is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var summaries = SanfBox.Application.Suppliers.PackCacheList.ForAccount(
        await cache.ListAsync(cancellationToken).ConfigureAwait(false),
        account);

    if (summaries.Count == 0)
    {
        return Results.NotFound(new { error = "مفيش باكات متبنية تتحط في الحزمة." });
    }

    // The bundle's rows are the sum of what it carries, and the ceiling is checked before the slot so a refused bundle spends nothing.
    if (await RowCeilingAsync(cache, account, summaries.Select(summary => summary.Id).ToList(), QuotasOf(configuration).Rows, cancellationToken).ConfigureAwait(false) is { } bundleTooManyRows)
    {
        return bundleTooManyRows;
    }

    if (await ImageCeilingAsync(cache, account, summaries.Select(summary => summary.Id).ToList(), QuotasOf(configuration).Images, cancellationToken).ConfigureAwait(false) is { } bundleTooManyImages)
    {
        return bundleTooManyImages;
    }

    var refused = await TakeExportSlotAsync(
        http,
        usage,
        ExportLimitOf(configuration),
        clock,
        cancellationToken).ConfigureAwait(false);
    if (refused is not null)
    {
        return refused;
    }

    var packs = new List<SanfBox.Domain.Exporting.PackManifest>();
    var files = new List<(string Name, byte[] Bytes)>();

    foreach (var summary in summaries)
    {
        var entry = await cache.FindAsync(summary.Kind, summary.Value, account, cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            continue;
        }

        // The same naming rule the individual download uses: the supplier and the day, never "pack.docx". A buyer
        // who unzips the consolidated bundle has to tell one supplier's file from another's by its name.
        var title = SupplierTitleOf(summary.SummaryJson) ?? summary.Value;
        // Read through the store's one reader, the same one the single-file download uses. The cache row keeps paths and deliberately
        // stores no blobs, so reading `entry.Docx` here put zero-byte documents in the bundle while the same pack's individual download
        // served real bytes - a defect that looked like success.
        var docxBytes = store.ReadCached(PackFormat.Docx, entry.Docx, entry.DocxPath);
        var pdfBytes = store.ReadCached(PackFormat.Pdf, entry.Pdf, entry.PdfPath);
        if (docxBytes is null || pdfBytes is null)
        {
            return Results.Json(
                new { error = "فيه باك في الحزمة ملفاته مش موجودة على السيرفر. استخرجه تاني وبعدها اعمل الحزمة." },
                statusCode: 409);
        }

        var documents = new List<(string Name, string Format, byte[] Bytes)>
        {
            (PackFileName.For(title, summary.BuiltAt, "docx"), "docx", docxBytes),
            (PackFileName.For(title, summary.BuiltAt, "pdf"), "pdf", pdfBytes),
        };

        var packManifest = SanfBox.Domain.Exporting.PackManifest.For(
            summary.Id,
            summary.Value,
            title,
            version: null,
            summary.BuiltAt,
            documents.Select(file => SanfBox.Domain.Exporting.PackManifest.Entry(file.Name, file.Format, file.Bytes)).ToList(),
            limitations: []);

        packs.Add(packManifest);

        // One folder per supplier: the same file name in two folders is two files, and the manifest says which is which.
        files.AddRange(documents.Select(file => ($"{summary.Value}/{file.Name}", file.Bytes)));

        // And each folder describes itself, because a folder pulled out of the archive and sent to someone has to carry its own manifest
        // rather than depending on a root file that did not travel with it. The root consolidated manifest is still written above both.
        files.Add((
            $"{summary.Value}/manifest.json",
            System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(
                packManifest,
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)))));
    }

    if (packs.Count == 0)
    {
        return Results.NotFound(new { error = "مفيش باكات متبنية تتحط في الحزمة." });
    }

    var consolidated = SanfBox.Domain.Exporting.ConsolidatedManifest.For(packs, clock.GetUtcNow());
    var json = System.Text.Json.JsonSerializer.Serialize(
        consolidated,
        new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));

    return Results.File(
        SanfBox.Infrastructure.Documents.PackArchive.Zip(json, files),
        "application/zip",
        "sanfbox-bundle.zip");
}).RequireAuthorization("Admin");

// The pack as one file: the documents and the manifest that names them, zipped together, with the manifest inside so a checksum never
// travels separately from what it describes.
app.MapGet("/api/packs/{id}/pack.zip", async (
    string id,
    PackStore store,
    [FromServices] SanfBox.Application.Suppliers.IPackCacheStore? cache,
    [FromServices] SanfBox.Application.Settings.IAccountUsageStore? usage,
    [FromServices] IConfiguration configuration,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var facts = store.TryManifest(id, account);
    if (facts is null)
    {
        return Results.Json(
            new { error = "ملف الباك ده مش موجود في الجلسة دي — السيرفر اتعاد تشغيله. استخرجه تاني وهتلاقي الملف." },
            statusCode: 404);
    }

    // The row ceiling first: an export refused for being too large has not exported anything, so it does not spend a slot.
    if (await RowCeilingAsync(cache, account, [id], QuotasOf(configuration).Rows, cancellationToken).ConfigureAwait(false) is { } tooManyRows)
    {
        return tooManyRows;
    }

    if (await ImageCeilingAsync(cache, account, [id], QuotasOf(configuration).Images, cancellationToken).ConfigureAwait(false) is { } tooManyImages)
    {
        return tooManyImages;
    }

    var refused = await TakeExportSlotAsync(
        http,
        usage,
        ExportLimitOf(configuration),
        clock,
        cancellationToken).ConfigureAwait(false);
    if (refused is not null)
    {
        return refused;
    }

    var manifest = SanfBox.Domain.Exporting.PackManifest.For(
        id,
        facts.Value.Supplier,
        await SupplierTitleForAsync(cache, account, id, facts.Value.Supplier, cancellationToken).ConfigureAwait(false),
        version: null,
        facts.Value.GeneratedAt,
        facts.Value.Files.Select(file => SanfBox.Domain.Exporting.PackManifest.Entry(file.Name, file.Format, file.Bytes)).ToList(),
        limitations: []);

    var json = System.Text.Json.JsonSerializer.Serialize(
        manifest,
        new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
    var archive = SanfBox.Infrastructure.Documents.PackArchive.Zip(json, facts.Value.Files.Select(file => (file.Name, file.Bytes)));

    var stem = facts.Value.Files[0].Name;
    var name = System.IO.Path.GetFileNameWithoutExtension(stem) + ".zip";
    return Results.File(archive, "application/zip", name);
}).RequireAuthorization("Admin");

app.MapGet("/api/packs/{id}/manifest", async (
    string id,
    PackStore store,
    [FromServices] SanfBox.Application.Suppliers.IPackCacheStore? cache,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var facts = store.TryManifest(id, account);
    if (facts is null)
    {
        return Results.Json(
            new { error = "ملف الباك ده مش موجود في الجلسة دي — السيرفر اتعاد تشغيله. استخرجه تاني وهتلاقي البيان." },
            statusCode: 404);
    }

    var manifest = SanfBox.Domain.Exporting.PackManifest.For(
        id,
        facts.Value.Supplier,
        await SupplierTitleForAsync(cache, account, id, facts.Value.Supplier, cancellationToken).ConfigureAwait(false),
        version: null,
        facts.Value.GeneratedAt,
        facts.Value.Files.Select(file => SanfBox.Domain.Exporting.PackManifest.Entry(file.Name, file.Format, file.Bytes)).ToList(),
        limitations: []);

    return Results.Ok(manifest);
}).RequireAuthorization("Admin");

app.MapGet("/api/packs/recent", async (
    [FromServices] SanfBox.Application.Suppliers.IPackCacheStore? cache,
    HttpContext http,
    CancellationToken cancellationToken) =>
{
    if (cache is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var all = await cache.ListAsync(cancellationToken).ConfigureAwait(false);
    var mine = SanfBox.Application.Suppliers.PackCacheList.ForAccount(all, account);
    return Results.Ok(new
    {
        packs = mine.Select(pack => new
        {
            id = pack.Id,
            kind = pack.Kind.ToString(),
            value = pack.Value,
            builtAt = pack.BuiltAt,
            productCount = pack.ProductCount,
            docxBytes = pack.DocxBytes,
            pdfBytes = pack.PdfBytes,
        }).ToList(),
    });
}).RequireAuthorization("Admin");

// A single file out of a pack is an export like any other, and it is the route a merchant refused the archive would try next: unguarded,
// the limit would mean nothing one layer down. All three formats go through the same guard and the same counter as the archives.
app.MapGet("/api/packs/{id}/pack.docx", (string id, PackStore store, [FromServices] SanfBox.Application.Suppliers.IPackCacheStore? cache, [FromServices] SanfBox.Application.Settings.IAccountUsageStore? usage, [FromServices] IConfiguration configuration, TimeProvider clock, HttpContext http, CancellationToken cancellationToken) => PackFileAsync(id, PackFormat.Docx, store, cache, usage, configuration, clock, http, cancellationToken)).RequireAuthorization();
app.MapGet("/api/packs/{id}/pack.pdf", (string id, PackStore store, [FromServices] SanfBox.Application.Suppliers.IPackCacheStore? cache, [FromServices] SanfBox.Application.Settings.IAccountUsageStore? usage, [FromServices] IConfiguration configuration, TimeProvider clock, HttpContext http, CancellationToken cancellationToken) => PackFileAsync(id, PackFormat.Pdf, store, cache, usage, configuration, clock, http, cancellationToken)).RequireAuthorization();
app.MapGet("/api/packs/{id}/pack.xlsx", (string id, PackStore store, [FromServices] SanfBox.Application.Suppliers.IPackCacheStore? cache, [FromServices] SanfBox.Application.Settings.IAccountUsageStore? usage, [FromServices] IConfiguration configuration, TimeProvider clock, HttpContext http, CancellationToken cancellationToken) => PackFileAsync(id, PackFormat.Xlsx, store, cache, usage, configuration, clock, http, cancellationToken)).RequireAuthorization();

app.MapPost("/api/imports", async (
    HttpContext http,
    [FromServices] SanfBox.Application.Importing.ImportService? importing,
    CancellationToken cancellationToken) =>
{
    if (importing is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var accountId = AccountOf(http);
    if (accountId is null)
    {
        return Results.Unauthorized();
    }

    SanfBox.Api.ImportUpload.CapBody(http);

    // A body that says up front it is too big is answered without reading it.
    if (SanfBox.Api.ImportUpload.DeclaresTooMuch(http.Request))
    {
        return Results.Json(new { error = SanfBox.Api.ImportUpload.TooLargeSentence }, statusCode: StatusCodes.Status413PayloadTooLarge);
    }

    var form = await http.Request.ReadFormAsync(cancellationToken).ConfigureAwait(false);
    var file = form.Files["file"] ?? form.Files.FirstOrDefault();
    if (file is null || file.Length == 0)
    {
        return Results.BadRequest(new { error = "مفيش ملف في الطلب." });
    }

    var supplierId = form["supplierId"].FirstOrDefault();
    await using var content = file.OpenReadStream();
    var outcome = await importing
        .PreviewAsync(accountId, supplierId, file.FileName, content, SanfBox.Domain.Importing.ImportLimits.Default, cancellationToken)
        .ConfigureAwait(false);

    return Results.Ok(ImportView(outcome));
}).RequireAuthorization().DisableAntiforgery();

app.MapPost("/api/imports/{id}/commit", async (
    string id,
    HttpContext http,
    [FromServices] SanfBox.Application.Importing.ImportService? importing,
    CancellationToken cancellationToken) =>
{
    if (importing is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var accountId = AccountOf(http);
    if (accountId is null)
    {
        return Results.Unauthorized();
    }

    var outcome = await importing
        .CommitAsync(accountId, id, SanfBox.Domain.Importing.ImportLimits.Default, cancellationToken)
        .ConfigureAwait(false);

    // An import id that belongs to another account is not found here, because the store never reaches it.
    return outcome is null ? Results.NotFound(new { error = "الاستيراد ده مش موجود." }) : Results.Ok(ImportView(outcome));
}).RequireAuthorization();

// A product an operator types in, with an optional picture. The same ceiling as an import applies, and the values go
// through the same rules a file's values do.
app.MapPost("/api/imports/products", async (
    HttpContext http,
    [FromServices] SanfBox.Application.Importing.ImportService? importing,
    CancellationToken cancellationToken) =>
{
    if (importing is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var accountId = AccountOf(http);
    if (accountId is null)
    {
        return Results.Unauthorized();
    }

    SanfBox.Api.ImportUpload.CapBody(http);
    if (SanfBox.Api.ImportUpload.DeclaresTooMuch(http.Request))
    {
        return Results.Json(new { error = SanfBox.Api.ImportUpload.TooLargeSentence }, statusCode: StatusCodes.Status413PayloadTooLarge);
    }

    var form = await http.Request.ReadFormAsync(cancellationToken).ConfigureAwait(false);

    SanfBox.Application.Importing.ImportPicture? picture = null;
    var image = form.Files["image"] ?? form.Files.FirstOrDefault();
    if (image is { Length: > 0 })
    {
        await using var content = image.OpenReadStream();
        var bytes = await SanfBox.Domain.Importing.BoundedRead
            .ReadAsync(content, SanfBox.Domain.Importing.ImportImage.MaxBytes, cancellationToken)
            .ConfigureAwait(false);

        if (bytes is null)
        {
            return Results.Json(
                new { error = $"الصورة أكبر من {SanfBox.Domain.Importing.ImportImage.MaxBytes / (1024 * 1024)} ميجابايت." },
                statusCode: StatusCodes.Status413PayloadTooLarge);
        }

        picture = new SanfBox.Application.Importing.ImportPicture(image.FileName, bytes);
    }

    var input = new SanfBox.Application.Importing.ManualProductInput(
        form["title"].FirstOrDefault(),
        form["sku"].FirstOrDefault(),
        form["category"].FirstOrDefault(),
        form["unitPrice"].FirstOrDefault(),
        form["cartonPrice"].FirstOrDefault(),
        form["currency"].FirstOrDefault(),
        form["unit"].FirstOrDefault(),
        form["unitsPerCarton"].FirstOrDefault(),
        form["minimumOrder"].FirstOrDefault(),
        form["supplierId"].FirstOrDefault());

    var result = await importing.CreateManualAsync(accountId, input, picture, cancellationToken).ConfigureAwait(false);

    return result.Created
        ? Results.Ok(new
        {
            productId = result.ProductId,
            offerId = result.OfferId,
            faults = result.Faults.Select(fault => new { code = fault.Code, detail = fault.Detail }),
        })
        : Results.BadRequest(new
        {
            error = "المنتج مش اتسجل.",
            faults = result.Faults.Select(fault => new { code = fault.Code, detail = fault.Detail }),
            // The third path that can return a row fault, and it carries the same label: a screen prints what it is given,
            // so a path that forgets one renders "undefined" where a word belongs.
            rowFaults = result.RowFaults.Select(fault => new
            {
                row = fault.Row,
                field = fault.Field,
                fieldLabel = SanfBox.Domain.Importing.ImportFieldLabels.For(fault.Field),
                code = fault.Code,
                detail = fault.Detail,
            }),
        });
}).RequireAuthorization().DisableAntiforgery();

// A batch of product pictures. Each picture becomes a product whose name is marked as inferred from its file name.
app.MapPost("/api/imports/pictures", async (
    HttpContext http,
    [FromServices] SanfBox.Application.Importing.ImportService? importing,
    CancellationToken cancellationToken) =>
{
    if (importing is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var accountId = AccountOf(http);
    if (accountId is null)
    {
        return Results.Unauthorized();
    }

    SanfBox.Api.ImportUpload.CapBody(http);
    if (SanfBox.Api.ImportUpload.DeclaresTooMuch(http.Request))
    {
        return Results.Json(new { error = SanfBox.Api.ImportUpload.TooLargeSentence }, statusCode: StatusCodes.Status413PayloadTooLarge);
    }

    var form = await http.Request.ReadFormAsync(cancellationToken).ConfigureAwait(false);
    var pictures = new List<SanfBox.Application.Importing.ImportPicture>();

    foreach (var file in form.Files)
    {
        if (file.Length == 0)
        {
            continue;
        }

        await using var content = file.OpenReadStream();
        var bytes = await SanfBox.Domain.Importing.BoundedRead
            .ReadAsync(content, SanfBox.Domain.Importing.ImportImage.MaxBytes, cancellationToken)
            .ConfigureAwait(false);

        // An oversized picture is skipped by name rather than failing the batch: the rest still goes in.
        pictures.Add(new SanfBox.Application.Importing.ImportPicture(file.FileName, bytes ?? []));
    }

    if (pictures.Count == 0)
    {
        return Results.BadRequest(new { error = "مفيش صور في الطلب." });
    }

    var outcome = await importing
        .CreateFromPicturesAsync(accountId, form["supplierId"].FirstOrDefault(), pictures, cancellationToken)
        .ConfigureAwait(false);

    // Nothing accepted is a refusal with the per-file reasons, not a record of an empty import.
    return outcome.Run is null
        ? Results.BadRequest(new
        {
            error = "مفيش صور صالحة في الطلب.",
            faults = outcome.FileFaults.Select(fault => new { code = fault.Code, detail = fault.Detail }),
            rowFaults = outcome.RowFaults.Select(fault => new
            {
                row = fault.Row,
                field = fault.Field,
                // The word for the field travels with the fault, from the one map that knows the keys: a screen never has to
                // translate a payload's vocabulary, and a key added to a refusal cannot reach a person without a label.
                fieldLabel = SanfBox.Domain.Importing.ImportFieldLabels.For(fault.Field),
                code = fault.Code,
                detail = fault.Detail,
            }),
        })
        : Results.Ok(ImportView(outcome));
}).RequireAuthorization().DisableAntiforgery();

app.MapGet("/api/imports", async (
    HttpContext http,
    [FromServices] SanfBox.Application.Importing.IImportStore? imports,
    CancellationToken cancellationToken) =>
{
    if (imports is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var accountId = AccountOf(http);
    if (accountId is null)
    {
        return Results.Unauthorized();
    }

    var runs = await imports.ListAsync(accountId, cancellationToken).ConfigureAwait(false);
    return Results.Ok(runs.Select(run => new
    {
        id = run.Id,
        source = run.Source.ToString(),
        fileName = run.FileName,
        state = run.State.ToString(),
        rows = run.RowCount,
        faults = run.FaultCount,
        committed = run.CommittedCount,
        createdAt = run.CreatedAt,
        committedAt = run.CommittedAt,
    }));
}).RequireAuthorization();

/// <summary>What the screen gets for a preview or a commit: the record, the mapping, the rows and every fault.</summary>
static object PackageDraftView(SanfBox.Domain.Packaging.PackageDraft draft) => new
{
    id = draft.Id,
    supplierId = draft.SupplierId,
    formats = draft.Formats,
    rowCap = draft.RowCap,
    version = draft.Version,
    createdAt = draft.CreatedAt,
    approvedPrice = draft.ApprovedPrice,
    approvedPriceCurrency = draft.ApprovedPriceCurrency,
    hasApprovedPrice = draft.HasApprovedPrice,
};

static object ImportView(SanfBox.Application.Importing.ImportOutcome outcome) => new
{
    id = outcome.Run?.Id,
    supplierId = outcome.Run?.SupplierId,
    source = outcome.Preview.Source.ToString(),
    fileName = outcome.Preview.FileName,
    digest = outcome.Preview.Digest,
    alreadyImported = outcome.AlreadyImported,
    state = outcome.Run?.State.ToString(),
    rows = outcome.Preview.Rows.Count,
    committed = outcome.Run?.CommittedCount ?? 0,
    columns = outcome.Preview.Map.Columns.Select(column => new { index = column.Index, header = column.Header, field = column.Field.ToString() }),
    faults = outcome.FileFaults.Select(fault => new { code = fault.Code, detail = fault.Detail }),
    rowFaults = outcome.RowFaults.Select(fault => new
    {
        row = fault.Row,
        field = fault.Field,
        // The word for the field travels with the fault, from the one map that knows the keys: a screen never has to
        // translate a payload's vocabulary, and a key added to a refusal cannot reach a person without a label.
        fieldLabel = SanfBox.Domain.Importing.ImportFieldLabels.For(fault.Field),
        code = fault.Code,
        detail = fault.Detail,
    }),
    preview = outcome.Preview.Rows.Take(200).Select(row => new
    {
        row = row.Row,
        title = row.Title,
        sku = row.Sku,
        category = row.Category,
        unitPrice = row.UnitPrice,
        cartonPrice = row.CartonPrice,
        currency = row.Currency,
        unit = row.Unit,
        unitsPerCarton = row.UnitsPerCarton,
        minimumOrder = row.MinimumOrder,
    }),
};


app.Run();
return 0;


static string? AccountOf(HttpContext http) => http.User.FindFirstValue(ClaimTypes.NameIdentifier);

/// <summary>The contact kind somebody named, or false when it is not one of the kinds this product keeps.</summary>
static bool TryParseContactKind(string? raw, out SanfBox.Domain.Channels.ContactKind kind)
{
    kind = SanfBox.Domain.Channels.ContactKind.Other;
    if (string.IsNullOrWhiteSpace(raw))
    {
        return false;
    }

    return Enum.TryParse(raw.Trim(), ignoreCase: true, out kind)
        && Enum.IsDefined(kind)
        && !int.TryParse(raw.Trim(), out _);
}

/// <summary>The account's finite limits as configuration sets them, read in one place so two routes cannot disagree about a number.</summary>
static SanfBox.Application.Settings.AccountQuotas QuotasOf(IConfiguration configuration) => SanfBox.Application.Settings.AccountQuotas.For(
    configuration.GetValue<int?>("Quotas:Sources"),
    configuration.GetValue<int?>("Quotas:Rows"),
    configuration.GetValue<int?>("Quotas:Images"),
    configuration.GetValue<int?>("Quotas:ExportsPerHour"),
    configuration.GetValue<int?>("Quotas:ParallelBuilds"));

/// <summary>The hour's export allowance.</summary>
static int ExportLimitOf(IConfiguration configuration) => QuotasOf(configuration).ExportsPerHour;

/// <summary>
/// The identity key of a cached source, derived through the same function the build uses when it names a source. The cache stores the raw
/// handle or address; the routes carry the identity key. Comparing the two without this was a real defect: every build looked like a new
/// source, so once an account reached its ceiling it could not rebuild anything at all.
/// </summary>
static string SourceKeyOf(SanfBox.Application.Suppliers.SupplierKind kind, string value) =>
    SanfBox.Domain.Suppliers.SourceIdentity.Key(
        kind == SanfBox.Application.Suppliers.SupplierKind.TelegramChannel
            ? SanfBox.Domain.Suppliers.SourceKind.TelegramChannel
            : SanfBox.Domain.Suppliers.SourceKind.Website,
        value);

/// <summary>
/// The source ceiling: how many distinct sources this account may build from. It is checked at the same entry as the build slot, because
/// both are ceilings on what a build may start, and it counts the sources the account has actually built from - the cache is the record of
/// that - so a build of a source already used is never refused for being one too many.
/// </summary>
static async Task<IResult?> SourceCeilingAsync(
    SanfBox.Application.Suppliers.IPackCacheStore? cache,
    string accountId,
    IReadOnlyList<string> buildKeys,
    int limit,
    CancellationToken cancellationToken)
{
    if (cache is null || buildKeys.Count == 0)
    {
        return null;
    }

    var used = SanfBox.Application.Suppliers.PackCacheList
        .ForAccount(await cache.ListAsync(cancellationToken).ConfigureAwait(false), accountId)
        .Select(summary => SourceKeyOf(summary.Kind, summary.Value))
        .ToHashSet(StringComparer.Ordinal);

    var isNewSource = buildKeys.Any(key => !used.Contains(key));
    if (!isNewSource || used.Count < limit)
    {
        return null;
    }

    return Results.Json(
        new { error = $"وصلت لحد المصادر في الباقة: {SanfBox.Domain.Exporting.ExportDates.Digits(limit.ToString(System.Globalization.CultureInfo.InvariantCulture))} مصدر. البناء من مصدر اتبنى منه قبل كده مش بيتحسب." },
        statusCode: 429);
}

/// <summary>
/// The row ceiling: how many product rows one export may carry. It is checked at the export, not at the build, because the row count is a
/// property of what the buyer receives rather than of how much was read to produce it. A pack whose row count is not recorded cannot be
/// measured, so it is not refused - an unknown is not evidence of an oversize export, and inventing a number would refuse work that is
/// within the limit.
/// </summary>
static async Task<IResult?> RowCeilingAsync(
    SanfBox.Application.Suppliers.IPackCacheStore? cache,
    string accountId,
    IReadOnlyList<string> packIds,
    int limit,
    CancellationToken cancellationToken)
{
    if (cache is null || packIds.Count == 0)
    {
        return null;
    }

    var summaries = SanfBox.Application.Suppliers.PackCacheList.ForAccount(
        await cache.ListAsync(cancellationToken).ConfigureAwait(false),
        accountId);

    var carried = summaries
        .Where(summary => packIds.Contains(summary.Id, StringComparer.Ordinal))
        .ToList();

    // A row with no recorded row count cannot be measured, and an unmeasurable export is refused rather than waved through: a pack with no
    // products is not a pack this product builds, so a zero here means the count was never written. The merchant rebuilds once and the
    // export is correct from then on.
    if (carried.Any(summary => summary.ProductCount <= 0))
    {
        return Results.Json(
            new { error = "الباك ده مش متسجل فيه عدد الصفوف، فمش هنقدر نتأكد إنه جوّه الحد. استخرجه تاني الأول." },
            statusCode: 429);
    }

    var rows = carried.Sum(summary => summary.ProductCount);

    if (rows <= limit)
    {
        return null;
    }

    return Results.Json(
        new { error = $"التصدير ده فيه {SanfBox.Domain.Exporting.ExportDates.Digits(rows.ToString(System.Globalization.CultureInfo.InvariantCulture))} صف، وحد الصفوف في الباقة {SanfBox.Domain.Exporting.ExportDates.Digits(limit.ToString(System.Globalization.CultureInfo.InvariantCulture))} صف. ضيّق الفلتر أو صدّر مورد واحد." },
        statusCode: 429);
}

/// <summary>
/// The image ceiling: how many pictures one export may carry. Same rule as the row ceiling - counted from what the cache recorded at build
/// time, checked before the slot is spent - because a picture is as much part of what the buyer receives as a row is.
/// </summary>
static async Task<IResult?> ImageCeilingAsync(
    SanfBox.Application.Suppliers.IPackCacheStore? cache,
    string accountId,
    IReadOnlyList<string> packIds,
    int limit,
    CancellationToken cancellationToken)
{
    if (cache is null || packIds.Count == 0)
    {
        return null;
    }

    var summaries = SanfBox.Application.Suppliers.PackCacheList.ForAccount(
        await cache.ListAsync(cancellationToken).ConfigureAwait(false),
        accountId);

    var carried = summaries
        .Where(summary => packIds.Contains(summary.Id, StringComparer.Ordinal))
        .ToList();

    // Null means nobody recorded the count - a row from before the column existed - so it is refused rather than guessed at. Zero is a real
    // answer: a build that read text only carries no pictures, and refusing it would refuse every text-only export.
    if (carried.Any(summary => summary.ImageCount is null))
    {
        return Results.Json(
            new { error = "الباك ده مش متسجل فيه عدد الصور، فمش هنقدر نتأكد إنه جوّه الحد. استخرجه تاني الأول." },
            statusCode: 429);
    }

    var images = carried.Sum(summary => summary.ImageCount ?? 0);

    if (images <= limit)
    {
        return null;
    }

    return Results.Json(
        new { error = $"التصدير ده فيه {SanfBox.Domain.Exporting.ExportDates.Digits(images.ToString(System.Globalization.CultureInfo.InvariantCulture))} صورة، وحد الصور في الباقة {SanfBox.Domain.Exporting.ExportDates.Digits(limit.ToString(System.Globalization.CultureInfo.InvariantCulture))} صورة. ضيّق الفلتر أو صدّر من غير صور." },
        statusCode: 429);
}

/// <summary>
/// Takes one of this account's build slots, or answers the refusal. A build slot is not a per-hour count: it is held from the moment a
/// build starts until it settles, which is what "two builds at once" means. The release lives at each settle path, named there.
/// </summary>
static async Task<IResult?> TakeBuildSlotAsync(
    HttpContext http,
    SanfBox.Application.Settings.IAccountUsageStore? usage,
    int limit,
    TimeProvider clock,
    CancellationToken cancellationToken)
{
    if (usage is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var allowed = await usage
        .TryAcquireSlotAsync(
            account,
            SanfBox.Application.Settings.AccountUsageWindow.Build,
            limit,
            clock.GetUtcNow(),
            SanfBox.Application.Settings.AccountUsageWindow.SlotStaleAfter,
            cancellationToken)
        .ConfigureAwait(false);

    return allowed
        ? null
        : Results.Json(
            new { error = $"وصلت لحد البناء في نفس الوقت: {SanfBox.Domain.Exporting.ExportDates.Digits(limit.ToString(System.Globalization.CultureInfo.InvariantCulture))} بناء. استنى واحد يخلص وجرّب تاني." },
            statusCode: 429);
}

/// <summary>
/// One file out of a pack, counted before it is served. The three formats share this rather than each calling the store, because the
/// next format added would otherwise be the one that skips the limit.
/// </summary>
static async Task<IResult> PackFileAsync(
    string id,
    PackFormat format,
    PackStore store,
    SanfBox.Application.Suppliers.IPackCacheStore? cache,
    SanfBox.Application.Settings.IAccountUsageStore? usage,
    IConfiguration configuration,
    TimeProvider clock,
    HttpContext http,
    CancellationToken cancellationToken)
{
    // The ceilings are checked before the slot is spent: an export refused for being too large has not exported anything, and charging it
    // would let a refusal eat an allowance.
    if (AccountOf(http) is { } account
        && await RowCeilingAsync(cache, account, [id], QuotasOf(configuration).Rows, cancellationToken).ConfigureAwait(false) is { } tooManyRows)
    {
        return tooManyRows;
    }

    if (AccountOf(http) is { } picturedAccount
        && await ImageCeilingAsync(cache, picturedAccount, [id], QuotasOf(configuration).Images, cancellationToken).ConfigureAwait(false) is { } tooManyImages)
    {
        return tooManyImages;
    }

    var refused = await TakeExportSlotAsync(http, usage, ExportLimitOf(configuration), clock, cancellationToken).ConfigureAwait(false);
    if (refused is not null)
    {
        return refused;
    }

    return await store.FileAsync(id, format, cache, AccountOf(http), cancellationToken).ConfigureAwait(false);
}

/// <summary>
/// Takes one export slot for this account, or answers the refusal. One function so every export route counts the same way and against the
/// same window; a route that counted its own way would give an account two allowances.
/// </summary>
static async Task<IResult?> TakeExportSlotAsync(
    HttpContext http,
    SanfBox.Application.Settings.IAccountUsageStore? usage,
    int limit,
    TimeProvider clock,
    CancellationToken cancellationToken)
{
    if (usage is null)
    {
        // No database means no counter, and an export that cannot be counted is refused rather than allowed: the limit is the point.
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var account = AccountOf(http);
    if (account is null)
    {
        return Results.Unauthorized();
    }

    var window = SanfBox.Application.Settings.AccountUsageWindow.Hour(
        SanfBox.Application.Settings.AccountUsageWindow.ExportPrefix,
        clock.GetUtcNow());

    var allowed = await usage.TryConsumeAsync(account, window, limit, cancellationToken).ConfigureAwait(false);
    return allowed
        ? null
        : Results.Json(
            new { error = $"وصلت لحد التصدير في الساعة: {SanfBox.Domain.Exporting.ExportDates.Digits(limit.ToString(System.Globalization.CultureInfo.InvariantCulture))} مرة. جرّب بعد شوية." },
            statusCode: 429);
}

/// <summary>
/// The supplier's title for a built pack, read from the cache summary that built it. The handle is what the store records; the title is
/// what the buyer reads, and the manifest carries both. A pack whose summary is gone falls back to the handle rather than to an empty
/// field, because an unnamed supplier on a manifest cannot be traced.
/// </summary>
static async Task<string> SupplierTitleForAsync(
    SanfBox.Application.Suppliers.IPackCacheStore? cache,
    string accountId,
    string packId,
    string handle,
    CancellationToken cancellationToken)
{
    if (cache is null)
    {
        return handle;
    }

    var summaries = SanfBox.Application.Suppliers.PackCacheList.ForAccount(
        await cache.ListAsync(cancellationToken).ConfigureAwait(false),
        accountId);

    var summary = summaries.FirstOrDefault(row => string.Equals(row.Id, packId, StringComparison.Ordinal));
    return summary is null ? handle : SupplierTitleOf(summary.SummaryJson) ?? handle;
}

/// <summary>The supplier's title out of a cached summary, so a file is named the way its own download would name it.</summary>
static string? SupplierTitleOf(string? summaryJson)
{
    if (string.IsNullOrWhiteSpace(summaryJson))
    {
        return null;
    }

    try
    {
        return System.Text.Json.Nodes.JsonNode.Parse(summaryJson)?["supplier"]?["title"]?.GetValue<string>();
    }
    catch (System.Text.Json.JsonException)
    {
        return null;
    }
}

static object OfferView(SanfBox.Domain.Catalogue.SupplierOffer offer) => new
{
    id = offer.OfferId,
    supplierId = offer.SupplierId,
    sku = offer.SourceSku,
    variant = offer.VariantName,
    saleUnit = offer.SaleUnit,
    unitsPerCarton = offer.UnitsPerCarton,
    minimumOrder = offer.MinimumOrderQuantity,
    stock = offer.StockState.ToString(),
    stockQuantity = offer.StockQuantity,
    revisions = offer.Prices.Select(revision => new
    {
        id = revision.RevisionId,
        effectiveAt = revision.EffectiveAt,
        observedAt = revision.ObservedAt,
        source = revision.Source.ToString(),
        tiers = revision.Tiers.Select(TierView),
    }),
};

static object TierView(SanfBox.Domain.Catalogue.PriceTier tier) => new
{
    kind = tier.Kind.ToString(),
    amount = tier.Price.Amount,
    currency = tier.Price.Currency,
    known = tier.Price.IsKnown,
    minimumQuantity = tier.MinimumQuantity,
    maximumQuantity = tier.MaximumQuantity,
    audience = tier.Audience,
    saleUnit = tier.SaleUnit,
    calculated = tier.Calculated,
};

static string Actor(HttpContext http) =>
    http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";

static object DirectoryView(SanfBox.Application.Suppliers.DirectoryEntry entry) => new
{
    id = entry.SupplierId,
    title = entry.Title,
    visibility = entry.Visibility.ToString(),
    category = entry.Category,
    geography = entry.Geography,
    tags = entry.Tags,
    sources = entry.Sources.Select(source => new
    {
        kind = source.Kind.ToString(),
        value = source.Value,
        status = source.Status.ToString(),
        identityKey = source.IdentityKey,
        proposedBy = source.ProposedBy,
        qualifiedAt = source.QualifiedAt,
    }),
};

static object SupplierView(SanfBox.Application.Suppliers.SupplierRecord row) => new
{
    id = row.Id,
    kind = row.Kind == SanfBox.Application.Suppliers.SupplierKind.TelegramChannel ? "telegram" : "website",
    value = row.Value,
    title = row.Title,
    tags = row.Tags,
    createdAt = row.CreatedAt,
};

static bool TryParseKind(string? kind, out SanfBox.Application.Suppliers.SupplierKind parsed)
{
    parsed = SanfBox.Application.Suppliers.SupplierKind.TelegramChannel;
    if (string.IsNullOrWhiteSpace(kind))
    {
        return false;
    }

    if (string.Equals(kind, "telegram", StringComparison.OrdinalIgnoreCase))
    {
        return true;
    }

    if (string.Equals(kind, "website", StringComparison.OrdinalIgnoreCase))
    {
        parsed = SanfBox.Application.Suppliers.SupplierKind.Website;
        return true;
    }

    return false;
}

internal sealed record DirectorySourceModel(string Kind, string Value, string? Status, string? ProposedBy, string? Reason);

internal sealed record DirectorySourceStatusModel(string IdentityKey, string Status, string? Reason);

internal sealed record DirectoryVisibilityModel(string Visibility, string? Reason);

internal sealed record BuildPackRequestModel(string? Channel, string? Store, int? Days, int? MaxPosts, bool? ReadPictures, bool? Force, string? BuildId);

internal sealed record ProviderSecretModel(string? Secret);

internal sealed record ModelChoiceModel(string? Model);

internal sealed record SignInModel(string? Email, string? Password);

internal sealed record AllowAccountModel(string? Email, string? Role, int? Allowance);

internal sealed record AllowanceModel(int? Allowance);

internal sealed record BulkAccountsModel(string? Action, string[]? Ids, int? Allowance);

internal sealed record RoleModel(string? Role);

internal sealed record SupplierModel(string? Kind, string? Value, string? Title, string[]? Tags);

internal sealed record CatalogueOfferModel(
    string? OfferId,
    string? SupplierId,

    /// <summary>The product's name. Required: a product always has one, and an offer with no product is invisible to the name
    /// and category filters.</summary>
    string? Title,

    string? Sku,
    string? Variant,
    string? SaleUnit,
    int? UnitsPerCarton,
    int? MinimumOrder,
    string? Stock,
    int? StockQuantity);

internal sealed record CatalogueTierModel(
    string? Kind,
    decimal? Amount,
    string? Currency,
    int? MinimumQuantity,
    int? MaximumQuantity,
    string? Audience,
    string? SaleUnit,
    bool? Calculated);

internal sealed record CataloguePriceModel(
    string? EffectiveAt,
    string? SourceReference,
    CatalogueTierModel[]? Tiers);

internal sealed record ForgotModel(string? Email);

internal sealed record ResetModel(string? Token, string? Password);

internal sealed record EmailProviderModel(string? Kind, string? Name, string? Host, int? Port, string? UserName, string? Secret, string? FromAddress, bool? IsActive);

internal sealed record OperatorActionModel(string? RowKey, string? Kind, string? Field, string? OldValue, string? NewValue, string? Reason, string? Evidence);

internal sealed record PackageDraftModel(string? SupplierId, string[]? Formats, int? RowCap);

internal sealed record SettingsModel(int? TableSampleSize, bool? CountEmptySearches, bool? LocalOnly, bool? GeminiEnabled, bool? CloudflareEnabled, int? SupplierCacheHours);

internal sealed record EmailTemplateModel(string? Subject, string? Body, string? ButtonLabel);

/// <summary>Placing a pilot order: the package, the amount, and the currency it is quoted in.</summary>
/// <summary>A contact the operator records by hand: a kind and a value, validated by the one rule in the domain.</summary>
internal sealed record TypedContactModel(string? Kind, string? Value);

internal sealed record PlaceOrderModel(string? DraftId, decimal? Amount, string? Currency, string? PackId = null);

/// <summary>Confirming one: what a person saw on a statement, and who looked.</summary>
internal sealed record ConfirmOrderModel(string? SettlementReference, decimal? Amount, string? VerifiedBy);

/// <summary>Refusing one, with the reason kept.</summary>
internal sealed record RejectOrderModel(string? Reason);

/// <summary>Giving money back: the amount, the reason in the operator's words, and who did it.</summary>
internal sealed record RefundOrderModel(decimal? Amount, string? Reason, string? By);

/// <summary>
/// One order as a screen reads it. The download window and whether it is open right now are both answered here, from the order's
/// own rule, so no client computes a second answer that could disagree with the server's.
/// </summary>
internal static class PilotOrderViews
{
    internal static object Of(SanfBox.Domain.Publishing.PilotOrder order, DateTimeOffset now) => new
    {
        reference = order.Reference,
        state = order.State.ToString(),
        draftId = order.DraftId,
        version = order.Version,
        amount = order.Amount,
        currency = order.Currency,
        placedAt = order.PlacedAt,
        confirmedAt = order.ConfirmedAt,
        rejectedAt = order.RejectedAt,
        rejectionReason = order.RejectionReason,
        downloadExpiresAt = order.DownloadExpiresAt,
        canDownload = order.CanDownloadAt(now),
        settlement = order.Settled is { } settlement
            ? new { reference = settlement.Reference, amount = settlement.Amount, verifiedBy = settlement.VerifiedBy, verifiedAt = settlement.VerifiedAt }
            : null,
        refund = order.GivenBack is { } refund
            ? new { amount = refund.Amount, reason = refund.Reason, refundedBy = refund.RefundedBy, refundedAt = refund.RefundedAt }
            : null,
    };
}

/// <summary>The price an operator approved for a package: an amount and the currency it is quoted in.</summary>
internal sealed record PackagePriceModel(decimal? Amount, string? Currency);

/// <summary>An order the capture environment seeds with its payment verified in the past, so a closed window can be photographed.</summary>
internal sealed record BackdatedOrderModel(string? DraftId, decimal? Amount, string? Currency, int? DaysAgo);
