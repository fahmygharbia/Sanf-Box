namespace SanfBox.Infrastructure.Vision;

/// <summary>
/// The model ids this build will actually call, with the day they were checked against each provider's own list.
///
/// This exists because a model id is the one part of the product that goes stale without any code changing: Google deprecated
/// `gemini-2.5-flash` and shut `gemini-2.0-flash` down while the catalogue still named them, and a call to a retired id
/// measures a redirect or an error rather than a model. A reader asked to use an id that is not on this list refuses instead
/// of passing it through, so a stale configuration fails loudly at the first call rather than quietly costing a run.
/// </summary>
public static class ModelConfirmation
{
    /// <summary>The day these ids were read from the providers' own documentation.</summary>
    public static DateOnly CheckedOn { get; } = new(2026, 12, 17);

    /// <summary>Where each list was read, so the next person can check it again rather than trust it.</summary>
    public static IReadOnlyDictionary<string, string> Sources { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["gemini"] = "https://ai.google.dev/gemini-api/docs/models",
        ["cloudflare"] = "https://developers.cloudflare.com/workers-ai/models/",
    };

    private static readonly Dictionary<string, HashSet<string>> Confirmed = new(StringComparer.OrdinalIgnoreCase)
    {
        // The Gemini 4 family, all multimodal. Carbon is the strongest, Neon the fast frontier tier, Hydrogen the efficient
        // everyday tier; the 2.x ids the catalogue used to name are deprecated or shut down.
        ["gemini"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "gemini-4-carbon",
            "gemini-4-neon",
            "gemini-4-hydrogen",
            "gemini-embedding-001",
        },
        ["cloudflare"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "@cf/meta/llama-4-scout-17b-16e-instruct",
            "@cf/meta/llama-3.2-11b-vision-instruct",
            "@cf/meta/llama-3.1-8b-instruct",
        },
    };

    /// <summary>Whether this build may call that id on that provider.</summary>
    public static bool IsConfirmed(string provider, string model) =>
        !string.IsNullOrWhiteSpace(model)
        && Confirmed.TryGetValue(provider, out var ids)
        && ids.Contains(model);

    /// <summary>Every id this build will call for a provider, for the screen and for tests.</summary>
    public static IReadOnlyCollection<string> For(string provider) =>
        Confirmed.TryGetValue(provider, out var ids) ? [.. ids] : [];
}
