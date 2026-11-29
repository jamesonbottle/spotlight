using Spotlight.Core.Abstractions;
using Spotlight.Core.Models;

namespace Spotlight.Providers.Web;

/// <summary>Always offers "Search the web for ..." as the last row.</summary>
/// <param name="urlTemplate">URL with a <c>{0}</c> placeholder for the escaped query.</param>
public sealed class WebSearchProvider(string urlTemplate = WebSearchProvider.DefaultUrlTemplate) : IResultProvider
{
    public const string DefaultUrlTemplate = "https://www.bing.com/search?q={0}";

    public string Name => "WebSearch";

    public IAsyncEnumerable<SearchResult> SearchAsync(SearchQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Create(query).ToAsyncEnumerable();
    }

    private IEnumerable<SearchResult> Create(SearchQuery query)
    {
        var text = query.Text.Trim();
        if (text.Length == 0 || !query.Filters.IsEmpty)
        {
            yield break;
        }

        yield return new SearchResult(
            Id: "web:" + text,
            Title: $"Search the web for \"{text}\"",
            Kind: ResultKind.WebSearch,
            Target: string.Format(System.Globalization.CultureInfo.InvariantCulture, urlTemplate, Uri.EscapeDataString(text)),
            Score: 1);
    }
}
