using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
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
        sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddSingleton<SanfBox.Application.Suppliers.ISupplierSignalProbe>(sp => new SanfBox.Infrastructure.Telegram.TelegramSignalProbe(
        new HttpClient(),
        sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<SanfBox.Infrastructure.Telegram.TelegramOptions>>().Value));
    builder.Services.AddSingleton<SanfBox.Application.Suppliers.ISupplierStore>(sp => new SanfBox.Infrastructure.Persistence.EfSupplierStore(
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
}

var app = builder.Build();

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
            error = "مفيش حسابات متظبطة، فالـ API مش بيشتغل. ظبّط ConnectionStrings:SanfBox و Security:MasterKey و Accounts:OwnerEmail الأول.",
        }).ConfigureAwait(false);
        return;
    }

    await next(context).ConfigureAwait(false);
});

app.UseAuthentication();
app.UseAuthorization();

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

// Without a build there is no index.html anywhere the API can serve, so the URL used to answer 404 and
// the screen looked broken. Say what is missing instead of answering nothing.
if (!Directory.Exists(builtFrontend))
{
    app.MapGet("/", () => Results.Content(
        "<!doctype html><html lang=\"ar\" dir=\"rtl\"><meta charset=\"utf-8\">"
        + "<title>Sanf Box</title><body style=\"font-family:system-ui;padding:24px;line-height:1.7\">"
        + "<h1>الشاشة محتاجة build الأول</h1>"
        + "<p>شغّل من جذر المستودع:</p><pre>cd frontend\nnpm ci\nnpm run build</pre>"
        + "<p>وبعدها افتح الصفحة تاني. الـ API شغال: <code>/api/health</code>.</p></body></html>",
        "text/html; charset=utf-8"));
}

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));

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

    var role = Enum.TryParse<SanfBox.Application.Accounts.AccountRole>(body.Role, ignoreCase: true, out var parsed)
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

    if (body.Allowance is null or < 0)
    {
        return Results.BadRequest(new { error = "الحد لازم يكون صفر أو أكتر." });
    }

    await accounts.SetAllowanceAsync(id, body.Allowance.Value, cancellationToken).ConfigureAwait(false);
    var row = await accounts.FindByIdAsync(id, cancellationToken).ConfigureAwait(false);
    return row is null
        ? Results.NotFound(new { error = "الحساب ده مش موجود." })
        : Results.Ok(new { id = row.Id, allowance = row.Allowance, used = row.Used, remaining = row.Remaining });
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

    if (!Enum.TryParse<SanfBox.Application.Accounts.AccountRole>(body.Role, ignoreCase: true, out var role)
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

app.MapPost("/api/packs", async (
    BuildPackRequestModel request,
    BuildSanfBoxHandler channelHandler,
    BuildStorePackHandler storeHandler,
    PackStore store,
    IServiceProvider services,
    HttpContext http,
    [FromServices] SanfBox.Application.Accounts.IAccountStore? accounts,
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

    // The try is checked before anything is built, and spent only if a pack comes out with products in
    // it: a channel that answered with nothing usable costs nothing.
    var accountId = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
    var account = accounts is null || accountId is null
        ? null
        : await accounts.FindByIdAsync(accountId, cancellationToken).ConfigureAwait(false);

    if (account is not null && account.Remaining <= 0)
    {
        return Results.Json(
            new { error = "خلاص استهلكت كل المحاولات المسموح بيها (" + account.Allowance.ToString(System.Globalization.CultureInfo.InvariantCulture) + "). اطلب من الأدمن يزودها." },
            statusCode: 403);
    }

    // A supplier whose channel has published nothing since the last pull is served from the cache: no
    // pull, no model call, and the files are already made. The signal is the newest post id, one preview
    // page; when it cannot be read, the pull happens and the cache is refreshed.
    var cache = services.GetService<SanfBox.Application.Suppliers.IPackCacheStore>();
    var probe = services.GetService<SanfBox.Application.Suppliers.ISupplierSignalProbe>();
    var settings = services.GetRequiredService<SanfBox.Application.Accounts.AccountsOptions>();

    if (cache is not null && probe is not null)
    {
        var signal = await probe.ForChannelAsync(handle, cancellationToken).ConfigureAwait(false);
        var cached = await cache.FindAsync(SanfBox.Application.Suppliers.SupplierKind.TelegramChannel, handle.Value, cancellationToken).ConfigureAwait(false);

        if (cached is not null
            && signal is not null
            && string.Equals(cached.Signal, signal, StringComparison.Ordinal)
            && cached.BuiltAt.AddHours(settings.SupplierCacheHours) > DateTimeOffset.UtcNow)
        {
            var cachedId = store.SaveCached(cached.Docx, cached.Pdf);
            return Results.Ok(CachedSummary(cached.SummaryJson, cachedId));
        }
    }

    // The model he picked decides the path: a model that reads pictures means the vision path with that
    // model, anything else means the local OCR path. Which one it was is recorded on the pack.
    var plan = await PackPlan
        .ResolveAsync(services, cancellationToken)
        .ConfigureAwait(false);

    BuildPackResult built;
    try
    {
        var handler = plan.Mode == SanfBox.Domain.Catalogue.PackMode.Vision
            ? PackPlan.VisionHandler(services, plan)
            : channelHandler;

        built = await handler
            .HandleAsync(new BuildPackRequest(handle, window, ReadPictures: request.ReadPictures ?? true) { Mode = plan.Mode }, null, cancellationToken)
            .ConfigureAwait(false);
    }
    catch (PackBuildException error)
    {
        // The reason the channel could not be read is the whole answer: an empty 500 threw it away and
        // the screen could only say that something went wrong.
        return Results.BadRequest(new { error = error.Message });
    }
    catch (ChannelSourceException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }

    if (cache is not null && probe is not null && built.Document.Products.Count > 0)
    {
        var signal = await probe.ForChannelAsync(handle, cancellationToken).ConfigureAwait(false);
        await cache.SaveAsync(
            new SanfBox.Application.Suppliers.PackCacheEntry(
                string.Empty,
                SanfBox.Application.Suppliers.SupplierKind.TelegramChannel,
                handle.Value,
                signal,
                built.Document.Products.Count,
                System.Text.Json.JsonSerializer.Serialize(store.Summary(string.Empty, built)),
                store.Bytes(built, SanfBox.Application.Ports.PackFormat.Docx),
                store.Bytes(built, SanfBox.Application.Ports.PackFormat.Pdf),
                DateTimeOffset.UtcNow),
            cancellationToken).ConfigureAwait(false);
    }

    if (account is not null && (!settings.ChargeOnlyWhenProducts || built.Document.Products.Count > 0))
    {
        await accounts!.CountBuildAsync(account.Id, cancellationToken).ConfigureAwait(false);
    }

    var id = store.Save(built);
    return Results.Ok(store.Summary(id, built));
}).RequireAuthorization().WithName("CreatePack");

// The admin screen's Providers section. A stored credential is shown as its masked tail and never as
// the value: the API has no route that returns a secret, by design.
app.MapGet("/api/providers", async ([FromServices] IProviderCredentialStore? credentials, CancellationToken cancellationToken) =>
{
    if (credentials is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة، فمفاتيح البروفايدرز مش هتتحفظ. ظبّط ConnectionStrings:SanfBox و Security:MasterKey، وبعدها شغّل sanfbox --check-secrets." }, statusCode: 503);
    }

    var stored = await credentials.ListAsync(cancellationToken).ConfigureAwait(false);
    return Results.Ok(stored.Select(state => new { provider = state.Provider, maskedTail = state.MaskedTail, selectedModel = state.SelectedModel, updatedAt = state.UpdatedAt }));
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
    CancellationToken cancellationToken) =>
{
    if (credentials is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة، فمفاتيح البروفايدرز مش هتتحفظ. ظبّط ConnectionStrings:SanfBox و Security:MasterKey، وبعدها شغّل sanfbox --check-secrets." }, statusCode: 503);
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

    var value = (body.Value ?? string.Empty).Trim();
    if (kind == SanfBox.Application.Suppliers.SupplierKind.TelegramChannel)
    {
        if (!SanfBox.Domain.Channels.ChannelHandle.TryCreate(value, out var handle, out var reason))
        {
            return Results.BadRequest(new { error = reason });
        }

        value = handle.Value;
    }
    else
    {
        if (!SanfBox.Domain.Sources.StoreAddress.TryCreate(value, out var address, out var reason))
        {
            return Results.BadRequest(new { error = reason });
        }

        value = address.Origin;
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
    CancellationToken cancellationToken) =>
{
    if (suppliers is null)
    {
        return Results.Json(new { error = "مفيش قاعدة بيانات متظبطة." }, statusCode: 503);
    }

    var removed = await suppliers.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
    return removed ? Results.Ok(new { id, removed = true }) : Results.NotFound(new { error = "المورد ده مش موجود." });
}).RequireAuthorization("Admin");

app.MapGet("/api/packs/{id}/pack.docx", (string id, PackStore store) => store.File(id, PackFormat.Docx)).RequireAuthorization();
app.MapGet("/api/packs/{id}/pack.pdf", (string id, PackStore store) => store.File(id, PackFormat.Pdf)).RequireAuthorization();

app.Run();
return 0;

static System.Text.Json.Nodes.JsonNode CachedSummary(string summaryJson, string id)
{
    var node = System.Text.Json.Nodes.JsonNode.Parse(summaryJson)!.AsObject();
    node["id"] = id;
    node["cached"] = true;
    return node;
}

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

internal sealed record BuildPackRequestModel(string? Channel, string? Store, int? Days, int? MaxPosts, bool? ReadPictures);

internal sealed record ProviderSecretModel(string? Secret);

internal sealed record ModelChoiceModel(string? Model);

internal sealed record SignInModel(string? Email, string? Password);

internal sealed record AllowAccountModel(string? Email, string? Role, int? Allowance);

internal sealed record AllowanceModel(int? Allowance);

internal sealed record RoleModel(string? Role);

internal sealed record SupplierModel(string? Kind, string? Value, string? Title, string[]? Tags);

internal sealed record ForgotModel(string? Email);

internal sealed record ResetModel(string? Token, string? Password);

internal sealed record EmailProviderModel(string? Kind, string? Name, string? Host, int? Port, string? UserName, string? Secret, string? FromAddress, bool? IsActive);

internal sealed record EmailTemplateModel(string? Subject, string? Body, string? ButtonLabel);
