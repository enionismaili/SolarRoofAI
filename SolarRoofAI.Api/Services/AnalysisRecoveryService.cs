using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Persistence;

namespace SolarRoofAI.Api.Services;

/// Queue-ja osht in-memory: ne restart humbet. Pa kete, cdo analize `Pending` mbetet
/// jetime pergjithmone, dhe cdo `Processing` e nderprere prej nje crash-i s'del kurre
/// prej atij statusi (Retry e refuzon `Processing`).
///
/// Ne startup asnje analize s'mundet me kon realisht ne procesim, prandaj cdo rresht
/// `Processing` osht i mbetur — kthehet ne `Pending` dhe ri-vendoset ne queue.
/// Osht BackgroundService, jo IHostedService: recovery-ja S'GUXON me e bllokuar
/// startup-in. Me e pritur ate ne StartAsync do te thoshte qe nje DB e paarritshme
/// e mban app-in pa degjuar fare — edhe me EnableRetryOnFailure ajo pritje zgjat
/// minuta, jo sekonda. App-i duhet me u ngritur edhe kur DB-ja osht poshte.
public sealed class AnalysisRecoveryService(
    IServiceScopeFactory scopeFactory,
    IAnalysisQueue queue,
    ILogger<AnalysisRecoveryService> logger) : BackgroundService
{
    public async Task<int> RecoverAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SolarRoofDbContext>();

        var resetCount = await db.Analyses
            .Where(a => a.Status == AnalysisStatus.Processing)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, AnalysisStatus.Pending)
                .SetProperty(x => x.StartedAtUtc, (DateTime?)null)
                .SetProperty(x => x.FailureReason, (string?)null),
                ct);

        if (resetCount > 0)
            logger.LogWarning("{Count} analiza kane mbet ne 'Processing' — u kthyen ne 'Pending'.", resetCount);

        var pendingIds = await db.Analyses
            .Where(a => a.Status == AnalysisStatus.Pending)
            .OrderBy(a => a.CreatedAtUtc)
            .Select(a => a.Id)
            .ToListAsync(ct);

        foreach (var id in pendingIds)
            await queue.EnqueueAsync(id, ct);

        if (pendingIds.Count > 0)
            logger.LogInformation("{Count} analiza 'Pending' u ri-vendosen ne queue.", pendingIds.Count);

        return pendingIds.Count;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Ktheje kontrollin menjehere te host-i, qe Kestrel-i te filloje me degju
        // pa e pritur DB-ne.
        await Task.Yield();

        try
        {
            await RecoverAsync(stoppingToken);
        }
        catch (Exception ex)
        {
            // Nje DB e paarritshme n'startup s'guxon me e ndalu boot-in e app-it.
            logger.LogError(ex, "Recovery n'startup deshtoi; analizat 'Pending' mbesin ne pritje.");
        }
    }
}
