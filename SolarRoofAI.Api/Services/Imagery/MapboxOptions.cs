namespace SolarRoofAI.Api.Services.Imagery;

/// Lidhet me seksionin "Mapbox" ne appsettings.
/// Token-i vjen prej user-secrets, kurrë prej appsettings.
public sealed class MapboxOptions
{
    public const string SectionName = "Mapbox";

    /// Kur osht false, perdoret LocalFileImageryProvider edhe nese token-i osht i vendosur.
    public bool Enabled { get; set; } = true;

    /// Mapbox access token (pk.* ose sk.*). user-secrets: "Mapbox:AccessToken".
    public string AccessToken { get; set; } = "";

    public string BaseUrl { get; set; } = "https://api.mapbox.com/";

    /// Owner-i edhe style-i i tiles. satellite-v9 osht satelit i paster, pa etiketa —
    /// etiketat mbi catia do ta ngatërronin segmentimin.
    public string StyleOwner { get; set; } = "mapbox";
    public string StyleId { get; set; } = "satellite-v9";

    /// @2x — dyfishon pikselet per te njejten zone. Per catia ia vlen.
    public bool Retina { get; set; } = true;

    /// Logo-ja edhe attribution-i futen brenda imazhit. Mapbox i kerkon si default;
    /// mos i fik pa e verifikuar planin tand, edhe pse ML-it i pengojne pak.
    public bool IncludeBranding { get; set; } = true;

    public int TimeoutSeconds { get; set; } = 15;

    /// Teksti qe ruhet ne ImageryResult.Attribution edhe shfaqet ne UI.
    public string Attribution { get; set; } = "© Mapbox © OpenStreetMap © Maxar";

    /// Imazhi s'osht i dobishem per catia nen kete zoom; kërkesat nen te ngrihen ketu.
    public int MinZoom { get; set; } = 17;

    /// Kufiri i Mapbox Static Images.
    public const int MaxZoom = 22;
    public const int MaxDimension = 1280;

    public bool IsConfigured => Enabled && !string.IsNullOrWhiteSpace(AccessToken);
}
