namespace SolarRoofAI.Api.Domain;

public sealed class SolarSummary
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AnalysisId { get; set; }
    public double EstimatedKwhPerYear { get; set; }
    public double PeakSunHoursPerDay { get; set; }
    public int EstimatedPanelsFit { get; set; }
    public double EstimatedSystemKw { get; set; }
    public string Provider { get; set; } = "fake";

    /// Prodhimi vjetor per kWp, NET prej humbjeve. Null kur s'vjen prej PVGIS.
    public double? SpecificYieldKwhPerKwp { get; set; }

    /// Skenari mbi te cilin osht llogaritur: "optimum" ose "fixed".
    /// Keto kende jane te SKENARIT, jo te catise reale.
    [System.ComponentModel.DataAnnotations.MaxLength(16)]
    public string? Scenario { get; set; }

    public double? ScenarioTiltDeg { get; set; }

    /// Ne konventen e PVGIS: 0 = jug, 90 = perendim, -90 = lindje.
    public double? ScenarioPvgisAspect { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
