namespace SanfBox.Application.Accounts;

/// <summary>
/// When a try is spent. One rule for every door that builds a pack: a channel, a shop's link, or a
/// supplier's download. A run that produced no products costs nothing, because there is nothing for the
/// person to look at; a private channel, a channel with no posts in the window, a shop that answered with
/// nothing and a provider that failed all cost nothing.
/// </summary>
public static class TrialCounter
{
    /// <param name="products">How many products the run produced.</param>
    /// <param name="countEmptySearches">
    /// The admin's switch. Off, which is how it ships, a run that produced nothing costs nothing. On, every
    /// search that ran costs a try whether it found anything or not.
    /// </param>
    public static bool ShouldCharge(int products, bool countEmptySearches) =>
        products > 0 || countEmptySearches;
}
