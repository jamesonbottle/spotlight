using Spotlight.Core.Models;
using Spotlight.Core.Querying;

namespace Spotlight.Tests.Core;

public class QueryParserTests
{
    [Fact]
    public void Plain_text_has_no_filters()
    {
        var query = QueryParser.Parse("hello world");

        Assert.Equal("hello world", query.Text);
        Assert.True(query.Filters.IsEmpty);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_input_is_empty(string? raw)
    {
        Assert.True(QueryParser.Parse(raw).IsEmpty);
    }

    [Fact]
    public void Extension_filter_is_normalised()
    {
        var query = QueryParser.Parse("report ext:.PDF");

        Assert.Equal("report", query.Text);
        Assert.Equal("pdf", query.Filters.Extension);
    }

    [Theory]
    [InlineData("kind:app code", ResultKind.Application)]
    [InlineData("kind:folder src", ResultKind.Folder)]
    [InlineData("kind:files notes", ResultKind.File)]
    public void Kind_filter_is_recognised(string raw, ResultKind expected)
    {
        Assert.Equal(expected, QueryParser.Parse(raw).Filters.Kind);
    }

    [Fact]
    public void Quoted_path_filter_keeps_its_spaces()
    {
        var query = QueryParser.Parse("in:\"C:\\My Docs\" notes");

        Assert.Equal("C:\\My Docs", query.Filters.InPath);
        Assert.Equal("notes", query.Text);
    }

    [Theory]
    [InlineData("C:\\temp")]
    [InlineData("kind:nonsense")]
    [InlineData("ext:")]
    [InlineData("http://example.com")]
    public void Unknown_or_empty_filters_stay_in_the_text(string raw)
    {
        var query = QueryParser.Parse(raw);

        Assert.Equal(raw, query.Text);
        Assert.True(query.Filters.IsEmpty);
    }

    [Fact]
    public void Filters_only_query_is_not_empty()
    {
        Assert.False(QueryParser.Parse("ext:pdf").IsEmpty);
    }
}
