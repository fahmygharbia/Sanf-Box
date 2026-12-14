namespace SanfBox.Application.Configuration;

/// <summary>One setting the tool needs, described well enough that a person can fill it in.</summary>
public sealed record SecretRequirement(string Name, string Purpose, string Shape, bool Required);

/// <summary>
/// Every setting that has to come from secrets, in one place, so the example file, the status check and
/// the startup message all say the same thing. Values never appear here: only names and shapes.
/// </summary>
public static class SecretCatalog
{
    public const string ConnectionString = "ConnectionStrings:SanfBox";

    public const string MasterKey = "Security:MasterKey";

    public const string GeminiKey = "Vision:GeminiApiKey";

    public const string CloudflareAccount = "Vision:CloudflareAccountId";

    public const string CloudflareToken = "Vision:CloudflareApiToken";

    public static IReadOnlyList<SecretRequirement> All { get; } =
    [
        new(ConnectionString, "Where the tool keeps its own data (packs and provider credentials).", "SQL Server: Server=host;Database=SanfBox;User Id=sa;Password=...;TrustServerCertificate=True", Required: true),
        new(MasterKey, "Encrypts provider credentials at rest. Held here, never in the database.", "base64 of exactly 32 random bytes (AES-256)", Required: true),
        new(GeminiKey, "Primary vision model, one request per post.", "Google AI Studio API key, starts with AIza", Required: false),
        new(CloudflareAccount, "Fallback vision model: the account the Worker belongs to.", "Cloudflare account id, 32 hex characters", Required: false),
        new(CloudflareToken, "Fallback vision model: the API token.", "Cloudflare API token, 40 characters", Required: false),
    ];

    /// <summary>The providers a credential can be stored for, as the admin screen names them.</summary>
    public static IReadOnlyList<string> ProviderNames { get; } = ["gemini", "cloudflare"];

    /// <summary>The settings a run cannot start without.</summary>
    public static IReadOnlyList<SecretRequirement> Required { get; } = [.. All.Where(requirement => requirement.Required)];
}
