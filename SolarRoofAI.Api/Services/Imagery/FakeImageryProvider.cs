namespace SolarRoofAI.Api.Services.Imagery;

public sealed class FakeImageryProvider : IImageryProvider
{
    public Task<ImageryResult> GetRoofImageryAsync(ImageryRequest request, CancellationToken ct)
    {
        // per momentin e kthejna t'zbrazet, sa per me testu arkitekturen
        // kur t'lidhet me Google, atehere mushet me bytes pernime
        var result = new ImageryResult(
            Bytes: Array.Empty<byte>(),
            ContentType: "image/png",
            Source: "fake",
            Attribution: null
        );

        return Task.FromResult(result);
    }

    public Task<ImageryMetaResult> GetRoofImageryMetaAsync(ImageryRequest request, CancellationToken ct)
    {
        return Task.FromResult(new ImageryMetaResult(
            HasImagery: false,
            ContentType: "image/png",
            Source: "fake",
            CapturedAtUtc: null
        ));
    }
}