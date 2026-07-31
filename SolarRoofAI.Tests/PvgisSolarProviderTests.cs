using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SolarRoofAI.Api.Services.Solar;

namespace SolarRoofAI.Tests;

public class PvgisSolarProviderTests
{
    /// Pergjigje e prere prej PVGIS per Prishtinen, veq fushat qe lexon provideri.
    private const string PristinaResponse = """
    {
      "inputs": { "location": { "latitude": 42.6629, "longitude": 21.1655 } },
      "outputs": {
        "totals": {
          "fixed": { "E_d": 3.12, "E_m": 94.76, "E_y": 1137.15, "H(i)_d": 4.01, "l_total": -22.35 }
        }
      }
    }
    """;

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly (HttpStatusCode Status, string Body)[] _responses;

        public StubHandler(HttpStatusCode status, string body)
            : this([(status, body)]) { }

        /// Pergjigjet kthehen me radhe; e fundit perseritet.
        public StubHandler((HttpStatusCode Status, string Body)[] responses)
            => _responses = responses;

        public int CallCount { get; private set; }
        public Uri? LastRequestUri { get; private set; }
        public TimeSpan? RetryAfter { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var i = Math.Min(CallCount, _responses.Length - 1);
            CallCount++;
            LastRequestUri = request.RequestUri;

            var (status, body) = _responses[i];

            var response = new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };

            if (RetryAfter is { } ra)
                response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(ra);

            return Task.FromResult(response);
        }
    }

    private static PvgisSolarProvider Create(
        StubHandler handler,
        SolarEstimationOptions? solar = null,
        PvgisOptions? pvgis = null)
    {
        // Pa vonesa ne teste; retry-t testohen me numer thirrjesh, jo me kohe.
        var options = pvgis ?? new PvgisOptions { RetryBaseDelayMs = 0 };

        var http = new HttpClient(handler) { BaseAddress = new Uri(options.BaseUrl) };

        return new PvgisSolarProvider(
            http,
            new MemoryCache(new MemoryCacheOptions()),
            Options.Create(options),
            Options.Create(solar ?? new SolarEstimationOptions()),
            NullLogger<PvgisSolarProvider>.Instance);
    }

    [Fact]
    public async Task ParsesIrradianceAndSpecificYield()
    {
        var handler = new StubHandler(HttpStatusCode.OK, PristinaResponse);

        var result = await Create(handler).GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);

        Assert.NotNull(result);
        Assert.Equal(4.01, result!.PeakSunHoursPerDay);
        Assert.Equal(1137.15, result.SpecificYieldKwhPerKwp);
        Assert.Equal("pvgis", result.Provider);
    }

    /// Humbjet duhet me dal prej te njejtit konfigurim qe perdor SolarEstimator,
    /// perndryshe E_y edhe heuristika nisen prej dy numrave te ndryshem.
    [Fact]
    public async Task SendsConfiguredLossesAndUnitPeakPower()
    {
        var handler = new StubHandler(HttpStatusCode.OK, PristinaResponse);
        var solar = new SolarEstimationOptions { SystemLossesPercent = 11.5 };

        await Create(handler, solar).GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);

        var query = handler.LastRequestUri!.Query;
        Assert.Contains("loss=11.5", query);
        Assert.Contains("peakpower=1", query);
        Assert.Contains("lat=42.6629", query);
        Assert.Contains("lon=21.1655", query);
    }

    /// Koordinatat formatohen me InvariantCulture — nje kulture me presje dhjetore
    /// do ta prishte query-n.
    [Fact]
    public async Task FormatsCoordinatesInvariantly()
    {
        var handler = new StubHandler(HttpStatusCode.OK, PristinaResponse);

        await Create(handler).GetResourceAsync(new SolarQuery(-1.5, 2.25), default);

        var query = handler.LastRequestUri!.Query;
        Assert.Contains("lat=-1.5", query);
        Assert.Contains("lon=2.25", query);
        Assert.DoesNotContain(",", query);
    }

    [Fact]
    public async Task CachesByRoundedCoordinates()
    {
        var handler = new StubHandler(HttpStatusCode.OK, PristinaResponse);
        var provider = Create(handler);

        await provider.GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);
        await provider.GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);

        // 3 dhjetore ≈ 110 m: e njejta qelize, keshtu qe s'ka thirrje te dyte.
        await provider.GetResourceAsync(new SolarQuery(42.66291, 21.16552), default);

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task DifferentLocations_AreFetchedSeparately()
    {
        var handler = new StubHandler(HttpStatusCode.OK, PristinaResponse);
        var provider = Create(handler);

        await provider.GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);
        await provider.GetResourceAsync(new SolarQuery(41.3275, 19.8187), default);

        Assert.Equal(2, handler.CallCount);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task NonSuccessStatus_ReturnsNull(HttpStatusCode status)
    {
        var handler = new StubHandler(status, "nuk ka");

        var result = await Create(handler).GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);

        Assert.Null(result);
    }

    // ---- Retry (§4.2, §13) ----

    /// Nje 429 s'guxon me e humb rezultatin: provohet perseri.
    [Fact]
    public async Task RetriesAfterTooManyRequests()
    {
        var handler = new StubHandler(
        [
            (HttpStatusCode.TooManyRequests, "ngadale"),
            (HttpStatusCode.OK, PristinaResponse)
        ]);

        var result = await Create(handler).GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);

        Assert.NotNull(result);
        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task RetriesAfterServerError()
    {
        var handler = new StubHandler(
        [
            (HttpStatusCode.BadGateway, "s'osht mire"),
            (HttpStatusCode.OK, PristinaResponse)
        ]);

        var result = await Create(handler).GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);

        Assert.NotNull(result);
        Assert.Equal(2, handler.CallCount);
    }

    /// Nje kerkese e gabuar prej nesh s'ndreqet duke e perseritur.
    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task DoesNotRetryClientErrors(HttpStatusCode status)
    {
        var handler = new StubHandler(status, "gabim");

        await Create(handler).GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task GivesUpAfterMaxAttempts()
    {
        var handler = new StubHandler(HttpStatusCode.ServiceUnavailable, "poshte");
        var opt = new PvgisOptions { RetryBaseDelayMs = 0, MaxAttempts = 3 };

        var result = await Create(handler, pvgis: opt).GetResourceAsync(
            new SolarQuery(42.6629, 21.1655), default);

        Assert.Null(result);
        Assert.Equal(3, handler.CallCount);
    }

    [Fact]
    public async Task MaxAttemptsOfOneDisablesRetry()
    {
        var handler = new StubHandler(HttpStatusCode.ServiceUnavailable, "poshte");
        var opt = new PvgisOptions { RetryBaseDelayMs = 0, MaxAttempts = 1 };

        await Create(handler, pvgis: opt).GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);

        Assert.Equal(1, handler.CallCount);
    }

    /// Retry-After respektohet, po i kapur nga MaxRetryDelaySeconds qe nje header
    /// i cuditshem te mos e mbaje worker-in peng.
    [Fact]
    public async Task RetryAfterIsHonouredButCapped()
    {
        var handler = new StubHandler(
        [
            (HttpStatusCode.TooManyRequests, "ngadale"),
            (HttpStatusCode.OK, PristinaResponse)
        ])
        { RetryAfter = TimeSpan.FromHours(1) };

        var opt = new PvgisOptions { RetryBaseDelayMs = 0, MaxRetryDelaySeconds = 1 };

        var started = DateTime.UtcNow;
        var result = await Create(handler, pvgis: opt).GetResourceAsync(
            new SolarQuery(42.6629, 21.1655), default);
        var elapsed = DateTime.UtcNow - started;

        Assert.NotNull(result);
        Assert.Equal(2, handler.CallCount);
        Assert.InRange(elapsed, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(5));
    }

    /// JSON i pavlefshem s'osht kalimtar — mos e bombardo serverin per kot.
    [Fact]
    public async Task DoesNotRetryMalformedJson()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "not json at all");

        await Create(handler).GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);

        Assert.Equal(1, handler.CallCount);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("{}")]
    [InlineData("""{"outputs":{}}""")]
    [InlineData("""{"outputs":{"totals":{"fixed":{"E_y":1137.15}}}}""")]
    [InlineData("""{"outputs":{"totals":{"fixed":{"H(i)_d":"4.01","E_y":1137.15}}}}""")]
    public async Task MalformedOrIncompleteResponse_ReturnsNull(string body)
    {
        var handler = new StubHandler(HttpStatusCode.OK, body);

        var result = await Create(handler).GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);

        Assert.Null(result);
    }

    [Fact]
    public async Task NonPositiveValues_ReturnNull()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """{"outputs":{"totals":{"fixed":{"H(i)_d":0,"E_y":1137.15}}}}""");

        var result = await Create(handler).GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);

        Assert.Null(result);
    }

    /// Nje deshtim s'guxon me u ruajt ne cache per 30 dite — perndryshe nje ndarje
    /// e perkohshme rrjeti do ta ngrinte fallback-un.
    [Fact]
    public async Task FailuresAreNotCached()
    {
        var opt = new PvgisOptions { RetryBaseDelayMs = 0, MaxAttempts = 1 };
        var handler = new StubHandler(HttpStatusCode.InternalServerError, "gabim");
        var provider = Create(handler, pvgis: opt);

        await provider.GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);
        await provider.GetResourceAsync(new SolarQuery(42.6629, 21.1655), default);

        // Nje provë secila: po te ishte ruajtur ne cache, e dyta s'do te dilte fare.
        Assert.Equal(2, handler.CallCount);
    }
}
