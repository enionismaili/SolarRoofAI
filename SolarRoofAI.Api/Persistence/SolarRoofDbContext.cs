using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Domain;

namespace SolarRoofAI.Api.Persistence;

public class SolarRoofDbContext : DbContext
{
    public SolarRoofDbContext(DbContextOptions<SolarRoofDbContext> options) : base(options) { }

    public DbSet<Analysis> Analyses => Set<Analysis>();
    public DbSet<RoofSegment> RoofSegments => Set<RoofSegment>();
    public DbSet<SolarSummary> SolarSummaries => Set<SolarSummary>();
    public DbSet<BuildingFootprint> BuildingFootprints => Set<BuildingFootprint>();
    public DbSet<RoofModel> RoofModels => Set<RoofModel>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Analysis>()
            .HasOne(a => a.SolarSummary)
            .WithOne()
            .HasForeignKey<SolarSummary>(s => s.AnalysisId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<SolarSummary>()
            .HasIndex(s => s.AnalysisId)
            .IsUnique();

        // `BuildingFootprints` osht tabela e dataset-it te Microsoft-it (miliona rreshta,
        // e krijuar me SQL te paster). Kjo ketu osht gjurma e ZGJEDHUR per nje analize —
        // emer tjeter, perndryshe perplasen.
        modelBuilder.Entity<BuildingFootprint>()
            .ToTable("AnalysisBuildingFootprints");

        modelBuilder.Entity<Analysis>()
            .HasOne(a => a.BuildingFootprint)
            .WithOne()
            .HasForeignKey<BuildingFootprint>(f => f.AnalysisId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<BuildingFootprint>()
            .HasIndex(f => f.AnalysisId)
            .IsUnique();

        modelBuilder.Entity<Analysis>()
            .HasOne(a => a.RoofModel)
            .WithOne()
            .HasForeignKey<RoofModel>(r => r.AnalysisId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<RoofModel>()
            .HasIndex(r => r.AnalysisId)
            .IsUnique();
    }
}

