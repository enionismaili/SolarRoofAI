using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Services;

namespace SolarRoofAI.Tests;

public class AnalysisRecoveryServiceTests
{
    private static AnalysisRecoveryService Create(WorkerHarness h) =>
        new(h.ScopeFactory, h.Queue, NullLogger<AnalysisRecoveryService>.Instance);

    /// Nxjerr cka osht ne queue pa u blloku pafundesisht.
    private static async Task<List<Guid>> DrainQueue(WorkerHarness h, int expected)
    {
        var ids = new List<Guid>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        try
        {
            for (var i = 0; i < expected; i++)
                ids.Add(await h.Queue.DequeueAsync(cts.Token));
        }
        catch (OperationCanceledException) { }

        return ids;
    }

    [Fact]
    public async Task ReEnqueuesPendingAnalyses()
    {
        using var h = new WorkerHarness();
        var a = await h.SeedAsync(AnalysisStatus.Pending);
        var b = await h.SeedAsync(AnalysisStatus.Pending);

        var recovered = await Create(h).RecoverAsync(CancellationToken.None);

        Assert.Equal(2, recovered);
        var queued = await DrainQueue(h, 2);
        Assert.Equal(2, queued.Count);
        Assert.Contains(a.Id, queued);
        Assert.Contains(b.Id, queued);
    }

    [Fact]
    public async Task ResetsStuckProcessingBackToPending()
    {
        using var h = new WorkerHarness();
        var stuck = await h.SeedAsync(AnalysisStatus.Processing);

        var recovered = await Create(h).RecoverAsync(CancellationToken.None);

        Assert.Equal(1, recovered);

        var saved = await h.ReloadAsync(stuck.Id);
        Assert.Equal(AnalysisStatus.Pending, saved.Status);

        var queued = await DrainQueue(h, 1);
        Assert.Contains(stuck.Id, queued);
    }

    [Fact]
    public async Task LeavesCompletedAndFailedAlone()
    {
        using var h = new WorkerHarness();
        var completed = await h.SeedAsync(AnalysisStatus.Completed);
        var failed = await h.SeedAsync(AnalysisStatus.Failed);

        var recovered = await Create(h).RecoverAsync(CancellationToken.None);

        Assert.Equal(0, recovered);
        Assert.Equal(AnalysisStatus.Completed, (await h.ReloadAsync(completed.Id)).Status);
        Assert.Equal(AnalysisStatus.Failed, (await h.ReloadAsync(failed.Id)).Status);
        Assert.Empty(await DrainQueue(h, 1));
    }
}
