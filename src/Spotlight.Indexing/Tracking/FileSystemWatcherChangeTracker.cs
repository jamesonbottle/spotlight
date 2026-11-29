using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Spotlight.Indexing.Tracking;

/// <summary>Change tracking via one recursive <see cref="FileSystemWatcher"/> per root. Works on any file system.</summary>
public sealed class FileSystemWatcherChangeTracker : IChangeTracker
{
    private const int BufferSize = 64 * 1024;

    public async IAsyncEnumerable<FileChange> WatchAsync(
        IReadOnlyCollection<string> roots,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(roots);

        var channel = Channel.CreateUnbounded<FileChange>(new UnboundedChannelOptions { SingleReader = true });
        var watchers = new List<FileSystemWatcher>();

        try
        {
            foreach (var root in roots.Where(Directory.Exists))
            {
                watchers.Add(CreateWatcher(root, channel.Writer));
            }

            await foreach (var change in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return change;
            }
        }
        finally
        {
            foreach (var watcher in watchers)
            {
                watcher.Dispose();
            }

            channel.Writer.TryComplete();
        }
    }

    private static FileSystemWatcher CreateWatcher(string root, ChannelWriter<FileChange> writer)
    {
        var watcher = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = true,
            InternalBufferSize = BufferSize,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        };

        watcher.Created += (_, e) => writer.TryWrite(new FileChange(FileChangeKind.Created, e.FullPath));
        watcher.Changed += (_, e) => writer.TryWrite(new FileChange(FileChangeKind.Changed, e.FullPath));
        watcher.Deleted += (_, e) => writer.TryWrite(new FileChange(FileChangeKind.Deleted, e.FullPath));
        watcher.Renamed += (_, e) => writer.TryWrite(new FileChange(FileChangeKind.Renamed, e.FullPath, e.OldFullPath));
        watcher.Error += (_, _) => writer.TryWrite(new FileChange(FileChangeKind.Overflow, root));

        watcher.EnableRaisingEvents = true;
        return watcher;
    }
}
