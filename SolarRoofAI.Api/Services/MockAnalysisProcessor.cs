using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Services.Imagery;
using SolarRoofAI.Api.Services.Solar;

namespace SolarRoofAI.Api.Services;

public sealed class MockAnalysisProcessor (
    IImageryProvider imageryProvider,
    ISolarProvider solarProvider,
    ISolarEstimator solarEstimator) : IAnalysisProcessor
{
    public async Task ProcessAnalysisAsync(Analysis analysis, CancellationToken cT)
    {
        var img = await imageryProvider.GetRoofImageryAsync(
            new ImageryRequest(analysis.Latitude, analysis.Longitude), cT);

        // Ruaje imagery në Analysis (BLOB) – më vonë mund të zhvendoset në tabelë veç ose storage.
        analysis.ImageryBytes = img.Bytes;
        analysis.ImageryContentType = img.ContentType;
        analysis.ImagerySource = img.Source;
        analysis.ImageryAttribution = img.Attribution;
        analysis.ImageryCapturedAtUtc = DateTime.UtcNow;

        //logger.LogInformation($"Loaded imagery: {img.Bytes} bytes, {img.ContentType}", img.Bytes.Length, img.ContentType);



        //simulim i punes si API call ose pune e ML-it
        await Task.Delay(TimeSpan.FromSeconds(1), cT);

        analysis.RoofSegments ??= new List<RoofSegment>();

        analysis.RoofSegments.Add(new RoofSegment
        {
            AnalysisId = analysis.Id,
            GeoJson = "{\"type\":\"Polygon\",\"coordinates\":[[[21.1655,42.6629],[21.1656,42.6629],[21.1656,42.6630],[21.1655,42.6630],[21.1655,42.6629]]]}",
            AreaM2 = 35.2,
            Confidence = 0.88
        });

        analysis.RoofSegments.Add(new RoofSegment
        {
            AnalysisId = analysis.Id,
            GeoJson = "{\"type\":\"Polygon\",\"coordinates\":[[[21.1657,42.6628],[21.1658,42.6628],[21.1658,42.6629],[21.1657,42.6629],[21.1657,42.6628]]]}",
            AreaM2 = 18.6,
            Confidence = 0.81
        });


        // Peak sun hours (per momentin po e marrim prej ni provideri fake, masanej e konfigurojme njo real
        var baseSolar = await solarProvider.EstimateAsync(analysis.Latitude, analysis.Longitude, cT);
        var peakSunHours = baseSolar.PeakSunHoursPerDay;

        var totalRoofAreaM2 = analysis.RoofSegments.Sum(s => s.AreaM2);
        var solar = solarEstimator.EstimateFromArea(totalRoofAreaM2, peakSunHours);

        analysis.SolarSummary = new SolarSummary
        {
            AnalysisId = analysis.Id,
            EstimatedKwhPerYear = solar.EstimatedKwhPerYear,
            PeakSunHoursPerDay = solar.PeakSunHoursPerDay,
            EstimatedPanelsFit = solar.EstimatedPanelsFit,
            EstimatedSystemKw = solar.EstimatedSystemKw,
            Provider = solar.Provider
        };       
    }
}