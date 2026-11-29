namespace Spotlight.Indexing.Tracking;

public enum FileChangeKind
{
    Created,
    Changed,
    Deleted,
    Renamed,

    /// <summary>Events were lost (watcher buffer overflow); <see cref="FileChange.Path"/> is the root to rescan.</summary>
    Overflow,
}

public sealed record FileChange(FileChangeKind Kind, string Path, string? OldPath = null);
