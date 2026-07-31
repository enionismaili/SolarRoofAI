using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Contracts;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Endpoints;

namespace SolarRoofAI.Tests;

public class ReplaceSegmentsTests
{
    private static Analysis FailedAnalysis() => new()
    {
        Latitude = 42.6629,
        Longitude = 21.1655,
        Status = AnalysisStatus.Failed,
        FailureReason = "imagery provider down",
        StartedAtUtc = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc),
        FailedAtUtc = new DateTime(2026, 1, 1, 10, 0, 5, DateTimeKind.Utc)
    };

    [Fact]
    public async Task EmptySegmentList_DoesNotClearFailureState()
    {
        using var h = new TestDb();
        var analysis = FailedAnalysis();
        h.Db.Analyses.Add(analysis);
        await h.Db.SaveChangesAsync();

        await AnalysesEndpoints.ReplaceSegments(
            analysis.Id,
            new UpsertRoofSegmentsRequest([]), h.Db, Options.Create(new SolarRoofAI.Api.Services.Solar.SolarEstimationOptions()));

        var saved = await h.NewContext().Analyses.AsNoTracking()
            .FirstAsync(a => a.Id == analysis.Id);

        Assert.Equal(AnalysisStatus.Failed, saved.Status);
        Assert.Equal("imagery provider down", saved.FailureReason);
        Assert.Null(saved.CompletedAtUtc);
        Assert.NotNull(saved.FailedAtUtc);
    }

    [Fact]
    public async Task NonEmptySegmentList_MarksAnalysisCompleted()
    {
        using var h = new TestDb();
        var analysis = FailedAnalysis();
        h.Db.Analyses.Add(analysis);
        await h.Db.SaveChangesAsync();

        await AnalysesEndpoints.ReplaceSegments(
            analysis.Id,
            new UpsertRoofSegmentsRequest([new CreateRoofSegmentRequest("{\"type\":\"Polygon\"}", 35.2, 0.88)]), h.Db, Options.Create(new SolarRoofAI.Api.Services.Solar.SolarEstimationOptions()));

        var saved = await h.NewContext().Analyses.AsNoTracking()
            .FirstAsync(a => a.Id == analysis.Id);

        Assert.Equal(AnalysisStatus.Completed, saved.Status);
        Assert.Null(saved.FailureReason);
        Assert.NotNull(saved.CompletedAtUtc);
        Assert.Null(saved.FailedAtUtc);
    }

    [Fact]
    public async Task NonEmptySegmentList_ReplacesPreviousSegments()
    {
        using var h = new TestDb();
        var analysis = FailedAnalysis();
        h.Db.Analyses.Add(analysis);
        h.Db.RoofSegments.Add(new RoofSegment
        {
            AnalysisId = analysis.Id, GeoJson = "{\"old\":true}", AreaM2 = 1, Confidence = 0.1
        });
        await h.Db.SaveChangesAsync();

        await AnalysesEndpoints.ReplaceSegments(
            analysis.Id,
            new UpsertRoofSegmentsRequest([new CreateRoofSegmentRequest("{\"new\":true}", 35.2, 0.88)]), h.Db, Options.Create(new SolarRoofAI.Api.Services.Solar.SolarEstimationOptions()));

        var segments = await h.NewContext().RoofSegments.AsNoTracking()
            .Where(s => s.AnalysisId == analysis.Id).ToListAsync();

        Assert.Single(segments);
        Assert.Equal("{\"new\":true}", segments[0].GeoJson);
    }
}
