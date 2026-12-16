namespace SanfBox.Domain.Sources;

/// <summary>A whole shop, walked to its last page, plus what the shop itself said about agents.</summary>
public sealed record StoreCatalogue
{
    public required StoreAddress Address { get; init; }

    public required StorePlatform Platform { get; init; }

    public required string Title { get; init; }

    public required IReadOnlyList<StoreProduct> Products { get; init; }

    /// <summary>How many request pages the adapter had to read to reach the end.</summary>
    public int PagesRead { get; init; }

    /// <summary>How much of the shop was actually read, and what ended the read.</summary>
    public SourceNotice Notice { get; init; } = SourceNotice.Complete(0, 0, 0);

    /// <summary>Set when the shop carries text addressed to agents; shown to the reviewer, never acted on.</summary>
    public string? AgentDirectedNote { get; init; }
}
