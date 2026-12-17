namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// One unit of work that has to survive a restart: a build, a refresh, an export. The row is the job's whole state, so a
/// worker that dies mid-job leaves a lease that expires rather than work that is stuck for ever.
/// </summary>
public sealed class JobRow
{
    public string Id { get; set; } = string.Empty;

    /// <summary>What kind of work this is: "build", "refresh", "export".</summary>
    /// <summary>
    /// The account the job belongs to, so a poll after a restart is answered to the person who started the build and refused
    /// to everybody else. Null for work the product starts on its own, which has no person behind it.
    /// </summary>
    public string? AccountId { get; set; }

    /// <summary>
    /// The job's own input, as the request wrote it. A worker that picks a job up has nothing else to go on: the request that
    /// created it is long gone, so whatever the work needs to run has to travel with the row.
    /// </summary>
    public string? Payload { get; set; }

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
