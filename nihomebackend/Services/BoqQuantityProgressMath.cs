namespace NihomeBackend.Services;

public sealed record BoqQuantityLine(string ItemCode, decimal ApprovedQuantity, decimal BudgetUnitPrice);

public sealed record BoqQuantityProgress(decimal? Percent, IReadOnlyList<string> UnmatchedCodes);

/// <summary>Share of the approved BOQ that certified owner QS batches have covered (issue #644, FR-068).</summary>
public static class BoqQuantityProgressMath
{
    /// <param name="lines">Lines of the approved Execution BOQ in force.</param>
    /// <param name="doneByItemCode">Certified quantity per item code; codes match ignoring letter case, as the database groups them.</param>
    public static BoqQuantityProgress Calculate(IReadOnlyList<BoqQuantityLine> lines,
        IReadOnlyDictionary<string, decimal> doneByItemCode)
    {
        var usable = lines.Where(line => line.ApprovedQuantity > 0).ToList();
        var done = doneByItemCode.GroupBy(row => row.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Value), StringComparer.OrdinalIgnoreCase);
        var unmatched = done.Keys
            .Where(code => !lines.Any(line => string.Equals(line.ItemCode, code, StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.Ordinal).ToList();
        if (usable.Count == 0) return new(null, unmatched);

        var weights = usable.Select(line => line.ApprovedQuantity * line.BudgetUnitPrice).ToList();
        if (weights.Sum() <= 0) weights = usable.Select(_ => 1m).ToList();
        var ratios = usable.Select(line =>
            Math.Clamp(done.GetValueOrDefault(line.ItemCode) / line.ApprovedQuantity, 0m, 1m)).ToList();
        var percent = ratios.Select((ratio, index) => ratio * weights[index]).Sum() / weights.Sum() * 100m;
        return new(percent, unmatched);
    }
}
