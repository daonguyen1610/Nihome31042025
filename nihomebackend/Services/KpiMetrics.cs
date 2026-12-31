using System.Text.Json.Serialization;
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

/// <summary>How the records of an indicator become one value.</summary>
public enum KpiAggregation
{
    /// <summary>Sum of values over sum of bases, as a percentage.</summary>
    Rate,
    /// <summary>Mean of the record values.</summary>
    Average,
    /// <summary>Sum of the record values. Zero counts only for someone who had work in the month.</summary>
    Sum,
}

/// <summary>One source record behind an indicator, as the employee can recognise it.</summary>
public sealed record KpiRecord(string Type, int Id, string Code, string Name, decimal Value, decimal Basis = 1m)
{
    /// <summary>Set when this record cannot be scored; excluding it clears the error.</summary>
    public string? ErrorCode { get; init; }
    /// <summary>Permits: how many times the authority sent the permit back.</summary>
    public int? ReturnCount { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public KpiScheduleSnapshot? ScheduleSnapshot { get; init; }
}

public sealed record KpiScheduleSnapshot(int ProjectId, int RevisionId, int RevisionVersion, DateOnly AsOfDate,
    decimal PlanPercent, decimal ActualPercent, decimal DelayPercent);

/// <param name="Records">Records that count in the month.</param>
/// <param name="HadWork">For a sum: the person did the work, so no record means zero instead of no data.</param>
/// <param name="ErrorCode">Set when the records contradict each other and cannot be scored.</param>
public sealed record KpiSource(List<KpiRecord> Records, bool HadWork = false, string? ErrorCode = null);

/// <summary>One calculation the administrator can attach to a position.</summary>
/// <param name="Unit">Unit of the value and the target.</param>
/// <param name="Aggregation">How records become the value.</param>
/// <param name="SourceModule">Module that owns the records.</param>
/// <param name="Load">Reads the source records; null while no table holds the data.</param>
public sealed record KpiMetric(
    KpiMetricUnit Unit, KpiAggregation Aggregation, string SourceModule, Func<KpiMetricContext, Task<KpiSource>>? Load);

/// <summary>Whose records of which month are read, with the settings the rules need.</summary>
public sealed record KpiMetricContext(
    AppDbContext Db, int UserId, int DefinitionId, KpiPeriod Period, KpiSettings Settings, TimeZoneInfo Zone, CancellationToken Ct)
{
    public DateTime From => Period.PeriodStartUtc;
    public DateTime To => Period.PeriodEndUtc;
    public DateOnly FirstDay => new(Period.Year, Period.Month, 1);
    public DateOnly NextMonth => FirstDay.AddMonths(1);
    // Date fields hold the day written on them at midnight, not an instant in the zone.
    public DateTime FromDate => FirstDay.ToDateTime(TimeOnly.MinValue);
    public DateTime ToDate => NextMonth.ToDateTime(TimeOnly.MinValue);

    public DateOnly Local(DateTime value) => DateOnly.FromDateTime(LocalTime(value));

    public DateTime LocalTime(DateTime value) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(value, DateTimeKind.Utc), Zone);

    public DateOnly? Local(DateTime? value) => value is { } date ? Local(date) : null;

    /// <summary>The day written in a date field.</summary>
    public static DateOnly? Day(DateTime? value) => value is { } date ? DateOnly.FromDateTime(date) : null;

    /// <summary>
    /// Work due in the month: on time when done by its deadline. Work not done yet is late only
    /// after its deadline has passed.
    /// </summary>
    public KpiSource OnTime(string type, IEnumerable<KpiDeadline> rows)
    {
        var today = Local(DateTime.UtcNow);
        return new KpiSource(rows.Where(row => row.Done is not null || row.Due < today)
            .Select(row => new KpiRecord(type, row.Id, row.Code, row.Name, row.Done <= row.Due ? 1m : 0m)).ToList());
    }
}

public sealed record KpiDeadline(int Id, string Code, string Name, DateOnly Due, DateOnly? Done);

/// <summary>
/// The catalogue of KPI calculations (PRD v2 section 6). Each reads one person's operational
/// records of one month; <see cref="KpiCalculator"/> turns them into a score.
/// </summary>
public static class KpiMetrics
{
    private const KpiAggregation Rate = KpiAggregation.Rate;
    private const KpiAggregation Average = KpiAggregation.Average;
    private const KpiAggregation Sum = KpiAggregation.Sum;

    public static readonly IReadOnlyDictionary<string, KpiMetric> All = new Dictionary<string, KpiMetric>(StringComparer.Ordinal)
    {
        ["SalesLeadConversionRate"] = new(KpiMetricUnit.Percent, Rate, "M1", SalesConversionAsync),
        ["SalesNewContractRevenue"] = new(KpiMetricUnit.Money, Sum, "M6", SalesRevenueAsync),
        ["SalesFirstInteractionHours"] = new(KpiMetricUnit.Hours, Average, "M1", SalesFirstResponseAsync),
        ["TenderWinRate"] = new(KpiMetricUnit.Percent, Rate, "M1", TenderWinRateAsync),
        ["TenderOnTimePreparationRate"] = new(KpiMetricUnit.Percent, Rate, "M1", TenderOnTimeAsync),
        ["TenderEstimateAccuracy"] = new(KpiMetricUnit.Percent, Average, "M5", TenderEstimateAccuracyAsync),
        ["DesignReleaseOnTimeRate"] = new(KpiMetricUnit.Percent, Rate, "M2", DesignOnTimeAsync),
        ["DesignFirstPassRate"] = new(KpiMetricUnit.Percent, Rate, "M2", DesignFirstPassAsync),
        ["DesignSiteErrorCount"] = new(KpiMetricUnit.Count, Sum, "M4", DesignSiteErrorsAsync),
        ["SiteProgressVariance"] = new(KpiMetricUnit.Percent, Average, "M4", SiteProgressDelayAsync),
        ["ProjectScheduleDelay"] = new(KpiMetricUnit.Percent, Average, "M4", ProjectScheduleDelayAsync),
        ["PunchAverageCloseDays"] = new(KpiMetricUnit.Days, Average, "M4", ProjectPunchDaysAsync),
        ["WbsMilestoneOnTimeRate"] = new(KpiMetricUnit.Percent, Rate, "M4", SiteTasksOnTimeAsync),
        ["MaterialWasteRate"] = new(KpiMetricUnit.Percent, Rate, "M5", MaterialWasteAsync),
        ["HseComplianceRate"] = new(KpiMetricUnit.Percent, Rate, "M4", HseClosedOnTimeAsync),
        ["HseViolationCount"] = new(KpiMetricUnit.Count, Sum, "M4", HseViolationsAsync),
        ["FirstAcceptanceRate"] = new(KpiMetricUnit.Percent, Rate, "M4", FirstAcceptanceAsync),
        ["PunchAverageResolutionDays"] = new(KpiMetricUnit.Days, Average, "M4", AssignedPunchDaysAsync),
        ["QualityDossierOnTimeRate"] = new(KpiMetricUnit.Percent, Rate, "M4", QualityDossiersOnTimeAsync),
        ["OwnerQsOnTimeRate"] = new(KpiMetricUnit.Percent, Rate, "M4", OwnerQsOnTimeAsync),
        ["SubcontractorQsReviewDays"] = new(KpiMetricUnit.Days, Average, "M4", SubcontractorQsDaysAsync),
        ["ProcurementCostOptimization"] = new(KpiMetricUnit.Percent, Rate, "M5", ProcurementSavingsAsync),
        ["ProcurementDeliveryHours"] = new(KpiMetricUnit.Hours, Average, "M5", ProcurementDeliveryAsync),
        ["VendorRating"] = new(KpiMetricUnit.Points, Average, "M5", VendorRatingAsync),
        ["PermitOnTimeRate"] = new(KpiMetricUnit.Percent, Rate, "M3", PermitsOnTimeAsync),
        ["PermitFirstSubmissionRate"] = new(KpiMetricUnit.Percent, Rate, "M3", PermitsFirstSubmissionAsync),
        ["OriginalDossierScannedRate"] = new(KpiMetricUnit.Percent, Rate, "M7", PermitsScannedAsync),
        ["ReceivableOnTimeRate"] = new(KpiMetricUnit.Percent, Rate, "M6", ReceivablesOnTimeAsync),
        ["PaymentInRunRate"] = new(KpiMetricUnit.Percent, Rate, "M6", PaymentsInRunAsync),
        ["PartnerPaymentHours"] = new(KpiMetricUnit.Hours, Average, "M6", PaymentHoursAsync),
        ["AccountingCorrectionCount"] = new(KpiMetricUnit.Count, Sum, "M6", AccountingCorrectionsAsync),
        ["KpiLockOnTimeRate"] = new(KpiMetricUnit.Percent, Rate, "M8", KpiLocksOnTimeAsync),
        ["VerifiedWorkTaskCount"] = new(KpiMetricUnit.Count, Sum, "M8", VerifiedWorkTasksAsync),
        // PRD v2 indicators no table holds the data for.
        ["PmActualCostToBudgetRate"] = new(KpiMetricUnit.Percent, Rate, "M6", null),
        ["VariationApprovedValueRate"] = new(KpiMetricUnit.Percent, Rate, "M4", null),
        ["RecruitmentOnTimeRate"] = new(KpiMetricUnit.Percent, Rate, "M0", null),
        ["AdminRequestHandlingDays"] = new(KpiMetricUnit.Days, Average, "M0", null),
    };

    /// <summary>Opportunities closed in the month: the share that became a signed contract.</summary>
    private static async Task<KpiSource> SalesConversionAsync(KpiMetricContext x) => new(await x.Db.Opportunities.AsNoTracking()
        .Where(item => item.OwnerUserId == x.UserId && item.ClosedAt >= x.From && item.ClosedAt < x.To &&
            (item.Stage == OpportunityStage.Won || item.Stage == OpportunityStage.Lost))
        .Select(item => new KpiRecord(nameof(Opportunity), item.Id, "", item.Name,
            item.Stage == OpportunityStage.Won && x.Db.Contracts.Any(contract => contract.Status != ContractStatus.Cancelled &&
                contract.SignedDate != null && contract.Direction == ContractDirection.Upstream &&
                (contract.OpportunityId == item.Id || item.WonQuoteId != null && contract.QuoteId == item.WonQuoteId)) ? 1m : 0m, 1m))
        .ToListAsync(x.Ct));

    /// <summary>Contracts signed in the month, credited to the salesperson in charge of the opportunity.</summary>
    private static async Task<KpiSource> SalesRevenueAsync(KpiMetricContext x) => new(
        await x.Db.Contracts.AsNoTracking()
            .Where(item => item.Direction == ContractDirection.Upstream && item.Status != ContractStatus.Cancelled &&
                item.SignedDate >= x.FromDate && item.SignedDate < x.ToDate &&
                (item.Opportunity != null ? item.Opportunity.OwnerUserId : item.OwnerUserId) == x.UserId)
            .Select(item => new KpiRecord(nameof(Contract), item.Id, item.ContractNumber, item.Customer.Name, item.Value, 1m))
            .ToListAsync(x.Ct),
        HadWork: await x.Db.Opportunities.AnyAsync(item => item.OwnerUserId == x.UserId && item.CreatedAt < x.To &&
            (item.ClosedAt == null || item.ClosedAt >= x.From), x.Ct));

    /// <summary>Hours from a new lead to the first contact; a lead nobody contacted is still waiting.</summary>
    private static async Task<KpiSource> SalesFirstResponseAsync(KpiMetricContext x)
    {
        var leads = await x.Db.Leads.AsNoTracking()
            .Where(item => item.OwnerUserId == x.UserId && item.CreatedAt >= x.From && item.CreatedAt < x.To)
            .Select(item => new
            {
                item.Id,
                item.Name,
                item.CompanyName,
                item.CreatedAt,
                First = item.Activities.Where(activity => activity.Type != LeadActivityType.Note)
                    .Min(activity => (DateTime?)activity.CreatedAt),
            }).ToListAsync(x.Ct);
        // A lead still unanswered, or answered later, counts only until the month ends.
        return new(leads.Select(item => new KpiRecord(nameof(Lead), item.Id, "", item.CompanyName ?? item.Name,
            Hours(item.CreatedAt, new[] { item.First ?? DateTime.UtcNow, x.To }.Min()))).ToList());
    }

    /// <summary>Tenders and quotes decided in the month: the share won.</summary>
    private static async Task<KpiSource> TenderWinRateAsync(KpiMetricContext x)
    {
        var tenders = await x.Db.Tenders.AsNoTracking()
            .Where(item => item.PreparerUserId == x.UserId && item.ClosedAt >= x.From && item.ClosedAt < x.To &&
                (item.Status == TenderStatus.Won || item.Status == TenderStatus.Lost))
            .Select(item => new KpiRecord(nameof(Tender), item.Id, item.Code, item.Name, item.Status == TenderStatus.Won ? 1m : 0m, 1m))
            .ToListAsync(x.Ct);
        var quotes = await x.Db.Quotes.AsNoTracking()
            .Where(item => item.OwnerUserId == x.UserId && item.ClosedAt >= x.From && item.ClosedAt < x.To &&
                (item.Status == QuoteStatus.CustomerApproved || item.Status == QuoteStatus.Rejected))
            .Select(item => new KpiRecord(nameof(Quote), item.Id, item.Code, item.Opportunity != null ? item.Opportunity.Name : item.Customer.Name,
                item.Status == QuoteStatus.CustomerApproved ? 1m : 0m, 1m))
            .ToListAsync(x.Ct);
        return new([.. tenders, .. quotes]);
    }

    private static async Task<KpiSource> TenderOnTimeAsync(KpiMetricContext x)
    {
        var rows = await x.Db.TenderChecklistItems.AsNoTracking()
            .Where(item => (item.OwnerUserId == x.UserId || item.OwnerUserId == null && item.Tender.PreparerUserId == x.UserId) &&
                item.IsRequired && item.Status != TenderChecklistItemStatus.NotApplicable &&
                item.Tender.Status != TenderStatus.Cancelled &&
                item.InternalDeadline >= x.FromDate && item.InternalDeadline < x.ToDate)
            .Select(item => new { item.Id, item.Tender.Code, item.Title, item.InternalDeadline, item.CompletedAt })
            .ToListAsync(x.Ct);
        return x.OnTime(nameof(TenderChecklistItem), rows.Select(item => new KpiDeadline(
            item.Id, item.Code, item.Title, DateOnly.FromDateTime(item.InternalDeadline!.Value), x.Local(item.CompletedAt))));
    }

    /// <summary>100 minus the difference between the tender estimate and the final BOQ, in percent.</summary>
    private static async Task<KpiSource> TenderEstimateAccuracyAsync(KpiMetricContext x)
    {
        var rows = await x.Db.OperationalProjects.AsNoTracking()
            .Where(project => project.CompletedAt >= x.From && project.CompletedAt < x.To &&
                project.FinalProjectBoqRevisionId != null &&
                project.FinalProjectBoqRevision!.SourceTenderEstimateRevisionId != null &&
                project.FinalProjectBoqRevision.SourceTenderEstimateRevision!.Tender.PreparerUserId == x.UserId)
            .Select(project => new
            {
                project.Id,
                project.Code,
                project.Name,
                Final = project.FinalProjectBoqRevision!.CostTotal,
                Estimated = project.FinalProjectBoqRevision.SourceTenderEstimateRevision!.CostSubtotal,
            }).ToListAsync(x.Ct);
        return new(rows.Select(item => new KpiRecord(nameof(OperationalProject), item.Id, item.Code, item.Name,
            item.Estimated <= 0 ? 0m : Math.Max(0m, 100m - Math.Abs(item.Final - item.Estimated) / item.Estimated * 100m))
        {
            ErrorCode = item.Estimated <= 0 ? KpiCalculator.Reasons.TenderCostZero : null,
        }).ToList());
    }

    private static async Task<KpiSource> DesignOnTimeAsync(KpiMetricContext x)
    {
        var rows = await x.Db.DesignScheduleTasks.AsNoTracking()
            .Where(item => item.AssigneeMember.UserId == x.UserId && item.PlannedEnd >= x.FirstDay && item.PlannedEnd < x.NextMonth)
            .Select(item => new KpiDeadline(item.Id, item.Code, item.Name, item.PlannedEnd, item.ActualEnd))
            .ToListAsync(x.Ct);
        return x.OnTime(nameof(DesignScheduleTask), rows);
    }

    /// <summary>Drawings first approved in the month without a revision caused by the designer's own error.</summary>
    private static async Task<KpiSource> DesignFirstPassAsync(KpiMetricContext x)
    {
        var ownErrors = x.Settings.InternalRevisionReasonCodes.Split(',').ToList();
        var basic = await x.Db.BasicDesignDocs.AsNoTracking()
            .Where(item => item.OwnerUserId == x.UserId && item.ApprovedAt >= x.From && item.ApprovedAt < x.To &&
                (item.Status == BasicDesignDocStatus.InternallyApproved || item.Status == BasicDesignDocStatus.SubmittedForPermit ||
                 item.Status == BasicDesignDocStatus.PermitApproved))
            .Select(item => new KpiRecord(nameof(BasicDesignDoc), item.Id, item.DocumentCode, item.Title,
                x.Db.DrawingRevisions.Any(revision => revision.TargetType == DrawingRevisionTargetType.BasicDesignDoc &&
                    revision.TargetId == item.Id && ownErrors.Contains(revision.ReasonCode)) ? 0m : 1m, 1m))
            .ToListAsync(x.Ct);
        var shop = await x.Db.ShopDrawings.AsNoTracking()
            .Where(item => item.OwnerUserId == x.UserId && item.ApprovedAt >= x.From && item.ApprovedAt < x.To &&
                (item.Status == ShopDrawingStatus.Approved || item.Status == ShopDrawingStatus.PendingIfc || item.Status == ShopDrawingStatus.Released))
            .Select(item => new KpiRecord(nameof(ShopDrawing), item.Id, item.DrawingCode, item.Title,
                x.Db.DrawingRevisions.Any(revision => revision.TargetType == DrawingRevisionTargetType.ShopDrawing &&
                    revision.TargetId == item.Id && ownErrors.Contains(revision.ReasonCode)) ? 0m : 1m, 1m))
            .ToListAsync(x.Ct);
        return new([.. basic, .. shop]);
    }

    private static async Task<KpiSource> DesignSiteErrorsAsync(KpiMetricContext x)
    {
        var records = await x.Db.PunchItems.AsNoTracking()
            .Where(item => item.Status == PunchStatus.Verified && item.RootCause == PunchRootCause.Design &&
                item.ResponsibleDesignUserId == x.UserId && item.RootCauseConfirmedAt != null &&
                item.VerifiedAt >= x.From && item.VerifiedAt < x.To)
            .Select(item => new KpiRecord(nameof(PunchItem), item.Id, item.PunchCode, item.Title, 1m, 1m))
            .ToListAsync(x.Ct);
        return new(records, HadWork: records.Count > 0 ||
            (await DesignOnTimeAsync(x)).Records.Count > 0 || (await DesignFirstPassAsync(x)).Records.Count > 0);
    }

    /// <summary>S-curve: how far each project was behind its plan at the last snapshot of the month. Ahead counts as 0.</summary>
    private static async Task<KpiSource> SiteProgressDelayAsync(KpiMetricContext x) =>
        LatestDelayPerProject(nameof(CmProgressSnapshot), await x.Db.CmProgressSnapshots.AsNoTracking()
            .Where(item => item.OperationalProject.ProjectManagerUserId == x.UserId &&
                item.AsOfDate >= x.FirstDay && item.AsOfDate < x.NextMonth)
            .Select(item => new DelaySnapshot(item.Id, item.OperationalProjectId, item.AsOfDate,
                item.OperationalProject.Code, item.OperationalProject.Name, item.PlanPercent, item.ActualPercent, null))
            .ToListAsync(x.Ct));

    /// <summary>Master schedule across departments: the PM at the time of the snapshot answers for its delay (issue #644).</summary>
    private static async Task<KpiSource> ProjectScheduleDelayAsync(KpiMetricContext x)
    {
        var inMonth = x.Db.ProjectScheduleProgressSnapshots.AsNoTracking()
            .Where(item => item.AsOfDate >= x.FirstDay && item.AsOfDate < x.NextMonth);
        // A project is the user's only when the user is the PM on its last snapshot of the month; the earlier PM gets nothing.
        var rows = await inMonth
            .Where(item => inMonth.Any(own => own.OperationalProjectId == item.OperationalProjectId &&
                own.ProjectManagerUserId == x.UserId))
            .Select(item => new DelaySnapshot(item.Id, item.OperationalProjectId, item.AsOfDate,
                item.OperationalProject.Code, item.OperationalProject.Name, item.PlanPercent, item.ActualPercent,
                item.ProjectManagerUserId)
            {
                ScheduleSnapshot = new KpiScheduleSnapshot(item.OperationalProjectId, item.RevisionId, item.Revision.Version,
                    item.AsOfDate, item.PlanPercent, item.ActualPercent, item.DelayPercent),
            })
            .ToListAsync(x.Ct);
        return LatestDelayPerProject(nameof(ProjectScheduleProgressSnapshot), rows, x.UserId);
    }

    private sealed record DelaySnapshot(int Id, int ProjectId, DateOnly AsOfDate, string Code, string Name,
        decimal PlanPercent, decimal ActualPercent, int? ManagerUserId)
    {
        public KpiScheduleSnapshot? ScheduleSnapshot { get; init; }
    }

    private static KpiSource LatestDelayPerProject(string sourceType, List<DelaySnapshot> rows, int? manager = null) =>
        new(rows.GroupBy(item => item.ProjectId)
            .Select(group => group.OrderBy(item => item.AsOfDate).ThenBy(item => item.Id).Last())
            .Where(item => manager is null || item.ManagerUserId == manager)
            .Select(item => new KpiRecord(sourceType, item.Id, item.Code, item.Name,
                Math.Max(item.PlanPercent - item.ActualPercent, 0m))
            {
                ScheduleSnapshot = item.ScheduleSnapshot,
            }).ToList());

    private static Task<KpiSource> ProjectPunchDaysAsync(KpiMetricContext x) => PunchDaysAsync(x, x.Db.PunchItems
        .Where(item => item.OperationalProject.ProjectManagerUserId == x.UserId));

    private static Task<KpiSource> AssignedPunchDaysAsync(KpiMetricContext x) =>
        PunchDaysAsync(x, x.Db.PunchItems.Where(item => item.AssigneeUserId == x.UserId));

    // Only verified punches count, archived or not: archiving must not improve a score (005 FR-079).
    private static async Task<KpiSource> PunchDaysAsync(KpiMetricContext x, IQueryable<PunchItem> punches)
    {
        var rows = await punches.AsNoTracking()
            .Where(item => item.Status == PunchStatus.Verified && item.VerifiedAt >= x.From && item.VerifiedAt < x.To)
            .Select(item => new { item.Id, item.PunchCode, item.Title, item.CreatedAt, item.VerifiedAt })
            .ToListAsync(x.Ct);
        return new(rows.Select(item => new KpiRecord(nameof(PunchItem), item.Id, item.PunchCode, item.Title,
            Days(item.CreatedAt, item.VerifiedAt!.Value))).ToList());
    }

    private static async Task<KpiSource> SiteTasksOnTimeAsync(KpiMetricContext x)
    {
        var rows = await x.Db.ConstructionTasks.AsNoTracking()
            .Where(item => item.ArchivedAt == null && item.OwnerUserId == x.UserId && item.Status != ConstructionTaskStatus.Cancelled &&
                item.PlannedEnd >= x.FirstDay && item.PlannedEnd < x.NextMonth)
            .Select(item => new KpiDeadline(item.Id, item.TaskCode, item.Name, item.PlannedEnd, item.ActualEnd))
            .ToListAsync(x.Ct);
        return x.OnTime(nameof(ConstructionTask), rows);
    }

    /// <summary>
    /// For each material the person issued in the month: the quantity the project has used since it
    /// started beyond the approved BOQ quantity.
    /// </summary>
    private static async Task<KpiSource> MaterialWasteAsync(KpiMetricContext x)
    {
        var posted = x.Db.WarehouseIssueLines.AsNoTracking().Where(line => line.WarehouseIssue.PostedAt < x.To &&
            (line.WarehouseIssue.Status == WarehouseLedgerStatus.Posted || line.WarehouseIssue.Status == WarehouseLedgerStatus.Reversed));
        var issued = await posted.Where(line => line.WarehouseIssue.ResponsibleSiteUserId == x.UserId && line.WarehouseIssue.PostedAt >= x.From)
            .Select(line => new { line.WarehouseIssue.OperationalProjectId, line.ProjectBoqLine.ItemCode })
            .Distinct().ToListAsync(x.Ct);
        var records = new List<KpiRecord>();
        string? error = null;
        foreach (var project in issued.GroupBy(item => item.OperationalProjectId))
        {
            var codes = project.Select(item => item.ItemCode).ToList();
            var finalRevisionId = await x.Db.OperationalProjects.AsNoTracking()
                .Where(item => item.Id == project.Key && item.CompletedAt < x.To)
                .Select(item => item.FinalProjectBoqRevisionId).SingleOrDefaultAsync(x.Ct);
            var revisionId = finalRevisionId ?? await x.Db.ProjectBoqRevisions.AsNoTracking()
                .Where(item => item.OperationalProjectId == project.Key && item.Status == ProjectBoqRevisionStatus.Approved && item.ApprovedAt < x.To)
                .OrderByDescending(item => item.ApprovedAt).ThenByDescending(item => item.RevisionNumber)
                .Select(item => (int?)item.Id).FirstOrDefaultAsync(x.Ct);
            var norms = await x.Db.ProjectBoqLines.AsNoTracking()
                .Where(item => item.ProjectBoqRevisionId == revisionId && codes.Contains(item.ItemCode))
                .Select(item => new { item.Id, item.ItemCode, item.Description, item.ApprovedQuantity }).ToListAsync(x.Ct);
            var used = await posted.Where(line => line.WarehouseIssue.OperationalProjectId == project.Key && codes.Contains(line.ProjectBoqLine.ItemCode))
                .Select(line => new
                {
                    line.ProjectBoqLine.ItemCode,
                    Quantity = line.WarehouseIssue.ReversalOfIssueId.HasValue ? -line.IssuedQuantity : line.IssuedQuantity,
                }).ToListAsync(x.Ct);
            foreach (var group in used.GroupBy(item => item.ItemCode, StringComparer.OrdinalIgnoreCase))
            {
                var quantity = Math.Max(group.Sum(item => item.Quantity), 0m);
                var norm = norms.FirstOrDefault(item => string.Equals(item.ItemCode, group.Key, StringComparison.OrdinalIgnoreCase));
                if (norm is null || norm.ApprovedQuantity <= 0)
                {
                    if (quantity > 0) error = KpiCalculator.Reasons.BoqAllowanceMissing;
                    continue;
                }
                records.Add(new KpiRecord(nameof(ProjectBoqLine), norm.Id, norm.ItemCode, norm.Description,
                    Math.Max(quantity - norm.ApprovedQuantity, 0m), norm.ApprovedQuantity));
            }
        }
        return new(records, ErrorCode: error);
    }

    /// <summary>Violations due for remediation in the month: the share closed on time.</summary>
    // Archived violations still count, so archiving cannot hide one (005-construction FR-079).
    private static async Task<KpiSource> HseClosedOnTimeAsync(KpiMetricContext x)
    {
        var rows = await x.Db.HseViolations.AsNoTracking()
            .Where(item => item.ResponsibleSiteUserId == x.UserId && item.ConfirmedAt != null && item.Status != HseViolationStatus.Cancelled &&
                item.RemediationDeadline >= x.From && item.RemediationDeadline < x.To)
            .Select(item => new { item.Id, item.Code, item.Category, item.RemediationDeadline, item.ClosedAt })
            .ToListAsync(x.Ct);
        return x.OnTime(nameof(HseViolation), rows.Select(item => new KpiDeadline(
            item.Id, item.Code, item.Category, x.Local(item.RemediationDeadline!.Value), x.Local(item.ClosedAt))));
    }

    private static async Task<KpiSource> HseViolationsAsync(KpiMetricContext x) => new(
        await x.Db.HseViolations.AsNoTracking()
            .Where(item => item.ResponsibleSiteUserId == x.UserId && item.ConfirmedAt >= x.From && item.ConfirmedAt < x.To &&
                // Reporting an incident must never count against the person who reported it.
                item.RecordType == HseRecordType.Violation &&
                (item.Status == HseViolationStatus.Confirmed || item.Status == HseViolationStatus.Remediated || item.Status == HseViolationStatus.Closed))
            .Select(item => new KpiRecord(nameof(HseViolation), item.Id, item.Code, item.Category, 1m, 1m))
            .ToListAsync(x.Ct),
        HadWork: await x.Db.ConstructionTasks.AnyAsync(item => item.ArchivedAt == null && item.OwnerUserId == x.UserId && item.ActualStart < x.NextMonth &&
            (item.ActualEnd == null || item.ActualEnd >= x.FirstDay), x.Ct));

    private static async Task<KpiSource> FirstAcceptanceAsync(KpiMetricContext x) => new(await x.Db.AcceptanceRecords.AsNoTracking()
        .Where(item => item.CreatedByUserId == x.UserId && item.Status == AcceptanceStatus.Approved && item.ArchivedAt == null &&
            item.ApprovedAt >= x.From && item.ApprovedAt < x.To)
        .Select(item => new KpiRecord(nameof(AcceptanceRecord), item.Id, item.AcceptanceCode, item.Title, item.RevisionCount == 0 ? 1m : 0m, 1m))
        .ToListAsync(x.Ct));

    /// <summary>Quality dossiers are due when their WBS item ends in the published schedule.</summary>
    private static async Task<KpiSource> QualityDossiersOnTimeAsync(KpiMetricContext x)
    {
        var rows = await x.Db.QaQcDossiers.AsNoTracking()
            .Where(item => item.ArchivedAt == null && item.CreatedByUserId == x.UserId && item.ProjectScheduleNodeId != null)
            .Select(item => new
            {
                item.Id,
                item.Code,
                item.Title,
                item.SubmittedAt,
                Due = x.Db.ProjectScheduleItems
                    .Where(line => line.NodeId == item.ProjectScheduleNodeId && line.Revision.Status == ProjectScheduleRevisionStatus.Published)
                    .OrderByDescending(line => line.Revision.Version).Select(line => (DateOnly?)line.PlannedEnd).FirstOrDefault(),
            })
            .Where(item => item.Due >= x.FirstDay && item.Due < x.NextMonth)
            .ToListAsync(x.Ct);
        return x.OnTime(nameof(QaQcDossier), rows.Select(item => new KpiDeadline(
            item.Id, item.Code, item.Title, item.Due!.Value, x.Local(item.SubmittedAt))));
    }

    /// <summary>Quantity claims to the owner are due on the date of their contract payment milestone.</summary>
    private static async Task<KpiSource> OwnerQsOnTimeAsync(KpiMetricContext x)
    {
        var rows = await (
            from batch in x.Db.ConstructionQsBatches.AsNoTracking()
            join milestone in x.Db.ContractPaymentMilestones.AsNoTracking() on batch.ContractPaymentMilestoneId equals milestone.Id
            where batch.ArchivedAt == null && batch.CreatedByUserId == x.UserId && batch.Direction == ConstructionQsDirection.Upstream &&
                batch.AdjustmentKind == ConstructionQsAdjustmentKind.Original &&
                milestone.DueDate >= x.FromDate && milestone.DueDate < x.ToDate
            select new
            {
                batch.Id,
                batch.Code,
                batch.Description,
                milestone.DueDate,
                batch.SubmittedAt,
                batch.ApprovalHistoryJson,
                batch.ApprovalStepsJson,
                batch.Status
            }).ToListAsync(x.Ct);
        return x.OnTime(nameof(ConstructionQsBatch), rows.Select(item =>
        {
            var dispatch = ResourceApprovalChain.History(item.ApprovalHistoryJson)
                .FirstOrDefault(step => step.State == "QsOwnerDispatchRecorded")?.At;
            // Approved before dispatch was recorded: a later recording is not the date it was sent.
            if (item.ApprovalStepsJson is null && item.Status == ConstructionReviewStatus.CmApproved)
                dispatch = item.SubmittedAt;
            return new KpiDeadline(item.Id, item.Code, item.Description,
                DateOnly.FromDateTime(item.DueDate!.Value), x.Local(dispatch));
        }));
    }

    private static async Task<KpiSource> SubcontractorQsDaysAsync(KpiMetricContext x)
    {
        var rows = await x.Db.ConstructionQsBatches.AsNoTracking()
            .Where(item => item.ArchivedAt == null && item.CreatedByUserId == x.UserId && item.Direction == ConstructionQsDirection.Downstream &&
                item.AdjustmentKind == ConstructionQsAdjustmentKind.Original && item.SubmittedAt != null &&
                item.CmReviewedAt < x.To)
            .Select(item => new { item.Id, item.Code, item.Description, item.SubmittedAt, item.CmReviewedAt, item.ApprovalStepsJson, item.ApprovalHistoryJson })
            .ToListAsync(x.Ct);
        // The batch is approved when the PM approves it; batches from the old flow ended at the CM check.
        return new((from item in rows
                    let approvedAt = item.ApprovalStepsJson is null
                        ? item.CmReviewedAt
                        : ResourceApprovalChain.History(item.ApprovalHistoryJson).LastOrDefault(step => step.State == "QsPmApproved")?.At
                    where approvedAt >= x.From && approvedAt < x.To
                    select new KpiRecord(nameof(ConstructionQsBatch), item.Id, item.Code, item.Description,
                        Days(item.SubmittedAt!.Value, approvedAt.Value))).ToList());
    }

    private static async Task<KpiSource> ProcurementSavingsAsync(KpiMetricContext x)
    {
        var records = await x.Db.ContractLines.AsNoTracking()
            .Where(item => item.ProcurementOwnerUserId == x.UserId && item.Contract.Direction == ContractDirection.Downstream &&
                item.Contract.SignedDate >= x.FromDate && item.Contract.SignedDate < x.ToDate &&
                item.Contract.Status != ContractStatus.Draft && item.Contract.Status != ContractStatus.Cancelled)
            .Select(item => new KpiRecord(nameof(ContractLine), item.Id, item.Contract.ContractNumber, item.ProjectBoqLine.Description,
                (item.ProjectBoqLine.BudgetUnitPrice - item.NegotiatedUnitPrice) * item.Quantity,
                item.ProjectBoqLine.BudgetUnitPrice * item.Quantity))
            .ToListAsync(x.Ct);
        return new(records, ErrorCode: records.Count > 0 && records.Sum(item => item.Basis) <= 0 ? KpiCalculator.Reasons.BoqBudgetZero : null);
    }

    private static async Task<KpiSource> ProcurementDeliveryAsync(KpiMetricContext x)
    {
        var rows = await x.Db.MaterialRequests.AsNoTracking()
            .Where(item => item.AssignedProcurementUserId == x.UserId && item.Status == MaterialRequestStatus.Fulfilled &&
                item.FulfilledAt >= x.From && item.FulfilledAt < x.To)
            .Select(item => new { item.Id, item.Code, item.OperationalProject.Name, item.ApprovedAt, item.FulfilledAt })
            .ToListAsync(x.Ct);
        return new(rows.Select(item => new KpiRecord(nameof(MaterialRequest), item.Id, item.Code, item.Name,
            Hours(item.ApprovedAt ?? item.FulfilledAt!.Value, item.FulfilledAt!.Value))
        {
            ErrorCode = item.ApprovedAt is null || item.FulfilledAt < item.ApprovedAt ? KpiCalculator.Reasons.InvalidTimestamps : null,
        }).ToList());
    }

    private static async Task<KpiSource> VendorRatingAsync(KpiMetricContext x) => new(await x.Db.VendorRatings.AsNoTracking()
        .Where(item => item.ProcurementOwnerUserId == x.UserId && item.ApprovedAt >= x.From && item.ApprovedAt < x.To &&
            (item.Status == VendorRatingStatus.Approved || item.Status == VendorRatingStatus.Superseded))
        .Select(item => new KpiRecord(nameof(VendorRating), item.Id, item.Vendor.VendorCode, item.Vendor.CompanyName, item.OverallScore, 1m))
        .ToListAsync(x.Ct));

    private static async Task<KpiSource> PermitsOnTimeAsync(KpiMetricContext x)
    {
        var rows = await x.Db.PermitChecklistItems.AsNoTracking()
            .Where(item => item.OwnerUserId == x.UserId && item.TargetDeadline >= x.FromDate && item.TargetDeadline < x.ToDate)
            .Select(item => new { item.Id, item.PermitTypeCode, item.OperationalProject.Name, item.TargetDeadline, item.IssuedAt })
            .ToListAsync(x.Ct);
        return x.OnTime(nameof(PermitChecklistItem), rows.Select(item => new KpiDeadline(
            item.Id, item.PermitTypeCode, item.Name, DateOnly.FromDateTime(item.TargetDeadline!.Value), KpiMetricContext.Day(item.IssuedAt))));
    }

    /// <summary>Permits issued in the month without ever being returned for more documents or rejected.</summary>
    private static async Task<KpiSource> PermitsFirstSubmissionAsync(KpiMetricContext x) => new(await IssuedPermits(x)
        .Select(item => new KpiRecord(nameof(PermitChecklistItem), item.Id, item.PermitTypeCode, item.OperationalProject.Name,
            item.History.Any(entry => entry.FromStatus != entry.ToStatus && (entry.ToStatus == PermitStatus.NeedMoreDocs || entry.ToStatus == PermitStatus.Rejected)) ? 0m : 1m, 1m)
        {
            ReturnCount = item.History.Count(entry => entry.FromStatus != entry.ToStatus && (entry.ToStatus == PermitStatus.NeedMoreDocs || entry.ToStatus == PermitStatus.Rejected)),
        })
        .ToListAsync(x.Ct));

    /// <summary>Permits issued in the month whose original is stored on Drive.</summary>
    private static async Task<KpiSource> PermitsScannedAsync(KpiMetricContext x) => new(await IssuedPermits(x)
        .Select(item => new KpiRecord(nameof(PermitChecklistItem), item.Id, item.PermitTypeCode, item.OperationalProject.Name,
            x.Db.ProjectDocuments.Any(document => document.SourceEntityType == nameof(PermitChecklistItem) &&
                document.SourceSlot == "issuedPermit" && document.SourceRecordId == item.Id &&
                document.DeletedAt == null && document.DriveFileId != null) ? 1m : 0m, 1m))
        .ToListAsync(x.Ct));

    private static IQueryable<PermitChecklistItem> IssuedPermits(KpiMetricContext x) => x.Db.PermitChecklistItems.AsNoTracking()
        .Where(item => item.OwnerUserId == x.UserId && item.IssuedAt >= x.FromDate && item.IssuedAt < x.ToDate);

    private static async Task<KpiSource> ReceivablesOnTimeAsync(KpiMetricContext x)
    {
        var rows = await x.Db.ContractPaymentMilestones.AsNoTracking()
            .Where(item => item.Contract.Direction == ContractDirection.Upstream && item.Contract.Status != ContractStatus.Cancelled &&
                item.ResponsibleAccountantUserId == x.UserId && item.DueDate >= x.FromDate && item.DueDate < x.ToDate)
            .Select(item => new { item.Id, item.Contract.ContractNumber, item.Name, item.DueDate, item.ActualPaymentDate, item.Status })
            .ToListAsync(x.Ct);
        return x.OnTime(nameof(ContractPaymentMilestone), rows.Select(item => new KpiDeadline(
            item.Id, item.ContractNumber, item.Name, DateOnly.FromDateTime(item.DueDate!.Value),
            item.Status == PaymentMilestoneStatus.Paid ? KpiMetricContext.Day(item.ActualPaymentDate) : null)));
    }

    /// <summary>
    /// Weekly payment run: a request checked before the cut-off is paid on the pay day after it. The
    /// cut-off and pay day are KPI settings (PRD v2: by Friday afternoon, paid on Tuesday).
    /// </summary>
    private static async Task<KpiSource> PaymentsInRunAsync(KpiMetricContext x)
    {
        var earliest = x.From.AddDays(-14);
        var rows = await x.Db.PaymentRequests.AsNoTracking()
            .Where(item => item.AssignedAccountantUserId == x.UserId && item.Status != PaymentRequestStatus.Rejected &&
                item.Status != PaymentRequestStatus.Cancelled && item.ValidatedAt >= earliest && item.ValidatedAt < x.To)
            .Select(item => new { item.Id, item.Code, item.Vendor.CompanyName, item.ValidatedAt, item.PaidAt })
            .ToListAsync(x.Ct);
        return x.OnTime(nameof(PaymentRequest), rows
            .Select(item => new KpiDeadline(item.Id, item.Code, item.CompanyName,
                PayDay(x.LocalTime(item.ValidatedAt!.Value), x.Settings), x.Local(item.PaidAt)))
            .Where(item => item.Due >= x.FirstDay && item.Due < x.NextMonth));
    }

    /// <summary>The pay day of the run that takes a request checked at this local time.</summary>
    private static DateOnly PayDay(DateTime checkedAt, KpiSettings settings)
    {
        var schedule = PaymentRunSchedule.From(settings);
        return schedule.PayDateFor(schedule.CutoffFor(checkedAt));
    }

    private static async Task<KpiSource> PaymentHoursAsync(KpiMetricContext x)
    {
        var rows = await x.Db.PaymentRequests.AsNoTracking()
            .Where(item => item.AssignedAccountantUserId == x.UserId && (item.Status == PaymentRequestStatus.Paid || item.Status == PaymentRequestStatus.Reversed) &&
                item.PaidAt >= x.From && item.PaidAt < x.To)
            .Select(item => new { item.Id, item.Code, item.Vendor.CompanyName, item.ValidatedAt, item.PaidAt })
            .ToListAsync(x.Ct);
        return new(rows.Select(item => new KpiRecord(nameof(PaymentRequest), item.Id, item.Code, item.CompanyName,
            Hours(item.ValidatedAt ?? item.PaidAt!.Value, item.PaidAt!.Value))
        {
            ErrorCode = item.ValidatedAt is null || item.PaidAt < item.ValidatedAt ? KpiCalculator.Reasons.InvalidTimestamps : null,
        }).ToList());
    }

    private static async Task<KpiSource> AccountingCorrectionsAsync(KpiMetricContext x) => new(
        await x.Db.AccountingCorrections.AsNoTracking()
            .Where(item => item.ResponsibleAccountantUserId == x.UserId && item.ReversalOfCorrectionId == null &&
                item.AccountingPeriod.Status == AccountingPeriodStatus.Closed &&
                (item.Status == AccountingCorrectionStatus.Approved || item.Status == AccountingCorrectionStatus.Reversed) &&
                item.ApprovedAt >= x.From && item.ApprovedAt < x.To)
            .Select(item => new KpiRecord(nameof(AccountingCorrection), item.Id, item.Code, item.OperationalProject.Name, 1m, 1m))
            .ToListAsync(x.Ct),
        HadWork: await x.Db.PaymentRequests.AnyAsync(item => item.AssignedAccountantUserId == x.UserId &&
                (item.ValidatedAt >= x.From && item.ValidatedAt < x.To || item.PaidAt >= x.From && item.PaidAt < x.To), x.Ct) ||
            await x.Db.ContractPaymentMilestones.AnyAsync(item => item.ResponsibleAccountantUserId == x.UserId &&
                item.ActualPaymentDate >= x.FromDate && item.ActualPaymentDate < x.ToDate, x.Ct));

    /// <summary>The job of this month is to lock everyone's previous month by the configured day.</summary>
    private static async Task<KpiSource> KpiLocksOnTimeAsync(KpiMetricContext x)
    {
        var previous = x.FirstDay.AddMonths(-1);
        var due = x.FirstDay.AddDays(x.Settings.LockDayOfMonth - 1);
        var rows = await x.Db.KpiPeriods.AsNoTracking()
            .Where(item => item.Year == previous.Year && item.Month == previous.Month)
            .Select(item => new { item.Id, Name = item.User.FullName ?? item.User.Email, item.LockedAt })
            .ToListAsync(x.Ct);
        return x.OnTime(nameof(KpiPeriod), rows.Select(item => new KpiDeadline(
            item.Id, $"{previous:yyyy-MM}", item.Name, due, x.Local(item.LockedAt))));
    }

    private static async Task<KpiSource> VerifiedWorkTasksAsync(KpiMetricContext x)
    {
        var tasks = x.Db.DepartmentWorkTasks.AsNoTracking()
            .Where(item => item.AssigneeUserId == x.UserId && item.KpiDefinitionId == x.DefinitionId &&
                item.WorkPackage.Kind != WorkPackageKind.Internal);
        return new(await tasks.Where(item => item.Status == WorkTaskStatus.Verified && item.VerifiedAt >= x.From && item.VerifiedAt < x.To)
                .Select(item => new KpiRecord(EntityTypes.DepartmentWorkTask, item.Id, item.WbsCode, item.Title, 1m, 1m))
                .ToListAsync(x.Ct),
            HadWork: await tasks.AnyAsync(item => item.Status != WorkTaskStatus.Cancelled && item.Status != WorkTaskStatus.Disabled &&
                item.PlannedEnd >= x.FromDate && item.PlannedEnd < x.ToDate, x.Ct));
    }

    private static decimal Hours(DateTime from, DateTime to) => Math.Round((decimal)(to - from).TotalHours, 4);

    private static decimal Days(DateTime from, DateTime to) => Math.Round((decimal)(to - from).TotalDays, 4);
}
