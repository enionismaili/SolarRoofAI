namespace SolarRoofAI.Api.Services.Solar;

/// Burimi diellor per nje lokacion. Kthen veq ato qe dihen prej koordinatave —
/// panelet edhe kW-t varen prej siperfaqes se catise, keshtu qe i llogarit ISolarEstimator.
public interface ISolarProvider
{
    /// Kthen null nese burimi s'osht i disponueshem (rrjeti, timeout, lokacion jashte mbulimit).
    /// Thirresi atehere bie ne fallback-un e konfiguruar ne SolarEstimation.
    Task<SolarResource?> GetResourceAsync(SolarQuery query, CancellationToken ct);
}

/// <param name="TiltDeg">
/// Pjerresia e dhene prej perdoruesit (Modeli C). Null -> perdoret skenari i konfiguruar.
/// </param>
/// <param name="AzimuthNorthClockwise">
/// Orientimi ne konventen e brendshme: 0 = veri, orar. Null -> skenari i konfiguruar.
/// </param>
public record SolarQuery(
    double Latitude,
    double Longitude,
    double? TiltDeg = null,
    double? AzimuthNorthClockwise = null
);

/// <param name="PeakSunHoursPerDay">
/// Rrezatimi ditor ne planin e pjerret (kWh/m²/dite). Te PVGIS: H(i)_d.
/// </param>
/// <param name="SpecificYieldKwhPerKwp">
/// Prodhimi vjetor per kWp te instaluar, NET prej te gjitha humbjeve (te PVGIS: E_y).
/// Nese jepet, perdoret drejtperdrejt — humbjet s'guxojne me u aplikuar dy here.
/// Null kur provideri jep veq rrezatim.
/// </param>
/// <param name="Scenario">PvgisScenario.Optimum ose .Fixed — mbi cilin skenar osht llogaritur.</param>
/// <param name="TiltDeg">Pjerresia e SKENARIT, jo e catise reale.</param>
/// <param name="PvgisAspect">Orientimi i skenarit ne konventen e PVGIS (0=jug).</param>
public record SolarResource(
    double PeakSunHoursPerDay,
    double? SpecificYieldKwhPerKwp,
    string Provider,
    string? Scenario = null,
    double? TiltDeg = null,
    double? PvgisAspect = null
);

/// Rezultati perfundimtar, pasi siperfaqja e catise osht marre parasysh.
public record SolarEstimate(
    double EstimatedKwhPerYear,
    double PeakSunHoursPerDay,
    int EstimatedPanelsFit,
    double EstimatedSystemKw,
    string Provider
);
