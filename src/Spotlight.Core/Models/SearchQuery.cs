namespace Spotlight.Core.Models;

/// <summary>Optional filters parsed out of the query text (<c>kind:</c>, <c>ext:</c>, <c>in:</c>).</summary>
public sealed record QueryFilters(ResultKind? Kind = null, string? Extension = null, string? InPath = null)
{
    public static QueryFilters None { get; } = new();

    public bool IsEmpty => Kind is null && Extension is null && InPath is null;
}

/// <summary>A parsed query. <see cref="Text"/> is what remains after filters are removed.</summary>
public sealed record SearchQuery(string Raw, string Text, QueryFilters Filters)
{
    public bool IsEmpty => Text.Length == 0 && Filters.IsEmpty;
}
