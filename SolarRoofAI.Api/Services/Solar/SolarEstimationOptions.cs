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

    /// Sa % e siperfaqes reale osht e instalueshme (setbacks, oxhaqe, dritare catie).
    public double UsableAreaFactor { get; set; } = 0.85;

    // ---- Forma e catise ----
    // Gjurma e ndertesës osht projeksion HORIZONTAL. Pa rindertim 3D nuk dihet
    // as pjerresia as orientimi, keshtu qe keto jane supozime te deklaruara.
    // Shih docs/solar-api.md — pikerisht keto do t'i jepte nje rindertim LoD2.

    /// Pjerresia e supozuar. Siperfaqja e catise = gjurma / cos(pjerresi).
    public double AssumedPitchDegrees { get; set; } = 35.0;

    /// Azimuti i supozuar ne KONVENTEN E BRENDSHME: 0 = veri, ne kahje orare.
    /// 180 = jug. Adapter-i i PVGIS e konverton — mos i perziej dy konventat.
    public double AssumedAzimuthNorthClockwise { get; set; } = 180.0;

    /// Sa pjese e siperfaqes se catise osht e orientuar mire. Per nje catie me dy ujë
    /// veq njera anë shikon nga jugu, prandaj ~0.5. Catia e sheshte do t'i afrohej 1.0.
    public double WellOrientedFraction { get; set; } = 0.5;

    /// Gjurma horizontale -> siperfaqja e PLOTE e catise. Pa filtrin e orientimit:
    /// ate e apliokon thirresi, qe hapat te mbeten te dukshem.
    public double RoofSurfaceFromFootprint(double footprintAreaM2)
    {
        if (footprintAreaM2 <= 0) return 0;

        var pitch = Math.Clamp(AssumedPitchDegrees, 0, 85);

        return footprintAreaM2 / Math.Cos(pitch * Math.PI / 180.0);
    }

    /// Konventa e brendshme (0=veri, orar) -> konventa e PVGIS (0=jug, 90=perendim, -90=lindje).
    public double ToPvgisAspect()
    {
        var aspect = (AssumedAzimuthNorthClockwise - 180.0) % 360.0;

        if (aspect > 180.0) aspect -= 360.0;
        if (aspect <= -180.0) aspect += 360.0;

        return aspect;
    }
}
