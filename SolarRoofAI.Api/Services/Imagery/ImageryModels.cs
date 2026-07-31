namespace SolarRoofAI.Api.Services.Imagery;

public record ImageryRequest(
    double Latitude,
    double Longitude,
    int Zoom = 20,
    int Width = 640,
    int Height = 640
);

public record ImageryResult(
    byte[] Bytes,
    string ContentType,
    string Source,
    string? Attribution
);

public record ImageryMetaResult(
    bool HasImagery,
    string? ContentType,
    string Source,
    DateTime? CapturedAtUtc
);