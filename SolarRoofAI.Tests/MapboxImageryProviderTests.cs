using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SolarRoofAI.Api.Services.Imagery;

namespace SolarRoofAI.Tests;

public class MapboxImageryProviderTests
{
    private static readonly byte[] FakeJpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];

    private sealed class StubHandler(
        HttpStatusCode status,
        byte[]? body = null,
        string mediaType = "image/jpeg") : HttpMessageHandler
    {
        public Uri? LastRequestUri { get; private set; }
        public HttpMethod? LastMethod { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestUri = request.RequestUri;
            LastMethod = request.Method;

            var content = new ByteArrayContent(body ?? []);
            content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);

            return Task.FromResult(new HttpResponseMessage(status) { Content = content });
        }
    }

    private static MapboxImageryProvider Create(StubHandler handler, MapboxOptions? options = null)
    {
        var opt = options ?? new MapboxOptions { AccessToken = "pk.test-token" };

        var http = new HttpClient(handler) { BaseAddress = new Uri(opt.BaseUrl) };

        return new MapboxImageryProvider(
            http, Options.Create(opt), NullLogger<MapboxImageryProvider>.Instance);
    }

    private static ImageryRequest Pristina(int zoom = 20, int width = 640, int height = 640) =>
        new(42.6629, 21.1655, zoom, width, height);

    [Fact]
    public async Task ReturnsBytesContentTypeAndAttribution()
    {
        var handler = new StubHandler(HttpStatusCode.OK, FakeJpeg);

        var result = await Create(handler).GetRoofImageryAsync(Pristina(), default);

        Assert.Equal(FakeJpeg, result.Bytes);
        Assert.Equal("image/jpeg", result.ContentType);
        Assert.Equal("mapbox", result.Source);
        Assert.Equal("© Mapbox © OpenStreetMap © Maxar", result.Attribution);
    }

    /// Content type merret prej pergjigjes, jo prej supozimit — satellite kthen JPEG,
    /// style-t e tjere PNG.
    [Fact]
    public async Task ContentTypeComesFromTheResponse()
    {
        var handler = new StubHandler(HttpStatusCode.OK, FakeJpeg, "image/png");

        var result = await Create(handler).GetRoofImageryAsync(Pristina(), default);

        Assert.Equal("image/png", result.ContentType);
    }

    /// Mapbox e pret gjatesine para gjeresise — e kunderta jep nje lokacion krejt tjeter.
    [Fact]
    public async Task PutsLongitudeBeforeLatitude()
    {
        var handler = new StubHandler(HttpStatusCode.OK, FakeJpeg);

        await Create(handler).GetRoofImageryAsync(Pristina(), default);

        Assert.Contains("/static/21.1655,42.6629,20,0/", handler.LastRequestUri!.ToString());
    }

    [Fact]
    public async Task FormatsCoordinatesInvariantly()
    {
        var handler = new StubHandler(HttpStatusCode.OK, FakeJpeg);

        await Create(handler).GetRoofImageryAsync(new ImageryRequest(-1.5, 2.25), default);

        var url = handler.LastRequestUri!.ToString();
        Assert.Contains("/static/2.25,-1.5,", url);
    }

    [Fact]
    public async Task AppliesRetinaAndSize()
    {
        var handler = new StubHandler(HttpStatusCode.OK, FakeJpeg);

        await Create(handler).GetRoofImageryAsync(Pristina(width: 512, height: 400), default);

        Assert.Contains("/512x400@2x", handler.LastRequestUri!.ToString());
    }

    [Fact]
    public async Task RetinaCanBeDisabled()
    {
        var handler = new StubHandler(HttpStatusCode.OK, FakeJpeg);
        var opt = new MapboxOptions { AccessToken = "pk.test-token", Retina = false };

        await Create(handler, opt).GetRoofImageryAsync(Pristina(), default);

        Assert.DoesNotContain("@2x", handler.LastRequestUri!.ToString());
    }

    /// Nen MinZoom imazhi s'i sherben segmentimit, keshtu qe kerkesa ngrihet.
    [Fact]
    public async Task ZoomIsRaisedToTheConfiguredMinimum()
    {
        var handler = new StubHandler(HttpStatusCode.OK, FakeJpeg);

        await Create(handler).GetRoofImageryAsync(Pristina(zoom: 3), default);

        Assert.Contains(",17,0/", handler.LastRequestUri!.ToString());
    }

    [Fact]
    public async Task ZoomIsCappedAtTheMapboxMaximum()
    {
        var handler = new StubHandler(HttpStatusCode.OK, FakeJpeg);

        await Create(handler).GetRoofImageryAsync(Pristina(zoom: 99), default);

        Assert.Contains($",{MapboxOptions.MaxZoom},0/", handler.LastRequestUri!.ToString());
    }

    [Fact]
    public async Task DimensionsAreCappedAtTheMapboxMaximum()
    {
        var handler = new StubHandler(HttpStatusCode.OK, FakeJpeg);

        await Create(handler).GetRoofImageryAsync(Pristina(width: 5000, height: 5000), default);

        Assert.Contains($"/{MapboxOptions.MaxDimension}x{MapboxOptions.MaxDimension}",
            handler.LastRequestUri!.ToString());
    }

    /// Branding-u osht default-i i pajtueshem me kushtet e Mapbox.
    [Fact]
    public async Task BrandingIsKeptByDefault()
    {
        var handler = new StubHandler(HttpStatusCode.OK, FakeJpeg);

        await Create(handler).GetRoofImageryAsync(Pristina(), default);

        var url = handler.LastRequestUri!.ToString();
        Assert.DoesNotContain("logo=false", url);
        Assert.DoesNotContain("attribution=false", url);
    }

    [Fact]
    public async Task BrandingCanBeTurnedOff()
    {
        var handler = new StubHandler(HttpStatusCode.OK, FakeJpeg);
        var opt = new MapboxOptions { AccessToken = "pk.test-token", IncludeBranding = false };

        await Create(handler, opt).GetRoofImageryAsync(Pristina(), default);

        var url = handler.LastRequestUri!.ToString();
        Assert.Contains("logo=false", url);
        Assert.Contains("attribution=false", url);
    }

    /// Nje foto stock e servuar si catia e perdoruesit osht ma keq se nje deshtim i dukshem.
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task NonSuccessStatus_Throws(HttpStatusCode status)
    {
        var handler = new StubHandler(status);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Create(handler).GetRoofImageryAsync(Pristina(), default));
    }

    [Fact]
    public async Task EmptyBody_Throws()
    {
        var handler = new StubHandler(HttpStatusCode.OK, []);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Create(handler).GetRoofImageryAsync(Pristina(), default));
    }

    /// Token-i s'guxon me dal ne mesazhin e gabimit — ai perfundon ne FailureReason,
    /// qe kthehet nga API-ja.
    [Fact]
    public async Task ExceptionMessage_DoesNotLeakTheToken()
    {
        var handler = new StubHandler(HttpStatusCode.Unauthorized);
        var opt = new MapboxOptions { AccessToken = "pk.super-secret-value" };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Create(handler, opt).GetRoofImageryAsync(Pristina(), default));

        Assert.DoesNotContain("super-secret", ex.Message);
        Assert.DoesNotContain("pk.", ex.Message);
    }

    // ---- Meta ----

    [Fact]
    public async Task Meta_UsesHeadAndReportsAvailability()
    {
        var handler = new StubHandler(HttpStatusCode.OK, FakeJpeg);

        var meta = await Create(handler).GetRoofImageryMetaAsync(Pristina(), default);

        Assert.Equal(HttpMethod.Head, handler.LastMethod);
        Assert.True(meta.HasImagery);
        Assert.Equal("mapbox", meta.Source);
        Assert.Null(meta.CapturedAtUtc);
    }

    [Fact]
    public async Task Meta_ReportsMissingImageryWithoutThrowing()
    {
        var handler = new StubHandler(HttpStatusCode.NotFound);

        var meta = await Create(handler).GetRoofImageryMetaAsync(Pristina(), default);

        Assert.False(meta.HasImagery);
        Assert.Equal("mapbox", meta.Source);
    }

    // ---- Options ----

    [Theory]
    [InlineData("", true, false)]
    [InlineData("   ", true, false)]
    [InlineData("pk.token", false, false)]
    [InlineData("pk.token", true, true)]
    public void IsConfigured_RequiresBothTokenAndEnabled(string token, bool enabled, bool expected)
    {
        var opt = new MapboxOptions { AccessToken = token, Enabled = enabled };

        Assert.Equal(expected, opt.IsConfigured);
    }
}
