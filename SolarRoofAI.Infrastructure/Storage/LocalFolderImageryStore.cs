using Microsoft.Extensions.Options;

namespace SolarRoofAI.Api.Services.Storage;

public sealed class LocalImageryStoreOptions
{
    public string RootPath { get; set; } = "";
}

/// Fallback per dev-in kur R2 credentials s'jane vendosur ende.
/// I njejti kontrakt si R2ImageryStore, veq shkruan ne disk.
public sealed class LocalFolderImageryStore(
    IOptions<LocalImageryStoreOptions> options,
    ILogger<LocalFolderImageryStore> logger) : IImageryStore
{
    private readonly string _root = options.Value.RootPath;

    public async Task<string> PutAsync(Guid analysisId, byte[] bytes, string contentType, CancellationToken ct, Guid? attemptId = null)
    {
        var key = ImageryKeys.For(analysisId, contentType, attemptId);
        var path = ResolvePath(key);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, bytes, ct);

        logger.LogInformation("Imagery u ruajt lokalisht: {Path} ({ByteCount} bytes)", path, bytes.Length);
        return key;
    }

    public Task<StoredImagery?> GetAsync(string objectKey, CancellationToken ct)
    {
        var path = ResolvePath(objectKey);

        if (!File.Exists(path))
            return Task.FromResult<StoredImagery?>(null);

        var contentType = ContentTypeFor(Path.GetExtension(path));
        var stream = File.OpenRead(path);

        return Task.FromResult<StoredImagery?>(new StoredImagery(stream, contentType, stream.Length));
    }

    public Task DeleteAsync(string objectKey, CancellationToken ct)
    {
        var path = ResolvePath(objectKey);

        if (File.Exists(path))
            File.Delete(path);

        return Task.CompletedTask;
    }

    /// Object key vjen prej DB-se, keshtu qe duhet me u siguru se s'del jashte root-it (path traversal).
    private string ResolvePath(string objectKey)
    {
        var combined = Path.GetFullPath(Path.Combine(_root, objectKey));
        var root = Path.GetFullPath(_root);

        if (!combined.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidOperationException($"Object key jashte root-it: {objectKey}");

        return combined;
    }

    private static string ContentTypeFor(string extension) => extension.ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        _ => "application/octet-stream"
    };
}
