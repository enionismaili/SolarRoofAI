using NetTopologySuite.Geometries;

namespace SolarRoofAI.PostgreSql.Footprints;

/// <summary>Bing Maps quadkey, the scheme Microsoft uses to partition the dataset.</summary>
public static class QuadKeyTile
{
    /// <summary>Longitude/latitude bounds of a tile, or null when the key is not a quadkey.</summary>
    public static Envelope? Bounds(string quadKey)
    {
        if (quadKey.Length is 0 or > 16 || quadKey.Any(c => c is < '0' or > '3')) return null;

        int x = 0, y = 0;
        foreach (var c in quadKey)
        {
            var digit = c - '0';
            x = (x << 1) | (digit & 1);
            y = (y << 1) | (digit >> 1);
        }

        var tiles = (double)(1 << quadKey.Length);
        return new Envelope(Lon(x), Lon(x + 1), Lat(y + 1), Lat(y));

        double Lon(int column) => column / tiles * 360 - 180;
        double Lat(int row) => Math.Atan(Math.Sinh(Math.PI * (1 - 2 * row / tiles))) * 180 / Math.PI;
    }
}
