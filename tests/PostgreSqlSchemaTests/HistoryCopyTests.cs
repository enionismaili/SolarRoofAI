using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Services.Storage;
using SolarRoofAI.PostgreSql.History;

namespace PostgreSqlSchemaTests;

[Trait("Category", "History")]
public sealed class HistoryCopyTests(DisposablePostgreSql postgres, DisposableHistorySource mariaDb)
    : IClassFixture<DisposablePostgreSql>, IClassFixture<DisposableHistorySource>, IAsyncLifetime
{
    private readonly NpgsqlDataSource target = NpgsqlDataSource.Create(postgres.Connection);
    private DisposableHistorySource.Database source = null!;

    // The copy commits, so tests cannot roll back. This database belongs to the class alone.
    public async Task InitializeAsync()
    {
        await TargetAsync("""TRUNCATE "Analyses", "BuildingFootprints" CASCADE;""");
        source = await mariaDb.CreateAsync();
    }

    public async Task DisposeAsync() => await target.DisposeAsync();

    [Fact]
    public async Task Every_value_arrives_unchanged_and_the_source_stays_as_it_was()
    {
        const string text = "Çati 'A' \"q\" \\ – 屋頂 🏠\r\n\ttrailing  ";
        // 64 characters, as many as the column takes, in 128 UTF-16 units.
        var houses = string.Concat(Enumerable.Repeat("🏠", 64));
        const string json = "{ \"type\" : \"Polygon\",  \"coordinates\": [[[21.10,42],[21.001,42],[21.001,42.001],[21.10,42]]] }";
        var utc = new DateTime(2026, 3, 29, 1, 59, 59, DateTimeKind.Utc).AddMicroseconds(123456);
        var allBytes = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        Guid full = Id(0xA1), empty = Id(2);

        // The last hour before summer time, the smallest double and an upper-case Id.
        await source.InsertAsync("Analyses", ("Id", full.ToString().ToUpperInvariant()), ("Revision", Id(0xA2).ToString()),
            ("Latitude", 0.1 + 0.2), ("Longitude", -1d / 3), ("CreatedAtUtc", utc), ("Status", "NeedsReview"),
            ("FailureReason", text), ("FailureCode", houses), ("FailureRetryable", true),
            ("WarningCodesJson", "[ ]"), ("StartedAtUtc", utc.AddSeconds(1)), ("CompletedAtUtc", utc.AddSeconds(2)),
            ("FailedAtUtc", utc.AddSeconds(3)), ("AssumptionsJson", json), ("WarningsJson", ""),
            ("ImageryObjectKey", "analyses/x/imagery.png"), ("ImageryBytes", allBytes), ("ImageryContentType", "image/png"),
            ("ImagerySource", "mapbox"), ("ImageryAttribution", "© Mapbox"), ("ImageryCapturedAtUtc", utc.AddDays(-1)));
        await source.AnalysisAsync(empty, ("FailureRetryable", false), ("ImageryBytes", Array.Empty<byte>()));
        await source.InsertAsync("RoofSegments", ("Id", Id(11).ToString()), ("AnalysisId", full.ToString()),
            ("GeoJson", json), ("AreaM2", double.Epsilon), ("Confidence", 1d / 3));
        await source.InsertAsync("RoofSegments", ("Id", Id(12).ToString()), ("AnalysisId", full.ToString()),
            ("GeoJson", text), ("AreaM2", double.MaxValue), ("Confidence", 0d));
        await source.InsertAsync("SolarSummaries", ("Id", Id(13).ToString()), ("AnalysisId", full.ToString()),
            ("EstimatedKwhPerYear", 7374.123456789012), ("PeakSunHoursPerDay", 4.2), ("EstimatedPanelsFit", int.MaxValue),
            ("EstimatedSystemKw", 5.655), ("Provider", "pvgis"), ("SpecificYieldKwhPerKwp", null), ("Scenario", "optimum"),
            ("ScenarioTiltDeg", 35.5), ("ScenarioPvgisAspect", -3d), ("CreatedAtUtc", utc));
        await source.InsertAsync("AnalysisBuildingFootprints", ("Id", Id(14).ToString()), ("AnalysisId", full.ToString()),
            ("GeoJson", json), ("FootprintAreaM2", 129.6), ("Source", "microsoft"), ("DatasetVersion", null),
            ("SelectionMethod", "nearest"), ("MatchDistanceM", 12.34), ("SelectionConfidence", 0.7));
        await source.InsertAsync("RoofModels", ("Id", Id(15).ToString()), ("AnalysisId", full.ToString()),
            ("Method", "footprint-only"), ("EstimatedRoofSurfaceAreaM2", 143.1), ("UsableAreaM2", 32.4), ("TiltDeg", null),
            ("AzimuthDegNorthClockwise", 359.99), ("Confidence", "low"));
        var before = await source.ChecksumAsync();

        var result = await new HistoryCopier(source.Source, target).CopyAsync();

        Assert.Equal(CopyStatus.Copied, result.Status);
        Assert.Equal([2, 1, 1, 2, 1], result.Comparison.Select(t => t.TargetRows));
        Assert.Equal(before, await source.ChecksumAsync());

        await using var db = postgres.CreateContext();
        var a = await db.Analyses.Include(x => x.RoofSegments).Include(x => x.SolarSummary)
            .Include(x => x.BuildingFootprint).Include(x => x.RoofModel).SingleAsync(x => x.Id == full);

        Assert.Equal(Id(0xA2), a.Revision);
        Assert.Equal(BitConverter.DoubleToInt64Bits(0.1 + 0.2), BitConverter.DoubleToInt64Bits(a.Latitude));
        Assert.Equal(BitConverter.DoubleToInt64Bits(-1d / 3), BitConverter.DoubleToInt64Bits(a.Longitude));
        Assert.Equal((utc, DateTimeKind.Utc), (a.CreatedAtUtc, a.CreatedAtUtc.Kind));
        Assert.Equal((utc.AddSeconds(1), utc.AddSeconds(2), utc.AddSeconds(3), utc.AddDays(-1)),
            (a.StartedAtUtc!.Value, a.CompletedAtUtc!.Value, a.FailedAtUtc!.Value, a.ImageryCapturedAtUtc!.Value));
        Assert.Equal(("NeedsReview", text, houses, true), (a.Status, a.FailureReason, a.FailureCode, a.FailureRetryable));
        Assert.Equal(("[ ]", json, ""), (a.WarningCodesJson, a.AssumptionsJson, a.WarningsJson));
        Assert.Equal(allBytes, a.ImageryBytes);
        Assert.Equal(("analyses/x/imagery.png", "image/png", "mapbox", "© Mapbox"),
            (a.ImageryObjectKey, a.ImageryContentType, a.ImagerySource, a.ImageryAttribution));

        var segments = a.RoofSegments.OrderBy(s => s.Id).ToList();
        Assert.Equal((Id(11), json, double.Epsilon, 1d / 3), (segments[0].Id, segments[0].GeoJson, segments[0].AreaM2, segments[0].Confidence));
        Assert.Equal((Id(12), text, double.MaxValue, 0d), (segments[1].Id, segments[1].GeoJson, segments[1].AreaM2, segments[1].Confidence));

        var s = a.SolarSummary!;
        Assert.Equal((Id(13), 7374.123456789012, 4.2, int.MaxValue, 5.655, "pvgis"),
            (s.Id, s.EstimatedKwhPerYear, s.PeakSunHoursPerDay, s.EstimatedPanelsFit, s.EstimatedSystemKw, s.Provider));
        Assert.Equal((null, "optimum", 35.5, -3d, utc),
            (s.SpecificYieldKwhPerKwp, s.Scenario, s.ScenarioTiltDeg, s.ScenarioPvgisAspect, s.CreatedAtUtc));

        var f = a.BuildingFootprint!;
        Assert.Equal((Id(14), json, 129.6, "microsoft", null, "nearest", 12.34, 0.7),
            (f.Id, f.GeoJson, f.FootprintAreaM2, f.Source, f.DatasetVersion, f.SelectionMethod, f.MatchDistanceM, f.SelectionConfidence));

        var r = a.RoofModel!;
        Assert.Equal((Id(15), "footprint-only", 143.1, 32.4, null, 359.99, "low"),
            (r.Id, r.Method, r.EstimatedRoofSurfaceAreaM2, r.UsableAreaM2, r.TiltDeg, r.AzimuthDegNorthClockwise, r.Confidence));

        // NULL stays NULL, and an empty image stays an empty image.
        var none = await db.Analyses.SingleAsync(x => x.Id == empty);
        Assert.Equal(false, none.FailureRetryable);
        Assert.Empty(none.ImageryBytes!);
        Assert.Null(none.FailureReason);
        Assert.Null(none.StartedAtUtc);
        Assert.Null(none.ImageryObjectKey);
    }

    [Fact]
    public async Task Large_images_keep_every_byte_and_the_reference_dataset_is_left_alone()
    {
        var image = RandomNumberGenerator.GetBytes(6_000_000);
        await source.AnalysisAsync(Id(1), ("ImageryBytes", image));
        await source.ExecuteAsync("INSERT INTO BuildingFootprints (QuadKey, MinLon, MinLat, MaxLon, MaxLat, GeoJson, FootprintAreaM2) VALUES ('1', 0, 0, 0, 0, '{}', 1);");
        await TargetAsync("""
            INSERT INTO "BuildingFootprints" ("QuadKey", "Geometry", "FootprintAreaM2", "GeoJson")
            VALUES ('120', ST_GeomFromText('POLYGON ((21 42,21.001 42,21.001 42.001,21 42))', 4326), 1, '{}');
            """);

        Assert.Equal(CopyStatus.Copied, (await new HistoryCopier(source.Source, target).CopyAsync()).Status);

        // Hashed by each server, so this does not depend on how the copy reads.
        var expected = Convert.ToHexStringLower(SHA256.HashData(image));
        Assert.Equal(expected, await source.ExecuteAsync("SELECT SHA2(ImageryBytes, 256) FROM Analyses;"));
        Assert.Equal(expected, await TargetAsync("""SELECT encode(sha256("ImageryBytes"), 'hex') FROM "Analyses";"""));
        Assert.Equal("120", await TargetAsync("""SELECT string_agg("QuadKey", ',') FROM "BuildingFootprints";"""));
    }

    [Fact]
    public async Task An_interrupted_copy_leaves_nothing_and_the_next_one_completes()
    {
        await ManyAsync(20);
        // PostgreSQL drops the connection while the rows are on their way.
        var cut = new Store(async calls =>
        {
            if (calls == 10) await TargetAsync("SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity WHERE datname = current_database() AND pid <> pg_backend_pid();");
        });

        await Assert.ThrowsAnyAsync<Exception>(() => new HistoryCopier(source.Source, target, cut).CopyAsync());
        NpgsqlConnection.ClearAllPools();
        Assert.Equal(0L, await CountAsync());

        Assert.Equal(CopyStatus.Copied, (await new HistoryCopier(source.Source, target).CopyAsync()).Status);
        Assert.Equal(20L, await CountAsync());
    }

    [Fact]
    public async Task A_source_that_changes_during_the_copy_is_noticed_and_nothing_is_written()
    {
        await ManyAsync(20);
        // The first analysis has been read by now.
        var writer = new Store(calls => calls == 20
            ? source.ExecuteAsync("UPDATE Analyses SET Status = 'Failed' ORDER BY Id LIMIT 1;")
            : Task.CompletedTask);

        var result = await new HistoryCopier(source.Source, target, writer).CopyAsync();

        Assert.Equal(CopyStatus.SourceChanged, result.Status);
        Assert.Equal(1, result.Comparison.Single(t => t.Table == "Analyses").Different);
        Assert.Equal(0L, await CountAsync());
    }

    [Fact]
    public async Task Two_copies_at_once_and_a_repeated_copy_store_the_analyses_once()
    {
        await ManyAsync(20);
        var copier = new HistoryCopier(source.Source, target);

        var both = await Task.WhenAll(copier.CopyAsync(), copier.CopyAsync());

        Assert.Equal([CopyStatus.Copied, CopyStatus.TargetNotEmpty], both.Select(r => r.Status).Order());
        Assert.Equal(CopyStatus.TargetNotEmpty, (await copier.CopyAsync()).Status);
        Assert.Equal(20L, await CountAsync());
        Assert.All(await copier.CompareAsync(), t => Assert.True(t.Same));
    }

    [Fact]
    public async Task Comparison_finds_missing_extra_and_different_rows()
    {
        await ManyAsync(5);
        var copier = new HistoryCopier(source.Source, target);
        await copier.CopyAsync();

        await TargetAsync($"""
            DELETE FROM "Analyses" WHERE "Id" = '{Id(2)}';
            UPDATE "Analyses" SET "Id" = '{Id(200)}' WHERE "Id" = '{Id(3)}';
            UPDATE "Analyses" SET "CreatedAtUtc" = "CreatedAtUtc" + interval '1 microsecond' WHERE "Id" = '{Id(4)}';
            """);

        var analyses = (await copier.CompareAsync()).Single(t => t.Table == "Analyses");
        Assert.Equal(new TableComparison("Analyses", 5, 4, Missing: 2, Extra: 1, Different: 1), analyses);
    }

    // Each of these would otherwise be lost, changed or rejected halfway through.
    public static TheoryData<string, string, string, ProblemKind> Damage() => new()
    {
        { "UPDATE Analyses SET StartedAtUtc = '0000-00-00';", "Analyses", "StartedAtUtc", ProblemKind.InvalidTimestamp },
        { "UPDATE Analyses SET CreatedAtUtc = '0001-01-01';", "Analyses", "CreatedAtUtc", ProblemKind.InvalidTimestamp },
        { "UPDATE Analyses SET FailureRetryable = 2;", "Analyses", "FailureRetryable", ProblemKind.InvalidBoolean },
        { "UPDATE Analyses SET FailureReason = CONCAT('a', CHAR(0), 'b');", "Analyses", "FailureReason", ProblemKind.NulCharacter },
        { "UPDATE Analyses SET Id = '01234567-89ab-cdef-8123-456789abcdeX';", "Analyses", "Id", ProblemKind.InvalidId },
        { "ALTER TABLE Analyses MODIFY FailureCode varchar(80); UPDATE Analyses SET FailureCode = REPEAT('ç', 65);", "Analyses", "FailureCode", ProblemKind.TextTooLong },
        { "ALTER TABLE Analyses MODIFY Latitude double NULL; UPDATE Analyses SET Latitude = NULL;", "Analyses", "Latitude", ProblemKind.MissingValue },
        { "ALTER TABLE RoofModels DROP FOREIGN KEY FK_RoofModels_Analyses_AnalysisId; ALTER TABLE RoofModels ENGINE = MyISAM; UPDATE RoofModels SET AnalysisId = UUID();", "RoofModels", "AnalysisId", ProblemKind.NoSuchAnalysis },
        { "ALTER TABLE RoofModels DROP FOREIGN KEY FK_RoofModels_Analyses_AnalysisId, DROP INDEX IX_RoofModels_AnalysisId; INSERT INTO RoofModels SELECT UUID(), AnalysisId, Method, EstimatedRoofSurfaceAreaM2, UsableAreaM2, TiltDeg, AzimuthDegNorthClockwise, Confidence FROM RoofModels;", "RoofModels", "AnalysisId", ProblemKind.SecondForAnalysis },
        { "ALTER TABLE RoofSegments DROP PRIMARY KEY; INSERT INTO RoofSegments SELECT * FROM RoofSegments;", "RoofSegments", "Id", ProblemKind.DuplicateId },
        { "ALTER TABLE RoofSegments MODIFY Id binary(16);", "RoofSegments", "Id", ProblemKind.UnexpectedType },
        { "ALTER TABLE Analyses MODIFY CreatedAtUtc timestamp(6);", "Analyses", "CreatedAtUtc", ProblemKind.UnexpectedType },
        { "ALTER TABLE Analyses DROP COLUMN WarningCodesJson;", "Analyses", "WarningCodesJson", ProblemKind.MissingColumn },
        { "ALTER TABLE Analyses ADD Notes text;", "Analyses", "Notes", ProblemKind.UnknownColumn },
        { "DROP TABLE SolarSummaries;", "SolarSummaries", "", ProblemKind.MissingTable }
    };

    [Theory]
    [MemberData(nameof(Damage))]
    public async Task Damaged_data_is_reported_and_nothing_is_written(string damage, string table, string column, ProblemKind kind)
    {
        await source.AnalysisAsync(Id(1));
        // Rows of a damaged analysis must not reach PostgreSQL either: it would stop the copy
        // before the report. Only a damaged Id would orphan them.
        if ((table, column) != ("Analyses", "Id"))
        {
            await source.InsertAsync("RoofSegments", ("Id", Id(11).ToString()), ("AnalysisId", Id(1).ToString()), ("GeoJson", "{}"), ("AreaM2", 1d), ("Confidence", 1d));
            await source.InsertAsync("RoofModels", ("Id", Id(12).ToString()), ("AnalysisId", Id(1).ToString()), ("Method", "segmented"), ("EstimatedRoofSurfaceAreaM2", 1d), ("UsableAreaM2", 1d), ("Confidence", "low"));
        }
        await source.ExecuteAsync("SET SESSION sql_mode = ''; " + damage);
        var copier = new HistoryCopier(source.Source, target);

        var problem = Assert.Single((await copier.CheckAsync()).Problems);
        var result = await copier.CopyAsync();

        Assert.Equal((table, column, kind, 1), (problem.Table, problem.Column, problem.Kind, problem.Rows));
        Assert.Equal(CopyStatus.Refused, result.Status);
        Assert.Equal(kind, Assert.Single(result.Report.Problems).Kind);
        Assert.Equal(0L, await CountAsync());
    }

    [Fact]
    public async Task Report_says_where_the_images_are_and_which_analyses_are_unfinished()
    {
        byte[] image = [1, 2, 3];
        await source.AnalysisAsync(Id(1), ("ImageryObjectKey", "there"));
        await source.AnalysisAsync(Id(2), ("ImageryObjectKey", "gone"));
        await source.AnalysisAsync(Id(3), ("ImageryObjectKey", "gone"), ("ImageryBytes", image));
        await source.AnalysisAsync(Id(4), ("ImageryBytes", image));
        await source.AnalysisAsync(Id(5), ("ImageryObjectKey", " "), ("Status", "Pending"));
        await source.AnalysisAsync(Id(6), ("Status", "Processing"), ("StartedAtUtc", new DateTime(2026, 1, 8, 11, 0, 0)));
        await source.AnalysisAsync(Id(7), ("Status", "finished?"), ("CreatedAtUtc", DateTime.UtcNow.AddHours(1)));
        await source.ExecuteAsync("CREATE TABLE Notes (Id int);");

        var report = await new HistoryCopier(source.Source, target, new Store()).CheckAsync();

        Assert.Empty(report.Problems);
        var i = report.Imagery;
        Assert.Equal((1, 1, 1, 1, 3, 0, 6L), (i.Object, i.ObjectMissing, i.ObjectMissingButBlobPresent, i.Blob, i.None, i.ObjectNotChecked, i.BlobBytes));
        Assert.Equal("(unknown) 1, Completed 4, Pending 1, Processing 1", string.Join(", ", report.Statuses.Select(s => $"{s.Key} {s.Value}")));
        Assert.Equal(2, report.DoubtfulTimes);
        Assert.Equal(["Notes"], report.TablesNotCopied.Select(t => t == "notes" ? "Notes" : t));
        Assert.Equal(3, (await new HistoryCopier(source.Source, target).CheckAsync()).Imagery.ObjectNotChecked);
        Assert.Equal(0L, await CountAsync());
    }

    private static Guid Id(byte number) => new(0x01234567, 0x89ab, 0x4def, 0x81, 0x23, 0x45, 0x67, 0x89, 0xab, 0xcd, number);

    private async Task ManyAsync(int count)
    {
        for (byte i = 1; i <= count; i++) await source.AnalysisAsync(Id(i), ("ImageryObjectKey", "there"));
    }

    private async Task<object?> TargetAsync(string sql)
    {
        await using var command = target.CreateCommand(sql);
        return await command.ExecuteScalarAsync();
    }

    private Task<object?> CountAsync() => TargetAsync("""SELECT count(*) FROM "Analyses";""");

    /// <summary>Holds one image, "there". Runs something at each lookup, in the middle of a copy.</summary>
    private sealed class Store(Func<int, Task>? onLookup = null) : IImageryStore
    {
        private int calls;

        public async Task<StoredImagery?> GetAsync(string objectKey, CancellationToken ct)
        {
            if (onLookup is not null) await onLookup(++calls);
            return objectKey == "there" ? new StoredImagery(Stream.Null, "image/png", 0) : null;
        }

        public Task<string> PutAsync(Guid analysisId, byte[] bytes, string contentType, CancellationToken ct, Guid? attemptId = null) => throw new NotSupportedException();
        public Task DeleteAsync(string objectKey, CancellationToken ct) => throw new NotSupportedException();
    }
}

[Trait("Category", "Model")]
public sealed class HistorySourceTests
{
    [Theory]
    [InlineData("Server=db.example.com;Database=solarroof_source_test_a;User=u")]
    [InlineData("Server=127.0.0.1,db.example.com;Database=solarroof_source_test_a;User=u")]
    [InlineData("Server=127.0.0.1;Protocol=Unix;Database=solarroof_source_test_a;User=u")]
    [InlineData("Server=127.0.0.1;Database=solarroof;User=u")]
    [InlineData("Server=127.0.0.1;Database=solarroof_source_test_;User=u")]
    [InlineData("Server=127.0.0.1;Database=solarroof_source_test_a`b;User=u")]
    [InlineData("Server=127.0.0.1;User=u")]
    [InlineData("nonsense")]
    public void Only_a_disposable_loopback_source_is_accepted(string connection) =>
        Assert.Throws<ArgumentException>(() => HistorySource.ValidateDisposableConnection(connection));

    [Fact]
    public void Every_history_table_is_copied_with_the_analyses_first()
    {
        Assert.Equal(["Analyses", "AnalysisBuildingFootprints", "RoofModels", "RoofSegments", "SolarSummaries"],
            HistoryTable.All.Select(t => t.Name));
        Assert.Equal([false, true, true, false, true], HistoryTable.All.Select(t => t.OnePerAnalysis));
        Assert.All(HistoryTable.All, t => Assert.Equal("Id", t.Columns[0].Name));
        // Throws for a column whose type has no copy rule yet.
        Assert.All(HistoryTable.All.SelectMany(t => t.Columns), c => _ = c.TargetType);
    }
}
