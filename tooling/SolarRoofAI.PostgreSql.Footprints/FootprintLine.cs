using System.Text.Json;
using NetTopologySuite.Geometries;
using SolarRoofAI.Api.Services.Geometry;

namespace SolarRoofAI.PostgreSql.Footprints;

/// <summary>Why a dataset line was not imported. Every rejected line is counted under one of these.</summary>
public enum Rejection
{
    MalformedJson,
    /// <summary>Declares a CRS other than WGS 84 longitude/latitude. Never relabelled as 4326.</summary>
    UnknownCrs,
    /// <summary>Anything but a Polygon. MultiPolygon included: the MySQL path skips it too.</summary>
    UnsupportedType,
    /// <summary>Not 2D, not finite, out of range, or a ring that is open or too short.</summary>
    BadCoordinates,
    /// <summary>Away from the tile it was published in: swapped axes, or not longitude/latitude.</summary>
    OutsideTile,
    ZeroArea,
    /// <summary>Crosses itself, and repairing it would change its area.</summary>
    InvalidGeometry
}

/// <summary>One line of a Microsoft tile, checked before it reaches the database.</summary>
public sealed record FootprintLine(Polygon Geometry, string GeoJson, double AreaM2)
{
    /// <summary>A building on the tile edge may cross it. About 800 m, wider than any building.</summary>
    private const double TileMarginDeg = 0.01;

    // GeoJSON is WGS 84 longitude/latitude by definition (RFC 7946). The older "crs" member
    // is the only way a file can say otherwise.
    private static readonly HashSet<string> Wgs84 = new(StringComparer.OrdinalIgnoreCase)
    {
        "urn:ogc:def:crs:OGC:1.3:CRS84", "urn:ogc:def:crs:OGC::CRS84", "urn:ogc:def:crs:EPSG::4326", "EPSG:4326"
    };

    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);

    public static (FootprintLine? Line, Rejection? Rejection) Parse(string text, Envelope tile)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return Read(document.RootElement, tile);
        }
        // The second one is a string with half a surrogate pair, which only fails when it is read.
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return (null, Rejection.MalformedJson);
        }
    }

    private static (FootprintLine? Line, Rejection? Rejection) Read(JsonElement root, Envelope tile)
    {
        if (root.ValueKind != JsonValueKind.Object) return (null, Rejection.MalformedJson);

        var geometry = root.TryGetProperty("geometry", out var inner) ? inner : root;
        if (geometry.ValueKind != JsonValueKind.Object) return (null, Rejection.UnsupportedType);

        if (!HasKnownCrs(root) || !HasKnownCrs(geometry)) return (null, Rejection.UnknownCrs);

        if (!geometry.TryGetProperty("type", out var type) ||
            type.ValueKind != JsonValueKind.String || !type.ValueEquals("Polygon"))
            return (null, Rejection.UnsupportedType);

        if (ReadRings(geometry) is not { } rings) return (null, Rejection.BadCoordinates);

        var polygon = Factory.CreatePolygon(Ring(rings[0]), [.. rings.Skip(1).Select(Ring)]);

        var allowed = tile.Copy();
        allowed.ExpandBy(TileMarginDeg);
        if (!allowed.Contains(polygon.EnvelopeInternal)) return (null, Rejection.OutsideTile);

        // Same formula as the MySQL importer: this value feeds the panel estimate.
        var area = FootprintGeometry.AreaM2(rings);
        if (area <= 0) return (null, Rejection.ZeroArea);

        return (new FootprintLine(polygon, geometry.GetRawText(), area), null);
    }

    private static bool HasKnownCrs(JsonElement element) =>
        !element.TryGetProperty("crs", out var crs) ||
        (crs.ValueKind == JsonValueKind.Object &&
         crs.TryGetProperty("properties", out var properties) &&
         properties.ValueKind == JsonValueKind.Object &&
         properties.TryGetProperty("name", out var name) &&
         name.ValueKind == JsonValueKind.String &&
         Wgs84.Contains(name.GetString()!));

    private static List<List<double[]>>? ReadRings(JsonElement geometry)
    {
        if (!geometry.TryGetProperty("coordinates", out var coordinates) ||
            coordinates.ValueKind != JsonValueKind.Array) return null;

        var rings = new List<List<double[]>>();

        foreach (var ring in coordinates.EnumerateArray())
        {
            if (ring.ValueKind != JsonValueKind.Array) return null;
            var points = new List<double[]>();

            foreach (var point in ring.EnumerateArray())
            {
                if (point.ValueKind != JsonValueKind.Array || point.GetArrayLength() != 2 ||
                    point[0].ValueKind != JsonValueKind.Number || point[1].ValueKind != JsonValueKind.Number) return null;

                double lon = point[0].GetDouble(), lat = point[1].GetDouble();
                if (!(Math.Abs(lon) <= 180 && Math.Abs(lat) <= 90)) return null;
                points.Add([lon, lat]);
            }

            if (points.Count < 4 || points[0][0] != points[^1][0] || points[0][1] != points[^1][1]) return null;
            rings.Add(points);
        }

        return rings.Count > 0 ? rings : null;
    }

    private static LinearRing Ring(List<double[]> points) =>
        Factory.CreateLinearRing([.. points.Select(p => new Coordinate(p[0], p[1]))]);
}
