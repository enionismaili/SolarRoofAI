namespace SolarRoofAI.Api.Services.Solar;

/// Lidhet me seksionin "Pvgis" ne appsettings.
/// PVGIS (EU Joint Research Centre) osht falas edhe pa API key.
public sealed class PvgisOptions
{
    public const string SectionName = "Pvgis";

    /// Kur osht false, perdoret FakeSolarProvider (offline dev / test).
    public bool Enabled { get; set; } = true;

    public string BaseUrl { get; set; } = "https://re.jrc.ec.europa.eu/api/v5_3/";

    /// PVGIS s'osht ne rrugen kritike: nese s'pergjigjet shpejt, ma mire fallback
    /// se me e mbajt worker-in peng.
    public int TimeoutSeconds { get; set; } = 10;

    /// Rrezatimi osht klimatologjik (mesatare shumevjecare) — s'ndryshon prej dite ne dite,
    /// keshtu qe cache-i mundet me kon i gjate. 30 dite.
    public int CacheHours { get; set; } = 720;

    /// Sa here provohet nje kerkese perpara se te dorezohemi. 1 = pa retry.
    public int MaxAttempts { get; set; } = 3;

    /// Baza e backoff-it eksponencial: 500ms, 1000ms, 2000ms ...
    /// Vendose 0 ne teste.
    public int RetryBaseDelayMs { get; set; } = 500;

    /// Kufi mbi Retry-After qe e dergon serveri, qe nje header i cuditshem
    /// te mos e mbaje worker-in peng.
    public int MaxRetryDelaySeconds { get; set; } = 10;

    /// Sa dhjetore te koordinatave hyjne ne cache key. 3 dhjetore ≈ 110 m,
    /// ma imet se kaq rrezatimi s'ndryshon.
    public int CacheKeyDecimals { get; set; } = 3;

    // ---- Skenari (§5.4 Modeli A) ----
    // Pjerresia e catise s'dihet, keshtu qe prodhimi llogaritet mbi nje skenar
    // TE DEKLARUAR. Keto kende s'jane te catise reale — mos i paraqit si te tilla.

    /// PvgisScenario.Optimum ose PvgisScenario.Fixed.
    public string Scenario { get; set; } = PvgisScenario.Optimum;

    /// Perdoret veq kur Scenario = "fixed".
    public double FixedTiltDegrees { get; set; } = 35.0;

    /// Konventa e brendshme: 0 = veri, orar. 180 = jug. Veq kur Scenario = "fixed".
    public double FixedAzimuthNorthClockwise { get; set; } = 180.0;

    public bool UseOptimalAngles =>
        string.Equals(Scenario, PvgisScenario.Optimum, StringComparison.OrdinalIgnoreCase);

    /// Konventa e brendshme (0=veri, orar) -> konventa e PVGIS (0=jug, 90=perendim, -90=lindje).
    public double ToPvgisAspect() => NorthClockwiseToPvgisAspect(FixedAzimuthNorthClockwise);

    public static double NorthClockwiseToPvgisAspect(double northClockwise)
    {
        var aspect = (northClockwise - 180.0) % 360.0;

        if (aspect > 180.0) aspect -= 360.0;
        if (aspect <= -180.0) aspect += 360.0;

        return aspect;
    }
}

public static class PvgisScenario
{
    /// PVGIS i zgjedh vete kendet ma te mira per lokacionin.
    public const string Optimum = "optimum";

    /// Kende te dhena prej konfigurimit ose perdoruesit (Modeli C).
    public const string Fixed = "fixed";
}
