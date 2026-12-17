namespace SanfBox.Application.Ports;

/// <summary>
/// Where the vision models are reached and with what. Keys come from configuration or the environment
/// and are never written into the code.
/// </summary>
public sealed class VisionOptions
{
    public const string SectionName = "Vision";

    public string? GeminiApiKey { get; set; }

    /// <summary>
    /// The Gemini model to call. The default is the efficient tier of the current family; an id this build cannot confirm is
    /// refused by the reader rather than called.
    /// </summary>
    public string GeminiModel { get; set; } = "gemini-4-hydrogen";

    public string? CloudflareAccountId { get; set; }

    public string? CloudflareApiToken { get; set; }

    public string CloudflareModel { get; set; } = "@cf/meta/llama-4-scout-17b-16e-instruct";

    /// <summary>Below this the row is shown as needing review instead of being trusted.</summary>
    public double ReviewFloor { get; set; } = 0.6;

    /// <summary>How many pictures of one post go into the single request.</summary>
    public int MaxPicturesPerRequest { get; set; } = 10;

    /// <summary>The providers in the order they should be tried, by name. Empty means the built-in order.</summary>
    public string[] Order { get; set; } = [];

    /// <summary>Providers the operator switched off. A provider named here is never called, not even as a fallback.</summary>
    public string[] Disabled { get; set; } = [];

    /// <summary>Paid calls allowed per provider per day. Finite by default, because a limit that is not set is not one.</summary>
    public int MaxCallsPerDay { get; set; } = 200;

    /// <summary>Paid calls allowed in flight at once, per provider.</summary>
    public int MaxConcurrentCalls { get; set; } = 2;
}
