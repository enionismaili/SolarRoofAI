namespace SolarRoofAI.Api.Domain;

public sealed record AnalysisProgressEvent(
    string Type,
    string Message,
    int? ProgressPercent,
    DateTime AtUtc
);