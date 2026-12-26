using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Persistence;
using SolarRoofAI.Api.Services.Storage;

namespace SolarRoofAI.Api.Services;

public sealed class AnalysisWorker(
    IAnalysisQueue queue,
    IServiceScopeFactory scopeFactory,
    IImageryStore imageryStore,
    IAnalysisEventHub events,
    ILogger<AnalysisWorker> logger) : BackgroundService
{
    internal TimeSpan ProcessingTimeLimit { get; init; } = AnalysisRecoveryService.ProcessingTimeout;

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

            var attemptId = Guid.NewGuid();
            using var processing = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            processing.CancelAfter(ProcessingTimeLimit);
            var processToken = processing.Token;
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<SolarRoofDbContext>();
                var processor = scope.ServiceProvider.GetRequiredService<IAnalysisProcessor>();

                //1 tranzicion: pending -> processing
                var movedToProcessing = await db.Analyses
                    .Where(a => a.Id == analysisId && a.Status == AnalysisStatus.Pending)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, AnalysisStatus.Processing)
                        .SetProperty(x => x.Revision, attemptId)
                        .SetProperty(x => x.FailureCode, (string?)null)
                        .SetProperty(x => x.FailureRetryable, (bool?)null)
                        .SetProperty(x => x.StartedAtUtc, DateTime.UtcNow)
                        .SetProperty(x => x.CompletedAtUtc, (DateTime?)null)
                        .SetProperty(x => x.FailedAtUtc, (DateTime?)null)
                        .SetProperty(x => x.FailureReason, (string?)null),
                        processToken);

                if (movedToProcessing == 0)
                {
                    //dmth osht Processing/Completed/Failed ose Deleted
                    logger.LogWarning("Analysis {AnalysisId} is not in Pending status, so it will be skipped.", analysisId);
                    continue;
                }

                Publish(analysisId, "processing", "Analiza filloi.", 10);

                //2. merre analizen mas tranzicionit (NO TRACKING, qe mos me pas problem n'SaveChanges)
                var analysis = await db.Analyses
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Id == analysisId && a.Revision == attemptId, processToken);

                if (analysis is null)
                {
                    logger.LogWarning("Analysis {AnalysisId} not found.", analysisId);
                    continue;
                }

                //3. procesimi i analizave (me shtu segmente n'tracked entities)
                Publish(analysisId, "progress", "Po detektohen segmentet e catise.", 40);
                await processor.ProcessAnalysisAsync(analysis, processToken).WaitAsync(processToken);
                processToken.ThrowIfCancellationRequested();

                //3.1 ngarko imagery ne object store, ne DB ruhet veq key-i
                if (analysis.ImageryBytes is null || analysis.ImageryBytes.Length == 0)
                    throw new InvalidOperationException("Imagery provider returned empty bytes.");

                if (string.IsNullOrWhiteSpace(analysis.ImageryContentType))
                    analysis.ImageryContentType = "application/octet-stream";

                // Upload PARA transaksionit. Nese tx-i bon rollback, mbetet ni objekt orphan ne R2,
                // qe osht ma mire se ni rresht ne DB qe pikon te nje objekt qe s'ekziston.
                // Attempt-specific keys prevent a late upload from overwriting a newer result.
                Publish(analysisId, "progress", "Po ruhet imagery.", 70);

                var imageryObjectKey = await imageryStore.PutAsync(
                    analysisId, analysis.ImageryBytes, analysis.ImageryContentType!, processToken, attemptId);

                // DB writes + status completion duhet me kon atomic, po MySqlRetryingExecutionStrategy duhet me kon aktiv
                // user transactions inside the execution strategy.
                var completedRevision = Guid.NewGuid();
                var strategy = db.Database.CreateExecutionStrategy();
                await strategy.ExecuteAsync(async () =>
                {
                    db.ChangeTracker.Clear();
                    await using var tx = await db.Database.BeginTransactionAsync(processToken);

                    var imageryUpdated = await db.Analyses
                        .Where(a => a.Id == analysisId && a.Status == AnalysisStatus.Processing && a.Revision == attemptId)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(x => x.ImageryObjectKey, imageryObjectKey)
                            .SetProperty(x => x.ImageryContentType, analysis.ImageryContentType)
                            .SetProperty(x => x.ImagerySource, analysis.ImagerySource)
                            .SetProperty(x => x.ImageryAttribution, analysis.ImageryAttribution)
                            .SetProperty(x => x.ImageryCapturedAtUtc, analysis.ImageryCapturedAtUtc),
                            processToken);

                    if (imageryUpdated == 0)
                    {
                        logger.LogWarning("Imagery for Analysis {AnalysisId} was not persisted (status changed).", analysisId);
                        await tx.RollbackAsync(processToken);
                        return;
                    }

                    // duhet me u siguru qe retries jon t'sigurta, kshtu qe fshije naj output paraprak nese para se me e shtu njo t'ri
                    await db.RoofSegments
                        .Where(s => s.AnalysisId == analysisId)
                        .ExecuteDeleteAsync(processToken);

                    await db.SolarSummaries
                        .Where(s => s.AnalysisId == analysisId)
                        .ExecuteDeleteAsync(processToken);

                    await db.BuildingFootprints
                        .Where(f => f.AnalysisId == analysisId)
                        .ExecuteDeleteAsync(processToken);

                    await db.RoofModels
                        .Where(r => r.AnalysisId == analysisId)
                        .ExecuteDeleteAsync(processToken);

                    //3.2 ruj segmentet e gjeneruara (veq inserts), pa e prek Analysis entity
                    var segments = analysis.RoofSegments ?? new List<RoofSegment>();
                    foreach (var s in segments)
                    {
                        s.AnalysisId = analysisId;
                    }

                    if (segments.Count > 0)
                        db.RoofSegments.AddRange(segments);

                    if (analysis.BuildingFootprint is not null)
                    {
                        analysis.BuildingFootprint.AnalysisId = analysisId;
                        db.BuildingFootprints.Add(analysis.BuildingFootprint);
                    }

                    if (analysis.RoofModel is not null)
                    {
                        analysis.RoofModel.AnalysisId = analysisId;
                        db.RoofModels.Add(analysis.RoofModel);
                    }

                    if (analysis.SolarSummary is not null)
                    {
                        analysis.SolarSummary.AnalysisId = analysisId;
                        db.SolarSummaries.Add(analysis.SolarSummary);
                    }

                    await db.Analyses
                        .Where(a => a.Id == analysisId && a.Revision == attemptId)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(x => x.AssumptionsJson, analysis.AssumptionsJson)
                            .SetProperty(x => x.WarningsJson, analysis.WarningsJson)
                            .SetProperty(x => x.WarningCodesJson, analysis.WarningCodesJson),
                            processToken);

                    await db.SaveChangesAsync(processToken);

                    //4. shkruje si completed VEQ NESE osht hala n'procesim (atomic, pa concurrency surprises)
                    // Kushtet qe ia ulen besueshmerine e bejne CompletedWithWarnings, jo Completed.
                    var finalStatus = AnalysisNotes.FromJson(analysis.WarningCodesJson).Count > 0
                        ? AnalysisStatus.CompletedWithWarnings
                        : AnalysisStatus.Completed;

                    var movedToCompleted = await db.Analyses
                        .Where(a => a.Id == analysisId && a.Status == AnalysisStatus.Processing && a.Revision == attemptId)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(x => x.Status, finalStatus)
                            .SetProperty(x => x.Revision, completedRevision)
                            .SetProperty(x => x.CompletedAtUtc, DateTime.UtcNow)
                            .SetProperty(x => x.FailedAtUtc, (DateTime?)null)
                            .SetProperty(x => x.FailureReason, (string?)null)
                            .SetProperty(x => x.FailureCode, (string?)null)
                            .SetProperty(x => x.FailureRetryable, (bool?)null),
                            processToken);

                    if (movedToCompleted == 0)
                    {
                        logger.LogWarning("Analysis {AnalysisId} could not be marked Completed (status changed).", analysisId);
                        await tx.RollbackAsync(processToken);
                        return;
                    }

                    await tx.CommitAsync(processToken);

                    Publish(analysisId, "completed", "Analiza perfundoi me sukses.", 100);
                });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed processing analysis {AnalysisId}", analysisId);

                // Shutdown leaves the lease for recovery; do not label an interrupted job failed.
                if (stoppingToken.IsCancellationRequested)
                    break;

                // shkruje si Failed nese kurqysh nuk e proceson
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<SolarRoofDbContext>();

                    // §10: klienti merr kod + mesazh te sigurt. Diagnostika mbetet ne log.
                    var failure = ex as AnalysisFailureException;

                    var code = failure?.Code ?? (processing.IsCancellationRequested
                        ? AnalysisFailureCode.AnalysisTimedOut : AnalysisFailureCode.UnexpectedError);
                    var retryable = failure?.Retryable ?? true;

                    var reason = failure?.PublicMessage
                        ?? "Analiza deshtoi per nje arsye te brendshme. Provo perseri ma vone.";

                    if (reason.Length > 800)
                        reason = reason[..800];

                    var failedRevision = Guid.NewGuid();
                    var failed = await db.Analyses
                        .Where(a => a.Id == analysisId && a.Status == AnalysisStatus.Processing && a.Revision == attemptId)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(x => x.Status, AnalysisStatus.Failed)
                            .SetProperty(x => x.Revision, failedRevision)
                            .SetProperty(x => x.FailureCode, code)
                            .SetProperty(x => x.FailureRetryable, (bool?)retryable)
                            .SetProperty(x => x.FailedAtUtc, DateTime.UtcNow)
                            .SetProperty(x => x.CompletedAtUtc, (DateTime?)null)
                            .SetProperty(x => x.FailureReason, reason),
                            stoppingToken);

                    if (failed > 0) Publish(analysisId, "failed", reason, null);
                }
                catch { /* veq injoroje */ }
            }
            finally
            {
                // Mbylle stream-in ne cdo dalje: edhe kur shkrimi n'DB deshtoi, edhe kur analiza
                // u anulua ose u fshi nderkohe. Perndryshe klienti SSE rri i varur.
                events.Complete(analysisId);
            }
        }

        logger.LogInformation("AnalysisWorker stopped.");
    }

    private void Publish(Guid analysisId, string type, string message, int? progressPercent) =>
        events.Publish(analysisId, new AnalysisProgressEvent(type, message, progressPercent, DateTime.UtcNow));
}