using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace SolarRoofAI.Api.Persistence;

/// Perdoret VEQ prej `dotnet ef` (migrations/scaffolding), kurre ne runtime.
///
/// Lexon te njejtin konfigurim si app-i (appsettings + user-secrets + env vars), keshtu qe
/// `dotnet ef database update` shkon te E NJEJTA DB si app-i. Nese connection string mungon,
/// perdor nje placeholder — mjafton per `migrations add`, qe s'ka nevoje per DB te gjalle.
public sealed class SolarRoofDbContextFactory : IDesignTimeDbContextFactory<SolarRoofDbContext>
{
    private const string DesignTimePlaceholder =
        "Server=localhost;Port=3306;Database=solarroof_designtime;User=root;Password=;";

    public SolarRoofDbContext CreateDbContext(string[] args)
    {
        var config = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddUserSecrets<SolarRoofDbContextFactory>(optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = config.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Console.WriteLine("[design-time] ConnectionStrings:DefaultConnection mungon — po perdoret placeholder. " +
                              "'migrations add' punon; 'database update' JO.");
            connectionString = DesignTimePlaceholder;
        }

        var serverVersion = ServerVersion.Parse(
            config.GetValue<string>("Database:ServerVersion") ?? "8.0.36-mysql");

        var options = new DbContextOptionsBuilder<SolarRoofDbContext>()
            .UseMySql(connectionString, serverVersion)
            .Options;

        return new SolarRoofDbContext(options);
    }
}
