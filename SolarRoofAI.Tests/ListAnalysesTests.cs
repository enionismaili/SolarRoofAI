using Microsoft.AspNetCore.Http.HttpResults;
using SolarRoofAI.Api.Contracts;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Endpoints;

namespace SolarRoofAI.Tests;

public class ListAnalysesTests
{
    private static async Task SeedAsync(TestDb h, int count)
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        for (var i = 0; i < count; i++)
        {
            h.Db.Analyses.Add(new Analysis
            {
                Latitude = 42.6629,
                Longitude = 21.1655,
                Status = AnalysisStatus.Pending,
                CreatedAtUtc = start.AddMinutes(i)   // me e ba rendin te parashikueshem
            });
        }

        await h.Db.SaveChangesAsync();
    }

    private static async Task<PagedResult<AnalysisListItem>> ListAsync(TestDb h, int? page = null, int? pageSize = null)
    {
        var result = await AnalysesEndpoints.List(h.NewContext(), page, pageSize);
        return Assert.IsType<Ok<PagedResult<AnalysisListItem>>>(result).Value!;
    }

    [Fact]
    public async Task DefaultsToFirstPage()
    {
        using var h = new TestDb();
        await SeedAsync(h, 55);

        var result = await ListAsync(h);

        Assert.Equal(1, result.Page);
        Assert.Equal(20, result.PageSize);
        Assert.Equal(20, result.Items.Count);
        Assert.Equal(55, result.TotalCount);
        Assert.Equal(3, result.TotalPages);
    }

    [Fact]
    public async Task ReturnsRequestedPage()
    {
        using var h = new TestDb();
        await SeedAsync(h, 55);

        var page3 = await ListAsync(h, page: 3, pageSize: 20);

        Assert.Equal(3, page3.Page);
        Assert.Equal(15, page3.Items.Count);   // 55 - 40
    }

    [Fact]
    public async Task NewestFirstAndPagesDoNotOverlap()
    {
        using var h = new TestDb();
        await SeedAsync(h, 30);

        var p1 = await ListAsync(h, page: 1, pageSize: 10);
        var p2 = await ListAsync(h, page: 2, pageSize: 10);

        Assert.True(p1.Items[0].CreatedAtUtc > p1.Items[^1].CreatedAtUtc);
        Assert.True(p1.Items[^1].CreatedAtUtc > p2.Items[0].CreatedAtUtc);
        Assert.Empty(p1.Items.Select(x => x.Id).Intersect(p2.Items.Select(x => x.Id)));
    }

    [Fact]
    public async Task PageSizeIsCappedSoAClientCannotRequestEverything()
    {
        using var h = new TestDb();
        await SeedAsync(h, 150);

        var result = await ListAsync(h, page: 1, pageSize: 5000);

        Assert.Equal(100, result.PageSize);
        Assert.Equal(100, result.Items.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task NonPositivePageClampsToFirstPage(int page)
    {
        using var h = new TestDb();
        await SeedAsync(h, 5);

        var result = await ListAsync(h, page: page);

        Assert.Equal(1, result.Page);
        Assert.Equal(5, result.Items.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public async Task NonPositivePageSizeFallsBackToTheDefault(int pageSize)
    {
        using var h = new TestDb();
        await SeedAsync(h, 5);

        var result = await ListAsync(h, pageSize: pageSize);

        Assert.Equal(20, result.PageSize);
    }

    [Fact]
    public async Task PageBeyondTheEndIsEmptyButStillReportsTotals()
    {
        using var h = new TestDb();
        await SeedAsync(h, 5);

        var result = await ListAsync(h, page: 99);

        Assert.Empty(result.Items);
        Assert.Equal(5, result.TotalCount);
        Assert.Equal(1, result.TotalPages);
    }

    [Fact]
    public async Task EmptyDatabaseReportsZeroPages()
    {
        using var h = new TestDb();

        var result = await ListAsync(h);

        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalCount);
        Assert.Equal(0, result.TotalPages);
    }

    [Fact]
    public async Task SegmentCountIsReportedPerAnalysis()
    {
        using var h = new TestDb();
        var analysis = new Analysis { Latitude = 1, Longitude = 2, Status = AnalysisStatus.Completed };
        h.Db.Analyses.Add(analysis);
        h.Db.RoofSegments.Add(new RoofSegment { AnalysisId = analysis.Id, GeoJson = "{}", AreaM2 = 1, Confidence = 0.5 });
        h.Db.RoofSegments.Add(new RoofSegment { AnalysisId = analysis.Id, GeoJson = "{}", AreaM2 = 2, Confidence = 0.6 });
        await h.Db.SaveChangesAsync();

        var result = await ListAsync(h);

        Assert.Equal(2, result.Items.Single().SegmentsCount);
    }
}
