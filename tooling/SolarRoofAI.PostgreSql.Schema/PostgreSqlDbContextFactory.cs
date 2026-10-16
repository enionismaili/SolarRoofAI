using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Npgsql;

namespace SolarRoofAI.PostgreSql.Schema;

/// <summary>Isolated design-time entry point. Never loads API configuration or user secrets.</summary>
public sealed class PostgreSqlDbContextFactory : IDesignTimeDbContextFactory<PostgreSqlDbContext>
{
    public const string ConnectionVariable = "SOLARROOF_PG_TEST_CONNECTION";
    public const string DatabasePrefix = "solarroof_pg_test_";
    // Port 1 is deliberately unusable: model inspection needs no database connection.
    public const string InspectionConnection =
        "Host=127.0.0.1;Port=1;Database=solarroof_pg_test_inspection;Username=inspection;Timeout=1";

    public PostgreSqlDbContext CreateDbContext(string[] args)
    {
        var configured = Environment.GetEnvironmentVariable(ConnectionVariable);
        var connection = string.IsNullOrWhiteSpace(configured)
            ? InspectionConnection
            : ValidateDisposableConnection(configured);
        return new PostgreSqlDbContext(CreateOptions(connection));
    }

    public static DbContextOptions<PostgreSqlDbContext> CreateOptions(string connection)
        => new DbContextOptionsBuilder<PostgreSqlDbContext>()
            .UseNpgsql(ValidateDisposableConnection(connection),
                provider => provider.SetPostgresVersion(17, 0).UseNetTopologySuite())
            .Options;

    public static string ValidateDisposableConnection(string connection)
    {
        NpgsqlConnectionStringBuilder parsed;
        try { parsed = new NpgsqlConnectionStringBuilder(connection); }
        catch (ArgumentException)
        {
            throw new ArgumentException($"{ConnectionVariable} must be a valid dedicated PostgreSQL test connection.");
        }

        if (parsed.Host is not ("127.0.0.1" or "localhost" or "::1") ||
            parsed.Database is not { } database ||
            !database.StartsWith(DatabasePrefix, StringComparison.Ordinal) ||
            database.Length <= DatabasePrefix.Length || database.Length > 63 ||
            database.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
        {
            throw new ArgumentException(
                $"{ConnectionVariable} must explicitly select a loopback disposable database named {DatabasePrefix}<suffix>.");
        }

        return parsed.ConnectionString;
    }
}
