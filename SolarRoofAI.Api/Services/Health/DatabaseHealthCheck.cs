using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SolarRoofAI.Api.Persistence;

namespace SolarRoofAI.Api.Services.Health;

/// Readiness: a arrihet DB-ja. Liveness matet vec — app-i mund te jete gjalle
/// edhe kur DB-ja osht poshte, edhe s'duhet ri-startuar per ate.
public sealed class DatabaseHealthCheck(SolarRoofDbContext dbContext) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            // Timeout i shkurter: nje probe s'guxon me u varur sa retry-t e Pomelo-s.
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(3));

            return await dbContext.Database.CanConnectAsync(cts.Token)
                ? HealthCheckResult.Healthy("Databaza osht e arritshme.")
                : HealthCheckResult.Unhealthy("Databaza s'pergjigjet.");
        }
        catch (Exception ex)
        {
            // Mesazhi i brendshem s'del jashte; endpoint-i kthen veq statusin.
            return HealthCheckResult.Unhealthy("Databaza s'pergjigjet.", ex);
        }
    }
}
