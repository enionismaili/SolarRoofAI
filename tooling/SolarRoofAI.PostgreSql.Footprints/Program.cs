using System.Diagnostics;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SolarRoofAI.PostgreSql.Footprints;
using SolarRoofAI.PostgreSql.Schema;

// Works only against a disposable loopback database: ValidateDisposableConnection rejects anything else.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var configured = Environment.GetEnvironmentVariable(PostgreSqlDbContextFactory.ConnectionVariable);
var command = args.FirstOrDefault();

if (string.IsNullOrWhiteSpace(configured) || command is not ("import" or "benchmark"))
{
    Console.Error.WriteLine($"""
        Set {PostgreSqlDbContextFactory.ConnectionVariable} to a disposable loopback database, then run:
          import [dataset-links URL]   migrate the database and import the Kosovo tiles
          benchmark [lookups]          measure sizes and lookups on what was imported
        """);
    return 2;
}

var connection = PostgreSqlDbContextFactory.ValidateDisposableConnection(configured);

if (command == "import")
{
    // Before the data source opens: it reads the geometry type once, and PostGIS arrives with the migration.
    await using var context = new PostgreSqlDbContext(PostgreSqlDbContextFactory.CreateOptions(connection));
    await context.Database.MigrateAsync();
}

var builder = new NpgsqlDataSourceBuilder(connection);
builder.UseNetTopologySuite();
await using var database = builder.Build();

return command == "import" ? await ImportAsync() : await BenchmarkAsync();

async Task<int> ImportAsync()
{
    var defaults = new FootprintImportOptions();
    var options = new FootprintImportOptions { DatasetLinksUrl = args.ElementAtOrDefault(1) ?? defaults.DatasetLinksUrl };
    using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };

    var clock = Stopwatch.StartNew();
    var tiles = await new PostgreSqlFootprintImporter(database, http, options).ImportAsync(t =>
        Console.WriteLine($"{t.Region} {t.QuadKey} {t.DatasetVersion ?? "(no version)"}: {t.Status}, {t.Lines} lines, " +
            $"{t.Inserted} inserted, {t.AlreadyStored} already stored, {t.Repeated} repeated, {t.Repaired} repaired, " +
            $"rejected: {(t.Rejected.Count == 0 ? "none" : string.Join(", ", t.Rejected.Select(r => $"{r.Key} {r.Value}")))}"));

    Console.WriteLine($"{tiles.Count} tiles, {tiles.Sum(t => t.Inserted)} inserted in {clock.Elapsed.TotalSeconds:F1} s.");
    return tiles.Count > 0 && tiles.All(t => t.Status == TileStatus.Imported) ? 0 : 1;
}

async Task<int> BenchmarkAsync()
{
    var lookups = args.Length > 1 ? int.Parse(args[1]) : 2000;

    await PrintAsync("""
        SELECT 'rows', count(*)::text FROM "BuildingFootprints"
        UNION ALL SELECT 'table and TOAST', pg_size_pretty(pg_table_size('"BuildingFootprints"'))
        UNION ALL SELECT 'GeoJson text', pg_size_pretty(sum(pg_column_size("GeoJson"))) FROM "BuildingFootprints"
        UNION ALL SELECT 'Geometry', pg_size_pretty(sum(pg_column_size("Geometry"))) FROM "BuildingFootprints"
        UNION ALL SELECT i.relname, pg_size_pretty(pg_relation_size(i.oid))
            FROM pg_index x JOIN pg_class i ON i.oid = x.indexrelid WHERE x.indrelid = '"BuildingFootprints"'::regclass;
        """);

    var points = new List<(double Lon, double Lat)>();
    await using (var sample = database.CreateCommand("""
        SELECT ST_X(p), ST_Y(p) FROM (
            SELECT ST_PointOnSurface("Geometry") AS p FROM "BuildingFootprints" ORDER BY random() LIMIT $1) s;
        """))
    {
        sample.Parameters.Add(new NpgsqlParameter<int> { TypedValue = lookups });
        await using var reader = await sample.ExecuteReaderAsync();
        while (await reader.ReadAsync()) points.Add((reader.GetDouble(0), reader.GetDouble(1)));
    }

    if (points.Count == 0)
    {
        Console.Error.WriteLine("Nothing imported yet.");
        return 1;
    }

    var provider = new PostgreSqlFootprintProvider(database);
    await provider.GetFootprintAsync(points[0].Lat, points[0].Lon, default); // connection and plan warm-up

    // Half on a building, half about 20 m north of one, where the nearest building must be found.
    var times = new List<double>();
    var found = 0;
    foreach (var ((lon, lat), i) in points.Select((p, i) => (p, i)))
    {
        var start = Stopwatch.GetTimestamp();
        var match = await provider.GetFootprintAsync(i % 2 == 0 ? lat : lat + 20 / 110540.0, lon, default);
        times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        if (match is not null) found++;
    }

    times.Sort();
    Console.WriteLine($"{times.Count} lookups, {found} matched: median {times[times.Count / 2]:F2} ms, " +
        $"p95 {times[(int)(times.Count * 0.95)]:F2} ms, max {times[^1]:F2} ms");

    await using var explain = database.CreateCommand("EXPLAIN (ANALYZE, BUFFERS) " + PostgreSqlFootprintProvider.CandidatesSql);
    var (x, y) = points[0];
    foreach (var bound in new[] { x - 0.0003, y - 0.0003, x + 0.0003, y + 0.0003 })
        explain.Parameters.Add(new NpgsqlParameter<double> { TypedValue = bound });
    await using var plan = await explain.ExecuteReaderAsync();
    while (await plan.ReadAsync()) Console.WriteLine(plan.GetString(0));
    return 0;
}

async Task PrintAsync(string sql)
{
    await using var query = database.CreateCommand(sql);
    query.CommandTimeout = 0;
    await using var reader = await query.ExecuteReaderAsync();
    while (await reader.ReadAsync()) Console.WriteLine($"{reader.GetString(0)}: {reader.GetString(1)}");
}
