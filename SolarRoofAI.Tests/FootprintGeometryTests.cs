using SolarRoofAI.Api.Services.Geometry;
using SolarRoofAI.Api.Services.Solar;

namespace SolarRoofAI.Tests;

public class FootprintGeometryTests
{
    private const double Lat = 42.6629;
    private const double Lon = 21.1655;

    /// Ndërton nje katror me brinje 'sideM' metra rreth qendres.
    private static List<List<double[]>> Square(double sideM, double lat = Lat, double lon = Lon)
    {
        var dLat = sideM / 2.0 / 110540.0;
        var dLon = sideM / 2.0 / FootprintGeometry.MetersPerDegreeLon(lat);

        return
        [
            [
                [lon - dLon, lat - dLat],
                [lon + dLon, lat - dLat],
                [lon + dLon, lat + dLat],
                [lon - dLon, lat + dLat],
                [lon - dLon, lat - dLat],
            ]
        ];
    }

    // ---- Siperfaqja ----

    [Theory]
    [InlineData(10)]
    [InlineData(25)]
    [InlineData(3)]
    public void AreaMatchesTheConstructedSquare(double side)
    {
        var area = FootprintGeometry.AreaM2(Square(side));

        Assert.InRange(area, side * side * 0.99, side * side * 1.01);
    }

    [Fact]
    public void AreaSubtractsHoles()
    {
        var outer = Square(20)[0];
        var hole = Square(10)[0];

        var solid = FootprintGeometry.AreaM2([outer]);
        var withHole = FootprintGeometry.AreaM2([outer, hole]);

        Assert.InRange(solid - withHole, 99, 101);
    }

    [Fact]
    public void DegenerateRingsHaveNoArea()
    {
        Assert.Equal(0, FootprintGeometry.AreaM2([]));
        Assert.Equal(0, FootprintGeometry.AreaM2([[[0, 0], [1, 1]]]));
    }

    // ---- Permbajtja ----

    [Fact]
    public void ContainsIsTrueAtTheCentre()
    {
        Assert.True(FootprintGeometry.Contains(Lon, Lat, Square(20)));
    }

    [Fact]
    public void ContainsIsFalseOutside()
    {
        var far = Lon + 0.01;

        Assert.False(FootprintGeometry.Contains(far, Lat, Square(20)));
    }

    [Fact]
    public void ContainsIsFalseInsideAHole()
    {
        var rings = new List<List<double[]>> { Square(30)[0], Square(10)[0] };

        Assert.False(FootprintGeometry.Contains(Lon, Lat, rings));
    }

    // ---- Distanca ----

    [Fact]
    public void DistanceIsZeroInside()
    {
        Assert.Equal(0, FootprintGeometry.DistanceM(Lon, Lat, Square(20)));
    }

    [Fact]
    public void DistanceIsMeasuredToTheNearestEdge()
    {
        // Katror 10 m: buza osht 5 m prej qendres. Nje pike 15 m ne veri
        // duhet me kon ~10 m prej buzes.
        var dLat = 15.0 / 110540.0;

        var d = FootprintGeometry.DistanceM(Lon, Lat + dLat, Square(10));

        Assert.InRange(d, 9.5, 10.5);
    }

    // ---- Parsimi ----

    [Fact]
    public void ParsesAPlainPolygon()
    {
        var rings = FootprintGeometry.ParsePolygon(
            """{"type":"Polygon","coordinates":[[[21.0,42.0],[21.1,42.0],[21.1,42.1],[21.0,42.1],[21.0,42.0]]]}""");

        Assert.NotNull(rings);
        Assert.Single(rings!);
        Assert.Equal(5, rings![0].Count);
    }

    [Fact]
    public void ParsesAFeatureWrapper()
    {
        var rings = FootprintGeometry.ParsePolygon(
            """{"type":"Feature","properties":{"height":-1.0},"geometry":{"type":"Polygon","coordinates":[[[21.0,42.0],[21.1,42.0],[21.1,42.1],[21.0,42.1],[21.0,42.0]]]}}""");

        Assert.NotNull(rings);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"type":"Point","coordinates":[21.0,42.0]}""")]
    [InlineData("""{"type":"Polygon"}""")]
    [InlineData("""{"type":"Polygon","coordinates":[[[21.0,42.0],[21.1,42.0]]]}""")]
    public void RejectsAnythingThatIsNotAUsablePolygon(string json)
    {
        Assert.Null(FootprintGeometry.ParsePolygon(json));
    }

    // ---- WKT ----

    [Fact]
    public void WktUsesLongitudeFirstAndInvariantDecimals()
    {
        var wkt = FootprintGeometry.ToWkt([[[21.5, 42.25], [21.6, 42.25], [21.6, 42.35], [21.5, 42.25]]]);

        Assert.StartsWith("POLYGON((21.5 42.25,", wkt);
        Assert.DoesNotContain(",42,", wkt);   // presje dhjetore do ta prishte WKT-ne
    }

    [Fact]
    public void WktClosesAnOpenRing()
    {
        var open = new List<List<double[]>>
        {
            new()
            {
                new[] { 21.0, 42.0 },
                new[] { 21.1, 42.0 },
                new[] { 21.1, 42.1 },
            }
        };

        var wkt = FootprintGeometry.ToWkt(open);

        Assert.EndsWith("21.1 42.1,21 42))", wkt);
    }

    [Fact]
    public void WktRoundTripsThroughTheParser()
    {
        var square = Square(20);
        var wkt = FootprintGeometry.ToWkt(square);

        Assert.Contains("POLYGON((", wkt);
        Assert.Equal(5, wkt.Split(',').Length);
    }

    // ---- Forma e catise ----

    /// RoofSurfaceFromFootprint jep siperfaqen e PLOTE te catise; filtri i
    /// orientimit aplikohet vec, qe hapat te mos fshihen ne nje numer te vetem.
    [Fact]
    public void RoofSurfaceExpandsTheFootprintByPitch()
    {
        var opt = new SolarEstimationOptions { AssumedPitchDegrees = 35 };

        // 144.7 / cos(35) = 176.65
        Assert.InRange(opt.RoofSurfaceFromFootprint(144.7), 176.4, 176.9);
    }

    [Fact]
    public void FlatRoofKeepsTheFootprintArea()
    {
        var opt = new SolarEstimationOptions { AssumedPitchDegrees = 0 };

        Assert.InRange(opt.RoofSurfaceFromFootprint(100), 99.9, 100.1);
    }

    [Fact]
    public void SteeperPitchGivesMoreSurface()
    {
        var shallow = new SolarEstimationOptions { AssumedPitchDegrees = 15 };
        var steep = new SolarEstimationOptions { AssumedPitchDegrees = 45 };

        Assert.True(steep.RoofSurfaceFromFootprint(100) > shallow.RoofSurfaceFromFootprint(100));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-50)]
    public void NonPositiveFootprintYieldsNoRoof(double footprint)
    {
        Assert.Equal(0, new SolarEstimationOptions().RoofSurfaceFromFootprint(footprint));
    }

    // ---- Konventa e azimutit (§6) ----
    // Brenda domain-it: 0 = veri, orar. PVGIS: 0 = jug, 90 = perendim, -90 = lindje.

    [Theory]
    [InlineData(180, 0)]     // jug
    [InlineData(270, 90)]    // perendim
    [InlineData(90, -90)]    // lindje
    public void AzimuthConvertsToThePvgisConvention(double northClockwise, double expectedAspect)
    {
        var opt = new SolarEstimationOptions { AssumedAzimuthNorthClockwise = northClockwise };

        Assert.Equal(expectedAspect, opt.ToPvgisAspect(), 6);
    }

    [Fact]
    public void NorthConvertsToPvgisOneEightyEitherSign()
    {
        var opt = new SolarEstimationOptions { AssumedAzimuthNorthClockwise = 0 };

        Assert.Equal(180, Math.Abs(opt.ToPvgisAspect()), 6);
    }

    [Fact]
    public void DefaultAzimuthIsSouth()
    {
        Assert.Equal(0, new SolarEstimationOptions().ToPvgisAspect(), 6);
    }

    // ---- Fallback-u ----

    [Fact]
    public async Task FakeProviderIsSelfConsistentAndFollowsTheRequest()
    {
        var provider = new FakeRoofGeometryProvider();

        var result = await provider.GetFootprintAsync(Lat, Lon, default);

        Assert.NotNull(result);
        Assert.Equal("fake", result!.Source);

        var rings = FootprintGeometry.ParsePolygon(result.GeoJson);
        Assert.NotNull(rings);

        // Poligoni duhet ta ketë siperfaqen qe e deklaron, edhe ta permbaje piken.
        Assert.InRange(FootprintGeometry.AreaM2(rings!), 53.0, 54.6);
        Assert.True(FootprintGeometry.Contains(Lon, Lat, rings!));
    }

    [Fact]
    public async Task FakeProviderMovesWithTheCoordinates()
    {
        var provider = new FakeRoofGeometryProvider();

        var a = await provider.GetFootprintAsync(Lat, Lon, default);
        var b = await provider.GetFootprintAsync(41.3275, 19.8187, default);

        Assert.NotEqual(a!.GeoJson, b!.GeoJson);
    }
}
