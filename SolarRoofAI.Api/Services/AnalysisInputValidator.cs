using System.Text.Json;
using SolarRoofAI.Api.Contracts;
using SolarRoofAI.Api.Services.Geometry;

namespace SolarRoofAI.Api.Services;

public static class AnalysisInputValidator
{
    public static string? Validate(UpsertRoofSegmentsRequest request)
    {
        if (request.RoofSegments is null || request.RoofSegments.Count > 100)
            return "RoofSegments duhet te jete liste me maksimum 100 segmente.";
        if (request.TiltDeg is { } tilt && (!double.IsFinite(tilt) || tilt is < 0 or > 90))
            return "TiltDeg duhet te jete ne [0, 90].";
        if (request.AzimuthDegNorthClockwise is { } azimuth &&
            (!double.IsFinite(azimuth) || azimuth is < 0 or >= 360))
            return "AzimuthDegNorthClockwise duhet te jete ne [0, 360).";

        double totalArea = 0;
        foreach (var segment in request.RoofSegments)
        {
            if (segment is null || !double.IsFinite(segment.AreaM2) || segment.AreaM2 is <= 0 or > 1_000_000)
                return "AreaM2 duhet te jete pozitive dhe jo me shume se 1000000 m².";
            if (!double.IsFinite(segment.Confidence) || segment.Confidence is < 0 or > 1)
                return "Confidence duhet te jete ne [0, 1].";
            if (!ValidPolygon(segment.GeoJson))
                return "GeoJson duhet te jete Polygon i vlefshem, me unaza te mbyllura dhe pa vetenderprerje.";
            totalArea += segment.AreaM2;
        }
        return totalArea > 1_000_000 ? "Siperfaqja totale tejkalon 1000000 m²." : null;
    }

    private static bool ValidPolygon(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 65536) return false;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.TryGetProperty("type", out var type) && type.GetString() == "Feature")
                root = root.GetProperty("geometry");
            if (root.GetProperty("type").GetString() != "Polygon") return false;
            var rings = new List<List<double[]>>();
            var pointCount = 0;
            foreach (var ring in root.GetProperty("coordinates").EnumerateArray())
            {
                var points = new List<double[]>();
                foreach (var point in ring.EnumerateArray())
                {
                    if (++pointCount > 512 || point.GetArrayLength() is < 2 or > 3) return false;
                    var lon = point[0].GetDouble();
                    var lat = point[1].GetDouble();
                    if (!double.IsFinite(lon) || !double.IsFinite(lat) || lon is < -180 or > 180 || lat is < -90 or > 90)
                        return false;
                    if (point.GetArrayLength() == 3 && !double.IsFinite(point[2].GetDouble())) return false;
                    points.Add([lon, lat]);
                }
                if (points.Count < 4 || !points[0].SequenceEqual(points[^1])) return false;
                for (var i = 0; i < points.Count - 1; i++)
                {
                    if (points[i].SequenceEqual(points[i + 1])) return false;
                    for (var j = i + 2; j < points.Count - 1; j++)
                    {
                        if (i == 0 && j == points.Count - 2) continue;
                        if (Intersects(points[i], points[i + 1], points[j], points[j + 1])) return false;
                    }
                }
                if (FootprintGeometry.AreaM2(new[] { points }) <= 0) return false;
                rings.Add(points);
            }
            if (rings.Count == 0) return false;
            for (var r = 1; r < rings.Count; r++)
            {
                if (!FootprintGeometry.Contains(rings[r][0][0], rings[r][0][1], new[] { rings[0] })) return false;
                for (var previous = 0; previous < r; previous++)
                {
                    for (var i = 0; i < rings[r].Count - 1; i++)
                        for (var j = 0; j < rings[previous].Count - 1; j++)
                            if (Intersects(rings[r][i], rings[r][i + 1], rings[previous][j], rings[previous][j + 1])) return false;
                    if (previous > 0 &&
                        (FootprintGeometry.Contains(rings[r][0][0], rings[r][0][1], new[] { rings[previous] }) ||
                         FootprintGeometry.Contains(rings[previous][0][0], rings[previous][0][1], new[] { rings[r] }))) return false;
                }
            }
            return FootprintGeometry.AreaM2(rings) > 0;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
        {
            return false;
        }
    }

    private static bool Intersects(double[] a, double[] b, double[] c, double[] d)
    {
        static double Cross(double[] p, double[] q, double[] r) =>
            (q[0] - p[0]) * (r[1] - p[1]) - (q[1] - p[1]) * (r[0] - p[0]);
        static bool OnSegment(double[] p, double[] q, double[] r) =>
            r[0] >= Math.Min(p[0], q[0]) && r[0] <= Math.Max(p[0], q[0]) &&
            r[1] >= Math.Min(p[1], q[1]) && r[1] <= Math.Max(p[1], q[1]);
        var abC = Cross(a, b, c); var abD = Cross(a, b, d);
        var cdA = Cross(c, d, a); var cdB = Cross(c, d, b);
        return (Math.Sign(abC) != Math.Sign(abD) && Math.Sign(cdA) != Math.Sign(cdB)) ||
            (abC == 0 && OnSegment(a, b, c)) || (abD == 0 && OnSegment(a, b, d)) ||
            (cdA == 0 && OnSegment(c, d, a)) || (cdB == 0 && OnSegment(c, d, b));
    }
}
