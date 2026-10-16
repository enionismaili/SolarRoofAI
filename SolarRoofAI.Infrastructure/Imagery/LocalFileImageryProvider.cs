using Microsoft.Extensions.Options;
using SolarRoofAI.Api.Services.Imagery;

namespace SolarRoofAI.Api.Services.Imagery;

public sealed class LocalFileImageryProvider(IOptions<LocalImageryOptions> options) : IImageryProvider
{
    public async Task<ImageryResult>GetRoofImageryAsync(ImageryRequest request, CancellationToken cT)
    {
        var path = options.Value.Path;

        if(string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("Imagery local path is not configured.");

        if(!File.Exists(path))
            throw new FileNotFoundException($"Imagery file not found: {path}", path);
        
        var bytes = await File.ReadAllBytesAsync(path, cT);

        var contentType = options.Value.ContentType ?? GuessContentType(path);
        return new ImageryResult(bytes, contentType, "local-file", null);
    
    }

    public Task<ImageryMetaResult> GetRoofImageryMetaAsync(ImageryRequest request, CancellationToken cT)
    {
        var path = options.Value.Path;

        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("Imagery local path is not configured.");

        if (!File.Exists(path))
            return Task.FromResult(new ImageryMetaResult(
                HasImagery: false,
                ContentType: null,
                Source: "local-file",
                CapturedAtUtc: null
            ));

        var contentType = options.Value.ContentType ?? GuessContentType(path);
        var capturedAtUtc = File.GetLastWriteTimeUtc(path);

        return Task.FromResult(new ImageryMetaResult(
            HasImagery: true,
            ContentType: contentType,
            Source: "local-file",
            CapturedAtUtc: capturedAtUtc
        ));
    }

    private static string GuessContentType(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };
    }
}

public sealed class LocalImageryOptions
{
    public string Path {get; set;} = "";
    public string? ContentType {get; set;}
}