namespace SolarRoofAI.Api.Services.Solar;

/// Perdoret kur Pvgis:Enabled osht false — dev offline ose teste.
/// S'jep SpecificYield, keshtu qe SolarEstimator bie ne heuristiken e vet.
public sealed class FakeSolarProvider : ISolarProvider
{
    public Task<SolarResource?> GetResourceAsync(double latitude, double longitude, CancellationToken ct) =>
        Task.FromResult<SolarResource?>(new SolarResource(
            PeakSunHoursPerDay: 4.2,
            SpecificYieldKwhPerKwp: null,
            Provider: "fake"));
}
