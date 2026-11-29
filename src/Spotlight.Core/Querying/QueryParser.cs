using System.Globalization;
using Spotlight.Core.Models;

namespace Spotlight.Core.Querying;

/// <summary>
/// Splits raw input into free text and filters: <c>kind:app</c>, <c>ext:pdf</c>, <c>in:"C:\My Docs"</c>.
/// Unknown prefixes (for example a drive path like <c>C:\temp</c>) stay in the text.
/// </summary>
public static class QueryParser
{
    public static SearchQuery Parse(string? raw)
    {
        raw ??= string.Empty;

        ResultKind? kind = null;
        string? extension = null;
        string? inPath = null;
        var text = new List<string>();

        foreach (var token in Tokenize(raw))
        {
            var colon = token.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0 && TryApplyFilter(token[..colon], Unquote(token[(colon + 1)..]), ref kind, ref extension, ref inPath))
            {
                continue;
            }

            text.Add(Unquote(token));
        }

        return new SearchQuery(raw, string.Join(' ', text), new QueryFilters(kind, extension, inPath));
    }

    private static bool TryApplyFilter(string key, string value, ref ResultKind? kind, ref string? extension, ref string? inPath)
    {
        if (value.Length == 0)
        {
            return false;
        }

        switch (key.ToLower(CultureInfo.InvariantCulture))
        {
            case "kind" when TryParseKind(value, out var parsed):
                kind = parsed;
                return true;
            case "ext":
                extension = value.TrimStart('.').ToLower(CultureInfo.InvariantCulture);
                return extension.Length > 0;
            case "in":
                inPath = value;
                return true;
            default:
                return false;
        }
    }

    private static bool TryParseKind(string value, out ResultKind kind)
    {
        ResultKind? mapped = value.ToLower(CultureInfo.InvariantCulture) switch
        {
            "app" or "apps" or "application" => ResultKind.Application,
            "file" or "files" => ResultKind.File,
            "folder" or "folders" or "dir" => ResultKind.Folder,
            "setting" or "settings" => ResultKind.Setting,
            "command" or "cmd" => ResultKind.Command,
            "bookmark" or "bookmarks" => ResultKind.Bookmark,
            _ => null,
        };

        kind = mapped.GetValueOrDefault();
        return mapped is not null;
    }

    /// <summary>Splits on whitespace but keeps double-quoted segments together.</summary>
    private static List<string> Tokenize(string input)
    {
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        var inQuotes = false;

        foreach (var c in input)
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
                current.Append(c);
            }
            else if (char.IsWhiteSpace(c) && !inQuotes)
            {
                Flush();
            }
            else
            {
                current.Append(c);
            }
        }

        Flush();
        return tokens;

        void Flush()
        {
            if (current.Length > 0)
            {
                tokens.Add(current.ToString());
                current.Clear();
            }
        }
    }

    private static string Unquote(string value) => value.Trim('"');
}
