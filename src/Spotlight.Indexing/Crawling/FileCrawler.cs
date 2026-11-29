using System.IO.Enumeration;
using Spotlight.Core.Models;
using Spotlight.Indexing.Storage;

namespace Spotlight.Indexing.Crawling;

/// <summary>
/// Walks folder trees with the low-level <see cref="FileSystemEnumerable{T}"/> (no per-file FileInfo allocations)
/// and writes entries to the index in batches. Enumeration is synchronous: run <see cref="CrawlAsync"/> on a
/// background thread (for example via <c>Task.Run</c>), never on the UI thread.
/// </summary>
public sealed class FileCrawler(ExclusionRules? rules = null, int batchSize = 5_000)
{
    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        ReturnSpecialDirectories = false,

        // Hidden/System keeps AppData and friends out of the index; ReparsePoint avoids junction/symlink loops;
        // Offline avoids triggering cloud-file downloads.
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint | FileAttributes.Offline,
    };

    private readonly ExclusionRules _rules = rules ?? ExclusionRules.Default;

    /// <summary>Lazily enumerates everything under <paramref name="root"/> that is not excluded.</summary>
    public IEnumerable<IndexedEntry> Enumerate(string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        var rules = _rules;

        return new FileSystemEnumerable<IndexedEntry>(root, ToEntry, Options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) => !rules.ShouldSkipDirectory(ref entry),
            ShouldRecursePredicate = (ref FileSystemEntry entry) => !rules.ShouldSkipDirectory(ref entry),
        };
    }

    /// <summary>Crawls every root, upserting in batches. Returns the number of entries seen.</summary>
    public async Task<long> CrawlAsync(
        IEnumerable<string> roots,
        IIndexWriter writer,
        IProgress<long>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(writer);

        long total = 0;
        var batch = new List<IndexedEntry>(batchSize);

        foreach (var root in roots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (var entry in Enumerate(root))
            {
                batch.Add(entry);
                if (batch.Count >= batchSize)
                {
                    total += await FlushAsync(batch, writer, progress, total, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        total += await FlushAsync(batch, writer, progress, total, cancellationToken).ConfigureAwait(false);
        return total;
    }

    private static async Task<int> FlushAsync(
        List<IndexedEntry> batch,
        IIndexWriter writer,
        IProgress<long>? progress,
        long totalSoFar,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (batch.Count == 0)
        {
            return 0;
        }

        await writer.UpsertAsync(batch, cancellationToken).ConfigureAwait(false);
        var flushed = batch.Count;
        batch.Clear();
        progress?.Report(totalSoFar + flushed);
        return flushed;
    }

    private static IndexedEntry ToEntry(ref FileSystemEntry entry)
    {
        var name = entry.FileName.ToString();
        var isDirectory = entry.IsDirectory;
        return new IndexedEntry(
            Path: entry.ToFullPath(),
            Name: name,
            Extension: isDirectory ? string.Empty : Path.GetExtension(name).TrimStart('.').ToLowerInvariant(),
            IsDirectory: isDirectory,
            Size: isDirectory ? 0 : entry.Length,
            Modified: entry.LastWriteTimeUtc);
    }
}
