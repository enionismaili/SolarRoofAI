using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Persistence;

namespace SolarRoofAI.Tests;

/// SQLite in-memory: relational (transaksione, ExecuteUpdate/ExecuteDelete punojne),
/// ndryshe prej EF InMemory provider-it qe s'i mbulon.
public sealed class TestDb : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<SolarRoofDbContext> _options;

    public SolarRoofDbContext Db { get; }

    public TestDb()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _options = new DbContextOptionsBuilder<SolarRoofDbContext>()
            .UseSqlite(_connection)
            .Options;

        Db = new SolarRoofDbContext(_options);
        Db.Database.EnsureCreated();
    }

    /// Context i ri mbi te njejten lidhje — per me lexu gjendjen reale te DB-se,
    /// pa e marr prej change tracker-it.
    public SolarRoofDbContext NewContext() => new(_options);

    public void Dispose()
    {
        Db.Dispose();
        _connection.Dispose();
    }
}
