// SQL text in this file is composed only from constants and fixed fragments; every caller-supplied value is bound as a parameter.
#pragma warning disable CA2100

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Data.Sqlite;
using Spotlight.Core.Abstractions;
using Spotlight.Core.Models;

namespace Spotlight.Indexing.Storage;

/// <summary>
/// SQLite-backed name index (FTS5 trigram) plus the usage table. One short-lived pooled connection per operation;
/// WAL mode lets searches run while the crawler writes.
/// </summary>
public sealed class SqliteIndexStore(string databasePath) : IFileIndex, IIndexWriter
{
    // '^' is the LIKE escape character because '\' is the Windows path separator.
    private const string LikeEscape = "^";

    private const string UpsertSql = """
        INSERT INTO entries (path, name, ext, is_dir, size, modified)
        VALUES ($path, $name, $ext, $isDir, $size, $modified)
        ON CONFLICT(path) DO UPDATE SET
            name = excluded.name,
            ext = excluded.ext,
            is_dir = excluded.is_dir,
            size = excluded.size,
            modified = excluded.modified
        WHERE entries.modified <> excluded.modified
           OR entries.size <> excluded.size
           OR entries.name <> excluded.name;
        """;

    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = databasePath,
        Mode = SqliteOpenMode.ReadWriteCreate,
    }.ToString();

    /// <summary>Creates the database and schema, rebuilding derived tables if the schema version changed.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(databasePath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, "PRAGMA journal_mode = WAL;", cancellationToken).ConfigureAwait(false);

        var current = Convert.ToInt32(
            await ScalarAsync(connection, "PRAGMA user_version;", cancellationToken).ConfigureAwait(false),
            CultureInfo.InvariantCulture);

        if (current != 0 && current != IndexSchema.Version)
        {
            await ExecuteAsync(connection, IndexSchema.DropDerived, cancellationToken).ConfigureAwait(false);
        }

        await ExecuteAsync(connection, IndexSchema.Create, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(
            connection,
            string.Create(CultureInfo.InvariantCulture, $"PRAGMA user_version = {IndexSchema.Version};"),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<long> CountAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        var count = await ScalarAsync(connection, "SELECT COUNT(*) FROM entries;", cancellationToken).ConfigureAwait(false);
        return Convert.ToInt64(count, CultureInfo.InvariantCulture);
    }

    public async Task UpsertAsync(IReadOnlyCollection<IndexedEntry> entries, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0)
        {
            return;
        }

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = connection.BeginTransaction();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = UpsertSql;

        var path = command.Parameters.Add("$path", SqliteType.Text);
        var name = command.Parameters.Add("$name", SqliteType.Text);
        var ext = command.Parameters.Add("$ext", SqliteType.Text);
        var isDir = command.Parameters.Add("$isDir", SqliteType.Integer);
        var size = command.Parameters.Add("$size", SqliteType.Integer);
        var modified = command.Parameters.Add("$modified", SqliteType.Integer);

        foreach (var entry in entries)
        {
            path.Value = entry.Path;
            name.Value = entry.Name;
            ext.Value = entry.Extension;
            isDir.Value = entry.IsDirectory ? 1 : 0;
            size.Value = entry.Size;
            modified.Value = entry.Modified.ToUnixTimeMilliseconds();
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RemoveAsync(string path, bool recursive, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Parameters.AddWithValue("$path", path);

        if (recursive)
        {
            command.CommandText = $"DELETE FROM entries WHERE path = $path OR path LIKE $prefix ESCAPE '{LikeEscape}';";
            command.Parameters.AddWithValue("$prefix", DirectoryPrefixPattern(path));
        }
        else
        {
            command.CommandText = "DELETE FROM entries WHERE path = $path;";
        }

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async IAsyncEnumerable<IndexedEntry> SearchNamesAsync(
        string text,
        QueryFilters filters,
        int limit,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(filters);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        text = text.Trim();
        var conditions = new List<string>();
        var parameters = new List<(string Name, object Value)>();
        var sql = new StringBuilder("SELECT e.path, e.name, e.ext, e.is_dir, e.size, e.modified FROM ");

        if (text.Length >= 3)
        {
            // Trigram FTS: a quoted phrase is a case-insensitive substring match.
            sql.Append("entries_fts JOIN entries e ON e.id = entries_fts.rowid");
            conditions.Add("entries_fts MATCH $match");
            parameters.Add(("$match", "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""));
        }
        else
        {
            sql.Append("entries e");
            if (text.Length > 0)
            {
                conditions.Add($"e.name LIKE $like ESCAPE '{LikeEscape}'");
                parameters.Add(("$like", EscapeLike(text) + "%"));
            }
        }

        switch (filters.Kind)
        {
            case ResultKind.File:
                conditions.Add("e.is_dir = 0");
                break;
            case ResultKind.Folder:
                conditions.Add("e.is_dir = 1");
                break;
        }

        if (filters.Extension is { Length: > 0 } extension)
        {
            conditions.Add("e.ext = $ext");
            parameters.Add(("$ext", extension));
        }

        if (filters.InPath is { Length: > 0 } inPath)
        {
            conditions.Add($"e.path LIKE $in ESCAPE '{LikeEscape}'");
            parameters.Add(("$in", DirectoryPrefixPattern(inPath)));
        }

        if (conditions.Count > 0)
        {
            sql.Append(" WHERE ").Append(string.Join(" AND ", conditions));
        }

        sql.Append(" ORDER BY length(e.name), e.name LIMIT $limit;");
        parameters.Add(("$limit", limit));

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = sql.ToString();
        foreach (var (parameterName, value) in parameters)
        {
            command.Parameters.AddWithValue(parameterName, value);
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            yield return new IndexedEntry(
                Path: reader.GetString(0),
                Name: reader.GetString(1),
                Extension: reader.GetString(2),
                IsDirectory: reader.GetInt64(3) != 0,
                Size: reader.GetInt64(4),
                Modified: DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(5)));
        }
    }

    public async Task<IReadOnlyDictionary<string, UsageRecord>> LoadUsageAsync(CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, UsageRecord>(StringComparer.Ordinal);

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT result_id, use_count, last_used FROM usage;";

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result[reader.GetString(0)] = new UsageRecord(
                reader.GetInt32(1),
                DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(2)));
        }

        return result;
    }

    public async Task RecordUsageAsync(string resultId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(resultId);

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO usage (result_id, use_count, last_used) VALUES ($id, 1, $now)
            ON CONFLICT(result_id) DO UPDATE SET use_count = use_count + 1, last_used = excluded.last_used;
            """;
        command.Parameters.AddWithValue("$id", resultId);
        command.Parameters.AddWithValue("$now", now.ToUnixTimeMilliseconds());
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static string EscapeLike(string value) =>
        value
            .Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
            .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
            .Replace("_", LikeEscape + "_", StringComparison.Ordinal);

    /// <summary>LIKE pattern matching everything beneath <paramref name="directory"/>.</summary>
    internal static string DirectoryPrefixPattern(string directory) =>
        EscapeLike(directory.TrimEnd('\\', '/')) + "\\%";

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await ExecuteAsync(connection, "PRAGMA synchronous = NORMAL; PRAGMA temp_store = MEMORY;", cancellationToken)
                .ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<object?> ScalarAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Persisted launch statistics for one result.</summary>
public readonly record struct UsageRecord(int Count, DateTimeOffset LastUsed);
