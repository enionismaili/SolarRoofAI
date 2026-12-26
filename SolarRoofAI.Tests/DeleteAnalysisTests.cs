using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Endpoints;

namespace SolarRoofAI.Tests;

public class DeleteAnalysisTests
{
    private const string ImageKey = "analyses/a/imagery.png";

    private static async Task<(Analysis Analysis, FakeImageryStore Store)> Seed(TestDb h)
    {
        var a = new Analysis { Status = AnalysisStatus.Completed, ImageryObjectKey = ImageKey };
        h.Db.Analyses.Add(a);
        h.Db.RoofSegments.Add(new RoofSegment { AnalysisId = a.Id, GeoJson = "{}" });
        h.Db.RoofModels.Add(new RoofModel { AnalysisId = a.Id });
        h.Db.SolarSummaries.Add(new SolarSummary { AnalysisId = a.Id });
        h.Db.BuildingFootprints.Add(new BuildingFootprint { AnalysisId = a.Id });
        await h.Db.SaveChangesAsync();
        h.Db.ChangeTracker.Clear();
        return (a, new FakeImageryStore { Objects = { [ImageKey] = [1] } });
    }

    [Fact]
    public async Task DeletingLeavesNothingBehindEvenWithoutDatabaseCascade()
    {
        using var h = new TestDb();
        var (a, store) = await Seed(h);
        // Si ne tabelat MyISAM, ku foreign keys s'ekzistojne.
        await h.Db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");

        Assert.IsType<NoContent>(await AnalysesEndpoints.Delete(a.Id, h.Db, store, default));

        await using var check = h.NewContext();
        Assert.Empty(await check.Analyses.ToListAsync());
        Assert.Empty(await check.RoofSegments.ToListAsync());
        Assert.Empty(await check.RoofModels.ToListAsync());
        Assert.Empty(await check.SolarSummaries.ToListAsync());
        Assert.Empty(await check.BuildingFootprints.ToListAsync());
        Assert.Empty(store.Objects);
    }

    [Fact]
    public async Task DeletingAnAnalysisThatChangedReturnsConflictAndKeepsEverything()
    {
        using var h = new TestDb();
        var (a, store) = await Seed(h);
        await using var stale = h.NewContext();
        await stale.Analyses.SingleAsync();
        var newer = Guid.NewGuid();
        await h.Db.Analyses.ExecuteUpdateAsync(s => s.SetProperty(x => x.Revision, newer));

        Assert.IsType<Conflict<string>>(await AnalysesEndpoints.Delete(a.Id, stale, store, default));

        await using var check = h.NewContext();
        Assert.Single(await check.Analyses.ToListAsync());
        Assert.Single(await check.SolarSummaries.ToListAsync());
        Assert.Single(store.Objects);
    }
}
