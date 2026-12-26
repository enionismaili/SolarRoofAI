namespace SolarRoofAI.Api.Services.Storage;

/// Ruajtja e imazheve jashte DB-se. IImageryProvider e merr imazhin, IImageryStore e ruan.
public interface IImageryStore
{
    /// Ngarkon imazhin dhe kthen object key-in qe ruhet ne DB.
    Task<string> PutAsync(Guid analysisId, byte[] bytes, string contentType, CancellationToken ct, Guid? attemptId = null);

    /// Kthen null nese objekti nuk ekziston.
    Task<StoredImagery?> GetAsync(string objectKey, CancellationToken ct);

    Task DeleteAsync(string objectKey, CancellationToken ct);
}

public sealed record StoredImagery(Stream Content, string ContentType, long ContentLength);

public static class ImageryKeys
{
    /// A worker attempt writes its own object; old workers cannot overwrite newer imagery.
    public static string For(Guid analysisId, string? contentType, Guid? attemptId = null) =>
        attemptId is { } attempt
            ? $"analyses/{analysisId:D}/{attempt:D}/imagery{ExtensionFor(contentType)}"
            : $"analyses/{analysisId:D}/imagery{ExtensionFor(contentType)}";

    public static string ExtensionFor(string? contentType) => contentType?.ToLowerInvariant() switch
    {
        "image/png" => ".png",
        "image/jpeg" or "image/jpg" => ".jpg",
        "image/webp" => ".webp",
        _ => ".bin"
    };
}
