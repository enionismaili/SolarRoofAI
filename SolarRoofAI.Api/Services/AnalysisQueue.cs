using System.Threading.Channels;
using System.Collections.Concurrent;
namespace SolarRoofAI.Api.Services;

public sealed class AnalysisQueue : IAnalysisQueue
{
    private readonly ConcurrentDictionary<Guid, byte> _queued = new();
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(
        new UnboundedChannelOptions 
        { 
            SingleReader = true, 
            SingleWriter = false 
        });
    
    public ValueTask EnqueueAsync(Guid analysisId, CancellationToken cT = default)
    {
        cT.ThrowIfCancellationRequested();
        if (_queued.TryAdd(analysisId, 0)) _channel.Writer.TryWrite(analysisId);
        return ValueTask.CompletedTask;
    }

    public async ValueTask<Guid> DequeueAsync(CancellationToken cT = default)
    {
        var id = await _channel.Reader.ReadAsync(cT);
        _queued.TryRemove(id, out _);
        return id;
    }
}
