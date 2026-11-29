using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Spotlight.Core.Abstractions;
using Spotlight.Core.Models;
using Spotlight.Core.Querying;
using Spotlight.Providers.Commands;

namespace Spotlight.App.ViewModels;

/// <summary>How the user chose to act on a result.</summary>
public enum ActivationMode
{
    Open,
    Reveal,
    RunAsAdministrator,
}

/// <summary>
/// Drives the launcher: turns typed text into a streaming, cancellable search and performs the chosen action.
/// Free of WinUI types so it can be unit-tested.
/// </summary>
public sealed partial class LauncherViewModel(
    SearchEngine engine,
    IShellLauncher shell,
    IUsageTracker usage) : ObservableObject
{
    private CancellationTokenSource? _searchCts;

    [ObservableProperty]
    private string _status = string.Empty;

    public ObservableCollection<SearchResult> Results { get; } = [];

    /// <summary>Raised after the result list changed, so the view can reset the selection.</summary>
    public event EventHandler? ResultsChanged;

    public event EventHandler? QuitRequested;

    /// <summary>The user chose a calculation; the view copies the value to the clipboard.</summary>
    public event EventHandler<string>? CopyRequested;

    /// <summary>Cancels any running search and starts a new one for <paramref name="text"/>.</summary>
    public async Task UpdateQueryAsync(string text)
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        var cts = _searchCts = new CancellationTokenSource();

        Status = string.Empty;
        var query = QueryParser.Parse(text);
        if (query.IsEmpty)
        {
            ReplaceResults([]);
            return;
        }

        try
        {
            await foreach (var snapshot in engine.SearchAsync(query, cts.Token))
            {
                ReplaceResults(snapshot);
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer keystroke.
        }
    }

    /// <summary>Performs <paramref name="mode"/> on <paramref name="result"/>. Returns true if the launcher should close.</summary>
    public async Task<bool> ActivateAsync(SearchResult result, ActivationMode mode)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.Target == BuiltInCommandsProvider.QuitTarget)
        {
            QuitRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        if (result.Kind == ResultKind.Calculation)
        {
            CopyRequested?.Invoke(this, result.Target);
            return true;
        }

        try
        {
            switch (mode)
            {
                case ActivationMode.Reveal:
                    shell.Reveal(result.Target);
                    break;
                case ActivationMode.RunAsAdministrator:
                    shell.RunAsAdministrator(result.Target);
                    break;
                default:
                    shell.Open(result.Target);
                    break;
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or ArgumentException)
        {
            Status = $"Couldn't open \"{result.Title}\": {ex.Message}";
            return false;
        }

        await usage.RecordLaunchAsync(result.Id).ConfigureAwait(true);
        return true;
    }

    /// <summary>Stops any running search and clears the list. Called when the launcher hides.</summary>
    public void Reset()
    {
        _searchCts?.Cancel();
        Status = string.Empty;
        ReplaceResults([]);
    }

    private void ReplaceResults(IReadOnlyList<SearchResult> snapshot)
    {
        if (Results.Count == snapshot.Count && Results.Zip(snapshot).All(pair => pair.First.Id == pair.Second.Id))
        {
            return; // Same rows in the same order: avoid a pointless redraw.
        }

        Results.Clear();
        foreach (var result in snapshot)
        {
            Results.Add(result);
        }

        ResultsChanged?.Invoke(this, EventArgs.Empty);
    }
}
