using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SolarRoofAI.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddSolarScenarioToSummary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Scenario",
                table: "SolarSummaries",
                type: "varchar(16)",
                maxLength: 16,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<double>(
                name: "ScenarioPvgisAspect",
                table: "SolarSummaries",
                type: "double",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "ScenarioTiltDeg",
                table: "SolarSummaries",
                type: "double",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "SpecificYieldKwhPerKwp",
                table: "SolarSummaries",
                type: "double",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Scenario",
                table: "SolarSummaries");

            migrationBuilder.DropColumn(
                name: "ScenarioPvgisAspect",
                table: "SolarSummaries");

            migrationBuilder.DropColumn(
                name: "ScenarioTiltDeg",
                table: "SolarSummaries");

            migrationBuilder.DropColumn(
                name: "SpecificYieldKwhPerKwp",
                table: "SolarSummaries");
        }
    }
}
