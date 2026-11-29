using System.Runtime.CompilerServices;
using Spotlight.Core.Abstractions;
using Spotlight.Core.Models;
using Spotlight.Core.Ranking;

namespace Spotlight.Providers.Apps;

/// <summary>
/// Finds installed apps by their Start Menu shortcuts. The shortcut itself is the launch target
/// (the shell resolves <c>.lnk</c> files), so no shortcut parsing is needed.
/// </summary>
/// <remarks>
/// The list is scanned once on first use and refreshed by <see cref="Refresh"/>; Start Menu folders are small,
/// so searching is an in-memory scan. Packaged (MSIX) apps are a later addition.
/// </remarks>
public sealed class StartMenuAppProvider : IResultProvider
{
    private readonly string[] _roots;
    private Task<IReadOnlyList<AppEntry>>? _cache;

    public StartMenuAppProvider(IEnumerable<string> startMenuRoots)
    {
        ArgumentNullException.ThrowIfNull(startMenuRoots);
        _roots = [.. startMenuRoots];
    }

    public string Name => "Applications";

    /// <summary>The standard all-users and per-user Start Menu program folders.</summary>
    public static IEnumerable<string> DefaultRoots()
    {
        yield return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs");
        yield return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs");
    }

    /// <summary>Re-scans on the next search.</summary>
    public void Refresh() => _cache = null;

    public async IAsyncEnumerable<SearchResult> SearchAsync(
        SearchQuery query,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.Filters.Kind is not (null or ResultKind.Application) || query.Text.Length == 0)
        {
            yield break;
        }

        var entries = await GetEntriesAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        foreach (var app in entries)
        {
            var score = MatchScorer.Score(query.Text, app.Name);
            if (score <= 0)
            {
                continue;
            }

            yield return new SearchResult(
                Id: "app:" + app.Path,
                Title: app.Name,
                Kind: ResultKind.Application,
                Target: app.Path,
                Subtitle: "Application",
                // Apps outrank equally good file matches: launching apps is the common case.
                Score: score + 50,
                IconKey: app.Path);
        }
    }

    private Task<IReadOnlyList<AppEntry>> GetEntriesAsync() => _cache ??= Task.Run(Scan);

    private IReadOnlyList<AppEntry> Scan()
    {
        var byName = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in _roots.Where(Directory.Exists))
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            foreach (var path in Directory.EnumerateFiles(root, "*.lnk", options))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (IsNoise(name))
                {
                    continue;
                }

                // The same app often appears in both all-users and per-user menus; keep the first.
                byName.TryAdd(name, new AppEntry(name, path));
            }
        }

        return [.. byName.Values];
    }

    private static bool IsNoise(string name) =>
        name.Contains("uninstall", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("readme", StringComparison.OrdinalIgnoreCase)
        || name.Contains("release notes", StringComparison.OrdinalIgnoreCase);

    private sealed record AppEntry(string Name, string Path);
}
