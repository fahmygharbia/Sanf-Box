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
    bool Finished,
    string? Error,
    DateTimeOffset StartedAt);

/// <summary>The builds in flight, keyed by the id the screen made up for its own request.</summary>
public sealed class BuildProgressRegistry
{
    private static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock;

    public BuildProgressRegistry(TimeProvider clock) => _clock = clock;

    public void Start(string id)
    {
        Sweep();
        _entries[id] = new Entry { StartedAt = _clock.GetUtcNow() };
    }

    /// <summary>Records a stage the handler reported. Called from the build's own thread.</summary>
    public void Report(string id, PackProgress progress)
    {
        if (!_entries.TryGetValue(id, out var entry))
        {
            return;
        }

        entry.Stage = progress.Stage.ToString();
        entry.Done = progress.Done;
        entry.Total = progress.Total;

        // Reading posts is the long stage, and its count is what tells a person it is moving.
        if (progress.Stage is PackStage.ReadingPosts or PackStage.ReadingPictures)
        {
            entry.PostsRead = Math.Max(entry.PostsRead, progress.Done);
        }
    }

    public void Finish(string id, string? error)
    {
        if (_entries.TryGetValue(id, out var entry))
        {
            entry.Finished = true;
            entry.Error = error;
        }
    }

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
            entry.Finished,
            entry.Error,
            entry.StartedAt);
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

        public bool Finished { get; set; }

        public string? Error { get; set; }

        public DateTimeOffset StartedAt { get; set; }
    }
}
