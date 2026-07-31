using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Domain;

namespace SolarRoofAI.Api.Persistence;

public class SolarRoofDbContext : DbContext
{
    public SolarRoofDbContext(DbContextOptions<SolarRoofDbContext> options) : base(options) { }

    public DbSet<Analysis> Analyses => Set<Analysis>();
    public DbSet<RoofSegment> RoofSegments => Set<RoofSegment>();
    public DbSet<SolarSummary> SolarSummaries => Set<SolarSummary>();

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
    }
}

