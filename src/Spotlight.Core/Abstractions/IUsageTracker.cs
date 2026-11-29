namespace Spotlight.Core.Abstractions;

/// <summary>Tracks which results the user launches so frequently/recently used ones rank higher.</summary>
public interface IUsageTracker
{
    /// <summary>Ranking boost for <paramref name="resultId"/>. Must be cheap: it is called per result per keystroke.</summary>
    double GetBoost(string resultId);

    Task RecordLaunchAsync(string resultId, CancellationToken cancellationToken = default);
}

/// <summary>Default tracker that never boosts anything.</summary>
public sealed class NullUsageTracker : IUsageTracker
{
    public static NullUsageTracker Instance { get; } = new();

    public double GetBoost(string resultId) => 0;

    public Task RecordLaunchAsync(string resultId, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
