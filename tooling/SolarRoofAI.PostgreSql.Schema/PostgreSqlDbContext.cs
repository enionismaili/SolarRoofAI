using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.PostgreSql.Schema.Configurations;
using SolarRoofAI.PostgreSql.Schema.Models;

namespace SolarRoofAI.PostgreSql.Schema;

public sealed class PostgreSqlDbContext(DbContextOptions<PostgreSqlDbContext> options) : DbContext(options)
{
    public DbSet<Analysis> Analyses => Set<Analysis>();
    public DbSet<RoofSegment> RoofSegments => Set<RoofSegment>();
    public DbSet<SolarSummary> SolarSummaries => Set<SolarSummary>();
    public DbSet<BuildingFootprint> AnalysisBuildingFootprints => Set<BuildingFootprint>();
    public DbSet<RoofModel> RoofModels => Set<RoofModel>();
    public DbSet<ReferenceBuildingFootprint> BuildingFootprints => Set<ReferenceBuildingFootprint>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("postgis");
        DomainMappings.Configure(modelBuilder);
        modelBuilder.ApplyConfiguration(new ReferenceBuildingFootprintConfiguration());
    }
}
