using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SolarRoofAI.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddBuildingFootprintAndRoofModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AssumptionsJson",
                table: "Analyses",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "WarningsJson",
                table: "Analyses",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "AnalysisBuildingFootprints",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    AnalysisId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    GeoJson = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    FootprintAreaM2 = table.Column<double>(type: "double", nullable: false),
                    Source = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    DatasetVersion = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    SelectionMethod = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    MatchDistanceM = table.Column<double>(type: "double", nullable: false),
                    SelectionConfidence = table.Column<double>(type: "double", nullable: false)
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
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "RoofModels",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    AnalysisId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Method = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    EstimatedRoofSurfaceAreaM2 = table.Column<double>(type: "double", nullable: false),
                    UsableAreaM2 = table.Column<double>(type: "double", nullable: false),
                    TiltDeg = table.Column<double>(type: "double", nullable: true),
                    AzimuthDegNorthClockwise = table.Column<double>(type: "double", nullable: true),
                    Confidence = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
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
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_AnalysisBuildingFootprints_AnalysisId",
                table: "AnalysisBuildingFootprints",
                column: "AnalysisId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RoofModels_AnalysisId",
                table: "RoofModels",
                column: "AnalysisId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AnalysisBuildingFootprints");

            migrationBuilder.DropTable(
                name: "RoofModels");

            migrationBuilder.DropColumn(
                name: "AssumptionsJson",
                table: "Analyses");

            migrationBuilder.DropColumn(
                name: "WarningsJson",
                table: "Analyses");
        }
    }
}
