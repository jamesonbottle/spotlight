using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Spotlight.Core.Abstractions;
using Spotlight.Core.Models;

namespace Spotlight.Core.Querying;

/// <summary>
/// Fans a query out to every provider in parallel and streams back ranked snapshots as results arrive.
/// The first result of a snapshot is the "Top Hit".
/// </summary>
public sealed class SearchEngine
{
    private readonly IReadOnlyList<IResultProvider> _providers;
    private readonly IUsageTracker _usage;
    private readonly int _maxResults;
    private readonly Action<IResultProvider, Exception>? _onProviderError;

    public SearchEngine(
        IEnumerable<IResultProvider> providers,
        IUsageTracker? usage = null,
        int maxResults = 50,
        Action<IResultProvider, Exception>? onProviderError = null)
    {
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxResults, 1);

        _providers = [.. providers];
        _usage = usage ?? NullUsageTracker.Instance;
        _maxResults = maxResults;
        _onProviderError = onProviderError;
    }

    /// <summary>
    /// Yields a ranked snapshot each time a burst of provider results has been drained.
    /// Cancelling <paramref name="cancellationToken"/> stops all providers and ends the sequence by throwing.
    /// </summary>
    public async IAsyncEnumerable<IReadOnlyList<SearchResult>> SearchAsync(
        SearchQuery query,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.IsEmpty || _providers.Count == 0)
        {
            yield break;
        }

        var channel = Channel.CreateUnbounded<SearchResult>(new UnboundedChannelOptions { SingleReader = true });
        var producer = ProduceAsync(query, channel.Writer, cancellationToken);

        var results = new List<SearchResult>();
        var reader = channel.Reader;

        while (await reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
        {
            while (reader.TryRead(out var result))
            {
                results.Add(result with { Score = result.Score + _usage.GetBoost(result.Id) });
            }

            yield return Rank(results);
        }

        await producer.ConfigureAwait(false);
    }

    private async Task ProduceAsync(SearchQuery query, ChannelWriter<SearchResult> writer, CancellationToken cancellationToken)
    {
        try
        {
            await Task.WhenAll(_providers.Select(p => RunProviderAsync(p, query, writer, cancellationToken)))
                .ConfigureAwait(false);
        }
        finally
        {
            writer.TryComplete();
        }
    }

    private async Task RunProviderAsync(
        IResultProvider provider,
        SearchQuery query,
        ChannelWriter<SearchResult> writer,
        CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var result in provider.SearchAsync(query, cancellationToken).ConfigureAwait(false))
            {
                await writer.WriteAsync(result, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // A newer keystroke superseded this query.
        }
#pragma warning disable CA1031 // One misbehaving provider must not take down search.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _onProviderError?.Invoke(provider, ex);
        }
    }

    private List<SearchResult> Rank(List<SearchResult> results) =>
    [
        .. results
            .OrderByDescending(r => r.Score)
            .ThenBy(r => r.Title, StringComparer.OrdinalIgnoreCase)
            .Take(_maxResults),
    ];
}
