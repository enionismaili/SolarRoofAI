using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SolarRoofAI.PostgreSql.Schema.Migrations
{
    /// <inheritdoc />
    public partial class InitialPostgreSql : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "Analyses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Latitude = table.Column<double>(type: "double precision", nullable: false),
                    Longitude = table.Column<double>(type: "double precision", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    FailureReason = table.Column<string>(type: "text", nullable: true),
                    FailureCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    FailureRetryable = table.Column<bool>(type: "boolean", nullable: true),
                    WarningCodesJson = table.Column<string>(type: "text", nullable: true),
                    StartedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FailedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AssumptionsJson = table.Column<string>(type: "text", nullable: true),
                    WarningsJson = table.Column<string>(type: "text", nullable: true),
                    ImageryObjectKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ImageryBytes = table.Column<byte[]>(type: "bytea", nullable: true),
                    ImageryContentType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ImagerySource = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ImageryAttribution = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    ImageryCapturedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Analyses", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BuildingFootprints",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    QuadKey = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DatasetVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Geometry = table.Column<Geometry>(type: "geometry", nullable: false),
                    FootprintAreaM2 = table.Column<double>(type: "double precision", nullable: false),
                    GeoJson = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BuildingFootprints", x => x.Id);
                    table.CheckConstraint("CK_BuildingFootprints_2D", "ST_NDims(\"Geometry\") = 2");
                    table.CheckConstraint("CK_BuildingFootprints_Extent", "ST_XMin(Box3D(\"Geometry\")) >= -180 AND ST_XMax(Box3D(\"Geometry\")) <= 180 AND ST_YMin(Box3D(\"Geometry\")) >= -90 AND ST_YMax(Box3D(\"Geometry\")) <= 90");
                    table.CheckConstraint("CK_BuildingFootprints_NotEmpty", "NOT ST_IsEmpty(\"Geometry\")");
                    table.CheckConstraint("CK_BuildingFootprints_SRID", "ST_SRID(\"Geometry\") = 4326");
                    table.CheckConstraint("CK_BuildingFootprints_Type", "GeometryType(\"Geometry\") IN ('POLYGON', 'MULTIPOLYGON')");
                    table.CheckConstraint("CK_BuildingFootprints_Valid", "ST_IsValid(\"Geometry\")");
                });

            migrationBuilder.CreateTable(
                name: "AnalysisBuildingFootprints",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AnalysisId = table.Column<Guid>(type: "uuid", nullable: false),
                    GeoJson = table.Column<string>(type: "text", nullable: false),
                    FootprintAreaM2 = table.Column<double>(type: "double precision", nullable: false),
                    Source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DatasetVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    SelectionMethod = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    MatchDistanceM = table.Column<double>(type: "double precision", nullable: false),
                    SelectionConfidence = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnalysisBuildingFootprints", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AnalysisBuildingFootprints_Analyses_AnalysisId",
                        column: x => x.AnalysisId,
                        principalTable: "Analyses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RoofModels",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AnalysisId = table.Column<Guid>(type: "uuid", nullable: false),
                    Method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    EstimatedRoofSurfaceAreaM2 = table.Column<double>(type: "double precision", nullable: false),
                    UsableAreaM2 = table.Column<double>(type: "double precision", nullable: false),
                    TiltDeg = table.Column<double>(type: "double precision", nullable: true),
                    AzimuthDegNorthClockwise = table.Column<double>(type: "double precision", nullable: true),
                    Confidence = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoofModels", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RoofModels_Analyses_AnalysisId",
                        column: x => x.AnalysisId,
                        principalTable: "Analyses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RoofSegments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AnalysisId = table.Column<Guid>(type: "uuid", nullable: false),
                    GeoJson = table.Column<string>(type: "text", nullable: false),
                    AreaM2 = table.Column<double>(type: "double precision", nullable: false),
                    Confidence = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoofSegments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RoofSegments_Analyses_AnalysisId",
                        column: x => x.AnalysisId,
                        principalTable: "Analyses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SolarSummaries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AnalysisId = table.Column<Guid>(type: "uuid", nullable: false),
                    EstimatedKwhPerYear = table.Column<double>(type: "double precision", nullable: false),
                    PeakSunHoursPerDay = table.Column<double>(type: "double precision", nullable: false),
                    EstimatedPanelsFit = table.Column<int>(type: "integer", nullable: false),
                    EstimatedSystemKw = table.Column<double>(type: "double precision", nullable: false),
                    Provider = table.Column<string>(type: "text", nullable: false),
                    SpecificYieldKwhPerKwp = table.Column<double>(type: "double precision", nullable: true),
                    Scenario = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ScenarioTiltDeg = table.Column<double>(type: "double precision", nullable: true),
                    ScenarioPvgisAspect = table.Column<double>(type: "double precision", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SolarSummaries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SolarSummaries_Analyses_AnalysisId",
                        column: x => x.AnalysisId,
                        principalTable: "Analyses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AnalysisBuildingFootprints_AnalysisId",
                table: "AnalysisBuildingFootprints",
                column: "AnalysisId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BuildingFootprints_Geometry",
                table: "BuildingFootprints",
                column: "Geometry")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_BuildingFootprints_QuadKey",
                table: "BuildingFootprints",
                column: "QuadKey")
                .Annotation("Npgsql:IndexMethod", "btree");

            migrationBuilder.CreateIndex(
                name: "IX_RoofModels_AnalysisId",
                table: "RoofModels",
                column: "AnalysisId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RoofSegments_AnalysisId",
                table: "RoofSegments",
                column: "AnalysisId");

            migrationBuilder.CreateIndex(
                name: "IX_SolarSummaries_AnalysisId",
                table: "SolarSummaries",
                column: "AnalysisId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AnalysisBuildingFootprints");

            migrationBuilder.DropTable(
                name: "BuildingFootprints");

            migrationBuilder.DropTable(
                name: "RoofModels");

            migrationBuilder.DropTable(
                name: "RoofSegments");

            migrationBuilder.DropTable(
                name: "SolarSummaries");

            migrationBuilder.DropTable(
                name: "Analyses");
        }
    }
}
