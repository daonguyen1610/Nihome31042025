namespace NihomeBackend.Services;

/// <summary>A contract BOQ line; <see cref="Price"/> is in VND and null when the line has none.</summary>
public sealed record BoqComparisonBoqLine(string ItemCode, string Description, string Unit, decimal Quantity,
    decimal? Price, int SortOrder);

/// <summary>An approved VO line; <see cref="Price"/> is in VND.</summary>
public sealed record BoqComparisonChange(string ItemCode, string Description, string Unit, decimal QuantityDelta,
    decimal Price, bool Counted);

/// <summary>A line of an approved owner QS batch; <see cref="Amount"/> is in VND.</summary>
public sealed record BoqComparisonWork(int BatchId, string BatchCode, DateTime PeriodTo, string ItemCode,
    string Description, string Unit, decimal Quantity, decimal WaitingVo, decimal Amount);

public sealed record BoqComparisonPlan(string ItemCode, string Unit, DateTime Month, decimal Quantity);

public enum BoqComparisonIssue
{
    NotInBoq,
    NoQuantity,
    NoPrice,
}

public sealed record BoqComparisonSource(int BatchId, string Code, DateTime PeriodTo, decimal Quantity, decimal WaitingVo);

public sealed record BoqComparisonRow(string ItemCode, string Description, string Unit, decimal Original,
    decimal Current, decimal UncountedVo, decimal DoneInMonth, decimal DoneToDate, decimal WaitingVo, decimal? Price,
    BoqComparisonIssue? Issue, IReadOnlyList<BoqComparisonSource> Sources)
{
    public decimal? PlanInMonth { get; init; }
    public decimal? PlanToDate { get; init; }
    public decimal? PlanTotal { get; init; }
    public decimal? PlanPercent => Current > 0 ? PlanToDate / Current * 100 : null;
    public decimal? Percent => Current > 0 ? DoneToDate / Current * 100 : null;
    public decimal? PercentOfOriginal => Original > 0 ? DoneToDate / Original * 100 : null;
    public decimal? CurrentValue => Price * Current;
    public bool OverBoq => Issue != BoqComparisonIssue.NotInBoq &&
        (Percent > 100 || WaitingVo > 0 && DoneToDate >= Current);
}

/// <summary>Contract BOQ against certified owner work, per item code and unit (006-procurement-boq FR-048..FR-050).</summary>
public static class BoqComparisonMath
{
    /// <param name="monthStart">First day of the chosen month, or null for no month column.</param>
    /// <param name="monthEnd">First day after the chosen month, or null to count every approved batch.</param>
    public static IReadOnlyList<BoqComparisonRow> Rows(IReadOnlyList<BoqComparisonBoqLine> boq,
        IReadOnlyList<BoqComparisonChange> changes, IReadOnlyList<BoqComparisonWork> work,
        DateTime? monthStart, DateTime? monthEnd, IReadOnlyList<BoqComparisonPlan>? plan = null)
    {
        var lines = boq.ToLookup(x => Key(x.ItemCode, x.Unit));
        var variations = changes.ToLookup(x => Key(x.ItemCode, x.Unit));
        var planned = plan?.ToLookup(x => Key(x.ItemCode, x.Unit));
        var done = work.Where(x => monthEnd == null || x.PeriodTo < monthEnd).ToLookup(x => Key(x.ItemCode, x.Unit));

        return lines.Select(x => x.Key).Union(variations.Select(x => x.Key)).Union(done.Select(x => x.Key))
            .Select(key =>
            {
                var own = lines[key].OrderBy(x => x.SortOrder).ToList();
                var vo = variations[key].ToList();
                var billed = done[key].ToList();
                var original = own.Sum(x => x.Quantity);
                var current = original + vo.Where(x => x.Counted).Sum(x => x.QuantityDelta);
                var inContract = own.Count > 0 || vo.Count > 0;
                var (code, description, unit) = own.Count > 0 ? (own[0].ItemCode, own[0].Description, own[0].Unit)
                    : vo.Count > 0 ? (vo[0].ItemCode, vo[0].Description, vo[0].Unit)
                    : (billed[0].ItemCode, billed[0].Description, billed[0].Unit);
                var row = new BoqComparisonRow(code.Trim(), description, unit.Trim(), original, current,
                    vo.Where(x => !x.Counted).Sum(x => x.QuantityDelta),
                    billed.Where(x => monthStart != null && x.PeriodTo >= monthStart).Sum(x => x.Quantity),
                    billed.Sum(x => x.Quantity), billed.Sum(x => x.WaitingVo), inContract ? PriceOf(own, vo) : null,
                    !inContract ? BoqComparisonIssue.NotInBoq
                    : current <= 0 ? BoqComparisonIssue.NoQuantity : null,
                    billed.GroupBy(x => new { x.BatchId, x.BatchCode, x.PeriodTo })
                        .OrderByDescending(x => x.Key.PeriodTo).ThenByDescending(x => x.Key.BatchId)
                        .Select(x => new BoqComparisonSource(x.Key.BatchId, x.Key.BatchCode, x.Key.PeriodTo.Date,
                            x.Sum(line => line.Quantity), x.Sum(line => line.WaitingVo)))
                        .ToList());
                if (inContract && planned != null)
                {
                    var cells = planned[key];
                    row = row with
                    {
                        PlanInMonth = cells.Where(x => x.Month == monthStart).Sum(x => x.Quantity),
                        PlanToDate = cells.Where(x => monthEnd == null || x.Month < monthEnd).Sum(x => x.Quantity),
                        PlanTotal = cells.Sum(x => x.Quantity),
                    };
                }
                var order = own.Count > 0 ? own[0].SortOrder : int.MaxValue;
                return (Row: row, Group: own.Count > 0 ? 0 : vo.Count > 0 ? 1 : 2, Order: order);
            })
            .OrderBy(x => x.Group).ThenBy(x => x.Order).ThenBy(x => x.Row.ItemCode, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Row)
            .ToList();
    }

    /// <summary>A line with no price drops out only while another line of the same total has one.</summary>
    public static IReadOnlyList<BoqComparisonRow> WithPriceIssues(IReadOnlyList<BoqComparisonRow> rows)
    {
        var anyPrice = rows.Any(x => x.Issue is null or BoqComparisonIssue.NoPrice && x.Price != null);
        return rows.Select(x => x.Issue is null or BoqComparisonIssue.NoPrice
            ? x with { Issue = anyPrice && x.Price == null ? BoqComparisonIssue.NoPrice : null }
            : x).ToList();
    }

    /// <summary>Weighted by current quantity and price, each line held between 0 and 100%; null when no line counts.</summary>
    public static decimal? Percent(IReadOnlyList<BoqComparisonRow> rows)
    {
        var counted = WithPriceIssues(rows).Where(x => x.Issue == null).ToList();
        if (counted.Count == 0) return null;
        var weights = counted.Select(x => x.CurrentValue ?? 1m).ToList();
        if (weights.Sum() <= 0) weights = counted.Select(_ => 1m).ToList();
        return counted.Select((x, i) => Math.Clamp(x.DoneToDate / x.Current, 0m, 1m) * weights[i]).Sum()
            / weights.Sum() * 100;
    }

    private static IEnumerable<BoqComparisonRow> Planned(IReadOnlyList<BoqComparisonRow> rows) =>
        WithPriceIssues(rows).Where(x => x.Issue == null && x.PlanTotal > 0);

    public static decimal? PlanPercent(IReadOnlyList<BoqComparisonRow> rows) =>
        Percent(Planned(rows).Select(x => x with { DoneToDate = x.PlanToDate.GetValueOrDefault() }).ToList());

    public static decimal? PlannedDonePercent(IReadOnlyList<BoqComparisonRow> rows) =>
        Percent(Planned(rows).ToList());

    private static decimal? PriceOf(IReadOnlyList<BoqComparisonBoqLine> lines, IReadOnlyList<BoqComparisonChange> changes)
    {
        var priced = lines.Where(x => x.Price != null).ToList();
        if (priced.Count == 0) return changes.FirstOrDefault(x => x.Price > 0)?.Price;
        var quantity = priced.Sum(x => x.Quantity);
        return quantity > 0 ? priced.Sum(x => x.Quantity * x.Price) / quantity : priced[0].Price;
    }

    internal static (string Code, string Unit) Key(string itemCode, string unit) =>
        (QsBoqAllowance.Key(itemCode), unit.Trim().ToUpperInvariant());
}
