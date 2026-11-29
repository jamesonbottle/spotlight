namespace Spotlight.Core.Models;

/// <summary>A single row in the result list.</summary>
/// <param name="Id">Stable identity used for usage tracking (frecency). Must not change between runs.</param>
/// <param name="Title">Primary text.</param>
/// <param name="Kind">Category used for grouping and icons.</param>
/// <param name="Target">Path, URI, or command payload the launcher acts on.</param>
/// <param name="Subtitle">Secondary text, usually a path or description.</param>
/// <param name="Score">Relevance. Higher sorts first.</param>
/// <param name="IconKey">Optional hint for icon lookup (path, AppUserModelID, glyph name).</param>
public sealed record SearchResult(
    string Id,
    string Title,
    ResultKind Kind,
    string Target,
    string? Subtitle = null,
    double Score = 0,
    string? IconKey = null);
