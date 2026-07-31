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
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

