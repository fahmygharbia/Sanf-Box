namespace SanfBox.Application.Refresh;

/// <summary>One source as the planner sees it: what it is called, when it was last read, and whether somebody paused it.</summary>
public sealed record RefreshCandidate(string Source, DateTimeOffset? LastRead, bool Paused = false);

/// <summary>
/// Which sources to read on this pass, and what happened to the rest. A pass that can only afford some of the work has to
/// choose deliberately rather than take whatever order the database returned: the ones read longest ago go first, and a
/// source never read goes before any of them, because it is the one with no coverage at all.
/// </summary>
public sealed record RefreshPlanResult(
    IReadOnlyList<string> Due,
    int NotDue,
    int Paused,
    int OverBudget)
{
    /// <summary>How many sources this pass looked at, whatever became of them.</summary>
    public int Considered => Due.Count + NotDue + Paused + OverBudget;
}

/// <summary>
/// Turns the candidates into the work of one pass, bounded by the policy's run ceiling and by what the day has left.
/// </summary>
public static class RefreshPlan
{
    public static RefreshPlanResult Of(
        IEnumerable<RefreshCandidate> candidates,
        DateTimeOffset now,
        int refreshesToday,
        RefreshPolicy? policy = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var rules = (policy ?? RefreshPolicy.Default).Validated();

        var due = new List<(string Source, DateTimeOffset Order)>();
        var notDue = 0;
        var paused = 0;
        var overBudget = 0;

        // Sorted by what was read longest ago, with never-read first. A source read in the future sorts with the oldest,
        // because its age cannot be established and it is no more trustworthy than one that has never been read.
        foreach (var candidate in candidates.OrderBy(candidate => candidate.LastRead ?? DateTimeOffset.MinValue))
        {
            var decision = rules.Decide(candidate.LastRead, now, candidate.Paused, refreshesToday, due.Count);

            switch (decision)
            {
                case RefreshDecision.Due:
                    due.Add((candidate.Source, candidate.LastRead ?? DateTimeOffset.MinValue));
                    break;
                case RefreshDecision.NotDue:
                    notDue++;
                    break;
                case RefreshDecision.Paused:
                    paused++;
                    break;
                default:
                    overBudget++;
                    break;
            }
        }

        return new RefreshPlanResult([.. due.Select(entry => entry.Source)], notDue, paused, overBudget);
    }
}
