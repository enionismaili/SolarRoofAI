using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Services.Imagery;

namespace SolarRoofAI.Api.Services;

public sealed class MockAnalysisProcessor (IImageryProvider imageryProvider) : IAnalysisProcessor
{
    public async Task ProcessAnalysisAsync(Analysis analysis, CancellationToken cT)
    {
        var img = await imageryProvider.GetRoofImageryAsync(
            new ImageryRequest(analysis.Latitude, analysis.Longitude), cT);
        
        //imt.Bytes osht i zbrazet, po pipeline osht funksional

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
        
    }
}