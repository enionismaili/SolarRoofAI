using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SolarRoofAI.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddImageryObjectKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ImageryObjectKey",
                table: "Analyses",
                type: "varchar(256)",
                maxLength: 256,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ImageryObjectKey",
                table: "Analyses");
        }
    }
}
