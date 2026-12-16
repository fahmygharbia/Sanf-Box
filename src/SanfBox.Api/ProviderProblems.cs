using System.Collections.Concurrent;

namespace SanfBox.Api;

/// <summary>
/// The last thing that went wrong with a vision provider, kept where the admin screen can say it once.
/// A wrong model name is a configuration problem, and the person who can fix it is the one who picked the
/// model - not the merchant waiting for a pack.
///
/// What is kept is the reader, the status and the time. The provider's own words are not kept here at all:
/// they are logged where they happen, because this record is served over the API and anything in it is text
/// a person can read.
/// </summary>
public sealed class ProviderProblems
{
    private readonly ConcurrentDictionary<string, Problem> _problems = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Records that a provider failed. The diagnostics decide one thing only: whether this was a 404, which
    /// means the picked model does not exist at that provider. They are not stored.
    /// </summary>
    public void Record(string reader, string diagnostics, DateTimeOffset at)
    {
        if (string.IsNullOrWhiteSpace(diagnostics))
        {
            return;
        }

        // A 404 from a model endpoint is not a network problem: the model the account selected does not exist
        // for that provider, and the fix is to pick another one.
        var status = diagnostics.Contains("404", StringComparison.Ordinal) ? 404 : (int?)null;
        _problems[reader] = new Problem(reader, status, at);
    }

    /// <summary>The newest problem, or null when the last builds read their pictures without trouble.</summary>
    public Problem? Latest() => _problems.Values.OrderByDescending(problem => problem.At).FirstOrDefault();

    /// <summary>
    /// Forgets every problem: called when a provider's configuration is saved, and when a vision read comes
    /// back clean - a good build is the proof that the line is stale.
    /// </summary>
    public void Clear() => _problems.Clear();
}

/// <summary>One provider's last failure, in the terms an admin can act on: who answered, and how.</summary>
public sealed record Problem(string Reader, int? Status, DateTimeOffset At);
