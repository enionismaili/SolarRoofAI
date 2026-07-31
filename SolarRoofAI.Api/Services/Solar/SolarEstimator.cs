using Microsoft.Extensions.Options;

namespace SolarRoofAI.Api.Services.Solar;

public interface ISolarEstimator
{
    /// <param name="usableAreaM2">
    /// Siperfaqja TASHME e perdorshme. UsableAreaFactor aplikohet nga thirresi,
    /// kur ndertohet RoofModel — jo ketu, perndryshe numerohet dy here.
    /// </param>
    /// <param name="resource">
    /// Prej ISolarProvider (lokacion-specifik). Nese osht null, perdoren vlerat e konfigurimit.
    /// </param>
    SolarEstimate EstimateFromArea(double usableAreaM2, SolarResource? resource = null);
}

/// I vetmi vend ku bahet llogaritja heuristike. Me pat dy kopje (ketu edhe inline
/// ne endpoint-in recalculate-solar) do te thoshte qe te njejtat inputa jepnin
/// rezultate te ndryshme sapo njera kopje te ndryshohej.
public sealed class SolarEstimator(IOptions<SolarEstimationOptions> options) : ISolarEstimator
{
    private readonly SolarEstimationOptions _opt = options.Value;

    public SolarEstimate EstimateFromArea(double usableAreaM2, SolarResource? resource = null)
    {
        var peakSunHours = resource?.PeakSunHoursPerDay ?? _opt.PeakSunHoursPerDay;

        var panelAreaM2 = _opt.PanelWidthM * _opt.PanelHeightM;
        var usable = Math.Max(0, usableAreaM2);

        var panels = panelAreaM2 <= 0 ? 0 : (int)Math.Floor(usable / panelAreaM2);
        var systemKw = panels * (_opt.PanelWatt / 1000.0);

        var specificYield = resource?.SpecificYieldKwhPerKwp;
        double kwhPerYear;

        if (specificYield is > 0)
        {
            // Prodhimi i matur per kWp osht tashme NET prej humbjeve (temperature, AOI,
            // spektri, kabllot). Me e shumezu prapë me performanceRatio do t'i numronte dy here.
            kwhPerYear = systemKw * specificYield.Value;
        }
        else
        {
            // Fallback heuristik: rrezatim x koha x nje raport i sheshte performance.
            var performanceRatio = Math.Max(0, 1.0 - (_opt.SystemLossesPercent / 100.0));
            kwhPerYear = systemKw * peakSunHours * 365.0 * performanceRatio;
        }

        return new SolarEstimate(
            EstimatedKwhPerYear: Math.Round(kwhPerYear, 0),
            PeakSunHoursPerDay: peakSunHours,
            EstimatedPanelsFit: panels,
            EstimatedSystemKw: Math.Round(systemKw, 2),
            Provider: resource?.Provider ?? "heuristic");
    }
}
