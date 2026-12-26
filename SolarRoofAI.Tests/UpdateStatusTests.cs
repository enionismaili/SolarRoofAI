using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Contracts;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Endpoints;

namespace SolarRoofAI.Tests;

public class UpdateStatusTests
{
    private static async Task<Analysis> SeedPending(TestDb h)
    {
        var analysis = new Analysis { Latitude = 42.6629, Longitude = 21.1655, Status = AnalysisStatus.Pending };
        h.Db.Analyses.Add(analysis);
        await h.Db.SaveChangesAsync();
        return analysis;
    }

    [Fact]
    public async Task UnknownStatus_IsRejected()
    {
        using var h = new TestDb();
        var analysis = await SeedPending(h);

        var result = await AnalysesEndpoints.UpdateStatus(
            analysis.Id, new UpdateAnalysisStatusRequest("banana"), h.Db);

        Assert.IsType<BadRequest<string>>(result);

        var saved = await h.NewContext().Analyses.AsNoTracking().FirstAsync(a => a.Id == analysis.Id);
        Assert.Equal(AnalysisStatus.Pending, saved.Status);
    }

    [Fact]
    public async Task Cancellation_IsAccepted()
    {
        using var h = new TestDb();
        var analysis = await SeedPending(h);

        var result = await AnalysesEndpoints.UpdateStatus(
            analysis.Id, new UpdateAnalysisStatusRequest(AnalysisStatus.Cancelled), h.Db);

        Assert.IsType<NoContent>(result);

        var saved = await h.NewContext().Analyses.AsNoTracking().FirstAsync(a => a.Id == analysis.Id);
        Assert.Equal(AnalysisStatus.Cancelled, saved.Status);
    }

    [Fact]
    public async Task KnownStatus_IsStoredInCanonicalCasing()
    {
        using var h = new TestDb();
        var analysis = await SeedPending(h);

        await AnalysesEndpoints.UpdateStatus(
            analysis.Id, new UpdateAnalysisStatusRequest("  cancelled  "), h.Db);

        var saved = await h.NewContext().Analyses.AsNoTracking().FirstAsync(a => a.Id == analysis.Id);
        Assert.Equal(AnalysisStatus.Cancelled, saved.Status);
    }

    [Fact]
    public async Task EmptyStatus_IsRejected()
    {
        using var h = new TestDb();
        var analysis = await SeedPending(h);

        var result = await AnalysesEndpoints.UpdateStatus(
            analysis.Id, new UpdateAnalysisStatusRequest("   "), h.Db);

        Assert.IsType<BadRequest<string>>(result);
    }
    [Theory]
    [InlineData(AnalysisStatus.Completed)]
    [InlineData(AnalysisStatus.CompletedWithWarnings)]
    [InlineData(AnalysisStatus.Processing)]
    [InlineData(AnalysisStatus.Failed)]
    [InlineData(AnalysisStatus.NeedsReview)]
    public async Task PipelineStatusesCannotBeSetManually(string status)
    {
        using var h = new TestDb();
        var a = await SeedPending(h);
        Assert.IsType<Conflict<string>>(await AnalysesEndpoints.UpdateStatus(a.Id, new(status), h.Db));
        Assert.Equal(AnalysisStatus.Pending, (await h.NewContext().Analyses.SingleAsync()).Status);
    }

    [Fact]
    public async Task TerminalStatusCannotBeRequeuedThroughStatusEndpoint()
    {
        using var h = new TestDb();
        var a = await SeedPending(h);
        a.Status = AnalysisStatus.Failed;
        await h.Db.SaveChangesAsync();
        Assert.IsType<Conflict<string>>(await AnalysesEndpoints.UpdateStatus(a.Id, new(AnalysisStatus.Pending), h.Db));
    }

    [Fact]
    public async Task RetryClearsFailureAndEnqueuesExactlyOnce()
    {
        using var h = new TestDb();
        var a = await SeedPending(h);
        a.Status = AnalysisStatus.Failed;
        a.FailureCode = "old"; a.FailureRetryable = true; a.FailedAtUtc = DateTime.UtcNow;
        await h.Db.SaveChangesAsync();
        var queue = new SolarRoofAI.Api.Services.AnalysisQueue();
        await AnalysesEndpoints.Retry(a.Id, h.Db, queue);
        Assert.IsType<BadRequest<string>>(await AnalysesEndpoints.Retry(a.Id, h.Db, queue));
        var saved = await h.NewContext().Analyses.SingleAsync();
        Assert.Equal(AnalysisStatus.Pending, saved.Status);
        Assert.Null(saved.FailureCode); Assert.Null(saved.FailureRetryable); Assert.Null(saved.FailedAtUtc);
        using var ct = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        Assert.Equal(a.Id, await queue.DequeueAsync(ct.Token));
    }
}
