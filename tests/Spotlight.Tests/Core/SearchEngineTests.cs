using System.Runtime.CompilerServices;
using Spotlight.Core.Abstractions;
using Spotlight.Core.Models;
using Spotlight.Core.Querying;

namespace Spotlight.Tests.Core;

public class SearchEngineTests
{
    private static readonly SearchQuery Query = QueryParser.Parse("x");

    private static SearchResult Result(string id, double score, string? title = null) =>
        new(id, title ?? id, ResultKind.File, "target:" + id, Score: score);

    private static async Task<IReadOnlyList<SearchResult>> FinalSnapshotAsync(SearchEngine engine, SearchQuery? query = null)
    {
        IReadOnlyList<SearchResult> last = [];
        await foreach (var snapshot in engine.SearchAsync(query ?? Query))
        {
            last = snapshot;
        }

        return last;
    }

    [Fact]
    public async Task Merges_providers_and_ranks_by_score()
    {
        var engine = new SearchEngine(
        [
            new FakeProvider("a", Result("low", 10), Result("high", 90)),
            new FakeProvider("b", Result("mid", 50)),
        ]);

        var final = await FinalSnapshotAsync(engine);

        Assert.Equal(new[] { "high", "mid", "low" }, final.Select(r => r.Id));
    }

    [Fact]
    public async Task Usage_boost_can_lift_a_lower_scored_result()
    {
        var engine = new SearchEngine(
            [new FakeProvider("a", Result("often-used", 40), Result("better-match", 60))],
            new FakeUsage(("often-used", 100)));

        var final = await FinalSnapshotAsync(engine);

        Assert.Equal("often-used", final[0].Id);
    }

    [Fact]
    public async Task Failing_provider_does_not_hide_other_results()
    {
        var failures = new List<string>();
        var engine = new SearchEngine(
            [new ThrowingProvider(), new FakeProvider("ok", Result("survivor", 1))],
            onProviderError: (provider, _) => failures.Add(provider.Name));

        var final = await FinalSnapshotAsync(engine);

        Assert.Equal(new[] { "survivor" }, final.Select(r => r.Id));
        Assert.Equal(new[] { "Throwing" }, failures);
    }

    [Fact]
    public async Task Result_count_is_capped()
    {
        var results = Enumerable.Range(0, 20).Select(i => Result("r" + i, i)).ToArray();
        var engine = new SearchEngine([new FakeProvider("a", results)], maxResults: 5);

        var final = await FinalSnapshotAsync(engine);

        Assert.Equal(5, final.Count);
        Assert.Equal("r19", final[0].Id);
    }

    [Fact]
    public async Task Empty_query_returns_no_snapshots()
    {
        var engine = new SearchEngine([new FakeProvider("a", Result("never", 1))]);

        var snapshots = await engine.SearchAsync(QueryParser.Parse("  ")).ToListAsync();

        Assert.Empty(snapshots);
    }

    [Fact]
    public async Task Cancellation_stops_a_hung_provider()
    {
        var engine = new SearchEngine([new HangingProvider()]);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var unused in engine.SearchAsync(Query, cts.Token))
            {
            }
        });
    }

    private sealed class FakeProvider(string name, params SearchResult[] results) : IResultProvider
    {
        public string Name => name;

        public async IAsyncEnumerable<SearchResult> SearchAsync(
            SearchQuery query,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var result in results)
            {
                yield return result;
                await Task.Yield();
            }
        }
    }

    private sealed class ThrowingProvider : IResultProvider
    {
        public string Name => "Throwing";

        public async IAsyncEnumerable<SearchResult> SearchAsync(
            SearchQuery query,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            throw new InvalidOperationException("boom");
#pragma warning disable CS0162 // Unreachable: makes this an iterator.
            yield break;
#pragma warning restore CS0162
        }
    }

    private sealed class HangingProvider : IResultProvider
    {
        public string Name => "Hanging";

        public async IAsyncEnumerable<SearchResult> SearchAsync(
            SearchQuery query,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            yield break;
        }
    }

    private sealed class FakeUsage(params (string Id, double Boost)[] boosts) : IUsageTracker
    {
        private readonly Dictionary<string, double> _boosts = boosts.ToDictionary(b => b.Id, b => b.Boost);

        public double GetBoost(string resultId) => _boosts.GetValueOrDefault(resultId);

        public Task RecordLaunchAsync(string resultId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
