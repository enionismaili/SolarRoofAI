using SolarRoofAI.Api.Domain;

namespace SolarRoofAI.Api.Services;

public interface IAnalysisProcessor
{
    Task ProcessAnalysisAsync(Analysis analysis, CancellationToken cT);
}