using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace SolarRoofAI.Api.Services.Solar;

/// Merr rrezatimin real prej PVGIS (EU JRC). Kerkesa bahet me peakpower=1 kWp,
/// keshtu qe E_y kthehet direkt si prodhim vjetor per kWp.
///
/// Asnje gabim ketu s'e rrezon analizen: cdo deshtim kthen null edhe
/// SolarEstimator bie ne vleren e konfiguruar.
public sealed class PvgisSolarProvider(
    HttpClient http,
    IMemoryCache cache,
    IOptions<PvgisOptions> pvgisOptions,
    IOptions<SolarEstimationOptions> solarOptions,
    ILogger<PvgisSolarProvider> logger) : ISolarProvider
{
    private readonly PvgisOptions _opt = pvgisOptions.Value;
    private readonly SolarEstimationOptions _solar = solarOptions.Value;

    public async Task<SolarResource?> GetResourceAsync(SolarQuery query, CancellationToken ct)
    {
        var (latitude, longitude) = (query.Latitude, query.Longitude);

        // Kendet e dhena prej perdoruesit (Modeli C) e mbivendosin skenarin e konfiguruar.
        var userSupplied = query.TiltDeg is not null || query.AzimuthNorthClockwise is not null;

        var tiltDeg = query.TiltDeg ?? _opt.FixedTiltDegrees;
        var aspectDeg = query.AzimuthNorthClockwise is { } az
            ? PvgisOptions.NorthClockwiseToPvgisAspect(az)
            : _opt.ToPvgisAspect();

        var decimals = Math.Clamp(_opt.CacheKeyDecimals, 0, 6);
        // Pjerresia edhe azimuti hyjne ne celes: po ndryshuan, rezultati i ruajtur s'vlen ma.
        var key = $"pvgis:{Math.Round(latitude, decimals).ToString(CultureInfo.InvariantCulture)}:" +
                  $"{Math.Round(longitude, decimals).ToString(CultureInfo.InvariantCulture)}:" +
                  $"{(userSupplied ? PvgisScenario.Fixed : _opt.Scenario)}:" +
                  $"{tiltDeg.ToString(CultureInfo.InvariantCulture)}:" +
                  $"{aspectDeg.ToString(CultureInfo.InvariantCulture)}";

        if (cache.TryGetValue<SolarResource>(key, out var cached) && cached is not null)
            return cached;

        var resource = await FetchWithRetryAsync(latitude, longitude, userSupplied, tiltDeg, aspectDeg, ct);

        // Veq sukseset ruhen ne cache — nje deshtim rrjeti s'guxon me u ngri per 30 dite.
        if (resource is not null)
            cache.Set(key, resource, TimeSpan.FromHours(Math.Max(1, _opt.CacheHours)));

        return resource;
    }

    /// Sa here u provua; e dyta thote nese ia vlen me provu perseri.
    private readonly record struct Attempt(SolarResource? Resource, bool Transient, TimeSpan? RetryAfter)
    {
        public static readonly Attempt Permanent = new(null, false, null);
        public static Attempt Retry(TimeSpan? after = null) => new(null, true, after);
        public static Attempt Ok(SolarResource r) => new(r, false, null);
    }

    /// Retry i kontrolluar §4.2: backoff eksponencial, veq per deshtime kalimtare,
    /// edhe duke respektuar Retry-After kur PVGIS-i e dergon.
    private async Task<SolarResource?> FetchWithRetryAsync(
        double latitude, double longitude,
        bool userSupplied, double tiltDeg, double aspectDeg,
        CancellationToken ct)
    {
        var maxAttempts = Math.Max(1, _opt.MaxAttempts);

        for (var attempt = 1; ; attempt++)
        {
            var result = await AttemptAsync(latitude, longitude, userSupplied, tiltDeg, aspectDeg, ct);

            if (result.Resource is not null) return result.Resource;

            if (!result.Transient || attempt >= maxAttempts)
            {
                if (result.Transient)
                {
                    logger.LogWarning(
                        "PVGIS deshtoi pas {Attempts} provash per ({Lat},{Lon}); po perdoret fallback-u.",
                        maxAttempts, latitude, longitude);
                }

                return null;
            }

            var delay = result.RetryAfter ?? TimeSpan.FromMilliseconds(
                Math.Max(0, _opt.RetryBaseDelayMs) * Math.Pow(2, attempt - 1));

            var cap = TimeSpan.FromSeconds(Math.Max(1, _opt.MaxRetryDelaySeconds));
            if (delay > cap) delay = cap;

            logger.LogInformation(
                "PVGIS: provë {Attempt}/{Max} deshtoi per ({Lat},{Lon}); prit {Delay}ms.",
                attempt, maxAttempts, latitude, longitude, (int)delay.TotalMilliseconds);

            if (delay > TimeSpan.Zero)
                await Task.Delay(delay, ct);
        }
    }

    private async Task<Attempt> AttemptAsync(
        double latitude, double longitude,
        bool userSupplied, double tiltDeg, double aspectDeg,
        CancellationToken ct)
    {
        // Kende te dhena -> gjithmone fixed; ndryshe ndiqet skenari i konfiguruar.
        var useOptimal = !userSupplied && _opt.UseOptimalAngles;
        var scenario = useOptimal ? PvgisScenario.Optimum : PvgisScenario.Fixed;

        // Modeli A: pjerresia e catise s'dihet. Ose e lem PVGIS-in me zgjedh kendet
        // ma te mira per lokacionin, ose i japim kende te deklaruara (Modeli C).
        //
        // Pa 'angle'/'aspect' edhe pa 'optimalangles', PVGIS supozon panel horizontal (0°),
        // qe e nenvleresonte prodhimin ndjeshem.
        var url = "PVcalc?" +
                  $"lat={latitude.ToString(CultureInfo.InvariantCulture)}" +
                  $"&lon={longitude.ToString(CultureInfo.InvariantCulture)}" +
                  "&peakpower=1" +
                  $"&loss={_solar.SystemLossesPercent.ToString(CultureInfo.InvariantCulture)}" +
                  (useOptimal
                      ? "&optimalangles=1"
                      : $"&angle={tiltDeg.ToString(CultureInfo.InvariantCulture)}" +
                        // Konventa e brendshme osht 0=veri/orar; PVGIS e do 0=jug.
                        $"&aspect={aspectDeg.ToString(CultureInfo.InvariantCulture)}") +
                  "&outputformat=json";

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _opt.TimeoutSeconds)));

            using var response = await http.GetAsync(url, timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                var transient = IsTransient(response.StatusCode);

                logger.LogWarning(
                    "PVGIS ktheu {StatusCode} per ({Lat},{Lon}) (kalimtar: {Transient}).",
                    (int)response.StatusCode, latitude, longitude, transient);

                return transient
                    ? Attempt.Retry(RetryAfter(response))
                    : Attempt.Permanent;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);

            if (!doc.RootElement.TryGetProperty("outputs", out var outputs) ||
                !outputs.TryGetProperty("totals", out var totals) ||
                !totals.TryGetProperty("fixed", out var fixedTotals))
            {
                logger.LogWarning("Pergjigja e PVGIS s'kishte outputs.totals.fixed per ({Lat},{Lon}).",
                    latitude, longitude);
                return Attempt.Permanent;
            }

            // H(i)_d = rrezatimi ditor ne planin e pjerret; E_y = prodhimi vjetor per kWp.
            if (!TryGetDouble(fixedTotals, "H(i)_d", out var peakSunHours) ||
                !TryGetDouble(fixedTotals, "E_y", out var specificYield))
            {
                logger.LogWarning("PVGIS s'ktheu H(i)_d ose E_y per ({Lat},{Lon}).", latitude, longitude);
                return Attempt.Permanent;
            }

            if (peakSunHours <= 0 || specificYield <= 0)
            {
                logger.LogWarning(
                    "PVGIS ktheu vlera jo-pozitive per ({Lat},{Lon}): H(i)_d={Psh}, E_y={Yield}.",
                    latitude, longitude, peakSunHours, specificYield);
                return Attempt.Permanent;
            }

            // Kendet qe PVGIS i ka perdorur — te skenarit, jo te catise.
            double? tilt = null, aspect = null;

            if (doc.RootElement.TryGetProperty("inputs", out var inputs) &&
                inputs.TryGetProperty("mounting_system", out var mount) &&
                mount.TryGetProperty("fixed", out var fixedMount))
            {
                if (fixedMount.TryGetProperty("slope", out var slope) &&
                    slope.TryGetProperty("value", out var slopeValue) &&
                    slopeValue.TryGetDouble(out var t))
                {
                    tilt = t;
                }

                if (fixedMount.TryGetProperty("azimuth", out var az) &&
                    az.TryGetProperty("value", out var azValue) &&
                    azValue.TryGetDouble(out var a))
                {
                    aspect = a;
                }
            }

            logger.LogInformation(
                "PVGIS per ({Lat},{Lon}), skenari {Scenario}: tilt {Tilt}°, aspect {Aspect}°, " +
                "{Psh} kWh/m²/dite, {Yield} kWh/vit per kWp.",
                latitude, longitude, scenario, tilt, aspect, peakSunHours, specificYield);

            return Attempt.Ok(new SolarResource(
                peakSunHours, specificYield, "pvgis", scenario, tilt, aspect));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // shutdown-i i vertete duhet me u percu tutje
        }
        catch (OperationCanceledException)
        {
            // Timeout i kesaj prove — ia vlen me provu perseri.
            logger.LogWarning("PVGIS bani timeout pas {Seconds}s per ({Lat},{Lon}).",
                _opt.TimeoutSeconds, latitude, longitude);
            return Attempt.Retry();
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Thirrja e PVGIS deshtoi per ({Lat},{Lon}).", latitude, longitude);
            return Attempt.Retry();
        }
        catch (JsonException ex)
        {
            // Nje pergjigje e paperpunueshme s'ndreqet me nje provë te dyte.
            logger.LogWarning(ex, "PVGIS ktheu JSON te pavlefshem per ({Lat},{Lon}).", latitude, longitude);
            return Attempt.Permanent;
        }
    }

    /// 429 edhe 5xx jane kalimtare; 408 po ashtu. Cdo 4xx tjeter osht gabim yni.
    private static bool IsTransient(System.Net.HttpStatusCode code) =>
        (int)code >= 500 ||
        code is System.Net.HttpStatusCode.TooManyRequests
             or System.Net.HttpStatusCode.RequestTimeout;

    private static TimeSpan? RetryAfter(HttpResponseMessage response)
    {
        var h = response.Headers.RetryAfter;
        if (h is null) return null;

        if (h.Delta is { } delta) return delta;

        if (h.Date is { } date)
        {
            var wait = date - DateTimeOffset.UtcNow;
            if (wait > TimeSpan.Zero) return wait;
        }

        return null;
    }

    private static bool TryGetDouble(JsonElement element, string property, out double value)
    {
        value = 0;

        return element.TryGetProperty(property, out var raw)
               && raw.ValueKind == JsonValueKind.Number
               && raw.TryGetDouble(out value);
    }
}
