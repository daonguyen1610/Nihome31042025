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
}
