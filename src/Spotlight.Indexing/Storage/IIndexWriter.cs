using Spotlight.Core.Models;

namespace Spotlight.Indexing.Storage;

/// <summary>Write side of the index. The crawler and change tracker depend on this, not on SQLite.</summary>
public interface IIndexWriter
{
    /// <summary>Inserts new entries and updates changed ones, atomically for the whole batch.</summary>
    Task UpsertAsync(IReadOnlyCollection<IndexedEntry> entries, CancellationToken cancellationToken);

    /// <summary>Removes <paramref name="path"/> and, when <paramref name="recursive"/>, everything beneath it.</summary>
    Task RemoveAsync(string path, bool recursive, CancellationToken cancellationToken);
}
