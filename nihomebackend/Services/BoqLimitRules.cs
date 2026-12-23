using NihomeBackend.Models;

namespace NihomeBackend.Services;

// NICON BOQ thresholds per line (PRD v2, M5): yellow 85%, orange 95%, red above 100%.
public static class BoqLimitRules
{
    // A line with no quantity (a discount, a VO reduction, a blank) cannot be bought, so no list offers it and no
    // contract line may point to it. The same test as an expression for queries that run in the database.
    public const string NotSelectableCode = "BOQ_LINE_NOT_SELECTABLE";
    public static bool IsSelectable(decimal approvedQuantity) => approvedQuantity > 0m;
    public static readonly System.Linq.Expressions.Expression<Func<ProjectBoqLine, bool>> Selectable = line => line.ApprovedQuantity > 0m;

    public static BoqUsageLevel Classify(decimal approvedQuantity, decimal usedQuantity) =>
        approvedQuantity <= 0m || usedQuantity > approvedQuantity ? BoqUsageLevel.Red
        : usedQuantity >= approvedQuantity * 0.95m ? BoqUsageLevel.Orange
        : usedQuantity >= approvedQuantity * 0.85m ? BoqUsageLevel.Yellow
        : BoqUsageLevel.Normal;

    // #740: from 95% the QS records how much is still needed to finish the item. A reminder only.
    public static bool ForecastApplies(decimal approvedQuantity, decimal usedQuantity) =>
        approvedQuantity > 0m && Classify(approvedQuantity, usedQuantity) >= BoqUsageLevel.Orange;

    public static bool SameUnit(string left, string right) =>
        string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>False when the item changed since, or has used more than the forecast expected in total.</summary>
    public static bool ForecastStands(ProjectBoqForecast forecast, string unit, decimal approvedQuantity, decimal usedQuantity) =>
        SameUnit(forecast.Unit, unit) && forecast.ApprovedQuantity == approvedQuantity &&
        usedQuantity <= forecast.UsedQuantity + forecast.Quantity;

    /// <summary>How far the expected total goes over the BOQ, or null when it does not.</summary>
    public static decimal? ForecastOver(ProjectBoqForecast forecast, decimal approvedQuantity)
    {
        var over = forecast.UsedQuantity + forecast.Quantity - approvedQuantity;
        return over > 0m ? over : null;
    }
}
