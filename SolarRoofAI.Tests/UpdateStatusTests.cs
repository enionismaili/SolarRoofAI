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
    public async Task KnownStatus_IsAccepted()
    {
        using var h = new TestDb();
        var analysis = await SeedPending(h);

        var result = await AnalysesEndpoints.UpdateStatus(
            analysis.Id, new UpdateAnalysisStatusRequest(AnalysisStatus.Completed), h.Db);

        Assert.IsType<NoContent>(result);

        var saved = await h.NewContext().Analyses.AsNoTracking().FirstAsync(a => a.Id == analysis.Id);
        Assert.Equal(AnalysisStatus.Completed, saved.Status);
    }

    [Fact]
    public async Task KnownStatus_IsStoredInCanonicalCasing()
    {
        using var h = new TestDb();
        var analysis = await SeedPending(h);

        await AnalysesEndpoints.UpdateStatus(
            analysis.Id, new UpdateAnalysisStatusRequest("  completed  "), h.Db);

        var saved = await h.NewContext().Analyses.AsNoTracking().FirstAsync(a => a.Id == analysis.Id);
        Assert.Equal(AnalysisStatus.Completed, saved.Status);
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
}
