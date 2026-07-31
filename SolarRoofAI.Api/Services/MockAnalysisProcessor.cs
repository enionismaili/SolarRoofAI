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

        ImageryResult img;
        try
        {
            img = await imageryProvider.GetRoofImageryAsync(
                new ImageryRequest(analysis.Latitude, analysis.Longitude), cT);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not AnalysisFailureException)
        {
            throw new ImageryUnavailableException(ex.Message);
        }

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

        // ---- Modeli A: footprint-only ----
        // Pjerresia edhe orientimi mbeten TE PANJOHUR. Pa to, siperfaqja e catise
        // s'mund te vleresohet — prandaj mbetet e barabarte me gjurmen (§5.3).
        var usableM2 = footprint.FootprintAreaM2 * Math.Clamp(opt.UsableAreaFactor, 0, 1);

        analysis.RoofModel = new RoofModel
        {
            AnalysisId = analysis.Id,
            Method = RoofModelMethod.FootprintOnly,
            EstimatedRoofSurfaceAreaM2 = Math.Round(footprint.FootprintAreaM2, 2),
            UsableAreaM2 = Math.Round(usableM2, 2),
            TiltDeg = null,
            AzimuthDegNorthClockwise = null,
            Confidence = RoofModelConfidence.Low
        };

        // RoofSegments mbeten bosh me qellim: nje kontur 2D s'osht faqe catie.

        // ---- Prodhimi solar ----
        var resource = await solarProvider.GetResourceAsync(
            new SolarQuery(analysis.Latitude, analysis.Longitude), cT);
        var solar = solarEstimator.EstimateFromArea(usableM2, resource);

        analysis.SolarSummary = new SolarSummary
        {
            AnalysisId = analysis.Id,
            EstimatedKwhPerYear = solar.EstimatedKwhPerYear,
            PeakSunHoursPerDay = solar.PeakSunHoursPerDay,
            EstimatedPanelsFit = solar.EstimatedPanelsFit,
            EstimatedSystemKw = solar.EstimatedSystemKw,
            Provider = solar.Provider,
            SpecificYieldKwhPerKwp = resource?.SpecificYieldKwhPerKwp,
            Scenario = resource?.Scenario,
            ScenarioTiltDeg = resource?.TiltDeg,
            ScenarioPvgisAspect = resource?.PvgisAspect
        };

        analysis.AssumptionsJson = AnalysisNotes.ToJson(BuildAssumptions(opt, footprint, resource));
        analysis.WarningsJson = AnalysisNotes.ToJson(BuildWarnings(footprint));

        // Kodet e kushteve — keto e vendosin nese statusi behet CompletedWithWarnings.
        var codes = new List<string>();

        if (footprint.SelectionMethod == FootprintSelection.Nearest)
            codes.Add(AnalysisWarningCode.FootprintNearestMatch);

        if (resource?.SpecificYieldKwhPerKwp is not > 0)
            codes.Add(AnalysisWarningCode.SolarProviderUnavailable);

        analysis.WarningCodesJson = AnalysisNotes.ToJson(codes);
    }

    private static List<string> BuildAssumptions(
        SolarEstimationOptions opt, RoofFootprint footprint, SolarResource? resource)
    {
        var c = CultureInfo.InvariantCulture;

        var list = new List<string>
        {
            $"Poligoni i {footprint.Source} trajtohet si gjurma e catise.",
            "Modeli i catise osht 'footprint-only': pjerresia edhe orientimi mbeten te panjohur.",
            "Siperfaqja e catise osht marre e barabarte me gjurmen planimetrike, pa korrigjim per pjerresi.",
            $"Siperfaqja e instalueshme osht {(opt.UsableAreaFactor * 100).ToString("0.#", c)}% e gjurmes (setback, pengesa, orientim).",
            $"Paneli: {opt.PanelWatt.ToString(c)} W, {opt.PanelWidthM.ToString(c)} x {opt.PanelHeightM.ToString(c)} m.",
            $"Humbjet e sistemit: {opt.SystemLossesPercent.ToString(c)}%.",
        };

        if (footprint.DatasetVersion is { } v)
            list.Add($"Versioni i dataset-it te gjurmeve: {v}.");

        if (resource?.SpecificYieldKwhPerKwp is > 0)
        {
            var tilt = resource.TiltDeg?.ToString(c) ?? "?";
            var aspect = resource.PvgisAspect?.ToString(c) ?? "?";

            list.Add(resource.Scenario == PvgisScenario.Optimum
                ? $"Prodhimi osht llogaritur mbi skenarin OPTIMUM te {resource.Provider}: tilt {tilt}°, aspect {aspect}° (0=jug)."
                : $"Prodhimi osht llogaritur mbi skenar te dhene: tilt {tilt}°, aspect {aspect}° (0=jug).");
        }
        else
        {
            list.Add("Prodhimi vjetor osht llogaritur me heuristiken lokale, jo prej PVGIS.");
        }

        return list;
    }

    private static List<string> BuildWarnings(RoofFootprint footprint)
    {
        var warnings = new List<string>
        {
            "Ky osht vleresim paraprak, jo projekt inxhinierik.",
            "Faqet reale te catise s'jane segmentuar; pjerresia edhe orientimi i catise s'jane matur.",
            "Kendet e perdorura per prodhimin jane te nje skenari, jo te catise reale — prodhimi real do te jete ma i ulet nese catia s'osht e orientuar mire.",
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
