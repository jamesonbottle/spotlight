using Spotlight.Core.Models;
using Spotlight.Indexing;
using Spotlight.Indexing.Crawling;
using Spotlight.Indexing.Storage;
using Spotlight.Indexing.Tracking;

namespace Spotlight.Tests.Indexing;

public class ExclusionRulesTests
{
    [Theory]
    [InlineData("node_modules", true)]
    [InlineData("NODE_MODULES", true)]
    [InlineData(".git", true)]
    [InlineData("src", false)]
    public void Default_rules_skip_dependency_and_vcs_folders(string name, bool excluded)
    {
        Assert.Equal(excluded, ExclusionRules.Default.IsExcludedName(name));
    }

    [Theory]
    [InlineData(@"C:\Windows", true)]
    [InlineData(@"C:\Windows\System32", true)]
    [InlineData(@"c:\windows\temp", true)]
    [InlineData(@"C:\WindowsApps", false)]
    [InlineData(@"C:\Users\me", false)]
    public void Path_prefixes_match_whole_segments_only(string path, bool excluded)
    {
        var rules = new ExclusionRules([], [@"C:\Windows"]);

        Assert.Equal(excluded, rules.IsExcludedPath(path));
    }
}

public class FileCrawlerTests
{
    [Fact]
    public void Enumerates_files_and_folders_but_not_excluded_ones()
    {
        using var root = new TempDirectory();
        root.CreateFile("a.txt");
        root.CreateFile("sub", "Report.PDF");
        root.CreateFile("node_modules", "dep", "index.js");

        var entries = new FileCrawler().Enumerate(root.Path).ToList();
        var names = entries.Select(e => e.Name).ToList();

        Assert.Contains("a.txt", names);
        Assert.Contains("sub", names);
        Assert.Contains("Report.PDF", names);
        Assert.DoesNotContain("node_modules", names);
        Assert.DoesNotContain("index.js", names);
    }

    [Fact]
    public void Entries_carry_normalised_metadata()
    {
        using var root = new TempDirectory();
        var file = root.CreateFile("sub", "Report.PDF");
        File.WriteAllText(file, "12345");

        var entries = new FileCrawler().Enumerate(root.Path).ToList();

        var document = Assert.Single(entries, e => !e.IsDirectory);
        Assert.Equal("pdf", document.Extension);
        Assert.Equal(5, document.Size);
        Assert.Equal(file, document.Path);
        Assert.True(Assert.Single(entries, e => e.IsDirectory).Size == 0);
    }

    [Fact]
    public async Task CrawlAsync_batches_writes_and_reports_total()
    {
        using var root = new TempDirectory();
        for (var i = 0; i < 25; i++)
        {
            root.CreateFile($"file{i}.txt");
        }

        var writer = new RecordingWriter();
        var reported = new List<long>();

        var total = await new FileCrawler(batchSize: 10)
            .CrawlAsync([root.Path, Path.Combine(root.Path, "missing")], writer, new Progress<long>(reported.Add));

        Assert.Equal(25, total);
        Assert.Equal(new[] { 10, 10, 5 }, writer.BatchSizes);
    }

    [Fact]
    public async Task CrawlAsync_honours_cancellation()
    {
        using var root = new TempDirectory();
        root.CreateFile("a.txt");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new FileCrawler().CrawlAsync([root.Path], new RecordingWriter(), cancellationToken: cts.Token));
    }
}

public class IndexCoordinatorTests
{
    private static IndexCoordinator Create(RecordingWriter writer) =>
        new(new FileCrawler(), writer, new NoChangeTracker(), []);

    [Fact]
    public async Task Created_file_is_upserted()
    {
        using var root = new TempDirectory();
        var file = root.CreateFile("new.txt");
        var writer = new RecordingWriter();

        await Create(writer).ApplyAsync(new FileChange(FileChangeKind.Created, file), CancellationToken.None);

        Assert.Equal(new[] { file }, writer.Upserted.Select(e => e.Path));
    }

    [Fact]
    public async Task Change_for_a_path_that_no_longer_exists_is_ignored()
    {
        using var root = new TempDirectory();
        var writer = new RecordingWriter();

        await Create(writer).ApplyAsync(
            new FileChange(FileChangeKind.Changed, root.Combine("ghost.txt")),
            CancellationToken.None);

        Assert.Empty(writer.Upserted);
    }

    [Fact]
    public async Task Deleted_path_is_removed_recursively()
    {
        var writer = new RecordingWriter();

        await Create(writer).ApplyAsync(new FileChange(FileChangeKind.Deleted, @"C:\gone"), CancellationToken.None);

        var removed = Assert.Single(writer.Removed);
        Assert.Equal(@"C:\gone", removed.Path);
        Assert.True(removed.Recursive);
    }

    [Fact]
    public async Task Rename_removes_the_old_path_and_adds_the_new_one()
    {
        using var root = new TempDirectory();
        var renamed = root.CreateFile("new-name.txt");
        var writer = new RecordingWriter();

        await Create(writer).ApplyAsync(
            new FileChange(FileChangeKind.Renamed, renamed, OldPath: root.Combine("old-name.txt")),
            CancellationToken.None);

        var removed = Assert.Single(writer.Removed);
        Assert.Equal(root.Combine("old-name.txt"), removed.Path);
        Assert.True(removed.Recursive);
        Assert.Equal(new[] { renamed }, writer.Upserted.Select(e => e.Path));
    }

    [Fact]
    public async Task Moved_in_folder_has_its_contents_indexed()
    {
        using var root = new TempDirectory();
        var inner = root.CreateFile("moved", "inner.txt");
        var writer = new RecordingWriter();

        await Create(writer).ApplyAsync(
            new FileChange(FileChangeKind.Created, root.Combine("moved")),
            CancellationToken.None);

        Assert.Contains(inner, writer.Upserted.Select(e => e.Path));
    }

    private sealed class NoChangeTracker : IChangeTracker
    {
        public async IAsyncEnumerable<FileChange> WatchAsync(
            IReadOnlyCollection<string> roots,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield break;
        }
    }
}

internal sealed class RecordingWriter : IIndexWriter
{
    public List<int> BatchSizes { get; } = [];

    public List<IndexedEntry> Upserted { get; } = [];

    public List<(string Path, bool Recursive)> Removed { get; } = [];

    public Task UpsertAsync(IReadOnlyCollection<IndexedEntry> entries, CancellationToken cancellationToken)
    {
        BatchSizes.Add(entries.Count);
        Upserted.AddRange(entries);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string path, bool recursive, CancellationToken cancellationToken)
    {
        Removed.Add((path, recursive));
        return Task.CompletedTask;
    }
}
