namespace SolarRoofAI.Api.Contracts;

public record CreateAnalysisRequest(double Latitude, double Longitude);

public record AnalysisListItem
(
    Guid Id,
    double Latitude,
    double Longitude,
    DateTime CreatedAtUtc,
    string Status,
    int SegmentsCount
);

public record RoofSegmentDto
(
    Guid Id,
    string GeoJson,
    double AreaM2,
    double Confidence
);

/// Konturi 2D i ndertesës. I ndare prej RoofSegmentDto me qellim — shih Domain/BuildingFootprint.
public record BuildingFootprintDto
(
    string GeoJson,
    double FootprintAreaM2,
    string Source,
    string? DatasetVersion,
    string SelectionMethod,
    double MatchDistanceM,
    double SelectionConfidence
);

/// Vleresimi i nxjerre, me metoden e vet. Tilt/Azimuth jane null kur s'jane te ditur.
public record RoofModelDto
(
    string Method,
    double EstimatedRoofSurfaceAreaM2,
    double UsableAreaM2,
    double? TiltDeg,
    double? AzimuthDegNorthClockwise,
    string Confidence
);

public record AnalysisDetailsDto
(
    Guid Id,
    double Latitude,
    double Longitude,
    DateTime CreatedAtUtc,
    string Status,
    string? FailureReason,
    string? FailureCode,
    bool? FailureRetryable,
    List<string> WarningCodes,
    SolarSummaryDto? SolarSummary,
    List<RoofSegmentDto> RoofSegments,
    BuildingFootprintDto? Building,
    RoofModelDto? RoofModel,
    List<string> Assumptions,
    List<string> Warnings
);

public record SolarSummaryDto
(
    Guid Id,
    Guid AnalysisId,
    double EstimatedKwhPerYear,
    double PeakSunHoursPerDay,
    int EstimatedPanelsFit,
    double EstimatedSystemKw,
    string Provider,
    string PanelCountMethod,
    double? SpecificYieldKwhPerKwp,
    string? Scenario,
    double? ScenarioTiltDeg,
    double? ScenarioPvgisAspect
);


public record ImageryMetaDto(
    bool HasImagery,
    string? ContentType,
    string? Source,
    DateTime? CapturedAtUtc
);

public record AnalysisStatusDto
(
    Guid Id,
    string Status,
    DateTime CreatedAtUtc,
    DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc,
    DateTime? FailedAtUtc,
    string? FailureReason,
    string? FailureCode,
    bool? FailureRetryable,
    List<string> WarningCodes
);


public record UpdateAnalysisStatusRequest(string Status);
public record CreateRoofSegmentRequest(string GeoJson, double AreaM2, double Confidence);
/// Modeli C: perdoruesi i vizaton faqet e catise edhe, opsionalisht, jep pjerresine
/// dhe orientimin. Azimuti osht ne konventen e brendshme: 0 = veri, ne kahje orare.
public record UpsertRoofSegmentsRequest(
    List<CreateRoofSegmentRequest> RoofSegments,
    double? TiltDeg = null,
    double? AzimuthDegNorthClockwise = null
);

public record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages
);
