using Spotlight.Core.Ranking;

namespace Spotlight.Tests.Core;

public class MatchScorerTests
{
    [Fact]
    public void Tiers_are_ordered_exact_prefix_wordstart_substring_fuzzy()
    {
        var exact = MatchScorer.Score("code", "Code");
        var prefix = MatchScorer.Score("code", "Code Editor");
        var wordStart = MatchScorer.Score("studio", "Visual Studio");
        var substring = MatchScorer.Score("isual", "Visual Studio");
        var fuzzy = MatchScorer.Score("vs", "Visual Studio");

        Assert.True(exact > prefix, "exact > prefix");
        Assert.True(prefix > wordStart, "prefix > word start");
        Assert.True(wordStart > substring, "word start > substring");
        Assert.True(substring > fuzzy, "substring > fuzzy");
        Assert.True(fuzzy > 0, "fuzzy > 0");
    }

    [Fact]
    public void Matching_ignores_case()
    {
        Assert.Equal(MatchScorer.Exact, MatchScorer.Score("CODE", "code"));
    }

    [Fact]
    public void Non_matching_text_scores_zero()
    {
        Assert.Equal(0, MatchScorer.Score("xyz", "Visual Studio"));
    }

    [Theory]
    [InlineData("", "anything")]
    [InlineData("   ", "anything")]
    [InlineData("query", "")]
    public void Empty_input_scores_zero(string query, string candidate)
    {
        Assert.Equal(0, MatchScorer.Score(query, candidate));
    }

    [Fact]
    public void Shorter_candidates_rank_above_longer_ones_in_the_same_tier()
    {
        Assert.True(MatchScorer.Score("note", "Notepad") > MatchScorer.Score("note", "Notepad++ Portable Edition"));
    }

    [Fact]
    public void Acronyms_match_word_starts()
    {
        Assert.True(MatchScorer.Score("vsc", "Visual Studio Code") > 0);
    }

    [Fact]
    public void Every_word_of_a_multi_word_query_must_match()
    {
        Assert.True(MatchScorer.Score("code visual", "Visual Studio Code") > 0);
        Assert.Equal(0, MatchScorer.Score("code zzz", "Visual Studio Code"));
    }

    [Fact]
    public void Whole_phrase_beats_scattered_words()
    {
        var phrase = MatchScorer.Score("visual studio", "Visual Studio Code");
        var scattered = MatchScorer.Score("studio visual", "Visual Studio Code");

        Assert.True(phrase > scattered);
    }
}
