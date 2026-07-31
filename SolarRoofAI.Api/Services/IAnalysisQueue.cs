namespace SolarRoofAI.Api.Services;

public interface IAnalysisQueue
{
    ValueTask EnqueueAsync(Guid analysisId, CancellationToken cT = default);
    ValueTask<Guid> DequeueAsync(CancellationToken cT = default);
}