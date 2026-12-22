using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.Tests.Services;

public class BoqForecastRulesTests
{
    [Theory]
    [InlineData(100, 94.99, false)]
    [InlineData(100, 95, true)]
    [InlineData(100, 101, true)]
    [InlineData(0, 1, false)]
    public void A_forecast_applies_from_95_percent_of_a_line_that_has_a_quantity(double approved, double used, bool applies) =>
        Assert.Equal(applies, BoqLimitRules.ForecastApplies((decimal)approved, (decimal)used));

    [Theory]
    [InlineData("m3", 100, 106, true)]
    [InlineData(" M3 ", 100, 100, true)]
    [InlineData("m3", 100, 106.000001, false)]
    [InlineData("m3", 110, 100, false)]
    [InlineData("m2", 100, 100, false)]
    public void A_forecast_stands_until_the_item_changes_or_uses_more_than_expected(
        string unit, double approved, double used, bool stands) =>
        Assert.Equal(stands, BoqLimitRules.ForecastStands(Forecast(used: 96, quantity: 10), unit,
            (decimal)approved, (decimal)used));

    [Fact]
    public void Only_an_expected_total_above_the_BOQ_is_over()
    {
        Assert.Equal(6m, BoqLimitRules.ForecastOver(Forecast(used: 96, quantity: 10), 100m));
        Assert.Null(BoqLimitRules.ForecastOver(Forecast(used: 96, quantity: 4), 100m));
    }

    private static ProjectBoqForecast Forecast(decimal used, decimal quantity) =>
        new() { Unit = "m3", ApprovedQuantity = 100m, UsedQuantity = used, Quantity = quantity };
}
