using Microsoft.Data.Sqlite;
using Spotlight.Core.Models;
using Spotlight.Indexing.Storage;

namespace Spotlight.Tests.Indexing;

/// <summary>Exercises the real SQLite engine, including the FTS5 trigram tokenizer.</summary>
public sealed class SqliteIndexStoreTests : IDisposable
{
    private static readonly DateTimeOffset Stamp = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly TempDirectory _directory = new();
    private readonly SqliteIndexStore _store;

    public SqliteIndexStoreTests()
    {
        _store = new SqliteIndexStore(_directory.Combine("data", "index.db"));
    }

    public void Dispose()
    {
        // Pooled connections keep the file locked on Windows.
        SqliteConnection.ClearAllPools();
        _directory.Dispose();
    }

    private static IndexedEntry FileEntry(string path, long size = 1, DateTimeOffset? modified = null)
    {
        var name = path[(path.LastIndexOf('\\') + 1)..];
        var dot = name.LastIndexOf('.');
        return new IndexedEntry(path, name, dot < 0 ? string.Empty : name[(dot + 1)..].ToLowerInvariant(), false, size, modified ?? Stamp);
    }

    private static IndexedEntry Folder(string path) =>
        new(path, path[(path.LastIndexOf('\\') + 1)..], string.Empty, true, 0, Stamp);

    private async Task<List<string>> SearchAsync(string text, QueryFilters? filters = null) =>
        await _store.SearchNamesAsync(text, filters ?? QueryFilters.None, 50, CancellationToken.None)
            .Select(e => e.Name)
            .ToListAsync();

    [Fact]
    public async Task Initialize_creates_an_empty_database()
    {
        await _store.InitializeAsync();

        Assert.Equal(0, await _store.CountAsync());
    }

    [Fact]
    public async Task Finds_substrings_case_insensitively()
    {
        await _store.InitializeAsync();
        await _store.UpsertAsync([FileEntry(@"C:\docs\Quarterly Report.docx"), FileEntry(@"C:\docs\notes.txt")], CancellationToken.None);

        Assert.Equal(new[] { "Quarterly Report.docx" }, await SearchAsync("PORT"));
        Assert.Equal(new[] { "Quarterly Report.docx" }, await SearchAsync("terly rep"));
    }

    [Fact]
    public async Task Short_queries_match_name_prefixes_and_treat_wildcards_literally()
    {
        await _store.InitializeAsync();
        await _store.UpsertAsync([FileEntry(@"C:\a_b.txt"), FileEntry(@"C:\abc.txt"), FileEntry(@"C:\zzz.txt")], CancellationToken.None);

        Assert.Equal(new[] { "a_b.txt", "abc.txt" }, (await SearchAsync("a")).Order().ToList());
        Assert.Equal(new[] { "a_b.txt" }, await SearchAsync("a_"));
    }

    [Fact]
    public async Task Filters_narrow_results()
    {
        await _store.InitializeAsync();
        await _store.UpsertAsync(
            [
                FileEntry(@"C:\work\plan.pdf"),
                FileEntry(@"C:\work\plan.docx"),
                FileEntry(@"C:\other\plan.pdf"),
                Folder(@"C:\work\planning"),
            ],
            CancellationToken.None);

        Assert.Equal(2, (await SearchAsync("plan", new QueryFilters(Extension: "pdf"))).Count);
        Assert.Equal(new[] { "planning" }, await SearchAsync("plan", new QueryFilters(Kind: ResultKind.Folder)));
        Assert.Equal(3, (await SearchAsync("plan", new QueryFilters(Kind: ResultKind.File))).Count);
        Assert.Equal(3, (await SearchAsync("plan", new QueryFilters(InPath: @"C:\work"))).Count);
        Assert.Equal(new[] { "plan.pdf" }, await SearchAsync("plan", new QueryFilters(Extension: "pdf", InPath: @"C:\other")));
    }

    [Fact]
    public async Task Upserting_the_same_path_updates_instead_of_duplicating()
    {
        await _store.InitializeAsync();
        await _store.UpsertAsync([FileEntry(@"C:\a\alpha.txt", size: 1)], CancellationToken.None);
        await _store.UpsertAsync([FileEntry(@"C:\a\alpha.txt", size: 2, modified: Stamp.AddHours(1))], CancellationToken.None);

        Assert.Equal(1, await _store.CountAsync());
    }

    [Fact]
    public async Task Renamed_entry_is_found_under_the_new_name_only()
    {
        await _store.InitializeAsync();
        await _store.UpsertAsync([FileEntry(@"C:\a\alpha.txt")], CancellationToken.None);

        var renamed = FileEntry(@"C:\a\alpha.txt") with { Name = "bravo.txt", Modified = Stamp.AddMinutes(1) };
        await _store.UpsertAsync([renamed], CancellationToken.None);

        Assert.Empty(await SearchAsync("alpha"));
        Assert.Equal(new[] { "bravo.txt" }, await SearchAsync("bravo"));
    }

    [Fact]
    public async Task Recursive_remove_deletes_children_but_not_similarly_named_siblings()
    {
        await _store.InitializeAsync();
        await _store.UpsertAsync(
            [Folder(@"C:\a\b"), FileEntry(@"C:\a\b\child.txt"), FileEntry(@"C:\a\bc\keep.txt"), FileEntry(@"C:\a\b_x\keep2.txt")],
            CancellationToken.None);

        await _store.RemoveAsync(@"C:\a\b", recursive: true, CancellationToken.None);

        Assert.Equal(2, await _store.CountAsync());
        Assert.Empty(await SearchAsync("child"));
        Assert.Equal(new[] { "keep.txt" }, await SearchAsync("keep.txt"));
    }

    [Fact]
    public async Task Non_recursive_remove_only_deletes_the_exact_path()
    {
        await _store.InitializeAsync();
        await _store.UpsertAsync([Folder(@"C:\a\b"), FileEntry(@"C:\a\b\child.txt")], CancellationToken.None);

        await _store.RemoveAsync(@"C:\a\b", recursive: false, CancellationToken.None);

        Assert.Equal(1, await _store.CountAsync());
    }

    [Fact]
    public async Task Usage_counts_accumulate_and_survive_reload()
    {
        await _store.InitializeAsync();
        await _store.RecordUsageAsync("app:notepad", Stamp);
        await _store.RecordUsageAsync("app:notepad", Stamp.AddMinutes(5));

        var usage = await _store.LoadUsageAsync();

        Assert.Equal(2, usage["app:notepad"].Count);
        Assert.Equal(Stamp.AddMinutes(5), usage["app:notepad"].LastUsed);
    }

    [Fact]
    public async Task Schema_version_change_rebuilds_the_index_but_keeps_usage()
    {
        await _store.InitializeAsync();
        await _store.UpsertAsync([FileEntry(@"C:\a\keep-me-not.txt")], CancellationToken.None);
        await _store.RecordUsageAsync("app:notepad", Stamp);

        await using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _directory.Combine("data", "index.db") }.ToString()))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version = 99;";
            await command.ExecuteNonQueryAsync();
        }

        await _store.InitializeAsync();

        Assert.Equal(0, await _store.CountAsync());
        Assert.Single(await _store.LoadUsageAsync());
    }

    [Fact]
    public async Task Usage_tracker_boosts_launched_results()
    {
        await _store.InitializeAsync();
        var tracker = new SqliteUsageTracker(_store);

        Assert.Equal(0, tracker.GetBoost("app:notepad"));

        await tracker.RecordLaunchAsync("app:notepad");

        Assert.True(tracker.GetBoost("app:notepad") > 0);
        Assert.Equal(0, tracker.GetBoost("app:other"));
    }
}
