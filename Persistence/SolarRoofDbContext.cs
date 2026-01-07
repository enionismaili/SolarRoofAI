using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Domain;

namespace SolarRoofAI.Api.Persistence;

public class SolarRoofDbContext : DbContext
{
    public SolarRoofDbContext(DbContextOptions<SolarRoofDbContext> options) : base(options) { }

    public DbSet<Analysis> Analyses => Set<Analysis>();
    public DbSet<RoofSegment> RoofSegments => Set<RoofSegment>();
}