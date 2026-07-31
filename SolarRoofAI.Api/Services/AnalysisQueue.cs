using System.Threading.Channels;
namespace SolarRoofAI.Api.Services;

public sealed class AnalysisQueue : IAnalysisQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(
        new UnboundedChannelOptions 
        { 
            SingleReader = true, 
            SingleWriter = false 
        });
    
    public ValueTask EnqueueAsync(Guid analysisId, CancellationToken cT = default)
    
        => _channel.Writer.WriteAsync(analysisId, cT);
    
    public  ValueTask<Guid> DequeueAsync(CancellationToken cT = default)
        => _channel.Reader.ReadAsync(cT);
        
}