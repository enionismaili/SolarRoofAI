using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SolarRoofAI.PostgreSql.Schema.Migrations
{
    /// <inheritdoc />
    public partial class AddAnalysisRevision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "Revision",
                table: "Analyses",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // The default is only for rows that already exist. A new row must bring its own.
            migrationBuilder.Sql("""ALTER TABLE "Analyses" ALTER COLUMN "Revision" DROP DEFAULT;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Revision",
                table: "Analyses");
        }
    }
}
