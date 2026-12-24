using System.Globalization;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Services;

public static class QuantityPlanRules
{
    public static string Month(DateOnly date) => date.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public static HashSet<int> Editors(ConstructionQuantityPlan plan) =>
        plan.EditorUserIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse)
            .Append(plan.CreatedByUserId).ToHashSet();

    private static ((string Code, string Unit) Line, DateOnly Month) Key(ConstructionQuantityPlanLine cell) =>
        (BoqComparisonMath.Key(cell.ItemCode, cell.Unit), cell.Month);

    public static bool Same(IReadOnlyCollection<ConstructionQuantityPlanLine> published,
        IReadOnlyCollection<ConstructionQuantityPlanLine> draft)
    {
        if (published.Count != draft.Count) return false;
        var cells = published.ToDictionary(Key, x => x.Quantity);
        return draft.All(x => cells.GetValueOrDefault(Key(x)) == x.Quantity);
    }

    public static DateOnly? LockedChanges(IEnumerable<ConstructionQuantityPlanLine> published,
        IEnumerable<ConstructionQuantityPlanLine> draft, DateOnly? lockBefore)
    {
        if (lockBefore == null) return null;
        var original = published.Where(x => x.Month < lockBefore).ToDictionary(Key, x => x.Quantity);
        var proposed = draft.Where(x => x.Month < lockBefore).ToDictionary(Key, x => x.Quantity);
        return original.Keys.Union(proposed.Keys)
            .Where(key => original.GetValueOrDefault(key) != proposed.GetValueOrDefault(key))
            .Min(key => (DateOnly?)key.Month);
    }

    public static (BoqComparisonRow Row, decimal Total)? OverBoq(IEnumerable<BoqComparisonRow> lines,
        IEnumerable<ConstructionQuantityPlanLine> draft, DateOnly? lockBefore)
    {
        var cells = draft.ToLookup(x => Key(x).Line);
        foreach (var row in lines)
        {
            var group = cells[BoqComparisonMath.Key(row.ItemCode, row.Unit)];
            var total = group.Sum(x => x.Quantity);
            if (total > row.Current && group.Any(x => lockBefore == null || x.Month >= lockBefore))
                return (row, total);
        }
        return null;
    }

    // Keep existing tracked rows when restoring locked months, including cells lost from the current BOQ.
    public static void Restore(List<ConstructionQuantityPlanLine> draft, IEnumerable<ConstructionQuantityPlanLine> published,
        DateOnly before)
    {
        var original = published.Where(x => x.Month < before).ToDictionary(Key);
        draft.RemoveAll(x => x.Month < before && !original.ContainsKey(Key(x)));
        foreach (var cell in draft.Where(x => x.Month < before))
        {
            cell.Quantity = original[Key(cell)].Quantity;
            original.Remove(Key(cell));
        }
        draft.AddRange(original.Values.Select(x => new ConstructionQuantityPlanLine
        {
            ItemCode = x.ItemCode,
            Unit = x.Unit,
            Month = x.Month,
            Quantity = x.Quantity,
        }));
    }

    public static void ApplyEntries(List<ConstructionQuantityPlanLine> draft, IReadOnlyList<BoqComparisonRow> lines,
        IReadOnlyList<QuantityPlanEntry> entries, DateOnly currentMonth, DateOnly? lockBefore)
    {
        if (entries.Count == 0 || entries.Any(x => x == null))
            throw new ConstructionOperationException("Hãy nhập khối lượng cần lưu.", "QUANTITY_PLAN_EMPTY");
        var rows = lines.ToDictionary(x => BoqComparisonMath.Key(x.ItemCode, x.Unit));
        var cells = draft.ToDictionary(Key);
        var seen = new HashSet<((string, string), DateOnly)>();
        foreach (var entry in entries)
        {
            if (!DateOnly.TryParseExact(entry.Month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month)
                || month < currentMonth.AddMonths(-60) || month > currentMonth.AddMonths(60))
                throw new ConstructionOperationException("Nhập tháng dạng 2026-11, cách tháng hiện tại tối đa 60 tháng.",
                    "QUANTITY_PLAN_MONTH_INVALID");
            var quantity = entry.Quantity ?? 0m;
            if (quantity is < 0 or > 999999999999m || decimal.Round(quantity, 6) != quantity)
                throw new ConstructionOperationException("Nhập từ 0 đến 999.999.999.999, tối đa 6 chữ số thập phân.",
                    "QUANTITY_PLAN_QUANTITY_INVALID");
            var line = BoqComparisonMath.Key(entry.ItemCode, entry.Unit);
            var key = (line, month);
            if (!seen.Add(key))
                throw new ConstructionOperationException("Mỗi dòng chỉ nhập một lần trong tháng.", "QUANTITY_PLAN_DUPLICATE_CELL",
                    new Dictionary<string, object> { ["itemCode"] = entry.ItemCode });
            cells.TryGetValue(key, out var existing);
            if (month < lockBefore && (existing?.Quantity ?? 0) != quantity) throw Locked(month);
            if (!rows.TryGetValue(line, out var row) && (quantity > 0 || existing == null))
                throw new ConstructionOperationException("Dòng này không còn trong BOQ.", "QUANTITY_PLAN_LINE_UNKNOWN",
                    new Dictionary<string, object> { ["itemCode"] = entry.ItemCode });
            if (quantity == 0)
            {
                if (existing != null) draft.Remove(existing);
            }
            else if (existing != null) existing.Quantity = quantity;
            else draft.Add(new ConstructionQuantityPlanLine
            {
                ItemCode = row!.ItemCode,
                Unit = row.Unit,
                Month = month,
                Quantity = quantity,
            });
        }
    }

    public static ConstructionOperationException Locked(DateOnly month) =>
        new("Tháng này đã khóa. Hãy chọn tháng còn sửa được.", "QUANTITY_PLAN_MONTH_LOCKED",
            new Dictionary<string, object> { ["month"] = Month(month) });
}
