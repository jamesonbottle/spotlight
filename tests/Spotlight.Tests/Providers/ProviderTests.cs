using Spotlight.Core.Models;
using Spotlight.Core.Querying;
using Spotlight.Providers.Apps;
using Spotlight.Providers.Calculator;
using Spotlight.Providers.Commands;
using Spotlight.Providers.Web;

namespace Spotlight.Tests.Providers;

public class CalculatorProviderTests
{
    private static Task<List<SearchResult>> Run(string text) =>
        new CalculatorProvider().SearchAsync(QueryParser.Parse(text), CancellationToken.None).ToListAsync().AsTask();

    [Fact]
    public async Task Calculation_becomes_the_top_hit()
    {
        var results = await Run("(2+3)*4");

        var result = Assert.Single(results);
        Assert.Equal("20", result.Title);
        Assert.Equal(ResultKind.Calculation, result.Kind);
        Assert.True(result.Score > 1000);
    }

    [Fact]
    public async Task Floating_point_noise_is_trimmed()
    {
        var result = Assert.Single(await Run("0.1+0.2"));

        Assert.Equal("0.3", result.Title);
    }

    [Theory]
    [InlineData("42")]
    [InlineData("hello")]
    [InlineData("ab12")]
    [InlineData("1/0")]
    [InlineData("kind:app 2+2")]
    public async Task Non_calculations_produce_nothing(string text)
    {
        Assert.Empty(await Run(text));
    }
}

public class WebSearchProviderTests
{
    [Fact]
    public async Task Offers_an_escaped_web_search()
    {
        var provider = new WebSearchProvider("https://example.test/?q={0}");

        var results = await provider.SearchAsync(QueryParser.Parse("c# & more"), CancellationToken.None).ToListAsync();

        var result = Assert.Single(results);
        Assert.Equal(ResultKind.WebSearch, result.Kind);
        Assert.Equal("https://example.test/?q=c%23%20%26%20more", result.Target);
    }

    [Fact]
    public async Task Stays_quiet_for_empty_or_filtered_queries()
    {
        var provider = new WebSearchProvider();

        Assert.Empty(await provider.SearchAsync(QueryParser.Parse(string.Empty), CancellationToken.None).ToListAsync());
        Assert.Empty(await provider.SearchAsync(QueryParser.Parse("ext:pdf"), CancellationToken.None).ToListAsync());
    }
}

public class BuiltInCommandsProviderTests
{
    [Theory]
    [InlineData("quit")]
    [InlineData("exit")]
    [InlineData("quit spotlight")]
    public async Task Quit_is_offered(string text)
    {
        var results = await new BuiltInCommandsProvider()
            .SearchAsync(QueryParser.Parse(text), CancellationToken.None)
            .ToListAsync();

        var result = Assert.Single(results);
        Assert.Equal(BuiltInCommandsProvider.QuitTarget, result.Target);
    }

    [Fact]
    public async Task Unrelated_text_matches_nothing()
    {
        var results = await new BuiltInCommandsProvider()
            .SearchAsync(QueryParser.Parse("zebra"), CancellationToken.None)
            .ToListAsync();

        Assert.Empty(results);
    }
}

public class StartMenuAppProviderTests
{
    private static Task<List<SearchResult>> Run(StartMenuAppProvider provider, string text) =>
        provider.SearchAsync(QueryParser.Parse(text), CancellationToken.None).ToListAsync().AsTask();

    [Fact]
    public async Task Finds_apps_in_nested_folders_and_targets_the_shortcut()
    {
        using var menu = new TempDirectory();
        var shortcut = menu.CreateFile("Dev Tools", "Visual Studio Code.lnk");
        menu.CreateFile("Notepad.lnk");

        var results = await Run(new StartMenuAppProvider([menu.Path]), "code");

        var result = Assert.Single(results);
        Assert.Equal("Visual Studio Code", result.Title);
        Assert.Equal(ResultKind.Application, result.Kind);
        Assert.Equal(shortcut, result.Target);
    }

    [Fact]
    public async Task Skips_uninstallers_and_readmes()
    {
        using var menu = new TempDirectory();
        menu.CreateFile("Uninstall Foo.lnk");
        menu.CreateFile("Readme.lnk");

        Assert.Empty(await Run(new StartMenuAppProvider([menu.Path]), "foo"));
        Assert.Empty(await Run(new StartMenuAppProvider([menu.Path]), "readme"));
    }

    [Fact]
    public async Task Same_app_in_two_roots_appears_once()
    {
        using var common = new TempDirectory();
        using var user = new TempDirectory();
        common.CreateFile("Notepad.lnk");
        user.CreateFile("Notepad.lnk");

        var results = await Run(new StartMenuAppProvider([common.Path, user.Path]), "notepad");

        Assert.Single(results);
    }

    [Fact]
    public async Task Ignores_queries_filtered_to_another_kind_and_missing_roots()
    {
        using var menu = new TempDirectory();
        menu.CreateFile("Notepad.lnk");
        var provider = new StartMenuAppProvider([menu.Path, Path.Combine(menu.Path, "does-not-exist")]);

        Assert.Empty(await Run(provider, "kind:file notepad"));
        Assert.Single(await Run(provider, "notepad"));
    }

    [Fact]
    public async Task Refresh_picks_up_new_shortcuts()
    {
        using var menu = new TempDirectory();
        var provider = new StartMenuAppProvider([menu.Path]);
        Assert.Empty(await Run(provider, "calc"));

        menu.CreateFile("Calculator.lnk");
        provider.Refresh();

        Assert.Single(await Run(provider, "calc"));
    }
}
