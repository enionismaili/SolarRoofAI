using Npgsql;
using SolarRoofAI.PostgreSql.Footprints;
using static PostgreSqlSchemaTests.FootprintTiles;

namespace PostgreSqlSchemaTests;

[Trait("Category", "PostgreSql")]
public sealed class FootprintImportTests(DisposablePostgreSql postgres) : IClassFixture<DisposablePostgreSql>, IAsyncLifetime
{
    private readonly NpgsqlDataSource database = postgres.CreateDataSource();

    // The importer commits, so tests cannot roll back. This database belongs to the class alone.
    public Task InitializeAsync() => ExecuteAsync("""TRUNCATE "BuildingFootprints";""");
    public async Task DisposeAsync() => await database.DisposeAsync();

    [Fact]
    public async Task A_dropped_connection_leaves_nothing_and_the_next_run_completes_the_tile()
    {
        var tiles = new FootprintTiles { DropAfterBytes = 20_000 }.Add(Buildings(0, 5000));

        await Assert.ThrowsAsync<IOException>(() => tiles.ImportAsync(database));
        Assert.Equal(0, await CountAsync());

        tiles.DropAfterBytes = null;
        Assert.Equal(5000, Assert.Single(await tiles.ImportAsync(database)).Inserted);

        var again = Assert.Single(await tiles.ImportAsync(database));
        Assert.Equal((0, 5000), (again.Inserted, again.AlreadyStored));
        Assert.Equal(5000, await CountAsync());
    }

    [Fact]
    public async Task A_file_cut_short_on_the_server_is_not_taken_for_a_whole_tile()
    {
        var file = Gzip(Buildings(0, 5000));

        var result = Assert.Single(await new FootprintTiles().AddFile(file[..20_000]).ImportAsync(database));

        Assert.Equal(TileStatus.Incomplete, result.Status);
        Assert.True(result.Lines > 100);
        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task Finished_tiles_survive_a_failure_in_a_later_one()
    {
        var tiles = new FootprintTiles { DropAfterBytes = 20_000 }
            .Add(Buildings(0, 3))
            .Add(Buildings(0, 5000), region: "Albania");

        await Assert.ThrowsAsync<IOException>(() => tiles.ImportAsync(database));

        Assert.Equal(3, await CountAsync());
    }

    [Fact]
    public async Task A_building_is_stored_once_across_repeats_and_neighbouring_regions()
    {
        // Border tiles appear under both countries, with the same quadkey.
        var results = await new FootprintTiles()
            .Add([Building(0), Building(1), Building(1), Building(1)])
            .Add([Building(1), Building(2)], region: "Albania")
            .ImportAsync(database);

        Assert.Equal((2, 2, 0), (results[0].Inserted, results[0].Repeated, results[0].AlreadyStored));
        Assert.Equal((1, 0, 1), (results[1].Inserted, results[1].Repeated, results[1].AlreadyStored));
        Assert.Equal(3, await CountAsync());
    }

    [Fact]
    public async Task Simultaneous_imports_do_not_duplicate_buildings()
    {
        await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => new FootprintTiles().Add(Buildings(0, 500)).ImportAsync(database)));

        Assert.Equal(500, await CountAsync());
    }

    [Fact]
    public async Task A_tile_from_another_dataset_version_is_left_alone()
    {
        await new FootprintTiles().Add(Buildings(0, 3)).ImportAsync(database);
        var newer = new FootprintTiles().Add(Buildings(0, 6), version: "2026-11-20");

        var result = Assert.Single(await newer.ImportAsync(database));

        Assert.Equal((TileStatus.OtherVersionPresent, 0), (result.Status, result.Inserted));
        Assert.Empty(newer.Downloaded);
        Assert.Equal(3, await CountAsync());
    }

    [Fact]
    public async Task A_few_bad_lines_are_counted_and_the_rest_imported()
    {
        const string bowTie = "[[[20.79,42.75],[20.7901,42.7501],[20.7901,42.75],[20.79,42.7502],[20.79,42.75]]]";
        var lines = Buildings(0, 198).Append(Feature("[20.79,42.75]", "Point")).Append(Feature(bowTie));

        var result = Assert.Single(await new FootprintTiles().Add(lines).ImportAsync(database));

        Assert.Equal((TileStatus.Imported, 200, 198), (result.Status, result.Lines, result.Inserted));
        Assert.Equal(new Dictionary<Rejection, int>
        {
            [Rejection.UnsupportedType] = 1, [Rejection.InvalidGeometry] = 1
        }, result.Rejected);
    }

    [Fact]
    public async Task A_tile_with_swapped_axes_is_refused_whole()
    {
        // One good line must not be enough to let the file through.
        var swapped = Enumerable.Range(0, 50).Select(i =>
            Feature($"[[[42.75,20.{100 + i}],[42.75,20.{101 + i}],[42.751,20.{101 + i}],[42.75,20.{100 + i}]]]"));

        var result = Assert.Single(await new FootprintTiles().Add(swapped.Append(Building(0))).ImportAsync(database));

        Assert.Equal((TileStatus.Refused, 51, 0), (result.Status, result.Lines, result.Inserted));
        Assert.Equal(50, result.Rejected[Rejection.OutsideTile]);
        Assert.Equal(0, await CountAsync());
    }

    [Theory]
    [InlineData("not-a-key", 3)]
    [InlineData(QuadKey, 0)]
    public async Task An_unknown_quadkey_or_an_empty_file_is_refused(string quadKey, int buildings)
    {
        var result = Assert.Single(
            await new FootprintTiles().Add(Buildings(0, buildings), quadKey: quadKey).ImportAsync(database));

        Assert.Equal(TileStatus.Refused, result.Status);
        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task Lookups_use_the_spatial_index()
    {
        await new FootprintTiles().Add(Buildings(0, 20_000)).ImportAsync(database);

        await using var explain = database.CreateCommand("EXPLAIN " + PostgreSqlFootprintProvider.CandidatesSql);
        foreach (var bound in new[] { 20.7873, 42.7465, 20.7879, 42.7471 })
            explain.Parameters.Add(new NpgsqlParameter<double> { TypedValue = bound });

        var plan = new List<string>();
        await using var reader = await explain.ExecuteReaderAsync();
        while (await reader.ReadAsync()) plan.Add(reader.GetString(0));

        Assert.Contains(plan, line => line.Contains("IX_BuildingFootprints_Geometry", StringComparison.Ordinal));
    }

    /// <summary>
    /// The one intended difference from MySQL, whose query skips a building when the point is
    /// more than 0.005 degrees (about 400 m) east of its western edge.
    /// </summary>
    [Fact]
    public async Task A_building_wider_than_400_m_is_found_along_its_whole_length()
    {
        const string hall = "[[[20.79,42.75],[20.80,42.75],[20.80,42.7505],[20.79,42.7505],[20.79,42.75]]]";
        await new FootprintTiles().Add([Feature(hall)]).ImportAsync(database);

        var found = await new PostgreSqlFootprintProvider(database).GetFootprintAsync(42.7502, 20.7995, default);

        Assert.Equal("point-contained", found?.SelectionMethod);
    }

    private async Task<long> CountAsync()
    {
        await using var command = database.CreateCommand("""SELECT count(*) FROM "BuildingFootprints";""");
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var command = database.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }
}
