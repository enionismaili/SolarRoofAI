namespace SolarRoofAI.Api.Domain;

/// Konturi 2D i ndertesës, ashtu si vjen prej dataset-it. Koncept i ndare prej
/// RoofSegment me qellim: kjo osht gjurma planimetrike e ndertesës, JO nje faqe
/// catie. S'jep as pjerresi, as azimut, as pengesa, as hijezim.
///
/// RoofSegment i mbetet gjeometrise reale te faqeve te catise — ose e vizatuar
/// prej perdoruesit, ose e nxjerre prej segmentimit, kur te implementohet.
public class BuildingFootprint
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid AnalysisId { get; set; }

    /// Poligoni i papërpunuar, si osht ne dataset.
    public string GeoJson { get; set; } = "";

    /// Siperfaqja PLANIMETRIKE ne m². Pa asnje korrigjim per pjerresi.
    public double FootprintAreaM2 { get; set; }

    [System.ComponentModel.DataAnnotations.MaxLength(64)]
    public string Source { get; set; } = "";

    /// Versioni i dataset-it, p.sh. "2026-02-03". Rezultatet duhet me kon te ripërsëritshme.
    [System.ComponentModel.DataAnnotations.MaxLength(32)]
    public string? DatasetVersion { get; set; }

    /// "point-contained" ose "nearest".
    [System.ComponentModel.DataAnnotations.MaxLength(32)]
    public string SelectionMethod { get; set; } = "";

    /// 0 kur pika bie brenda gjurmes.
    public double MatchDistanceM { get; set; }

    /// Besueshmeria e PERZGJEDHJES se ndertesës — jo e gjeometrise se catise.
    public double SelectionConfidence { get; set; }
}
