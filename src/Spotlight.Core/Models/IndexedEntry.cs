namespace Spotlight.Core.Models;

/// <summary>A file or folder as stored in the name index.</summary>
public sealed record IndexedEntry(
    string Path,
    string Name,
    string Extension,
    bool IsDirectory,
    long Size,
    DateTimeOffset Modified);
