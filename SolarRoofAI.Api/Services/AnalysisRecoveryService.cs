using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Persistence;

namespace SolarRoofAI.Api.Services;

/// Pending rows are durable work. Only expired Processing leases may be reclaimed.
/// All instances may run this sweep; atomic worker claims choose a single owner.
public sealed class AnalysisRecoveryService(
    IServiceScopeFactory scopeFactory,
    IAnalysisQueue queue,
    ILogger<AnalysisRecoveryService> logger) : BackgroundService
{
    public static readonly TimeSpan ProcessingTimeout = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(30);

    public async Task<int> RecoverAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SolarRoofDbContext>();
        var cutoff = DateTime.UtcNow - LeaseDuration;
        var revision = Guid.NewGuid();
        var resetCount = await db.Analyses
            .Where(a => a.Status == AnalysisStatus.Processing &&
                (a.StartedAtUtc == null || a.StartedAtUtc < cutoff))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, AnalysisStatus.Pending)
                .SetProperty(x => x.Revision, revision)
                .SetProperty(x => x.StartedAtUtc, (DateTime?)null)
                .SetProperty(x => x.CompletedAtUtc, (DateTime?)null)
                .SetProperty(x => x.FailedAtUtc, (DateTime?)null)
                .SetProperty(x => x.FailureReason, (string?)null)
                .SetProperty(x => x.FailureCode, (string?)null)
                .SetProperty(x => x.FailureRetryable, (bool?)null), ct);
        if (resetCount > 0)
            logger.LogWarning("Recovered {Count} expired analysis leases.", resetCount);

        // Repeated sweeps drain a backlog without loading the entire table.
        var pendingIds = await db.Analyses.AsNoTracking()
            .Where(a => a.Status == AnalysisStatus.Pending)
            .OrderBy(a => a.CreatedAtUtc).ThenBy(a => a.Id)
            .Select(a => a.Id).Take(1024).ToListAsync(ct);
        foreach (var id in pendingIds) await queue.EnqueueAsync(id, ct);
        return pendingIds.Count;
    }

    internal TimeSpan SweepDelay { get; init; } = SweepInterval;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RecoverAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Recovery failed; the next sweep will retry."); }
            try { await Task.Delay(SweepDelay, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
