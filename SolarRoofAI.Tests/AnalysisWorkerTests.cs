using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Services.Storage;
using Microsoft.AspNetCore.Http.HttpResults;
using SolarRoofAI.Api.Endpoints;
using SolarRoofAI.Api.Domain;

namespace SolarRoofAI.Tests;

public class AnalysisWorkerTests
{
    private static async Task WaitUntil(Func<Task<bool>> condition, string what, int timeoutMs = 5000)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (await condition()) return;
            await Task.Delay(20);
        }
        throw new TimeoutException($"Timed out waiting for: {what}");
    }

    [Fact]
    public async Task CompletesPendingAnalysis()
    {
        using var h = new WorkerHarness();
        var analysis = await h.SeedAsync();

        var worker = h.CreateWorker();
        await worker.StartAsync(CancellationToken.None);
        await h.Queue.EnqueueAsync(analysis.Id);

        await WaitUntil(async () => (await h.ReloadAsync(analysis.Id)).Status == AnalysisStatus.Completed,
            "analysis completed");

        await worker.StopAsync(CancellationToken.None);

        var saved = await h.ReloadAsync(analysis.Id);
        Assert.Equal(AnalysisStatus.Completed, saved.Status);
        Assert.NotNull(saved.ImageryObjectKey);
        Assert.Single(h.Store.Objects);
    }

    [Fact]
    public async Task PublishesProgressEventsForSubscribers()
    {
        using var h = new WorkerHarness();
        var analysis = await h.SeedAsync();

        var received = new List<AnalysisProgressEvent>();
        using var cts = new CancellationTokenSource();
        var subscription = Task.Run(async () =>
        {
            try
            {
                await foreach (var ev in h.Hub.Subscribe(analysis.Id, cts.Token))
                    lock (received) received.Add(ev);
            }
            catch (OperationCanceledException) { }
        }, CancellationToken.None);

        await WaitUntil(() => Task.FromResult(h.Hub.SubscriberCount(analysis.Id) == 1), "subscriber registered");

        var worker = h.CreateWorker();
        await worker.StartAsync(CancellationToken.None);
        await h.Queue.EnqueueAsync(analysis.Id);

        await WaitUntil(() =>
        {
            lock (received) return Task.FromResult(received.Any(e => e.Type == "completed"));
        }, "a 'completed' event was published");

        await worker.StopAsync(CancellationToken.None);
        cts.Cancel();
        await subscription;

        lock (received)
        {
            Assert.Contains(received, e => e.Type == "processing");
            Assert.Contains(received, e => e.Type == "completed");
            Assert.All(received, e => Assert.False(string.IsNullOrWhiteSpace(e.Message)));
        }
    }

    [Fact]
    public async Task PublishesFailedEventWhenProcessingThrows()
    {
        using var h = new WorkerHarness();
        h.Processor.ThrowOnProcess = new InvalidOperationException("imagery provider down");
        var analysis = await h.SeedAsync();

        var received = new List<AnalysisProgressEvent>();
        using var cts = new CancellationTokenSource();
        var subscription = Task.Run(async () =>
        {
            try
            {
                await foreach (var ev in h.Hub.Subscribe(analysis.Id, cts.Token))
                    lock (received) received.Add(ev);
            }
            catch (OperationCanceledException) { }
        }, CancellationToken.None);

        await WaitUntil(() => Task.FromResult(h.Hub.SubscriberCount(analysis.Id) == 1), "subscriber registered");

        var worker = h.CreateWorker();
        await worker.StartAsync(CancellationToken.None);
        await h.Queue.EnqueueAsync(analysis.Id);

        await WaitUntil(async () => (await h.ReloadAsync(analysis.Id)).Status == AnalysisStatus.Failed,
            "analysis failed");

        await worker.StopAsync(CancellationToken.None);
        cts.Cancel();
        await subscription;

        var saved = await h.ReloadAsync(analysis.Id);
        Assert.Equal(AnalysisStatus.Failed, saved.Status);

        // §10: teksti i brendshem i perjashtimit s'guxon me dal si kontrate API.
        Assert.Equal(AnalysisFailureCode.UnexpectedError, saved.FailureCode);
        Assert.True(saved.FailureRetryable);
        Assert.NotNull(saved.FailureReason);
        Assert.DoesNotContain("imagery provider down", saved.FailureReason!);

        lock (received)
            Assert.Contains(received, e => e.Type == "failed");
    }
    [Fact]
    public async Task ExpiredAttemptCannotOverwriteNewOwnerResults()
    {
        using var h = new WorkerHarness();
        var old = await h.SeedAsync();
        var next = await h.SeedAsync();
        var newRevision = Guid.NewGuid();
        Exception? callbackFailure = null;
        h.Processor.BeforeProcess = async (analysis, ct) =>
        {
            if (analysis.Id != old.Id) return;
            try
            {
            await using var db = h.NewContext();
            await db.Analyses.Where(a => a.Id == old.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.Revision, newRevision), ct);
            db.SolarSummaries.Add(new SolarSummary { AnalysisId = old.Id, EstimatedKwhPerYear = 777 });
            await db.SaveChangesAsync(ct);
            }
            catch (Exception ex) { callbackFailure = ex; throw; }
        };
        using var worker = h.CreateWorker();
        await worker.StartAsync(default);
        try
        {
            await h.Queue.EnqueueAsync(old.Id);
            await h.Queue.EnqueueAsync(next.Id);
            await WaitUntil(async () => (await h.ReloadAsync(next.Id)).Status == AnalysisStatus.Completed, "second analysis completed");
            var saved = await h.ReloadAsync(old.Id);
            Assert.Null(callbackFailure);
            Assert.Equal(newRevision, saved.Revision);
            Assert.Equal(AnalysisStatus.Processing, saved.Status);
            await using var db = h.NewContext();
            Assert.Equal(777, (await db.SolarSummaries.SingleAsync(a => a.AnalysisId == old.Id)).EstimatedKwhPerYear);
        }
        finally { await worker.StopAsync(default); }
    }

    [Fact]
    public async Task TimeoutFailsTheAttemptAndWorkerContinues()
    {
        using var h = new WorkerHarness();
        var timedOut = await h.SeedAsync();
        var next = await h.SeedAsync();
        h.Processor.BeforeProcess = async (a, ct) =>
        {
            if (a.Id == timedOut.Id) await Task.Delay(Timeout.Infinite, ct);
        };
        using var worker = h.CreateWorker(TimeSpan.FromMilliseconds(200));
        await worker.StartAsync(default);
        try
        {
            await h.Queue.EnqueueAsync(timedOut.Id);
            await h.Queue.EnqueueAsync(next.Id);
            await WaitUntil(async () => (await h.ReloadAsync(next.Id)).Status == AnalysisStatus.Completed, "worker continues after timeout");
            var saved = await h.ReloadAsync(timedOut.Id);
            Assert.Equal(AnalysisStatus.Failed, saved.Status);
            Assert.Equal(AnalysisFailureCode.AnalysisTimedOut, saved.FailureCode);
            Assert.True(saved.FailureRetryable);
        }
        finally { await worker.StopAsync(default); }
    }

    [Fact]
    public async Task ShutdownLeavesRecoverableLeaseInsteadOfFailure()
    {
        using var h = new WorkerHarness();
        var a = await h.SeedAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Processor.BeforeProcess = async (_, ct) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
        };
        using var worker = h.CreateWorker();
        await worker.StartAsync(default);
        await h.Queue.EnqueueAsync(a.Id);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await worker.StopAsync(default);
        var saved = await h.ReloadAsync(a.Id);
        Assert.Equal(AnalysisStatus.Processing, saved.Status);
        Assert.NotNull(saved.StartedAtUtc);
        Assert.Null(saved.FailureCode);
    }

    [Fact]
    public async Task CancellationDiscardsTheResultAndClosesTheEventStream()
    {
        using var h = new WorkerHarness();
        var a = await h.SeedAsync();
        h.Processor.BeforeProcess = async (_, _) =>
        {
            await using var db = h.NewContext();
            await AnalysesEndpoints.UpdateStatus(a.Id, new(AnalysisStatus.Cancelled), db);
        };
        var stream = Task.Run(async () => { await foreach (var _ in h.Hub.Subscribe(a.Id, default)) { } });
        await WaitUntil(() => Task.FromResult(h.Hub.SubscriberCount(a.Id) == 1), "subscriber registered");
        using var worker = h.CreateWorker();
        await worker.StartAsync(default);
        try
        {
            await h.Queue.EnqueueAsync(a.Id);
            await stream.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(AnalysisStatus.Cancelled, (await h.ReloadAsync(a.Id)).Status);
            await using var db = h.NewContext();
            Assert.Empty(await db.SolarSummaries.ToListAsync());
        }
        finally { await worker.StopAsync(default); }
    }

    [Fact]
    public async Task StaleCancellationCannotOverwriteCompletedWorkerResult()
    {
        using var h = new WorkerHarness();
        var a = await h.SeedAsync();
        await using var stale = h.NewContext();
        h.Processor.BeforeProcess = async (_, _) => { await stale.Analyses.SingleAsync(); };
        using var worker = h.CreateWorker();
        await worker.StartAsync(default);
        try
        {
            await h.Queue.EnqueueAsync(a.Id);
            await WaitUntil(async () => (await h.ReloadAsync(a.Id)).Status == AnalysisStatus.Completed, "worker completion");
            Assert.IsType<Conflict<string>>(await AnalysesEndpoints.UpdateStatus(a.Id, new(AnalysisStatus.Cancelled), stale));
            Assert.Equal(AnalysisStatus.Completed, (await h.ReloadAsync(a.Id)).Status);
        }
        finally { await worker.StopAsync(default); }
    }
}
