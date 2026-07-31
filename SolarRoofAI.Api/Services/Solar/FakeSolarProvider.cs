namespace SolarRoofAI.Api.Services.Solar;

public sealed class FakeSolarProvider : ISolarProvider
{
    public Task<SolarEstimate> EstimateAsync(double latitude, double longitude, CancellationToken ct)
    {
        // Dummy values – vetëm për pipeline/arkitekturë
        var estimate = new SolarEstimate(
            EstimatedKwhPerYear: 6200,
            PeakSunHoursPerDay: 4.2,
            EstimatedPanelsFit: 10,
            EstimatedSystemKw: 4.0,
            Provider: "fake"
        );

        return Task.FromResult(estimate);
    }
}