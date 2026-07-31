namespace SolarRoofAI.Api.Services.Solar;

/// Lidhet me seksionin "SolarEstimation" ne appsettings.
/// INSTALLER OVERRIDE (future): keto vlera me u zhvendos per-installer ne DB,
/// ose me ardh si parametra prej frontendit te CreateAnalysisRequest.
///
/// Modeli A (footprint-only): pjerresia edhe orientimi i catise mbeten te panjohur.
/// Kendet e perdorura per prodhimin jane te SKENARIT te PVGIS — shih PvgisOptions.
public sealed class SolarEstimationOptions
{
    public const string SectionName = "SolarEstimation";

    /// Panel rezidencial (MVP default).
    public int PanelWatt { get; set; } = 435;

    public double PanelWidthM { get; set; } = 1.134;
    public double PanelHeightM { get; set; } = 1.762;

    /// PVWatts default.
    public double SystemLossesPercent { get; set; } = 14.0;

    /// Fallback kur ISolarProvider s'jep vlere per lokacionin.
    public double PeakSunHoursPerDay { get; set; } = 4.2;

    /// Sa pjese e GJURMES osht e instalueshme: setback nga skajet, oxhaqe, dritare
    /// catie, faqe te keq-orientuara. §5.5 — fallback derisa te kete panel packing
    /// gjeometrik, edhe s'guxon me kon tepër optimist pa validim lokal.
    public double UsableAreaFactor { get; set; } = 0.65;
}
