using System.Globalization;
using Microsoft.Extensions.Options;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Services.Geometry;
using SolarRoofAI.Api.Services.Imagery;
using SolarRoofAI.Api.Services.Solar;

namespace SolarRoofAI.Api.Services;

/// Pipeline determinist: imagery -> gjurma e ndertesës -> model catie -> PVGIS.
///
/// Asnje hap ketu s'prodhon segmente reale catie. Gjurma ruhet si
/// BuildingFootprint edhe vleresimi si RoofModel, me metoden, supozimet edhe
/// besueshmerine e veta. RoofSegments mbeten bosh derisa te kete segmentim
/// real ose vizatim prej perdoruesit.
public sealed class MockAnalysisProcessor (
    IImageryProvider imageryProvider,
    IRoofGeometryProvider geometryProvider,
    ISolarProvider solarProvider,
    ISolarEstimator solarEstimator,
    IOptions<SolarEstimationOptions> solarOptions) : IAnalysisProcessor
{
    public async Task ProcessAnalysisAsync(Analysis analysis, CancellationToken cT)
    {
        var opt = solarOptions.Value;

        var img = await imageryProvider.GetRoofImageryAsync(
            new ImageryRequest(analysis.Latitude, analysis.Longitude), cT);

        analysis.ImageryBytes = img.Bytes;
        analysis.ImageryContentType = img.ContentType;
        analysis.ImagerySource = img.Source;
        analysis.ImageryAttribution = img.Attribution;
        analysis.ImageryCapturedAtUtc = DateTime.UtcNow;

        // ---- Gjurma e ndertesës ----
        var footprint = await geometryProvider.GetFootprintAsync(
            analysis.Latitude, analysis.Longitude, cT);

        if (footprint is null)
            throw new BuildingNotFoundException(analysis.Latitude, analysis.Longitude);

        analysis.BuildingFootprint = new BuildingFootprint
        {
            AnalysisId = analysis.Id,
            GeoJson = footprint.GeoJson,
            FootprintAreaM2 = Math.Round(footprint.FootprintAreaM2, 2),
            Source = footprint.Source,
            DatasetVersion = footprint.DatasetVersion,
            SelectionMethod = footprint.SelectionMethod,
            MatchDistanceM = Math.Round(footprint.MatchDistanceM, 2),
            SelectionConfidence = Math.Round(
                Math.Clamp(1.0 - footprint.MatchDistanceM / 50.0, 0.1, 1.0), 2)
        };

        // ---- Modeli i catise (i nxjerre, jo i matur) ----
        var roofSurfaceM2 = opt.RoofSurfaceFromFootprint(footprint.FootprintAreaM2);
        var usableM2 = roofSurfaceM2 * Math.Clamp(opt.WellOrientedFraction, 0, 1);

        analysis.RoofModel = new RoofModel
        {
            AnalysisId = analysis.Id,
            Method = RoofModelMethod.HeuristicGable,
            EstimatedRoofSurfaceAreaM2 = Math.Round(roofSurfaceM2, 2),
            UsableAreaM2 = Math.Round(usableM2, 2),
            TiltDeg = opt.AssumedPitchDegrees,
            AzimuthDegNorthClockwise = opt.AssumedAzimuthNorthClockwise,
            Confidence = RoofModelConfidence.Low
        };

        // RoofSegments mbeten bosh me qellim: nje kontur 2D s'osht faqe catie.

        // ---- Prodhimi solar ----
        var resource = await solarProvider.GetResourceAsync(analysis.Latitude, analysis.Longitude, cT);
        var solar = solarEstimator.EstimateFromArea(usableM2, resource);

        analysis.SolarSummary = new SolarSummary
        {
            AnalysisId = analysis.Id,
            EstimatedKwhPerYear = solar.EstimatedKwhPerYear,
            PeakSunHoursPerDay = solar.PeakSunHoursPerDay,
            EstimatedPanelsFit = solar.EstimatedPanelsFit,
            EstimatedSystemKw = solar.EstimatedSystemKw,
            Provider = solar.Provider
        };

        analysis.AssumptionsJson = AnalysisNotes.ToJson(BuildAssumptions(opt, footprint, resource));
        analysis.WarningsJson = AnalysisNotes.ToJson(BuildWarnings(footprint));
    }

    private static List<string> BuildAssumptions(
        SolarEstimationOptions opt, RoofFootprint footprint, SolarResource? resource)
    {
        var c = CultureInfo.InvariantCulture;

        var list = new List<string>
        {
            $"Poligoni i {footprint.Source} trajtohet si gjurma e catise.",
            $"Pjerresia e catise osht supozuar {opt.AssumedPitchDegrees.ToString(c)}°; s'osht matur.",
            $"Azimuti osht supozuar {opt.AssumedAzimuthNorthClockwise.ToString(c)}° (0=veri, orar); s'osht matur.",
            $"Vetem {(opt.WellOrientedFraction * 100).ToString("0.#", c)}% e siperfaqes se catise osht marre si e orientuar mire.",
            $"Siperfaqja e instalueshme osht {(opt.UsableAreaFactor * 100).ToString("0.#", c)}% e asaj te orientuar mire.",
            $"Paneli: {opt.PanelWatt.ToString(c)} W, {opt.PanelWidthM.ToString(c)} x {opt.PanelHeightM.ToString(c)} m.",
            $"Humbjet e sistemit: {opt.SystemLossesPercent.ToString(c)}%.",
        };

        if (footprint.DatasetVersion is { } v)
            list.Add($"Versioni i dataset-it te gjurmeve: {v}.");

        list.Add(resource?.SpecificYieldKwhPerKwp is > 0
            ? $"Prodhimi vjetor vjen prej {resource.Provider} per kete pjerresi edhe azimut."
            : "Prodhimi vjetor osht llogaritur me heuristiken lokale, jo prej PVGIS.");

        return list;
    }

    private static List<string> BuildWarnings(RoofFootprint footprint)
    {
        var warnings = new List<string>
        {
            "Ky osht vleresim paraprak, jo projekt inxhinierik.",
            "Faqet reale te catise s'jane segmentuar; pjerresia edhe azimuti jane supozime.",
            "Oxhaqet, dritaret e catise edhe pengesat tjera s'jane zbuluar.",
            "Hijezimi prej ndertesave ose pemeve s'osht modeluar.",
            $"Numri i paneleve osht nxjerre me metoden '{PanelCountMethod.AreaHeuristic}', pa panel packing gjeometrik.",
        };

        if (footprint.SelectionMethod == FootprintSelection.Nearest)
        {
            warnings.Add(string.Create(CultureInfo.InvariantCulture,
                $"Pika s'ra brenda asnje ndertese; osht marre ma e afërta, {footprint.MatchDistanceM:F1} m larg. Verifikoje vizualisht."));
        }

        return warnings;
    }
}

/// Gabim me kod te lexueshem prej makines, qe API-ja te mos ekspozoje ex.Message.
public sealed class BuildingNotFoundException(double latitude, double longitude)
    : Exception(string.Create(CultureInfo.InvariantCulture,
        $"S'u gjet gjurme ndertese per ({latitude},{longitude})."))
{
    public const string Code = "BuildingNotFound";
}
