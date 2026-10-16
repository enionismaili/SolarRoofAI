using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SolarRoofAI.Api.Services;

namespace SolarRoofAI.IntegrationTests;

// Exercise the real HTTP pipeline in TestServer. External services never run.
internal sealed class ApiFactory : WebApplicationFactory<Program>
{
    internal const string ApiKey = "integration-test-only-key";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("ConnectionStrings:DefaultConnection",
            "Server=127.0.0.1;Port=1;Database=unused;User=unused;Password=unused");
        builder.UseSetting("Auth:Enabled", "true");
        builder.UseSetting("Auth:HeaderName", "X-API-Key");
        builder.UseSetting("Auth:ApiKeys:0", ApiKey);
        builder.UseSetting("RateLimit:Enabled", "false");
        builder.UseSetting("Mapbox:Enabled", "false");
        builder.UseSetting("Pvgis:Enabled", "false");
        builder.UseSetting("Footprints:Enabled", "false");
        builder.UseSetting("R2:AccountId", "");
        builder.UseSetting("R2:AccessKeyId", "");
        builder.UseSetting("R2:SecretAccessKey", "");
        builder.ConfigureServices(services =>
        {
            // The worker/recovery query the real DB on startup; exclude only those services.
            foreach (var service in services.Where(s => s.ServiceType == typeof(IHostedService) &&
                (s.ImplementationType == typeof(AnalysisWorker) ||
                 s.ImplementationType == typeof(AnalysisRecoveryService))).ToArray())
                services.Remove(service);
        });
    }
}
