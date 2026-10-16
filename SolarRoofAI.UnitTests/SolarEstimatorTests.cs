using Microsoft.Extensions.Options;
using SolarRoofAI.Api.Services.Solar;

namespace SolarRoofAI.UnitTests;

public class SolarEstimatorTests
{
    private static SolarEstimator Create(SolarEstimationOptions? options = null) =>
        new(Options.Create(options ?? new SolarEstimationOptions()));

    /// Estimator-i merr siperfaqe TASHME te perdorshme. 53.8 m² catie x 0.85 = 45.73 m².
    private const double Usable = 45.73;

    /// Burim qe jep veq rrezatim — estimator-i perdor heuristiken e vet.
    private static SolarResource Psh(double peakSunHours) => new(peakSunHours, null, "test");

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void NonPositiveArea_YieldsNothing(double area)
    {
        var result = Create().EstimateFromArea(area, Psh(4.2));

        Assert.Equal(0, result.EstimatedPanelsFit);
        Assert.Equal(0, result.EstimatedSystemKw);
        Assert.Equal(0, result.EstimatedKwhPerYear);
    }

    /// 53.8 m² catie: 53.8 * 0.85 = 45.73 m² te perdorshme;
    /// paneli = 1.134 * 1.762 = 1.998108 m² -> 22 panele;
    /// 22 * 435W = 9.57 kW; 9.57 * 4.2 * 365 * 0.86 = 12617 kWh/vit.
    [Fact]
    public void ComputesPanelsSystemSizeAndAnnualYield()
    {
        var result = Create().EstimateFromArea(Usable, Psh(4.2));

        Assert.Equal(22, result.EstimatedPanelsFit);
        Assert.Equal(9.57, result.EstimatedSystemKw);
        Assert.Equal(12617, result.EstimatedKwhPerYear);
        Assert.Equal(4.2, result.PeakSunHoursPerDay);
    }

    [Fact]
    public void SuppliedPeakSunHours_DrivesTheYield()
    {
        var low = Create().EstimateFromArea(Usable, Psh(3.0));
        var high = Create().EstimateFromArea(Usable, Psh(5.0));

        Assert.Equal(3.0, low.PeakSunHoursPerDay);
        Assert.Equal(5.0, high.PeakSunHoursPerDay);
        Assert.True(high.EstimatedKwhPerYear > low.EstimatedKwhPerYear);
        Assert.Equal(low.EstimatedPanelsFit, high.EstimatedPanelsFit);
    }

    [Fact]
    public void FallsBackToConfiguredPeakSunHours_WhenNoResource()
    {
        var estimator = Create(new SolarEstimationOptions { PeakSunHoursPerDay = 3.7 });

        var result = estimator.EstimateFromArea(Usable);

        Assert.Equal(3.7, result.PeakSunHoursPerDay);
        Assert.Equal("heuristic", result.Provider);
    }

    [Fact]
    public void ConfiguredPanelSpecs_ChangeTheResult()
    {
        var bigPanels = Create(new SolarEstimationOptions
        {
            PanelWatt = 600,
            PanelWidthM = 2.0,
            PanelHeightM = 2.0,
            UsableAreaFactor = 0.85
        });

        var result = bigPanels.EstimateFromArea(Usable, Psh(4.2));

        // 45.73 m² te perdorshme / 4 m² per panel = 11 panele; 11 * 600W = 6.6 kW
        Assert.Equal(11, result.EstimatedPanelsFit);
        Assert.Equal(6.6, result.EstimatedSystemKw);
    }

    [Fact]
    public void ConfiguredLosses_ReduceTheYield()
    {
        var lossless = Create(new SolarEstimationOptions { SystemLossesPercent = 0 });
        var lossy = Create(new SolarEstimationOptions { SystemLossesPercent = 50 });

        var a = lossless.EstimateFromArea(Usable, Psh(4.2));
        var b = lossy.EstimateFromArea(Usable, Psh(4.2));

        // Cdo rezultat rrumbullakoset veç, keshtu qe gjysma s'bie saktesisht — toleranca 1 kWh.
        var half = a.EstimatedKwhPerYear / 2;
        Assert.InRange(b.EstimatedKwhPerYear, half - 1, half + 1);
    }

    /// Regresion: UsableAreaFactor u aplikua nje here ne processor EDHE nje here ketu,
    /// keshtu qe faktori efektiv binte ne 0.65² = 0.4225 edhe roofModel.usableAreaM2
    /// s'perputhej me panelet e raportuara. Estimator-i s'guxon me e prek ma.
    [Fact]
    public void EstimatorDoesNotApplyUsableAreaFactorAgain()
    {
        var a = Create(new SolarEstimationOptions { UsableAreaFactor = 1.0 });
        var b = Create(new SolarEstimationOptions { UsableAreaFactor = 0.1 });

        Assert.Equal(a.EstimateFromArea(Usable).EstimatedPanelsFit,
                     b.EstimateFromArea(Usable).EstimatedPanelsFit);
    }

    // ---- Specific yield (PVGIS) ----

    /// E_y osht NET prej humbjeve. 9.57 kW * 1137.15 kWh/kWp = 10883 kWh/vit,
    /// pa u aplikuar performanceRatio-ja e dyte.
    [Fact]
    public void SpecificYield_IsUsedDirectly_WithoutReapplyingLosses()
    {
        var pvgis = new SolarResource(4.01, 1137.15, "pvgis");

        var result = Create().EstimateFromArea(Usable, pvgis);

        Assert.Equal(9.57, result.EstimatedSystemKw);
        Assert.InRange(result.EstimatedKwhPerYear, 10882, 10884);
        Assert.Equal("pvgis", result.Provider);
    }

    /// Nese humbjet do te aplikoheshin dy here, ndryshimi i SystemLossesPercent
    /// do ta levizte rezultatin. S'guxon.
    [Fact]
    public void SpecificYield_DoesNotShrinkWhenConfiguredLossesChange()
    {
        var pvgis = new SolarResource(4.01, 1137.15, "pvgis");

        var a = Create(new SolarEstimationOptions { SystemLossesPercent = 0 })
            .EstimateFromArea(Usable, pvgis);

        var b = Create(new SolarEstimationOptions { SystemLossesPercent = 40 })
            .EstimateFromArea(Usable, pvgis);

        Assert.Equal(a.EstimatedKwhPerYear, b.EstimatedKwhPerYear);
    }

    /// Heuristika e mbivleresonte prodhimin sepse nje raport i sheshte 14% s'i mbulon
    /// humbjet e temperatures, AOI-se edhe spektrit qe PVGIS i mat.
    [Fact]
    public void SpecificYield_ProducesLowerYieldThanTheFlatHeuristic()
    {
        var estimator = Create();

        var heuristic = estimator.EstimateFromArea(Usable, Psh(4.01));
        var measured = estimator.EstimateFromArea(Usable, new SolarResource(4.01, 1137.15, "pvgis"));

        Assert.True(measured.EstimatedKwhPerYear < heuristic.EstimatedKwhPerYear);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void NonPositiveSpecificYield_FallsBackToTheHeuristic(double specificYield)
    {
        var estimator = Create();

        var result = estimator.EstimateFromArea(Usable, new SolarResource(4.2, specificYield, "broken"));
        var heuristic = estimator.EstimateFromArea(Usable, Psh(4.2));

        Assert.Equal(heuristic.EstimatedKwhPerYear, result.EstimatedKwhPerYear);
    }
}
