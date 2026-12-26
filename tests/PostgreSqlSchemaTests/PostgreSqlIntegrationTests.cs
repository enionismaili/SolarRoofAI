using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using Npgsql;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.PostgreSql.Schema;
using SolarRoofAI.PostgreSql.Schema.Models;

namespace PostgreSqlSchemaTests;

[Trait("Category", "PostgreSql")]
public sealed class PostgreSqlIntegrationTests(DisposablePostgreSql database) : IClassFixture<DisposablePostgreSql>, IAsyncLifetime
{
    private PostgreSqlDbContext db = null!;
    private IDbContextTransaction transaction = null!;
    private static readonly Guid AnalysisId = Guid.Parse("01234567-89ab-cdef-8123-456789abcdef");
    private static readonly DateTime Utc = new(2026, 7, 31, 8, 15, 42, 123, DateTimeKind.Utc);
    private const string Snapshot = "{ \"type\": \"Polygon\", \"label\": \"Çati 'A' – 屋頂\", \"coordinates\": [[[21,42],[21.001,42],[21.001,42.001],[21,42]]] }";
    private const string PolygonWkt = "POLYGON ((21 42,21.001 42,21.001 42.001,21 42.001,21 42))";

    public async Task InitializeAsync()
    {
        db = database.CreateContext();
        transaction = await db.Database.BeginTransactionAsync();
    }

    public async Task DisposeAsync()
    {
        await transaction.RollbackAsync();
        await transaction.DisposeAsync();
        await db.DisposeAsync();
    }

    private static Analysis NewAnalysis() => new() { Id = AnalysisId, CreatedAtUtc = Utc, Latitude = 42.6629, Longitude = 21.1655 };
    private async Task<string[]> QueryStrings(string sql)
        => (await db.Database.SqlQueryRaw<string>(sql).ToArrayAsync()).Order().ToArray();

    [Fact]
    public async Task Initial_migration_creates_exactly_six_application_tables_and_its_own_history()
    {
        var names = await QueryStrings("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname='public' AND tablename NOT IN ('spatial_ref_sys', '__EFMigrationsHistory')");
        Assert.Equal(new[] { "Analyses", "AnalysisBuildingFootprints", "BuildingFootprints", "RoofModels", "RoofSegments", "SolarSummaries" }.Order(), names);
        var history = await db.Database.GetAppliedMigrationsAsync();
        Assert.Equal(["InitialPostgreSql", "AddAnalysisRevision"], history.Select(m => m[(m.IndexOf('_') + 1)..]));
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    [Fact]
    public async Task Actual_columns_match_every_model_property_including_nullability_and_lengths()
    {
        var rows = await db.Database.SqlQueryRaw<ColumnInfo>("""
            SELECT table_name AS "Table", column_name AS "Name", is_nullable AS "Nullable",
                   data_type AS "Type", character_maximum_length AS "Length", column_default AS "Default"
            FROM information_schema.columns WHERE table_schema='public'
            """).ToListAsync();
        foreach (var entity in db.Model.GetEntityTypes())
        foreach (var property in entity.GetProperties())
        {
            var row = Assert.Single(rows, r => r.Table == entity.GetTableName() && r.Name == property.Name);
            Assert.Equal(property.IsNullable ? "YES" : "NO", row.Nullable);
            Assert.Equal(property.GetMaxLength(), row.Length);
            var expected = property.GetColumnType()!.StartsWith("character varying", StringComparison.Ordinal)
                ? "character varying" : property.GetColumnType() == "geometry" ? "USER-DEFINED" : property.GetColumnType();
            Assert.Equal(expected, row.Type);
            if (property.ClrType == typeof(Guid)) Assert.Null(row.Default);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Identifiers_UTC_bytes_metadata_numbers_JSON_and_nullable_boolean_round_trip(bool? retryable)
    {
        var entity = NewAnalysis();
        entity.FailureRetryable = retryable;
        entity.FailureCode = "SyntheticCode";
        entity.FailureReason = "Çati 'A' – 屋頂";
        entity.StartedAtUtc = Utc.AddSeconds(1);
        entity.CompletedAtUtc = Utc.AddSeconds(2);
        entity.FailedAtUtc = Utc.AddSeconds(3);
        entity.ImageryCapturedAtUtc = Utc.AddDays(-1);
        entity.ImageryBytes = [0, 1, 127, 128, 255];
        entity.ImageryObjectKey = "analyses/Çati 'A'/image.png";
        entity.ImageryContentType = "image/png";
        entity.ImagerySource = "synthetic";
        entity.ImageryAttribution = "© Çati – 屋頂";
        entity.AssumptionsJson = "[ \"Çati\", \"quotes: \\\"\" ]";
        entity.WarningsJson = "[\"synthetic\"]";
        entity.WarningCodesJson = "[ \"Synthetic\" ]";
        db.Add(entity);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var actual = await db.Analyses.SingleAsync();
        Assert.Equal(AnalysisId, actual.Id);
        Assert.Equal(42.6629, actual.Latitude);
        Assert.Equal(21.1655, actual.Longitude);
        Assert.Equal(retryable, actual.FailureRetryable);
        Assert.Equal(entity.ImageryBytes, actual.ImageryBytes);
        // Compare every persisted scalar, including exact JSON whitespace and Unicode metadata.
        foreach (var property in db.Model.FindEntityType(typeof(Analysis))!.GetProperties())
        {
            Assert.Equal(property.PropertyInfo!.GetValue(entity), property.PropertyInfo.GetValue(actual));
            if (property.PropertyInfo.GetValue(actual) is DateTime timestamp)
                Assert.Equal(DateTimeKind.Utc, timestamp.Kind);
        }
    }

    [Fact]
    public async Task Nullable_fields_remain_null()
    {
        var analysis = NewAnalysis();
        db.Add(analysis);
        db.Add(new RoofModel { Id = Guid.Parse("10000000-0000-0000-0000-000000000001"), AnalysisId = analysis.Id });
        db.Add(new SolarSummary { Id = Guid.Parse("10000000-0000-0000-0000-000000000002"), AnalysisId = analysis.Id, CreatedAtUtc = Utc });
        db.Add(new BuildingFootprint { Id = Guid.Parse("10000000-0000-0000-0000-000000000003"), AnalysisId = analysis.Id });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        foreach (var entity in new object[] { await db.Analyses.SingleAsync(), await db.RoofModels.SingleAsync(), await db.SolarSummaries.SingleAsync(), await db.AnalysisBuildingFootprints.SingleAsync() })
        foreach (var property in db.Model.FindEntityType(entity.GetType())!.GetProperties().Where(p => p.IsNullable))
            Assert.Null(property.PropertyInfo!.GetValue(entity));
    }

    [Theory]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Local)]
    public async Task Non_UTC_timestamps_are_rejected_without_relabeling(DateTimeKind kind)
    {
        var analysis = NewAnalysis();
        analysis.CreatedAtUtc = DateTime.SpecifyKind(Utc, kind);
        db.Add(analysis);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.IsType<ArgumentException>(error.InnerException);
        Assert.Equal(kind, analysis.CreatedAtUtc.Kind);
    }

    [Fact]
    public async Task All_relationships_and_historical_GeoJSON_round_trip_and_database_cascade()
    {
        var analysis = NewAnalysis();
        db.Add(analysis);
        db.AddRange(
            new RoofSegment { Id = Guid.Parse("20000000-0000-0000-0000-000000000001"), AnalysisId = analysis.Id, GeoJson = Snapshot, AreaM2 = 123.456, Confidence = .875 },
            new RoofSegment { Id = Guid.Parse("20000000-0000-0000-0000-000000000002"), AnalysisId = analysis.Id, GeoJson = "{}" },
            new BuildingFootprint { Id = Guid.Parse("20000000-0000-0000-0000-000000000003"), AnalysisId = analysis.Id, GeoJson = Snapshot, FootprintAreaM2 = 129.6, Source = "synthetic", DatasetVersion = "2026-07-31", SelectionMethod = "point-contained", SelectionConfidence = .98 },
            new RoofModel { Id = Guid.Parse("20000000-0000-0000-0000-000000000004"), AnalysisId = analysis.Id, TiltDeg = 30.5, AzimuthDegNorthClockwise = 180.25, EstimatedRoofSurfaceAreaM2 = 143.1, UsableAreaM2 = 32.4 },
            new SolarSummary { Id = Guid.Parse("20000000-0000-0000-0000-000000000005"), AnalysisId = analysis.Id, CreatedAtUtc = Utc, EstimatedKwhPerYear = 17640.25, EstimatedPanelsFit = 13, EstimatedSystemKw = 5.655, PeakSunHoursPerDay = 4.2, Provider = "synthetic", Scenario = "fixed", ScenarioTiltDeg = 30, ScenarioPvgisAspect = -15.5, SpecificYieldKwhPerKwp = 1307.75 });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var actual = await db.Analyses.Include(a => a.RoofSegments).Include(a => a.BuildingFootprint).Include(a => a.RoofModel).Include(a => a.SolarSummary).SingleAsync();
        Assert.Equal(2, actual.RoofSegments.Count);
        Assert.All(actual.RoofSegments, segment => Assert.Same(actual, segment.Analysis));
        Assert.Contains(actual.RoofSegments, s => s.GeoJson == Snapshot && s.AreaM2 == 123.456);
        Assert.Equal(Snapshot, actual.BuildingFootprint!.GeoJson);
        Assert.Equal(30.5, actual.RoofModel!.TiltDeg);
        Assert.Equal(Utc, actual.SolarSummary!.CreatedAtUtc);
        Assert.Equal(DateTimeKind.Utc, actual.SolarSummary.CreatedAtUtc.Kind);
        Assert.Equal(17640.25, actual.SolarSummary.EstimatedKwhPerYear);
        // ExecuteDelete bypasses EF's tracked cascade: this proves PostgreSQL enforces it.
        await db.Analyses.ExecuteDeleteAsync();
        Assert.Empty(await db.RoofSegments.AsNoTracking().ToListAsync());
        Assert.Empty(await db.AnalysisBuildingFootprints.AsNoTracking().ToListAsync());
        Assert.Empty(await db.RoofModels.AsNoTracking().ToListAsync());
        Assert.Empty(await db.SolarSummaries.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("RoofSegments")]
    [InlineData("RoofModels")]
    [InlineData("SolarSummaries")]
    [InlineData("AnalysisBuildingFootprints")]
    public async Task Required_foreign_keys_reject_orphans(string table)
    {
        AddDependent(table, Guid.Parse("30000000-0000-0000-0000-000000000001"));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
    }

    [Theory]
    [InlineData("RoofModels")]
    [InlineData("SolarSummaries")]
    [InlineData("AnalysisBuildingFootprints")]
    public async Task One_to_one_unique_constraints_reject_second_dependent(string table)
    {
        db.Add(NewAnalysis());
        AddDependent(table, Guid.Parse("30000000-0000-0000-0000-000000000001"));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        AddDependent(table, Guid.Parse("30000000-0000-0000-0000-000000000002"));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
    }

    [Fact]
    public async Task A_write_based_on_an_old_revision_is_rejected()
    {
        var analysis = NewAnalysis();
        db.Add(analysis);
        await db.SaveChangesAsync();
        var newer = Guid.NewGuid();
        await db.Analyses.ExecuteUpdateAsync(s => s.SetProperty(a => a.Revision, newer));
        analysis.Status = AnalysisStatus.Cancelled;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
    }

    private void AddDependent(string table, Guid id)
    {
        object dependent = table switch
        {
            "RoofSegments" => new RoofSegment { Id = id, AnalysisId = AnalysisId, GeoJson = Snapshot },
            "RoofModels" => new RoofModel { Id = id, AnalysisId = AnalysisId },
            "SolarSummaries" => new SolarSummary { Id = id, AnalysisId = AnalysisId, CreatedAtUtc = Utc },
            "AnalysisBuildingFootprints" => new BuildingFootprint { Id = id, AnalysisId = AnalysisId },
            _ => throw new ArgumentOutOfRangeException(nameof(table))
        };
        db.Add(dependent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Polygon_and_MultiPolygon_preserve_SRID_coordinates_and_original_GeoJSON(bool multi)
    {
        var polygon = (Polygon)new WKTReader().Read(PolygonWkt);
        Geometry geometry = multi ? new MultiPolygon([polygon]) : polygon;
        geometry.SRID = 4326;
        var footprint = new ReferenceBuildingFootprint { QuadKey = "1230123012301230", DatasetVersion = multi ? null : "synthetic-2026", Geometry = geometry, GeoJson = Snapshot, FootprintAreaM2 = 129.6 };
        db.Add(footprint);
        await db.SaveChangesAsync();
        Assert.True(footprint.Id > 0);
        db.ChangeTracker.Clear();
        var actual = await db.BuildingFootprints.SingleAsync();
        Assert.Equal(4326, actual.Geometry.SRID);
        Assert.Equal(geometry.GeometryType, actual.Geometry.GeometryType);
        Assert.True(geometry.EqualsExact(actual.Geometry));
        Assert.Equal(21, actual.Geometry.Coordinate.X);
        Assert.Equal(42, actual.Geometry.Coordinate.Y);
        Assert.Equal(Snapshot, actual.GeoJson);
        Assert.Equal(footprint.DatasetVersion, actual.DatasetVersion);
        Assert.Equal(footprint.QuadKey, actual.QuadKey);
        Assert.Equal(129.6, actual.FootprintAreaM2);
    }

    [Theory]
    [InlineData("POINT (21 42)", 4326, "Type")]
    [InlineData("LINESTRING (21 42,21.001 42.001)", 4326, "Type")]
    [InlineData("POLYGON ((21 42,21.001 42.001,21 42.001,21.001 42,21 42))", 4326, "Valid")]
    [InlineData(PolygonWkt, 3857, "SRID")]
    [InlineData(PolygonWkt, 0, "SRID")]
    [InlineData("POLYGON EMPTY", 4326, "NotEmpty")]
    [InlineData("POLYGON Z ((21 42 1,21.001 42 1,21.001 42.001 1,21 42 1))", 4326, "2D")]
    [InlineData("POLYGON ((200 42,201 42,201 43,200 42))", 4326, "Extent")]
    public async Task Database_rejects_bad_geometry_even_when_EF_is_bypassed(string wkt, int srid, string constraint)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($$"""
            INSERT INTO "BuildingFootprints" ("QuadKey", "Geometry", "FootprintAreaM2", "GeoJson")
            VALUES ('1230', ST_GeomFromText({{wkt}}, {{srid}}), 1, '{}')
            """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        Assert.Equal("CK_BuildingFootprints_" + constraint, error.ConstraintName);
    }

    [Fact]
    public async Task EF_does_not_assign_4326_to_an_unknown_SRID()
    {
        var geometry = new WKTReader().Read(PolygonWkt);
        geometry.SRID = 0;
        db.Add(new ReferenceBuildingFootprint { QuadKey = "1230", Geometry = geometry });
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.CheckViolation, postgres.SqlState);
        Assert.Equal("CK_BuildingFootprints_SRID", postgres.ConstraintName);
        Assert.Equal(0, geometry.SRID);
    }

    [Theory]
    [InlineData("12301230123012301", "synthetic")]
    [InlineData("1230", "123456789012345678901234567890123")]
    public async Task Reference_string_limits_are_enforced_by_PostgreSQL(string quadKey, string version)
    {
        var geometry = new WKTReader().Read(PolygonWkt);
        geometry.SRID = 4326;
        db.Add(new ReferenceBuildingFootprint { QuadKey = quadKey, DatasetVersion = version, Geometry = geometry });
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.StringDataRightTruncation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
    }

    [Theory]
    [InlineData("QuadKey")]
    [InlineData("Geometry")]
    [InlineData("GeoJson")]
    public async Task Required_reference_fields_reject_null(string column)
    {
        var geometry = new WKTReader().Read(PolygonWkt);
        geometry.SRID = 4326;
        var reference = new ReferenceBuildingFootprint { QuadKey = "1230", Geometry = geometry };
        if (column == "QuadKey") reference.QuadKey = null!;
        if (column == "Geometry") reference.Geometry = null!;
        if (column == "GeoJson") reference.GeoJson = null!;
        db.Add(reference);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.NotNullViolation, postgres.SqlState);
        Assert.Equal(column, postgres.ColumnName);
    }

    [Fact]
    public async Task Spatial_and_QuadKey_indexes_and_identity_exist()
    {
        var indexes = await QueryStrings("SELECT indexdef AS \"Value\" FROM pg_indexes WHERE schemaname='public' AND tablename='BuildingFootprints'");
        Assert.Contains(indexes, index => index.Contains("USING gist (\"Geometry\")", StringComparison.Ordinal));
        Assert.Contains(indexes, index => index.Contains("USING btree (\"QuadKey\")", StringComparison.Ordinal));
        var identity = await db.Database.SqlQueryRaw<string>("SELECT identity_generation AS \"Value\" FROM information_schema.columns WHERE table_schema='public' AND table_name='BuildingFootprints' AND column_name='Id'").SingleAsync();
        Assert.Equal("BY DEFAULT", identity);
    }

    [Fact]
    public async Task Independent_empty_database_migrates_and_repeated_migration_is_stable()
    {
        var second = await database.CreateMigratedDatabase();
        await using var fresh = database.CreateContext(second);
        Assert.NotEqual(db.Database.GetDbConnection().Database, fresh.Database.GetDbConnection().Database);
        var before = await fresh.Database.GetAppliedMigrationsAsync();
        fresh.Add(NewAnalysis());
        await fresh.SaveChangesAsync();
        var columnsBefore = await fresh.Database.SqlQueryRaw<int>("SELECT count(*)::integer AS \"Value\" FROM information_schema.columns WHERE table_schema='public'").SingleAsync();
        await fresh.Database.MigrateAsync();
        Assert.Equal(before, await fresh.Database.GetAppliedMigrationsAsync());
        Assert.Equal(columnsBefore, await fresh.Database.SqlQueryRaw<int>("SELECT count(*)::integer AS \"Value\" FROM information_schema.columns WHERE table_schema='public'").SingleAsync());
        Assert.Equal(AnalysisId, (await fresh.Analyses.SingleAsync()).Id);
        Assert.False(fresh.Database.HasPendingModelChanges());
        Assert.Empty(await fresh.Database.GetPendingMigrationsAsync());
    }

    public sealed class ColumnInfo
    {
        public string Table { get; set; } = "";
        public string Name { get; set; } = "";
        public string Nullable { get; set; } = "";
        public string Type { get; set; } = "";
        public int? Length { get; set; }
        public string? Default { get; set; }
    }
}
