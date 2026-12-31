using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

internal sealed class CustomerArchivePolicy(
    AppDbContext db, IPermissionService permissions, IDepartmentWorkPackageService workPackages, QuoteSendGate sendGate)
    : OwnedArchivePolicy<Customer>(db)
{
    internal const string ParentCode = "CUSTOMER_ARCHIVE_PARENT";
    internal const string BlockedCode = "CUSTOMER_ARCHIVE_BLOCKED";
    internal const string RelatedPurgeCode = "CUSTOMER_ARCHIVE_RELATED_PURGE";

    protected override string ViewAllPermission => "crm.customers.view.all";
    protected override int? OwnerOf(Customer row) => row.OwnerUserId;
    public override IQueryable<Customer> Rows() => ArchivedRecordGuard.Locked<Customer>(Db);

    public override async Task EnsureMovableAsync(Customer row, CancellationToken ct)
    {
        if (await IsPurgeBlockingAsync(Db, row.Id, ct))
            throw new RecordArchiveException("Khách hàng đang có tác vụ xóa vĩnh viễn.",
                SalesRecordArchiveService.PurgeInProgressCode, StatusCodes.Status409Conflict);
    }

    public override Task EnsureRestorableAsync(Customer row, CancellationToken ct) => Task.CompletedTask;

    internal static Task<bool> IsPurgeBlockingAsync(AppDbContext db, int id, CancellationToken ct)
    {
        var key = id.ToString(CultureInfo.InvariantCulture);
        return BlockingPurges(db).AnyAsync(x => x.ResourceType == EntityTypes.Customer && x.ResourceId == key, ct);
    }

    private static IQueryable<HardDeleteOperation> BlockingPurges(AppDbContext db) =>
        db.HardDeleteOperations.Where(x =>
            x.Status != HardDeleteOperationStatus.Completed && x.Status != HardDeleteOperationStatus.Cancelled
            && (x.Status == HardDeleteOperationStatus.Preparing || x.Status == HardDeleteOperationStatus.Ready
                || x.Status == HardDeleteOperationStatus.Processing
                || x.Status == HardDeleteOperationStatus.Failed && x.NextAttemptAt != null
                || x.HasIrreversibleStep
                || x.Items.Any(item => item.Kind == HardDeleteItemKind.LocalFile
                    && item.Status == HardDeleteItemStatus.Quarantined)));

    internal static Task EnsureCustomerActiveAsync(AppDbContext db, int customerId, CancellationToken ct) =>
        EnsureCustomersActiveAsync(db, [customerId], ct);

    internal static async Task EnsureOpportunityCustomerActiveAsync(AppDbContext db, int opportunityId, CancellationToken ct)
    {
        var customerId = await db.Opportunities.Where(x => x.Id == opportunityId)
            .Select(x => x.CustomerId).SingleOrDefaultAsync(ct);
        await EnsureCustomerActiveAsync(db, customerId, ct);
    }

    internal static async Task EnsureProjectCustomerActiveAsync(AppDbContext db, int projectId, CancellationToken ct)
    {
        var customerId = await db.OperationalProjects.Where(x => x.Id == projectId)
            .Select(x => x.CustomerId).SingleOrDefaultAsync(ct);
        await EnsureCustomerActiveAsync(db, customerId, ct);
    }

    internal static async Task EnsureCustomersActiveAsync(AppDbContext db, int[] customerIds, CancellationToken ct) =>
        EnsureCustomerActive(await ArchivedRecordGuard.Locked<Customer>(db)
            .AnyAsync(x => customerIds.Contains(x.Id) && x.ArchivedAt != null, ct));

    internal static void EnsureCustomerActive(bool archived)
    {
        if (archived)
            throw new RecordArchiveException("Khôi phục khách hàng đã lưu trữ trước.",
                ParentCode, StatusCodes.Status409Conflict);
    }

    public override async Task EnsureArchivableAsync(Customer row, int userId, CancellationToken ct)
    {
        if (sendGate.IsSendingFor(row.Id))
            throw new RecordArchiveException("Báo giá đang được gửi cho khách hàng. Đợi gửi xong rồi lưu trữ lại.",
                SalesRecordArchiveService.SendingCode, StatusCodes.Status409Conflict);

        var opportunities = Db.Opportunities.Where(x => x.CustomerId == row.Id);
        var tenders = Db.Tenders.Where(x => x.CustomerId == row.Id);
        var quotes = Db.Quotes.Where(x => x.CustomerId == row.Id);
        var projects = Db.OperationalProjects.Where(x => x.CustomerId == row.Id);
        var contracts = Db.Contracts.Where(x => x.CustomerId == row.Id || opportunities.Any(o => o.Id == x.OpportunityId));
        var designProjects = Db.DesignProjects.Where(x => x.CustomerId == row.Id);

        if (await BlockingPurges(Db).AnyAsync(operation =>
                operation.ResourceType == EntityTypes.Contract && contracts.Any(x => x.Id.ToString() == operation.ResourceId)
                || operation.ResourceType == EntityTypes.Opportunity && opportunities.Any(x => x.Id.ToString() == operation.ResourceId)
                || operation.ResourceType == EntityTypes.Quote && quotes.Any(x => x.Id.ToString() == operation.ResourceId)
                || operation.ResourceType == EntityTypes.Tender && Db.Tenders.Any(x => x.Id.ToString() == operation.ResourceId
                    && (x.CustomerId == row.Id || opportunities.Any(o => o.Id == x.WonOpportunityId)))
                || operation.ResourceType == EntityTypes.Lead && Db.Leads.Any(x => x.Id.ToString() == operation.ResourceId
                    && (x.ConvertedCustomerId == row.Id || opportunities.Any(o => o.Id == x.ConvertedOpportunityId)))
                || operation.ResourceType == EntityTypes.Survey && Db.Surveys.Any(x => x.Id.ToString() == operation.ResourceId
                    && (projects.Any(p => p.Id == x.OperationalProjectId) || opportunities.Any(o => o.Id == x.LinkedOpportunityId)))
                || operation.ResourceType == EntityTypes.DesignProject && designProjects.Any(x => x.Id.ToString() == operation.ResourceId)
                || operation.ResourceType == EntityTypes.OperationalProject && projects.Any(x => x.Id.ToString() == operation.ResourceId), ct))
            throw new RecordArchiveException("Hồ sơ liên quan đang được xóa vĩnh viễn. Đợi tác vụ xóa xong rồi thử lại.",
                RelatedPurgeCode, StatusCodes.Status409Conflict);

        var openOpportunities = await opportunities.CountAsync(x => x.ArchivedAt == null
            && x.Stage != OpportunityStage.Won && x.Stage != OpportunityStage.Lost, ct);
        var openTenders = await tenders.CountAsync(x => x.ArchivedAt == null
            && (x.Status == TenderStatus.Preparing || x.Status == TenderStatus.Submitted || x.StageApproverUserId != null), ct);
        var today = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(Db, ct));
        var validStandaloneQuotes = quotes.Where(x => x.OpportunityId == null && x.Status == QuoteStatus.Approved
            && x.ValidUntil >= today);
        var openQuotes = await quotes.CountAsync(x => x.ArchivedAt == null
            && (x.Status == QuoteStatus.PendingApproval
                || (x.Status == QuoteStatus.Draft || x.Status == QuoteStatus.Approved || x.Status == QuoteStatus.SentToCustomer)
                    && opportunities.Any(o => o.WonQuoteId == x.Id)
                || validStandaloneQuotes.Any(standalone => standalone.Id == x.Id)), ct);
        var hasValidStandaloneQuotes = openQuotes > 0 &&
            await validStandaloneQuotes.AnyAsync(x => x.ArchivedAt == null, ct);
        var openContracts = await Db.Contracts.CountAsync(x => x.CustomerId == row.Id
            && x.Status != ContractStatus.Cancelled && x.Status != ContractStatus.Liquidated, ct);
        var openDesignProjects = await designProjects.CountAsync(x => x.Status != DesignProjectStatus.Completed
            && x.Status != DesignProjectStatus.Cancelled, ct);
        var openProjects = await projects.CountAsync(x => x.Status != OperationalProjectStatus.Completed
            && x.Status != OperationalProjectStatus.Cancelled, ct);
        var complaints = await Db.ProjectComplaints.CountAsync(x => x.Status != ComplaintStatus.Closed
            && projects.Any(p => p.Id == x.OperationalProjectId), ct);
        var packages = await Db.DepartmentWorkPackages
            .Where(x => (x.Status == WorkPackageStatus.Planned || x.Status == WorkPackageStatus.Active)
                && (opportunities.Any(o => o.Id == x.SourceOpportunityId) || quotes.Any(q => q.Id == x.SourceQuoteId)
                    || tenders.Any(t => t.Id == x.SourceTenderId)))
            .OrderBy(x => x.Id).Select(x => new { x.Id, x.Code }).ToListAsync(ct);
        var packageIds = packages.Count > 0 && await permissions.HasAsync(userId, "work.packages.view", ct)
            ? await workPackages.VisiblePackageIdsAsync(packages.Select(x => x.Id).ToArray(), userId, ct)
            : [];
        var warranty = await WarrantyEndAsync(projects, ct);
        if (openOpportunities + openTenders + openQuotes + openContracts + openDesignProjects + openProjects
            + complaints + packages.Count == 0 && warranty is null) return;

        throw new RecordArchiveException("Khách hàng còn việc đang mở hoặc còn hạn bảo hành.", BlockedCode,
            StatusCodes.Status409Conflict, new
            {
                opportunities = openOpportunities,
                tenders = openTenders,
                quotes = openQuotes,
                hasValidStandaloneQuotes,
                contracts = openContracts,
                designProjects = openDesignProjects,
                projects = openProjects,
                complaints,
                workPackagesHidden = packages.Count - packageIds.Count,
                workPackageCodes = string.Join(", ", packages.Where(x => packageIds.Contains(x.Id)).Select(x => x.Code)),
                warrantyEndsOn = warranty?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            });
    }

    private async Task<DateOnly?> WarrantyEndAsync(IQueryable<OperationalProject> projects, CancellationToken ct)
    {
        var facts = await projects.Select(p => new
        {
            p.Id,
            p.Status,
            Gate = Db.ProjectClosureGates.Where(x => x.OperationalProjectId == p.Id
                    && x.Gate == ProjectClosureGateKind.HandoverSettlement && x.Status == ProjectClosureGateStatus.Approved)
                .OrderByDescending(x => x.DecidedAt).ThenByDescending(x => x.Id)
                .Select(x => new { x.WarrantyEndsOn }).FirstOrDefault(),
        }).ToListAsync(ct);
        var legacyIds = facts.Where(p => p.Gate is null && p.Status == OperationalProjectStatus.Completed)
            .Select(p => p.Id).ToArray();
        var ends = facts.Select(p => p.Gate?.WarrantyEndsOn).ToList();
        if (legacyIds.Length > 0)
        {
            var contractFacts = await Db.Contracts.Where(x => x.OperationalProjectId.HasValue
                    && legacyIds.Contains(x.OperationalProjectId.Value)
                    && x.Direction == ContractDirection.Upstream && ContractTypes.WithConstructionScope.Contains(x.Type)
                    && x.Status != ContractStatus.Cancelled && x.WarrantyMonths.HasValue)
                .Select(x => new
                {
                    x.WarrantyMonths,
                    x.SettledDate,
                    x.LiquidatedDate,
                    Handover = Db.HandoverRecords.Where(h => h.OperationalProjectId == x.OperationalProjectId
                        && h.ArchivedAt == null).Max(h => h.ActualHandoverDate),
                }).ToListAsync(ct);
            foreach (var contract in contractFacts)
            {
                var settlement = contract.SettledDate is DateTime settled ? DateOnly.FromDateTime(settled) : (DateOnly?)null;
                var start = contract.Handover > settlement ? contract.Handover : settlement ?? contract.Handover;
                if (start is null && contract.LiquidatedDate is DateTime liquidated)
                    start = DateOnly.FromDateTime(liquidated);
                ends.Add(start?.AddMonths(contract.WarrantyMonths!.Value));
            }
        }
        var end = ends.Max();
        return end >= await DisplaySettings.TodayAsync(Db, ct) ? end : null;
    }
}
