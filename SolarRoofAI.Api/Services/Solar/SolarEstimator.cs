using Microsoft.Extensions.Options;

namespace SolarRoofAI.Api.Services.Solar;

public interface ISolarEstimator
{
    /// <param name="peakSunHoursPerDay">
    /// Prej ISolarProvider (lokacion-specifik). Nese osht null, perdoret vlera prej konfigurimit.
    /// </param>
    SolarEstimate EstimateFromArea(double roofAreaM2, double? peakSunHoursPerDay = null);
}

/// I vetmi vend ku bahet llogaritja heuristike. Me pat dy kopje (ketu edhe inline
/// ne endpoint-in recalculate-solar) do te thoshte qe te njejtat inputa jepnin
/// rezultate te ndryshme sapo njera kopje te ndryshohej.
public sealed class SolarEstimator(IOptions<SolarEstimationOptions> options) : ISolarEstimator
{
    private readonly SolarEstimationOptions _opt = options.Value;

    public SolarEstimate EstimateFromArea(double roofAreaM2, double? peakSunHoursPerDay = null)
    {
        var peakSunHours = peakSunHoursPerDay ?? _opt.PeakSunHoursPerDay;

        var panelAreaM2 = _opt.PanelWidthM * _opt.PanelHeightM;
        var usableAreaM2 = Math.Max(0, roofAreaM2) * _opt.UsableAreaFactor;

        var panels = panelAreaM2 <= 0 ? 0 : (int)Math.Floor(usableAreaM2 / panelAreaM2);
        var systemKw = panels * (_opt.PanelWatt / 1000.0);

        var performanceRatio = Math.Max(0, 1.0 - (_opt.SystemLossesPercent / 100.0));
        var kwhPerYear = systemKw * peakSunHours * 365.0 * performanceRatio;

        return new SolarEstimate(
            EstimatedKwhPerYear: Math.Round(kwhPerYear, 0),
            PeakSunHoursPerDay: peakSunHours,
            EstimatedPanelsFit: panels,
            EstimatedSystemKw: Math.Round(systemKw, 2),
            Provider: "heuristic");
    }
}
