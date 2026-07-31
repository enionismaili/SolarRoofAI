using System.Globalization;

namespace SolarRoofAI.Api.Services.Geometry;

/// Perdoret kur Footprints:Enabled osht false ose tabela osht bosh.
///
/// Ndryshe prej poligoneve te vjeter hardcoded, ky ndjek te pakten koordinatat
/// e kerkeses edhe osht i vetkonsistent: nje katror me siperfaqe FootprintAreaM2
/// rreth pikes. Mbetet i sajuar — Source osht "fake" qe te mos ngaterrohet.
public sealed class FakeRoofGeometryProvider : IRoofGeometryProvider
{
    public const string SourceName = "fake";

    /// Siperfaqja qe kthente pipeline-i i vjeter (35.2 + 18.6).
    public const double FootprintAreaM2 = 53.8;

    public Task<RoofFootprint?> GetFootprintAsync(double latitude, double longitude, CancellationToken ct)
    {
        var side = Math.Sqrt(FootprintAreaM2);

        var dLat = side / 2.0 / 110540.0;
        var dLon = side / 2.0 / Math.Max(1.0, FootprintGeometry.MetersPerDegreeLon(latitude));

        var minLon = longitude - dLon;
        var maxLon = longitude + dLon;
        var minLat = latitude - dLat;
        var maxLat = latitude + dLat;

        var geoJson = string.Create(CultureInfo.InvariantCulture,
            $$"""{"type":"Polygon","coordinates":[[[{{minLon:R}},{{minLat:R}}],[{{maxLon:R}},{{minLat:R}}],[{{maxLon:R}},{{maxLat:R}}],[{{minLon:R}},{{maxLat:R}}],[{{minLon:R}},{{minLat:R}}]]]}""");

        return Task.FromResult<RoofFootprint?>(
            new RoofFootprint(
                geoJson, FootprintAreaM2, 0, SourceName,
                FootprintSelection.PointContained, null));
    }
}
