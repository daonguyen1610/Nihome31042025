using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed record BoqPlanScope(int ContractId, IReadOnlyCollection<int>? ContractIds,
    IReadOnlyList<BoqComparisonRow> Lines, IReadOnlySet<int>? OtherGroups = null)
{
    // When tables split, a saved key that no longer belongs to any group follows the first table.
    public bool Owns(int id) => ContractIds == null || ContractIds.Contains(id) || OtherGroups?.Contains(id) == false;
}

public interface IBoqComparisonService
{
    Task<BoqPlanScope> PlanScopeAsync(int projectId, int? contractId, bool stored, CancellationToken ct);

    /// <summary>The per-line comparison of one contract BOQ (006 FR-048..FR-051).</summary>
    Task<BoqComparisonResponse> GetAsync(int projectId, int? contractId, string? month, bool includeMoney, CancellationToken ct);

    /// <summary>The Project's quantity percentage over every contract BOQ (001 FR-068); the caller checks access.</summary>
    Task<ProjectScheduleQuantityResponse> QuantityAsync(int projectId, CancellationToken ct);

    /// <summary>The items of every contract BOQ with their VOs and prices, without the work done; the caller checks access.</summary>
    Task<IReadOnlyList<BoqComparisonRow>> BudgetRowsAsync(int projectId, CancellationToken ct);
}

public sealed class BoqComparisonService(AppDbContext db) : IBoqComparisonService
{
    private const string Vnd = "VND";
    private const string MonthFormat = "yyyy-MM";

    /// <param name="ContractIds">Contracts whose batches belong to the group; null means all of them.</param>
    private sealed record Group(int ContractId, string? Code, IReadOnlyCollection<int>? ContractIds,
        IReadOnlyCollection<int> OtherContractIds)
    {
        public bool Holds(int contractId) => ContractIds == null || ContractIds.Contains(contractId);
    }

    private sealed record ApprovedLine(int ContractId, BoqComparisonWork Work);

    private sealed record ProjectData(IReadOnlyList<Group> Groups, IReadOnlyList<int> UpstreamContractIds,
        IReadOnlyList<ApprovedLine> Approved, decimal UsdVndRate);

    public async Task<BoqComparisonResponse> GetAsync(
        int projectId, int? contractId, string? month, bool includeMoney, CancellationToken ct)
    {
        var requested = ParseMonth(month);
        var data = await LoadAsync(projectId, ct);
        var group = Pick(data, contractId);
        var work = data.Approved.Where(x => group.Holds(x.ContractId)).Select(x => x.Work).ToList();
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var currentMonth = MonthOf(DisplaySettings.TodayIn(zone));
        var start = requested ?? (work.Count == 0 ? currentMonth : MonthOf(work.Max(x => x.PeriodTo)));
        var end = start.AddMonths(1);
        var toDate = work.Where(x => x.PeriodTo < end).ToList();

        var response = new BoqComparisonResponse
        {
            Groups = data.Groups.Select(x => new BoqComparisonGroupResponse(x.ContractId, x.Code)).ToList(),
            ContractId = group.ContractId,
            Month = start.ToString(MonthFormat, CultureInfo.InvariantCulture),
            ShowMoney = includeMoney,
            PendingCmBatchCount = await PendingCountAsync(projectId, group, ct),
            UnassignedBatchCount = data.Approved
                .Where(x => !data.Groups.Any(candidate => candidate.Holds(x.ContractId)))
                .Select(x => x.Work.BatchId).Distinct().Count(),
        };
        if (await LoadBoqAsync(projectId, group, data.UsdVndRate, ct) is not { } boq) return response;

        var scope = Scope(data, group, []);
        var versions = await db.ConstructionQuantityPlans.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == QuantityPlanStatus.Published)
            .OrderByDescending(x => x.PublishedAt).ThenByDescending(x => x.Id)
            .Select(x => new { x.Id, x.ContractId, x.Version, x.SubmittedAt }).ToListAsync(ct);
        var history = versions.Where(x => scope.Owns(x.ContractId)).ToList();
        var latest = history.FirstOrDefault();
        var plan = latest == null ? null : await db.ConstructionQuantityPlanLines.AsNoTracking()
            .Where(x => x.ConstructionQuantityPlanId == latest.Id)
            .Select(x => new BoqComparisonPlan(x.ItemCode, x.Unit, x.Month.ToDateTime(TimeOnly.MinValue), x.Quantity))
            .ToListAsync(ct);
        var rows = BoqComparisonMath.WithPriceIssues(
            BoqComparisonMath.Rows(boq.Lines, boq.Changes, work, start, end, plan));
        var actual = toDate.Count > 0 && start <= currentMonth;
        response.PlanVersion = latest?.Version;
        response.PlanPercent = BoqComparisonMath.PlanPercent(rows);
        response.PlanDonePercent = actual ? BoqComparisonMath.PlannedDonePercent(rows) : null;
        response.UnplannedLineCount = rows.Count(x => x.Issue == null && x.PlanTotal == 0);
        response.Months = Months(rows, work, plan, currentMonth, history.LastOrDefault()?.SubmittedAt is { } submitted
            ? MonthOf(TimeZoneInfo.ConvertTimeFromUtc(submitted, zone)) : null, includeMoney);
        response.State = toDate.Count == 0 ? "NoData" : "Ready";
        response.BaselineFrozen = boq.Frozen;
        response.Percent = toDate.Count == 0 ? null : BoqComparisonMath.Percent(rows);
        response.ExcludedLineCount = rows.Count(x => x.Issue != null);
        if (includeMoney)
        {
            var valued = rows.Where(x => x.Issue != BoqComparisonIssue.NotInBoq && x.Price != null).ToList();
            response.OriginalValue = valued.Count == 0 ? null : Dong(valued.Sum(x => x.Original * x.Price));
            response.CurrentValue = valued.Count == 0 ? null : Dong(valued.Sum(x => x.CurrentValue!.Value));
            response.CertifiedValue = toDate.Count == 0 ? null : toDate.Sum(x => x.Amount);
        }
        response.Lines = rows.Select(row => Line(row, actual)).ToList();
        return response;
    }

    public async Task<BoqPlanScope> PlanScopeAsync(int projectId, int? contractId, bool stored, CancellationToken ct)
    {
        var data = await LoadAsync(projectId, ct, includeWork: false);
        var group = stored
            ? data.Groups.FirstOrDefault(x => x.Holds(contractId ?? 0)) ?? data.Groups[0]
            : Pick(data, contractId);
        var boq = await LoadBoqAsync(projectId, group, data.UsdVndRate, ct);
        return Scope(data, group, boq == null ? [] : BoqComparisonMath.Rows(boq.Lines, boq.Changes, [], null, null));
    }

    private static BoqPlanScope Scope(ProjectData data, Group group, IReadOnlyList<BoqComparisonRow> rows) =>
        new(group.ContractId, group.ContractIds, rows,
            group == data.Groups[0] ? data.Groups.Skip(1).SelectMany(x => x.ContractIds!).ToHashSet() : null);

    private static DateTime MonthOf(DateTime date) => new(date.Year, date.Month, 1);

    private static List<BoqComparisonMonthResponse> Months(IReadOnlyList<BoqComparisonRow> rows,
        IReadOnlyList<BoqComparisonWork> work, List<BoqComparisonPlan>? plan, DateTime currentMonth,
        DateTime? submittedMonth, bool includeMoney)
    {
        var result = new List<BoqComparisonMonthResponse>();
        var lines = rows.Where(x => x.Issue != BoqComparisonIssue.NotInBoq).ToList();
        var keys = lines.Select(x => BoqComparisonMath.Key(x.ItemCode, x.Unit)).ToHashSet();
        var cells = (plan ?? []).Where(x => keys.Contains(BoqComparisonMath.Key(x.ItemCode, x.Unit))).ToList();
        var dates = cells.Select(x => x.Month).Concat(work.Select(x => MonthOf(x.PeriodTo))).ToList();
        if (dates.Count == 0) return result;

        var firstWork = work.Min(x => (DateTime?)x.PeriodTo);
        var last = dates.Max();
        var planned = cells.ToLookup(x => (x.Month, BoqComparisonMath.Key(x.ItemCode, x.Unit)));
        var done = work.ToLookup(x => (MonthOf(x.PeriodTo), BoqComparisonMath.Key(x.ItemCode, x.Unit)));
        var valued = includeMoney && lines.Any(x => x.Price != null);
        // Carry totals forward without rebuilding BOQ groups and batch details for every month.
        var totals = lines.Select(x => x with { DoneToDate = 0, PlanToDate = 0 }).ToList();
        for (var month = dates.Min(); month <= last; month = month.AddMonths(1))
        {
            for (var i = 0; i < totals.Count; i++)
            {
                var row = totals[i];
                var key = (month, BoqComparisonMath.Key(row.ItemCode, row.Unit));
                totals[i] = row with
                {
                    PlanToDate = row.PlanToDate + planned[key].Sum(x => x.Quantity),
                    DoneToDate = row.DoneToDate + done[key].Sum(x => x.Quantity),
                };
            }
            var actual = month <= currentMonth && firstWork < month.AddMonths(1);
            var target = BoqComparisonMath.PlanPercent(totals);
            var completed = actual ? BoqComparisonMath.PlannedDonePercent(totals) : null;
            result.Add(new(month.ToString(MonthFormat, CultureInfo.InvariantCulture), target, completed, completed - target,
                actual ? BoqComparisonMath.Percent(totals) : null,
                valued && plan != null ? Dong(totals.Sum(x => x.Price * x.PlanToDate)) : null,
                valued && actual ? Dong(totals.Sum(x => x.Price * x.DoneToDate)) : null, month < submittedMonth));
        }
        return result;
    }

    /// <summary>Unit prices stay unrounded, so each total is rounded after multiplying (007 FR-058).</summary>
    private static decimal? Dong(decimal? amount) =>
        amount is { } value ? Math.Round(value, 0, MidpointRounding.AwayFromZero) : null;

    public async Task<ProjectScheduleQuantityResponse> QuantityAsync(int projectId, CancellationToken ct)
    {
        var data = await LoadAsync(projectId, ct);
        var rows = new List<BoqComparisonRow>();
        var hasBoq = false;
        var hasWork = false;
        foreach (var group in data.Groups)
        {
            if (await LoadBoqAsync(projectId, group, data.UsdVndRate, ct) is not { } boq) continue;
            hasBoq = true;
            var work = data.Approved.Where(x => group.Holds(x.ContractId)).Select(x => x.Work).ToList();
            hasWork |= work.Count > 0;
            rows.AddRange(BoqComparisonMath.Rows(boq.Lines, boq.Changes, work, null, null));
        }
        if (!hasBoq) return new() { State = "NoApprovedBoq" };

        var percent = hasWork ? BoqComparisonMath.Percent(rows) : null;
        var unmatched = rows.Where(x => x.Issue == BoqComparisonIssue.NotInBoq)
            .Select(x => x.ItemCode).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        return new()
        {
            State = percent == null ? "NoData" : "Ready",
            Percent = percent,
            UnmatchedCodeCount = unmatched,
            HasApprovedWork = hasWork,
        };
    }

    public async Task<IReadOnlyList<BoqComparisonRow>> BudgetRowsAsync(int projectId, CancellationToken ct)
    {
        var data = await LoadAsync(projectId, ct, includeWork: false);
        var rows = new List<BoqComparisonRow>();
        foreach (var group in data.Groups)
            if (await LoadBoqAsync(projectId, group, data.UsdVndRate, ct) is { } boq)
                rows.AddRange(BoqComparisonMath.Rows(boq.Lines, boq.Changes, [], null, null));
        return rows;
    }

    /// <summary>
    /// One table for the whole Project, unless its owner contracts are billed against different contract BOQs: then
    /// one table per BOQ, so no quantity is measured twice.
    /// </summary>
    private async Task<ProjectData> LoadAsync(int projectId, CancellationToken ct, bool includeWork = true)
    {
        var contracts = await db.Contracts.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Direction == ContractDirection.Upstream)
            .OrderBy(x => x.ContractNumber)
            .Select(x => new { x.Id, x.ContractNumber, x.Currency })
            .ToListAsync(ct);
        var withBoq = await BoqLineage.ContractBoqOwners(db, projectId).ToListAsync(ct);
        var owners = contracts.Where(x => withBoq.Contains(x.Id)).ToList();
        var ids = contracts.Select(x => x.Id).ToList();
        // Owner contracts with their own BOQ are grouped by the BOQ that limits their billing (005 FR-025).
        var baselines = new List<(int Id, string? Code, int? BoqId)>();
        foreach (var owner in owners)
            baselines.Add((owner.Id, owner.ContractNumber,
                await QsBoqAllowance.BaselineIdAsync(db, projectId, owner.Id, ct)));
        var buckets = baselines.GroupBy(x => x.BoqId).ToList();
        IReadOnlyList<Group> groups = buckets.Count >= 2
            ? buckets.Select(bucket =>
            {
                var own = bucket.Select(x => x.Id).ToList();
                return new Group(own[0], string.Join(", ", bucket.Select(x => x.Code)), own, ids.Except(own).ToList());
            }).ToList()
            : [new Group(owners.FirstOrDefault()?.Id ?? 0, owners.FirstOrDefault()?.ContractNumber, null, [])];

        var rate = await db.SiteSettings.AsNoTracking().Select(x => x.UsdVndRate).FirstOrDefaultAsync(ct);
        if (!includeWork) return new ProjectData(groups, ids, [], rate);
        var approved = await db.ConstructionQsBatchLines.AsNoTracking()
            .Where(x => x.ConstructionQsBatch.ArchivedAt == null && x.ConstructionQsBatch.OperationalProjectId == projectId &&
                x.ConstructionQsBatch.Direction == ConstructionQsDirection.Upstream &&
                x.ConstructionQsBatch.Status == ConstructionReviewStatus.CmApproved &&
                x.ConstructionQsBatch.RecordState == ConstructionQsRecordState.Active &&
                x.ConstructionQsBatch.IsActiveLineage &&
                x.ConstructionQsBatch.AdjustmentKind != ConstructionQsAdjustmentKind.Reversal)
            .Select(x => new
            {
                x.ConstructionQsBatch.ContractId,
                BatchId = x.ConstructionQsBatchId,
                x.ConstructionQsBatch.Code,
                x.ConstructionQsBatch.PeriodTo,
                x.ItemCode,
                x.Description,
                x.Unit,
                x.Quantity,
                x.PendingVoQuantity,
                x.Amount,
            })
            .ToListAsync(ct);
        var currencies = contracts.ToDictionary(x => x.Id, x => x.Currency);
        return new ProjectData(groups, ids, approved.Select(x => new ApprovedLine(x.ContractId,
            new BoqComparisonWork(x.BatchId, x.Code, x.PeriodTo, x.ItemCode, x.Description, x.Unit, x.Quantity,
                x.PendingVoQuantity,
                MoneyDisplay.Convert(x.Amount, currencies.GetValueOrDefault(x.ContractId), Vnd, rate)))).ToList(), rate);
    }

    private sealed record GroupBoq(bool Frozen, IReadOnlyList<BoqComparisonBoqLine> Lines,
        IReadOnlyList<BoqComparisonChange> Changes);

    private async Task<GroupBoq?> LoadBoqAsync(int projectId, Group group, decimal rate, CancellationToken ct)
    {
        if (await QsBoqAllowance.LoadContractBoqAsync(db, projectId, group.ContractId, group.OtherContractIds, ct) is not { } boq)
            return null;
        return new GroupBoq(boq.Frozen,
            boq.Lines.Select(x => new BoqComparisonBoqLine(x.ItemCode, x.Description, x.Unit, x.Quantity,
                !x.PriceMissing && x.BudgetUnitPrice > 0
                    // Unrounded, as on the purchase side: a unit price is still to be multiplied.
                    ? MoneyDisplay.ConvertExact(x.BudgetUnitPrice, boq.Currency, Vnd, rate)
                    : null,
                x.SortOrder)).ToList(),
            boq.Changes.Select(x => new BoqComparisonChange(x.ItemCode, x.Description, x.Unit, x.QuantityDelta,
                MoneyDisplay.ConvertExact(x.UnitPrice, x.Currency, Vnd, rate), x.Counted)).ToList());
    }

    private static Group Pick(ProjectData data, int? contractId)
    {
        if (contractId == null) return data.Groups[0];
        var group = data.Groups.FirstOrDefault(x =>
            x.ContractId == contractId || x.ContractIds?.Contains(contractId.Value) == true);
        if (group != null) return group;
        // With a single table, any owner contract of the Project means that table.
        if (data.Groups.Count == 1 && data.UpstreamContractIds.Contains(contractId.Value)) return data.Groups[0];
        throw new ConstructionOperationException("Hợp đồng này không có bảng so sánh BOQ trong Dự án.",
            "BOQ_COMPARISON_CONTRACT_INVALID");
    }

    private static DateTime? ParseMonth(string? month)
    {
        if (string.IsNullOrWhiteSpace(month)) return null;
        if (DateTime.TryParseExact(month, MonthFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) &&
            start.Year is >= 2000 and <= 2100)
            return start;
        throw new ConstructionOperationException("Tháng không hợp lệ. Nhập theo dạng 2026-11.",
            "BOQ_COMPARISON_MONTH_INVALID");
    }

    private Task<int> PendingCountAsync(int projectId, Group group, CancellationToken ct)
    {
        var pending = db.ConstructionQsBatches.AsNoTracking().Where(x => x.ArchivedAt == null && x.OperationalProjectId == projectId &&
            x.Direction == ConstructionQsDirection.Upstream &&
            (x.Status == ConstructionReviewStatus.PendingCmReview || x.Status == ConstructionReviewStatus.PendingQsPmApproval) &&
            x.RecordState == ConstructionQsRecordState.Active &&
            x.AdjustmentKind != ConstructionQsAdjustmentKind.Reversal);
        if (group.ContractIds is { } ids) pending = pending.Where(x => ids.Contains(x.ContractId));
        return pending.CountAsync(ct);
    }

    private static BoqComparisonLineResponse Line(BoqComparisonRow row, bool actual) =>
        new(row.ItemCode, row.Description, row.Unit, row.Original, row.Current, row.UncountedVo, row.DoneInMonth,
            row.DoneToDate, row.WaitingVo, row.Percent, row.PercentOfOriginal, row.OverBoq, row.Issue?.ToString(),
            row.Sources.Select(x => new BoqComparisonBatchResponse(x.BatchId, x.Code, x.PeriodTo, x.Quantity, x.WaitingVo))
                .ToList(), row.PlanInMonth, row.PlanToDate, row.PlanTotal, row.PlanPercent,
            actual && row.PlanTotal > 0 ? row.Percent - row.PlanPercent : null);
}
