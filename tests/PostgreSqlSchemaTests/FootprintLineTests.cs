using SolarRoofAI.PostgreSql.Footprints;

namespace PostgreSqlSchemaTests;

[Trait("Category", "Model")]
public sealed class FootprintLineTests
{
    private const string Square = "[[20.79,42.75],[20.7901,42.75],[20.7901,42.7501],[20.79,42.7501],[20.79,42.75]]";

    private static readonly NetTopologySuite.Geometries.Envelope Tile = QuadKeyTile.Bounds(FootprintTiles.QuadKey)!;

    [Fact]
    public void A_dataset_line_keeps_its_original_geometry_text()
    {
        var (line, rejection) = FootprintLine.Parse(FootprintTiles.Feature($"[{Square}]"), Tile);

        Assert.Null(rejection);
        Assert.Equal($$"""{"type":"Polygon","coordinates":[{{Square}}]}""", line!.GeoJson);
        Assert.Equal(4326, line.Geometry.SRID);
        Assert.Equal((20.79, 42.75), (line.Geometry.Coordinate.X, line.Geometry.Coordinate.Y));
    }

    public static TheoryData<string, Rejection?> Lines => new()
    {
        { """{"type":"Feature","geometry":{"type":"Pol""", Rejection.MalformedJson },
        { "20.79,42.75", Rejection.MalformedJson },
        { """{"type":"Feature","geometry":null}""", Rejection.UnsupportedType },
        { """{"type":"Feature","geometry":{"type":123,"coordinates":[]}}""", Rejection.UnsupportedType },
        { FootprintTiles.Feature("[20.79,42.75]", "Point"), Rejection.UnsupportedType },
        { FootprintTiles.Feature($"[[{Square}]]", "MultiPolygon"), Rejection.UnsupportedType },
        { FootprintTiles.Feature("[]"), Rejection.BadCoordinates },
        { FootprintTiles.Feature("[[[20.79,42.75,5],[20.7901,42.75,5],[20.7901,42.7501,5],[20.79,42.75,5]]]"), Rejection.BadCoordinates },
        { FootprintTiles.Feature("[[[20.79,42.75],[20.7901,42.75],[20.7901,42.7501],[20.79,42.7501]]]"), Rejection.BadCoordinates },
        { FootprintTiles.Feature("""[[["20.79",42.75],[20.7901,42.75],[20.7901,42.7501],["20.79",42.75]]]"""), Rejection.BadCoordinates },
        { FootprintTiles.Feature("[[[1e999,42.75],[20.7901,42.75],[20.7901,42.7501],[1e999,42.75]]]"), Rejection.BadCoordinates },
        // Metres in a projected CRS, as in a file that is not longitude/latitude at all.
        { FootprintTiles.Feature("[[[7482000,4733000],[7482010,4733000],[7482010,4733010],[7482000,4733000]]]"), Rejection.BadCoordinates },
        // Latitude first. Both values are in range, so only the tile can tell.
        { FootprintTiles.Feature("[[[42.75,20.79],[42.75,20.7901],[42.7501,20.7901],[42.75,20.79]]]"), Rejection.OutsideTile },
        { FootprintTiles.Feature("[[[20.79,42.75],[20.7901,42.75],[20.79,42.75],[20.79,42.75]]]"), Rejection.ZeroArea },
        { FootprintTiles.Feature($"[{Square}]", extra: ""","crs":{"type":"name","properties":{"name":"EPSG:3857"}}"""), Rejection.UnknownCrs },
        { FootprintTiles.Feature($"[{Square}]", extra: ""","crs":null"""), Rejection.UnknownCrs },
        // Half a surrogate pair passes JSON syntax and fails only when the name is read.
        { FootprintTiles.Feature($"[{Square}]", extra: ""","crs":{"type":"name","properties":{"name":"\ud800"}}"""), Rejection.MalformedJson },
        { FootprintTiles.Feature($"[{Square}]", extra: ""","crs":{"type":"name","properties":{"name":"urn:ogc:def:crs:OGC:1.3:CRS84"}}"""), null },
    };

    [Theory]
    [MemberData(nameof(Lines))]
    public void Every_unusable_line_has_a_reason(string text, Rejection? expected)
    {
        var (line, rejection) = FootprintLine.Parse(text, Tile);

        Assert.Equal(expected, rejection);
        Assert.Equal(expected is null, line is not null);
    }

    [Fact]
    public void Quadkey_bounds_match_the_Bing_tile_grid()
    {
        // Level 9 tile (285, 187): 360 / 512 degrees wide.
        Assert.Equal(20.390625, Tile.MinX, 9);
        Assert.Equal(21.09375, Tile.MaxX, 9);
        Assert.InRange(42.746813579246813, Tile.MinY, Tile.MaxY);
        Assert.Equal(0.516, Tile.Height, 2);
        Assert.Null(QuadKeyTile.Bounds("12023330x"));
        Assert.Null(QuadKeyTile.Bounds(""));
    }
}
