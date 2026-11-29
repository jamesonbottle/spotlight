using System.Diagnostics;
using Spotlight.Indexing;
using Spotlight.Indexing.Storage;

namespace Spotlight.App.Services;

/// <summary>Owns the lifetime of the background index: open the database, load usage, then crawl and watch.</summary>
internal sealed class IndexingService(
    SqliteIndexStore store,
    SqliteUsageTracker usage,
    IndexCoordinator coordinator) : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private Task? _running;

    /// <summary>Opens the store and loads usage (fast), then starts crawling in the background and returns.</summary>
    public async Task StartAsync()
    {
        await store.InitializeAsync(_cts.Token);
        await usage.LoadAsync(_cts.Token);
        _running = RunAsync();
    }

    private async Task RunAsync()
    {
        try
        {
            // Crawler enumeration is synchronous; keep it off the UI thread.
            await Task.Run(() => coordinator.RunAsync(cancellationToken: _cts.Token), _cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
#pragma warning disable CA1031 // Indexing must never take the launcher down.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Debug.WriteLine($"Indexing stopped: {ex}");
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
