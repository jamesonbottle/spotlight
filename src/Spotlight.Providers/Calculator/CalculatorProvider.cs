using System.Buffers;
using System.Globalization;
using Spotlight.Core.Abstractions;
using Spotlight.Core.Models;

namespace Spotlight.Providers.Calculator;

/// <summary>Shows the value of arithmetic typed into the search box, e.g. <c>(2+3)*4</c>.</summary>
public sealed class CalculatorProvider : IResultProvider
{
    /// <summary>Above every match tier so a calculation becomes the Top Hit.</summary>
    internal const double CalculationScore = 1100;

    public string Name => "Calculator";

    public IAsyncEnumerable<SearchResult> SearchAsync(SearchQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Evaluate(query).ToAsyncEnumerable();
    }

    private static IEnumerable<SearchResult> Evaluate(SearchQuery query)
    {
        var text = query.Text.Trim();
        if (!query.Filters.IsEmpty || text.Length < 3 || !LooksLikeExpression(text))
        {
            yield break;
        }

        if (!ExpressionEvaluator.TryEvaluate(text, out var value))
        {
            yield break;
        }

        var formatted = value.ToString("G15", CultureInfo.InvariantCulture);
        yield return new SearchResult(
            Id: "calc",
            Title: formatted,
            Kind: ResultKind.Calculation,
            Target: formatted,
            Subtitle: text + " =",
            Score: CalculationScore);
    }

    private static readonly SearchValues<char> OperatorChars = SearchValues.Create("+-*/^()");

    // A bare number ("42") is not a calculation; it needs an operator, parenthesis, or function.
    private static bool LooksLikeExpression(string text) =>
        text.Any(char.IsAsciiDigit)
        && !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
        && (text.AsSpan().IndexOfAny(OperatorChars) >= 0 || text.Any(char.IsAsciiLetter));
}
