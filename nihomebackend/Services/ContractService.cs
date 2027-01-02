using System.Data;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services;

/// <summary>
/// Config-lite CRUD for CRM Contract records (NIH-102 scope). Payment
/// milestones and variation orders belong to follow-up stories.
///
/// Sales users see only rows they own; roles with
/// <c>crm.contracts.view.all</c> (or an endpoint-authorized Upstream scope)
/// can read across owners.
/// </summary>
public class ContractService(
    AppDbContext db,
    ILogger<ContractService> logger,
    IProjectDocumentStagingService projectDocuments,
    IOpportunityClosureInvariantService closureInvariant,
    IWebHostEnvironment? env = null, IPermissionService? permissions = null,
    IProjectAccessService? projectAccess = null,
    IRequestLanguage? requestLanguage = null,
    INotificationService? notifications = null, IAuditLogger? audit = null) : IContractService
{
    private const int MaxPageSize = 100;
    private const string SignedScanRequiredCode = "CONTRACT_SIGNED_SCAN_REQUIRED";
    /// <summary>Technical ceiling of a decimal(18,2) money column, not a business limit.</summary>
    private const decimal MaxMoneyValue = 9_999_999_999_999_999.99m;
    private readonly string _contentRoot = env?.ContentRootPath ?? Directory.GetCurrentDirectory();

    public async Task<ContractListResponse> ListAsync(
        int callerUserId,
        bool canSeeAll,
        ContractStatus? status = null,
        ContractDirection? direction = null,
        ContractType? type = null,
        int? vendorId = null,
        int? ownerUserId = null,
        int? customerId = null,
        int? operationalProjectId = null,
        string? search = null,
        DateTime? signedFrom = null,
        DateTime? signedTo = null,
        DateTime? endFrom = null,
        DateTime? endTo = null,
        decimal? valueMin = null,
        decimal? valueMax = null,
        int page = 1,
        int pageSize = 20,
        string? sortBy = null,
        string? sortDirection = null,
        bool includeAll = false,
        CancellationToken ct = default,
        bool overdueOnly = false,
        ContractPhase? phase = null)
    {
        if (page < 1) page = 1;
        if (!includeAll)
        {
            if (pageSize < 1) pageSize = 1;
            if (pageSize > MaxPageSize) pageSize = MaxPageSize;
        }

        var (displayCurrency, usdVndRate) = await SystemCurrency.ResolveDisplayAsync(db, ct);
        var rate = usdVndRate > 0 ? usdVndRate : SiteSettings.DefaultUsdVndRate;
        var query = db.Contracts.AsNoTracking().AsQueryable();

        if (!canSeeAll)
        {
            query = query.Where(c => c.OwnerUserId == callerUserId);
        }
        else if (ownerUserId.HasValue)
        {
            query = query.Where(c => c.OwnerUserId == ownerUserId.Value);
        }

        if (direction.HasValue) query = query.Where(c => c.Direction == direction.Value);
        if (type.HasValue) query = query.Where(c => c.Type == type.Value);
        if (vendorId.HasValue) query = query.Where(c => c.VendorId == vendorId.Value);
        if (customerId.HasValue) query = query.Where(c => c.CustomerId == customerId.Value);
        if (operationalProjectId.HasValue) query = query.Where(c => c.OperationalProjectId == operationalProjectId.Value);
        if (signedFrom.HasValue) query = query.Where(c => c.SignedDate != null && c.SignedDate >= signedFrom.Value);
        if (signedTo.HasValue)
        {
            // Treat signedTo as end-of-day inclusive. Frontend supplies the
            // caller's chosen day at 00:00 UTC; a naive <= comparison would
            // drop every row signed later that same day.
            var upperBound = signedTo.Value.Date.AddDays(1);
            query = query.Where(c => c.SignedDate != null && c.SignedDate < upperBound);
        }
        if (endFrom.HasValue) query = query.Where(c => c.EndDate != null && c.EndDate >= endFrom.Value);
        if (endTo.HasValue)
        {
            var upperBound = endTo.Value.Date.AddDays(1);
            query = query.Where(c => c.EndDate != null && c.EndDate < upperBound);
        }
        // Filters are entered in the display currency; compare them against the
        // contract's current value brought to the same currency.
        if (valueMin.HasValue)
        {
            var minVnd = MoneyDisplay.Convert(valueMin.Value, displayCurrency, "VND", rate);
            query = query.Where(c => (c.Currency == "USD" ? rate : 1m) * (c.Value + (db.ContractAppendices
                .Where(v => v.ContractId == c.Id && v.Status == ContractAppendixStatus.Approved)
                .Sum(v => (decimal?)v.ValueDelta) ?? 0m)) >= minVnd);
        }
        if (valueMax.HasValue)
        {
            var maxVnd = MoneyDisplay.Convert(valueMax.Value, displayCurrency, "VND", rate);
            query = query.Where(c => (c.Currency == "USD" ? rate : 1m) * (c.Value + (db.ContractAppendices
                .Where(v => v.ContractId == c.Id && v.Status == ContractAppendixStatus.Approved)
                .Sum(v => (decimal?)v.ValueDelta) ?? 0m)) <= maxVnd);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var like = $"%{search.Trim()}%";
            query = query.Where(c =>
                EF.Functions.Like(c.ContractNumber, like) ||
                EF.Functions.Like(c.Customer.Name, like) ||
                (c.Customer.TaxId != null && EF.Functions.Like(c.Customer.TaxId, like)));
        }

        var today = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));
        // Nothing is owed either way on an unsigned, cancelled or liquidated contract; a customer
        // also owes nothing on a design-stage milestone that is not opened yet (FR-019).
        var openMilestones = db.ContractPaymentMilestones.Where(m =>
            m.Status != PaymentMilestoneStatus.Paid && m.DueDate != null &&
            db.Contracts.Any(c => c.Id == m.ContractId &&
                PaymentDemandService.Receivable.Contains(c.Status) &&
                (c.Direction != ContractDirection.Upstream ||
                    m.OpensOnDesignStage == null || m.OpenedAt != null)));
        var overdueMilestones = openMilestones.Where(m => m.DueDate < today);
        // The list tabs show what each tab would hold, so count before applying the chosen one.
        var statusCounts = await query.GroupBy(c => c.Status)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToListAsync(ct);
        var phaseCounts = await WithLifecycle(query).Where(row => row.Phase != null)
            .GroupBy(row => row.Phase)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToListAsync(ct);
        var overdue = await StillOwedAsync(query, overdueMilestones, ct);
        var overdueIds = overdue.Keys.ToList();
        var allOverdueCount = overdueIds.Count;
        if (status.HasValue) query = query.Where(c => c.Status == status.Value);
        if (phase.HasValue)
            query = WithLifecycle(query).Where(row => row.Phase == phase.Value).Select(row => row.Contract);
        if (overdueOnly)
            query = query.Where(c => overdueIds.Contains(c.Id));

        var total = await query.CountAsync(ct);
        var dueSoonUpperBound = today.AddDays(EndingSoonDays + 1);
        // Each contract keeps its own currency; convert every current value to
        // the display currency before summing so the summary is meaningful.
        var valueRows = await query.Select(c => new
        {
            c.Currency,
            c.Value,
            ApprovedDeltas = db.ContractAppendices
                .Where(v => v.ContractId == c.Id && v.Status == ContractAppendixStatus.Approved)
                .Select(v => v.ValueDelta).ToList(),
        }).ToListAsync(ct);
        var totalCurrentValue = valueRows.Sum(row =>
            MoneyDisplay.Convert(row.Value + row.ApprovedDeltas.Sum(), row.Currency, displayCurrency, rate));
        var overdueContractCount = await query.CountAsync(c => overdueIds.Contains(c.Id), ct);
        var dueSoonContractCount = (await StillOwedAsync(query, openMilestones.Where(m =>
            m.DueDate >= today && m.DueDate < dueSoonUpperBound), ct)).Count;

        var descending = !string.Equals(sortDirection, "asc", StringComparison.OrdinalIgnoreCase);
        var orderedQuery = (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "contractnumber" => descending
                ? query.OrderByDescending(c => c.ContractNumber)
                : query.OrderBy(c => c.ContractNumber),
            "enddate" => descending
                ? query.OrderByDescending(c => c.EndDate ?? DateTime.MinValue)
                : query.OrderBy(c => c.EndDate ?? DateTime.MaxValue),
            "value" => descending
                ? query.OrderByDescending(c => (c.Currency == "USD" ? rate : 1m) * (c.Value + (db.ContractAppendices
                    .Where(v => v.ContractId == c.Id && v.Status == ContractAppendixStatus.Approved)
                    .Sum(v => (decimal?)v.ValueDelta) ?? 0m)))
                : query.OrderBy(c => (c.Currency == "USD" ? rate : 1m) * (c.Value + (db.ContractAppendices
                    .Where(v => v.ContractId == c.Id && v.Status == ContractAppendixStatus.Approved)
                    .Sum(v => (decimal?)v.ValueDelta) ?? 0m))),
            "updatedat" => descending
                ? query.OrderByDescending(c => c.UpdatedAt)
                : query.OrderBy(c => c.UpdatedAt),
            _ => descending
                ? query.OrderByDescending(c => c.SignedDate ?? DateTime.MinValue)
                    .ThenByDescending(c => c.CreatedAt)
                : query.OrderBy(c => c.SignedDate ?? DateTime.MaxValue)
                    .ThenBy(c => c.CreatedAt),
        };

        IQueryable<Contract> resultQuery = orderedQuery.ThenByDescending(c => c.Id);
        if (!includeAll)
        {
            resultQuery = resultQuery.Skip((page - 1) * pageSize).Take(pageSize);
        }

        var rows = await (from lifecycle in WithLifecycle(resultQuery)
                          let c = lifecycle.Contract
                          select new
                          {
                              Contract = c,
                              lifecycle.Phase,
                              lifecycle.WarrantyEndsOn,
                              lifecycle.GateSixNotApplicable,
                              CustomerName = c.Customer.Name,
                              CustomerArchived = c.Customer.ArchivedAt != null,
                              VendorCode = c.Vendor != null ? c.Vendor.VendorCode : null,
                              VendorName = c.Vendor != null ? c.Vendor.CompanyName : null,
                              OpportunityTitle = c.Opportunity != null ? c.Opportunity.Name : null,
                              SourceTender = db.Tenders
                                  .Where(tender => c.Opportunity != null &&
                                      tender.Status == TenderStatus.Won &&
                                      tender.WonOpportunityId == c.OpportunityId)
                                  .OrderByDescending(tender => tender.ClosedAt)
                                  .ThenByDescending(tender => tender.Id)
                                  .Select(tender => new { tender.Id, tender.Code, tender.Name, tender.ArchivedAt })
                                  .FirstOrDefault(),
                              QuoteCode = c.Quote != null ? c.Quote.Code : null,
                              OwnerName = c.Owner != null ? c.Owner.FullName : null,
                              OperationalProjectCode = c.OperationalProject != null ? c.OperationalProject.Code : null,
                              OperationalProjectName = c.OperationalProject != null ? c.OperationalProject.Name : null,
                              ApprovedDeltas = db.ContractAppendices
                                  .Where(v => v.ContractId == c.Id && v.Status == ContractAppendixStatus.Approved)
                                  .Select(v => v.ValueDelta).ToList(),
                              HasSignedScan = db.ContractAttachments
                                  .Any(a => a.ContractId == c.Id && a.Kind == ContractAttachmentKind.SignedScan),
                              AttachmentCount = db.ContractAttachments.Count(a => a.ContractId == c.Id),
                              AppendixCount = db.ContractAppendices.Count(v => v.ContractId == c.Id && v.Status != ContractAppendixStatus.Archived),
                              Schedule = db.ContractPaymentMilestones
                                  .Where(m => m.ContractId == c.Id)
                                  .OrderBy(m => m.Order)
                                  .Select(m => new
                                  {
                                      m.Id,
                                      m.DueDate,
                                      m.Order,
                                      m.PercentValue,
                                      m.Status,
                                  }).ToList(),
                              DesignProject = db.DesignProjects
                                  .Where(dp => dp.ContractId == c.Id ||
                                      dp.ContractId == null && c.OperationalProjectId != null &&
                                      dp.OperationalProjectId == c.OperationalProjectId &&
                                      db.DesignProjects.Count(other => other.OperationalProjectId == c.OperationalProjectId) == 1)
                                  .OrderByDescending(dp => dp.ContractId == c.Id)
                                  .ThenBy(dp => dp.Id)
                                  .Select(dp => new { dp.Id, dp.ProjectCode, dp.Name, dp.CurrentStage })
                                  .FirstOrDefault(),
                          })
            .ToListAsync(ct);

        var receiptContractIds = rows.Where(x => x.Contract.Direction == ContractDirection.Upstream)
            .Select(x => x.Contract.Id).ToList();
        var receipts = (await db.ContractReceipts.AsNoTracking()
            .Where(x => receiptContractIds.Contains(x.Milestone.ContractId) && x.ReversedOn == null)
            .Select(x => new { x.ContractPaymentMilestoneId, x.Amount }).ToListAsync(ct))
            .ToLookup(x => x.ContractPaymentMilestoneId, x => x.Amount);

        // What each listed contract still collects: the next instalment and the whole rest.
        var next = rows.Select(r =>
        {
            var items = r.Schedule;
            var approvedVoTotal = r.ApprovedDeltas.Sum();
            var due = CashRules.OutstandingAmounts(r.Contract, CashRules.Cap(r.Contract, approvedVoTotal),
                items.Select(m => (m.Status, m.PercentValue, receipts[m.Id].Sum())).ToList());
            var at = Enumerable.Range(0, items.Count)
                .Where(i => items[i].Status != PaymentMilestoneStatus.Paid && items[i].DueDate != null)
                .OrderBy(i => items[i].DueDate).ThenBy(i => items[i].Order)
                .Select(i => (int?)i).FirstOrDefault();
            return (DueDate: at is int first ? items[first].DueDate : null,
                Amount: at is int amountAt ? due[amountAt] : (decimal?)null,
                Outstanding: due.Sum(), ApprovedVoTotal: approvedVoTotal);
        }).ToList();

        var balances = await ContractBalances.LoadAsync(db, rows.Select(r => r.Contract).ToList(),
            rows.ToDictionary(r => r.Contract.Id, r => r.ApprovedDeltas.Sum()), rate, ct);

        var response = new ContractListResponse
        {
            Total = total,
            Page = page,
            PageSize = includeAll ? total : pageSize,
            TotalCurrentValue = totalCurrentValue,
            OverdueContractCount = overdueContractCount,
            DueSoonContractCount = dueSoonContractCount,
            StatusCounts = statusCounts.ToDictionary(row => row.Key.ToString(), row => row.Count),
            PhaseCounts = phaseCounts.ToDictionary(row => row.Key!.Value.ToString(), row => row.Count),
            AllOverdueCount = allOverdueCount,
            Items = rows.Select((r, index) => MapToResponse(
                r.Contract, today, r.CustomerName, r.VendorCode, r.VendorName,
                r.OpportunityTitle, r.QuoteCode, r.OwnerName,
                r.OperationalProjectCode, r.OperationalProjectName,
                sourceTenderId: r.SourceTender != null ? r.SourceTender.Id : null,
                sourceTenderCode: r.SourceTender != null ? r.SourceTender.Code : null,
                sourceTenderName: r.SourceTender != null ? r.SourceTender.Name : null,
                sourceTenderArchived: r.SourceTender != null && r.SourceTender.ArchivedAt != null,
                customerArchived: r.CustomerArchived,
                milestones: null,
                approvedVoTotal: next[index].ApprovedVoTotal,
                hasSignedScan: r.HasSignedScan,
                attachmentCount: r.AttachmentCount,
                appendixCount: r.AppendixCount,
                designProjectId: r.DesignProject?.Id,
                designProjectCode: r.DesignProject?.ProjectCode,
                designProjectName: r.DesignProject?.Name,
                designProjectStage: r.DesignProject?.CurrentStage,
                nextPaymentDueDate: next[index].DueDate,
                nextPaymentAmount: next[index].Amount,
                outstandingScheduledAmount: next[index].Outstanding,
                overduePaymentMilestoneCount: overdue.GetValueOrDefault(r.Contract.Id).Count,
                overdueUnrequestedCount: overdue.GetValueOrDefault(r.Contract.Id).Unrequested,
                phase: r.Phase, warrantyEndsOn: r.WarrantyEndsOn,
                gateSixNotApplicable: r.GateSixNotApplicable)).ToList(),
        };
        for (var index = 0; index < response.Items.Count; index++)
        {
            var item = response.Items[index];
            item.ContractRemaining = balances[rows[index].Contract.Id].Remaining;
            if (rows[index].Contract.Direction == ContractDirection.Upstream && item.ContractRemaining is decimal left)
                item.NotScheduledAmount = Math.Max(0, left - next[index].Outstanding);
        }
        return response;
    }

    private sealed class ContractLifecycle
    {
        public required Contract Contract { get; init; }
        public ContractPhase? Phase { get; init; }
        public DateOnly? WarrantyEndsOn { get; init; }
        public bool GateSixNotApplicable { get; init; }
    }

    private IQueryable<ContractLifecycle> WithLifecycle(IQueryable<Contract> query)
    {
        var approvals = ProjectClosureService.ApprovedGateSix(db);
        return query.Select(c => new ContractLifecycle
        {
            Contract = c,
            Phase = c.Status == ContractStatus.Draft || c.Status == ContractStatus.UnderReview || c.Status == ContractStatus.Approved
                ? ContractPhase.Negotiation
                : c.Status == ContractStatus.Signed || c.Status == ContractStatus.InProgress || c.Status == ContractStatus.OnHold
                    ? ContractPhase.Execution
                    : c.Status == ContractStatus.Settled ? ContractPhase.Completion
                    : c.Status == ContractStatus.Liquidated ? ContractPhase.Liquidation
                    : (ContractPhase?)null,
            // Only a sale Gate 6 accepted carries its warranty date (FR-063).
            // shortcut: CreatedAt stands for "was in the gate's contracts"; read EvidenceJson if a
            // contract moved to the project or to site work afterwards must be told apart.
            WarrantyEndsOn = c.Direction == ContractDirection.Upstream && c.OperationalProjectId != null
                    && ContractTypes.WithConstructionScope.Contains(c.Type) && ContractStatuses.Closed.Contains(c.Status)
                ? approvals.Where(gate => gate.OperationalProjectId == c.OperationalProjectId && c.CreatedAt <= gate.DecidedAt)
                    .Select(gate => gate.WarrantyEndsOn).FirstOrDefault()
                : null,
            GateSixNotApplicable = c.Direction == ContractDirection.Upstream && c.Status == ContractStatus.Settled
                && ContractTypes.WithoutConstructionScope.Contains(c.Type),
        });
    }

    // An instalment with nothing left to collect is neither overdue nor due soon (FR-019). Only the
    // allocation of the whole schedule knows that, so it cannot be part of the SQL predicate.
    private async Task<Dictionary<int, (int Count, int Unrequested)>> StillOwedAsync(
        IQueryable<Contract> query, IQueryable<ContractPaymentMilestone> milestones, CancellationToken ct)
    {
        var matched = await milestones.Where(m => query.Any(c => c.Id == m.ContractId))
            .Select(m => new { m.Id, m.ContractId }).ToListAsync(ct);
        var matchedIds = matched.Select(m => m.Id).ToHashSet();
        var contractIds = matched.Select(m => m.ContractId).Distinct().ToList();
        var contracts = await db.Contracts.AsNoTracking()
            .Where(c => contractIds.Contains(c.Id)).ToListAsync(ct);
        var schedules = (await db.ContractPaymentMilestones.AsNoTracking().Include(m => m.Receipts)
            .Where(m => contractIds.Contains(m.ContractId)).ToListAsync(ct))
            .ToLookup(m => m.ContractId);
        var approved = (await db.ContractAppendices.AsNoTracking()
            .Where(v => contractIds.Contains(v.ContractId) && v.Status == ContractAppendixStatus.Approved)
            .Select(v => new { v.ContractId, v.ValueDelta }).ToListAsync(ct))
            .ToLookup(v => v.ContractId, v => v.ValueDelta);

        var owedByContract = new Dictionary<int, (int Count, int Unrequested)>();
        foreach (var contract in contracts)
        {
            var upstream = contract.Direction == ContractDirection.Upstream;
            var owed = CashRules.Outstanding(contract, schedules[contract.Id],
                CashRules.Cap(contract, approved[contract.Id].Sum()));
            var items = schedules[contract.Id]
                .Where(m => matchedIds.Contains(m.Id) && (!upstream || owed[m.Id] > 0)).ToList();
            if (items.Count > 0)
                owedByContract[contract.Id] = (items.Count,
                    upstream ? items.Count(m => m.Status == PaymentMilestoneStatus.Pending) : 0);
        }
        return owedByContract;
    }

    private const int EndingSoonDays = 30;

    public async Task<IReadOnlyList<ContractSourceLeadResponse>?> GetSourceLeadsAsync(
        int id, int callerUserId, bool canSeeAllContracts, bool canSeeAllLeads, CancellationToken ct = default)
    {
        var contract = await db.Contracts.AsNoTracking()
            .Where(item => item.Id == id && (canSeeAllContracts || item.OwnerUserId == callerUserId))
            .Select(item => new { item.Direction, item.OpportunityId, item.CustomerId })
            .SingleOrDefaultAsync(ct);
        if (contract is null) return null;
        if (contract.Direction != ContractDirection.Upstream || contract.OpportunityId is null) return [];

        // Match the conversion relationship, never infer provenance from a shared customer/project.
        // More than one Lead can be converted into the same existing Opportunity.
        return await db.Leads.AsNoTracking()
            .Where(item => item.Status == LeadStatus.Converted && item.ConvertedAt != null &&
                item.ConvertedOpportunityId == contract.OpportunityId && item.ConvertedCustomerId == contract.CustomerId &&
                (canSeeAllLeads || item.OwnerUserId == callerUserId))
            .OrderBy(item => item.ConvertedAt).ThenBy(item => item.Id)
            .Select(item => new ContractSourceLeadResponse
            {
                Id = item.Id,
                Name = item.Name,
                ConvertedAt = item.ConvertedAt!.Value,
                Archived = item.ArchivedAt != null,
            }).ToListAsync(ct);
    }

    public async Task<ContractFilterOptionsResponse> GetFilterOptionsAsync(
        int callerUserId,
        bool canSeeAll,
        ContractDirection? direction,
        CancellationToken ct = default)
    {
        var query = db.Contracts.AsNoTracking().AsQueryable();
        if (!canSeeAll) query = query.Where(c => c.OwnerUserId == callerUserId);
        if (direction.HasValue) query = query.Where(c => c.Direction == direction.Value);

        return new ContractFilterOptionsResponse
        {
            Owners = await query.Where(c => c.OwnerUserId != null)
                .Select(c => new ContractFilterOwnerOption
                {
                    Id = c.OwnerUserId!.Value,
                    Name = c.Owner != null ? c.Owner.FullName ?? c.Owner.Email ?? "" : "",
                    RoleCode = c.Owner!.RoleEntity != null ? c.Owner!.RoleEntity.Code : c.Owner!.Role.ToString(),
                    RoleName = c.Owner!.RoleEntity != null ? c.Owner!.RoleEntity.Name : c.Owner!.Role.ToString(),
                    RoleLabelKey = c.Owner!.RoleEntity != null ? c.Owner!.RoleEntity.LabelKey : null,
                    DepartmentId = c.Owner!.Department != null && c.Owner!.Department.IsActive ? c.Owner!.DepartmentRoleGroupId : null,
                    DepartmentLabelKey = c.Owner!.Department != null && c.Owner!.Department.IsActive ? c.Owner!.Department.LabelKey : null,
                })
                .Distinct().OrderBy(option => option.Name).ToListAsync(ct),
            Customers = await query.Select(c => new ContractFilterCustomerOption
            {
                Id = c.CustomerId,
                Name = c.Customer.Name,
            })
                .Distinct().OrderBy(option => option.Name).ToListAsync(ct),
            Projects = await query.Where(c => c.OperationalProjectId != null)
                .Select(c => new ContractFilterProjectOption
                {
                    Id = c.OperationalProjectId!.Value,
                    Code = c.OperationalProject!.Code,
                    Name = c.OperationalProject.Name,
                    CustomerId = c.OperationalProject.CustomerId,
                })
                .Distinct().OrderBy(option => option.Code).ToListAsync(ct),
        };
    }

    public async Task<ContractResponse?> GetAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var query = db.Contracts
            .AsNoTracking()
            .Where(c => c.Id == id && (canSeeAll || c.OwnerUserId == callerUserId));
        var row = await (from lifecycle in WithLifecycle(query)
                         let c = lifecycle.Contract
                         select new
                         {
                             Contract = c,
                             lifecycle.Phase,
                             lifecycle.WarrantyEndsOn,
                             lifecycle.GateSixNotApplicable,
                             CustomerName = c.Customer.Name,
                             CustomerArchived = c.Customer.ArchivedAt != null,
                             VendorCode = c.Vendor != null ? c.Vendor.VendorCode : null,
                             VendorName = c.Vendor != null ? c.Vendor.CompanyName : null,
                             OpportunityTitle = c.Opportunity != null ? c.Opportunity.Name : null,
                             OpportunityStage = c.Opportunity != null ? (OpportunityStage?)c.Opportunity.Stage : null,
                             SourceTender = db.Tenders
                                 .Where(tender => c.Opportunity != null &&
                                     tender.Status == TenderStatus.Won &&
                                     tender.WonOpportunityId == c.OpportunityId)
                                 .OrderByDescending(tender => tender.ClosedAt)
                                 .ThenByDescending(tender => tender.Id)
                                 .Select(tender => new { tender.Id, tender.Code, tender.Name, tender.ArchivedAt })
                                 .FirstOrDefault(),
                             QuoteCode = c.Quote != null ? c.Quote.Code : null,
                             OwnerName = c.Owner != null ? c.Owner.FullName : null,
                             OperationalProjectCode = c.OperationalProject != null ? c.OperationalProject.Code : null,
                             OperationalProjectName = c.OperationalProject != null ? c.OperationalProject.Name : null,
                             ProjectSite = c.OperationalProject == null ? null : new
                             {
                                 c.OperationalProject.SiteAddress,
                                 c.OperationalProject.ConstructionKind,
                                 c.OperationalProject.BusinessSectorCode,
                                 c.OperationalProject.SiteAreaM2,
                             },
                             // Contract has no navigation to DesignProject — the foreign key
                             // lives on the other side — so this reads as a correlated subquery,
                             // the same shape the list projection already uses.
                             DesignProject = db.DesignProjects
                                 .Where(dp => dp.ContractId == c.Id ||
                                     dp.ContractId == null && c.OperationalProjectId != null &&
                                     dp.OperationalProjectId == c.OperationalProjectId &&
                                     db.DesignProjects.Count(other => other.OperationalProjectId == c.OperationalProjectId) == 1)
                                 .OrderByDescending(dp => dp.ContractId == c.Id)
                                 .ThenBy(dp => dp.Id)
                                 .Select(dp => new { dp.Id, dp.ProjectCode, dp.Name, dp.CurrentStage })
                                 .FirstOrDefault(),
                         })
            .FirstOrDefaultAsync(ct);

        if (row == null) return null;

        var milestones = await db.ContractPaymentMilestones
            .AsNoTracking()
            .Include(m => m.Receipts.Where(r => r.ReversedOn == null))
            .Include(m => m.ResponsibleAccountant)
            .Where(m => m.ContractId == id)
            .OrderBy(m => m.Order)
            .ToListAsync(ct);

        var approvedVoTotal = (await db.ContractAppendices
            .AsNoTracking()
            .Where(v => v.ContractId == id && v.Status == ContractAppendixStatus.Approved)
            .Select(v => v.ValueDelta).ToListAsync(ct)).Sum();

        var attachmentCount = await db.ContractAttachments
            .AsNoTracking()
            .CountAsync(a => a.ContractId == id, ct);

        var hasSignedScan = await db.ContractAttachments
            .AsNoTracking()
            .AnyAsync(a => a.ContractId == id && a.Kind == ContractAttachmentKind.SignedScan, ct);

        var appendixCount = await db.ContractAppendices
            .AsNoTracking()
            .CountAsync(v => v.ContractId == id && v.Status != ContractAppendixStatus.Archived, ct);

        var hasLegalSetup = await db.ContractLegalActivations
            .AsNoTracking()
            .AnyAsync(a => a.ContractId == id, ct);

        var response = MapToResponse(
            row.Contract, DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct)), row.CustomerName, row.VendorCode, row.VendorName,
            row.OpportunityTitle, row.QuoteCode, row.OwnerName,
            row.OperationalProjectCode, row.OperationalProjectName,
            milestones, approvedVoTotal, hasSignedScan, attachmentCount, appendixCount,
            designProjectId: row.DesignProject?.Id,
            designProjectCode: row.DesignProject?.ProjectCode,
            designProjectName: row.DesignProject?.Name,
            designProjectStage: row.DesignProject?.CurrentStage,
            sourceTenderId: row.SourceTender?.Id,
            sourceTenderCode: row.SourceTender?.Code,
            sourceTenderName: row.SourceTender?.Name,
            sourceTenderArchived: row.SourceTender?.ArchivedAt != null,
            customerArchived: row.CustomerArchived, phase: row.Phase,
            warrantyEndsOn: row.WarrantyEndsOn, gateSixNotApplicable: row.GateSixNotApplicable);
        response.OpportunityStage = row.OpportunityStage;
        response.HasLegalSetup = hasLegalSetup;
        if (row.Contract.Direction == ContractDirection.Downstream)
        {
            response.CreatedDirectlyWithoutRfq = !await db.Rfqs.AnyAsync(rfq => rfq.ContractId == id, ct) &&
                !await db.RfqAwards.AnyAsync(award => award.ContractId == id, ct);
            response.HasOutstandingHseFines = await HseFineLedger.HasOpenAsync(
                HseFineLedger.WithHistory(db).Where(x => x.ContractId == id), ct);
        }
        // The contract reads the project's site details rather than keeping copies (feedback row 25),
        // for callers who may open that project. Every contract response is built here, so the
        // rule holds for reads and for the result of each change alike.
        if (row.ProjectSite is not null &&
            await CanViewProjectAsync(callerUserId, row.Contract.OperationalProjectId!.Value, ct))
        {
            response.ProjectSite = new ContractProjectSiteResponse(row.ProjectSite.SiteAddress,
                row.ProjectSite.ConstructionKind, row.ProjectSite.BusinessSectorCode, row.ProjectSite.SiteAreaM2,
                await BusinessSectors.NameAsync(db, row.ProjectSite.BusinessSectorCode, requestLanguage?.Lang ?? "vi", ct));
        }
        return response;
    }

    public async Task IncludeProjectSitesAsync(ContractListResponse list, int callerUserId, CancellationToken ct = default)
    {
        var projectIds = list.Items.Where(item => item.OperationalProjectId.HasValue)
            .Select(item => item.OperationalProjectId!.Value).Distinct().ToList();
        if (projectIds.Count == 0) return;
        var openable = projectAccess is null
            ? new HashSet<int>()
            : await projectAccess.OpenableProjectIdsAsync(callerUserId, projectIds, ct);
        if (openable.Count == 0) return;

        var sites = await db.OperationalProjects.AsNoTracking()
            .Where(project => openable.Contains(project.Id))
            .Select(project => new
            {
                project.Id,
                project.SiteAddress,
                project.ConstructionKind,
                project.BusinessSectorCode,
                project.SiteAreaM2,
            })
            .ToDictionaryAsync(project => project.Id, ct);
        var lang = requestLanguage?.Lang ?? "vi";
        var sectorNames = await BusinessSectors.NamesAsync(db,
            sites.Values.Select(site => site.BusinessSectorCode).OfType<string>().Distinct().ToList(), lang, ct);

        foreach (var item in list.Items)
        {
            if (item.OperationalProjectId is not { } projectId || !sites.TryGetValue(projectId, out var site)) continue;
            item.ProjectSite = new ContractProjectSiteResponse(site.SiteAddress, site.ConstructionKind,
                site.BusinessSectorCode, site.SiteAreaM2,
                site.BusinessSectorCode is null ? null : sectorNames.GetValueOrDefault(site.BusinessSectorCode));
        }
    }

    /// <summary>
    /// Site details link to the project's page, so they follow who may open that page. This is a
    /// different question from who may read the contract (CanViewOperationalProjectAsync), which
    /// also admits pending schedule approvers and administrators for the contract itself.
    /// </summary>
    private Task<bool> CanViewProjectAsync(int callerUserId, int projectId, CancellationToken ct) =>
        projectAccess?.CanOpenProjectPageAsync(callerUserId, projectId, ct) ?? Task.FromResult(false);

    public async Task<string> PreviewNextNumberAsync(CancellationToken ct = default) =>
        await GenerateNumberAsync(await DisplaySettings.YearAsync(db, ct), ct);

    public async Task<ContractResponse> CreateAsync(UpsertContractRequest req, int callerUserId,
        bool canReassignOwner, CancellationToken ct = default, bool downstreamOnly = false)
    {
        var purchasingDraft = downstreamOnly || req.FromPurchasing;
        if (purchasingDraft && !ContractDraftAccess.CanUseDirection(req.Direction))
            throw new UnauthorizedAccessException();
        if (req.Status != ContractStatus.Draft)
        {
            throw new ContractValidationException(
                "Hợp đồng mới phải ở trạng thái Nháp. Hãy dùng thao tác chuyển trạng thái sau khi tạo.");
        }
        if (req.PaymentMilestones is not null)
        {
            await CheckPaidAsync(req.PaymentMilestones, req.Direction, null, ct);
            ValidatePaymentMilestones(req.PaymentMilestones, req.Direction);
            EnsureNewMilestonesArePending(req.PaymentMilestones);
            await ValidateMilestoneAccountantsAsync(req.PaymentMilestones, ct);
        }

        var planned = await ReadProjectLinkAsync(req, null, ct);
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        await ProjectMutationLock.AcquireAsync(db, [planned.ProjectId], ct);
        var projectLink = await ReadProjectLinkAsync(req, null, ct);
        if (projectLink != planned) throw ContractProjectChanged();
        req.OpportunityId = projectLink.OpportunityId;
        var opportunity = req.OpportunityId is int opportunityId
            ? await db.Opportunities.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == opportunityId, ct)
            : null;
        if (opportunity is not null && req.Direction == ContractDirection.Downstream && req.QuoteId is null &&
            !await CanReadLinkedOpportunityAsync(opportunity, callerUserId, ct))
            throw ContractLinkAccessException.Opportunity();
        if (req.OpportunityId is int gateOpportunityId &&
            !await OpportunityAssessmentService.PassedAsync(db, gateOpportunityId, ct))
            throw new ContractValidationException(OpportunityAssessmentService.GateRequiredMessage,
                OpportunityAssessmentService.GateRequiredCode);
        if (opportunity?.SourceContractId is not null)
        {
            if (!await CanReadLinkedOpportunityAsync(opportunity, callerUserId, ct))
                throw new ContractValidationException("Bạn không có quyền xem Cơ hội gốc, hoặc Cơ hội đã bị xoá. Hãy chọn Cơ hội khác.");
            if (opportunity.Stage == OpportunityStage.Lost)
                throw new ContractValidationException("A lost continuation opportunity cannot create a contract. Start a new pursuit.");
            if (req.SourceContractId.HasValue && req.SourceContractId != opportunity.SourceContractId)
                throw new ContractValidationException("Hợp đồng tái ký hoặc phát triển phải thuộc đúng Cơ hội gốc đã chọn.");
            req.SourceContractId = opportunity.SourceContractId;
            req.OpportunityId = opportunity.Id;
            req.ContinuationKind = opportunity.ContinuationKind;
            req.ContinuationReason = opportunity.ContinuationReason;
        }
        if (req.SourceContractId.HasValue && req.Direction != ContractDirection.Upstream)
            throw new ContractValidationException("Chỉ hợp đồng đầu ra (với khách hàng) mới tái ký hoặc phát triển được.");
        if (purchasingDraft) await EnsureDownstreamProjectAccessAsync(callerUserId, projectLink.ProjectId, ct);
        await ContractContinuationRules.ValidateAsync(db, permissions, req.SourceContractId, req.ContinuationKind,
            req.ContinuationReason, req.SourceContractRowVersion, req.CustomerId, callerUserId, ct);
        await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, req.CustomerId, ct);
        var customerOwnerUserId = await ValidateReferencesAsync(req, ct);
        if (req.QuoteId.HasValue)
        {
            var quote = await EnsureQuoteReadyForContractAsync(req.QuoteId.Value, ct, callerUserId);
            await EnsureQuoteAvailableForContractAsync(quote, null, ct);
            if (req.Direction == ContractDirection.Upstream && RequiresSignedCustomer(req.Status))
                await EnsureSourceQuoteFinanceReviewAsync(req.QuoteId.Value, ct);
        }
        var operationalProjectId = ResolveOperationalProjectId(req, projectLink);
        if (req.SourceContractId.HasValue && operationalProjectId.HasValue &&
            (projectAccess is null || !await projectAccess.CanViewOperationalProjectAsync(callerUserId, operationalProjectId.Value, ct)))
            throw new ContractValidationException("Bạn không có quyền với Dự án đã chọn, hoặc Dự án không còn tồn tại. Hãy chọn Dự án khác.");
        if (!purchasingDraft && !canReassignOwner && customerOwnerUserId.HasValue && customerOwnerUserId.Value != callerUserId)
            throw new ContractValidationException("Khách hàng này thuộc phạm vi phụ trách của nhân viên khác; bạn không thể lập hoặc chuyển hợp đồng sang khách hàng đó.");
        await EnsureMayJoinProjectAsync(operationalProjectId, null, ct);

        // A supplied number is the caller's to own; generated numbers are
        // serialized on SQL Server before reading the current maximum.
        var callerSupplied = !string.IsNullOrWhiteSpace(req.ContractNumber);
        var number = callerSupplied ? req.ContractNumber!.Trim() : string.Empty;

        if (!callerSupplied)
        {
            // Read the year once: the lock and the number must name the same one.
            var year = await DisplaySettings.YearAsync(db, ct);
            await AcquireNumberAllocationLockAsync(year, ct);
            number = await GenerateNumberAsync(year, ct);
            const int maxAttempts = 5;
            for (var attempt = 1; await NumberExistsAsync(number, excludeId: null, ct); attempt++)
            {
                if (attempt >= maxAttempts)
                {
                    throw new ContractDuplicateNumberException(number);
                }

                number = await GenerateNumberAsync(year, ct);
            }
        }
        else if (await NumberExistsAsync(number, excludeId: null, ct))
        {
            throw new ContractDuplicateNumberException(number);
        }

        // Sales of a contract made from an opportunity is the opportunity's owner (M-04).
        var opportunityOwnerUserId = opportunity?.OwnerUserId;
        // With nothing to inherit the author must pick; without reassign rights only themself.
        var ownerUserId = purchasingDraft ? callerUserId : (canReassignOwner ? req.OwnerUserId : null)
            ?? opportunityOwnerUserId
            ?? customerOwnerUserId
            ?? (canReassignOwner || req.OwnerUserId == callerUserId ? req.OwnerUserId : null)
            ?? throw new ContractValidationException("Hãy chọn người phụ trách hợp đồng.");

        var entity = new Contract
        {
            SourceContractId = req.SourceContractId,
            ContinuationKind = req.ContinuationKind,
            ContinuationReason = req.ContinuationReason?.Trim(),
            ContractNumber = number,
            CustomerId = req.CustomerId,
            Direction = req.Direction,
            Type = req.Type,
            VendorId = req.VendorId,
            OperationalProjectId = operationalProjectId,
            OpportunityId = req.OpportunityId,
            QuoteId = req.QuoteId,
            OwnerUserId = ownerUserId,
            Status = req.Status,
            SignedDate = req.SignedDate,
            StartDate = req.StartDate,
            EndDate = req.EndDate,
            Value = req.Value,
            Currency = await SystemCurrency.ResolveAsync(db, ct),
            ScopeOfWork = string.IsNullOrWhiteSpace(req.ScopeOfWork) ? null : req.ScopeOfWork,
            Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim(),
            WarrantyMonths = req.WarrantyMonths,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };
        db.Contracts.Add(entity);
        await db.SaveChangesAsync(ct);

        if (req.PaymentMilestones != null)
        {
            await ReplaceMilestonesAsync(entity.Id, req.PaymentMilestones, ct);
        }

        // M-04: a sale contract created already signed sets the project dates.
        if (entity.Direction == ContractDirection.Upstream)
            await OperationalProjectService.ApplyContractFrameAsync(db, entity.OperationalProjectId, ct);

        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }

        logger.LogInformation("Created contract {Id} ({Number})", entity.Id, entity.ContractNumber);

        var read = await GetAsync(entity.Id, callerUserId, canSeeAll: true, ct);
        return read!;
    }

    public async Task<ContractResponse?> UpdateAsync(
        int id, UpsertContractRequest req, int callerUserId, bool canSeeAll, bool canReassignOwner,
        CancellationToken ct = default, bool downstreamOnly = false)
    {
        var current = await db.Contracts.AsNoTracking()
            .Where(c => c.Id == id && (canSeeAll || c.OwnerUserId == callerUserId))
            .Select(c => new { c.OperationalProjectId })
            .SingleOrDefaultAsync(ct);
        if (current is null) return null;
        var planned = await ReadProjectLinkAsync(req, current.OperationalProjectId, ct);
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        await ProjectMutationLock.AcquireAsync(db, [current.OperationalProjectId, planned.ProjectId], ct);
        var entity = await db.Contracts.FindAsync(new object?[] { id }, ct);
        if (entity == null) return null;
        if (!canSeeAll && entity.OwnerUserId != callerUserId) return null;
        if (downstreamOnly && (!ContractDraftAccess.CanManage(entity, callerUserId) ||
            !ContractDraftAccess.CanUseDirection(req.Direction))) return null;
        if (entity.OperationalProjectId != current.OperationalProjectId) throw ContractProjectChanged();
        var projectLink = await ReadProjectLinkAsync(req, entity.OperationalProjectId, ct);
        if (projectLink != planned) throw ContractProjectChanged();
        if (req.Status != entity.Status)
        {
            throw new ContractValidationException(
                "Không được đổi trạng thái qua thao tác chỉnh sửa. Hãy dùng thao tác chuyển trạng thái của Hợp đồng.");
        }
        if (entity.Status == ContractStatus.Liquidated)
        {
            throw new ContractValidationException(
                "Hợp đồng đã thanh lý nên không sửa được nữa.", "CONTRACT_LIQUIDATED_LOCKED");
        }
        if (entity.Status is ContractStatus.UnderReview or ContractStatus.Approved)
        {
            // Reviewers approved this content; changing it needs a new review.
            throw new ContractValidationException(
                "Hợp đồng đang xem xét hoặc đã duyệt nên không sửa được. Chuyển về Nháp để sửa rồi gửi xem xét lại.",
                "CONTRACT_REVIEW_LOCKED");
        }
        if (downstreamOnly && entity.Status != ContractStatus.Draft)
        {
            throw new ContractValidationException(
                "Hợp đồng đã qua Nháp nên bạn không sửa được. Cần đổi giá trị thì nhờ người có quyền quản lý hợp đồng lập phụ lục; đổi nhà cung cấp thì lập hợp đồng mới.",
                "CONTRACT_DOWNSTREAM_DRAFT_ONLY");
        }

        if ((req.VendorId != entity.VendorId || req.OperationalProjectId != entity.OperationalProjectId ||
             req.Direction != entity.Direction) && await db.HseFines.AnyAsync(x => x.ContractId == id, ct))
            throw new ContractValidationException(
                "Hợp đồng có hồ sơ phạt phải giữ nguyên dự án, chiều và bên ký.", "HSE_FINE_CONTRACT_LOCKED");

        // An RFQ award is the authority for this contract's commercial terms.
        // Check the RFQ binding independently of the current line collection.
        var isRfqAward = await db.Rfqs.AsNoTracking().AnyAsync(rfq => rfq.ContractId == id, ct) ||
            await db.RfqAwards.AsNoTracking().AnyAsync(award => award.ContractId == id, ct);
        if (isRfqAward &&
            (req.Value != entity.Value || req.CustomerId != entity.CustomerId ||
             req.Direction != entity.Direction || req.Type != entity.Type ||
             req.VendorId != entity.VendorId || req.OperationalProjectId != entity.OperationalProjectId))
        {
            throw new ContractValidationException(
                "Không được thay đổi giá trị, khách hàng, phân loại, đối tác hoặc dự án của hợp đồng đã được chọn qua RFQ.");
        }

        var hasProcurementLines = await db.ContractLines.AsNoTracking()
            .AnyAsync(item => item.ContractId == id, ct);
        if (hasProcurementLines && entity.Status != ContractStatus.Draft)
        {
            throw new ContractValidationException(
                "Hợp đồng đã ký có dòng mua sắm bất biến và không thể chỉnh sửa trực tiếp.");
        }
        if (hasProcurementLines &&
            (req.Status != entity.Status || req.Direction != entity.Direction || req.Type != entity.Type ||
             req.VendorId != entity.VendorId || req.OperationalProjectId != entity.OperationalProjectId))
        {
            throw new ContractValidationException(
                "Không được đổi trạng thái, phân loại, đối tác hoặc dự án khi Hợp đồng đã có dòng mua sắm.");
        }

        CrmConcurrency.Apply(db, entity, req.RowVersion);
        // A sale contract is reviewed before signing and a purchase contract is not. A purchase
        // contract past Draft never had that review, so it cannot turn into a sale contract.
        if (req.Direction == ContractDirection.Upstream && entity.Direction != ContractDirection.Upstream &&
            entity.Status != ContractStatus.Draft)
        {
            throw new ContractValidationException(
                "Hợp đồng mua vào đã qua Nháp không đổi được thành hợp đồng bán ra, vì hợp đồng bán phải được xem xét trước khi ký. Hãy tạo hợp đồng bán mới.",
                "CONTRACT_DIRECTION_LOCKED");
        }
        // The value chose the approver and caps payments; the vendor decides who is paid.
        if (entity.Direction == ContractDirection.Downstream && entity.Status != ContractStatus.Draft &&
            (req.Value != entity.Value || entity.VendorId.HasValue && req.VendorId != entity.VendorId))
        {
            throw new ContractValidationException(
                "Giá trị và nhà cung cấp của hợp đồng mua vào đã được duyệt nên không sửa trực tiếp được. Đổi giá trị bằng phụ lục; đổi nhà cung cấp thì lập hợp đồng mới.",
                "CONTRACT_REVIEWED_TERMS_LOCKED");
        }
        if (req.Direction != entity.Direction && await db.ContractReminders.AsNoTracking()
            .AnyAsync(reminder => reminder.ContractId == id && reminder.AttemptedAt != null, ct))
        {
            throw new ContractValidationException(
                "Contract direction cannot change after a customer reminder email delivery has started.",
                "CONTRACT_REMINDER_DIRECTION_LOCKED");
        }
        if (req.Direction != entity.Direction && await db.ContractCareActivities.AsNoTracking()
            .AnyAsync(activity => activity.ContractId == id, ct))
        {
            throw new ContractValidationException(
                "Contract direction cannot change after customer-care history has been recorded.",
                "CONTRACT_CARE_DIRECTION_LOCKED");
        }
        // A design project runs under a customer contract only; turning that contract
        // into a purchase order would leave the design on a supplier contract.
        if (req.Direction != entity.Direction && req.Direction != ContractDirection.Upstream &&
            await db.DesignProjects.AsNoTracking().AnyAsync(design => design.ContractId == id, ct))
        {
            throw new ContractValidationException(
                $"Hợp đồng {entity.ContractNumber} đang gắn hồ sơ thiết kế nên không chuyển được thành hợp đồng mua hàng. Hãy bỏ liên kết hợp đồng ở hồ sơ thiết kế trước.",
                "CONTRACT_DESIGN_DIRECTION_LOCKED");
        }
        // Gate 6 and the warranty wait follow the sale types, so a sale contract past Draft keeps its construction scope (#742).
        if (entity.Direction == ContractDirection.Upstream && entity.Status != ContractStatus.Draft &&
            ContractTypes.WithConstructionScope.Contains(entity.Type) &&
            (req.Direction != ContractDirection.Upstream || !ContractTypes.WithConstructionScope.Contains(req.Type)))
        {
            throw new ContractValidationException(
                "Hợp đồng bán ra có thi công đã qua Nháp không đổi được sang loại không có thi công, vì cổng bàn giao và hạn bảo hành dựa vào loại này. Hãy giữ loại có thi công; nếu phạm vi đã đổi, lập hợp đồng hoặc phụ lục mới.",
                "CONTRACT_SCOPE_LOCKED");
        }
        if (req.PaymentMilestones is not null)
        {
            await CheckPaidAsync(req.PaymentMilestones, req.Direction, id, ct);
            ValidatePaymentMilestones(req.PaymentMilestones, req.Direction);
            await ValidateMilestoneAccountantsAsync(req.PaymentMilestones, ct);
        }

        req.OpportunityId = projectLink.OpportunityId;
        // Only a newly attached opportunity needs Cổng 1: a contract already linked keeps working.
        if (req.OpportunityId is int gateOpportunityId && gateOpportunityId != entity.OpportunityId &&
            !await OpportunityAssessmentService.PassedAsync(db, gateOpportunityId, ct))
            throw new ContractValidationException(OpportunityAssessmentService.GateRequiredMessage,
                OpportunityAssessmentService.GateRequiredCode);
        await closureInvariant.EnsureContractMutationPreservesWonAsync(
            entity, req.OpportunityId, req.CustomerId, req.Status, req.SignedDate, deleting: false, ct: ct);

        if (req.CustomerId != entity.CustomerId)
            await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, req.CustomerId, ct);
        var customerOwnerUserId = await ValidateReferencesAsync(req, ct, entity.VendorId);
        if ((entity.SourceContractId.HasValue || await db.Contracts.AnyAsync(x => x.SourceContractId == id, ct) ||
            await db.Opportunities.AnyAsync(x => x.SourceContractId == id, ct)) &&
            (req.CustomerId != entity.CustomerId || req.Direction != entity.Direction))
            throw new ContractValidationException("Hợp đồng đã có lịch sử tái ký hoặc phát triển nên không đổi được khách hàng hay chiều hợp đồng.");
        if (req.SourceContractId.HasValue && (req.SourceContractId != entity.SourceContractId ||
            req.ContinuationKind != entity.ContinuationKind || req.ContinuationReason?.Trim() != entity.ContinuationReason))
            throw new ContractValidationException("Không đổi được hợp đồng nguồn của hợp đồng tái ký hoặc phát triển.");
        if (req.OpportunityId.HasValue && await db.Opportunities.AnyAsync(x => x.Id == req.OpportunityId &&
            x.SourceContractId != null && (x.SourceContractId != entity.SourceContractId || x.ContinuationKind != entity.ContinuationKind), ct))
            throw new ContractValidationException("Hợp đồng tái ký hoặc phát triển phải thuộc đúng Cơ hội gốc đã chọn.");
        if (req.QuoteId.HasValue && await db.Quotes.AnyAsync(x => x.Id == req.QuoteId &&
            x.Opportunity != null && x.Opportunity.SourceContractId != null && (x.Opportunity.SourceContractId != entity.SourceContractId || x.Opportunity.ContinuationKind != entity.ContinuationKind), ct))
            throw new ContractValidationException("Báo giá của hợp đồng tái ký hoặc phát triển phải thuộc đúng Cơ hội gốc.");
        if (req.OpportunityId.HasValue && req.OpportunityId != entity.OpportunityId)
            await ValidateContinuationAssociationAsync(req.OpportunityId.Value, entity, callerUserId, ct,
                purchaseLink: req.Direction == ContractDirection.Downstream);
        if (req.QuoteId.HasValue && req.QuoteId != entity.QuoteId)
        {
            var sourceOpportunityId = await db.Quotes.Where(x => x.Id == req.QuoteId).Select(x => x.OpportunityId).SingleAsync(ct);
            if (sourceOpportunityId is int linkedOpportunityId)
                await ValidateContinuationAssociationAsync(linkedOpportunityId, entity, callerUserId, ct);
        }
        // Only a newly attached quote must be approved; one linked earlier may
        // have expired since, and that must not block editing other terms.
        if (req.QuoteId.HasValue && req.QuoteId != entity.QuoteId)
        {
            var quote = await EnsureQuoteReadyForContractAsync(req.QuoteId.Value, ct, callerUserId);
            await EnsureQuoteAvailableForContractAsync(quote, id, ct);
        }
        if (req.QuoteId.HasValue && req.Direction == ContractDirection.Upstream &&
            RequiresSignedCustomer(req.Status) &&
            (!RequiresSignedCustomer(entity.Status) || req.QuoteId != entity.QuoteId))
            await EnsureSourceQuoteFinanceReviewAsync(req.QuoteId.Value, ct);
        var operationalProjectId = ResolveOperationalProjectId(req, projectLink);
        if (entity.SourceContractId.HasValue && operationalProjectId != entity.OperationalProjectId && operationalProjectId.HasValue &&
            (projectAccess is null || !await projectAccess.CanViewOperationalProjectAsync(callerUserId, operationalProjectId.Value, ct)))
            throw new ContractValidationException("Bạn không có quyền với Dự án đã chọn, hoặc Dự án không còn tồn tại. Hãy chọn Dự án khác.");
        var customerChanged = entity.CustomerId != req.CustomerId;
        if (downstreamOnly && operationalProjectId != entity.OperationalProjectId)
            await EnsureDownstreamProjectAccessAsync(callerUserId, operationalProjectId, ct);
        if (!downstreamOnly && !canReassignOwner && customerChanged && customerOwnerUserId.HasValue && customerOwnerUserId.Value != callerUserId)
            throw new ContractValidationException("Khách hàng này thuộc phạm vi phụ trách của nhân viên khác; bạn không thể lập hoặc chuyển hợp đồng sang khách hàng đó.");
        await EnsureMayJoinProjectAsync(operationalProjectId, entity.OperationalProjectId, ct);
        var receipts = db.ContractReceipts.Where(x => x.Milestone.ContractId == id);
        // Linking a contract that has no project is allowed: its receipts then join that project's cash.
        if ((req.Direction != entity.Direction ||
                entity.OperationalProjectId.HasValue && operationalProjectId != entity.OperationalProjectId) &&
            await receipts.AnyAsync(ct))
            throw new ContractValidationException("Hợp đồng có lịch sử thu. Giữ nguyên chiều và dự án.", "RECEIPT_CONTRACT_LOCKED");
        if (req.Value != entity.Value && await receipts.AnyAsync(x => x.ReversedOn == null, ct))
            throw new ContractValidationException("Hợp đồng đã thu tiền. Hãy lập phụ lục để đổi giá trị.", "RECEIPT_VALUE_LOCKED");
        // A hand-marked paid supplier instalment has no receipt, so it cannot become money in.
        if (entity.Direction == ContractDirection.Downstream && req.Direction == ContractDirection.Upstream &&
            await db.ContractPaymentMilestones.AnyAsync(
                x => x.ContractId == id && x.Status == PaymentMilestoneStatus.Paid, ct))
            throw new ContractValidationException(
                "Hợp đồng đã có đợt chi được đánh dấu thanh toán. Đưa các đợt đó về Chờ trước khi đổi chiều.",
                "RECEIPT_CONTRACT_LOCKED");
        var hasPaymentRequests = await db.PaymentRequests.AsNoTracking()
            .AnyAsync(item => item.ContractId == id, ct);
        var hasResourceRequests = await db.ConstructionResourceRequests.AsNoTracking()
            .AnyAsync(item => item.ProcurementContractId == id, ct);
        if (hasResourceRequests && (req.Direction != entity.Direction || req.Type != entity.Type ||
            req.VendorId != entity.VendorId || operationalProjectId != entity.OperationalProjectId))
            throw new ContractValidationException("A contract linked to construction resource requests cannot change direction, type, vendor or project.");
        if (hasPaymentRequests &&
            (req.Direction != entity.Direction || req.VendorId != entity.VendorId ||
             operationalProjectId != entity.OperationalProjectId))
        {
            throw new ContractValidationException(
                "Không được đổi chiều hợp đồng, đối tác hoặc Dự án khi đã có Đề nghị thanh toán liên kết.");
        }
        // Supply contracts need no QS or reason on payments, so this change would lift that control.
        if (hasPaymentRequests && entity.Type == ContractType.Subcontract && req.Type == ContractType.Supply)
        {
            throw new ContractValidationException(
                "Không được đổi hợp đồng Thầu phụ sang Cung ứng khi đã có Đề nghị thanh toán liên kết.",
                "CONTRACT_TYPE_LOCKED_BY_PAYMENTS");
        }
        var previousProjectId = entity.OperationalProjectId;
        var previousDirection = entity.Direction;
        if (previousProjectId != operationalProjectId)
        {
            var linkedDesignProject = await db.DesignProjects
                .AsNoTracking()
                .Where(project => project.ContractId == id)
                .Select(project => new { project.Id, project.OperationalProjectId })
                .SingleOrDefaultAsync(ct);
            if (linkedDesignProject is not null &&
                linkedDesignProject.OperationalProjectId != operationalProjectId)
            {
                throw new ContractValidationException(
                    "Không thể đổi Dự án của Hợp đồng khi Dự án thiết kế liên kết đang thuộc Dự án khác.");
            }
        }

        var newNumber = string.IsNullOrWhiteSpace(req.ContractNumber)
            ? entity.ContractNumber
            : req.ContractNumber.Trim();
        if (!string.Equals(newNumber, entity.ContractNumber, StringComparison.Ordinal)
            && await NumberExistsAsync(newNumber, excludeId: id, ct))
        {
            throw new ContractDuplicateNumberException(newNumber);
        }

        if (req.Value != entity.Value || req.CustomerId != entity.CustomerId ||
            req.SignedDate != entity.SignedDate || newNumber != entity.ContractNumber)
        {
            await DiscardUnsentDemandsAsync(db, id, ct);
        }
        var previousQuoteId = entity.QuoteId;
        var changesSignedQuote = previousQuoteId != req.QuoteId &&
            entity.Direction == ContractDirection.Upstream && RequiresSignedCustomer(entity.Status);
        if (changesSignedQuote)
            await closureInvariant.ReopenQuoteWithoutContractAsync(entity,
                $"Đổi báo giá nguồn của hợp đồng {entity.ContractNumber}.", callerUserId, DateTime.UtcNow, ct);

        entity.ContractNumber = newNumber;
        entity.CustomerId = req.CustomerId;
        entity.Direction = req.Direction;
        entity.Type = req.Type;
        entity.VendorId = req.VendorId;
        entity.OperationalProjectId = operationalProjectId;
        entity.OpportunityId = req.OpportunityId;
        entity.QuoteId = req.QuoteId;
        // Same safeguard as CreateAsync: only manager-tier callers can
        // reassign ownership. Sales users have their attempt silently
        // ignored so they cannot lose their own record via the API.
        if (!downstreamOnly && canReassignOwner && req.OwnerUserId.HasValue)
        {
            entity.OwnerUserId = req.OwnerUserId.Value;
        }
        else if (!downstreamOnly && canReassignOwner && customerChanged)
        {
            entity.OwnerUserId = customerOwnerUserId ?? entity.OwnerUserId;
        }
        entity.Status = req.Status;
        entity.SignedDate = req.SignedDate;
        entity.StartDate = req.StartDate;
        entity.EndDate = req.EndDate;
        entity.Value = req.Value;
        entity.ScopeOfWork = string.IsNullOrWhiteSpace(req.ScopeOfWork) ? null : req.ScopeOfWork;
        entity.Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
        entity.WarrantyMonths = req.WarrantyMonths;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerUserId;

        var wonOpportunity = changesSignedQuote
            ? await ApplySignedSaleAsync(entity, callerUserId, ct, previousQuoteId) : null;

        if (previousProjectId != operationalProjectId)
        {
            var attachmentRows = await db.ContractAttachments
                .Where(attachment => attachment.ContractId == entity.Id)
                .ToListAsync(ct);
            var attachments = attachmentRows.Select(attachment => new ProjectDocumentMoveDescriptor(
                    ProjectDocumentCategory.FinanceContracts,
                    ProjectDocumentSourceModule.Crm,
                    nameof(ContractAttachment),
                    "file",
                    attachment.Id,
                    attachment.FilePath,
                    attachment.OriginalFileName,
                    entity.CustomerId,
                    entity.Id)).ToList();
            var appendixRows = await db.ContractAppendices
                .Where(appendix => appendix.ContractId == entity.Id && appendix.FilePath != null)
                .ToListAsync(ct);
            var appendices = appendixRows.Select(appendix => new ProjectDocumentMoveDescriptor(
                    ProjectDocumentCategory.FinanceContracts,
                    ProjectDocumentSourceModule.Crm,
                    nameof(ContractAppendix),
                    "file",
                    appendix.Id,
                    appendix.FilePath!,
                    appendix.OriginalFileName ?? Path.GetFileName(appendix.FilePath!),
                    entity.CustomerId,
                    entity.Id)).ToList();
            await projectDocuments.StageExistingManagedFilesMoveAsync(
                previousProjectId, operationalProjectId, [.. attachments, .. appendices], callerUserId, ct);
        }

        using (changesSignedQuote ? db.AllowArchivedChanges() : null)
            await CrmConcurrency.SaveChangesAsync(db, ct);

        // Milestone list is only synchronized when the caller sent a value.
        // Null == leave alone, empty == wipe the schedule.
        if (req.PaymentMilestones != null)
        {
            await SynchronizeMilestonesAsync(entity.Id, req.PaymentMilestones, ct);
        }

        // M-04: the project dates follow the signed sale contracts; the old project loses this one.
        if (entity.Direction == ContractDirection.Upstream || previousDirection == ContractDirection.Upstream)
        {
            await OperationalProjectService.ApplyContractFrameAsync(db, entity.OperationalProjectId, ct);
            if (previousProjectId != entity.OperationalProjectId)
                await OperationalProjectService.ApplyContractFrameAsync(db, previousProjectId, ct);
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }

        if (wonOpportunity is not null) await AnnounceWonOpportunityAsync(wonOpportunity, ct);
        logger.LogInformation("Updated contract {Id} ({Number})", entity.Id, entity.ContractNumber);
        return await GetAsync(entity.Id, callerUserId, canSeeAll: true, ct);
    }

    public async Task<bool> DeleteAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default, string? rowVersion = null)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var entity = await db.Contracts.FindAsync(new object?[] { id }, ct);
        if (entity == null) return false;
        if (!canSeeAll && entity.OwnerUserId != callerUserId) return false;

        if (await db.HseFines.AnyAsync(x => x.ContractId == id, ct))
            throw new ContractValidationException("Không thể xóa hợp đồng có hồ sơ phạt.", "HSE_FINE_CONTRACT_LOCKED");
        CrmConcurrency.Apply(db, entity, rowVersion);
        await closureInvariant.EnsureContractMutationPreservesWonAsync(
            entity, entity.OpportunityId, entity.CustomerId, entity.Status, entity.SignedDate, deleting: true, ct: ct);
        var attachments = await db.ContractAttachments
            .Where(attachment => attachment.ContractId == id)
            .ToListAsync(ct);
        var appendices = await db.ContractAppendices
            .Where(appendix => appendix.ContractId == id && appendix.FilePath != null)
            .ToListAsync(ct);
        if (entity.OperationalProjectId.HasValue)
        {
            foreach (var attachment in attachments)
                await projectDocuments.StageExistingManagedFileDeleteAsync(
                    entity.OperationalProjectId.Value, ProjectDocumentSourceModule.Crm,
                    nameof(ContractAttachment), "file", attachment.Id, attachment.FilePath,
                    callerUserId, ct);
            foreach (var appendix in appendices)
                await projectDocuments.StageExistingManagedFileDeleteAsync(
                    entity.OperationalProjectId.Value, ProjectDocumentSourceModule.Crm,
                    nameof(ContractAppendix), "file", appendix.Id, appendix.FilePath!,
                    callerUserId, ct);
        }

        db.ContractLegalActivations.RemoveRange(
            await db.ContractLegalActivations.Where(item => item.ContractId == id).ToListAsync(ct));
        db.Contracts.Remove(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        // M-04: the project dates follow the signed sale contracts, so the frame is read after the delete.
        if (entity.Direction == ContractDirection.Upstream)
            await OperationalProjectService.ApplyContractFrameAsync(db, entity.OperationalProjectId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        foreach (var filePath in attachments.Select(item => item.FilePath)
                     .Concat(appendices.Select(item => item.FilePath!))) DeleteManagedFile(filePath);
        logger.LogInformation("Deleted contract {Id} ({Number})", entity.Id, entity.ContractNumber);
        return true;
    }

    private void DeleteManagedFile(string? filePath)
    {
        const string expectedPrefix = "/files/contracts/";
        if (string.IsNullOrWhiteSpace(filePath)
            || !filePath.StartsWith(expectedPrefix, StringComparison.Ordinal)) return;
        var fileName = Path.GetFileName(filePath);
        if (!string.Equals(filePath, $"{expectedPrefix}{fileName}", StringComparison.Ordinal)) return;
        var fullPath = Path.Combine(_contentRoot, "wwwroot", "files", "contracts", fileName);
        try
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// Attaches an approved quote to a customer contract missing its source.
    /// </summary>
    public async Task<ContractResponse?> LinkQuoteAsync(
        int id, int quoteId, int callerUserId, bool canSeeAll, string? rowVersion, CancellationToken ct = default)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var entity = await db.Contracts.FindAsync(new object?[] { id }, ct);
        if (entity == null) return null;
        if (!canSeeAll && entity.OwnerUserId != callerUserId) return null;
        CrmConcurrency.Apply(db, entity, rowVersion);

        if (entity.QuoteId == quoteId) return await GetAsync(id, callerUserId, canSeeAll: true, ct);
        if (entity.Direction != ContractDirection.Upstream)
        {
            throw new ContractValidationException("Chỉ hợp đồng với khách hàng mới gắn được báo giá.");
        }
        if (entity.Status == ContractStatus.Cancelled || ContractStatuses.Closed.Contains(entity.Status))
        {
            throw new ContractValidationException("Không thể gắn báo giá vào hợp đồng đã huỷ, đã quyết toán hoặc đã thanh lý.");
        }

        var quote = await EnsureQuoteReadyForContractAsync(quoteId, ct, callerUserId);
        if (RequiresSignedCustomer(entity.Status))
            await EnsureSourceQuoteFinanceReviewAsync(quoteId, ct);
        if (quote.OpportunityId is int opportunityId)
            await ValidateContinuationAssociationAsync(opportunityId, entity, callerUserId, ct);
        if (await db.Opportunities.AnyAsync(x => x.Id == quote.OpportunityId && x.SourceContractId != null &&
            (x.SourceContractId != entity.SourceContractId || x.ContinuationKind != entity.ContinuationKind), ct))
            throw new ContractValidationException("Báo giá của hợp đồng tái ký hoặc phát triển phải thuộc đúng Cơ hội gốc.");
        if (entity.QuoteId.HasValue)
        {
            var currentCode = await db.Quotes.AsNoTracking()
                .Where(item => item.Id == entity.QuoteId.Value)
                .Select(item => item.Code)
                .SingleOrDefaultAsync(ct);
            throw new ContractValidationException(
                $"Hợp đồng đã gắn báo giá {currentCode ?? $"#{entity.QuoteId}"}. Mỗi hợp đồng chỉ có một báo giá nguồn.");
        }
        if (quote.CustomerId != entity.CustomerId)
        {
            throw new ContractValidationException($"Báo giá {quote.Code} thuộc khách hàng khác với hợp đồng.");
        }
        if (entity.OpportunityId.HasValue && entity.OpportunityId != quote.OpportunityId)
        {
            throw new ContractValidationException($"Báo giá {quote.Code} không thuộc cơ hội của hợp đồng.");
        }
        if ((quote.Method == QuoteMethod.File || quote.OperationalProjectId.HasValue && entity.OperationalProjectId.HasValue) &&
            quote.OperationalProjectId != entity.OperationalProjectId)
        {
            throw new ContractValidationException($"Báo giá {quote.Code} và hợp đồng đang thuộc hai dự án khác nhau.");
        }
        var otherContract = await db.Contracts.AsNoTracking()
            .Where(item => item.QuoteId == quoteId && item.Id != id && item.Status != ContractStatus.Cancelled)
            .Select(item => item.ContractNumber)
            .FirstOrDefaultAsync(ct);
        if (otherContract is not null)
        {
            throw new ContractValidationException($"Báo giá {quote.Code} đã được gắn với hợp đồng {otherContract}.");
        }

        entity.QuoteId = quoteId;
        entity.OpportunityId ??= quote.OpportunityId;
        var wonOpportunity = RequiresSignedCustomer(entity.Status)
            ? await ApplySignedSaleAsync(entity, callerUserId, ct) : null;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerUserId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        if (wonOpportunity is not null) await AnnounceWonOpportunityAsync(wonOpportunity, ct);
        return await GetAsync(id, callerUserId, canSeeAll: true, ct);
    }

    private async Task ValidateContinuationAssociationAsync(int opportunityId, Contract contract, int userId,
        CancellationToken ct, bool purchaseLink = false)
    {
        var opportunity = await db.Opportunities.AsNoTracking()
            .SingleAsync(item => item.Id == opportunityId, ct);
        if (purchaseLink && !await CanReadLinkedOpportunityAsync(opportunity, userId, ct))
            throw ContractLinkAccessException.Opportunity();
        if (opportunity.SourceContractId is null) return;
        if (!await CanReadLinkedOpportunityAsync(opportunity, userId, ct))
            throw new ContractValidationException("Bạn không có quyền xem Cơ hội gốc, hoặc Cơ hội đã bị xoá. Hãy chọn Cơ hội khác.");
        if (opportunity.Stage == OpportunityStage.Lost || opportunity.SourceContractId != contract.SourceContractId ||
            opportunity.ContinuationKind != contract.ContinuationKind)
            throw new ContractValidationException("A continuation association requires a matching, accessible opportunity that is not Lost.");
    }

    private async Task<bool> CanReadLinkedOpportunityAsync(Opportunity opportunity, int userId, CancellationToken ct) =>
        permissions is not null && await permissions.HasAsync(userId, "crm.opportunities.view", ct) &&
        (opportunity.OwnerUserId == userId || await permissions.HasAsync(userId, "crm.opportunities.view.all", ct));

    private static readonly QuoteStatus[] ContractReadyQuoteStatuses =
        [QuoteStatus.Approved, QuoteStatus.SentToCustomer, QuoteStatus.CustomerApproved];

    private sealed record ContractQuoteReference(
        int Id, string Code, int? OpportunityId, int CustomerId, int? OperationalProjectId, QuoteMethod Method);

    private async Task EnsureQuoteAvailableForContractAsync(
        ContractQuoteReference quote, int? excludeContractId, CancellationToken ct)
    {
        var otherNumber = await db.Contracts.AsNoTracking()
            .Where(contract => contract.QuoteId == quote.Id &&
                (!excludeContractId.HasValue || contract.Id != excludeContractId.Value) &&
                contract.Status != ContractStatus.Cancelled)
            .Select(contract => contract.ContractNumber)
            .FirstOrDefaultAsync(ct);
        if (otherNumber is not null)
        {
            throw new ContractValidationException(
                $"Báo giá {quote.Code} đã được gắn với hợp đồng {otherNumber}.");
        }
    }

    private async Task<ContractQuoteReference> EnsureQuoteReadyForContractAsync(int quoteId, CancellationToken ct, int? linkingUserId = null)
    {
        var quote = await db.Quotes.AsNoTracking()
            .Where(item => item.Id == quoteId)
            .Select(item => new
            {
                item.Id,
                item.Code,
                item.Status,
                item.Method,
                item.OwnerUserId,
                item.ApprovalApproverUserId,
                item.ArchivedAt,
                item.ValidUntil,
                item.OpportunityId,
                item.CustomerId,
                item.OperationalProjectId,
            })
            .SingleOrDefaultAsync(ct)
            ?? throw new ContractValidationException($"Báo giá #{quoteId} không tồn tại.");
        if (linkingUserId is int caller &&
            (permissions is null || !await permissions.HasAsync(caller, "crm.quotes.view", ct) ||
             !await permissions.HasAsync(caller, "crm.quotes.view.all", ct) &&
             !await QuoteApprovalChain.CanReadAsync(db, quote.Id, quote.OwnerUserId, quote.ApprovalApproverUserId, caller, ct)))
            throw new ContractValidationException("CONTRACT_QUOTE_OUT_OF_SCOPE", "CONTRACT_QUOTE_OUT_OF_SCOPE");

        RecordArchiving.EnsureActive(quote.ArchivedAt);
        if (quote.Method == QuoteMethod.File && !quote.OperationalProjectId.HasValue)
            throw new ContractValidationException("CONTRACT_QUOTE_NEEDS_PROJECT", "CONTRACT_QUOTE_NEEDS_PROJECT");
        if (quote.Method == QuoteMethod.File ? quote.Status != QuoteStatus.Approved : !ContractReadyQuoteStatuses.Contains(quote.Status))
        {
            throw new ContractValidationException(
                quote.Method == QuoteMethod.File
                    ? $"Báo giá {quote.Code} chưa được duyệt. Chỉ gắn báo giá tệp ở trạng thái Đã duyệt vào hợp đồng."
                    : $"Báo giá {quote.Code} chưa được duyệt. Chỉ gắn báo giá ở trạng thái Đã duyệt, Đã gửi khách hoặc Đã chốt vào hợp đồng.");
        }
        if (quote.Status != QuoteStatus.CustomerApproved
            && (!quote.ValidUntil.HasValue || quote.ValidUntil < DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct))))
        {
            throw new ContractValidationException(
                $"Báo giá {quote.Code} đã hết hạn. Hãy gia hạn hoặc duyệt báo giá còn hiệu lực trước khi lập hợp đồng.");
        }
        return new ContractQuoteReference(
            quote.Id, quote.Code, quote.OpportunityId, quote.CustomerId, quote.OperationalProjectId, quote.Method);
    }

    private async Task EnsureSourceQuoteFinanceReviewAsync(int quoteId, CancellationToken ct)
    {
        var quote = await db.Quotes.AsNoTracking()
            .Where(item => item.Id == quoteId)
            .Select(item => new { item.Code, item.Version, item.OperationalProjectId })
            .SingleAsync(ct);
        if (!quote.OperationalProjectId.HasValue)
            throw new ContractValidationException("CONTRACT_QUOTE_FINANCE_REVIEW_REQUIRED", "CONTRACT_QUOTE_FINANCE_REVIEW_REQUIRED");
        var review = await db.DepartmentWorkPackages.AsNoTracking()
            .Where(package => package.SourceQuoteId == quoteId &&
                package.OperationalProjectId == quote.OperationalProjectId &&
                package.Purpose == WorkPackagePurpose.FinanceCommercialReview &&
                package.FinanceReview != null)
            .OrderByDescending(package => package.FinanceReview!.ReviewedAt ?? package.FinanceReview!.UpdatedAt)
            .Select(package => new
            {
                package.Status,
                ReviewStatus = package.FinanceReview!.Status,
                package.FinanceReview!.ReviewedQuoteVersion,
            })
            .FirstOrDefaultAsync(ct);
        if (review is null || review.Status == WorkPackageStatus.Cancelled ||
            review.ReviewStatus != FinanceReviewStatus.Approved ||
            review.ReviewedQuoteVersion != quote.Version)
            throw new ContractValidationException("CONTRACT_QUOTE_FINANCE_REVIEW_REQUIRED", "CONTRACT_QUOTE_FINANCE_REVIEW_REQUIRED");
    }

    /// <summary>A purchase contract not yet signed needs its supplier to still be approved and active.</summary>
    internal static async Task EnsureVendorApprovedAsync(AppDbContext db, Contract entity, CancellationToken ct)
    {
        if (entity.Direction == ContractDirection.Downstream && entity.VendorId is { } vendorId &&
            !await db.Vendors.AnyAsync(v => v.Id == vendorId && v.IsActive && v.ApprovedAt != null, ct))
        {
            throw new ContractValidationException(
                "Nhà cung cấp của hợp đồng chưa được duyệt hoặc đã ngừng hoạt động. Duyệt hoặc bật lại nhà cung cấp tại trang Nhà cung cấp, hoặc hủy hợp đồng.",
                "CONTRACT_VENDOR_UNUSABLE");
        }
    }

    public async Task<ContractResponse?> TransitionStatusAsync(
        int id, ContractStatus newStatus, int callerUserId, bool canSeeAll, CancellationToken ct = default, string? rowVersion = null,
        string? reason = null, bool downstreamOnly = false)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var entity = await db.Contracts.FindAsync(new object?[] { id }, ct);
        if (entity == null) return null;
        if (!canSeeAll && entity.OwnerUserId != callerUserId) return null;

        if (downstreamOnly && (!ContractDraftAccess.CanManage(entity, callerUserId) ||
            !ContractDraftAccess.CanTransitionTo(newStatus))) return null;
        CrmConcurrency.Apply(db, entity, rowVersion);
        if (entity.Type == ContractType.Unclassified)
        {
            throw new ContractValidationException(
                "Vui lòng phân loại Hợp đồng trước khi chuyển trạng thái.");
        }

        if (entity.Status == newStatus)
        {
            // No-op — return the current state so the caller doesn't need
            // to special-case a double click on the same action button.
            // Ownership was already validated above so re-read with the
            // manager-scope to avoid a redundant permission check.
            return await GetAsync(id, callerUserId, canSeeAll: true, ct);
        }

        if (newStatus is not (ContractStatus.Cancelled or ContractStatus.Liquidated))
            await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, entity.CustomerId, ct);

        // NICON approval matrix (PRD v2 section 4): a sale contract is checked (Pháp lý + Kế toán) and a
        // purchase contract by limit A (TBP Cung ứng, then PM or BGĐ); either is approved before it is
        // signed, so it reaches Signed only from Approved.
        if (entity.Status == ContractStatus.Draft && newStatus == ContractStatus.Signed)
        {
            throw new ContractValidationException(
                entity.Direction == ContractDirection.Upstream
                    ? "Hợp đồng bán ra phải được xem xét và duyệt trước khi ký: gửi xem xét, chờ các bước duyệt xong, rồi chuyển sang Đã ký."
                    : "Hợp đồng mua vào phải được duyệt theo hạn mức trước khi ký: gửi xem xét, chờ Trưởng bộ phận Cung ứng và PM hoặc Ban Giám đốc duyệt, rồi chuyển sang Đã ký.",
                "CONTRACT_REVIEW_REQUIRED");
        }

        EnsureTransitionAllowed(entity.Status, newStatus);
        if (newStatus == ContractStatus.Signed)
            await EnsureVendorApprovedAsync(db, entity, ct);
        if (newStatus == ContractStatus.Signed && entity.Direction == ContractDirection.Upstream &&
            entity.QuoteId is int quoteId)
        {
            if (await db.Quotes.AnyAsync(item => item.Id == quoteId && item.Method == QuoteMethod.File, ct))
            {
                var sourceQuote = await EnsureQuoteReadyForContractAsync(quoteId, ct);
                if (sourceQuote.CustomerId != entity.CustomerId || sourceQuote.OpportunityId != entity.OpportunityId ||
                    sourceQuote.OperationalProjectId != entity.OperationalProjectId)
                    throw new ContractValidationException("QUOTE_LINK_PROJECT_INVALID", "QUOTE_LINK_PROJECT_INVALID");
                await EnsureQuoteAvailableForContractAsync(sourceQuote, entity.Id, ct);
            }
            await EnsureSourceQuoteFinanceReviewAsync(quoteId, ct);
        }
        if (RequiresSignedCustomer(newStatus))
        {
            await EnsureCustomerReadyForSignatureAsync(entity.CustomerId, ct);
        }
        await EnsureTransitionPreconditionsAsync(entity, newStatus, ct);

        // Signed → InProgress: stamp SignedDate if the caller forgot.
        if (newStatus == ContractStatus.Signed && entity.SignedDate is null)
        {
            entity.SignedDate = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));
        }

        ValidateContractDates(newStatus, entity.SignedDate, entity.StartDate, entity.EndDate);

        await closureInvariant.EnsureContractMutationPreservesWonAsync(
            entity, entity.OpportunityId, entity.CustomerId, newStatus, entity.SignedDate, deleting: false, ct: ct);

        // Signing a sale contract moves the opportunity, quote and customer in the same save.
        var wonOpportunity = newStatus == ContractStatus.Signed && entity.Direction == ContractDirection.Upstream
            ? await ApplySignedSaleAsync(entity, callerUserId, ct)
            : null;
        var contractBoq = newStatus == ContractStatus.Signed && entity.Direction == ContractDirection.Upstream
            ? await ConvertTenderBoqOnSignAsync(entity, ct)
            : null;

        AuditEvent? droppedCeilingRecord = null;
        if (newStatus == ContractStatus.Draft)
        {
            droppedCeilingRecord = ContractBoqCeilingService.DroppedRecordEvent(entity);
            ContractReviewService.ClearReview(entity);
        }
        var releasedBoqs = new List<ProjectBoqRevision>();
        if (newStatus == ContractStatus.Cancelled)
        {
            var cancelReason = CleanCancelReason(reason, required: false);
            // FR-045: the ordinary cancel of a signed contract reopens its quote too.
            await closureInvariant.ReopenQuoteWithoutContractAsync(entity,
                string.IsNullOrEmpty(cancelReason)
                    ? $"Hợp đồng {entity.ContractNumber} đã huỷ."
                    : $"Hợp đồng {entity.ContractNumber}: {cancelReason}",
                callerUserId, DateTime.UtcNow, ct);
            AddCancellationNote(entity, cancelReason, DateTime.UtcNow);
            releasedBoqs = await ReleaseContractBoqAsync(entity, ct);
        }
        entity.Status = newStatus;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerUserId;
        // A cancel may reopen an archived quote, as the signed-contract cancel does.
        using (newStatus == ContractStatus.Cancelled ? db.AllowArchivedChanges() : null)
            await CrmConcurrency.SaveChangesAsync(db, ct);

        // M-04: the project dates follow the signed sale contracts, also after a cancel.
        if (entity.Direction == ContractDirection.Upstream)
            await OperationalProjectService.ApplyContractFrameAsync(db, entity.OperationalProjectId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        logger.LogInformation("Transitioned contract {Id} to {Status}", entity.Id, newStatus);
        if (wonOpportunity is not null) await AnnounceWonOpportunityAsync(wonOpportunity, ct);
        LogReleasedBoqs(entity, releasedBoqs);
        if (droppedCeilingRecord is not null) audit?.Log(droppedCeilingRecord);
        if (contractBoq is not null)
        {
            audit?.Log(new AuditEvent
            {
                Action = "proc.boq.contract",
                ResourceType = EntityTypes.ProjectBoqRevision,
                ResourceId = contractBoq.Id.ToString(),
                Message = $"BOQ R{contractBoq.RevisionNumber} became the contract BOQ (contract {entity.ContractNumber} signed).",
                OldValue = new { Status = ProjectBoqRevisionStatus.TenderApproved },
                NewValue = new { Status = ProjectBoqRevisionStatus.Approved, contractBoq.UpstreamContractId },
            });
        }

        return await GetAsync(entity.Id, callerUserId, canSeeAll: true, ct);
    }

    private const int MinCancelReasonLength = 10;
    private const int MaxCancelReasonLength = 1000;
    // Same limit as the Contract.Note column (AppDbContext) and ContractRequests.
    private const int MaxNoteLength = 4000;

    public async Task<ContractResponse?> CancelSignedAsync(
        int id, string reason, int callerUserId, string? rowVersion, CancellationToken ct = default)
    {
        var cleanReason = CleanCancelReason(reason, required: true);
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var entity = await db.Contracts.FindAsync(new object?[] { id }, ct);
        if (entity == null) return null;
        CrmConcurrency.Apply(db, entity, rowVersion);
        if (!entity.SignedDate.HasValue ||
            entity.Status is not (ContractStatus.Signed or ContractStatus.InProgress or ContractStatus.OnHold))
            throw new ContractValidationException(
                "Chỉ huỷ theo cách này với hợp đồng đã ký, đang thực hiện hoặc tạm dừng. Hợp đồng khác huỷ bằng chuyển trạng thái thường.",
                "CONTRACT_NOT_SIGNED");
        var now = DateTime.UtcNow;
        var historyNote = $"Hợp đồng {entity.ContractNumber}: {cleanReason}";
        await closureInvariant.ReopenQuoteWithoutContractAsync(entity, historyNote, callerUserId, now, ct);
        var reopened = await closureInvariant.ReopenWonWithoutContractAsync(entity, historyNote, callerUserId, now, ct);
        AddCancellationNote(entity, cleanReason, now);
        var releasedBoqs = await ReleaseContractBoqAsync(entity, ct);
        entity.Status = ContractStatus.Cancelled;
        entity.UpdatedAt = now;
        entity.UpdatedByUserId = callerUserId;
        using (db.AllowArchivedChanges())
            await CrmConcurrency.SaveChangesAsync(db, ct);
        // M-04: the project dates follow the signed sale contracts, also after a cancel.
        if (entity.Direction == ContractDirection.Upstream)
            await OperationalProjectService.ApplyContractFrameAsync(db, entity.OperationalProjectId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        logger.LogInformation("Cancelled signed contract {Id}; reopened opportunity: {Reopened}", entity.Id, reopened);
        LogReleasedBoqs(entity, releasedBoqs);
        return await GetAsync(entity.Id, callerUserId, canSeeAll: true, ct);
    }

    /// <summary>Trims the reason; a required one must be long enough to explain, any one must fit the note.</summary>
    private static string CleanCancelReason(string? reason, bool required)
    {
        var clean = (reason ?? string.Empty).Trim();
        if (required && clean.Length < MinCancelReasonLength)
            throw new ContractValidationException(
                $"Hãy ghi lý do huỷ từ {MinCancelReasonLength} đến {MaxCancelReasonLength} ký tự.", "CONTRACT_CANCEL_REASON_INVALID");
        if (clean.Length > MaxCancelReasonLength)
            throw new ContractValidationException(
                $"Lý do huỷ tối đa {MaxCancelReasonLength} ký tự.", "CONTRACT_CANCEL_REASON_INVALID");
        return clean;
    }

    /// <summary>Adds the cancellation line to the contract note; nothing is added without a reason.</summary>
    private static void AddCancellationNote(Contract entity, string reason, DateTime now)
    {
        if (reason.Length == 0) return;
        var line = $"[Huỷ hợp đồng {now:dd/MM/yyyy}] {reason}";
        var note = string.IsNullOrWhiteSpace(entity.Note) ? line : $"{entity.Note}\n{line}";
        if (note.Length > MaxNoteLength)
            throw new ContractValidationException(
                "Ghi chú hợp đồng đã gần đầy nên chưa thể thêm lý do huỷ. Hãy rút gọn ghi chú hoặc lý do rồi thử lại.",
                "CONTRACT_NOTE_TOO_LONG");
        entity.Note = note;
    }

    /// <summary>
    /// A cancelled sale contract no longer constrains MR and warehouse, so its contract BOQ goes back to
    /// an approved tender BOQ that a corrected contract can take again. A VO BOQ is left as it is.
    /// </summary>
    private async Task<List<ProjectBoqRevision>> ReleaseContractBoqAsync(Contract cancelled, CancellationToken ct)
    {
        if (cancelled.Direction != ContractDirection.Upstream) return [];
        var revisions = await db.ProjectBoqRevisions
            .Where(item => item.UpstreamContractId == cancelled.Id &&
                item.Status == ProjectBoqRevisionStatus.Approved && item.SourceContractAppendixId == null)
            .ToListAsync(ct);
        var now = DateTime.UtcNow;
        foreach (var revision in revisions)
        {
            revision.Status = ProjectBoqRevisionStatus.TenderApproved;
            revision.UpstreamContractId = null;
            revision.UpdatedAt = now;
        }
        return revisions;
    }

    private void LogReleasedBoqs(Contract cancelled, List<ProjectBoqRevision> released)
    {
        foreach (var revision in released)
        {
            audit?.Log(new AuditEvent
            {
                Action = "proc.boq.contract-released",
                ResourceType = EntityTypes.ProjectBoqRevision,
                ResourceId = revision.Id.ToString(),
                Message = $"BOQ R{revision.RevisionNumber} went back to the approved tender BOQ (contract {cancelled.ContractNumber} cancelled).",
                OldValue = new { Status = ProjectBoqRevisionStatus.Approved, UpstreamContractId = cancelled.Id },
                NewValue = new { Status = ProjectBoqRevisionStatus.TenderApproved },
            });
        }
    }

    /// <summary>
    /// FR-002a: signing a sale contract turns the project's latest approved tender BOQ into the contract
    /// BOQ, keeping its file and lines, in the signing's own save. The signing does not depend on it: with
    /// a type without construction scope, a finished or cancelled project, no tender BOQ, or a contract
    /// BOQ already there, nothing changes and the manual conversion stays open.
    /// </summary>
    private async Task<ProjectBoqRevision?> ConvertTenderBoqOnSignAsync(Contract entity, CancellationToken ct)
    {
        if (!entity.OperationalProjectId.HasValue || !ContractTypes.WithConstructionScope.Contains(entity.Type)) return null;
        var projectId = entity.OperationalProjectId.Value;
        if (!await db.OperationalProjects.AnyAsync(item => item.Id == projectId &&
                item.Status != OperationalProjectStatus.Completed && item.Status != OperationalProjectStatus.Cancelled, ct))
            return null;
        if (await db.ProjectBoqRevisions.AnyAsync(item => item.OperationalProjectId == projectId &&
                item.Status == ProjectBoqRevisionStatus.Approved, ct))
            return null;
        var tender = await db.ProjectBoqRevisions
            .Where(item => item.OperationalProjectId == projectId && item.Status == ProjectBoqRevisionStatus.TenderApproved)
            .OrderByDescending(item => item.RevisionNumber)
            .FirstOrDefaultAsync(ct);
        if (tender is null) return null;
        tender.UpstreamContractId = entity.Id;
        tender.Status = ProjectBoqRevisionStatus.Approved;
        tender.UpdatedAt = DateTime.UtcNow;
        return tender;
    }

    /// <summary>
    /// QT-03 step 4 (M-04): signing a sale contract wins its opportunity, locks the winning quote and
    /// makes the customer a signed customer. Edits tracked entities only; the caller's single save
    /// commits them with the contract. Returns the opportunity when this call moved it to Won.
    /// </summary>
    private async Task<Opportunity?> ApplySignedSaleAsync(Contract entity, int callerUserId, CancellationToken ct,
        int? previousQuoteId = null)
    {
        var now = DateTime.UtcNow;
        Opportunity? won = null;
        if (entity.OpportunityId.HasValue)
        {
            var opportunity = await db.Opportunities.FirstOrDefaultAsync(o => o.Id == entity.OpportunityId.Value, ct);
            // Same customer match as HasQualifyingContractAsync; a Lost opportunity stays Lost.
            if (opportunity is not null && opportunity.CustomerId == entity.CustomerId)
            {
                if (opportunity.Stage == OpportunityStage.Won)
                {
                    if (opportunity.WonQuoteId is null || opportunity.WonQuoteId == previousQuoteId &&
                        !await db.Contracts.AnyAsync(other => other.Id != entity.Id &&
                            other.QuoteId == previousQuoteId && ContractStatuses.Signed.Contains(other.Status), ct))
                        opportunity.WonQuoteId = entity.QuoteId;
                    FillEmptyOpportunityValue(opportunity, entity, callerUserId, now);
                }
                else if (opportunity.Stage != OpportunityStage.Lost)
                {
                    var from = opportunity.Stage;
                    opportunity.Stage = OpportunityStage.Won;
                    opportunity.WinProbability = 100;
                    // Signed today closes now; a bare date at 00:00 UTC can fall on the day before.
                    var today = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));
                    opportunity.ClosedAt = entity.SignedDate?.Date == today ? now : entity.SignedDate;
                    opportunity.WonQuoteId ??= entity.QuoteId;
                    opportunity.LostReasonCode = null;
                    opportunity.LostNote = null;
                    opportunity.UpdatedAt = now;
                    opportunity.UpdatedByUserId = callerUserId;
                    db.OpportunityActivities.Add(new OpportunityActivity
                    {
                        OpportunityId = opportunity.Id,
                        Type = OpportunityActivityType.StageChange,
                        OccurredAt = now,
                        Content = $"Stage {from} → Won · contract={entity.ContractNumber}",
                        CreatedByUserId = callerUserId,
                        CreatedAt = now,
                    });
                    FillEmptyOpportunityValue(opportunity, entity, callerUserId, now);
                    won = opportunity;
                }
            }
        }

        if (entity.QuoteId.HasValue)
        {
            var quote = await db.Quotes.FirstOrDefaultAsync(q => q.Id == entity.QuoteId.Value, ct);
            if (quote is not null && quote.Status is QuoteStatus.Approved or QuoteStatus.SentToCustomer or QuoteStatus.Expired)
            {
                var previous = quote.Status;
                quote.Status = QuoteStatus.CustomerApproved;
                quote.ClosedAt = now;
                quote.UpdatedAt = now;
                quote.UpdatedByUserId = callerUserId;
                db.QuoteApprovalLogs.Add(new QuoteApprovalLog
                {
                    QuoteId = quote.Id,
                    Action = QuoteWorkflowAction.CustomerApprove,
                    FromStatus = previous,
                    ToStatus = QuoteStatus.CustomerApproved,
                    ByUserId = callerUserId,
                    Note = $"Hợp đồng {entity.ContractNumber} đã ký",
                    CreatedAt = now,
                });
            }
        }

        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == entity.CustomerId, ct);
        if (customer?.RelationshipStatus is CustomerRelationshipStatus.Prospect or CustomerRelationshipStatus.InProgress)
        {
            customer.RelationshipStatus = CustomerRelationshipStatus.Signed;
            customer.UpdatedAt = now;
        }
        return won;
    }

    /// <summary>
    /// A deal signed with no estimate would show 0 in the pipeline, so the contract value fills it in
    /// with its currency. A value the sales person typed is never overwritten.
    /// </summary>
    private void FillEmptyOpportunityValue(Opportunity opportunity, Contract contract, int callerUserId, DateTime now)
    {
        if (opportunity.EstimatedValue != 0 || contract.Value <= 0) return;
        opportunity.EstimatedValue = contract.Value;
        opportunity.Currency = contract.Currency;
        opportunity.UpdatedAt = now;
        opportunity.UpdatedByUserId = callerUserId;
        db.OpportunityActivities.Add(new OpportunityActivity
        {
            OpportunityId = opportunity.Id,
            Type = OpportunityActivityType.Note,
            OccurredAt = now,
            Content = $"Giá trị cơ hội lấy theo hợp đồng {contract.ContractNumber}: " +
                $"{contract.Value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} {contract.Currency}.",
            CreatedByUserId = callerUserId,
            CreatedAt = now,
        });
    }

    /// <summary>History entry and owner notice for the stage change, like OpportunityService.ChangeStageAsync.</summary>
    private async Task AnnounceWonOpportunityAsync(Opportunity opportunity, CancellationToken ct)
    {
        audit?.Log(new AuditEvent
        {
            Action = "opportunity.stage-change",
            ResourceType = EntityTypes.Opportunity,
            ResourceId = opportunity.Id.ToString(),
            Message = $"Opportunity #{opportunity.Id} stage → Won (contract signed).",
            NewValue = new { Stage = OpportunityStage.Won },
        });
        if (notifications is null || !opportunity.OwnerUserId.HasValue) return;
        try
        {
            var customerName = await db.Customers.AsNoTracking()
                .Where(c => c.Id == opportunity.CustomerId)
                .Select(c => c.Name)
                .FirstOrDefaultAsync(ct) ?? string.Empty;
            await notifications.NotifyFromTemplateAsync(
                opportunity.OwnerUserId.Value,
                "opportunity.stage-changed",
                new Dictionary<string, string>
                {
                    ["opportunityName"] = opportunity.Name,
                    ["customerName"] = customerName,
                    ["stage"] = NotificationService.Label($"opportunities.stage.{OpportunityStage.Won}"),
                },
                refEntityType: EntityTypes.Opportunity,
                refEntityId: opportunity.Id,
                linkUrl: $"/admin/opportunities/{opportunity.Id}");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Opportunity {OpportunityId} stage change notification failed.", opportunity.Id);
        }
    }

    public async Task<ContractResponse?> UpdateMilestoneStatusAsync(
        int contractId, int milestoneId, PaymentMilestoneStatus newStatus, DateTime? actualPaymentDate,
        int? responsibleAccountantUserId, string? note, int callerUserId, bool canSeeAll,
        CancellationToken ct = default, string? rowVersion = null)
    {
        var contract = await db.Contracts.FindAsync(new object?[] { contractId }, ct);
        if (contract == null) return null;
        if (!canSeeAll && contract.OwnerUserId != callerUserId) return null;

        CrmConcurrency.Apply(db, contract, rowVersion);

        var milestone = await db.ContractPaymentMilestones
            .FirstOrDefaultAsync(m => m.Id == milestoneId && m.ContractId == contractId, ct);
        if (milestone == null) return null;

        if (contract.Direction == ContractDirection.Upstream &&
            (newStatus == PaymentMilestoneStatus.Paid || milestone.Status == PaymentMilestoneStatus.Paid))
            throw PaidNeedsReceipt();
        ValidateActualPaymentDate(newStatus, actualPaymentDate);

        var accountantUserId = responsibleAccountantUserId ?? milestone.ResponsibleAccountantUserId;
        if (newStatus != PaymentMilestoneStatus.Pending && !accountantUserId.HasValue)
            throw new ContractValidationException("Phải gán kế toán phụ trách trước khi yêu cầu hoặc ghi nhận thanh toán.");
        if (accountantUserId.HasValue && await CountAccountantsAsync([accountantUserId.Value], ct) == 0)
            throw new ContractValidationException("Kế toán phụ trách không tồn tại, không còn hoạt động hoặc chưa được cấp quyền làm kế toán phụ trách.");

        var previousStatus = milestone.Status;
        milestone.Status = newStatus;
        milestone.ResponsibleAccountantUserId = accountantUserId;
        milestone.RequestedAt = newStatus == PaymentMilestoneStatus.Requested
            ? milestone.RequestedAt ?? DateTime.UtcNow
            : milestone.RequestedAt;
        milestone.ActualPaymentDate = newStatus == PaymentMilestoneStatus.Paid
            ? actualPaymentDate!.Value.Date
            : null;
        milestone.UpdatedAt = DateTime.UtcNow;
        contract.UpdatedAt = DateTime.UtcNow;
        contract.UpdatedByUserId = callerUserId;
        db.ContractPaymentMilestoneEvents.Add(new ContractPaymentMilestoneEvent
        {
            ContractPaymentMilestoneId = milestone.Id,
            FromStatus = previousStatus,
            ToStatus = newStatus,
            ChangedByUserId = callerUserId,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        });
        // A letter lists every overdue instalment, so a collected one makes the unsent ones wrong.
        if (newStatus == PaymentMilestoneStatus.Paid) await DiscardUnsentDemandsAsync(db, contractId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        logger.LogInformation(
            "Milestone {Milestone} of contract {Contract} → {Status}",
            milestoneId, contractId, newStatus);

        return await GetAsync(contractId, callerUserId, canSeeAll: true, ct);
    }

    public async Task<ContractResponse?> UpdatePaymentScheduleAsync(
        int contractId, UpdateContractPaymentScheduleRequest request,
        int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var contract = await db.Contracts.FindAsync(new object?[] { contractId }, ct);
        if (contract is null) return null;
        if (!canSeeAll && contract.OwnerUserId != callerUserId) return null;

        // Schedule synchronization writes child rows before the Contract update.
        // Reject an already-stale token before any child write; Apply/SaveChanges
        // below still protects against a race after this initial comparison.
        CrmConcurrency.EnsureMatches(contract.RowVersion, request.RowVersion);
        CrmConcurrency.Apply(db, contract, request.RowVersion);
        await CheckPaidAsync(request.PaymentMilestones, contract.Direction, contractId, ct);
        ValidatePaymentMilestones(request.PaymentMilestones, contract.Direction);
        await ValidateMilestoneAccountantsAsync(request.PaymentMilestones, ct);
        await SynchronizeMilestonesAsync(contractId, request.PaymentMilestones, ct);
        contract.UpdatedAt = DateTime.UtcNow;
        contract.UpdatedByUserId = callerUserId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);

        logger.LogInformation("Updated payment schedule of contract {Contract}", contractId);
        return await GetAsync(contractId, callerUserId, canSeeAll: true, ct);
    }

    /// <summary>
    /// Contract state machine. Only these transitions are allowed:
    /// <list type="bullet">
    ///   <item>Draft → Signed | Cancelled (UnderReview via ContractReviewService)</item>
    ///   <item>UnderReview → Draft | Cancelled (Approved via ContractReviewService)</item>
    ///   <item>Approved → Signed | Draft | Cancelled</item>
    ///   <item>Signed → InProgress | Cancelled</item>
    ///   <item>InProgress → OnHold | Cancelled</item>
    ///   <item>OnHold → InProgress | Cancelled</item>
    /// </list>
    /// InProgress → Settled → Liquidated go only through <see cref="SettleAsync"/> and
    /// <see cref="LiquidateAsync"/>, which need the closing date, value and minutes.
    /// Liquidated and Cancelled are terminal states.
    /// </summary>
    private static void EnsureTransitionAllowed(ContractStatus from, ContractStatus to)
    {
        bool ok = (from, to) switch
        {
            (ContractStatus.Draft, ContractStatus.Signed) => true,
            (ContractStatus.Draft, ContractStatus.Cancelled) => true,
            // Draft → UnderReview → Approved only through ContractReviewService. The author
            // may withdraw a contract from review, or reopen an approved one, to edit it.
            (ContractStatus.UnderReview, ContractStatus.Draft) => true,
            (ContractStatus.UnderReview, ContractStatus.Cancelled) => true,
            (ContractStatus.Approved, ContractStatus.Signed) => true,
            (ContractStatus.Approved, ContractStatus.Draft) => true,
            (ContractStatus.Approved, ContractStatus.Cancelled) => true,
            (ContractStatus.Signed, ContractStatus.InProgress) => true,
            (ContractStatus.Signed, ContractStatus.Cancelled) => true,
            (ContractStatus.InProgress, ContractStatus.OnHold) => true,
            (ContractStatus.InProgress, ContractStatus.Cancelled) => true,
            (ContractStatus.OnHold, ContractStatus.InProgress) => true,
            (ContractStatus.OnHold, ContractStatus.Cancelled) => true,
            _ => false,
        };
        if (!ok)
        {
            throw new ContractValidationException(
                $"Illegal contract transition {from} → {to}.");
        }
    }

    private async Task EnsureTransitionPreconditionsAsync(Contract entity, ContractStatus newStatus, CancellationToken ct)
    {
        switch (newStatus)
        {
            case ContractStatus.Signed:
            case ContractStatus.InProgress when entity.Status == ContractStatus.Signed:
                {
                    var hasScan = await db.ContractAttachments
                        .AsNoTracking()
                        .AnyAsync(a => a.ContractId == entity.Id && a.Kind == ContractAttachmentKind.SignedScan, ct);
                    if (!hasScan)
                    {
                        logger.LogWarning("Contract transition rejected for {ContractId} to {Status}: {Code}.",
                            entity.Id, newStatus, SignedScanRequiredCode);
                        throw new ContractValidationException(
                            "Cần đính kèm bản scan hợp đồng đã ký ở tab Tài liệu trước khi chuyển trạng thái.",
                            SignedScanRequiredCode);
                    }
                    break;
                }

        }
    }

    /// <summary>
    /// Quyết toán (QT-06 step 5): records the approved final account of a contract in
    /// execution — the date, the settlement value and the HD-04 minutes already uploaded.
    /// The settlement payment may still be due, so unpaid milestones do not block it.
    /// </summary>
    public async Task<ContractResponse?> SettleAsync(
        int id, DateTime? settledDate, decimal? settlementValue, int callerUserId, bool canSeeAll,
        string? rowVersion, CancellationToken ct = default)
    {
        return await CloseAsync(id, callerUserId, canSeeAll, rowVersion, ContractStatus.InProgress,
            ContractStatus.Settled, ContractAttachmentKind.SettlementMinutes, settledDate, ct, entity =>
            {
                if (settlementValue is not > 0)
                    throw new ContractValidationException(
                        "Nhập giá trị quyết toán lớn hơn 0, ví dụ 1.520.000.000.", "CONTRACT_SETTLEMENT_VALUE_REQUIRED");
                if (settlementValue > MaxMoneyValue)
                    throw new ContractValidationException(
                        "Giá trị quyết toán vượt giới hạn cho phép.", "CONTRACT_SETTLEMENT_VALUE_REQUIRED");
                if (entity.SignedDate is { } signed && settledDate!.Value.Date < signed.Date)
                    throw new ContractValidationException(
                        "Ngày quyết toán không được trước ngày ký hợp đồng.", "CONTRACT_CLOSING_DATE_INVALID");
                entity.SettledDate = settledDate!.Value.Date;
                entity.SettlementValue = settlementValue;
                return Task.CompletedTask;
            });
    }

    /// <summary>
    /// Thanh lý (HD-05): closes a settled contract once every payment milestone is paid,
    /// with the liquidation date and the HD-05 minutes already uploaded. Terminal.
    /// </summary>
    public async Task<ContractResponse?> LiquidateAsync(
        int id, DateTime? liquidatedDate, int callerUserId, bool canSeeAll, string? rowVersion, CancellationToken ct = default)
    {
        return await CloseAsync(id, callerUserId, canSeeAll, rowVersion, ContractStatus.Settled,
            ContractStatus.Liquidated, ContractAttachmentKind.LiquidationMinutes, liquidatedDate, ct, async entity =>
            {
                if (liquidatedDate!.Value.Date < entity.SettledDate?.Date)
                    throw new ContractValidationException(
                        "Ngày thanh lý không được trước ngày quyết toán.", "CONTRACT_CLOSING_DATE_INVALID");
                var unpaid = await db.ContractPaymentMilestones.AsNoTracking()
                    .CountAsync(m => m.ContractId == entity.Id && m.Status != PaymentMilestoneStatus.Paid, ct);
                if (unpaid > 0)
                    throw new ContractValidationException(
                        $"Còn {unpaid} đợt thanh toán chưa thu/chi xong. Cập nhật các đợt sang Đã thanh toán rồi thanh lý hợp đồng.",
                        "CONTRACT_UNPAID_MILESTONES");
                if (entity.Direction == ContractDirection.Upstream)
                {
                    var amounts = await db.ContractReceipts.AsNoTracking()
                        .Where(x => x.Milestone.ContractId == entity.Id && x.ReversedOn == null)
                        .Select(x => x.Amount).ToListAsync(ct);
                    if (amounts.Sum() < entity.SettlementValue)
                        throw new ContractValidationException(
                            "Tổng tiền thu chưa đủ giá trị quyết toán.", "CONTRACT_SETTLEMENT_BALANCE_DUE");
                }
                entity.LiquidatedDate = liquidatedDate.Value.Date;
            });
    }

    private async Task<ContractResponse?> CloseAsync(
        int id, int callerUserId, bool canSeeAll, string? rowVersion, ContractStatus from, ContractStatus to,
        ContractAttachmentKind minutes, DateTime? date, CancellationToken ct, Func<Contract, Task> apply)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var entity = await db.Contracts.FindAsync(new object?[] { id }, ct);
        if (entity == null) return null;
        if (!canSeeAll && entity.OwnerUserId != callerUserId) return null;

        CrmConcurrency.Apply(db, entity, rowVersion);
        if (entity.Status != from)
        {
            throw new ContractValidationException(
                to == ContractStatus.Settled
                    ? "Chỉ quyết toán được hợp đồng đang thực hiện."
                    : "Chỉ thanh lý được hợp đồng đã quyết toán.",
                "CONTRACT_CLOSING_STATUS_INVALID");
        }
        if (date is null)
            throw new ContractValidationException(
                to == ContractStatus.Settled ? "Chọn ngày quyết toán." : "Chọn ngày thanh lý.",
                "CONTRACT_CLOSING_DATE_REQUIRED");
        if (date.Value.Date > DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct)))
            throw new ContractValidationException(
                "Ngày ghi nhận không được ở tương lai.", "CONTRACT_CLOSING_DATE_INVALID");
        if (!await db.ContractAttachments.AsNoTracking().AnyAsync(a => a.ContractId == id && a.Kind == minutes, ct))
        {
            logger.LogWarning("Contract {ContractId} close to {Status} rejected: minutes {Kind} missing.", id, to, minutes);
            throw new ContractValidationException(
                to == ContractStatus.Settled
                    ? "Tải biên bản quyết toán (HD-04) lên tab Tài liệu trước khi ghi nhận quyết toán."
                    : "Tải biên bản thanh lý (HD-05) lên tab Tài liệu trước khi ghi nhận thanh lý.",
                "CONTRACT_CLOSING_MINUTES_REQUIRED");
        }

        await apply(entity);
        if (to == ContractStatus.Settled && entity.Direction == ContractDirection.Upstream)
        {
            var schedule = await ContractReceiptService.ScheduleAsync(db, entity.Id, ct);
            await ContractReceiptService.RecomputeAsync(db, entity, schedule, callerUserId, ct);
        }
        await closureInvariant.EnsureContractMutationPreservesWonAsync(
            entity, entity.OpportunityId, entity.CustomerId, to, entity.SignedDate, deleting: false, ct: ct);
        entity.Status = to;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerUserId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        logger.LogInformation("Contract {ContractId} recorded as {Status} by user {UserId}.", id, to, callerUserId);
        return await GetAsync(id, callerUserId, canSeeAll: true, ct);
    }

    // -------- helpers --------

    private async Task<int?> ValidateReferencesAsync(
        UpsertContractRequest req, CancellationToken ct, int? currentVendorId = null)
    {
        await ValidateClassificationAsync(req, currentVendorId, ct);
        var customer = await db.Customers.AsNoTracking()
            .Where(customer => customer.Id == req.CustomerId)
            .Select(customer => new { customer.OwnerUserId })
            .SingleOrDefaultAsync(ct);
        if (customer is null)
        {
            throw new ContractValidationException($"Khách hàng #{req.CustomerId} không tồn tại.");
        }
        if (RequiresSignedCustomer(req.Status))
            await EnsureCustomerReadyForSignatureAsync(req.CustomerId, ct);

        if (req.OpportunityId.HasValue)
        {
            var opportunityCustomerId = await db.Opportunities.AsNoTracking()
                .Where(opportunity => opportunity.Id == req.OpportunityId.Value)
                .Select(opportunity => (int?)opportunity.CustomerId)
                .SingleOrDefaultAsync(ct);
            if (!opportunityCustomerId.HasValue)
            {
                throw new ContractValidationException($"Cơ hội #{req.OpportunityId} không tồn tại.");
            }
            if (opportunityCustomerId.Value != req.CustomerId)
            {
                throw new ContractValidationException("Cơ hội đã chọn không thuộc khách hàng của hợp đồng.");
            }
        }

        if (req.QuoteId.HasValue)
        {
            var quoteOpportunity = await db.Quotes.AsNoTracking()
                .Where(quote => quote.Id == req.QuoteId.Value)
                .Select(quote => new { quote.OpportunityId, quote.CustomerId })
                .SingleOrDefaultAsync(ct);
            if (quoteOpportunity is null)
            {
                throw new ContractValidationException($"Báo giá #{req.QuoteId} không tồn tại.");
            }
            if (quoteOpportunity.CustomerId != req.CustomerId)
            {
                throw new ContractValidationException("Báo giá đã chọn không thuộc khách hàng của hợp đồng.");
            }
            if (req.OpportunityId.HasValue && quoteOpportunity.OpportunityId != req.OpportunityId.Value)
            {
                throw new ContractValidationException("Báo giá đã chọn không thuộc cơ hội của hợp đồng.");
            }
        }

        ValidateContractDates(req.Status, req.SignedDate, req.StartDate, req.EndDate);
        return customer.OwnerUserId;
    }

    private static void ValidateContractDates(
        ContractStatus status,
        DateTime? signedDate,
        DateTime? startDate,
        DateTime? endDate)
    {
        if (RequiresSignedCustomer(status) && !signedDate.HasValue)
        {
            throw new ContractValidationException(
                "Ngày ký là bắt buộc khi Hợp đồng đã ký hoặc đang thực hiện.");
        }
        if (signedDate.HasValue && startDate.HasValue && startDate.Value.Date < signedDate.Value.Date)
        {
            throw new ContractValidationException("Ngày bắt đầu phải cùng hoặc sau ngày ký.");
        }
        if (startDate.HasValue && endDate.HasValue && endDate.Value.Date < startDate.Value.Date)
        {
            throw new ContractValidationException("Ngày kết thúc phải cùng hoặc sau ngày bắt đầu.");
        }
    }

    private Task EnsureCustomerReadyForSignatureAsync(int customerId, CancellationToken ct) =>
        EnsureCustomerReadyAsync(db, customerId, "Chưa ký được Hợp đồng", "ký lại", ct);

    /// <summary>
    /// A company customer needs its tax ID and a legal representative before a contract goes out for
    /// review or is signed, so the gap shows when the sender starts and not after the approvals.
    /// </summary>
    internal static async Task EnsureCustomerReadyAsync(
        AppDbContext db, int customerId, string refusal, string retry, CancellationToken ct)
    {
        var customer = await db.Customers.AsNoTracking()
            .Where(item => item.Id == customerId)
            .Select(item => new
            {
                item.Name,
                item.Type,
                item.TaxId,
                HasLegalRepresentative = item.Contacts.Any(contact =>
                    contact.IsLegalRepresentative),
            })
            .SingleAsync(ct);
        if (customer.Type != CustomerType.Company) return;
        // Company prospects may be saved without these; they are required only to sign.
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(customer.TaxId)) missing.Add("mã số thuế");
        if (!customer.HasLegalRepresentative) missing.Add("người đại diện theo pháp luật");
        if (missing.Count > 0)
            throw new ContractValidationException(
                $"{refusal}: khách hàng {customer.Name} còn thiếu {string.Join(" và ", missing)}. " +
                $"Bổ sung tại trang Khách hàng (Sửa thông tin) rồi {retry}.",
                "CONTRACT_CUSTOMER_NOT_READY");
    }

    private static bool RequiresSignedCustomer(ContractStatus status) => ContractStatuses.Signed.Contains(status);

    private async Task ValidateClassificationAsync(
        UpsertContractRequest request,
        int? currentVendorId,
        CancellationToken ct)
    {
        if (request.Type == ContractType.Unclassified)
        {
            throw new ContractValidationException("Loại Hợp đồng là bắt buộc.");
        }
        if (request.WarrantyMonths.HasValue && request.Direction != ContractDirection.Upstream)
        {
            throw new ContractValidationException(
                "Số tháng bảo hành chỉ áp dụng cho Hợp đồng đầu ra. Hãy để trống ô này.");
        }

        if (request.Direction == ContractDirection.Upstream)
        {
            if (request.VendorId.HasValue)
            {
                throw new ContractValidationException(
                    "Hợp đồng đầu ra không được chọn đối tác nhà cung cấp/thầu phụ.");
            }
            if (request.Type is ContractType.Supply or ContractType.Subcontract)
            {
                throw new ContractValidationException(
                    "Loại Cung ứng/Thầu phụ chỉ áp dụng cho Hợp đồng đầu vào.");
            }
            return;
        }

        if (request.Type is not (ContractType.Supply or ContractType.Subcontract))
        {
            throw new ContractValidationException(
                "Hợp đồng đầu vào phải có loại Cung ứng hoặc Thầu phụ.");
        }
        if (request.QuoteId.HasValue)
        {
            throw new ContractValidationException(
                "Hợp đồng đầu vào không được gắn Báo giá khách hàng; hãy dùng chứng từ Cung ứng phù hợp.");
        }
        if (!request.VendorId.HasValue)
        {
            throw new ContractValidationException(
                "Đối tác là bắt buộc cho Hợp đồng đầu vào.");
        }

        var vendor = await db.Vendors.AsNoTracking()
            .Where(item => item.Id == request.VendorId.Value)
            .Select(item => new { item.VendorType, item.IsActive, item.ApprovedAt })
            .SingleOrDefaultAsync(ct);
        if (vendor is null || !vendor.IsActive)
        {
            throw new ContractValidationException(
                "Đối tác không tồn tại hoặc đã ngừng hoạt động.");
        }
        // Only a new choice needs approval, so a contract already signed stays editable after a revoke.
        if (vendor.ApprovedAt is null && request.VendorId != currentVendorId)
        {
            throw new ContractValidationException(
                "Đối tác chưa có trong danh sách được duyệt. Hãy chọn đối tác đã duyệt, hoặc nhờ người có quyền Duyệt nhà cung cấp duyệt tại trang Nhà cung cấp.",
                "CONTRACT_VENDOR_NOT_APPROVED");
        }
        if (request.Type == ContractType.Supply &&
            vendor.VendorType is not (VendorType.Supplier or VendorType.Both))
        {
            throw new ContractValidationException(
                "Đối tác không được phân loại là Nhà cung cấp.");
        }
        if (request.Type == ContractType.Subcontract &&
            vendor.VendorType is not (VendorType.SubContractor or VendorType.Both))
        {
            throw new ContractValidationException(
                "Đối tác không được phân loại là Thầu phụ.");
        }
    }

    private async Task<bool> NumberExistsAsync(string number, int? excludeId, CancellationToken ct) =>
        await db.Contracts.AsNoTracking()
            .AnyAsync(c => c.ContractNumber == number && (excludeId == null || c.Id != excludeId), ct);

    internal static CrmConcurrencyException ContractProjectChanged() =>
        new("Dự án của hợp đồng đã thay đổi. Tải lại rồi chọn lại Dự án.");

    private sealed record ContractProjectLink(
        int? ProjectId, int? ProjectCustomerId, int? OpportunityId, int? OpportunityProjectId, int? QuoteProjectId);

    // Read the same links before taking locks and again under them, without changing the request.
    private async Task<ContractProjectLink> ReadProjectLinkAsync(
        UpsertContractRequest request, int? existingProjectId, CancellationToken ct)
    {
        var quote = request.QuoteId is int quoteId
            ? await db.Quotes.AsNoTracking().Where(item => item.Id == quoteId)
                .Select(item => new { item.OpportunityId, item.OperationalProjectId }).SingleOrDefaultAsync(ct)
            : null;
        var opportunityId = request.OpportunityId ?? quote?.OpportunityId;
        var opportunityProjectId = opportunityId is int id
            ? await db.Opportunities.AsNoTracking().Where(item => item.Id == id)
                .Select(item => item.OperationalProjectId).SingleOrDefaultAsync(ct)
            : null;
        var quoteProjectId = quote?.OperationalProjectId;
        var selectedId = request.OperationalProjectId ?? opportunityProjectId ?? quoteProjectId ?? existingProjectId;
        if (selectedId is int projectId)
        {
            var customerId = await db.OperationalProjects.AsNoTracking().Where(item => item.Id == projectId)
                .Select(item => (int?)item.CustomerId).SingleOrDefaultAsync(ct);
            return new(selectedId, customerId, opportunityId, opportunityProjectId, quoteProjectId);
        }

        var customerProjectIds = await db.OperationalProjects.AsNoTracking()
            .Where(item => item.CustomerId == request.CustomerId)
            .OrderBy(item => item.Id).Select(item => item.Id).Take(2).ToListAsync(ct);
        return new(customerProjectIds.Count == 1 ? customerProjectIds[0] : null,
            request.CustomerId, opportunityId, opportunityProjectId, quoteProjectId);
    }

    private async Task EnsureDownstreamProjectAccessAsync(int userId, int? projectId, CancellationToken ct)
    {
        if (projectId is not int id || projectAccess is null || !await projectAccess.CanViewOperationalProjectAsync(userId, id, ct))
            throw ContractLinkAccessException.Project();
    }

    private async Task EnsureMayJoinProjectAsync(int? projectId, int? previousProjectId, CancellationToken ct)
    {
        if (projectId is int target && target != previousProjectId &&
            await ProjectMutationLock.CancelledCodeAsync(db, target, ct) is { } code)
            throw ProjectCancelledException.Contract(code);
    }

    private static int? ResolveOperationalProjectId(UpsertContractRequest request, ContractProjectLink link)
    {
        if (link.OpportunityProjectId.HasValue && link.QuoteProjectId.HasValue &&
            link.OpportunityProjectId != link.QuoteProjectId)
            throw new ContractValidationException("Cơ hội và Báo giá đang thuộc hai Dự án khác nhau.");

        var inheritedId = link.OpportunityProjectId ?? link.QuoteProjectId;
        if (request.OperationalProjectId.HasValue && inheritedId.HasValue && request.OperationalProjectId != inheritedId)
            throw new ContractValidationException("Hợp đồng, Cơ hội và Báo giá phải thuộc cùng một Dự án.");

        if (link.ProjectId is not int projectId)
            throw new ContractValidationException("Dự án là bắt buộc cho Hợp đồng.");
        if (!link.ProjectCustomerId.HasValue)
            throw new ContractValidationException($"Dự án {projectId} không tồn tại.");
        if (link.ProjectCustomerId != request.CustomerId)
            throw new ContractValidationException("Hợp đồng và Dự án phải thuộc cùng một Khách hàng.");
        return projectId;
    }

    private async Task<string> GenerateNumberAsync(int year, CancellationToken ct)
    {
        var prefix = $"HD-{year}-";

        // Numbers can also be typed by hand with any suffix, and a non-numeric one
        // sorts above the generated ones — "HD-2026-MUS" beats "HD-2026-0005" as a
        // string. Taking only the top row meant a single such contract made the
        // parse fail, reset the sequence to 1, and collide with whoever already
        // held 0001. So read every candidate and pick the highest that parses.
        var numbers = await db.Contracts
            .AsNoTracking()
            .Where(c => c.ContractNumber.StartsWith(prefix))
            .Select(c => c.ContractNumber)
            .ToListAsync(ct);

        var highestSeq = numbers
            .Select(number => number[prefix.Length..])
            .Select(tail => int.TryParse(tail, out var seq) ? seq : 0)
            .DefaultIfEmpty(0)
            .Max();

        return $"{prefix}{highestSeq + 1:0000}";
    }

    private async Task AcquireNumberAllocationLockAsync(int year, CancellationToken ct)
    {
        if (!db.Database.IsSqlServer()) return;

        var resource = $"contracts:number:{year}";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result = sp_getapplock
                @Resource = {resource},
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = 10000;
            IF @result < 0
                THROW 51000, 'Unable to allocate a contract number.', 1;
            """, ct);
    }

    private static ContractValidationException PaidNeedsReceipt() =>
        new("Hãy ghi hoặc đảo khoản thu để cập nhật trạng thái Đã thanh toán.", "MILESTONE_PAID_NEEDS_RECEIPT");

    private async Task CheckPaidAsync(List<ContractPaymentMilestoneRequest> milestones, ContractDirection direction,
        int? contractId, CancellationToken ct)
    {
        if (direction != ContractDirection.Upstream) return;
        var paid = milestones.Where(m => m.Status == PaymentMilestoneStatus.Paid).ToList();
        if (paid.Count == 0) return;
        if (contractId == null || paid.Any(m => !m.Id.HasValue)) throw PaidNeedsReceipt();
        var existing = await db.ContractPaymentMilestones.AsNoTracking()
            .Where(m => m.ContractId == contractId && m.Status == PaymentMilestoneStatus.Paid)
            .Select(m => m.Id).ToListAsync(ct);
        if (paid.Any(m => !existing.Contains(m.Id!.Value))) throw PaidNeedsReceipt();
    }

    private static void ValidatePaymentMilestones(List<ContractPaymentMilestoneRequest> milestones, ContractDirection direction)
    {
        if (milestones.Count == 0) return;

        // M-05: a design stage opens at most one customer milestone (the customer pays for design).
        var staged = milestones.Where(m => m.OpensOnDesignStage.HasValue).ToList();
        if (staged.Any(m => !Enum.IsDefined(m.OpensOnDesignStage!.Value)))
            throw new ContractValidationException("Giai đoạn thiết kế mở đợt thu không hợp lệ.", "MILESTONE_DESIGN_STAGE_INVALID");
        if (staged.Count > 0 && direction != ContractDirection.Upstream)
            throw new ContractValidationException(
                "Chỉ đợt thu của hợp đồng với khách hàng mới gắn được với nghiệm thu thiết kế (BB-02).",
                "MILESTONE_DESIGN_STAGE_INVALID");
        if (staged.GroupBy(m => m.OpensOnDesignStage).Any(group => group.Count() > 1))
            throw new ContractValidationException(
                "Mỗi giai đoạn thiết kế chỉ mở một đợt thu. Bỏ chọn giai đoạn ở các đợt trùng.",
                "MILESTONE_DESIGN_STAGE_DUPLICATE");

        var orderSet = new HashSet<int>();
        foreach (var m in milestones)
        {
            ValidateActualPaymentDate(m.Status, m.ActualPaymentDate);
            if (m.Status != PaymentMilestoneStatus.Pending && !m.ResponsibleAccountantUserId.HasValue)
            {
                throw new ContractValidationException(
                    "Phải gán kế toán phụ trách cho mốc đã yêu cầu hoặc đã thanh toán.");
            }
            if (!orderSet.Add(m.Order))
            {
                throw new ContractValidationException(
                    $"Duplicate payment milestone order '{m.Order}'.");
            }
        }

        var sum = milestones.Sum(m => m.PercentValue);
        // Guard against float-drift when the caller composed decimals from
        // JavaScript number arithmetic. Anything outside a 0.01 window is a
        // real business error.
        if (Math.Abs(sum - 100m) > 0.01m)
        {
            throw new ContractValidationException(
                $"Payment milestones must sum to 100% (got {sum}).");
        }
    }

    private static void EnsureNewMilestonesArePending(IEnumerable<ContractPaymentMilestoneRequest> milestones)
    {
        if (milestones.Any(item => item.Id.HasValue || item.Status != PaymentMilestoneStatus.Pending ||
                item.RequestedAt.HasValue || item.ActualPaymentDate.HasValue))
        {
            throw new ContractValidationException(
                "Mốc thanh toán mới phải ở trạng thái Chờ. Hãy cập nhật trạng thái sau khi tạo Hợp đồng.");
        }
    }

    private async Task ValidateMilestoneAccountantsAsync(
        IEnumerable<ContractPaymentMilestoneRequest> milestones,
        CancellationToken ct)
    {
        var accountantIds = milestones
            .Where(item => item.ResponsibleAccountantUserId.HasValue)
            .Select(item => item.ResponsibleAccountantUserId!.Value)
            .Distinct()
            .ToList();
        if (accountantIds.Count == 0) return;
        if (await CountAccountantsAsync(accountantIds, ct) != accountantIds.Count)
        {
            throw new ContractValidationException(
                "Một hoặc nhiều kế toán phụ trách không tồn tại, không còn hoạt động hoặc chưa được cấp quyền làm kế toán phụ trách.");
        }
    }

    private async Task<int> CountAccountantsAsync(IReadOnlyCollection<int> userIds, CancellationToken ct) =>
        permissions is null
            ? 0
            : (await permissions.FilterByRolePermissionAsync(userIds, FinanceService.AccountantPermission, ct)).Count;

    private static void ValidateActualPaymentDate(
        PaymentMilestoneStatus status,
        DateTime? actualPaymentDate)
    {
        if (status == PaymentMilestoneStatus.Paid && actualPaymentDate is null)
        {
            throw new ContractValidationException(
                "Ngày thanh toán thực tế là bắt buộc khi mốc ở trạng thái Đã thanh toán, ví dụ 30/08/2026.");
        }
    }

    private async Task ReplaceMilestonesAsync(
        int contractId, List<ContractPaymentMilestoneRequest> milestones, CancellationToken ct)
    {
        // Drop existing rows and re-insert. The write set is expected to be
        // small (typically ≤ 8 milestones), so avoiding a diff-and-patch keeps
        // the code simpler than trying to preserve ids across a re-order.
        var existing = await db.ContractPaymentMilestones
            .Where(m => m.ContractId == contractId)
            .ToListAsync(ct);
        if (existing.Count > 0)
        {
            db.ContractPaymentMilestones.RemoveRange(existing);
        }

        // Normalise the input: strip empties and re-number Order to be
        // contiguous 1..N based on the caller's supplied ordering.
        var normalised = milestones
            .OrderBy(m => m.Order)
            .Select((m, idx) => new ContractPaymentMilestone
            {
                ContractId = contractId,
                Order = idx + 1,
                Name = m.Name.Trim(),
                PercentValue = m.PercentValue,
                DueDate = m.DueDate,
                ActualPaymentDate = m.Status == PaymentMilestoneStatus.Paid
                    ? m.ActualPaymentDate!.Value.Date
                    : null,
                ResponsibleAccountantUserId = m.ResponsibleAccountantUserId,
                RequestedAt = m.Status == PaymentMilestoneStatus.Requested
                    ? m.RequestedAt ?? DateTime.UtcNow
                    : m.RequestedAt,
                Status = m.Status,
                Note = string.IsNullOrWhiteSpace(m.Note) ? null : m.Note.Trim(),
                OpensOnDesignStage = m.OpensOnDesignStage,
            })
            .ToList();
        if (normalised.Count > 0)
        {
            db.ContractPaymentMilestones.AddRange(normalised);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Unsent payment demands quote figures that just changed; the worker creates them again.</summary>
    internal static async Task DiscardUnsentDemandsAsync(AppDbContext db, int contractId, CancellationToken ct) =>
        db.PaymentDemandDocuments.RemoveRange(await db.PaymentDemandDocuments
            .Where(item => item.Milestone.ContractId == contractId && item.SentDate == null)
            .ToListAsync(ct));

    private async Task SynchronizeMilestonesAsync(
        int contractId, List<ContractPaymentMilestoneRequest> milestones, CancellationToken ct)
    {
        var existing = await db.ContractPaymentMilestones
            .Where(item => item.ContractId == contractId)
            .ToListAsync(ct);
        var existingById = existing.ToDictionary(item => item.Id);
        var suppliedIds = milestones.Where(item => item.Id.HasValue)
            .Select(item => item.Id!.Value).ToList();

        if (suppliedIds.Count != suppliedIds.Distinct().Count() ||
            suppliedIds.Any(id => !existingById.ContainsKey(id)))
        {
            throw new ContractValidationException(
                "Lịch thanh toán chứa mốc trùng lặp hoặc không thuộc Hợp đồng này.");
        }

        var removed = existing.Where(item => !suppliedIds.Contains(item.Id)).ToList();
        var removedIds = removed.Select(item => item.Id).ToList();
        var receiptLocks = await db.ContractReceipts.AsNoTracking()
            .Where(x => x.Milestone.ContractId == contractId)
            .Select(x => new { x.ContractPaymentMilestoneId, x.ReversedOn }).ToListAsync(ct);
        if (receiptLocks.Any(x => removedIds.Contains(x.ContractPaymentMilestoneId)))
            throw new ContractValidationException("Đợt có lịch sử thu. Hãy giữ đợt trong lịch.", "RECEIPT_MILESTONE_LOCKED");
        if (removed.Any(item => item.Status != PaymentMilestoneStatus.Pending) ||
            await db.PaymentRequests.AsNoTracking().AnyAsync(
                item => item.ContractPaymentMilestoneId.HasValue &&
                    removedIds.Contains(item.ContractPaymentMilestoneId.Value), ct) ||
            await db.ContractPaymentMilestoneEvents.AsNoTracking().AnyAsync(
                item => removedIds.Contains(item.ContractPaymentMilestoneId), ct) ||
            await db.PaymentDemandDocuments.AsNoTracking().AnyAsync(
                item => removedIds.Contains(item.ContractPaymentMilestoneId) && item.SentDate != null, ct))
        {
            throw new ContractValidationException(
                "Không thể xóa mốc đã xử lý hoặc đang được đề nghị thanh toán tham chiếu.");
        }

        foreach (var request in milestones)
        {
            if (!request.Id.HasValue)
            {
                EnsureNewMilestonesArePending([request]);
                continue;
            }

            var persisted = existingById[request.Id.Value];
            if (request.PercentValue != persisted.PercentValue &&
                receiptLocks.Any(x => x.ContractPaymentMilestoneId == persisted.Id && x.ReversedOn == null))
                throw new ContractValidationException("Đợt đã thu tiền. Hãy giữ nguyên tỷ lệ.", "RECEIPT_PERCENT_LOCKED");
            if (request.Status != persisted.Status ||
                request.ResponsibleAccountantUserId != persisted.ResponsibleAccountantUserId ||
                request.RequestedAt != persisted.RequestedAt ||
                request.ActualPaymentDate?.Date != persisted.ActualPaymentDate?.Date)
            {
                throw new ContractValidationException(
                    "Không được đổi trạng thái hoặc thông tin xử lý mốc qua chỉnh sửa lịch. Hãy dùng thao tác cập nhật trạng thái mốc.");
            }
            if (persisted.OpenedAt.HasValue && request.OpensOnDesignStage != persisted.OpensOnDesignStage)
                throw new ContractValidationException(
                    $"Đợt \"{persisted.Name}\" đã được mở theo biên bản nghiệm thu thiết kế nên không đổi giai đoạn được.",
                    "MILESTONE_DESIGN_STAGE_LOCKED");
        }

        if (removed.Count > 0 || milestones.Any(request => !request.Id.HasValue ||
                (request.Order != existingById[request.Id.Value].Order ||
                 request.PercentValue != existingById[request.Id.Value].PercentValue ||
                 request.DueDate?.Date != existingById[request.Id.Value].DueDate?.Date ||
                 request.OpensOnDesignStage != existingById[request.Id.Value].OpensOnDesignStage)))
        {
            await DiscardUnsentDemandsAsync(db, contractId, ct);
        }
        db.ContractPaymentMilestones.RemoveRange(removed);
        foreach (var persisted in existing.Except(removed))
        {
            persisted.Order = -persisted.Id;
        }
        await db.SaveChangesAsync(ct);

        foreach (var request in milestones.OrderBy(item => item.Order))
        {
            if (request.Id.HasValue)
            {
                var persisted = existingById[request.Id.Value];
                persisted.Order = request.Order;
                persisted.Name = request.Name.Trim();
                persisted.PercentValue = request.PercentValue;
                if (persisted.DueDate?.Date != request.DueDate?.Date)
                {
                    persisted.DueNotificationSentAt = null;
                }
                persisted.DueDate = request.DueDate;
                persisted.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
                persisted.OpensOnDesignStage = request.OpensOnDesignStage;
                persisted.UpdatedAt = DateTime.UtcNow;
            }
            else
            {
                db.ContractPaymentMilestones.Add(new ContractPaymentMilestone
                {
                    ContractId = contractId,
                    Order = request.Order,
                    Name = request.Name.Trim(),
                    PercentValue = request.PercentValue,
                    DueDate = request.DueDate,
                    ResponsibleAccountantUserId = request.ResponsibleAccountantUserId,
                    Status = PaymentMilestoneStatus.Pending,
                    Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
                    OpensOnDesignStage = request.OpensOnDesignStage,
                });
            }
        }
        await db.SaveChangesAsync(ct);
    }

    private static ContractResponse MapToResponse(
        Contract entity,
        DateTime today,
        string? customerName,
        string? vendorCode,
        string? vendorName,
        string? opportunityTitle,
        string? quoteCode,
        string? ownerName,
        string? operationalProjectCode,
        string? operationalProjectName,
        IReadOnlyList<ContractPaymentMilestone>? milestones = null,
        decimal approvedVoTotal = 0m,
        bool hasSignedScan = false,
        int attachmentCount = 0,
        int appendixCount = 0,
        int? designProjectId = null,
        string? designProjectCode = null,
        string? designProjectName = null,
        DesignProjectStage? designProjectStage = null,
        DateTime? nextPaymentDueDate = null,
        decimal? nextPaymentAmount = null,
        decimal outstandingScheduledAmount = 0m,
        int overduePaymentMilestoneCount = 0,
        int overdueUnrequestedCount = 0,
        int? sourceTenderId = null,
        string? sourceTenderCode = null,
        string? sourceTenderName = null,
        bool sourceTenderArchived = false,
        bool customerArchived = false,
        ContractPhase? phase = null,
        DateOnly? warrantyEndsOn = null,
        bool gateSixNotApplicable = false)
    {
        // CurrentValue = base value + approved VO deltas. Milestone Amount
        // still divides the base <c>entity.Value</c> — % refer to the
        // signed contract before amendments; VO settlements happen out of
        // band per the ops flow.
        var currentValue = entity.Value + approvedVoTotal;
        var outstanding = milestones is null
            ? new Dictionary<int, decimal>()
            : CashRules.Outstanding(entity, milestones, CashRules.Cap(entity, approvedVoTotal));
        if (milestones is not null)
        {
            var unpaid = milestones.Where(m => m.Status != PaymentMilestoneStatus.Paid).ToList();
            var next = unpaid.Where(m => m.DueDate.HasValue)
                .OrderBy(m => m.DueDate)
                .ThenBy(m => m.Order)
                .FirstOrDefault();
            nextPaymentDueDate = next?.DueDate;
            nextPaymentAmount = next is null
                ? null
                : outstanding[next.Id];
            outstandingScheduledAmount = outstanding.Values.Sum();
            var upstream = entity.Direction == ContractDirection.Upstream;
            var receivable = PaymentDemandService.Receivable.Contains(entity.Status);
            var overdue = unpaid.Where(m => receivable && m.DueDate < today &&
                (!upstream || ((m.OpensOnDesignStage == null || m.OpenedAt != null) &&
                    outstanding[m.Id] > 0))).ToList();
            overduePaymentMilestoneCount = overdue.Count;
            overdueUnrequestedCount = upstream
                ? overdue.Count(m => m.Status == PaymentMilestoneStatus.Pending)
                : 0;
        }
        return new ContractResponse
        {
            Phase = phase,
            WarrantyEndsOn = warrantyEndsOn,
            GateSixNotApplicable = warrantyEndsOn is null && gateSixNotApplicable,
            Id = entity.Id,
            SourceContractId = entity.SourceContractId,
            ContinuationKind = entity.ContinuationKind,
            ContinuationReason = entity.ContinuationReason,
            ContractNumber = entity.ContractNumber,
            CustomerId = entity.CustomerId,
            CustomerName = customerName,
            CustomerArchived = customerArchived,
            Direction = entity.Direction,
            Type = entity.Type,
            VendorId = entity.VendorId,
            VendorCode = vendorCode,
            VendorName = vendorName,
            OperationalProjectId = entity.OperationalProjectId,
            OperationalProjectCode = operationalProjectCode,
            OperationalProjectName = operationalProjectName,
            OpportunityId = entity.OpportunityId,
            OpportunityTitle = opportunityTitle,
            SourceTenderId = sourceTenderId,
            SourceTenderCode = sourceTenderCode,
            SourceTenderArchived = sourceTenderArchived,
            SourceTenderName = sourceTenderName,
            QuoteId = entity.QuoteId,
            QuoteCode = quoteCode,
            DesignProjectId = designProjectId,
            DesignProjectCode = designProjectCode,
            DesignProjectName = designProjectName,
            // Converted here rather than in the query: the enum is stored via a
            // string conversion and ToString() does not translate to SQL.
            DesignProjectCurrentStage = designProjectStage?.ToString(),
            OwnerUserId = entity.OwnerUserId,
            OwnerName = ownerName,
            Status = entity.Status,
            ReviewSteps = QuoteApprovalChain.MapSteps(entity.ReviewStepsJson,
                entity.Status == ContractStatus.UnderReview, entity.ReviewStepIndex),
            ReviewStepIndex = entity.ReviewStepIndex,
            ReviewSubmittedByUserId = entity.ReviewSubmittedByUserId,
            SignedDate = entity.SignedDate,
            StartDate = entity.StartDate,
            EndDate = entity.EndDate,
            SettledDate = entity.SettledDate,
            SettlementValue = entity.SettlementValue,
            LiquidatedDate = entity.LiquidatedDate,
            Value = entity.Value,
            Currency = entity.Currency,
            ApprovedVoTotal = approvedVoTotal,
            CurrentValue = currentValue,
            NextPaymentDueDate = nextPaymentDueDate,
            NextPaymentAmount = nextPaymentAmount,
            OutstandingScheduledAmount = outstandingScheduledAmount,
            OverduePaymentMilestoneCount = overduePaymentMilestoneCount,
            OverdueUnrequestedCount = overdueUnrequestedCount,
            HasSignedScan = hasSignedScan,
            AttachmentCount = attachmentCount,
            AppendixCount = appendixCount,
            ScopeOfWork = entity.ScopeOfWork,
            Note = entity.Note,
            WarrantyMonths = entity.WarrantyMonths,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
            RowVersion = CrmConcurrency.Encode(entity.RowVersion),
            PaymentMilestones = (milestones ?? Array.Empty<ContractPaymentMilestone>())
                .OrderBy(m => m.Order)
                .Select(m => new ContractPaymentMilestoneResponse
                {
                    Id = m.Id,
                    Order = m.Order,
                    Name = m.Name,
                    PercentValue = m.PercentValue,
                    Amount = CashRules.Share(entity.Value, m.PercentValue, entity.Currency),
                    ReceivedAmount = CashRules.Received(m),
                    RemainingAmount = outstanding[m.Id],
                    DueDate = m.DueDate,
                    ActualPaymentDate = m.ActualPaymentDate,
                    ResponsibleAccountantUserId = m.ResponsibleAccountantUserId,
                    ResponsibleAccountantName = m.ResponsibleAccountant != null
                        ? m.ResponsibleAccountant.FullName ?? m.ResponsibleAccountant.Email
                        : null,
                    RequestedAt = m.RequestedAt,
                    Status = m.Status,
                    Note = m.Note,
                    OpensOnDesignStage = m.OpensOnDesignStage,
                    OpenedAt = m.OpenedAt,
                    CreatedAt = m.CreatedAt,
                    UpdatedAt = m.UpdatedAt,
                })
                .ToList(),
        };
    }
}
