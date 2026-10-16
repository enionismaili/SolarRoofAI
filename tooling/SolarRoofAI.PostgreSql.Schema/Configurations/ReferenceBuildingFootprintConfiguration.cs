using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SolarRoofAI.PostgreSql.Schema.Models;

namespace SolarRoofAI.PostgreSql.Schema.Configurations;

internal sealed class ReferenceBuildingFootprintConfiguration : IEntityTypeConfiguration<ReferenceBuildingFootprint>
{
    public void Configure(EntityTypeBuilder<ReferenceBuildingFootprint> builder)
    {
        builder.ToTable("BuildingFootprints", table =>
        {
            table.HasCheckConstraint("CK_BuildingFootprints_SRID", "ST_SRID(\"Geometry\") = 4326");
            table.HasCheckConstraint("CK_BuildingFootprints_Type", "GeometryType(\"Geometry\") IN ('POLYGON', 'MULTIPOLYGON')");
            table.HasCheckConstraint("CK_BuildingFootprints_Valid", "ST_IsValid(\"Geometry\")");
            table.HasCheckConstraint("CK_BuildingFootprints_2D", "ST_NDims(\"Geometry\") = 2");
            table.HasCheckConstraint("CK_BuildingFootprints_NotEmpty", "NOT ST_IsEmpty(\"Geometry\")");
            table.HasCheckConstraint("CK_BuildingFootprints_Extent",
                "ST_XMin(Box3D(\"Geometry\")) >= -180 AND ST_XMax(Box3D(\"Geometry\")) <= 180 " +
                "AND ST_YMin(Box3D(\"Geometry\")) >= -90 AND ST_YMax(Box3D(\"Geometry\")) <= 90");
        });
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).UseIdentityByDefaultColumn();
        builder.Property(f => f.QuadKey).HasMaxLength(16).IsRequired();
        builder.Property(f => f.DatasetVersion).HasMaxLength(32);
        // No SRID typmod: geometry(Geometry,4326) silently assigns 4326 to SRID 0.
        // Database CHECKs instead enforce known CRS for EF, raw SQL and future COPY.
        builder.Property(f => f.Geometry).HasColumnType("geometry").IsRequired();
        builder.Property(f => f.FootprintAreaM2).HasColumnType("double precision");
        builder.Property(f => f.GeoJson).HasColumnType("text").IsRequired();
        builder.HasIndex(f => f.Geometry).HasMethod("gist");
        builder.HasIndex(f => f.QuadKey).HasMethod("btree");
    }
}
