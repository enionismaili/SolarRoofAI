namespace SolarRoofAI.Api.Domain;
public class Analysis
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = "Pending";
    public string? FailureReason { get; set; }
    public List<RoofSegment> RoofSegments { get; set; } = new();
}