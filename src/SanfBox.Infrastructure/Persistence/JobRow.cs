namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// One unit of work that has to survive a restart: a build, a refresh, an export. The row is the job's whole state, so a
/// worker that dies mid-job leaves a lease that expires rather than work that is stuck for ever.
/// </summary>
public sealed class JobRow
{
    public string Id { get; set; } = string.Empty;

    /// <summary>What kind of work this is: "build", "refresh", "export".</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>What it is about - a channel handle, a supplier, a pack id. Empty when the kind needs none.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>Queued, Running, Done, Failed or Cancelled.</summary>
    public string Status { get; set; } = "Queued";

    /// <summary>Which worker holds it. Empty when nobody does.</summary>
    public string? LeaseOwner { get; set; }

    /// <summary>When the lease stops counting. A worker that died does not release it; the clock does.</summary>
    public DateTimeOffset? LeaseExpiresAt { get; set; }

    /// <summary>How many times this job has been leased. A job that keeps dying is visible here rather than hidden.</summary>
    public int Attempts { get; set; }

    /// <summary>How far it got, 0 to 100, so a screen can show it after a restart.</summary>
    public int Progress { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
