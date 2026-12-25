using Microsoft.EntityFrameworkCore;
using Npgsql;
using SolarRoofAI.PostgreSql.Schema;

namespace PostgreSqlSchemaTests;

/// <summary>Creates only new, uniquely named databases on the explicitly selected CI service.</summary>
public sealed class DisposablePostgreSql : IAsyncLifetime
{
    private readonly List<string> ownedDatabases = [];
    private string adminConnection = "";
    public string Connection { get; private set; } = "";

    public async Task InitializeAsync()
    {
        var selected = Environment.GetEnvironmentVariable(PostgreSqlDbContextFactory.ConnectionVariable);
        if (string.IsNullOrWhiteSpace(selected))
            throw new InvalidOperationException("Real PostgreSQL tests require SOLARROOF_PG_TEST_CONNECTION pointing to a disposable loopback PostgreSQL 17/PostGIS 3.5 service. No fallback or skip is allowed.");
        adminConnection = PostgreSqlDbContextFactory.ValidateDisposableConnection(selected);
        await using (var connection = new NpgsqlConnection(adminConnection))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT current_setting('server_version_num')::integer / 10000", connection);
            Assert.Equal(17, (int)(await command.ExecuteScalarAsync())!);
        }
        try { Connection = await CreateMigratedDatabase(); }
        catch { await DisposeAsync(); throw; }
    }

    public PostgreSqlDbContext CreateContext(string? connection = null)
        => new(PostgreSqlDbContextFactory.CreateOptions(connection ?? Connection));

    public NpgsqlDataSource CreateDataSource()
    {
        var builder = new NpgsqlDataSourceBuilder(Connection);
        builder.UseNetTopologySuite();
        return builder.Build();
    }

    public async Task<string> CreateMigratedDatabase()
    {
        var name = PostgreSqlDbContextFactory.DatabasePrefix + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(adminConnection);
        await admin.OpenAsync();
        // Identifiers are generated here, never derived from a caller or dataset.
        await using (var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\" TEMPLATE template0", admin))
            await command.ExecuteNonQueryAsync();
        ownedDatabases.Add(name);
        var target = new NpgsqlConnectionStringBuilder(adminConnection) { Database = name }.ConnectionString;
        await using var db = CreateContext(target);
        await db.Database.MigrateAsync();
        var version = await db.Database.SqlQueryRaw<string>("SELECT postgis_lib_version() AS \"Value\"").SingleAsync();
        Assert.StartsWith("3.5.", version);
        return target;
    }

    public async Task DisposeAsync()
    {
        if (ownedDatabases.Count == 0) return;
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(adminConnection);
        await admin.OpenAsync();
        foreach (var name in ownedDatabases)
        {
            await using var command = new NpgsqlCommand($"DROP DATABASE \"{name}\" WITH (FORCE)", admin);
            await command.ExecuteNonQueryAsync();
        }
        ownedDatabases.Clear();
    }
}
