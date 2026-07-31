using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using SolarRoofAI.Api.Domain;

namespace SolarRoofAI.Api.Services;

public interface IAnalysisEventHub
{
    IAsyncEnumerable<AnalysisProgressEvent> Subscribe(Guid analysisId, CancellationToken ct);
    void Publish(Guid analysisId, AnalysisProgressEvent ev);
    void Complete(Guid analysisId);
}

/// Nje kanal PER SUBSCRIBER, jo nje kanal per analize.
/// Me nje kanal te perbashket, dy klienta qe shikojne te njejten analize ia vjedhin
/// event-et njeri-tjetrit (kanali osht queue: cdo event lexohet nga nje lexues i vetem).
public sealed class AnalysisEventHub : IAnalysisEventHub
{
    private readonly ConcurrentDictionary<Guid, List<Channel<AnalysisProgressEvent>>> _subscribers = new();

    public int ActiveAnalysisCount => _subscribers.Count;

    public int SubscriberCount(Guid analysisId)
    {
        if (!_subscribers.TryGetValue(analysisId, out var list))
            return 0;

        lock (list) return list.Count;
    }

    public async IAsyncEnumerable<AnalysisProgressEvent> Subscribe(
        Guid analysisId, [EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<AnalysisProgressEvent>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

        Register(analysisId, channel);

        try
        {
            await foreach (var ev in channel.Reader.ReadAllAsync(ct))
                yield return ev;
        }
        finally
        {
            Unregister(analysisId, channel);
        }
    }

    /// Nese askush s'osht abonuar, event-i bjen ne toke — qellimisht.
    /// Buffering-u per subscriber-a qe s'ekzistojne osht pikerisht leak-u qe po shmanget.
    public void Publish(Guid analysisId, AnalysisProgressEvent ev)
    {
        if (!_subscribers.TryGetValue(analysisId, out var list))
            return;

        lock (list)
        {
            foreach (var channel in list)
                channel.Writer.TryWrite(ev);
        }
    }

    public void Complete(Guid analysisId)
    {
        if (!_subscribers.TryRemove(analysisId, out var list))
            return;

        lock (list)
        {
            foreach (var channel in list)
                channel.Writer.TryComplete();
        }
    }

    private void Register(Guid analysisId, Channel<AnalysisProgressEvent> channel)
    {
        while (true)
        {
            var list = _subscribers.GetOrAdd(analysisId, _ => []);

            lock (list)
            {
                // Nje Complete/Unregister paralel mundet me e ken hek listen prej dictionary-t
                // ndersa e mbanim. Nese ndodh, provo prej fillimit.
                if (_subscribers.TryGetValue(analysisId, out var current) && ReferenceEquals(current, list))
                {
                    list.Add(channel);
                    return;
                }
            }
        }
    }

    private void Unregister(Guid analysisId, Channel<AnalysisProgressEvent> channel)
    {
        if (!_subscribers.TryGetValue(analysisId, out var list))
            return;

        lock (list)
        {
            list.Remove(channel);
            channel.Writer.TryComplete();

            if (list.Count == 0)
                _subscribers.TryRemove(analysisId, out _);
        }
    }
}
