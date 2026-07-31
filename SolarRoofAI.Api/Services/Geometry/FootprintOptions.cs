namespace SolarRoofAI.Api.Services.Geometry;

/// Lidhet me seksionin "Footprints" ne appsettings.
public sealed class FootprintOptions
{
    public const string SectionName = "Footprints";

    /// Kur osht false, perdoret FakeRoofGeometryProvider (poligonet e vjetra hardcoded).
    public bool Enabled { get; set; } = true;

    /// Nese pika s'bie brenda asnje gjurme (geokodim i pasakte, ose ndertesa mungon
    /// ne dataset), pranohet ndertesa ma e afert brenda kesaj rrezeje.
    public double MaxMatchDistanceM { get; set; } = 25.0;

    /// URL-ja e listes se tile-ave per import. Publike, pa API key.
    public string DatasetLinksUrl { get; set; } =
        "https://minedbuildings.z5.web.core.windows.net/global-buildings/dataset-links.csv";

    /// Cilat rajone importohen. Emrat jane si ne kolonen "Location" te CSV-se.
    public string[] Regions { get; set; } = ["Kosovo"];

    /// Sa rreshta ne nje INSERT gjate importit.
    public int ImportBatchSize { get; set; } = 1000;
}
