namespace SolarRoofAI.Api.Domain;
public class Analysis
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = AnalysisStatus.Pending;
    public string? FailureReason { get; set; }

    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public DateTime? FailedAtUtc { get; set; }
    public List<RoofSegment> RoofSegments { get; set; } = new();
    public SolarSummary? SolarSummary { get; set; }



    /// Object key ne R2 (p.sh. "analyses/{id}/imagery.png"). Zevendeson ImageryBytes.
    [System.ComponentModel.DataAnnotations.MaxLength(256)]
    public string? ImageryObjectKey { get; set; }

    /// LEGACY: imazhet ruheshin si BLOB ne kete kolone. S'shkruhet ma — mbahet
    /// veq qe rreshtat e vjeter te vazhdojne me u lexuar. Hiqe kur t'behet backfill.
    [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "LONGBLOB")]
    public byte[]? ImageryBytes { get; set; }

    [System.ComponentModel.DataAnnotations.MaxLength(128)]
    public string? ImageryContentType { get; set; }

    [System.ComponentModel.DataAnnotations.MaxLength(64)]
    public string? ImagerySource { get; set; }

    [System.ComponentModel.DataAnnotations.MaxLength(512)]
    public string? ImageryAttribution { get; set; }

    public DateTime? ImageryCapturedAtUtc { get; set; }
}