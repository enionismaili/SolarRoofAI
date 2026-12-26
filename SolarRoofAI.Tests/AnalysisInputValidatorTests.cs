using Microsoft.AspNetCore.Http.HttpResults;
using SolarRoofAI.Api.Contracts;
using SolarRoofAI.Api.Endpoints;
using SolarRoofAI.Api.Services;

namespace SolarRoofAI.Tests;

public class AnalysisInputValidatorTests
{
    [Theory]
    [InlineData(-1, 0.5)]
    [InlineData(0, 0.5)]
    [InlineData(double.NaN, 0.5)]
    [InlineData(double.PositiveInfinity, 0.5)]
    [InlineData(1_000_001, 0.5)]
    [InlineData(10, -0.1)]
    [InlineData(10, 1.1)]
    [InlineData(10, double.NaN)]
    public void InvalidNumbersAreRejected(double area, double confidence) =>
        Assert.NotNull(AnalysisInputValidator.Validate(new([new(ReplaceSegmentsTests.Polygon, area, confidence)])));

    [Theory]
    [InlineData(-1, 180)]
    [InlineData(91, 180)]
    [InlineData(double.NaN, 180)]
    [InlineData(30, -1)]
    [InlineData(30, 360)]
    [InlineData(30, double.PositiveInfinity)]
    public void InvalidAnglesAreRejected(double tilt, double azimuth) =>
        Assert.NotNull(AnalysisInputValidator.Validate(ReplaceSegmentsTests.Request() with { TiltDeg = tilt, AzimuthDegNorthClockwise = azimuth }));

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{bad")]
    [InlineData("{\"type\":\"Polygon\"}")]
    [InlineData("{\"type\":\"Polygon\",\"coordinates\":1}")]
    [InlineData("{\"type\":\"Polygon\",\"coordinates\":[[[0,0],[1,0],[1,1],[0,1]]]}")]
    [InlineData("{\"type\":\"Polygon\",\"coordinates\":[[[0,0],[1,1],[0,1],[1,0],[0,0]]]}")]
    [InlineData("{\"type\":\"Polygon\",\"coordinates\":[[[181,0],[182,0],[182,1],[181,0]]]}")]
    [InlineData("{\"type\":\"Polygon\",\"coordinates\":[[[0,0],[1,0],[2,0],[0,0]]]}")]
    public void InvalidGeometryIsRejectedWithoutThrowing(string geoJson) =>
        Assert.NotNull(AnalysisInputValidator.Validate(new([new(geoJson, 10, 0.5)])));

    [Fact]
    public void ValidPolygonAndEmptyListAreAccepted()
    {
        Assert.Null(AnalysisInputValidator.Validate(ReplaceSegmentsTests.Request()));
        Assert.Null(AnalysisInputValidator.Validate(new([])));
        Assert.NotNull(AnalysisInputValidator.Validate(new(null!)));
        Assert.NotNull(AnalysisInputValidator.Validate(new([null!])));
    }

    [Theory]
    [InlineData(double.NaN, 21)]
    [InlineData(42, double.PositiveInfinity)]
    [InlineData(91, 21)]
    [InlineData(42, -181)]
    public async Task InvalidCoordinatesNeverCreateOrQueueAnAnalysis(double latitude, double longitude)
    {
        using var h = new TestDb();
        var result = await AnalysesEndpoints.Create(new(latitude, longitude), h.Db, new AnalysisQueue());
        Assert.IsType<BadRequest<string>>(result);
        Assert.Empty(h.Db.Analyses);
    }
}
