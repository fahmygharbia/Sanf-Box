using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Refresh;

/// <summary>
/// How old a stored reading is allowed to be. The plan asks for per-field freshness and for stale behaviour to be defined
/// rather than discovered, and the expensive mistake in this product is a price that looks current and is not - so the
/// uncertain cases resolve to expired rather than to fresh.
/// </summary>
public sealed record FreshnessPolicy(TimeSpan FreshFor, TimeSpan StaleFor)
{
    /// <summary>A day fresh, a week usable with its date.</summary>
    public static FreshnessPolicy Default { get; } = new(TimeSpan.FromHours(24), TimeSpan.FromDays(7));

    /// <summary>The stale window is never shorter than the fresh one: a reading cannot be stale before it stops being fresh.</summary>
    public FreshnessPolicy Validated() => this with
    {
        FreshFor = FreshFor < TimeSpan.Zero ? TimeSpan.Zero : FreshFor,
        StaleFor = StaleFor < FreshFor ? (FreshFor < TimeSpan.Zero ? TimeSpan.Zero : FreshFor) : StaleFor,
    };

    /// <summary>
    /// The state of a reading taken at <paramref name="observedAt"/>. A reading dated in the future is of an age nobody can
    /// establish, and an unestablishable age is expired: presenting it as current is the one thing this must not do.
    /// </summary>
    public FreshnessState Of(DateTimeOffset observedAt, DateTimeOffset now)
    {
        var policy = Validated();
        var age = now - observedAt;

        if (age < TimeSpan.Zero)
        {
            return FreshnessState.Expired;
        }

        if (age <= policy.FreshFor)
        {
            return FreshnessState.Fresh;
        }

        return age <= policy.StaleFor ? FreshnessState.Stale : FreshnessState.Expired;
    }
}
