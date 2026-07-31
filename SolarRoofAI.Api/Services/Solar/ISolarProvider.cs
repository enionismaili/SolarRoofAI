namespace SolarRoofAI.Api.Services.Solar;

public interface ISolarProvider
{
    Task<SolarEstimate> EstimateAsync(double latitude, double longitude, CancellationToken ct);
}

public record SolarEstimate(
    double EstimatedKwhPerYear,
    double PeakSunHoursPerDay,
    int EstimatedPanelsFit,
    double EstimatedSystemKw,
    string Provider
);