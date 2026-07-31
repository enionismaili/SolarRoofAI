namespace SolarRoofAI.Api.Services.Solar;

/// Lidhet me seksionin "SolarEstimation" ne appsettings.
/// INSTALLER OVERRIDE (future): keto vlera me u zhvendos per-installer ne DB,
/// ose me ardh si parametra prej frontendit te CreateAnalysisRequest.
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

    /// Sa % e siperfaqes reale osht e instalueshme (roof complexity/shading).
    public double UsableAreaFactor { get; set; } = 0.85;
}
