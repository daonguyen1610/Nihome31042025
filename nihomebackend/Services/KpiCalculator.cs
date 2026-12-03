using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public enum KpiMetricUnit
{
    Percent,
    Hours,
    Days,
    Money,
    Count,
    Points,
}

/// <summary>
/// Calculates one employee's monthly KPI snapshots from operational source records. Holds the
/// catalogue of metric codes: each has a unit and, when its source exists, a calculation.
/// </summary>
public sealed class KpiCalculator(AppDbContext db)
{
    public sealed record Metric(KpiMetricUnit Unit, Func<KpiCalculator, Context, Task<MetricResult>>? Calculate);

    public sealed record Context(KpiDefinition Definition, int UserId, KpiPeriod Period, CancellationToken Ct);

    public sealed record MetricResult(
        decimal? RawValue,
        decimal? Numerator,
        decimal? Denominator,
        KpiScoreStatus Status,
        string EvidenceJson);

    /// <summary>Evidence reason codes; the UI translates them as <c>kpi.reason.{code}</c>.</summary>
    public static class Reasons
    {
        public const string NoRecords = "NO_RECORDS";
        public const string NoFirstInteraction = "NO_FIRST_INTERACTION";
        public const string TargetRequired = "TARGET_REQUIRED";
        public const string ZeroScoreValueRequired = "ZERO_SCORE_VALUE_REQUIRED";
        public const string SourceNotBuilt = "SOURCE_NOT_BUILT";
        public const string TenderCostZero = "TENDER_COST_ZERO";
        public const string BoqAllowanceMissing = "BOQ_ALLOWANCE_MISSING";
        public const string BoqBudgetZero = "BOQ_BUDGET_ZERO";
        public const string InvalidTimestamps = "INVALID_TIMESTAMPS";
    }

    public static readonly IReadOnlyDictionary<string, Metric> Metrics = new Dictionary<string, Metric>(StringComparer.Ordinal)
    {
        ["SalesLeadConversionRate"] = new(KpiMetricUnit.Percent, (c, x) => c.SalesConversionAsync(x)),
        ["SalesNewContractRevenue"] = new(KpiMetricUnit.Money, (c, x) => c.SalesRevenueAsync(x)),
        ["SalesFirstInteractionHours"] = new(KpiMetricUnit.Hours, (c, x) => c.SalesFirstResponseAsync(x)),
        ["TenderWinRate"] = new(KpiMetricUnit.Percent, (c, x) => c.TenderWinRateAsync(x)),
        ["TenderOnTimePreparationRate"] = new(KpiMetricUnit.Percent, (c, x) => c.TenderOnTimeAsync(x)),
        ["TenderEstimateAccuracy"] = new(KpiMetricUnit.Percent, (c, x) => c.TenderEstimateAccuracyAsync(x)),
        ["DesignReleaseOnTimeRate"] = new(KpiMetricUnit.Percent, (c, x) => c.DesignOnTimeAsync(x)),
        ["DesignFirstPassRate"] = new(KpiMetricUnit.Percent, (c, x) => c.DesignFirstPassAsync(x)),
        ["DesignSiteErrorCount"] = new(KpiMetricUnit.Count, (c, x) => c.DesignSiteErrorCountAsync(x)),
        ["SiteProgressVariance"] = new(KpiMetricUnit.Percent, (c, x) => c.SiteProgressVarianceAsync(x)),
        ["MaterialWasteRate"] = new(KpiMetricUnit.Percent, (c, x) => c.MaterialWasteRateAsync(x)),
        ["FirstAcceptanceRate"] = new(KpiMetricUnit.Percent, (c, x) => c.FirstAcceptanceAsync(x)),
        ["HseViolationCount"] = new(KpiMetricUnit.Count, (c, x) => c.HseViolationCountAsync(x)),
        ["ProcurementCostOptimization"] = new(KpiMetricUnit.Percent, (c, x) => c.ProcurementCostOptimizationAsync(x)),
        ["ProcurementDeliveryHours"] = new(KpiMetricUnit.Hours, (c, x) => c.ProcurementDeliveryHoursAsync(x)),
        ["VendorRating"] = new(KpiMetricUnit.Points, (c, x) => c.VendorRatingAsync(x)),
        ["ReceivableOnTimeRate"] = new(KpiMetricUnit.Percent, (c, x) => c.ReceivableOnTimeRateAsync(x)),
        ["PartnerPaymentHours"] = new(KpiMetricUnit.Hours, (c, x) => c.PartnerPaymentHoursAsync(x)),
        ["AccountingCorrectionCount"] = new(KpiMetricUnit.Count, (c, x) => c.AccountingCorrectionCountAsync(x)),
        ["VerifiedWorkTaskCount"] = new(KpiMetricUnit.Count, (c, x) => c.VerifiedWorkTaskCountAsync(x)),
        // PRD v2 section 6 indicators whose source records do not exist yet.
        ["PmActualCostToBudgetRate"] = new(KpiMetricUnit.Percent, null),
        ["PunchAverageCloseDays"] = new(KpiMetricUnit.Days, null),
        ["WbsMilestoneOnTimeRate"] = new(KpiMetricUnit.Percent, null),
        ["HseComplianceRate"] = new(KpiMetricUnit.Percent, null),
        ["PunchAverageResolutionDays"] = new(KpiMetricUnit.Days, null),
        ["QualityDossierOnTimeRate"] = new(KpiMetricUnit.Percent, null),
        ["OwnerQsOnTimeRate"] = new(KpiMetricUnit.Percent, null),
        ["SubcontractorQsReviewDays"] = new(KpiMetricUnit.Days, null),
        ["VariationApprovedValueRate"] = new(KpiMetricUnit.Percent, null),
        ["PermitOnTimeRate"] = new(KpiMetricUnit.Percent, null),
        ["PermitFirstSubmissionRate"] = new(KpiMetricUnit.Percent, null),
        ["OriginalDossierScannedRate"] = new(KpiMetricUnit.Percent, null),
        ["RecruitmentOnTimeRate"] = new(KpiMetricUnit.Percent, null),
        ["KpiLockOnTimeRate"] = new(KpiMetricUnit.Percent, null),
        ["AdminRequestHandlingDays"] = new(KpiMetricUnit.Days, null),
    };

    public sealed record UserPosition(int UserId, string Name, string RoleCode, int? DepartmentId, KpiPosition? Position);

    /// <summary>The active employee and the active KPI position their role is mapped to, if any.</summary>
    public static async Task<UserPosition?> UserPositionAsync(AppDbContext db, int userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().Where(item => item.Id == userId && item.IsActive)
            .Select(item => new
            {
                item.Id,
                Name = item.FullName ?? item.Email,
                RoleCode = item.RoleEntity != null ? item.RoleEntity.Code : item.Role.ToString(),
                item.DepartmentRoleGroupId,
            })
            .SingleOrDefaultAsync(ct);
        if (user is null) return null;
        var position = await db.KpiPositionRoles.AsNoTracking()
            .Where(item => item.RoleCode == user.RoleCode && item.KpiPosition.IsActive)
            .Select(item => item.KpiPosition)
            .SingleOrDefaultAsync(ct);
        return new UserPosition(user.Id, user.Name, user.RoleCode, user.DepartmentRoleGroupId, position);
    }

    public static async Task<KpiSettings> SettingsAsync(AppDbContext db, CancellationToken ct) =>
        await db.KpiSettings.AsNoTracking().OrderBy(item => item.Id).FirstOrDefaultAsync(ct)
            ?? throw new KpiOperationException(KpiErrorCodes.SettingsMissing,
                "Chưa có cài đặt KPI. Khởi động lại máy chủ để nạp cấu hình mặc định.");

    /// <summary>Recalculates every active indicator of the employee's position for an open month.</summary>
    public async Task<KpiPeriod> CalculateAsync(int year, int month, int userId, CancellationToken ct)
    {
        var user = await UserPositionAsync(db, userId, ct)
            ?? throw new KpiOperationException(KpiErrorCodes.UserNotFound,
                "Người dùng KPI không tồn tại hoặc đã ngừng hoạt động.", "userId");
        if (user.Position is null)
            throw new KpiOperationException(KpiErrorCodes.NoPosition,
                $"Vai trò {user.RoleCode} chưa gắn với vị trí KPI đang áp dụng.", "userId");
        var settings = await SettingsAsync(db, ct);
        var period = await GetOrCreatePeriodAsync(db, year, month, userId, ct);
        if (period.Status == KpiPeriodStatus.Locked)
            throw new KpiOperationException(KpiErrorCodes.PeriodLocked, "Kỳ KPI đã khóa và không thể tính lại.");
        var definitions = await db.KpiDefinitions
            .Where(item => item.IsActive && item.KpiPositionId == user.Position.Id)
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Code)
            .ToListAsync(ct);
        if (definitions.Count == 0)
            throw new KpiOperationException(KpiErrorCodes.NoIndicators,
                "Vị trí KPI chưa có chỉ số đang áp dụng.", "userId");

        var snapshots = await db.KpiScoreSnapshots
            .Where(item => item.KpiPeriodId == period.Id && item.UserId == userId)
            .ToListAsync(ct);
        // An indicator turned off, or a position changed since the last run, must not keep counting.
        var activeIds = definitions.Select(item => item.Id).ToHashSet();
        db.KpiScoreSnapshots.RemoveRange(snapshots.Where(item => !activeIds.Contains(item.KpiDefinitionId)));

        foreach (var definition in definitions)
        {
            var calculated = await CalculateMetricAsync(new Context(definition, userId, period, ct));
            var (status, score, evidence) = ScoreResult(definition, calculated, settings);
            var snapshot = snapshots.SingleOrDefault(item => item.KpiDefinitionId == definition.Id);
            if (snapshot is null)
            {
                snapshot = new KpiScoreSnapshot { KpiPeriodId = period.Id, KpiDefinitionId = definition.Id, UserId = userId };
                db.KpiScoreSnapshots.Add(snapshot);
            }
            snapshot.DefinitionVersion = definition.Version;
            snapshot.DefinitionCode = definition.Code;
            snapshot.DefinitionNameKey = definition.NameKey;
            snapshot.SourceModule = definition.SourceModule;
            snapshot.MetricCode = definition.MetricCode;
            snapshot.DefinitionWeight = definition.Weight;
            snapshot.TargetValue = definition.TargetValue;
            snapshot.ZeroScoreValue = definition.ZeroScoreValue;
            snapshot.MinimumAcceptableScore = definition.MinimumAcceptableScore;
            snapshot.TargetDirection = definition.TargetDirection;
            snapshot.RawValue = calculated.RawValue;
            snapshot.Numerator = calculated.Numerator;
            snapshot.Denominator = calculated.Denominator;
            snapshot.Score = score;
            snapshot.WeightedScore = score.HasValue ? Math.Round(score.Value * definition.Weight, 4) : null;
            snapshot.Status = status;
            snapshot.EvidenceJson = evidence;
            snapshot.CalculatedAt = DateTime.UtcNow;
        }
        period.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return period;
    }

    private static (KpiScoreStatus Status, decimal? Score, string Evidence) ScoreResult(
        KpiDefinition definition, MetricResult calculated, KpiSettings settings)
    {
        if (calculated.Status != KpiScoreStatus.Available || calculated.RawValue is null)
            return (calculated.Status, null, calculated.EvidenceJson);
        if (definition.TargetValue is null)
            return (KpiScoreStatus.MissingConfiguration, null, WithReason(calculated.EvidenceJson, Reasons.TargetRequired));
        var score = KpiScoring.Score(definition.TargetDirection, calculated.RawValue.Value, definition.TargetValue.Value,
            definition.ZeroScoreValue, settings.ScoreFloor, settings.ScoreCap);
        return score is null
            ? (KpiScoreStatus.MissingConfiguration, null, WithReason(calculated.EvidenceJson, Reasons.ZeroScoreValueRequired))
            : (KpiScoreStatus.Available, score, calculated.EvidenceJson);
    }

    private static string WithReason(string evidenceJson, string reasonCode)
    {
        var evidence = JsonSerializer.Deserialize<Dictionary<string, object?>>(evidenceJson) ?? new();
        evidence["ReasonCode"] = reasonCode;
        return JsonSerializer.Serialize(evidence);
    }

    private Task<MetricResult> CalculateMetricAsync(Context context) =>
        Metrics.TryGetValue(context.Definition.MetricCode, out var metric) && metric.Calculate is not null
            ? metric.Calculate(this, context)
            : Task.FromResult(new MetricResult(null, null, null, KpiScoreStatus.SourceUnavailable,
                Evidence(context.Definition.SourceModule, [], Reasons.SourceNotBuilt)));

    public static async Task<KpiPeriod> GetOrCreatePeriodAsync(AppDbContext db, int year, int month, int userId, CancellationToken ct)
    {
        var existing = await db.KpiPeriods.SingleOrDefaultAsync(item =>
            item.Year == year && item.Month == month && item.UserId == userId, ct);
        if (existing is not null) return existing;
        var timeZone = await DisplaySettings.ZoneAsync(db, ct);
        var localStart = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        var period = new KpiPeriod
        {
            Year = year,
            Month = month,
            UserId = userId,
            TimeZoneId = DisplaySettings.CanonicalTimeZoneId(timeZone.Id),
            PeriodStartUtc = TimeZoneInfo.ConvertTimeToUtc(localStart, timeZone),
            PeriodEndUtc = TimeZoneInfo.ConvertTimeToUtc(localStart.AddMonths(1), timeZone),
        };
        db.KpiPeriods.Add(period);
        await db.SaveChangesAsync(ct);
        return period;
    }

    private async Task<MetricResult> SalesConversionAsync(Context x)
    {
        var leads = await db.Leads.AsNoTracking()
            .Where(item => item.OwnerUserId == x.UserId && item.CreatedAt >= x.Period.PeriodStartUtc && item.CreatedAt < x.Period.PeriodEndUtc)
            .Select(item => new { item.Id, item.Status, item.ConvertedAt })
            .ToListAsync(x.Ct);
        var converted = leads.Count(item => item.Status == LeadStatus.Converted && item.ConvertedAt < x.Period.PeriodEndUtc);
        return Ratio("Lead", leads.Select(item => item.Id), converted, leads.Count);
    }

    private async Task<MetricResult> SalesRevenueAsync(Context x)
    {
        var rows = await db.Contracts.AsNoTracking()
            .Where(item => item.OwnerUserId == x.UserId &&
                item.Direction == ContractDirection.Upstream &&
                item.SignedDate >= x.Period.PeriodStartUtc &&
                item.SignedDate < x.Period.PeriodEndUtc &&
                item.Status != ContractStatus.Cancelled)
            .Select(item => new { item.Id, item.Value })
            .ToListAsync(x.Ct);
        return Value(rows.Sum(item => item.Value), rows.Select(item => item.Id), "Contract");
    }

    private async Task<MetricResult> SalesFirstResponseAsync(Context x)
    {
        var leads = await db.Leads.AsNoTracking()
            .Where(item => item.OwnerUserId == x.UserId && item.CreatedAt >= x.Period.PeriodStartUtc && item.CreatedAt < x.Period.PeriodEndUtc)
            .Select(item => new
            {
                item.Id,
                item.CreatedAt,
                FirstInteraction = item.Activities.Where(activity => activity.Type != LeadActivityType.Note)
                    .OrderBy(activity => activity.CreatedAt).Select(activity => (DateTime?)activity.CreatedAt).FirstOrDefault(),
            })
            .ToListAsync(x.Ct);
        var responded = leads.Where(item => item.FirstInteraction.HasValue).ToList();
        if (responded.Count == 0)
            return Missing("Lead", leads.Select(item => item.Id), Reasons.NoFirstInteraction);
        var raw = (decimal)responded.Average(item => (item.FirstInteraction!.Value - item.CreatedAt).TotalHours);
        return Value(Math.Round(raw, 4), responded.Select(item => item.Id), "Lead");
    }

    private async Task<MetricResult> TenderWinRateAsync(Context x)
    {
        var tenders = await TenderReporting.FirstSubmissions(db.TenderSubmissions.AsNoTracking(),
                x.Period.PeriodStartUtc, x.Period.PeriodEndUtc)
            .Where(item => item.Tender.PreparerUserId == x.UserId)
            .Select(item => new { item.TenderId, item.Tender.Status })
            .ToListAsync(x.Ct);
        return Ratio("Tender", tenders.Select(item => item.TenderId),
            tenders.Count(item => item.Status == TenderStatus.Won), tenders.Count);
    }

    private async Task<MetricResult> TenderOnTimeAsync(Context x)
    {
        var items = await db.TenderChecklistItems.AsNoTracking()
            .Where(item => (item.OwnerUserId == x.UserId || item.OwnerUserId == null && item.Tender.PreparerUserId == x.UserId) &&
                item.IsRequired && item.CompletedAt >= x.Period.PeriodStartUtc && item.CompletedAt < x.Period.PeriodEndUtc &&
                item.InternalDeadline != null)
            .Select(item => new { item.Id, item.InternalDeadline, item.CompletedAt })
            .ToListAsync(x.Ct);
        return Ratio("TenderChecklistItem", items.Select(item => item.Id),
            items.Count(item => item.CompletedAt!.Value <= item.InternalDeadline!.Value), items.Count);
    }

    private async Task<MetricResult> TenderEstimateAccuracyAsync(Context x)
    {
        var rows = await db.OperationalProjects.AsNoTracking()
            .Where(project => project.CompletedAt >= x.Period.PeriodStartUtc && project.CompletedAt < x.Period.PeriodEndUtc &&
                project.FinalProjectBoqRevisionId != null &&
                project.FinalProjectBoqRevision!.SourceTenderEstimateRevisionId != null &&
                project.FinalProjectBoqRevision.SourceTenderEstimateRevision!.Tender.PreparerUserId == x.UserId)
            .Select(project => new
            {
                project.Id,
                RevisionId = project.FinalProjectBoqRevisionId!.Value,
                ExecutionValue = project.FinalProjectBoqRevision!.CostTotal,
                TenderValue = project.FinalProjectBoqRevision.SourceTenderEstimateRevision!.CostSubtotal,
            })
            .ToListAsync(x.Ct);
        if (rows.Count == 0)
            return Missing("OperationalProject", [], Reasons.NoRecords);
        if (rows.Any(item => item.TenderValue <= 0))
            return Failed("OperationalProject", rows.Select(item => item.Id), Reasons.TenderCostZero);
        var values = rows.Select(item => Math.Max(0m,
            100m - Math.Abs(item.ExecutionValue - item.TenderValue) / item.TenderValue * 100m)).ToList();
        var raw = Math.Round(values.Average(), 4);
        return new MetricResult(raw, null, rows.Count, KpiScoreStatus.Available,
            JsonSerializer.Serialize(new
            {
                EntityType = "OperationalProject",
                RecordIds = rows.Select(item => item.Id),
                RevisionIds = rows.Select(item => item.RevisionId),
                ReasonCode = (string?)null,
            }));
    }

    private async Task<MetricResult> DesignOnTimeAsync(Context x)
    {
        var (localStart, localEnd) = LocalDateRange(x.Period);
        var tasks = await db.DesignScheduleTasks.AsNoTracking()
            .Where(item => item.AssigneeMember.UserId == x.UserId && item.ActualEnd >= localStart && item.ActualEnd < localEnd)
            .Select(item => new { item.Id, item.PlannedEnd, item.ActualEnd })
            .ToListAsync(x.Ct);
        return Ratio("DesignScheduleTask", tasks.Select(item => item.Id),
            tasks.Count(item => item.ActualEnd <= item.PlannedEnd), tasks.Count);
    }

    private async Task<MetricResult> DesignFirstPassAsync(Context x)
    {
        var basic = await db.BasicDesignDocs.AsNoTracking()
            .Where(item => item.OwnerUserId == x.UserId && item.UpdatedAt >= x.Period.PeriodStartUtc && item.UpdatedAt < x.Period.PeriodEndUtc &&
                (item.Status == BasicDesignDocStatus.InternallyApproved || item.Status == BasicDesignDocStatus.SubmittedForPermit || item.Status == BasicDesignDocStatus.PermitApproved))
            .Select(item => new
            {
                item.Id,
                RevisionCount = db.DrawingRevisions.Count(revision => revision.TargetType == DrawingRevisionTargetType.BasicDesignDoc && revision.TargetId == item.Id),
            })
            .ToListAsync(x.Ct);
        var shop = await db.ShopDrawings.AsNoTracking()
            .Where(item => item.OwnerUserId == x.UserId && item.UpdatedAt >= x.Period.PeriodStartUtc && item.UpdatedAt < x.Period.PeriodEndUtc &&
                (item.Status == ShopDrawingStatus.Approved || item.Status == ShopDrawingStatus.PendingIfc || item.Status == ShopDrawingStatus.Released))
            .Select(item => new
            {
                item.Id,
                RevisionCount = db.DrawingRevisions.Count(revision => revision.TargetType == DrawingRevisionTargetType.ShopDrawing && revision.TargetId == item.Id),
            })
            .ToListAsync(x.Ct);
        var ids = basic.Select(item => $"BasicDesignDoc:{item.Id}")
            .Concat(shop.Select(item => $"ShopDrawing:{item.Id}"))
            .ToList();
        var count = basic.Count + shop.Count;
        if (count == 0) return Missing("Drawing", [], Reasons.NoRecords);
        var firstPass = basic.Count(item => item.RevisionCount == 0) + shop.Count(item => item.RevisionCount == 0);
        var raw = Math.Round((decimal)firstPass / count * 100m, 4);
        return new MetricResult(raw, firstPass, count, KpiScoreStatus.Available,
            JsonSerializer.Serialize(new { EntityType = "Drawing", RecordIds = ids, ReasonCode = (string?)null }));
    }

    private async Task<MetricResult> SiteProgressVarianceAsync(Context x)
    {
        var (localStart, localEnd) = LocalDateRange(x.Period);
        var tasks = await db.ConstructionTasks.AsNoTracking()
            .Where(item => item.OwnerUserId == x.UserId && item.Status == ConstructionTaskStatus.Completed &&
                item.ActualEnd >= localStart && item.ActualEnd < localEnd)
            .Select(item => new { item.Id, item.PlannedStart, item.PlannedEnd, item.ActualStart, item.ActualEnd })
            .ToListAsync(x.Ct);
        if (tasks.Count == 0) return Missing("ConstructionTask", [], Reasons.NoRecords);
        var variances = tasks.Select(item =>
        {
            var plannedDays = Math.Max(item.PlannedEnd.DayNumber - item.PlannedStart.DayNumber + 1, 1);
            var actualStart = item.ActualStart ?? item.PlannedStart;
            var actualDays = Math.Max(item.ActualEnd!.Value.DayNumber - actualStart.DayNumber + 1, 1);
            return Math.Abs((decimal)(actualDays - plannedDays) / plannedDays * 100m);
        });
        return Value(Math.Round(variances.Average(), 4), tasks.Select(item => item.Id), "ConstructionTask");
    }

    private async Task<MetricResult> DesignSiteErrorCountAsync(Context x)
    {
        var rows = await db.PunchItems.AsNoTracking()
            .Where(item => item.Status == PunchStatus.Verified &&
                item.RootCause == PunchRootCause.Design &&
                item.ResponsibleDesignUserId == x.UserId &&
                item.RootCauseConfirmedAt != null &&
                item.VerifiedAt >= x.Period.PeriodStartUtc &&
                item.VerifiedAt < x.Period.PeriodEndUtc)
            .Select(item => item.Id)
            .ToListAsync(x.Ct);
        return Value(rows.Count, rows, "PunchItem");
    }

    private async Task<MetricResult> FirstAcceptanceAsync(Context x)
    {
        var records = await db.AcceptanceRecords.AsNoTracking()
            .Where(item => item.CreatedByUserId == x.UserId && item.ApprovedAt >= x.Period.PeriodStartUtc && item.ApprovedAt < x.Period.PeriodEndUtc && item.Status == AcceptanceStatus.Approved)
            .Select(item => new { item.Id, item.RevisionCount })
            .ToListAsync(x.Ct);
        return Ratio("AcceptanceRecord", records.Select(item => item.Id),
            records.Count(item => item.RevisionCount == 0), records.Count);
    }

    private async Task<MetricResult> HseViolationCountAsync(Context x)
    {
        var ids = await db.HseViolations.AsNoTracking()
            .Where(item => item.ResponsibleSiteUserId == x.UserId &&
                item.ConfirmedAt >= x.Period.PeriodStartUtc &&
                item.ConfirmedAt < x.Period.PeriodEndUtc &&
                (item.Status == HseViolationStatus.Confirmed ||
                 item.Status == HseViolationStatus.Remediated ||
                 item.Status == HseViolationStatus.Closed))
            .Select(item => item.Id)
            .ToListAsync(x.Ct);
        return Value(ids.Count, ids, "HseViolation");
    }

    private async Task<MetricResult> MaterialWasteRateAsync(Context x)
    {
        var rows = await db.WarehouseIssueLines.AsNoTracking()
            .Where(line => line.WarehouseIssue.ResponsibleSiteUserId == x.UserId &&
                line.WarehouseIssue.PostedAt >= x.Period.PeriodStartUtc && line.WarehouseIssue.PostedAt < x.Period.PeriodEndUtc &&
                (line.WarehouseIssue.Status == WarehouseLedgerStatus.Posted || line.WarehouseIssue.Status == WarehouseLedgerStatus.Reversed))
            .Select(line => new
            {
                line.WarehouseIssueId,
                line.WarehouseIssue.OperationalProjectId,
                line.ProjectBoqLine.ItemCode,
                Quantity = line.WarehouseIssue.ReversalOfIssueId.HasValue ? -line.IssuedQuantity : line.IssuedQuantity,
            })
            .ToListAsync(x.Ct);
        if (rows.Count == 0) return Missing("WarehouseIssue", [], Reasons.NoRecords);

        decimal excess = 0m;
        decimal allowanceTotal = 0m;
        foreach (var projectGroup in rows.GroupBy(item => item.OperationalProjectId))
        {
            var finalRevisionId = await db.OperationalProjects.AsNoTracking()
                .Where(item => item.Id == projectGroup.Key && item.CompletedAt < x.Period.PeriodEndUtc)
                .Select(item => item.FinalProjectBoqRevisionId)
                .SingleOrDefaultAsync(x.Ct);
            var revisionId = finalRevisionId ?? await db.ProjectBoqRevisions.AsNoTracking()
                .Where(item => item.OperationalProjectId == projectGroup.Key && item.Status == ProjectBoqRevisionStatus.Approved &&
                    item.ApprovedAt < x.Period.PeriodEndUtc)
                .OrderByDescending(item => item.ApprovedAt).ThenByDescending(item => item.RevisionNumber)
                .Select(item => (int?)item.Id).FirstOrDefaultAsync(x.Ct);
            if (!revisionId.HasValue)
                return Failed("WarehouseIssue", projectGroup.Select(item => item.WarehouseIssueId), Reasons.BoqAllowanceMissing);
            var codes = projectGroup.Select(item => item.ItemCode).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var allowances = await db.ProjectBoqLines.AsNoTracking().Where(item =>
                    item.ProjectBoqRevisionId == revisionId && codes.Contains(item.ItemCode))
                .ToDictionaryAsync(item => item.ItemCode, item => item.ApprovedQuantity, StringComparer.OrdinalIgnoreCase, x.Ct);
            foreach (var itemGroup in projectGroup.GroupBy(item => item.ItemCode, StringComparer.OrdinalIgnoreCase))
            {
                var issued = Math.Max(itemGroup.Sum(item => item.Quantity), 0m);
                var allowance = allowances.GetValueOrDefault(itemGroup.Key);
                if (issued > 0 && allowance <= 0)
                    return Failed("WarehouseIssue", itemGroup.Select(item => item.WarehouseIssueId), Reasons.BoqAllowanceMissing);
                excess += Math.Max(issued - allowance, 0m);
                allowanceTotal += allowance;
            }
        }
        if (allowanceTotal <= 0)
            return Failed("WarehouseIssue", rows.Select(item => item.WarehouseIssueId), Reasons.BoqAllowanceMissing);
        var raw = Math.Round(excess / allowanceTotal * 100m, 4);
        return Value(raw, rows.Select(item => item.WarehouseIssueId), "WarehouseIssue");
    }

    private async Task<MetricResult> ProcurementCostOptimizationAsync(Context x)
    {
        var rows = await db.ContractLines.AsNoTracking()
            .Where(item => item.ProcurementOwnerUserId == x.UserId &&
                item.Contract.Direction == ContractDirection.Downstream && item.Contract.SignedDate >= x.Period.PeriodStartUtc &&
                item.Contract.SignedDate < x.Period.PeriodEndUtc && item.Contract.Status != ContractStatus.Draft &&
                item.Contract.Status != ContractStatus.Cancelled)
            .Select(item => new
            {
                item.Id,
                item.Quantity,
                item.NegotiatedUnitPrice,
                item.ProjectBoqLine.BudgetUnitPrice,
            })
            .ToListAsync(x.Ct);
        if (rows.Count == 0)
            return Missing("ContractLine", [], Reasons.NoRecords);
        var budget = rows.Sum(item => item.BudgetUnitPrice * item.Quantity);
        if (budget <= 0)
            return Failed("ContractLine", rows.Select(item => item.Id), Reasons.BoqBudgetZero);
        var savings = rows.Sum(item => (item.BudgetUnitPrice - item.NegotiatedUnitPrice) * item.Quantity);
        return new MetricResult(Math.Round(100m * savings / budget, 4), savings, budget, KpiScoreStatus.Available,
            Evidence("ContractLine", rows.Select(item => item.Id), null));
    }

    private async Task<MetricResult> ProcurementDeliveryHoursAsync(Context x)
    {
        var rows = await db.MaterialRequests.AsNoTracking()
            .Where(item => item.AssignedProcurementUserId == x.UserId && item.Status == MaterialRequestStatus.Fulfilled &&
                item.FulfilledAt >= x.Period.PeriodStartUtc && item.FulfilledAt < x.Period.PeriodEndUtc)
            .Select(item => new { item.Id, item.ApprovedAt, item.FulfilledAt })
            .ToListAsync(x.Ct);
        if (rows.Count == 0) return Missing("MaterialRequest", [], Reasons.NoRecords);
        if (rows.Any(item => item.ApprovedAt == null || item.FulfilledAt < item.ApprovedAt))
            return Failed("MaterialRequest", rows.Select(item => item.Id), Reasons.InvalidTimestamps);
        var raw = Math.Round((decimal)rows.Average(item => (item.FulfilledAt!.Value - item.ApprovedAt!.Value).TotalHours), 4);
        return Value(raw, rows.Select(item => item.Id), "MaterialRequest");
    }

    private async Task<MetricResult> VendorRatingAsync(Context x)
    {
        var rows = await db.VendorRatings.AsNoTracking()
            .Where(item => item.ProcurementOwnerUserId == x.UserId && item.ApprovedAt >= x.Period.PeriodStartUtc &&
                item.ApprovedAt < x.Period.PeriodEndUtc &&
                (item.Status == VendorRatingStatus.Approved || item.Status == VendorRatingStatus.Superseded))
            .Select(item => new { item.Id, item.OverallScore })
            .ToListAsync(x.Ct);
        if (rows.Count == 0) return Missing("VendorRating", [], Reasons.NoRecords);
        var raw = Math.Round(rows.Average(item => item.OverallScore), 4);
        return new MetricResult(raw, null, rows.Count, KpiScoreStatus.Available,
            Evidence("VendorRating", rows.Select(item => item.Id), null));
    }

    private async Task<MetricResult> ReceivableOnTimeRateAsync(Context x)
    {
        var localStart = new DateTime(x.Period.Year, x.Period.Month, 1);
        var localEnd = localStart.AddMonths(1);
        var rows = await db.ContractPaymentMilestones.AsNoTracking()
            .Where(item => item.Contract.Direction == ContractDirection.Upstream &&
                item.Contract.Status != ContractStatus.Cancelled &&
                item.ResponsibleAccountantUserId == x.UserId &&
                item.DueDate >= localStart && item.DueDate < localEnd)
            .Select(item => new { item.Id, item.DueDate, item.ActualPaymentDate, item.Status })
            .ToListAsync(x.Ct);
        return Ratio(
            "ContractPaymentMilestone",
            rows.Select(item => item.Id),
            rows.Count(item => item.Status == PaymentMilestoneStatus.Paid &&
                item.ActualPaymentDate <= item.DueDate),
            rows.Count);
    }

    private async Task<MetricResult> PartnerPaymentHoursAsync(Context x)
    {
        var rows = await db.PaymentRequests.AsNoTracking()
            .Where(item => item.AssignedAccountantUserId == x.UserId && item.Status == PaymentRequestStatus.Paid &&
                item.PaidAt >= x.Period.PeriodStartUtc && item.PaidAt < x.Period.PeriodEndUtc)
            .Select(item => new { item.Id, item.ValidatedAt, item.PaidAt })
            .ToListAsync(x.Ct);
        if (rows.Count == 0)
            return Missing("PaymentRequest", [], Reasons.NoRecords);
        if (rows.Any(item => item.ValidatedAt == null || item.PaidAt < item.ValidatedAt))
            return Failed("PaymentRequest", rows.Select(item => item.Id), Reasons.InvalidTimestamps);
        var raw = Math.Round((decimal)rows.Average(item => (item.PaidAt!.Value - item.ValidatedAt!.Value).TotalHours), 4);
        return Value(raw, rows.Select(item => item.Id), "PaymentRequest");
    }

    private async Task<MetricResult> AccountingCorrectionCountAsync(Context x)
    {
        var ids = await db.AccountingCorrections.AsNoTracking()
            .Where(item => item.ResponsibleAccountantUserId == x.UserId && item.ReversalOfCorrectionId == null &&
                item.AccountingPeriod.Status == AccountingPeriodStatus.Closed &&
                (item.Status == AccountingCorrectionStatus.Approved || item.Status == AccountingCorrectionStatus.Reversed) &&
                item.ApprovedAt >= x.Period.PeriodStartUtc && item.ApprovedAt < x.Period.PeriodEndUtc)
            .Select(item => item.Id)
            .ToListAsync(x.Ct);
        return Value(ids.Count, ids, "AccountingCorrection");
    }

    private async Task<MetricResult> VerifiedWorkTaskCountAsync(Context x)
    {
        var ids = await db.DepartmentWorkTasks.AsNoTracking()
            .Where(item => item.AssigneeUserId == x.UserId &&
                item.KpiDefinitionId == x.Definition.Id &&
                item.Status == WorkTaskStatus.Verified &&
                item.VerifiedAt >= x.Period.PeriodStartUtc && item.VerifiedAt < x.Period.PeriodEndUtc)
            .Select(item => item.Id)
            .ToListAsync(x.Ct);
        return Value(ids.Count, ids, EntityTypes.DepartmentWorkTask);
    }

    private static (DateOnly Start, DateOnly End) LocalDateRange(KpiPeriod period) =>
        (new DateOnly(period.Year, period.Month, 1), new DateOnly(period.Year, period.Month, 1).AddMonths(1));

    private static MetricResult Ratio(string entityType, IEnumerable<int> ids, int numerator, int denominator)
    {
        var idList = ids.ToList();
        if (denominator == 0) return Missing(entityType, idList, Reasons.NoRecords);
        var raw = Math.Round((decimal)numerator / denominator * 100m, 4);
        return new MetricResult(raw, numerator, denominator, KpiScoreStatus.Available, Evidence(entityType, idList, null));
    }

    private static MetricResult Value(decimal raw, IEnumerable<int> ids, string entityType) =>
        new(raw, null, null, KpiScoreStatus.Available, Evidence(entityType, ids, null));

    private static MetricResult Missing(string entityType, IEnumerable<int> ids, string reasonCode) =>
        new(null, null, null, KpiScoreStatus.MissingData, Evidence(entityType, ids, reasonCode));

    private static MetricResult Failed(string entityType, IEnumerable<int> ids, string reasonCode) =>
        new(null, null, null, KpiScoreStatus.DataError, Evidence(entityType, ids, reasonCode));

    private static string Evidence(string entityType, IEnumerable<int> ids, string? reasonCode) =>
        JsonSerializer.Serialize(new { EntityType = entityType, RecordIds = ids, ReasonCode = reasonCode });
}
