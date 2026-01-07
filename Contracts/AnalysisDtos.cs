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
    List<RoofSegmentDto> RoofSegments
);

public record UpdateAnalysisStatusRequest(string Status);
public record CreateRoofSegmentRequest(string GeoJson, double AreaM2, double Confidence);
public record UpsertRoofSegmentsRequest(List<CreateRoofSegmentRequest> RoofSegments);