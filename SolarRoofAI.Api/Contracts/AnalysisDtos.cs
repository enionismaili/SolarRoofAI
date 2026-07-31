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

public record AnalysisDetailsDto
(
    Guid Id,
    double Latitude,
    double Longitude,
    DateTime CreatedAtUtc,
    string Status,
    string? FailureReason,
    SolarSummaryDto? SolarSummary,
    List<RoofSegmentDto> RoofSegments
);

public record SolarSummaryDto
(
    Guid Id,
    Guid AnalysisId,
    double EstimatedKwhPerYear,
    double PeakSunHoursPerDay,
    int EstimatedPanelsFit,
    double EstimatedSystemKw,
    string Provider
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
    string? FailureReason
);


public record UpdateAnalysisStatusRequest(string Status);
public record CreateRoofSegmentRequest(string GeoJson, double AreaM2, double Confidence);
public record UpsertRoofSegmentsRequest(List<CreateRoofSegmentRequest> RoofSegments);

public record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages
);
