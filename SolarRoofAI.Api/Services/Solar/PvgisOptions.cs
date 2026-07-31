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

    /// Sa dhjetore te koordinatave hyjne ne cache key. 3 dhjetore ≈ 110 m,
    /// ma imet se kaq rrezatimi s'ndryshon.
    public int CacheKeyDecimals { get; set; } = 3;
}
