namespace SolarRoofAI.Api.Domain;
public class Analysis
{
    public Guid Id { get; set; } = Guid.NewGuid();
    // Changes on every mutation; also identifies the worker attempt that owns a lease.
    [System.ComponentModel.DataAnnotations.ConcurrencyCheck]
    public Guid Revision { get; set; } = Guid.NewGuid();

    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = AnalysisStatus.Pending;
    /// Mesazh i sigurt publik. Kurre ex.Message i paperpunuar — §10.
    public string? FailureReason { get; set; }

    /// Kod i lexueshem prej makines, prej AnalysisFailureCode.
    [System.ComponentModel.DataAnnotations.MaxLength(64)]
    public string? FailureCode { get; set; }

    /// A ka kuptim nje retry pa nderhyrje.
    public bool? FailureRetryable { get; set; }

    /// Kodet e kushteve qe ia ulen besueshmerine, si JSON array.
    /// Nese s'osht bosh, statusi behet CompletedWithWarnings.
    public string? WarningCodesJson { get; set; }

    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public DateTime? FailedAtUtc { get; set; }
    /// Faqet REALE te catise: te vizatuara prej perdoruesit ose te segmentuara.
    /// Gjurma 2D e ndertesës NUK shkon ketu — shih BuildingFootprint.
    public List<RoofSegment> RoofSegments { get; set; } = new();

    /// Konturi 2D i ndertesës prej dataset-it.
    public BuildingFootprint? BuildingFootprint { get; set; }

    /// Modeli i nxjerre i catise, me metoden edhe besueshmerine e vet.
    public RoofModel? RoofModel { get; set; }

    public SolarSummary? SolarSummary { get; set; }

    /// Supozimet mbi te cilat qendron rezultati, si JSON array. Nje vleresim pa
    /// supozimet e tij osht ma mashtrues se sa nje mungese rezultati.
    public string? AssumptionsJson { get; set; }

    /// Paralajmerimet, si JSON array.
    public string? WarningsJson { get; set; }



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