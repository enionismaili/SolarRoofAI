using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SolarRoofAI.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddAnalysisTimestamps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAtUtc",
                table: "Analyses",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FailedAtUtc",
                table: "Analyses",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StartedAtUtc",
                table: "Analyses",
                type: "datetime(6)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CompletedAtUtc",
                table: "Analyses");

            migrationBuilder.DropColumn(
                name: "FailedAtUtc",
                table: "Analyses");

            migrationBuilder.DropColumn(
                name: "StartedAtUtc",
                table: "Analyses");
        }
    }
}
