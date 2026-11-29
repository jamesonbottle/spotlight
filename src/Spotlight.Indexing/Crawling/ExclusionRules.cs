using System.IO.Enumeration;

namespace Spotlight.Indexing.Crawling;

/// <summary>Decides which directories the crawler skips (by name anywhere, or by full path prefix).</summary>
public sealed class ExclusionRules
{
    private readonly HashSet<string> _directoryNames;
    private readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> _nameLookup;
    private readonly string[] _pathPrefixes;

    public ExclusionRules(IEnumerable<string> directoryNames, IEnumerable<string> pathPrefixes)
    {
        ArgumentNullException.ThrowIfNull(directoryNames);
        ArgumentNullException.ThrowIfNull(pathPrefixes);

        _directoryNames = new HashSet<string>(directoryNames, StringComparer.OrdinalIgnoreCase);
        _nameLookup = _directoryNames.GetAlternateLookup<ReadOnlySpan<char>>();
        _pathPrefixes = [.. pathPrefixes.Select(p => Path.TrimEndingDirectorySeparator(p))];
    }

    /// <summary>Sensible defaults: build/dependency output, VCS metadata, caches, and system-managed folders.</summary>
    public static ExclusionRules Default { get; } = new(
        directoryNames:
        [
            "node_modules", ".git", ".svn", ".hg", "__pycache__", ".venv", ".gradle",
            "$Recycle.Bin", "System Volume Information", "Cache", "Code Cache", "GPUCache",
        ],
        pathPrefixes: WindowsDefaults());

    public bool IsExcludedName(ReadOnlySpan<char> name) => _nameLookup.Contains(name);

    public bool IsExcludedPath(string fullPath)
    {
        ArgumentNullException.ThrowIfNull(fullPath);

        foreach (var prefix in _pathPrefixes)
        {
            if (fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && (fullPath.Length == prefix.Length || fullPath[prefix.Length] is '\\' or '/'))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True if the enumerated directory should be skipped entirely.</summary>
    internal bool ShouldSkipDirectory(ref FileSystemEntry entry) =>
        entry.IsDirectory && (IsExcludedName(entry.FileName) || IsExcludedPath(entry.ToFullPath()));

    private static IEnumerable<string> WindowsDefaults()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrEmpty(windows))
        {
            yield return windows;
        }
    }
}
