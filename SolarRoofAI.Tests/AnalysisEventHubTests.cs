using System.Diagnostics;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Services;

namespace SolarRoofAI.Tests;

public class AnalysisEventHubTests
{
    private static AnalysisProgressEvent Ev(string type) =>
        new(type, $"msg-{type}", null, DateTime.UtcNow);

    private static async Task WaitUntil(Func<bool> condition, string what, int timeoutMs = 3000)
    {
        var sw = Stopwatch.StartNew();
        while (!condition() && sw.ElapsedMilliseconds < timeoutMs)
            await Task.Delay(10);

        if (!condition())
            throw new TimeoutException($"Timed out waiting for: {what}");
    }

    /// Nis nje subscriber ne background dhe kthen listen ku mblidhen event-et.
    private static (Task Loop, List<AnalysisProgressEvent> Received) StartSubscriber(
        AnalysisEventHub hub, Guid id, CancellationToken ct)
    {
        var received = new List<AnalysisProgressEvent>();
        var loop = Task.Run(async () =>
        {
            try
            {
                await foreach (var ev in hub.Subscribe(id, ct))
                    lock (received) received.Add(ev);
            }
            catch (OperationCanceledException) { }
        }, CancellationToken.None);

        return (loop, received);
    }

    [Fact]
    public async Task PublishedEvent_ReachesEverySubscriber()
    {
        var hub = new AnalysisEventHub();
        var id = Guid.NewGuid();
        using var cts = new CancellationTokenSource();

        var a = StartSubscriber(hub, id, cts.Token);
        var b = StartSubscriber(hub, id, cts.Token);
        await WaitUntil(() => hub.SubscriberCount(id) == 2, "both subscribers registered");

        hub.Publish(id, Ev("progress"));

        await WaitUntil(() =>
        {
            lock (a.Received) lock (b.Received)
                return a.Received.Count == 1 && b.Received.Count == 1;
        }, "both subscribers received the event");

        cts.Cancel();
        await Task.WhenAll(a.Loop, b.Loop);
    }

    [Fact]
    public async Task SubscriberIsReleased_WhenStreamEnds()
    {
        var hub = new AnalysisEventHub();
        var id = Guid.NewGuid();
        using var cts = new CancellationTokenSource();

        var s = StartSubscriber(hub, id, cts.Token);
        await WaitUntil(() => hub.SubscriberCount(id) == 1, "subscriber registered");

        cts.Cancel();
        await s.Loop;

        Assert.Equal(0, hub.SubscriberCount(id));
        Assert.Equal(0, hub.ActiveAnalysisCount);
    }

    [Fact]
    public async Task Complete_EndsSubscriberStream()
    {
        var hub = new AnalysisEventHub();
        var id = Guid.NewGuid();
        using var cts = new CancellationTokenSource();

        var s = StartSubscriber(hub, id, cts.Token);
        await WaitUntil(() => hub.SubscriberCount(id) == 1, "subscriber registered");

        hub.Publish(id, Ev("completed"));
        hub.Complete(id);

        await s.Loop.WaitAsync(TimeSpan.FromSeconds(3));

        Assert.Single(s.Received);
        Assert.Equal(0, hub.ActiveAnalysisCount);
    }

    [Fact]
    public void PublishWithoutSubscribers_RetainsNothing()
    {
        var hub = new AnalysisEventHub();

        for (var i = 0; i < 100; i++)
            hub.Publish(Guid.NewGuid(), Ev("progress"));

        Assert.Equal(0, hub.ActiveAnalysisCount);
    }
}
