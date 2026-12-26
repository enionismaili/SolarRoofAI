using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
    [Fact]
    public async Task RecentLeaseIsNotStolenByAnotherInstance()
    {
        using var h = new WorkerHarness();
        var active = await h.SeedAsync(AnalysisStatus.Processing);
        await using (var db = h.NewContext())
            await db.Analyses.Where(a => a.Id == active.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.StartedAtUtc, DateTime.UtcNow));
        Assert.Equal(0, await Create(h).RecoverAsync(default));
        Assert.Equal(AnalysisStatus.Processing, (await h.ReloadAsync(active.Id)).Status);
        Assert.Equal(active.Revision, (await h.ReloadAsync(active.Id)).Revision);
    }

    [Fact]
    public async Task ExpiredLeaseIsResetAndItsOwnerTokenInvalidated()
    {
        using var h = new WorkerHarness();
        var active = await h.SeedAsync(AnalysisStatus.Processing);
        var expiredAt = DateTime.UtcNow - TimeSpan.FromHours(1);
        await using (var db = h.NewContext())
            await db.Analyses.Where(a => a.Id == active.Id).ExecuteUpdateAsync(s => s
                .SetProperty(a => a.StartedAtUtc, expiredAt)
                .SetProperty(a => a.FailureCode, "stale"));
        Assert.Equal(1, await Create(h).RecoverAsync(default));
        var saved = await h.ReloadAsync(active.Id);
        Assert.Equal(AnalysisStatus.Pending, saved.Status);
        Assert.NotEqual(active.Revision, saved.Revision);
        Assert.Null(saved.StartedAtUtc);
        Assert.Null(saved.FailureCode);
    }

    [Fact]
    public async Task RepeatedSweepsDoNotDuplicateQueuedWork()
    {
        using var h = new WorkerHarness();
        var a = await h.SeedAsync();
        await Create(h).RecoverAsync(default);
        await Create(h).RecoverAsync(default);
        Assert.Equal(a.Id, await h.Queue.DequeueAsync());
        using var ct = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await h.Queue.DequeueAsync(ct.Token));
    }

    private sealed class FailsOnce(IServiceScopeFactory inner) : IServiceScopeFactory
    {
        private int _calls;
        public IServiceScope CreateScope() => Interlocked.Increment(ref _calls) == 1
            ? throw new InvalidOperationException("temporary database initialization failure")
            : inner.CreateScope();
    }

    [Fact]
    public async Task ServiceRetriesAfterInitialFailureWithoutRestart()
    {
        using var h = new WorkerHarness();
        var a = await h.SeedAsync();
        using var service = new AnalysisRecoveryService(new FailsOnce(h.ScopeFactory), h.Queue,
            NullLogger<AnalysisRecoveryService>.Instance) { SweepDelay = TimeSpan.FromMilliseconds(10) };
        await service.StartAsync(default);
        try
        {
            using var ct = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            Assert.Equal(a.Id, await h.Queue.DequeueAsync(ct.Token));
        }
        finally { await service.StopAsync(default); }
    }
}
