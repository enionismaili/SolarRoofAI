using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SolarRoofAI.Api.Contracts;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Endpoints;
using SolarRoofAI.Api.Services.Solar;

namespace SolarRoofAI.Tests;

public class ReplaceSegmentsTests
{
    internal const string Polygon = """{"type":"Polygon","coordinates":[[[21,42],[21.001,42],[21.001,42.001],[21,42.001],[21,42]]]}""";
    internal static readonly IOptions<SolarEstimationOptions> Options = Microsoft.Extensions.Options.Options.Create(new SolarEstimationOptions());
    internal static UpsertRoofSegmentsRequest Request(double area = 35.2) =>
        new([new CreateRoofSegmentRequest(Polygon, area, 0.88)], 30, 180);

    private static async Task<Analysis> Seed(TestDb h)
    {
        var a = new Analysis
        {
            Status = AnalysisStatus.CompletedWithWarnings,
            CompletedAtUtc = DateTime.UtcNow,
            FailureCode = "old-error", FailureRetryable = true,
            WarningCodesJson = AnalysisNotes.ToJson([AnalysisWarningCode.SolarProviderUnavailable]),
        };
        h.Db.Analyses.Add(a);
        h.Db.RoofSegments.Add(new RoofSegment { AnalysisId = a.Id, GeoJson = Polygon, AreaM2 = 10 });
        h.Db.RoofModels.Add(new RoofModel { AnalysisId = a.Id, UsableAreaM2 = 8 });
        h.Db.SolarSummaries.Add(new SolarSummary { AnalysisId = a.Id, EstimatedKwhPerYear = 9999 });
        await h.Db.SaveChangesAsync();
        return a;
    }

    [Fact]
    public async Task EditingInvalidatesSolarAndClearsStaleMetadata()
    {
        using var h = new TestDb();
        var a = await Seed(h);
        var revision = a.Revision;
        var result = await AnalysesEndpoints.ReplaceSegments(a.Id, Request(), h.Db, Options);
        Assert.IsType<NoContent>(result);
        await using var check = h.NewContext();
        var saved = await check.Analyses.Include(x => x.SolarSummary).Include(x => x.RoofModel).SingleAsync();
        Assert.Equal(AnalysisStatus.NeedsReview, saved.Status);
        Assert.Null(saved.SolarSummary);
        Assert.Null(saved.CompletedAtUtc);
        Assert.Null(saved.FailureCode);
        Assert.Null(saved.FailureRetryable);
        Assert.Null(saved.WarningCodesJson);
        Assert.NotEqual(revision, saved.Revision);
        Assert.Equal(28.16, saved.RoofModel!.UsableAreaM2);
        Assert.Single(await check.RoofSegments.ToListAsync());
    }

    [Fact]
    public async Task RemovingAllSegmentsRemovesDerivedModelAndSolar()
    {
        using var h = new TestDb();
        var a = await Seed(h);
        await AnalysesEndpoints.ReplaceSegments(a.Id, new([]), h.Db, Options);
        await using var check = h.NewContext();
        Assert.Empty(await check.RoofSegments.ToListAsync());
        Assert.Empty(await check.RoofModels.ToListAsync());
        Assert.Empty(await check.SolarSummaries.ToListAsync());
        Assert.Equal(AnalysisStatus.NeedsReview, (await check.Analyses.SingleAsync()).Status);
        var result = await AnalysesEndpoints.RecalculateSolar(a.Id, check, new FakeSolarProvider(), new SolarEstimator(Options), Options, default);
        Assert.IsType<Conflict<string>>(result);
    }

    [Theory]
    [InlineData(AnalysisStatus.Pending)]
    [InlineData(AnalysisStatus.Processing)]
    public async Task ActiveAnalysisCannotBeEdited(string status)
    {
        using var h = new TestDb();
        var a = new Analysis { Status = status };
        h.Db.Analyses.Add(a); await h.Db.SaveChangesAsync();
        Assert.IsType<Conflict<string>>(await AnalysesEndpoints.ReplaceSegments(a.Id, Request(), h.Db, Options));
        Assert.Empty(await h.Db.RoofSegments.ToListAsync());
    }

    [Fact]
    public async Task InvalidInputDoesNotDeleteExistingResults()
    {
        using var h = new TestDb();
        var a = await Seed(h);
        Assert.IsType<BadRequest<string>>(await AnalysesEndpoints.ReplaceSegments(a.Id, Request(-1), h.Db, Options));
        Assert.Single(await h.NewContext().SolarSummaries.ToListAsync());
        Assert.Equal(10, (await h.NewContext().RoofSegments.SingleAsync()).AreaM2);
    }

    [Fact]
    public async Task RecalculationCreatesMissingSummaryAndCompletesWithFallbackWarning()
    {
        using var h = new TestDb();
        var a = new Analysis { Status = AnalysisStatus.Failed };
        h.Db.Analyses.Add(a); await h.Db.SaveChangesAsync();
        await AnalysesEndpoints.ReplaceSegments(a.Id, Request(), h.Db, Options);
        await using var recalc = h.NewContext();
        var result = await AnalysesEndpoints.RecalculateSolar(a.Id, recalc, new FakeSolarProvider(), new SolarEstimator(Options), Options, default);
        Assert.IsType<Ok<AnalysisDetailsDto>>(result);
        await using var check = h.NewContext();
        var saved = await check.Analyses.Include(x => x.SolarSummary).SingleAsync();
        Assert.Equal(AnalysisStatus.CompletedWithWarnings, saved.Status);
        Assert.NotNull(saved.CompletedAtUtc);
        Assert.True(saved.SolarSummary!.EstimatedPanelsFit > 0);
        Assert.Contains(AnalysisWarningCode.SolarProviderUnavailable, AnalysisNotes.FromJson(saved.WarningCodesJson));
    }

    private sealed class CallbackSolarProvider(Func<Task> callback) : ISolarProvider
    {
        public async Task<SolarResource?> GetResourceAsync(SolarQuery query, CancellationToken ct)
        {
            await callback();
            return new SolarResource(4.2, 1400, "test");
        }
    }

    [Fact]
    public async Task ConcurrentEditPreventsStaleRecalculationFromCommitting()
    {
        using var h = new TestDb();
        var a = await Seed(h);
        await using var recalc = h.NewContext();
        var provider = new CallbackSolarProvider(async () =>
        {
            await using var edit = h.NewContext();
            Assert.IsType<NoContent>(await AnalysesEndpoints.ReplaceSegments(a.Id, Request(100), edit, Options));
        });
        var result = await AnalysesEndpoints.RecalculateSolar(a.Id, recalc, provider, new SolarEstimator(Options), Options, default);
        Assert.IsType<Conflict<string>>(result);
        await using var check = h.NewContext();
        Assert.Empty(await check.SolarSummaries.ToListAsync());
        Assert.Equal(80, (await check.RoofModels.SingleAsync()).UsableAreaM2);
        Assert.Equal(AnalysisStatus.NeedsReview, (await check.Analyses.SingleAsync()).Status);
    }

    [Fact]
    public async Task StaleSegmentEditRollsBackAllChildChanges()
    {
        using var h = new TestDb();
        var a = await Seed(h);
        await using var stale = h.NewContext();
        await stale.Analyses.SingleAsync();
        await AnalysesEndpoints.ReplaceSegments(a.Id, Request(100), h.Db, Options);
        Assert.IsType<Conflict<string>>(await AnalysesEndpoints.ReplaceSegments(a.Id, Request(200), stale, Options));
        await using var check = h.NewContext();
        Assert.Equal(100, (await check.RoofSegments.SingleAsync()).AreaM2);
        Assert.Equal(80, (await check.RoofModels.SingleAsync()).UsableAreaM2);
    }

    [Fact]
    public async Task SuccessfulProviderClearsPreviousFallbackWarning()
    {
        using var h = new TestDb();
        var a = await Seed(h);
        var result = await AnalysesEndpoints.RecalculateSolar(a.Id, h.Db,
            new CallbackSolarProvider(() => Task.CompletedTask), new SolarEstimator(Options), Options, default);
        Assert.IsType<Ok<AnalysisDetailsDto>>(result);
        await using var check = h.NewContext();
        var saved = await check.Analyses.SingleAsync();
        Assert.Equal(AnalysisStatus.Completed, saved.Status);
        Assert.Empty(AnalysisNotes.FromJson(saved.WarningCodesJson));
    }
    [Fact]
    public async Task ConcurrentFirstRecalculationsReturnConflictWithoutDuplicateSummary()
    {
        using var h = new TestDb();
        var a = new Analysis { Status = AnalysisStatus.Failed };
        h.Db.Analyses.Add(a); await h.Db.SaveChangesAsync();
        await AnalysesEndpoints.ReplaceSegments(a.Id, Request(), h.Db, Options);
        await using var first = h.NewContext();
        var provider = new CallbackSolarProvider(async () =>
        {
            await using var second = h.NewContext();
            Assert.IsType<Ok<AnalysisDetailsDto>>(await AnalysesEndpoints.RecalculateSolar(a.Id, second,
                new FakeSolarProvider(), new SolarEstimator(Options), Options, default));
        });
        Assert.IsType<Conflict<string>>(await AnalysesEndpoints.RecalculateSolar(a.Id, first, provider,
            new SolarEstimator(Options), Options, default));
        await using var check = h.NewContext();
        Assert.Single(await check.SolarSummaries.ToListAsync());
    }
}
