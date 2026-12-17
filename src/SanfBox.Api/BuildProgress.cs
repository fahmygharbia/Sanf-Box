using System.Collections.Concurrent;
using SanfBox.Application.Building;

namespace SanfBox.Api;

/// <summary>
/// What a running build is doing, kept where the screen can read it. The build itself is one long request;
/// without this the person stares at a still page and cannot tell work from a hang.
/// </summary>
public sealed record BuildProgressSnapshot(
    string Stage,
    string StageLabel,
    int Done,
    int Total,
    int PostsRead,
    int ProductsFound,
    int PicturesRead,
    int PicturesTotal,
    bool Finished,
    string? Error,
    DateTimeOffset StartedAt,
    IReadOnlyList<BuildLogLine> Log,
    string Status,
    string? SummaryJson,
    string? PackId);

/// <summary>One line the person reads: what the server was doing, in its own words, newest last.</summary>
public sealed record BuildLogLine(DateTimeOffset At, string Text, string Kind);

/// <summary>The builds in flight, keyed by the id the screen made up for its own request.</summary>
public sealed class BuildProgressRegistry
{
    private static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock;

    /// <summary>
    /// Where a change goes when it happens: the API wires this to the build's own channel, so the screen is
    /// told instead of asking. Without it the poll is the only reader and everything still works.
    /// </summary>
    public Func<string, BuildProgressSnapshot, Task>? Push { get; set; }

    public BuildProgressRegistry(TimeProvider clock) => _clock = clock;

    /// <summary>Registers the build. Idempotent: the endpoint starts it, so no later throw can lose the entry.</summary>
    public void Start(string id, string? accountId = null)
    {
        Sweep();
        _entries.TryAdd(id, new Entry { StartedAt = _clock.GetUtcNow(), AccountId = accountId });
        Notify(id);
    }

    /// <summary>True only when this build was started by this account: a wrong account subscribes to nothing.</summary>
    public bool OwnedBy(string id, string? accountId) =>
        accountId is { Length: > 0 }
        && _entries.TryGetValue(id, out var entry)
        && string.Equals(entry.AccountId, accountId, StringComparison.Ordinal);

    /// <summary>Records a stage the handler reported. Called from the build's own thread.</summary>
    public void Report(string id, PackProgress progress)
    {
        if (!_entries.TryGetValue(id, out var entry))
        {
            return;
        }

        var previousStage = entry.Stage;
        entry.Stage = progress.Stage.ToString();
        entry.Done = progress.Done;
        entry.Total = progress.Total;

        switch (progress.Stage)
        {
            case PackStage.ReadingPosts:
                // A line every fifty posts, not every post: a thirty-second build must not be a wall of text.
                if (progress.Done / 50 > entry.PostsRead / 50)
                {
                    entry.Add(Line(progress.Done + " بوست اتقروا", "info"));
                }

                entry.PostsRead = Math.Max(entry.PostsRead, progress.Done);
                break;
            case PackStage.ReadingPictures:
                entry.PicturesRead = Math.Max(entry.PicturesRead, progress.Done);
                entry.PicturesTotal = Math.Max(entry.PicturesTotal, progress.Total);
                if (progress.Total > 0 && progress.Done == progress.Total)
                {
                    entry.Add(Line("قريت " + progress.Done + " صورة من " + progress.Total, "info"));
                }

                break;
            case PackStage.Assembling:
                entry.ProductsFound = progress.Total > 0 ? progress.Total : progress.Done;
                entry.Add(Line("اتكوّن " + entry.ProductsFound + " منتج", "info"));
                break;
            case PackStage.CollapsingDuplicates:
                entry.Add(Line("بنشيل التكرار", "info"));
                break;
        }

        if (previousStage != entry.Stage && progress.Stage is PackStage.ReadingPosts or PackStage.ReadingPictures)
        {
            entry.Add(Line(progress.Stage == PackStage.ReadingPosts ? "بنقرا بوستات القناة" : "بنقرا الصور", "info"));
        }

        Notify(id);
    }

    /// <summary>A warning the build wants the person to see, in the server's own Arabic.</summary>
    public void Warn(string id, string text)
    {
        if (_entries.TryGetValue(id, out var entry))
        {
            entry.Add(Line(text, "warn"));
            Notify(id);
        }
    }

    /// <summary>The finished pack, kept where the screen can collect it without holding a request open.</summary>
    public void Complete(string id, string? summaryJson, string? packId)
    {
        if (_entries.TryGetValue(id, out var entry))
        {
            entry.Status = "done";
            entry.SummaryJson = summaryJson;
            entry.PackId = packId;
            entry.Finished = true;
            entry.Add(Line("خلصنا — الملفين جاهزين", "done"));
            Notify(id);
        }
    }

    /// <summary>The cancellation token the running build watches, so a closed page stops the work.</summary>
    public CancellationToken Token(string id) =>
        _entries.TryGetValue(id, out var entry) ? entry.Cancellation.Token : CancellationToken.None;

    /// <summary>Stops the build. It answers true when there was something to stop.</summary>
    public bool Cancel(string id)
    {
        if (!_entries.TryGetValue(id, out var entry) || entry.Finished)
        {
            return false;
        }

        entry.Status = "cancelled";
        entry.Cancellation.Cancel();
        Notify(id);
        return true;
    }

    public void Finish(string id, string? error)
    {
        if (_entries.TryGetValue(id, out var entry))
        {
            entry.Finished = true;
            entry.Error = error;
            entry.Status = error is null ? "done" : "failed";
            entry.Add(Line(error ?? "خلصنا — الملفين جاهزين", error is null ? "done" : "error"));
            Notify(id);
        }
    }

    /// <summary>Sends the state as it stands to whoever is following this build. A dead socket is not an error.</summary>
    private void Notify(string id)
    {
        var push = Push;
        var snapshot = push is null ? null : Read(id);
        if (push is null || snapshot is null)
        {
            return;
        }

        _ = push(id, snapshot).ContinueWith(static task => _ = task.Exception, TaskScheduler.Default);
    }

    private static BuildLogLine Line(string text, string kind) =>
        new(DateTimeOffset.UtcNow, text, kind);

    public BuildProgressSnapshot? Read(string id)
    {
        if (!_entries.TryGetValue(id, out var entry))
        {
            return null;
        }

        return new BuildProgressSnapshot(
            entry.Stage,
            Label(entry.Stage),
            entry.Done,
            entry.Total,
            entry.PostsRead,
            entry.ProductsFound,
            entry.PicturesRead,
            entry.PicturesTotal,
            entry.Finished,
            entry.Error,
            entry.StartedAt,
            entry.Lines(),
            entry.Status,
            entry.SummaryJson,
            entry.PackId);
    }

    /// <summary>
    /// The snapshot as the screen receives it. The poll and the channel use the same projection, so a stage
    /// that arrives by push and the same stage read by asking are one shape.
    /// </summary>
    /// <summary>
    /// A job row as the progress route answers when this process never saw the build. Two facts are kept apart on purpose: a
    /// job that failed says why, in the words the build itself wrote; a job that says running while nothing holds its lease
    /// stopped with the process, and says that instead of inventing a reason or pretending to still be working.
    /// </summary>
    public static object FromJob(SanfBox.Application.Jobs.JobRecord job, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(job);

        var running = string.Equals(job.Status, "Running", StringComparison.OrdinalIgnoreCase);
        var live = job.LeaseExpiresAt is { } expiry && expiry > now;
        var stopped = running && !live;

        var status = stopped ? "stopped" : job.Status.ToLowerInvariant();
        var error = job.LastError;
        var label = stopped
            ? "البناء وقف ومكملش"
            : status switch
            {
                "completed" => "البناء خلص",
                "failed" => "البناء فشل",
                "cancelled" => "البناء اتلغى",
                "queued" => "البناء في الطابور",
                _ => "البناء شغال",
            };

        return new
        {
            stage = status,
            stageLabel = label,
            done = job.Progress,
            total = 0,
            postsRead = 0,
            productsFound = 0,
            picturesRead = 0,
            picturesTotal = 0,
            log = Array.Empty<object>(),
            finished = stopped || status is "completed" or "failed" or "cancelled",
            error,
            startedAt = job.LeaseExpiresAt ?? now,
            status,
            packId = (string?)null,
            summary = (object?)null,
            // The screen needs to know the answer came from the record rather than from a live build, so it can offer the
            // next action instead of polling a build that is not running.
            fromRecord = true,
            canRestart = stopped || status is "failed" or "cancelled",
        };
    }

    public static object Wire(BuildProgressSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new
        {
            stage = snapshot.Stage,
            stageLabel = snapshot.StageLabel,
            done = snapshot.Done,
            total = snapshot.Total,
            postsRead = snapshot.PostsRead,
            productsFound = snapshot.ProductsFound,
            picturesRead = snapshot.PicturesRead,
            picturesTotal = snapshot.PicturesTotal,
            log = snapshot.Log.Select(line => new { at = line.At, text = line.Text, kind = line.Kind }),
            finished = snapshot.Finished,
            error = snapshot.Error,
            startedAt = snapshot.StartedAt,
            status = snapshot.Status,
            packId = snapshot.PackId,
            summary = snapshot.SummaryJson is null ? null : System.Text.Json.Nodes.JsonNode.Parse(snapshot.SummaryJson),
        };
    }

    /// <summary>The stage in the words the screen shows, so the API does not leak an enum name to a person.</summary>
    private static string Label(string stage) => stage switch
    {
        nameof(PackStage.Resolving) => "بنجيب القناة",
        nameof(PackStage.ReadingPosts) => "بنقرا البوستات",
        nameof(PackStage.ReadingPictures) => "بنقرا الصور",
        nameof(PackStage.CollapsingDuplicates) => "بنشيل التكرار",
        nameof(PackStage.Assembling) => "بنجمّع الملفات",
        _ => "بيبدأ",
    };

    /// <summary>
    /// The builds that have not finished yet. A build runs past the request that started it, so anything that is about
    /// to take the database away - a shutdown, or a test fixture that drops the schema - has to know what is still
    /// running before it does. A finished build is not in this list.
    /// </summary>
    public IReadOnlyList<string> Unfinished() =>
        _entries.Where(pair => !pair.Value.Finished).Select(pair => pair.Key).ToList();

    /// <summary>Old entries go, so a long-running server does not collect one row per build for ever.</summary>
    private void Sweep()
    {
        var cutoff = _clock.GetUtcNow() - KeepFor;
        foreach (var pair in _entries)
        {
            if (pair.Value.StartedAt < cutoff)
            {
                _entries.TryRemove(pair.Key, out _);
            }
        }
    }

    private sealed class Entry
    {
        public string Stage { get; set; } = nameof(PackStage.Resolving);

        public int Done { get; set; }

        public int Total { get; set; }

        public int PostsRead { get; set; }

        public int ProductsFound { get; set; }

        public int PicturesRead { get; set; }

        public int PicturesTotal { get; set; }

        public bool Finished { get; set; }

        public string? Error { get; set; }

        public DateTimeOffset StartedAt { get; set; }

        /// <summary>The account that asked for this build, so the channel can refuse anyone else.</summary>
        public string? AccountId { get; set; }

        public string Status { get; set; } = "running";

        public string? SummaryJson { get; set; }

        public string? PackId { get; set; }

        public CancellationTokenSource Cancellation { get; } = new();

        private readonly List<BuildLogLine> _lines = [];

        /// <summary>One writer at a time, and the list is copied for the reader so a poll never sees a torn list.</summary>
        public void Add(BuildLogLine line)
        {
            lock (_lines)
            {
                if (_lines.Count >= 200)
                {
                    _lines.RemoveRange(0, 100);
                }

                _lines.Add(line);
            }
        }

        public IReadOnlyList<BuildLogLine> Lines()
        {
            lock (_lines)
            {
                return [.. _lines];
            }
        }
    }
}
