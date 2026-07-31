using System.Globalization;
using Microsoft.Extensions.Options;

namespace SolarRoofAI.Api.Services.Imagery;

/// Merr pamje satelitore prej Mapbox Static Images API.
///
/// Ndryshe prej ISolarProvider, ketu s'ka fallback: me servu nje foto stock
/// si me kon catia e perdoruesit osht ma keq se me deshtu haptas. Deshtimet
/// hidhen tutje edhe analiza shenohet Failed me nje arsye.
public sealed class MapboxImageryProvider(
    HttpClient http,
    IOptions<MapboxOptions> options,
    ILogger<MapboxImageryProvider> logger) : IImageryProvider
{
    private readonly MapboxOptions _opt = options.Value;

    public const string SourceName = "mapbox";

    public async Task<ImageryResult> GetRoofImageryAsync(ImageryRequest request, CancellationToken ct)
    {
        var url = BuildUrl(request);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _opt.TimeoutSeconds)));

        using var response = await http.GetAsync(url, timeout.Token);

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(
                $"Mapbox ktheu {(int)response.StatusCode} per ({request.Latitude},{request.Longitude}).");

        var bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token);

        if (bytes.Length == 0)
            throw new InvalidOperationException(
                $"Mapbox ktheu 0 byte per ({request.Latitude},{request.Longitude}).");

        // Satellite styles kthejne JPEG, te tjerat PNG — merre prej pergjigjes, mos e supozo.
        var contentType = response.Content.Headers.ContentType?.MediaType ?? "image/png";

        logger.LogInformation(
            "Mapbox: {Bytes} byte, {ContentType}, zoom {Zoom} per ({Lat},{Lon}).",
            bytes.Length, contentType, ClampZoom(request.Zoom), request.Latitude, request.Longitude);

        return new ImageryResult(bytes, contentType, SourceName, _opt.Attribution);
    }

    public async Task<ImageryMetaResult> GetRoofImageryMetaAsync(ImageryRequest request, CancellationToken cT)
    {
        // HEAD: a ka imazh per kete lokacion, pa i shkarku byte-t.
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cT);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _opt.TimeoutSeconds)));

            using var head = new HttpRequestMessage(HttpMethod.Head, BuildUrl(request));
            using var response = await http.SendAsync(head, timeout.Token);

            return new ImageryMetaResult(
                HasImagery: response.IsSuccessStatusCode,
                ContentType: response.Content.Headers.ContentType?.MediaType,
                Source: SourceName,
                // Mapbox s'e ekspozon daten e fluturimit ne Static Images API.
                CapturedAtUtc: null);
        }
        catch (OperationCanceledException) when (cT.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            logger.LogWarning(ex, "Kontrolli i imagery-se te Mapbox deshtoi per ({Lat},{Lon}).",
                request.Latitude, request.Longitude);

            return new ImageryMetaResult(false, null, SourceName, null);
        }
    }

    private string BuildUrl(ImageryRequest request)
    {
        var zoom = ClampZoom(request.Zoom);
        var width = Math.Clamp(request.Width, 1, MapboxOptions.MaxDimension);
        var height = Math.Clamp(request.Height, 1, MapboxOptions.MaxDimension);

        var lon = request.Longitude.ToString(CultureInfo.InvariantCulture);
        var lat = request.Latitude.ToString(CultureInfo.InvariantCulture);
        var retina = _opt.Retina ? "@2x" : "";

        // {lon},{lat},{zoom},{bearing} — Mapbox e do gjatesine e para.
        var path = $"styles/v1/{_opt.StyleOwner}/{_opt.StyleId}/static/" +
                   $"{lon},{lat},{zoom},0/{width}x{height}{retina}";

        var query = $"?access_token={Uri.EscapeDataString(_opt.AccessToken)}";

        if (!_opt.IncludeBranding)
            query += "&attribution=false&logo=false";

        return path + query;
    }

    private int ClampZoom(int zoom) =>
        Math.Clamp(zoom, Math.Clamp(_opt.MinZoom, 0, MapboxOptions.MaxZoom), MapboxOptions.MaxZoom);
}
