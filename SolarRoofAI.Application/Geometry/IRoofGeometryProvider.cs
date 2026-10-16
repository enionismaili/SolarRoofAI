namespace SolarRoofAI.Api.Services.Geometry;

/// Gjurma 2D e ndertesës per nje lokacion.
///
/// Kjo NUK osht segmentim catie. S'jep pjerresi, azimut, numer faqesh, pengesa
/// ose hijezim — vetem konturin planimetrik edhe prejardhjen e tij.
public interface IRoofGeometryProvider
{
    /// Kthen null nese s'gjendet ndertese per kete pike.
    Task<RoofFootprint?> GetFootprintAsync(double latitude, double longitude, CancellationToken ct);
}

/// <param name="GeoJson">Poligoni i papërpunuar i ndertesës.</param>
/// <param name="FootprintAreaM2">Siperfaqja PLANIMETRIKE, pa korrigjim per pjerresi.</param>
/// <param name="MatchDistanceM">0 kur pika bie brenda gjurmes; ndryshe distanca deri te ma e afërta.</param>
/// <param name="SelectionMethod">FootprintSelection.PointContained ose FootprintSelection.Nearest.</param>
public record RoofFootprint(
    string GeoJson,
    double FootprintAreaM2,
    double MatchDistanceM,
    string Source,
    string SelectionMethod,
    string? DatasetVersion
);

public static class FootprintSelection
{
    public const string PointContained = "point-contained";
    public const string Nearest = "nearest";
}
