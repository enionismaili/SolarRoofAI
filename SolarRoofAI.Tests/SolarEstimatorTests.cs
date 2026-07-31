using Microsoft.Extensions.Options;
using SolarRoofAI.Api.Services.Solar;

namespace SolarRoofAI.Tests;

public class SolarEstimatorTests
{
    private static SolarEstimator Create(SolarEstimationOptions? options = null) =>
        new(Options.Create(options ?? new SolarEstimationOptions()));

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void NonPositiveArea_YieldsNothing(double area)
    {
        var result = Create().EstimateFromArea(area, peakSunHoursPerDay: 4.2);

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
        var result = Create().EstimateFromArea(53.8, peakSunHoursPerDay: 4.2);

        Assert.Equal(22, result.EstimatedPanelsFit);
        Assert.Equal(9.57, result.EstimatedSystemKw);
        Assert.Equal(12617, result.EstimatedKwhPerYear);
        Assert.Equal(4.2, result.PeakSunHoursPerDay);
    }

    [Fact]
    public void SuppliedPeakSunHours_DrivesTheYield()
    {
        var low = Create().EstimateFromArea(53.8, peakSunHoursPerDay: 3.0);
        var high = Create().EstimateFromArea(53.8, peakSunHoursPerDay: 5.0);

        Assert.Equal(3.0, low.PeakSunHoursPerDay);
        Assert.Equal(5.0, high.PeakSunHoursPerDay);
        Assert.True(high.EstimatedKwhPerYear > low.EstimatedKwhPerYear);
        Assert.Equal(low.EstimatedPanelsFit, high.EstimatedPanelsFit);
    }

    [Fact]
    public void FallsBackToConfiguredPeakSunHours_WhenNoneSupplied()
    {
        var estimator = Create(new SolarEstimationOptions { PeakSunHoursPerDay = 3.7 });

        var result = estimator.EstimateFromArea(53.8);

        Assert.Equal(3.7, result.PeakSunHoursPerDay);
    }

    [Fact]
    public void ConfiguredPanelSpecs_ChangeTheResult()
    {
        var bigPanels = Create(new SolarEstimationOptions
        {
            PanelWatt = 600,
            PanelWidthM = 2.0,
            PanelHeightM = 2.0
        });

        var result = bigPanels.EstimateFromArea(53.8, peakSunHoursPerDay: 4.2);

        // 45.73 m² te perdorshme / 4 m² per panel = 11 panele; 11 * 600W = 6.6 kW
        Assert.Equal(11, result.EstimatedPanelsFit);
        Assert.Equal(6.6, result.EstimatedSystemKw);
    }

    [Fact]
    public void ConfiguredLosses_ReduceTheYield()
    {
        var lossless = Create(new SolarEstimationOptions { SystemLossesPercent = 0 });
        var lossy = Create(new SolarEstimationOptions { SystemLossesPercent = 50 });

        var a = lossless.EstimateFromArea(53.8, peakSunHoursPerDay: 4.2);
        var b = lossy.EstimateFromArea(53.8, peakSunHoursPerDay: 4.2);

        // Cdo rezultat rrumbullakoset veç, keshtu qe gjysma s'bie saktesisht — toleranca 1 kWh.
        var half = a.EstimatedKwhPerYear / 2;
        Assert.InRange(b.EstimatedKwhPerYear, half - 1, half + 1);
    }

    [Fact]
    public void UsableAreaFactor_LimitsPanelCount()
    {
        var full = Create(new SolarEstimationOptions { UsableAreaFactor = 1.0 });
        var half = Create(new SolarEstimationOptions { UsableAreaFactor = 0.5 });

        Assert.True(full.EstimateFromArea(53.8).EstimatedPanelsFit >
                    half.EstimateFromArea(53.8).EstimatedPanelsFit);
    }
}
