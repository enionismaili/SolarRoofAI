using System.Globalization;
using System.Text.Json;
using Npgsql;
using SolarRoofAI.PostgreSql.Footprints;

namespace PostgreSqlSchemaTests;

/// <summary>
/// The answers in tests/footprint-parity come from the current MySQL code. PostGIS has to give the same ones.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class FootprintParityTests(DisposablePostgreSql postgres) : IClassFixture<DisposablePostgreSql>
{
    private static string PathOf(string file) => Path.Combine(AppContext.BaseDirectory, "footprint-parity", file);

    [Fact]
    public async Task PostGIS_import_and_lookup_select_the_same_buildings_as_MySQL()
    {
        await using var database = postgres.CreateDataSource();
        var lines = await File.ReadAllLinesAsync(PathOf("buildings.geojsonl"));

        var tiles = new FootprintTiles().Add(lines);
        var tile = Assert.Single(await tiles.ImportAsync(database));
        Assert.Equal((TileStatus.Imported, 136, 2, 1), (tile.Status, tile.Inserted, tile.Repeated, tile.Repaired));
        Assert.Empty(tile.Rejected);

        // The repaired building is recognised again too.
        var again = Assert.Single(await tiles.ImportAsync(database));
        Assert.Equal((0, 136), (again.Inserted, again.AlreadyStored));

        var buildings = lines.Select(l => JsonDocument.Parse(l).RootElement.GetProperty("geometry").GetRawText()).ToList();
        var provider = new PostgreSqlFootprintProvider(database);

        foreach (var expected in File.ReadLines(PathOf("selections.csv")).Skip(1))
        {
            var c = expected.Split(',');
            double lat = double.Parse(c[0], CultureInfo.InvariantCulture), lon = double.Parse(c[1], CultureInfo.InvariantCulture);

            var found = await provider.GetFootprintAsync(lat, lon, default);

            Assert.Equal(expected, found is null
                ? $"{c[0]},{c[1]},none,,,"
                : FormattableString.Invariant($"{c[0]},{c[1]},{found.SelectionMethod},{found.MatchDistanceM:R},{found.FootprintAreaM2:R},{buildings.IndexOf(found.GeoJson) + 1}"));

            if (found is not null)
                Assert.Equal(("microsoft-building-footprints", "2026-02-03"), (found.Source, found.DatasetVersion));
        }

        // The stored geometry is the stored text, to the last digit, except for the repaired one.
        Assert.Equal(135L, await ScalarAsync(database, """
            SELECT count(*) FROM "BuildingFootprints" WHERE ST_OrderingEquals("Geometry", ST_GeomFromGeoJSON("GeoJson"));
            """));

        // The planar formula stays within 1% of the area on the ellipsoid.
        Assert.Equal(136L, await ScalarAsync(database, """
            SELECT count(*) FROM "BuildingFootprints"
            WHERE abs("FootprintAreaM2" / ST_Area("Geometry"::geography) - 1) < 0.01;
            """));
    }

    private static async Task<long> ScalarAsync(NpgsqlDataSource database, string sql)
    {
        await using var command = database.CreateCommand(sql);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
