namespace SolarRoofAI.Api.Services.Imagery;

/// <param name="Zoom">
/// 19 osht kufiri i dobishem, jo maksimumi teknik. Imazheria burimore e Maxar-it
/// per Kosoven rurale osht ~0.2–0.4 m/px, domethene zoom ~18 native. Mbi te,
/// Mapbox-i interpolon: e matur mbi te njejten catie ne Skenderaj, madhesia e
/// file-it BIE me rritjen e zoom-it (z17 206 KB, z18 118 KB, z19 90 KB, z20 73 KB) —
/// shenje e qarte upsampling-u. Zoom 20 jep nje njolle te paperdorshme.
/// </param>
public record ImageryRequest(
    double Latitude,
    double Longitude,
    int Zoom = 19,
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