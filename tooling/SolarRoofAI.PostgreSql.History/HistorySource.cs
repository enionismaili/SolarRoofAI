using System.Runtime.CompilerServices;
using MySqlConnector;

namespace SolarRoofAI.PostgreSql.History;

/// <summary>
/// Reads the MySQL/MariaDB side. Only SELECTs, on a read-only session, so an account with
/// SELECT alone is enough.
/// </summary>
public sealed class HistorySource
{
    public const string ConnectionVariable = "SOLARROOF_SOURCE_TEST_CONNECTION";
    public const string DatabasePrefix = "solarroof_source_test_";

    // Known, and deliberately not copied: the reference dataset is imported again, and the
    // PostgreSQL schema keeps its own migration history.
    private static readonly string[] NotCopied = ["BuildingFootprints", "__EFMigrationsHistory"];

    private readonly string connection;

    public HistorySource(string connection) =>
        this.connection = new MySqlConnectionStringBuilder(ValidateDisposableConnection(connection))
        {
            // Hand over what is stored, so that a bad value is counted instead of thrown or changed.
            GuidFormat = MySqlGuidFormat.None,
            AllowZeroDateTime = true,
            TreatTinyAsBoolean = false,
            CharacterSet = "utf8mb4",
            Pooling = false
        }.ConnectionString;

    /// <summary>The same safeguard as for the PostgreSQL side: only a disposable local copy.</summary>
    public static string ValidateDisposableConnection(string connection)
    {
        MySqlConnectionStringBuilder parsed;
        try { parsed = new MySqlConnectionStringBuilder(connection); }
        catch (ArgumentException)
        {
            throw new ArgumentException($"{ConnectionVariable} must be a valid dedicated MySQL/MariaDB test connection.");
        }

        if (parsed.Server is not ("127.0.0.1" or "localhost" or "::1") ||
            parsed.ConnectionProtocol != MySqlConnectionProtocol.Tcp ||
            !parsed.Database.StartsWith(DatabasePrefix, StringComparison.Ordinal) ||
            parsed.Database.Length <= DatabasePrefix.Length || parsed.Database.Length > 64 ||
            parsed.Database.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
        {
            throw new ArgumentException(
                $"{ConnectionVariable} must explicitly select a loopback disposable database named {DatabasePrefix}<suffix>.");
        }

        return parsed.ConnectionString;
    }

    /// <summary>Compares the source's tables and columns with what the copy expects.</summary>
    internal async Task CheckSchemaAsync(HistoryReport report, CancellationToken ct)
    {
        await using var database = await OpenAsync(ct);
        await using var command = new MySqlCommand("""
            SELECT t.TABLE_NAME, c.COLUMN_NAME, LOWER(c.DATA_TYPE)
            FROM information_schema.TABLES t
            JOIN information_schema.COLUMNS c USING (TABLE_SCHEMA, TABLE_NAME)
            WHERE t.TABLE_SCHEMA = DATABASE() AND t.TABLE_TYPE = 'BASE TABLE';
            """, database);

        var found = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct))
            {
                if (!found.TryGetValue(reader.GetString(0), out var columns))
                    found[reader.GetString(0)] = columns = new(StringComparer.OrdinalIgnoreCase);
                columns[reader.GetString(1)] = reader.GetString(2);
            }

        foreach (var table in HistoryTable.All)
        {
            if (!found.Remove(table.Name, out var columns))
            {
                report.Add(table.Name, "", ProblemKind.MissingTable);
                continue;
            }

            foreach (var column in table.Columns)
                if (!columns.Remove(column.Name, out var type))
                    report.Add(table.Name, column.Name, ProblemKind.MissingColumn);
                else if (!column.SourceTypes.Contains(type))
                    report.Add(table.Name, column.Name, ProblemKind.UnexpectedType);

            // The target has no place for these, so copying would lose them without a word.
            foreach (var extra in columns.Keys)
                report.Add(table.Name, extra, ProblemKind.UnknownColumn);
        }

        report.TablesNotCopied.AddRange(found.Keys.Except(NotCopied, StringComparer.OrdinalIgnoreCase).Order());
    }

    /// <summary>All rows by Id, one at a time. Each value is as stored, with DBNull for NULL.</summary>
    internal async IAsyncEnumerable<object[]> ReadAsync(
        HistoryTable table, [EnumeratorCancellation] CancellationToken ct)
    {
        await using var database = await OpenAsync(ct);
        var columns = string.Join(", ", table.Columns.Select(c => $"`{c.Name}`"));
        await using var command = new MySqlCommand($"SELECT {columns} FROM `{table.Name}` ORDER BY `Id`;", database)
        {
            CommandTimeout = 0
        };

        // Prepared, so doubles arrive as their eight bytes and not as decimal text.
        await command.PrepareAsync(ct);
        await using var reader = await command.ExecuteReaderAsync(ct);

        while (await reader.ReadAsync(ct))
        {
            var values = new object[table.Columns.Count];
            reader.GetValues(values);
            yield return values;
        }
    }

    private async Task<MySqlConnection> OpenAsync(CancellationToken ct)
    {
        var database = new MySqlConnection(connection);
        try
        {
            await database.OpenAsync(ct);
            await using var readOnly = new MySqlCommand("SET SESSION TRANSACTION READ ONLY;", database);
            await readOnly.ExecuteNonQueryAsync(ct);
            return database;
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }
}
