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

    /// MODELI A — sa pjese e GJURMES 2D osht e instalueshme. Nje faktor i vetem
    /// mbi nje kontur te sheshte duhet t'i mbuloje njeheresh: orientimin, pjerresine,
    /// formen e catise (hip/dormer), oxhaqet, dritaret edhe setback-un.
    ///
    /// 0.25 osht kalibruar kunder nje catie reale ne Skenderaj, ku hyjne ~13 panele
    /// kurse gjurma e Microsoft-it osht 129.6 m². Vlerat e mehershme (0.65, pastaj
    /// 0.45) e mbivleresonin deri ne 2.2x. §5.5 — mos e ngrit pa validim te ri;
    /// nje pike e vetme matjeje s'osht kalibrim.
    public double UsableAreaFactor { get; set; } = 0.25;

    /// MODELI C — kur perdoruesi i vizaton vete faqet e catise, orientimi edhe
    /// forma jane tashme te zgjidhura prej tij. Mbetet veq setback-u edhe pengesat,
    /// keshtu qe faktori osht shume ma i larte se ai i Modelit A.
    public double DrawnRoofUsableFactor { get; set; } = 0.80;
}
