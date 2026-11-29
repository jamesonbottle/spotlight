using System.Collections.Concurrent;
using Spotlight.Core.Abstractions;
using Spotlight.Core.Ranking;

namespace Spotlight.Indexing.Storage;

/// <summary>
/// Frecency tracker. Reads come from an in-memory snapshot (hot path, called per result per keystroke);
/// launches update the snapshot immediately and persist to SQLite.
/// </summary>
public sealed class SqliteUsageTracker(SqliteIndexStore store, TimeProvider? timeProvider = null) : IUsageTracker
{
    private readonly ConcurrentDictionary<string, UsageRecord> _records = new(StringComparer.Ordinal);
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        foreach (var (id, record) in await store.LoadUsageAsync(cancellationToken).ConfigureAwait(false))
        {
            _records[id] = record;
        }
    }

    public double GetBoost(string resultId) =>
        _records.TryGetValue(resultId, out var record)
            ? Frecency.Boost(record.Count, record.LastUsed, _time.GetUtcNow())
            : 0;

    public async Task RecordLaunchAsync(string resultId, CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow();
        _records.AddOrUpdate(
            resultId,
            _ => new UsageRecord(1, now),
            (_, existing) => new UsageRecord(existing.Count + 1, now));

        await store.RecordUsageAsync(resultId, now, cancellationToken).ConfigureAwait(false);
    }
}
