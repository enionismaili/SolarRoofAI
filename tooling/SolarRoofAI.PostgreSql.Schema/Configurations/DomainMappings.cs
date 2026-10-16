using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Domain;

namespace SolarRoofAI.PostgreSql.Schema.Configurations;

internal static class DomainMappings
{
    public static void Configure(ModelBuilder model)
    {
        var analysis = model.Entity<Analysis>();
        analysis.ToTable("Analyses");
        model.Entity<RoofSegment>().ToTable("RoofSegments");
        model.Entity<SolarSummary>().ToTable("SolarSummaries");
        model.Entity<BuildingFootprint>().ToTable("AnalysisBuildingFootprints");
        model.Entity<RoofModel>().ToTable("RoofModels");

        // Fluent mapping deliberately overrides Domain's historical MySQL annotation.
        analysis.Property(a => a.ImageryBytes).HasColumnType("bytea");
        analysis.HasMany(a => a.RoofSegments).WithOne(s => s.Analysis)
            .HasForeignKey(s => s.AnalysisId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        analysis.HasOne(a => a.SolarSummary).WithOne()
            .HasForeignKey<SolarSummary>(s => s.AnalysisId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        analysis.HasOne(a => a.BuildingFootprint).WithOne()
            .HasForeignKey<BuildingFootprint>(f => f.AnalysisId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        analysis.HasOne(a => a.RoofModel).WithOne()
            .HasForeignKey<RoofModel>(r => r.AnalysisId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        model.Entity<SolarSummary>().HasIndex(s => s.AnalysisId).IsUnique();
        model.Entity<BuildingFootprint>().HasIndex(f => f.AnalysisId).IsUnique();
        model.Entity<RoofModel>().HasIndex(r => r.AnalysisId).IsUnique();

        // Apply provider-specific scalar types to the five Domain entities only.
        // Data annotations and nullable-reference conventions retain lengths/nullability.
        foreach (var entity in model.Model.GetEntityTypes().Where(e => e.ClrType.Assembly == typeof(Analysis).Assembly).ToArray())
        {
            foreach (var property in entity.GetProperties())
            {
                var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
                var builder = model.Entity(entity.ClrType).Property(property.Name);
                if (type == typeof(Guid))
                {
                    builder.HasColumnType("uuid");
                    if (property.IsPrimaryKey()) builder.ValueGeneratedNever();
                }
                else if (type == typeof(double)) builder.HasColumnType("double precision");
                else if (type == typeof(DateTime)) builder.HasColumnType("timestamp with time zone");
                else if (type == typeof(bool)) builder.HasColumnType("boolean");
                else if (type == typeof(string) && property.GetMaxLength() is null)
                    builder.HasColumnType("text");
            }
        }
    }
}
