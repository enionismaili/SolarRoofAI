namespace SolarRoofAI.Api.Domain;

/// Modeli i catise i NXJERRE prej gjurmes, jo i matur. Ketu jetojne supozimet,
/// qe te mos futen te fshehta ne nje numer te vetem siperfaqeje.
///
/// Derisa te kete segmentim real, Method osht "footprint-only" ose
/// "heuristic-gable" edhe Confidence osht "low".
public class RoofModel
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid AnalysisId { get; set; }

    /// "footprint-only" | "heuristic-gable" | "user-supplied" | "segmented"
    [System.ComponentModel.DataAnnotations.MaxLength(32)]
    public string Method { get; set; } = RoofModelMethod.FootprintOnly;

    /// Gjurma / cos(pjerresi). Vleresim, jo matje.
    public double EstimatedRoofSurfaceAreaM2 { get; set; }

    /// Pjesa qe supozohet e instalueshme, pas orientimit edhe setback-ut.
    public double UsableAreaM2 { get; set; }

    /// Null kur s'osht e ditur. Mos e mbush me nje supozim pa e shenu ne Assumptions.
    public double? TiltDeg { get; set; }

    /// Konventa e brendshme: 0° = veri, ne kahje orare. Adapter-i i PVGIS e konverton.
    public double? AzimuthDegNorthClockwise { get; set; }

    [System.ComponentModel.DataAnnotations.MaxLength(16)]
    public string Confidence { get; set; } = RoofModelConfidence.Low;
}

public static class RoofModelMethod
{
    public const string FootprintOnly = "footprint-only";
    public const string HeuristicGable = "heuristic-gable";
    public const string UserSupplied = "user-supplied";
    public const string Segmented = "segmented";
}

public static class RoofModelConfidence
{
    public const string Low = "low";
    public const string Medium = "medium";
    public const string High = "high";
}

/// Si osht nxjerre numri i paneleve. §5.6: heuristika lejohet, po duhet deklaruar.
public static class PanelCountMethod
{
    public const string AreaHeuristic = "area-heuristic";
    public const string PolygonPacking = "polygon-packing";
}
