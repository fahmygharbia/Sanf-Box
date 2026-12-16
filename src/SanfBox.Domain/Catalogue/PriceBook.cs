namespace SanfBox.Domain.Catalogue;

/// <summary>How fresh a price is. A price with no usable date is unknown, never fresh.</summary>
public enum FreshnessState
{
    Fresh,
    Stale,
    Unknown,
}

/// <summary>
/// One reading of an offer's prices at one moment. Revisions are kept: a new price supersedes an old one, it does
/// not overwrite it, and the old one stays readable with its own date.
/// </summary>
public sealed record OfferPriceRevision(
    string RevisionId,
    IReadOnlyList<PriceTier> Tiers,
    DateTimeOffset EffectiveAt,
    DateTimeOffset ObservedAt,
    FieldSource Source,
    string? SourceReference = null);

/// <summary>What the book answers: the revision to show, and how much to trust its date.</summary>
public sealed record SelectedPrice(OfferPriceRevision? Revision, FreshnessState State)
{
    public IReadOnlyList<PriceTier> Tiers => Revision?.Tiers ?? [];

    public bool HasPrice => Revision is not null;
}

/// <summary>
/// Which price is current. The rule the plan asks for: newest compatible evidence by effective time, never the
/// fullest row and never the oldest - an import that arrives late carrying an older date does not become current,
/// and an old price is never shown as current without saying it is old.
/// </summary>
public static class PriceBook
{
    /// <summary>How old a price may be before it is shown as stale rather than current.</summary>
    public static readonly TimeSpan DefaultWindow = TimeSpan.FromDays(30);

    public static SelectedPrice Select(
        IEnumerable<OfferPriceRevision> revisions,
        DateTimeOffset asOf,
        TimeSpan? window = null)
    {
        ArgumentNullException.ThrowIfNull(revisions);
        var effectiveWindow = window ?? DefaultWindow;

        var usable = revisions
            .Where(revision => revision.EffectiveAt <= asOf && revision.Tiers.Any(tier => tier.Price.IsKnown))
            .ToList();

        if (usable.Count == 0)
        {
            return new SelectedPrice(null, FreshnessState.Unknown);
        }

        var chosen = usable
            .OrderByDescending(revision => revision.EffectiveAt)
            .ThenByDescending(revision => revision.ObservedAt)
            .First();

        return new SelectedPrice(
            chosen,
            asOf - chosen.EffectiveAt > effectiveWindow ? FreshnessState.Stale : FreshnessState.Fresh);
    }

    /// <summary>
    /// The price that applies to a quantity. A band the source stated beats a general price that also happens to
    /// cover the quantity, so a carton band does not lose to the unit price sitting above it. Two bands of the same
    /// kind that overlap and disagree are a contradiction: the answer is no price rather than one of the two.
    /// </summary>
    public static IReadOnlyList<PriceTier> ForQuantity(SelectedPrice selected, int quantity)
    {
        ArgumentNullException.ThrowIfNull(selected);
        if (!selected.HasPrice)
        {
            return [];
        }

        var matching = selected.Tiers.Where(tier => tier.Covers(quantity) && tier.Price.IsKnown).ToList();
        if (matching.Count == 0)
        {
            return [];
        }

        var contradicts = matching.Any(left => matching.Any(right =>
            !ReferenceEquals(left, right) && left.Overlaps(right) && left.Price != right.Price));
        if (contradicts)
        {
            return [];
        }

        // The narrowest band wins, and a band that starts higher wins a tie: a stated volume price is more specific
        // than a unit price that covers everything.
        var chosen = matching
            .OrderBy(tier => (tier.MaximumQuantity ?? int.MaxValue) - tier.MinimumQuantity)
            .ThenByDescending(tier => tier.MinimumQuantity)
            .First();

        return [chosen];
    }
}
