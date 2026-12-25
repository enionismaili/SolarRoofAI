using System.Data.Common;
using MySqlConnector;
using SolarRoofAI.PostgreSql.History;

namespace PostgreSqlSchemaTests;

/// <summary>
/// Creates only new, uniquely named databases on the explicitly selected MariaDB service, with the
/// schema the API's own migrations produce (tests/history-copy/source-schema.sql). The copy reads
/// them through an account that has SELECT and nothing else.
/// </summary>
public sealed class DisposableHistorySource : IAsyncLifetime
{
    private readonly string reader = "history_" + Guid.NewGuid().ToString("N")[..16];
    private readonly List<string> owned = [];
    private string admin = "";

    public async Task InitializeAsync()
    {
        var selected = Environment.GetEnvironmentVariable(HistorySource.ConnectionVariable);
        if (string.IsNullOrWhiteSpace(selected))
            throw new InvalidOperationException($"History tests require {HistorySource.ConnectionVariable} pointing to a disposable loopback MariaDB 10.2 service. No fallback or skip is allowed.");
        admin = HistorySource.ValidateDisposableConnection(selected);
        await ExecuteAsync(admin, $"CREATE USER '{reader}'@'%' IDENTIFIED BY '{reader}';");
    }

    public async Task<Database> CreateAsync()
    {
        var name = HistorySource.DatabasePrefix + Guid.NewGuid().ToString("N");
        await ExecuteAsync(admin, $"CREATE DATABASE `{name}`; GRANT SELECT ON `{name}`.* TO '{reader}'@'%';");
        owned.Add(name);

        var database = new Database(
            new MySqlConnectionStringBuilder(admin) { Database = name, AllowUserVariables = true }.ConnectionString,
            new MySqlConnectionStringBuilder(admin) { Database = name, UserID = reader, Password = reader }.ConnectionString);
        await database.ExecuteAsync(await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "history-copy", "source-schema.sql")));
        return database;
    }

    public async Task DisposeAsync()
    {
        MySqlConnection.ClearAllPools();
        if (admin == "") return;
        foreach (var name in owned) await ExecuteAsync(admin, $"DROP DATABASE `{name}`;");
        await ExecuteAsync(admin, $"DROP USER '{reader}'@'%';");
    }

    private static async Task<object?> ExecuteAsync(string connection, string sql, params (string Name, object? Value)[] values)
    {
        await using var database = new MySqlConnection(connection);
        await database.OpenAsync();
        await using var command = new MySqlCommand(sql, database);
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        if (values.Length > 0) await command.PrepareAsync(); // doubles as bytes, not as text
        return await command.ExecuteScalarAsync();
    }

    public sealed class Database(string owner, string reader)
    {
        public HistorySource Source { get; } = new(reader);

        public Task<object?> ExecuteAsync(string sql, params (string Name, object? Value)[] values) =>
            DisposableHistorySource.ExecuteAsync(owner, sql, values);

        public Task InsertAsync(string table, params (string Name, object? Value)[] values) => ExecuteAsync(
            $"INSERT INTO `{table}` ({string.Join(", ", values.Select(v => $"`{v.Name}`"))}) VALUES ({string.Join(", ", values.Select(v => "@" + v.Name))});",
            values);

        /// <summary>A finished analysis with nothing else, unless values say otherwise.</summary>
        public Task AnalysisAsync(Guid id, params (string Name, object? Value)[] values) => InsertAsync("Analyses",
            new (string Name, object? Value)[]
                {
                    ("Id", id.ToString()), ("Latitude", 42.6629), ("Longitude", 21.1655),
                    ("CreatedAtUtc", new DateTime(2026, 1, 8, 12, 0, 0)), ("Status", "Completed")
                }
                .Where(d => values.All(v => v.Name != d.Name)).Concat(values).ToArray());

        public async Task<string> ChecksumAsync()
        {
            await using var database = new MySqlConnection(owner);
            await database.OpenAsync();
            await using var command = new MySqlCommand(
                "CHECKSUM TABLE Analyses, RoofSegments, SolarSummaries, AnalysisBuildingFootprints, RoofModels, BuildingFootprints;", database);
            await using DbDataReader rows = await command.ExecuteReaderAsync();
            var sums = "";
            while (await rows.ReadAsync()) sums += $"{rows.GetValue(0)}={rows.GetValue(1)};";
            return sums;
        }
    }
}
