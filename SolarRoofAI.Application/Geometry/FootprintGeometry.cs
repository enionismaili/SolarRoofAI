using System.Globalization;
using System.Text;
using System.Text.Json;

namespace SolarRoofAI.Api.Services.Geometry;

/// Llogaritjet gjeometrike mbi gjurmet. Te ndara prej DB-se qe te testohen pa te.
///
/// Koordinatat trajtohen si (gjatesi, gjeresi) ne grade. Aty ku duhen metra,
/// perdoret nje projeksion i sheshte lokal rreth pikes — per nje ndertese te vetme
/// gabimi osht i papërfillshem.
public static class FootprintGeometry
{
    private const double MetersPerDegreeLat = 110540.0;

    public static double MetersPerDegreeLon(double latitude) =>
        111320.0 * Math.Cos(latitude * Math.PI / 180.0);

    /// Siperfaqja horizontale e poligonit (unaza e pare minus vrimat), ne m².
    public static double AreaM2(IReadOnlyList<IReadOnlyList<double[]>> rings)
    {
        if (rings.Count == 0 || rings[0].Count < 4) return 0;

        var area = RingAreaM2(rings[0]);

        for (var i = 1; i < rings.Count; i++)
            area -= RingAreaM2(rings[i]);

        return Math.Max(0, area);
    }

    private static double RingAreaM2(IReadOnlyList<double[]> ring)
    {
        if (ring.Count < 4) return 0;

        // Shkalla metrike merret ne gjeresine mesatare te unazes.
        var lat0 = ring.Average(p => p[1]);
        var mx = MetersPerDegreeLon(lat0);
        var my = MetersPerDegreeLat;

        var ox = ring[0][0];
        var oy = ring[0][1];

        double sum = 0;
        for (var i = 0; i < ring.Count - 1; i++)
        {
            var x1 = (ring[i][0] - ox) * mx;
            var y1 = (ring[i][1] - oy) * my;
            var x2 = (ring[i + 1][0] - ox) * mx;
            var y2 = (ring[i + 1][1] - oy) * my;
            sum += x1 * y2 - x2 * y1;
        }

        return Math.Abs(sum) / 2.0;
    }

    public static bool Contains(double lon, double lat, IReadOnlyList<IReadOnlyList<double[]>> rings)
    {
        if (rings.Count == 0 || !InRing(lon, lat, rings[0])) return false;

        for (var i = 1; i < rings.Count; i++)
            if (InRing(lon, lat, rings[i])) return false;

        return true;
    }

    private static bool InRing(double lon, double lat, IReadOnlyList<double[]> ring)
    {
        var inside = false;
        var n = ring.Count;

        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            double xi = ring[i][0], yi = ring[i][1];
            double xj = ring[j][0], yj = ring[j][1];

            if ((yi > lat) != (yj > lat) &&
                lon < (xj - xi) * (lat - yi) / (yj - yi) + xi)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    /// Distanca ne metra prej pikes deri te poligoni. 0 nese pika osht brenda.
    public static double DistanceM(double lon, double lat, IReadOnlyList<IReadOnlyList<double[]>> rings)
    {
        if (Contains(lon, lat, rings)) return 0;

        var mx = MetersPerDegreeLon(lat);
        var my = MetersPerDegreeLat;

        var best = double.MaxValue;

        foreach (var ring in rings)
        {
            for (var i = 0; i < ring.Count - 1; i++)
            {
                var d = PointToSegmentM(
                    (lon - ring[i][0]) * mx, (lat - ring[i][1]) * my,
                    0, 0,
                    (ring[i + 1][0] - ring[i][0]) * mx, (ring[i + 1][1] - ring[i][1]) * my);

                if (d < best) best = d;
            }
        }

        return best == double.MaxValue ? double.MaxValue : best;
    }

    private static double PointToSegmentM(double px, double py, double ax, double ay, double bx, double by)
    {
        var dx = bx - ax;
        var dy = by - ay;
        var lenSq = dx * dx + dy * dy;

        if (lenSq <= 0) return Math.Sqrt((px - ax) * (px - ax) + (py - ay) * (py - ay));

        var t = Math.Clamp(((px - ax) * dx + (py - ay) * dy) / lenSq, 0, 1);
        var cx = ax + t * dx;
        var cy = ay + t * dy;

        return Math.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
    }

    /// GeoJSON Polygon -> unazat. Kthen null nese s'osht Polygon i vlefshem.
    public static List<List<double[]>>? ParsePolygon(string geoJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(geoJson);
            var root = doc.RootElement;

            // Pranon ose gjeometrine e paster, ose nje Feature qe e permban.
            if (root.TryGetProperty("geometry", out var inner)) root = inner;

            if (!root.TryGetProperty("type", out var type) || type.GetString() != "Polygon")
                return null;

            if (!root.TryGetProperty("coordinates", out var coords)) return null;

            var rings = new List<List<double[]>>();

            foreach (var ring in coords.EnumerateArray())
            {
                var pts = new List<double[]>();

                foreach (var p in ring.EnumerateArray())
                {
                    var arr = p.EnumerateArray().ToArray();
                    if (arr.Length < 2) return null;
                    pts.Add([arr[0].GetDouble(), arr[1].GetDouble()]);
                }

                if (pts.Count >= 4) rings.Add(pts);
            }

            return rings.Count > 0 ? rings : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// Unazat -> WKT POLYGON, per ST_GeomFromText me SRID 0 (x=gjatesi, y=gjeresi).
    public static string ToWkt(IReadOnlyList<IReadOnlyList<double[]>> rings)
    {
        var sb = new StringBuilder("POLYGON(");

        for (var r = 0; r < rings.Count; r++)
        {
            if (r > 0) sb.Append(',');
            sb.Append('(');

            var ring = rings[r];
            for (var i = 0; i < ring.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(ring[i][0].ToString("R", CultureInfo.InvariantCulture))
                  .Append(' ')
                  .Append(ring[i][1].ToString("R", CultureInfo.InvariantCulture));
            }

            // WKT e kerkon unazen te mbyllur.
            if (ring[0][0] != ring[^1][0] || ring[0][1] != ring[^1][1])
            {
                sb.Append(',')
                  .Append(ring[0][0].ToString("R", CultureInfo.InvariantCulture))
                  .Append(' ')
                  .Append(ring[0][1].ToString("R", CultureInfo.InvariantCulture));
            }

            sb.Append(')');
        }

        return sb.Append(')').ToString();
    }
}
