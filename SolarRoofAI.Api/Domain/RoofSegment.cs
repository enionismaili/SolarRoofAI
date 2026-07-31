namespace SolarRoofAI.Api.Domain;
public class RoofSegment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AnalysisId { get; set; }
    public Analysis Analysis { get; set; } = default!;
    public string GeoJson {get; set; } = default!;
    public double AreaM2 { get; set; }
    public double Confidence { get; set; }
}