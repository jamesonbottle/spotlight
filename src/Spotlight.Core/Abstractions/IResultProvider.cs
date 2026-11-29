using Spotlight.Core.Models;

namespace Spotlight.Core.Abstractions;

/// <summary>
/// A source of results (apps, files, calculator, ...). Providers are registered via DI and queried in parallel.
/// </summary>
public interface IResultProvider
{
    /// <summary>Short, stable name used for diagnostics and settings (enable/disable).</summary>
    string Name { get; }

    /// <summary>
    /// Streams results for <paramref name="query"/>. Implementations must honour <paramref name="cancellationToken"/>
    /// promptly: every keystroke cancels the previous query.
    /// </summary>
    IAsyncEnumerable<SearchResult> SearchAsync(SearchQuery query, CancellationToken cancellationToken);
}
