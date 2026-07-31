using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SolarRoofAI.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddAnalysisImageryBlob : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ImageryAttribution",
                table: "Analyses",
                type: "varchar(512)",
                maxLength: 512,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<byte[]>(
                name: "ImageryBytes",
                table: "Analyses",
                type: "LONGBLOB",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ImageryCapturedAtUtc",
                table: "Analyses",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImageryContentType",
                table: "Analyses",
                type: "varchar(128)",
                maxLength: 128,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ImagerySource",
                table: "Analyses",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ImageryAttribution",
                table: "Analyses");

            migrationBuilder.DropColumn(
                name: "ImageryBytes",
                table: "Analyses");

            migrationBuilder.DropColumn(
                name: "ImageryCapturedAtUtc",
                table: "Analyses");

            migrationBuilder.DropColumn(
                name: "ImageryContentType",
                table: "Analyses");

            migrationBuilder.DropColumn(
                name: "ImagerySource",
                table: "Analyses");
        }
    }
}
