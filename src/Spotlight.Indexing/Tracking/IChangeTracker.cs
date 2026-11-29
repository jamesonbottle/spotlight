namespace Spotlight.Indexing.Tracking;

/// <summary>
/// Reports file system changes under a set of roots. The default implementation uses <c>FileSystemWatcher</c>;
/// an NTFS USN journal implementation can replace it without touching the coordinator.
/// </summary>
public interface IChangeTracker
{
    IAsyncEnumerable<FileChange> WatchAsync(IReadOnlyCollection<string> roots, CancellationToken cancellationToken);
}
