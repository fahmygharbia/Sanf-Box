namespace SanfBox.Infrastructure.Vision;

/// <summary>
/// The model ids this build will actually call, with the day they were checked against each provider's own list.
///
/// This exists because a model id is the one part of the product that goes stale without any code changing: Google deprecated
/// `gemini-2.5-flash` and shut `gemini-2.0-flash` down while the catalogue still named them, and a call to a retired id
/// measures a redirect or an error rather than a model. A reader asked to use an id that is not on this list refuses instead
/// of passing it through, so a stale configuration fails loudly at the first call rather than quietly costing a run.
/// </summary>
/// <summary>Where a model id stands with its provider on the day this build was checked.</summary>
public enum ModelStanding
{
    /// <summary>Current: the catalogue may offer it and a reader may call it.</summary>
    Offered,

    /// <summary>
    /// Still served by the provider but no longer the current pick. A configuration already pointing at one keeps working; the
    /// catalogue never offers it, and the reason and the date it was checked travel with it.
    /// </summary>
    Legacy,

    /// <summary>Deprecated past its shutdown date, or shut down. Refused outright.</summary>
    Retired,

    /// <summary>Not a model this build knows anything about.</summary>
    Unknown,
}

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

    private static readonly Dictionary<string, HashSet<string>> Offered = new(StringComparer.OrdinalIgnoreCase)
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

    /// <summary>
    /// Ids the provider still serves but no longer leads with, and why - so an existing configuration keeps working instead of
    /// breaking on a tidy-up. Checked on the same day as the offered list.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Legacy { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["gemini-2.5-flash-lite"] = "still served: Google's deprecation page says on 2026-12-17 that it is not deprecated and remains available through the API until further notice. Not offered to new configurations.",
    };

    /// <summary>
    /// Ids that are deprecated past their shutdown date or shut down. A call to one measures a redirect or an error, so they
    /// are refused rather than passed through.
    /// </summary>
    public static IReadOnlyCollection<string> Retired { get; } =
    [
        "gemini-2.5-flash",   // deprecated 2025-06-17, shutdown 2026-12-01, routes to gemini-3.5-flash-lite
        "gemini-2.5-pro",     // deprecated 2025-06-17, shutdown 2026-12-01, routes to gemini-3.8-flash
        "gemini-2.0-flash",   // shut down 2026-06-01
        "text-embedding-004", // shut down 2026-01-14
    ];

    /// <summary>Where that id stands with that provider.</summary>
    public static ModelStanding Standing(string provider, string model)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            return ModelStanding.Unknown;
        }

        if (Offered.TryGetValue(provider, out var offered) && offered.Contains(model))
        {
            return ModelStanding.Offered;
        }

        if (string.Equals(provider, "gemini", StringComparison.OrdinalIgnoreCase))
        {
            if (Legacy.ContainsKey(model))
            {
                return ModelStanding.Legacy;
            }

            if (Retired.Contains(model, StringComparer.OrdinalIgnoreCase))
            {
                return ModelStanding.Retired;
            }
        }

        return ModelStanding.Unknown;
    }

    /// <summary>Whether this build may call that id: current, or legacy but still served.</summary>
    public static bool IsUsable(string provider, string model) =>
        Standing(provider, model) is ModelStanding.Offered or ModelStanding.Legacy;

    /// <summary>Whether the screen may offer it to a new configuration: current ids only.</summary>
    public static bool IsOffered(string provider, string model) =>
        Standing(provider, model) == ModelStanding.Offered;

    /// <summary>Every id the screen may offer for a provider, for tests.</summary>
    public static IReadOnlyCollection<string> For(string provider) =>
        Offered.TryGetValue(provider, out var ids) ? [.. ids] : [];
}
