namespace SolarRoofAI.Api.Services.Imagery;

public interface IImageryProvider
{
    Task<ImageryResult> GetRoofImageryAsync(ImageryRequest request, CancellationToken ct);
}