using Spotlight.Core.Models;

namespace Spotlight.Core.Abstractions;

/// <summary>Read side of the file/folder name index. Implemented by <c>Spotlight.Indexing</c>.</summary>
public interface IFileIndex
{
    /// <summary>Returns entries whose name contains <paramref name="text"/> and that satisfy <paramref name="filters"/>.</summary>
    IAsyncEnumerable<IndexedEntry> SearchNamesAsync(
        string text,
        QueryFilters filters,
        int limit,
        CancellationToken cancellationToken);
}
