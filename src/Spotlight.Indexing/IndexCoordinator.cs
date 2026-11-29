using Spotlight.Core.Models;
using Spotlight.Indexing.Crawling;
using Spotlight.Indexing.Storage;
using Spotlight.Indexing.Tracking;

namespace Spotlight.Indexing;

/// <summary>
/// Keeps the index current: runs the initial crawl while concurrently applying live changes,
/// so nothing that happens during a long first scan is lost.
/// </summary>
public sealed class IndexCoordinator(
    FileCrawler crawler,
    IIndexWriter writer,
    IChangeTracker tracker,
    IReadOnlyList<string> roots)
{
    public async Task RunAsync(IProgress<long>? progress = null, CancellationToken cancellationToken = default)
    {
        var changes = ApplyChangesAsync(cancellationToken);
        var crawl = Task.Run(() => crawler.CrawlAsync(roots, writer, progress, cancellationToken), cancellationToken);

        await Task.WhenAll(crawl, changes).ConfigureAwait(false);
    }

    private async Task ApplyChangesAsync(CancellationToken cancellationToken)
    {
        await foreach (var change in tracker.WatchAsync([.. roots], cancellationToken).ConfigureAwait(false))
        {
            await ApplyAsync(change, cancellationToken).ConfigureAwait(false);
        }
    }

    internal async Task ApplyAsync(FileChange change, CancellationToken cancellationToken)
    {
        switch (change.Kind)
        {
            case FileChangeKind.Created or FileChangeKind.Changed:
                await UpsertPathAsync(change.Path, cancellationToken).ConfigureAwait(false);
                break;

            case FileChangeKind.Deleted:
                await writer.RemoveAsync(change.Path, recursive: true, cancellationToken).ConfigureAwait(false);
                break;

            case FileChangeKind.Renamed:
                if (change.OldPath is not null)
                {
                    await writer.RemoveAsync(change.OldPath, recursive: true, cancellationToken).ConfigureAwait(false);
                }

                await UpsertPathAsync(change.Path, cancellationToken).ConfigureAwait(false);
                break;

            case FileChangeKind.Overflow:
                // Events were dropped; the only safe recovery is a rescan of that root.
                await Task.Run(() => crawler.CrawlAsync([change.Path], writer, null, cancellationToken), cancellationToken)
                    .ConfigureAwait(false);
                break;
        }
    }

    private async Task UpsertPathAsync(string path, CancellationToken cancellationToken)
    {
        FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        if (!info.Exists)
        {
            return; // Already gone again; a Deleted event follows.
        }

        var isDirectory = info is DirectoryInfo;
        var entry = new IndexedEntry(
            Path: info.FullName,
            Name: info.Name,
            Extension: isDirectory ? string.Empty : info.Extension.TrimStart('.').ToLowerInvariant(),
            IsDirectory: isDirectory,
            Size: info is FileInfo file ? file.Length : 0,
            Modified: new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero));

        await writer.UpsertAsync([entry], cancellationToken).ConfigureAwait(false);

        // A moved-in folder arrives as a single event; index its contents too.
        if (isDirectory)
        {
            await Task.Run(() => crawler.CrawlAsync([path], writer, null, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
