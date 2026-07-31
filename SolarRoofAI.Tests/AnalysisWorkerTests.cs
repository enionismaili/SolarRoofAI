using System.Diagnostics;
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
}
