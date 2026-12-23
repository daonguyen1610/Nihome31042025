using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IBoqComparisonService
{
    /// <summary>The per-line comparison of one contract BOQ (006 FR-048..FR-051).</summary>
    Task<BoqComparisonResponse> GetAsync(int projectId, int? contractId, string? month, bool includeMoney, CancellationToken ct);

    /// <summary>The Project's quantity percentage over every contract BOQ (001 FR-068); the caller checks access.</summary>
    Task<ProjectScheduleQuantityResponse> QuantityAsync(int projectId, CancellationToken ct);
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
        var start = requested ?? await DefaultMonthAsync(work, ct);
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

        var rows = BoqComparisonMath.WithPriceIssues(
            BoqComparisonMath.Rows(boq.Lines, boq.Changes, work, start, end));
        response.State = toDate.Count == 0 ? "NoData" : "Ready";
        response.BaselineFrozen = boq.Frozen;
        response.Percent = toDate.Count == 0 ? null : BoqComparisonMath.Percent(rows);
        response.ExcludedLineCount = rows.Count(x => x.Issue != null);
        if (includeMoney)
        {
            var valued = rows.Where(x => x.Issue != BoqComparisonIssue.NotInBoq && x.Price != null).ToList();
            response.CurrentValue = valued.Count == 0 ? null : valued.Sum(x => x.CurrentValue!.Value);
            response.CertifiedValue = toDate.Count == 0 ? null : toDate.Sum(x => x.Amount);
        }
        response.Lines = rows.Select(Line).ToList();
        return response;
    }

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
        return new() { State = percent == null ? "NoData" : "Ready", Percent = percent, UnmatchedCodeCount = unmatched };
    }

    /// <summary>
    /// One table for the whole Project, unless its owner contracts are billed against different contract BOQs: then
    /// one table per BOQ, so no quantity is measured twice.
    /// </summary>
    private async Task<ProjectData> LoadAsync(int projectId, CancellationToken ct)
    {
        var contracts = await db.Contracts.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Direction == ContractDirection.Upstream)
            .OrderBy(x => x.ContractNumber)
            .Select(x => new { x.Id, x.ContractNumber, x.Currency })
            .ToListAsync(ct);
        var withBoq = await db.ProjectBoqRevisions.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == ProjectBoqRevisionStatus.Approved &&
                x.UpstreamContractId != null && x.TemplateCode != ProjectBoqRevision.KeptFileTemplateCode &&
                x.Lines.Any() && !db.VariationOrders.Any(order => order.ResultBoqRevisionId == x.Id))
            .Select(x => x.UpstreamContractId!.Value).Distinct().ToListAsync(ct);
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
        var approved = await db.ConstructionQsBatchLines.AsNoTracking()
            .Where(x => x.ConstructionQsBatch.OperationalProjectId == projectId &&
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
                    ? MoneyDisplay.Convert(x.BudgetUnitPrice, boq.Currency, Vnd, rate)
                    : null,
                x.SortOrder)).ToList(),
            boq.Changes.Select(x => new BoqComparisonChange(x.ItemCode, x.Description, x.Unit, x.QuantityDelta,
                MoneyDisplay.Convert(x.UnitPrice, x.Currency, Vnd, rate), x.Counted)).ToList());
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

    private async Task<DateTime> DefaultMonthAsync(IReadOnlyList<BoqComparisonWork> work, CancellationToken ct)
    {
        if (work.Count == 0)
        {
            var today = await DisplaySettings.TodayAsync(db, ct);
            return new DateTime(today.Year, today.Month, 1);
        }
        var latest = work.Max(x => x.PeriodTo);
        return new DateTime(latest.Year, latest.Month, 1);
    }

    private Task<int> PendingCountAsync(int projectId, Group group, CancellationToken ct)
    {
        var pending = db.ConstructionQsBatches.AsNoTracking().Where(x => x.OperationalProjectId == projectId &&
            x.Direction == ConstructionQsDirection.Upstream &&
            x.Status == ConstructionReviewStatus.PendingCmReview &&
            x.RecordState == ConstructionQsRecordState.Active &&
            x.AdjustmentKind != ConstructionQsAdjustmentKind.Reversal);
        if (group.ContractIds is { } ids) pending = pending.Where(x => ids.Contains(x.ContractId));
        return pending.CountAsync(ct);
    }

    private static BoqComparisonLineResponse Line(BoqComparisonRow row) =>
        new(row.ItemCode, row.Description, row.Unit, row.Original, row.Current, row.UncountedVo, row.DoneInMonth,
            row.DoneToDate, row.WaitingVo, row.Percent, row.PercentOfOriginal, row.OverBoq, row.Issue?.ToString(),
            row.Sources.Select(x => new BoqComparisonBatchResponse(x.BatchId, x.Code, x.PeriodTo, x.Quantity, x.WaitingVo))
                .ToList());
}
