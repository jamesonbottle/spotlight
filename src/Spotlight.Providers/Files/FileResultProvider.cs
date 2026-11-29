using System.Runtime.CompilerServices;
using Spotlight.Core.Abstractions;
using Spotlight.Core.Models;
using Spotlight.Core.Ranking;

namespace Spotlight.Providers.Files;

/// <summary>Searches the file/folder name index.</summary>
public sealed class FileResultProvider(IFileIndex index) : IResultProvider
{
    private const int CandidateLimit = 200;

    public string Name => "Files";

    public async IAsyncEnumerable<SearchResult> SearchAsync(
        SearchQuery query,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.Filters.Kind is not (null or ResultKind.File or ResultKind.Folder) || query.IsEmpty)
        {
            yield break;
        }

        await foreach (var entry in index
            .SearchNamesAsync(query.Text, query.Filters, CandidateLimit, cancellationToken)
            .ConfigureAwait(false))
        {
            // With only filters (no text) every hit qualifies; give them a flat mid score.
            var score = query.Text.Length == 0 ? MatchScorer.Substring : MatchScorer.Score(query.Text, entry.Name);
            if (score <= 0)
            {
                continue;
            }

            yield return new SearchResult(
                Id: "file:" + entry.Path,
                Title: entry.Name,
                Kind: entry.IsDirectory ? ResultKind.Folder : ResultKind.File,
                Target: entry.Path,
                Subtitle: Path.GetDirectoryName(entry.Path),
                Score: score,
                IconKey: entry.Path);
        }
    }
}
