using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Persistence;

namespace SolarRoofAI.Api.Services;

public sealed class AnalysisWorker(
    IAnalysisQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<AnalysisWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("AnalysisWorker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            Guid analysisId;

            try
            {
                analysisId = await queue.DequeueAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<SolarRoofDbContext>();
                var processor = scope.ServiceProvider.GetRequiredService<IAnalysisProcessor>();

                //1 tranzicion: pending -> processing
                var movedToProcessing = await db.Analyses
                    .Where(a => a.Id == analysisId && a.Status == "Pending")
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, "Processing")
                        .SetProperty(x => x.FailureReason, (string?)null),
                        stoppingToken);

                if (movedToProcessing == 0)
                {
                    //dmth osht Processing/Completed/Failed ose Deleted
                    logger.LogWarning("Analysis {AnalysisId} is not in Pending status, so it will be skipped.", analysisId);
                    continue;
                }

                //2. merre analizen mas tranzicionit (NO TRACKING, qe mos me pas problem n'SaveChanges)
                var analysis = await db.Analyses
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Id == analysisId, stoppingToken);

                if (analysis is null)
                {
                    logger.LogWarning("Analysis {AnalysisId} not found.", analysisId);
                    continue;
                }

                //3. procesimi i analizave (me shtu segmende n'tracked entities)
                await processor.ProcessAnalysisAsync(analysis, stoppingToken);

                //3.1 ruaj segmentet e gjeneruara (vetëm inserts), pa prekur Analysis entity
                var segments = analysis.RoofSegments ?? new List<RoofSegment>();
                foreach (var s in segments)
                {
                    s.AnalysisId = analysisId;
                }

                if (segments.Count > 0)
                    db.RoofSegments.AddRange(segments);

                await db.SaveChangesAsync(stoppingToken);

                //4. shkruje si completed VEQ NESE osht hala n'procesim (atomic, pa concurrency surprises)
                var movedToCompleted = await db.Analyses
                    .Where(a => a.Id == analysisId && a.Status == "Processing")
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, "Completed")
                        .SetProperty(x => x.FailureReason, (string?)null),
                        stoppingToken);

                if (movedToCompleted == 0)
                    logger.LogWarning("Analysis {AnalysisId} could not be marked Completed (status changed).", analysisId);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed processing analysis {AnalysisId}", analysisId);

                // shkruje si Failed nese kurqysh nuk e proceson
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<SolarRoofDbContext>();

                    var reason = ex.Message;
                    if (reason.Length > 800)
                        reason = reason[..800]; //shfaqe si error veq me 800 karaktere

                    await db.Analyses
                        .Where(a => a.Id == analysisId && a.Status == "Processing")
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(x => x.Status, "Failed")
                            .SetProperty(x => x.FailureReason, reason),
                            stoppingToken);                
                }
                catch { /* veq injoroje */ }
            }
        }

        logger.LogInformation("AnalysisWorker stopped.");
    }
}