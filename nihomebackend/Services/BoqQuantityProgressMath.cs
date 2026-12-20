namespace NihomeBackend.Services;

public sealed record BoqQuantityLine(string ItemCode, decimal ApprovedQuantity, decimal BudgetUnitPrice, string Unit = "");

public sealed record BoqQuantityDone(string ItemCode, decimal Quantity, string Unit = "");

public sealed record BoqQuantityProgress(decimal? Percent, IReadOnlyList<string> UnmatchedCodes);

/// <summary>Share of the approved BOQ that certified owner QS batches have covered (issue #644, FR-068).</summary>
public static class BoqQuantityProgressMath
{
    /// <param name="lines">Lines of the approved Execution BOQ in force.</param>
    /// <param name="done">Certified quantity per item code and unit. An item matches only when code and unit agree
    /// (letter case and edge spaces ignored); there is no unit conversion, so a QS line in another unit is left out.</param>
    public static BoqQuantityProgress Calculate(IReadOnlyList<BoqQuantityLine> lines, IReadOnlyList<BoqQuantityDone> done)
    {
        var usable = lines.Where(line => line.ApprovedQuantity > 0).ToList();
        var doneByItem = done.GroupBy(row => Key(row.ItemCode, row.Unit))
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Quantity));
        var known = lines.Select(line => Key(line.ItemCode, line.Unit)).ToHashSet();
        var unmatched = done.Where(row => !known.Contains(Key(row.ItemCode, row.Unit)))
            .Select(row => row.ItemCode).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToList();
        if (usable.Count == 0) return new(null, unmatched);

        var weights = usable.Select(line => line.ApprovedQuantity * line.BudgetUnitPrice).ToList();
        if (weights.Sum() <= 0) weights = usable.Select(_ => 1m).ToList();
        var ratios = usable.Select(line =>
            Math.Clamp(doneByItem.GetValueOrDefault(Key(line.ItemCode, line.Unit)) / line.ApprovedQuantity, 0m, 1m)).ToList();
        var percent = ratios.Select((ratio, index) => ratio * weights[index]).Sum() / weights.Sum() * 100m;
        return new(percent, unmatched);
    }

    private static string Key(string itemCode, string unit) =>
        $"{itemCode.ToUpperInvariant()}\u001f{unit.Trim().ToUpperInvariant()}";
}
