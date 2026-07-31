using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SolarRoofAI.Api.Migrations
{
    /// <summary>
    /// Gjurmet e ndertesave (Microsoft Global ML Building Footprints).
    ///
    /// Tabela s'osht entitet EF: do te kerkonte NetTopologySuite, edhe Pomelo osht
    /// i lidhur me EF Core 9. Krijohet edhe pyetet me SQL te paster.
    ///
    /// PA kolone GEOMETRY edhe PA SPATIAL INDEX me qellim. Serveri osht MariaDB
    /// 10.2, ku skanimi i indeksit hapesinor te InnoDB deshton me
    /// "Update locks cannot be acquired during a READ UNCOMMITTED transaction"
    /// edhe kur sesioni osht REPEATABLE-READ. Ne vend te tij ruhet kutia kufizuese
    /// si kater DOUBLE me indeks te zakonshem B-tree; perputhja e sakte
    /// point-in-polygon bahet ne C# (FootprintGeometry), qe osht e testuar.
    ///
    /// Perfitim anesor: e njejta skeme punon njesoj ne MySQL edhe MariaDB.
    /// </summary>
    public partial class AddBuildingFootprints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE IF NOT EXISTS `BuildingFootprints` (
                    `Id`              BIGINT       NOT NULL AUTO_INCREMENT,
                    `QuadKey`         VARCHAR(16)  NOT NULL,
                    `DatasetVersion`  VARCHAR(32)  NULL,
                    `MinLon`          DOUBLE       NOT NULL,
                    `MinLat`          DOUBLE       NOT NULL,
                    `MaxLon`          DOUBLE       NOT NULL,
                    `MaxLat`          DOUBLE       NOT NULL,
                    `GeoJson`         TEXT         NOT NULL,
                    `FootprintAreaM2` DOUBLE       NOT NULL,
                    PRIMARY KEY (`Id`),
                    INDEX `IX_BuildingFootprints_Bbox` (`MinLon`, `MinLat`),
                    INDEX `IX_BuildingFootprints_QuadKey` (`QuadKey`)
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE IF EXISTS `BuildingFootprints`;");
        }
    }
}
