using Spotlight.Core.Abstractions;
using Spotlight.Core.Models;
using Spotlight.Core.Ranking;

namespace Spotlight.Providers.Commands;

/// <summary>
/// App-level commands. Their <see cref="SearchResult.Target"/> uses the <c>spotlight:</c> scheme,
/// which the UI interprets itself instead of handing to the shell.
/// </summary>
public sealed class BuiltInCommandsProvider : IResultProvider
{
    public const string QuitTarget = "spotlight:quit";

    private static readonly SearchResult Quit = new(
        Id: "cmd:quit",
        Title: "Quit Spotlight",
        Kind: ResultKind.Command,
        Target: QuitTarget,
        Subtitle: "Exit the launcher");

    public string Name => "Commands";

    public IAsyncEnumerable<SearchResult> SearchAsync(SearchQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Match(query).ToAsyncEnumerable();
    }

    private static IEnumerable<SearchResult> Match(SearchQuery query)
    {
        if (query.Filters.Kind is not (null or ResultKind.Command) || query.Text.Length == 0)
        {
            yield break;
        }

        var score = Math.Max(MatchScorer.Score(query.Text, Quit.Title), MatchScorer.Score(query.Text, "exit"));
        if (score > 0)
        {
            yield return Quit with { Score = score };
        }
    }
}
