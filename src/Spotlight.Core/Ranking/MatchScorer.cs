namespace Spotlight.Core.Ranking;

/// <summary>
/// Scores how well a candidate string matches a query. 0 means no match.
/// Order of preference: exact, prefix, word-start substring, substring, fuzzy subsequence (including acronyms).
/// </summary>
public static class MatchScorer
{
    public const double Exact = 1000;
    public const double Prefix = 800;
    public const double WordStart = 600;
    public const double Substring = 400;
    public const double Fuzzy = 100;

    public static double Score(string query, string candidate)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(candidate);

        query = query.Trim();
        if (query.Length == 0 || candidate.Length == 0)
        {
            return 0;
        }

        // Whole-phrase match first so "visual studio" prefers "Visual Studio Code".
        var whole = ScoreSingle(query, candidate);
        if (whole > 0 || !query.Contains(' ', StringComparison.Ordinal))
        {
            return whole;
        }

        // Otherwise every word must match somewhere ("code visual"); average their scores.
        var total = 0.0;
        var count = 0;
        foreach (var word in query.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var score = ScoreSingle(word, candidate);
            if (score <= 0)
            {
                return 0;
            }

            total += score;
            count++;
        }

        return count == 0 ? 0 : total / count;
    }

    private static double ScoreSingle(string query, string candidate)
    {
        if (candidate.Equals(query, StringComparison.OrdinalIgnoreCase))
        {
            return Exact;
        }

        // Longer candidates rank slightly lower than tighter ones. Capped so tiers never overlap.
        var lengthPenalty = Math.Min(50, (candidate.Length - query.Length) * 0.5);

        if (candidate.StartsWith(query, StringComparison.OrdinalIgnoreCase))
        {
            return Prefix - lengthPenalty;
        }

        var index = candidate.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (index >= 0)
        {
            var tier = IsWordStart(candidate, index) ? WordStart : Substring;
            return tier - lengthPenalty - Math.Min(index * 0.1, 10);
        }

        return ScoreFuzzy(query, candidate);
    }

    private static double ScoreFuzzy(string query, string candidate)
    {
        var bonus = 0.0;
        var queryIndex = 0;
        var previousMatch = -2;

        for (var i = 0; i < candidate.Length && queryIndex < query.Length; i++)
        {
            if (char.ToUpperInvariant(candidate[i]) != char.ToUpperInvariant(query[queryIndex]))
            {
                continue;
            }

            if (IsWordStart(candidate, i))
            {
                bonus += 10;
            }
            else if (previousMatch == i - 1)
            {
                bonus += 5;
            }
            else
            {
                bonus += 1;
            }

            previousMatch = i;
            queryIndex++;
        }

        // Max fuzzy score is Fuzzy + 200 = 300, always below the weakest substring score.
        return queryIndex == query.Length ? Fuzzy + Math.Min(bonus, 200) : 0;
    }

    private static bool IsWordStart(string text, int index)
    {
        if (index == 0)
        {
            return true;
        }

        var previous = text[index - 1];
        var current = text[index];
        return !char.IsLetterOrDigit(previous) || (char.IsLower(previous) && char.IsUpper(current));
    }
}
