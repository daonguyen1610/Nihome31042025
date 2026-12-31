using System.Globalization;
using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.HardDelete;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>
/// Thrown for expected business-rule violations in the Quote workflow —
/// invalid state transitions, missing FK references, RBAC gaps. Controller
/// converts these to HTTP 400/403.
/// </summary>
public class QuoteOperationException : Exception
{
    public QuoteOperationException(string message) : base(message) { }

    /// <param name="code">Stable code the client maps to a localized message.</param>
    /// <param name="parameters">Values the localized message needs (names, step numbers).</param>
    public QuoteOperationException(string message, string code, IReadOnlyDictionary<string, object> parameters, int status = 400)
        : base(message)
    {
        Code = code;
        Parameters = parameters;
        Status = status;
    }

    public int Status { get; } = 400;
    public string? Code { get; }
    public IReadOnlyDictionary<string, object>? Parameters { get; }

    public object ToResponse() => NihomeBackend.Infrastructure.CodedErrorBody.Create(Message, Code, Parameters);
}

/// <summary>
/// Quote (báo giá) service — CRUD, totals computation, versioning and
/// workflow state machine. Owner scoping mirrors <see cref="OpportunityService"/>:
/// <c>crm.quotes.view.all</c> unlocks cross-owner view/edit, otherwise callers
/// see + mutate only quotes they own.
///
/// State machine:
///   Draft ──Submit──▶ PendingApproval ──Approve──▶ Approved ──Send──▶ SentToCustomer
///     ▲                    │                                              │
///     └── RejectInternal ──┘                                              │
///                                                                        ├─▶ CustomerApproved (terminal)
///                                                                        ├─▶ Rejected         (terminal)
///                                                                        └─▶ Expired          (auto after the ValidUntil day ends)
///
/// Any non-terminal → Cancelled via Cancel action.
/// </summary>
public class QuoteService(
    AppDbContext db,
    INotificationService notifications,
    IQuoteSpreadsheetService quoteSpreadsheet,
    IEmailService emailService,
    IQuoteApprovalEmailService approvalEmails,
    ILogger<QuoteService> logger,
    ICrmHardDeletePlanService hardDeletePlans,
    IHardDeleteOperationService hardDeleteOperations,
    QuoteSendGate sendGate) : IQuoteService
{
    private const int MaxPageSize = 100;
    private const int DefaultValidityDays = 30;
    private const int ExpiringSoonDays = 3;
    private const decimal MaxMoney = 9_999_999_999_999_999.99m;
    private static readonly JsonSerializerOptions EvidenceJsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim QuoteCodeGate = new(1, 1);

    // ------------------------------ List / Get ------------------------------

    public async Task<QuoteListResponse> ListAsync(
        int callerUserId,
        bool canSeeAll,
        QuoteStatus? status = null,
        int? opportunityId = null,
        int? customerId = null,
        int? ownerUserId = null,
        DateTime? createdFrom = null,
        DateTime? createdTo = null,
        decimal? minValue = null,
        decimal? maxValue = null,
        string? search = null,
        int page = 1,
        int pageSize = 20,
        bool archived = false,
        CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 1;
        if (pageSize > MaxPageSize) pageSize = MaxPageSize;

        var (displayCurrency, usdVndRate) = await SystemCurrency.ResolveDisplayAsync(db, ct);
        var q = BuildFiltered(callerUserId, canSeeAll, status: null, opportunityId, customerId, ownerUserId,
            createdFrom, createdTo, minValue, maxValue, search, displayCurrency, usdVndRate, archived);

        // Quick views show what each would hold, so count before applying the chosen one.
        var statusCounts = await q.GroupBy(x => x.Status)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToListAsync(ct);
        if (status.HasValue) q = q.Where(x => x.Status == status.Value);

        var total = await q.CountAsync(ct);

        // Spec NIH-92: default sort ValidUntil ASC so soon-to-expire quotes surface first.
        var rows = await q
            .OrderBy(x => x.ValidUntil == null).ThenBy(x => x.ValidUntil)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                Quote = x,
                OpportunityName = x.Opportunity == null ? null : x.Opportunity.Name,
                CustomerName = x.Customer.Name,
                CustomerArchived = x.Customer.ArchivedAt != null,
                OwnerName = x.Owner != null ? x.Owner.FullName : null,
                ProjectName = x.OperationalProject == null ? null : x.OperationalProject.Name,
            })
            .ToListAsync(ct);

        var today = await TodayAsync(ct);
        return new QuoteListResponse
        {
            Total = total,
            StatusCounts = statusCounts.ToDictionary(row => row.Key.ToString(), row => row.Count),
            Page = page,
            PageSize = pageSize,
            Items = rows.Select(r => new QuoteListItemResponse
            {
                Id = r.Quote.Id,
                ArchivedAt = r.Quote.ArchivedAt,
                ArchiveReason = r.Quote.ArchiveReason,
                RestoreUntil = r.Quote.RestoreUntil,
                Code = r.Quote.Code,
                OpportunityId = r.Quote.OpportunityId,
                CustomerId = r.Quote.CustomerId,
                ProjectNameText = r.Quote.ProjectNameText,
                ProjectName = r.ProjectName,
                OpportunityName = r.OpportunityName,
                CustomerName = r.CustomerName,
                CustomerArchived = r.CustomerArchived,
                OperationalProjectId = r.Quote.OperationalProjectId,
                OwnerUserId = r.Quote.OwnerUserId,
                OwnerName = r.OwnerName,
                ApprovalApproverUserId = r.Quote.ApprovalApproverUserId,
                Version = r.Quote.Version,
                Method = r.Quote.Method.ToString(),
                Type = r.Quote.Type?.ToString(),
                Currency = r.Quote.Currency,
                GrandTotal = r.Quote.GrandTotal,
                Status = r.Quote.Status.ToString(),
                ValidUntil = r.Quote.ValidUntil,
                ExpiryReminderDays = r.Quote.ExpiryReminderDays,
                IsExpiringSoon = IsNonTerminal(r.Quote.Status)
                    && r.Quote.ValidUntil >= today
                    && r.Quote.ValidUntil < today.AddDays(ExpiringSoonDays + 1),
                UpdatedAt = r.Quote.UpdatedAt,
                RowVersion = CrmConcurrency.Encode(r.Quote.RowVersion),
            }).ToList(),
        };
    }

    public async Task<QuoteResponse?> GetAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var quote = await db.Quotes
            .AsNoTracking()
            .AsSplitQuery()
            .Include(q => q.Opportunity)
            .Include(q => q.Customer)
            .Include(q => q.OperationalProject)
            .Include(q => q.Owner)
            .Include(q => q.MaterialRateRevision).ThenInclude(revision => revision!.Catalog)
            .Include(q => q.ProjectBoqRevision)
            .Include(q => q.InputPriceOffer).ThenInclude(offer => offer!.Vendor)
            .Include(q => q.Items)
            .Include(q => q.ApprovalLogs).ThenInclude(l => l.By)
            .Include(q => q.ApprovalApprover)
            .FirstOrDefaultAsync(q => q.Id == id, ct);
        if (quote is null) return null;
        if (!canSeeAll && !await QuoteApprovalChain.CanReadAsync(db, id, quote.OwnerUserId,
                quote.ApprovalApproverUserId, callerUserId, ct))
            return null;
        var response = Map(quote, await TodayAsync(ct));
        var email = await db.ApprovalEmails.AsNoTracking()
            .Where(e => e.RefEntityType == QuoteApprovalEmailService.RefType && e.RefEntityId == id)
            .OrderByDescending(e => e.Id).Select(e => new { e.Status, e.SentAt }).FirstOrDefaultAsync(ct);
        response.ApprovalEmailStatus = email?.Status;
        response.ApprovalEmailSentAt = email?.SentAt;
        var contract = await db.Contracts.AsNoTracking()
            .Where(c => c.QuoteId == id && c.Status != ContractStatus.Cancelled)
            .OrderBy(c => c.Id).Select(c => new { c.Id, c.ContractNumber }).FirstOrDefaultAsync(ct);
        response.ContractId = contract?.Id;
        response.ContractNumber = contract?.ContractNumber;
        if (quote.Status == QuoteStatus.Approved && quote.OperationalProjectId.HasValue)
        {
            var financeReview = await LatestFinanceReviewAsync(quote.Id, quote.OperationalProjectId, ct);
            response.FinanceReviewApproved = financeReview is not null &&
                financeReview.PackageStatus != WorkPackageStatus.Cancelled &&
                financeReview.ReviewStatus == FinanceReviewStatus.Approved &&
                financeReview.ReviewedQuoteVersion == quote.Version;
        }
        return await WithApproverAvailabilityAsync(response, ct);
    }

    public Task<bool> HasFinanceReviewPackageAsync(int quoteId, CancellationToken ct = default) =>
        db.DepartmentWorkPackages.AsNoTracking().AnyAsync(package => package.SourceQuoteId == quoteId &&
            package.Purpose == WorkPackagePurpose.FinanceCommercialReview &&
            package.Status != WorkPackageStatus.Cancelled, ct);

    // Sales has no procurement permission, so the quote exposes the BOQ it may apply.
    public async Task<QuoteProjectBoqLookupResponse?> GetProjectBoqAsync(
        int id, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var quote = await db.Quotes.AsNoTracking().Where(q => q.Id == id)
            .Select(q => new { q.OperationalProjectId, q.OwnerUserId, q.ApprovalApproverUserId })
            .SingleOrDefaultAsync(ct);
        if (quote is null) return null;
        if (!canSeeAll && !await QuoteApprovalChain.CanReadAsync(db, id, quote.OwnerUserId,
                quote.ApprovalApproverUserId, callerUserId, ct))
            return null;
        if (!quote.OperationalProjectId.HasValue) return new QuoteProjectBoqLookupResponse();
        var latest = await ApprovedProjectBoqs(db, quote.OperationalProjectId.Value)
            .OrderByDescending(revision => revision.RevisionNumber)
            .Select(revision => new QuoteProjectBoqResponse
            {
                RevisionId = revision.Id,
                RevisionNumber = revision.RevisionNumber,
                Status = revision.Status.ToString(),
                Currency = revision.Currency,
                Total = revision.CostTotal,
                LineCount = revision.Lines.Count,
                ApprovedAt = revision.ApprovedAt,
                UpstreamContractNumber = revision.UpstreamContract != null ? revision.UpstreamContract.ContractNumber : null,
                SourceFileName = revision.SourceFileName,
                TemplateCode = revision.TemplateCode,
            }).FirstOrDefaultAsync(ct);
        return new QuoteProjectBoqLookupResponse { Latest = latest };
    }

    // ------------------------------ Create / Update ------------------------------

    private const string PickerMismatch = "QUOTE_OPPORTUNITY_SELECTION_MISMATCH";
    private const string PickerProjectRequired = "QUOTE_OPPORTUNITY_PROJECT_REQUIRED";
    private enum CreationBlock
    {
        OpportunityArchived,
        CustomerArchived,
        Lost,
        AlreadyWon,
        GateRequired,
        ProjectRequired,
    }

    private sealed class CreationCandidate
    {
        public required Opportunity Opportunity { get; init; }
        public required OperationalProject? Project { get; init; }
        public required CreationBlock? Block { get; init; }
    }

    private static IQueryable<CreationCandidate> CreationCandidates(AppDbContext db, IQueryable<Opportunity> opportunities) =>
        opportunities.Select(o => new CreationCandidate
        {
            Opportunity = o,
            Project = o.OperationalProject,
            Block = o.ArchivedAt != null ? CreationBlock.OpportunityArchived
                : o.Customer.ArchivedAt != null ? CreationBlock.CustomerArchived
                : o.Stage == OpportunityStage.Lost ? CreationBlock.Lost
                : o.Stage == OpportunityStage.Won && o.WonQuoteId != null ? CreationBlock.AlreadyWon
                : (o.Stage == OpportunityStage.Prospecting || o.Stage == OpportunityStage.Qualification) &&
                    !db.OpportunityAssessments.Any(a => a.OpportunityId == o.Id && a.Status == OpportunityAssessmentStatus.Approved)
                    ? CreationBlock.GateRequired
                : o.OperationalProject == null || o.OperationalProject.CustomerId != o.CustomerId
                    ? CreationBlock.ProjectRequired
                : null,
        });

    internal static IQueryable<int> EligibleOpportunityIds(AppDbContext db) =>
        CreationCandidates(db, db.Opportunities).Where(row => row.Block == null).Select(row => row.Opportunity.Id);

    private const int CustomerPickerSize = 50;

    private IQueryable<Customer> ReadableCustomers(int caller, bool canView, bool canSeeAll) =>
        db.Customers.AsNoTracking().Where(customer => customer.ArchivedAt == null && canView &&
            (canSeeAll || customer.OwnerUserId == caller));

    public async Task<QuoteCreationOptions> GetCreationOptionsAsync(
        int callerUserId, bool canSeeAll, bool canViewCustomers, bool canSeeAllCustomers,
        bool canManageOpportunities, int? customerId, int? projectId, int? opportunityId,
        Func<int, int?, Task<bool>> canOpenOpportunity, string? customerSearch, CancellationToken ct,
        QuoteMethod? method = null, IProjectAccessService? projectAccess = null,
        bool canViewOpportunities = false, bool canSeeAllOpportunities = false)
    {
        if (method == QuoteMethod.File && projectAccess is not null)
            return await GetFileCreationOptionsAsync(callerUserId, canViewCustomers, canSeeAllCustomers,
                customerId, projectId, opportunityId, canOpenOpportunity, customerSearch, projectAccess,
                canViewOpportunities, canSeeAllOpportunities, ct);

        var scoped = db.Opportunities.AsNoTracking()
            .Where(o => canSeeAll || o.OwnerUserId == callerUserId);
        var customers = db.Customers.AsNoTracking().Where(c => c.ArchivedAt == null &&
            (canViewCustomers && (canSeeAllCustomers || c.OwnerUserId == callerUserId) ||
                scoped.Any(o => o.CustomerId == c.Id && o.ArchivedAt == null)));

        var seed = opportunityId.HasValue
            ? await CreationCandidates(db, scoped.Where(o => o.Id == opportunityId))
                .Where(row => row.Block == null).SingleOrDefaultAsync(ct)
            : null;
        if (seed is not null)
        {
            customerId = seed.Opportunity.CustomerId;
            projectId = seed.Opportunity.OperationalProjectId;
        }

        IReadOnlyList<QuotePickerOption> customerOptions = !customerId.HasValue || opportunityId.HasValue
            ? await customers.Where(c => string.IsNullOrWhiteSpace(customerSearch) || c.Name.Contains(customerSearch.Trim()))
                .OrderBy(c => c.Name).ThenBy(c => c.Id).Take(CustomerPickerSize)
                .Select(c => new QuotePickerOption(c.Id, c.Name, null)).ToListAsync(ct)
            : [];
        if (!customerId.HasValue)
            return new(customerOptions, [], [], EmptyReason: opportunityId.HasValue ? "scope" : null);

        var customer = await customers.Where(c => c.Id == customerId)
            .Select(c => new QuotePickerOption(c.Id, c.Name, null)).SingleOrDefaultAsync(ct);
        if (customer is null) return new(customerOptions, [], [], EmptyReason: "scope");

        var rows = await CreationCandidates(db, scoped.Where(o => o.CustomerId == customer.Id))
            .OrderBy(row => row.Opportunity.Name).ThenBy(row => row.Opportunity.Id).ToListAsync(ct);
        var projects = rows.Where(row => row.Opportunity.ArchivedAt == null && row.Project?.CustomerId == customer.Id)
            .Select(row => new QuotePickerOption(row.Project!.Id, row.Project.Name, row.Project.Code))
            .Distinct().OrderBy(project => project.Name).ThenBy(project => project.Id).ToList();
        var matching = rows.Where(row => !projectId.HasValue || row.Opportunity.OperationalProjectId == projectId).ToList();
        var eligible = matching.Where(row => row.Block == null)
            .Select(row => new QuotePickerOpportunity(row.Opportunity.Id, row.Opportunity.Name,
                row.Project!.Id, row.Project.Name, row.Project.Code)).ToList();
        if (eligible.Count > 0)
            return new(customerOptions, projects, eligible, customer);

        foreach (var (block, reason) in new[]
        {
            (CreationBlock.GateRequired, "gateRequired"),
            (CreationBlock.ProjectRequired, "projectRequired"),
        })
        {
            var blocked = matching.Where(row => row.Block == block).ToList();
            if (blocked.Count == 0) continue;
            var links = new List<QuotePickerBlocker>();
            foreach (var row in blocked)
                if (await canOpenOpportunity(row.Opportunity.Id, row.Opportunity.OwnerUserId))
                    links.Add(new(row.Opportunity.Id, row.Opportunity.Name));
            if (links.Count > 0) return new(customerOptions, projects, [], customer, reason, links);
        }

        if (rows.Count == 0 && !projectId.HasValue &&
            !await db.Opportunities.AnyAsync(o => o.CustomerId == customer.Id, ct))
            return new(customerOptions, projects, [], customer, "noOpportunity",
                CanCreateOpportunity: canManageOpportunities);

        return new(customerOptions, projects, [], customer, "scope", []);
    }

    private async Task<QuoteCreationOptions> GetFileCreationOptionsAsync(int caller, bool canViewCustomers,
        bool canSeeAllCustomers, int? customerId, int? projectId, int? opportunityId,
        Func<int, int?, Task<bool>> canOpenOpportunity, string? search, IProjectAccessService projectAccess,
        bool canViewOpportunities, bool canSeeAllOpportunities, CancellationToken ct)
    {
        var customers = ReadableCustomers(caller, canViewCustomers, canSeeAllCustomers);
        if (!customerId.HasValue && opportunityId.HasValue)
        {
            var seed = await db.Opportunities.AsNoTracking().Where(item => item.Id == opportunityId && item.ArchivedAt == null)
                .Select(item => new { item.Id, item.CustomerId, item.OwnerUserId }).SingleOrDefaultAsync(ct);
            if (seed is not null && await canOpenOpportunity(seed.Id, seed.OwnerUserId))
                customerId = seed.CustomerId;
        }

        IReadOnlyList<QuotePickerOption> options = !customerId.HasValue || opportunityId.HasValue
            ? await customers.Where(item => string.IsNullOrWhiteSpace(search) || item.Name.Contains(search.Trim()))
                .OrderBy(item => item.Name).ThenBy(item => item.Id).Take(CustomerPickerSize)
                .Select(item => new QuotePickerOption(item.Id, item.Name, null)).ToListAsync(ct)
            : [];
        if (!customerId.HasValue) return new(options, [], [], Warnings: []);

        var customer = await customers.Where(item => item.Id == customerId)
            .Select(item => new QuotePickerOption(item.Id, item.Name, null)).SingleOrDefaultAsync(ct);
        if (customer is null) return new(options, [], [], EmptyReason: "scope", Warnings: []);

        var projectIds = await projectAccess.GetViewableOperationalProjectIdsAsync(caller, ct);
        var projects = await ActiveFileQuoteProjects(db.OperationalProjects.AsNoTracking(), customer.Id)
            .Where(item => projectIds.Contains(item.Id))
            .OrderBy(item => item.Name).ThenBy(item => item.Id)
            .Select(item => new QuotePickerOption(item.Id, item.Name, item.Code)).ToListAsync(ct);
        HashSet<int> delegatedIds = canViewOpportunities && !canSeeAllOpportunities
            ? (await projectAccess.GetDelegatedRecordsAsync(caller, ct))
                .Where(entry => entry.Item.Source == PendingApprovalSources.OpportunityAssessment)
                .Select(entry => entry.Key).ToHashSet()
            : [];
        var opportunities = (await db.Opportunities.AsNoTracking()
            .Where(item => canViewOpportunities && item.CustomerId == customer.Id && item.ArchivedAt == null)
            .OrderBy(item => item.Name).ThenBy(item => item.Id)
            .Select(item => new
            {
                item.Id,
                item.Name,
                item.OwnerUserId,
                item.OperationalProjectId,
                item.Stage,
                Steps = db.OpportunityAssessments.Where(a => a.OpportunityId == item.Id)
                    .Select(a => a.StepsJson).FirstOrDefault(),
                Approved = db.OpportunityAssessments.Any(a => a.OpportunityId == item.Id &&
                    a.Status == OpportunityAssessmentStatus.Approved),
            }).ToListAsync(ct))
            .Where(item => canSeeAllOpportunities || item.OwnerUserId == caller || delegatedIds.Contains(item.Id) ||
                OpportunityAssessmentService.InChain(item.Steps, caller)).ToList();
        var eligible = new List<QuotePickerOpportunity>();
        foreach (var opportunity in opportunities)
        {
            var project = projects.Find(item => item.Id == opportunity.OperationalProjectId);
            if (opportunity.OperationalProjectId.HasValue && (project is null || projectId.HasValue && project.Id != projectId))
                continue;
            if (OpportunityAssessmentService.PassesGate(opportunity.Stage, opportunity.Approved))
                eligible.Add(new(opportunity.Id, opportunity.Name, project?.Id, project?.Name, project?.Code));
        }

        var hasOpenOpportunity = opportunities.Any(item => item.Stage is not (OpportunityStage.Lost or OpportunityStage.Won));
        IReadOnlyList<QuoteCreationWarning> warnings = hasOpenOpportunity && !eligible.Any(item => item.Id == opportunityId)
            ? [new("QUOTE_OPEN_OPPORTUNITY_NOT_SELECTED", "opportunityId")] : [];
        return new(options, projects, eligible, customer, Warnings: warnings);
    }

    public async Task<QuoteResponse> CreateAsync(
        CreateQuoteRequest request,
        int callerUserId,
        bool canManage,
        CancellationToken ct = default,
        bool canSeeAll = false,
        bool canOverrideRate = false)
    {
        if (!canManage) throw new QuoteOperationException("Không có quyền tạo báo giá.");
        request.Items ??= new List<QuoteItemInput>();
        if (request.Method.HasValue && (!Enum.IsDefined(request.Method.Value) || request.Method == QuoteMethod.File))
            throw new QuoteOperationException("Phương thức báo giá không hợp lệ.");
        EnsureQuoteType(request.Type);
        if (request.DraftOnly && (request.Method.HasValue || request.AreaSqm.HasValue || request.UnitPricePerSqm.HasValue ||
            request.MaterialRateCatalogId.HasValue || request.InputPriceOfferId.HasValue ||
            request.PricingEffectiveDate.HasValue || !string.IsNullOrWhiteSpace(request.RateOverrideReason) ||
            !string.IsNullOrWhiteSpace(request.PackageDescription) || request.Items.Count > 0 ||
            request.DiscountPercent != 0 || (request.VatPercent ?? 8m) != 8m))
            throw new QuoteOperationException("Báo giá mới chỉ nhận thông tin cơ bản; hãy yêu cầu giá đầu vào trước khi lập giá đầu ra.");

        var today = await TodayAsync(ct);
        // Read before the transaction, so the customer is locked first, in the order archiving takes.
        var customerId = await db.Opportunities.AsNoTracking()
            .Where(o => o.Id == request.OpportunityId && (canSeeAll || o.OwnerUserId == callerUserId))
            .Select(o => (int?)o.CustomerId).SingleOrDefaultAsync(ct);
        using var codeGateLease = await AcquireQuoteCodeGateAsync(ct);
        await using IDbContextTransaction? transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        if (customerId is int lockedCustomerId)
            await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, lockedCustomerId, ct);
        await LockQuoteCodeAsync(today.Year, ct);
        var candidate = await CreationCandidates(db, ArchivedRecordGuard.Locked<Opportunity>(db)
            .Where(o => o.Id == request.OpportunityId && (canSeeAll || o.OwnerUserId == callerUserId)))
            .SingleOrDefaultAsync(ct)
            ?? throw new QuoteOperationException("Không tìm thấy Cơ hội trong phạm vi được phân công.");
        var opportunity = candidate.Opportunity;
        if (candidate.Block is CreationBlock.OpportunityArchived) RecordArchiving.EnsureActive(opportunity.ArchivedAt);
        CustomerArchivePolicy.EnsureCustomerActive(candidate.Block is CreationBlock.CustomerArchived);
        if (request.CustomerId.HasValue && request.CustomerId != opportunity.CustomerId ||
            request.OperationalProjectId.HasValue && request.OperationalProjectId != opportunity.OperationalProjectId)
            throw new QuoteOperationException("Cơ hội không khớp với khách hàng hoặc dự án đã chọn.",
                PickerMismatch, new Dictionary<string, object>());
        if (!canSeeAll && request.OwnerUserId.HasValue && request.OwnerUserId.Value != callerUserId)
            throw new QuoteOperationException("Bạn không có quyền gán báo giá cho người khác.");
        if (request.OwnerUserId.HasValue &&
            !await db.Users.AsNoTracking().AnyAsync(user => user.Id == request.OwnerUserId.Value && user.IsActive, ct))
            throw new QuoteOperationException($"Người phụ trách #{request.OwnerUserId} không tồn tại hoặc đã ngừng hoạt động.");

        if (candidate.Block is CreationBlock.Lost)
        {
            throw new QuoteOperationException(
                $"Cơ hội #{opportunity.Id} đã Thua nên không tạo được báo giá mới. Mở lại Cơ hội nếu khách hàng quay lại.");
        }
        if (candidate.Block is CreationBlock.AlreadyWon)
        {
            throw new QuoteOperationException(
                $"Cơ hội #{opportunity.Id} đã có báo giá thắng #{opportunity.WonQuoteId}.");
        }
        if (candidate.Block is CreationBlock.GateRequired)
        {
            throw new QuoteOperationException(OpportunityAssessmentService.GateRequiredMessage,
                OpportunityAssessmentService.GateRequiredCode, new Dictionary<string, object>());
        }
        if (candidate.Block is CreationBlock.ProjectRequired)
            throw new QuoteOperationException("Cơ hội phải gắn Dự án trước khi lập báo giá.",
                PickerProjectRequired, new Dictionary<string, object>());

        var now = DateTime.UtcNow;
        var method = request.Method ?? QuoteMethod.UnitCost;
        var rate = !request.DraftOnly && method == QuoteMethod.UnitCost
            ? await ResolveNewRateAsync(request.MaterialRateCatalogId, request.PricingEffectiveDate,
                request.UnitPricePerSqm, request.RateOverrideReason, callerUserId, canOverrideRate, ct)
            : null;
        if (method == QuoteMethod.Boq) RejectBoqLineSources(request.MaterialRateCatalogId, request.Items);
        var projectBoq = !request.DraftOnly && method == QuoteMethod.Boq
            ? await ResolveProjectBoqAsync(opportunity.OperationalProjectId, request.ProjectBoqRevisionId, null, ct)
            : null;
        var inputPriceOffer = await ResolveInputPriceOfferAsync(request.InputPriceOfferId, opportunity.OperationalProjectId, null, ct);
        var appliedUnitPrice = rate?.AppliedUnitPrice ?? request.UnitPricePerSqm;
        if (!request.DraftOnly)
            ValidateMethodPayload(method, request.AreaSqm, appliedUnitPrice,
                request.DiscountPercent, request.VatPercent ?? 8m);

        var ownerId = request.OwnerUserId ?? opportunity.OwnerUserId ?? callerUserId;
        var validUntil = request.ValidUntil ?? today.AddDays(DefaultValidityDays);
        if (validUntil < today)
        {
            throw new QuoteOperationException("Hạn hiệu lực không được nhỏ hơn hôm nay.");
        }

        var quote = new Quote
        {
            Code = await GenerateCodeAsync(today.Year, ct),
            OpportunityId = opportunity.Id,
            CustomerId = opportunity.CustomerId,
            OperationalProjectId = opportunity.OperationalProjectId,
            OwnerUserId = ownerId,
            Method = method,
            Type = request.Type,
            ExpectedCost = request.ExpectedCost,
            Version = 1,
            Currency = rate?.Currency ?? projectBoq?.Currency ?? await SystemCurrency.ResolveAsync(db, ct),
            AreaSqm = method == QuoteMethod.UnitCost ? request.AreaSqm : null,
            UnitPricePerSqm = method == QuoteMethod.UnitCost ? appliedUnitPrice : null,
            PackageDescription = method == QuoteMethod.UnitCost
                ? request.PackageDescription?.Trim()
                : null,
            MaterialRateRevisionId = rate?.Revision.Id,
            InputPriceOfferId = inputPriceOffer?.Id,
            InputPriceSnapshotJson = inputPriceOffer is null ? null : SerializeInputPriceOffer(inputPriceOffer),
            PricingEffectiveDate = rate?.EffectiveDate,
            CatalogUnitPricePerSqm = rate?.CatalogUnitPrice,
            RateSource = rate?.Source ?? QuoteRateSource.Override,
            RateOverrideReason = !request.DraftOnly && method == QuoteMethod.UnitCost && rate is null
                ? "Giá nhập trực tiếp theo quy trình hiện hành."
                : rate?.OverrideReason,
            RateOverrideByUserId = rate?.OverrideByUserId,
            RateOverrideAt = rate?.OverrideAt,
            DiscountPercent = request.DiscountPercent,
            VatPercent = request.VatPercent ?? 8m,
            ValidUntil = validUntil,
            ExpiryReminderDays = request.ExpiryReminderDays ?? ReminderDefaults.DaysBefore,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            Status = QuoteStatus.Draft,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };

        if (projectBoq is not null) ApplyProjectBoq(quote, projectBoq, request.BoqManualSubtotal);
        RecomputeTotals(quote);

        db.Quotes.Add(quote);
        db.QuoteApprovalLogs.Add(new QuoteApprovalLog
        {
            Quote = quote,
            Action = QuoteWorkflowAction.Create,
            FromStatus = null,
            ToStatus = QuoteStatus.Draft,
            ByUserId = callerUserId,
            CreatedAt = now,
        });
        await db.SaveChangesAsync(ct);

        if (opportunity.Stage is OpportunityStage.Won)
        {
            opportunity.WonQuoteId = quote.Id;
            opportunity.UpdatedAt = now;
            opportunity.UpdatedByUserId = callerUserId;
            await db.SaveChangesAsync(ct);
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }

        return (await GetAsync(quote.Id, callerUserId, canSeeAll: true, ct))!;
    }

    public async Task<QuoteResponse> CreateFileAsync(CreateFileQuoteRequest request, int callerUserId,
        bool canViewCustomers, bool canSeeAllCustomers, Func<int, int?, Task<bool>> canOpenOpportunity,
        IProjectAccessService projectAccess, IQuoteDocumentService documents, CancellationToken ct)
    {
        if (request.File is null || request.File.Length == 0)
            throw FileQuoteError("QUOTE_FILE_MAIN_REQUIRED", "file");

        var today = await TodayAsync(ct);
        using var codeGateLease = await AcquireQuoteCodeGateAsync(ct);
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, request.CustomerId, ct);
        if (!await ReadableCustomers(callerUserId, canViewCustomers, canSeeAllCustomers)
            .AnyAsync(customer => customer.Id == request.CustomerId, ct))
            throw FileQuoteError(PickerMismatch, "customerId");

        await LockQuoteCodeAsync(today.Year, ct);
        int? projectId = request.OperationalProjectId;
        if (request.OpportunityId is int opportunityId)
        {
            var opportunity = await ArchivedRecordGuard.Locked<Opportunity>(db)
                .SingleOrDefaultAsync(item => item.Id == opportunityId, ct);
            if (opportunity is null || opportunity.CustomerId != request.CustomerId ||
                !await canOpenOpportunity(opportunity.Id, opportunity.OwnerUserId))
                throw FileQuoteError(PickerMismatch, "opportunityId");
            RecordArchiving.EnsureActive(opportunity.ArchivedAt);
            if (!await OpportunityAssessmentService.PassedAsync(db, opportunityId, ct))
                throw new QuoteOperationException(OpportunityAssessmentService.GateRequiredMessage,
                    OpportunityAssessmentService.GateRequiredCode, new Dictionary<string, object>());
            if (opportunity.OperationalProjectId is int opportunityProjectId)
            {
                if (projectId.HasValue && projectId.Value != opportunityProjectId)
                    throw FileQuoteError(PickerMismatch, "operationalProjectId");
                projectId = opportunityProjectId;
            }
        }

        if (projectId is int selectedProjectId &&
            !await CanUseFileQuoteProjectAsync(selectedProjectId, request.CustomerId, callerUserId, projectAccess, ct))
            throw FileQuoteError(PickerMismatch, "operationalProjectId");

        EnsureQuoteType(request.Type);
        ValidateMethodPayload(QuoteMethod.File, null, null, 0m, request.VatPercent ?? 0m);
        var offer = await ResolveInputPriceOfferAsync(request.InputPriceOfferId, projectId, null, ct);

        var now = DateTime.UtcNow;
        var quote = new Quote
        {
            Code = await GenerateCodeAsync(today.Year, ct),
            CustomerId = request.CustomerId,
            OpportunityId = request.OpportunityId,
            OperationalProjectId = projectId,
            ProjectNameText = projectId is null && !string.IsNullOrWhiteSpace(request.ProjectNameText)
                ? request.ProjectNameText.Trim() : null,
            OwnerUserId = callerUserId,
            Method = QuoteMethod.File,
            Currency = await SystemCurrency.ResolveAsync(db, ct),
            Type = request.Type,
            Subtotal = RoundMoney(request.SubtotalBeforeTax ?? 0m),
            ExpectedCost = request.ExpectedCost is decimal cost ? RoundMoney(cost) : null,
            VatPercent = request.VatPercent ?? 0m,
            ValidUntil = request.ValidUntil?.Date,
            InputPriceOfferId = offer?.Id,
            InputPriceSnapshotJson = offer is null ? null : SerializeInputPriceOffer(offer),
            CreatedAt = now,
            UpdatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };
        RecomputeTotals(quote);
        var creation = new QuoteApprovalLog
        {
            Quote = quote,
            Action = QuoteWorkflowAction.Create,
            ToStatus = QuoteStatus.Draft,
            ByUserId = callerUserId,
            CreatedAt = now,
        };
        db.Quotes.Add(quote);
        db.QuoteApprovalLogs.Add(creation);
        QuoteDocumentResponse? uploaded = null;
        try
        {
            await db.SaveChangesAsync(ct);
            uploaded = await documents.UploadAsync(quote.Id, request.File, null, callerUserId,
                canSeeAll: false, ct, isMain: true);
            if (uploaded is null)
                throw FileQuoteError("QUOTE_FILE_MAIN_REQUIRED", "file");
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch
        {
            if (uploaded is not null) documents.DeleteQuoteFiles(quote.Id);
            if (transaction is null && !db.Database.IsRelational() && quote.Id != 0)
            {
                db.Remove(creation);
                db.Remove(quote);
                await db.SaveChangesAsync(CancellationToken.None);
            }
            throw;
        }
        return (await GetAsync(quote.Id, callerUserId, canSeeAll: false, ct))!;
    }

    public async Task<QuoteResponse?> LinkProjectAsync(int quoteId, LinkQuoteProjectRequest request, int callerUserId,
        bool canSeeAll, IProjectAccessService projectAccess, IQuoteDocumentService documents, CancellationToken ct)
    {
        await using var tx = await RecordArchiving.BeginSerializableAsync(db, ct);
        var quote = await ArchivedRecordGuard.Locked<Quote>(db).Include(item => item.Opportunity)
            .SingleOrDefaultAsync(item => item.Id == quoteId, ct);
        if (quote is null || !canSeeAll && quote.OwnerUserId != callerUserId) return null;
        RecordArchiving.EnsureActive(quote.ArchivedAt);
        CrmConcurrency.EnsureMatches(quote.RowVersion, request.RowVersion);
        var today = await TodayAsync(ct);
        if (quote.Method != QuoteMethod.File || quote.OperationalProjectId.HasValue ||
            (quote.Status != QuoteStatus.Draft && (quote.Status != QuoteStatus.Approved || !(quote.ValidUntil >= today))) ||
            (quote.Opportunity?.OperationalProjectId is int opportunityProjectId && opportunityProjectId != request.OperationalProjectId))
            throw FileQuoteError("QUOTE_LINK_PROJECT_INVALID", "operationalProjectId");

        await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, quote.CustomerId, ct);
        var projectId = request.OperationalProjectId;
        if (!await CanUseFileQuoteProjectAsync(projectId, quote.CustomerId, callerUserId, projectAccess, ct))
            throw FileQuoteError("QUOTE_LINK_PROJECT_INVALID", "operationalProjectId");

        var now = DateTime.UtcNow;
        quote.OperationalProjectId = projectId;
        quote.ProjectNameText = null;
        quote.UpdatedAt = now;
        quote.UpdatedByUserId = callerUserId;
        db.QuoteApprovalLogs.Add(new QuoteApprovalLog
        {
            QuoteId = quoteId,
            Action = QuoteWorkflowAction.LinkProject,
            FromStatus = quote.Status,
            ToStatus = quote.Status,
            ByUserId = callerUserId,
            CreatedAt = now,
        });
        await documents.StageProjectLinkAsync(quoteId, projectId, quote.CustomerId, callerUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return await GetAsync(quoteId, callerUserId, canSeeAll: true, ct);
    }

    public async Task<QuoteResponse?> UpdateAsync(
        int id,
        UpdateQuoteRequest request,
        int callerUserId,
        bool canManage,
        bool canSeeAll,
        CancellationToken ct = default,
        bool canOverrideRate = false)
    {
        if (!canManage) throw new QuoteOperationException("Không có quyền chỉnh sửa báo giá.");
        request.Items ??= new List<QuoteItemInput>();

        await using var tx = await RecordArchiving.BeginSerializableAsync(db, ct);
        var quote = await ArchivedRecordGuard.Locked<Quote>(db).Include(q => q.Items).FirstOrDefaultAsync(q => q.Id == id, ct);
        if (quote is null) return null;
        if (!canSeeAll && quote.OwnerUserId != callerUserId) return null;
        if (quote.Method == QuoteMethod.File)
        {
            if (await ApplyFileEditAsync(quote, request, callerUserId, canSeeAll, ct))
                await CrmConcurrency.SaveChangesAsync(db, ct);
            if (tx is not null) await tx.CommitAsync(ct);
            return await GetAsync(id, callerUserId, canSeeAll: true, ct);
        }

        RecordArchiving.EnsureActive(quote.ArchivedAt);
        CrmConcurrency.Apply(db, quote, request.RowVersion);

        if (quote.Status is QuoteStatus.Cancelled
            or QuoteStatus.Rejected
            or QuoteStatus.CustomerApproved)
        {
            throw new QuoteOperationException($"Báo giá đang ở trạng thái {quote.Status} — không thể chỉnh sửa.");
        }
        // What the approvers decide must not change under them.
        if (quote.Status == QuoteStatus.PendingApproval)
            throw new QuoteOperationException(
                "Báo giá đang chờ duyệt nên không sửa được. Người phụ trách rút báo giá về Nháp, sửa rồi gửi duyệt lại.",
                "QUOTE_PENDING_LOCKED", new Dictionary<string, object>());

        if (!canSeeAll && request.OwnerUserId.HasValue && request.OwnerUserId.Value != callerUserId)
        {
            throw new QuoteOperationException("Bạn không có quyền gán báo giá cho người khác.");
        }
        if (request.OwnerUserId.HasValue &&
            !await db.Users.AsNoTracking().AnyAsync(user => user.Id == request.OwnerUserId.Value && user.IsActive, ct))
            throw new QuoteOperationException($"Người phụ trách #{request.OwnerUserId} không tồn tại hoặc đã ngừng hoạt động.");

        var inputPriceOffer = await ResolveInputPriceOfferAsync(request.InputPriceOfferId, quote.OperationalProjectId, quote.Id, ct);
        var isBasicDraft = quote.Status == QuoteStatus.Draft && quote.GrandTotal == 0;
        // An approved project BOQ (uploaded and approved in the input-price work package) is itself
        // approved input pricing; ResolveProjectBoqAsync below accepts only the latest approved revision.
        var hasApprovedInput = inputPriceOffer is not null ||
            request.Method == QuoteMethod.Boq && request.ProjectBoqRevisionId.HasValue;
        if (request.Method.HasValue && (!Enum.IsDefined(request.Method.Value) || request.Method == QuoteMethod.File))
            throw new QuoteOperationException("Phương thức báo giá không hợp lệ.");
        EnsureQuoteType(request.Type);
        if (!isBasicDraft && request.Method.HasValue && request.Method.Value != quote.Method)
            throw new QuoteOperationException("Không thể đổi phương thức của báo giá đã lập giá đầu ra.");
        if (isBasicDraft && request.Method == QuoteMethod.Boq && !hasApprovedInput)
            throw new QuoteOperationException("Cần báo giá đầu vào hoặc BOQ dự án đã duyệt trước khi chọn phương thức báo giá đầu ra.");
        if (isBasicDraft && inputPriceOffer is not null && !request.Method.HasValue)
            throw new QuoteOperationException("Hãy chọn phương thức báo giá đầu ra.");
        var method = request.Method ?? quote.Method;
        if (isBasicDraft && !hasApprovedInput && request.Method != QuoteMethod.UnitCost &&
            (request.AreaSqm.HasValue || request.UnitPricePerSqm.HasValue ||
             request.MaterialRateCatalogId.HasValue || request.PricingEffectiveDate.HasValue ||
             !string.IsNullOrWhiteSpace(request.PackageDescription) ||
             !string.IsNullOrWhiteSpace(request.RateOverrideReason) ||
             request.Items.Count > 0 || request.DiscountPercent != 0 || (request.VatPercent ?? 8m) != 8m))
            throw new QuoteOperationException("Cần chọn báo giá đầu vào đã duyệt trước khi nhập giá đầu ra.");
        var rate = method == QuoteMethod.UnitCost && (!isBasicDraft || hasApprovedInput || request.Method == QuoteMethod.UnitCost)
            ? await ResolveUpdatedRateAsync(quote, request, callerUserId, canOverrideRate, ct)
            : null;
        if (method == QuoteMethod.Boq) RejectBoqLineSources(request.MaterialRateCatalogId, request.Items);
        var projectBoq = method == QuoteMethod.Boq && (!isBasicDraft || hasApprovedInput)
            ? await ResolveProjectBoqAsync(quote.OperationalProjectId, request.ProjectBoqRevisionId, quote.ProjectBoqRevisionId, ct)
            : null;
        // A kept-file BOQ has no lines; a changed typed price re-applies the BOQ the quote already uses, and it
        // must still be the latest approved BOQ. The value means nothing for a BOQ with lines. An out-of-range
        // value goes on to ApplyProjectBoq, which rejects it with its own code.
        var keptFileRepriced = projectBoq is null && method == QuoteMethod.Boq &&
            request.BoqManualSubtotal is { } typed &&
            (typed is <= 0m or > ProjectBoqTemplateCatalog.MaxKeptFileTotal || RoundMoney(typed) != quote.Subtotal) &&
            quote.ProjectBoqRevisionId.HasValue && quote.ProjectBoqRevisionId == request.ProjectBoqRevisionId &&
            await db.ProjectBoqRevisions.AnyAsync(revision => revision.Id == quote.ProjectBoqRevisionId &&
                revision.TemplateCode == ProjectBoqTemplateCatalog.OtherCode, ct);
        if (keptFileRepriced)
            projectBoq = await ResolveProjectBoqAsync(quote.OperationalProjectId, request.ProjectBoqRevisionId, null, ct);
        var appliedUnitPrice = rate?.AppliedUnitPrice ?? request.UnitPricePerSqm;
        var pricingCurrency = rate?.Currency ?? projectBoq?.Currency;
        if (!isBasicDraft || hasApprovedInput || request.Method == QuoteMethod.UnitCost)
            ValidateMethodPayload(method, request.AreaSqm, appliedUnitPrice,
                request.DiscountPercent, request.VatPercent ?? 8m);
        if (method == QuoteMethod.UnitCost) request.UnitPricePerSqm = appliedUnitPrice;

        var changes = DetectChanges(quote, request, method, keptFileRepriced);
        if (pricingCurrency is not null && quote.Currency != pricingCurrency)
        {
            changes = new QuoteChangeSet(Any: true, Material: true);
        }
        if (rate is not null && (quote.MaterialRateRevisionId != rate.Revision.Id ||
            quote.PricingEffectiveDate != rate.EffectiveDate ||
            quote.CatalogUnitPricePerSqm != rate.CatalogUnitPrice ||
            quote.RateSource != rate.Source ||
            quote.RateOverrideReason != rate.OverrideReason))
        {
            changes = new QuoteChangeSet(Any: true, Material: true);
        }
        if (quote.InputPriceOfferId != inputPriceOffer?.Id)
            changes = new QuoteChangeSet(Any: true, Material: true);

        // Return before touching the entity at all. Not merely to avoid a stray log:
        // the write path below calls QuoteItems.RemoveRange and rebuilds every BOQ
        // line, so an unchanged save would hand them all fresh ids and break
        // anything holding a reference to them.
        if (!changes.Any)
        {
            return await GetAsync(quote.Id, callerUserId, canSeeAll: true, ct);
        }

        var now = DateTime.UtcNow;

        // Spec NIH-84 & NIH-93: editing after Approved/Sent/... spawns a new version.
        // Snapshot the current row before mutating, then bump Version.
        var isPostApproval = changes.Material &&
            quote.Status is (QuoteStatus.Approved or QuoteStatus.SentToCustomer or QuoteStatus.Expired);
        if (isPostApproval)
            await OpenDraftVersionAsync(db, quote, callerUserId, now, ct);

        quote.OwnerUserId = request.OwnerUserId ?? quote.OwnerUserId;
        quote.Method = method;
        quote.Type = request.Type ?? quote.Type;
        quote.ExpectedCost = request.ExpectedCost ?? quote.ExpectedCost;
        if (pricingCurrency is not null) quote.Currency = pricingCurrency;
        quote.AreaSqm = quote.Method == QuoteMethod.UnitCost ? request.AreaSqm : null;
        quote.UnitPricePerSqm = quote.Method == QuoteMethod.UnitCost ? request.UnitPricePerSqm : null;
        quote.PackageDescription = quote.Method == QuoteMethod.UnitCost
            ? request.PackageDescription?.Trim()
            : null;
        quote.InputPriceOfferId = inputPriceOffer?.Id;
        quote.InputPriceSnapshotJson = inputPriceOffer is null ? null : SerializeInputPriceOffer(inputPriceOffer);
        if (rate is not null)
        {
            quote.MaterialRateRevisionId = rate.Revision.Id;
            quote.PricingEffectiveDate = rate.EffectiveDate;
            quote.CatalogUnitPricePerSqm = rate.CatalogUnitPrice;
            quote.RateSource = rate.Source;
            quote.RateOverrideReason = rate.OverrideReason;
            quote.RateOverrideByUserId = rate.OverrideByUserId;
            quote.RateOverrideAt = rate.OverrideAt;
        }
        else if (projectBoq is not null)
        {
            // Lines now come from the project BOQ, so a legacy catalog reference no longer applies.
            quote.MaterialRateRevisionId = null;
            quote.PricingEffectiveDate = null;
            quote.CatalogUnitPricePerSqm = null;
            quote.RateSource = QuoteRateSource.Override;
            quote.RateOverrideReason = null;
            quote.RateOverrideByUserId = null;
            quote.RateOverrideAt = null;
            db.QuoteItems.RemoveRange(quote.Items);
            ApplyProjectBoq(quote, projectBoq, request.BoqManualSubtotal);
        }
        quote.DiscountPercent = request.DiscountPercent;
        quote.VatPercent = request.VatPercent ?? 8m;
        if (request.ValidUntil.HasValue) quote.ValidUntil = request.ValidUntil.Value;
        if (request.ExpiryReminderDays.HasValue) quote.ExpiryReminderDays = request.ExpiryReminderDays.Value;
        quote.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        quote.UpdatedAt = now;
        quote.UpdatedByUserId = callerUserId;

        // Always recompute: discount or VAT can move while the lines stand still.
        RecomputeTotals(quote);

        db.QuoteApprovalLogs.Add(new QuoteApprovalLog
        {
            QuoteId = quote.Id,
            Action = QuoteWorkflowAction.Update,
            FromStatus = quote.Status,
            ToStatus = quote.Status,
            ByUserId = callerUserId,
            CreatedAt = now,
        });
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return await GetAsync(quote.Id, callerUserId, canSeeAll: true, ct);
    }

    private async Task<bool> ApplyFileEditAsync(Quote quote, UpdateQuoteRequest request, int callerUserId,
        bool canSeeAll, CancellationToken ct)
    {
        RecordArchiving.EnsureActive(quote.ArchivedAt);
        if (quote.Status == QuoteStatus.PendingApproval)
            throw FileQuoteError("QUOTE_PENDING_LOCKED", "status");
        if (quote.Status is not
            (QuoteStatus.Draft or QuoteStatus.Approved or QuoteStatus.SentToCustomer or QuoteStatus.Expired))
            throw FileQuoteError("QUOTE_FILE_EDIT_LOCKED", "status");

        if (request.IsSpecified(nameof(request.CustomerId)) && request.CustomerId != quote.CustomerId)
            throw FileQuoteError("QUOTE_FILE_LINK_FIELDS_IMMUTABLE", "customerId");
        if (request.IsSpecified(nameof(request.OpportunityId)) && request.OpportunityId != quote.OpportunityId)
            throw FileQuoteError("QUOTE_FILE_LINK_FIELDS_IMMUTABLE", "opportunityId");
        if (request.IsSpecified(nameof(request.OperationalProjectId)) && request.OperationalProjectId != quote.OperationalProjectId)
            throw FileQuoteError("QUOTE_FILE_LINK_FIELDS_IMMUTABLE", "operationalProjectId");
        if (request.Method is not (null or QuoteMethod.File))
            throw FileQuoteError("QUOTE_FILE_LINK_FIELDS_IMMUTABLE", "method");

        CrmConcurrency.Apply(db, quote, request.RowVersion);
        await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, quote.CustomerId, ct);
        if (request.OwnerUserId is int ownerId)
        {
            if (!canSeeAll && ownerId != callerUserId)
                throw new QuoteOperationException("Bạn không có quyền gán báo giá cho người khác.");
            if (!await db.Users.AsNoTracking().AnyAsync(user => user.Id == ownerId && user.IsActive, ct))
                throw new QuoteOperationException($"Người phụ trách #{ownerId} không tồn tại hoặc đã ngừng hoạt động.");
        }
        var type = request.IsSpecified(nameof(request.Type)) ? request.Type : quote.Type;
        decimal? cost = request.IsSpecified(nameof(request.ExpectedCost))
            ? request.ExpectedCost is decimal expectedCost ? RoundMoney(expectedCost) : null
            : quote.ExpectedCost;
        var subtotal = request.IsSpecified(nameof(request.SubtotalBeforeTax))
            ? RoundMoney(request.SubtotalBeforeTax ?? 0m) : quote.Subtotal;
        var vat = request.IsSpecified(nameof(request.VatPercent)) ? request.VatPercent ?? 0m : quote.VatPercent;
        var validity = request.IsSpecified(nameof(request.ValidUntil)) ? request.ValidUntil?.Date : quote.ValidUntil;
        var projectName = quote.OperationalProjectId is null && request.IsSpecified(nameof(request.ProjectNameText))
            ? (string.IsNullOrWhiteSpace(request.ProjectNameText) ? null : request.ProjectNameText.Trim())
            : quote.ProjectNameText;
        var offerId = request.IsSpecified(nameof(request.InputPriceOfferId)) ? request.InputPriceOfferId : quote.InputPriceOfferId;

        EnsureQuoteType(type);
        ValidateMethodPayload(QuoteMethod.File, null, null, 0m, vat);
        var commercialChanged = type != quote.Type || cost != quote.ExpectedCost || subtotal != quote.Subtotal ||
            vat != quote.VatPercent || validity != quote.ValidUntil || projectName != quote.ProjectNameText ||
            offerId != quote.InputPriceOfferId;
        var note = request.IsSpecified(nameof(request.Note))
            ? (string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim()) : quote.Note;
        var owner = request.OwnerUserId ?? quote.OwnerUserId;
        var reminder = request.ExpiryReminderDays ?? quote.ExpiryReminderDays;
        if (!commercialChanged && note == quote.Note && owner == quote.OwnerUserId && reminder == quote.ExpiryReminderDays)
            return false;

        var now = DateTime.UtcNow;
        if (commercialChanged && quote.Status != QuoteStatus.Draft)
            await OpenDraftVersionAsync(db, quote, callerUserId, now, ct);
        if (request.IsSpecified(nameof(request.InputPriceOfferId)))
        {
            var offer = await ResolveInputPriceOfferAsync(offerId, quote.OperationalProjectId, quote.Id, ct);
            quote.InputPriceOfferId = offer?.Id;
            quote.InputPriceSnapshotJson = offer is null ? null : SerializeInputPriceOffer(offer);
        }

        quote.Type = type;
        quote.ExpectedCost = cost;
        quote.Subtotal = subtotal;
        quote.VatPercent = vat;
        quote.ValidUntil = validity;
        quote.ProjectNameText = projectName;
        quote.Note = note;
        quote.OwnerUserId = owner;
        quote.ExpiryReminderDays = reminder;
        quote.UpdatedAt = now;
        quote.UpdatedByUserId = callerUserId;
        RecomputeTotals(quote);
        db.QuoteApprovalLogs.Add(new QuoteApprovalLog
        {
            QuoteId = quote.Id,
            Action = QuoteWorkflowAction.Update,
            FromStatus = quote.Status,
            ToStatus = quote.Status,
            ByUserId = callerUserId,
            CreatedAt = now,
        });
        return true;
    }

    private static QuoteOperationException FileQuoteError(string code, string field) =>
        new(code, code, new Dictionary<string, object> { ["field"] = field });

    private static IQueryable<OperationalProject> ActiveFileQuoteProjects(IQueryable<OperationalProject> projects,
        int customerId) =>
        projects.Where(project => project.CustomerId == customerId &&
            project.Status != OperationalProjectStatus.Completed && project.Status != OperationalProjectStatus.Cancelled);

    private async Task<bool> CanUseFileQuoteProjectAsync(int projectId, int customerId, int caller,
        IProjectAccessService access, CancellationToken ct) =>
        await ActiveFileQuoteProjects(ArchivedRecordGuard.Locked<OperationalProject>(db), customerId)
            .AnyAsync(project => project.Id == projectId, ct) &&
        await access.CanViewOperationalProjectAsync(caller, projectId, ct);

    internal static async Task OpenDraftVersionAsync(AppDbContext db, Quote quote, int callerUserId, DateTime now, CancellationToken ct)
    {
        await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, quote.CustomerId, ct);
        var previousStatus = quote.Status;
        db.QuoteVersionSnapshots.Add(SnapshotOf(quote, now, callerUserId));
        quote.Version += 1;
        quote.Status = QuoteStatus.Draft;
        quote.SubmittedAt = null;
        quote.SubmittedByUserId = null;
        ClearApprovalChain(quote);
        await QuoteApprovalChain.ClearApproversAsync(db, quote.Id, ct);
        quote.ApprovedAt = null;
        quote.ApprovedByUserId = null;
        quote.SentAt = null;
        quote.SentByUserId = null;
        quote.ClosedAt = null;
        db.QuoteApprovalLogs.Add(new QuoteApprovalLog
        {
            QuoteId = quote.Id,
            Action = QuoteWorkflowAction.NewVersion,
            FromStatus = previousStatus,
            ToStatus = QuoteStatus.Draft,
            ByUserId = callerUserId,
            Note = $"Bumped to V{quote.Version} on edit-after-approval.",
            CreatedAt = now,
        });
    }

    // ------------------------------ Workflow transitions ------------------------------

    public async Task<QuoteResponse?> SubmitAsync(int id, QuoteWorkflowRequest req, int caller, bool canManage, bool canSeeAll, CancellationToken ct = default)
    {
        if (!canManage) throw new QuoteOperationException("Không có quyền gửi duyệt báo giá.");
        return await TransitionAsync(id, caller, canSeeAll,
            allowedFrom: [QuoteStatus.Draft],
            to: QuoteStatus.PendingApproval,
            action: QuoteWorkflowAction.Submit,
            permitted: canManage,
            note: req.Note,
            rowVersion: req.RowVersion,
            beforeSave: _ => { },
            ct, requireOpenOpportunity: true,
            prepareLog: async quote =>
            {
                await EnsureReadyForApprovalAsync(db, quote, ct);
                await approvalEmails.QueueAsync(id, req.ChosenApprovers(), req.RowVersion,
                    req.PreviewToken, caller, canSeeAll, ct);
                var submittedAt = DateTime.UtcNow;
                quote.SubmittedAt = submittedAt;
                quote.SubmittedByUserId = caller;

                var documents = await db.QuoteDocuments.AsNoTracking().Where(document => document.QuoteId == id)
                    .OrderBy(document => document.Id).Select(document => new { document.Id, document.IsMain }).ToListAsync(ct);
                var evidence = new QuoteApprovalEvidence(1, quote.Version,
                    documents.Where(document => document.IsMain).Select(document => (int?)document.Id).SingleOrDefault(),
                    documents.Where(document => !document.IsMain).Select(document => document.Id).ToList(),
                    RoundMoney(quote.Subtotal * (1m - quote.DiscountPercent / 100m)), quote.GrandTotal, quote.ExpectedCost,
                    caller, submittedAt, QuoteApprovalChain.Read(quote.ApprovalStepsJson)
                        .Select(step => new QuoteEvidenceApprover(step.Order, step.ApproverUserId)).ToList(), quote.Type);
                return JsonSerializer.Serialize(evidence, EvidenceJsonOptions);
            });
    }

    /// <summary>
    /// The current step's approver decides. Before the last step the quote stays waiting
    /// and moves to the next approver; the last approval approves the quote.
    /// </summary>
    public async Task<QuoteResponse?> ApproveAsync(int id, QuoteWorkflowRequest req, int caller, bool canApprove, CancellationToken ct = default,
        int? actedByUserId = null)
    {
        var state = await CurrentApprovalAsync(id, caller, ct);
        if (state is null) return null;
        var (steps, index) = state.Value;
        if (index + 1 < steps.Count)
        {
            var next = steps[index + 1];
            var authors = await QuoteAuthorsAsync(id, ct);
            // The next person was fixed when the quote was sent; hand over only if they can
            // still approve, or the quote would wait on someone who cannot decide it.
            if (!MayStillDecide(next.ApproverUserId, authors) ||
                (await approvalEmails.CanDecideAsync([(next.ApproverUserId, next.RuleKey)], ct)).Count == 0)
                throw new QuoteOperationException(
                    $"Không chuyển được báo giá sang bước {index + 2}/{steps.Count}: {next.ApproverName} không còn đủ điều kiện duyệt (tài khoản ngừng hoạt động, mất quyền duyệt bước này, quyền xem, duyệt báo giá hoặc nay phụ trách báo giá này). Hãy Từ chối duyệt để Kinh doanh gửi lại với người duyệt khác, hoặc nhờ quản trị khôi phục tài khoản, quyền của người này.",
                    "QUOTE_NEXT_APPROVER_UNAVAILABLE",
                    new Dictionary<string, object>
                    {
                        ["name"] = next.ApproverName,
                        ["step"] = index + 2,
                        ["total"] = steps.Count,
                    });
            // Queued before the transition, so the request is saved together with the step change.
            await approvalEmails.QueueNextStepAsync(id, next.ApproverUserId, ct);
            return await TransitionAsync(id, caller, canSeeAll: true,
                allowedFrom: [QuoteStatus.PendingApproval],
                to: QuoteStatus.PendingApproval,
                // Logged apart from the final approval, so history and counts do not
                // record the quote as approved before its last step.
                action: QuoteWorkflowAction.ApproveStep,
                permitted: canApprove,
                note: req.Note,
                rowVersion: req.RowVersion,
                beforeSave: q =>
                {
                    EnsureCurrentApprover(q, caller);
                    var now = DateTime.UtcNow;
                    steps[index] = steps[index] with { DecidedAt = now };
                    steps[index + 1] = next with { StartedAt = now };
                    q.ApprovalStepsJson = QuoteApprovalChain.Write(steps);
                    q.ApprovalStepIndex = index + 1;
                    q.ApprovalApproverUserId = next.ApproverUserId;
                },
                ct: ct, decisionByUserId: actedByUserId);
        }
        // Queued before the transition: the outbox row is saved together with it,
        // and the author's address must be read while the workflow still holds it.
        await approvalEmails.QueueDecisionAsync(id, caller, approved: true, req.Note, actedByUserId, ct);
        return await TransitionAsync(id, caller, canSeeAll: true,
            allowedFrom: [QuoteStatus.PendingApproval],
            to: QuoteStatus.Approved,
            action: QuoteWorkflowAction.Approve,
            permitted: canApprove,
            note: req.Note,
            rowVersion: req.RowVersion,
            beforeSave: q =>
            {
                EnsureCurrentApprover(q, caller);
                if (steps.Count > 0)
                {
                    steps[index] = steps[index] with { DecidedAt = DateTime.UtcNow };
                    q.ApprovalStepsJson = QuoteApprovalChain.Write(steps);
                }
                q.ApprovedAt = DateTime.UtcNow;
                q.ApprovedByUserId = caller;
            },
            ct: ct, decisionByUserId: actedByUserId);
    }

    /// <summary>
    /// Any step's approver can send the quote back to Sales with a reason; the chain ends there and
    /// the person who sent it for approval is told in the app.
    /// </summary>
    public async Task<QuoteResponse?> RejectInternalAsync(int id, QuoteWorkflowRequest req, int caller, bool canApprove, CancellationToken ct = default,
        int? actedByUserId = null)
    {
        if (await CurrentApprovalAsync(id, caller, ct) is null) return null;
        var reason = req.Note?.Trim();
        if (string.IsNullOrEmpty(reason))
            throw new QuoteOperationException("Cần nhập lý do khi trả lại báo giá. Ví dụ: Thiếu điều khoản thanh toán.",
                "QUOTE_RETURN_REASON_REQUIRED", new Dictionary<string, object>());
        await QuoteApprovalChain.ClearApproversAsync(db, id, ct);
        // Rejecting clears SubmittedByUserId/ApprovalApproverUserId in beforeSave,
        // so the outcome email has to be queued while those fields still exist.
        await approvalEmails.QueueDecisionAsync(id, caller, approved: false, reason, actedByUserId, ct);
        int? submitterId = null;
        var returned = await TransitionAsync(id, caller, canSeeAll: true,
            allowedFrom: [QuoteStatus.PendingApproval],
            to: QuoteStatus.Draft,
            action: QuoteWorkflowAction.RejectInternal,
            permitted: canApprove,
            note: reason,
            rowVersion: req.RowVersion,
            beforeSave: q =>
            {
                EnsureCurrentApprover(q, caller);
                submitterId = q.SubmittedByUserId;
                q.SubmittedAt = null;
                q.SubmittedByUserId = null;
                ClearApprovalChain(q);
            }, ct, decisionByUserId: actedByUserId);
        // After the save, like the other status notices: a failed notice never undoes the return.
        if (returned is not null && submitterId is int sender)
        {
            try
            {
                var approverName = await db.Users.AsNoTracking().Where(user => user.Id == caller)
                    .Select(user => user.FullName ?? user.Email).FirstOrDefaultAsync(ct);
                await notifications.NotifyFromTemplateAsync(sender, "quote.returned",
                    new Dictionary<string, string>
                    {
                        ["quoteCode"] = returned.Code,
                        ["approverName"] = approverName ?? "",
                        ["reason"] = reason,
                    },
                    "Quote", id, $"/admin/quotes/{id}");
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Quote {QuoteId} return notice failed.", id);
            }
        }
        return returned;
    }

    /// <summary>Sales takes a waiting quote back to Draft at any time, to edit it or send it to other people.</summary>
    public async Task<QuoteResponse?> WithdrawApprovalAsync(int id, QuoteWorkflowRequest req, int caller,
        bool canManage, bool canSeeAll, CancellationToken ct = default)
    {
        var waiting = await db.Quotes.AsNoTracking().Where(q => q.Id == id)
            .Select(q => new { q.RowVersion, q.OwnerUserId, q.ArchivedAt }).SingleOrDefaultAsync(ct);
        if (waiting is null) return null;
        // Archived wins over an out-of-date page: reloading would not make the action possible.
        if (canSeeAll || waiting.OwnerUserId == caller) RecordArchiving.EnsureActive(waiting.ArchivedAt);
        // The version the user saw comes first: a page that is out of date is told to reload
        // (409), rather than judged on a quote that has since moved on.
        CrmConcurrency.EnsureMatches(waiting.RowVersion, req.RowVersion);
        await QuoteApprovalChain.ClearApproversAsync(db, id, ct);
        return await TransitionAsync(id, caller, canSeeAll,
            allowedFrom: [QuoteStatus.PendingApproval],
            to: QuoteStatus.Draft,
            action: QuoteWorkflowAction.WithdrawApproval,
            permitted: canManage,
            note: req.Note,
            rowVersion: req.RowVersion,
            beforeSave: q =>
            {
                q.SubmittedAt = null;
                q.SubmittedByUserId = null;
                ClearApprovalChain(q);
            }, ct);
    }

    /// <summary>
    /// The chain and current step of a waiting quote, after checking the caller still holds
    /// the current step's role. A quote sent before chains has no steps and one approver.
    /// </summary>
    private async Task<(List<QuoteApprovalStep> Steps, int Index)?> CurrentApprovalAsync(int id, int caller, CancellationToken ct)
    {
        var quote = await db.Quotes.AsNoTracking().Where(q => q.Id == id)
            .Select(q => new
            {
                q.Status,
                q.ArchivedAt,
                q.ApprovalStepsJson,
                q.ApprovalStepIndex,
                q.ApprovalApproverUserId,
                ApproverName = q.ApprovalApprover != null ? q.ApprovalApprover.FullName : null,
            }).SingleOrDefaultAsync(ct);
        if (quote is null) return null;
        RecordArchiving.EnsureActive(quote.ArchivedAt);
        var steps = QuoteApprovalChain.Read(quote.ApprovalStepsJson);
        var index = quote.ApprovalStepIndex is int value && value >= 0 && value < steps.Count ? value : 0;
        // Say whose turn it is, so a later approver knows to wait rather than retry.
        if (quote.Status == QuoteStatus.PendingApproval && quote.ApprovalApproverUserId != caller)
        {
            var name = quote.ApproverName ?? "người duyệt được chọn";
            var total = Math.Max(steps.Count, 1);
            var parameters = new Dictionary<string, object>
            {
                ["name"] = name,
                ["current"] = index + 1,
                ["total"] = total,
            };
            throw steps.Skip(index + 1).Any(step => step.ApproverUserId == caller)
                ? new QuoteOperationException(
                    $"Chưa tới lượt bạn duyệt. Báo giá đang chờ {name} ở bước {index + 1}/{total}; bạn sẽ nhận email và thông báo khi tới lượt.",
                    "QUOTE_APPROVAL_NOT_YOUR_TURN", parameters)
                : new QuoteOperationException(
                    $"Chỉ {name}, người duyệt được chọn cho bước hiện tại, mới được duyệt hoặc từ chối báo giá này.",
                    "QUOTE_APPROVAL_NOT_CHOSEN", parameters);
        }
        // Decided, withdrawn or sent back meanwhile: the page is out of date, whatever the role.
        if (quote.Status != QuoteStatus.PendingApproval)
            throw new QuoteOperationException(
                "Báo giá không còn chờ duyệt (đã được quyết định, rút lại hoặc trả về Kinh doanh). Tải lại trang để xem trạng thái mới.",
                "QUOTE_APPROVAL_NOT_PENDING", new Dictionary<string, object>());
        var ruleKey = QuoteApprovalChain.CurrentRuleKey(quote.ApprovalStepsJson, quote.ApprovalStepIndex);
        if ((await approvalEmails.CanDecideAsync([(caller, ruleKey)], ct)).Count == 0)
            throw new QuoteOperationException(
                "Bạn không còn quyền duyệt bước này hoặc quyền xem, duyệt báo giá nên không duyệt hay từ chối được. Nhờ quản trị kiểm tra quyền của bạn; Kinh doanh có thể rút lại báo giá để chọn người duyệt khác.",
                "QUOTE_APPROVAL_ROLE_LOST", new Dictionary<string, object>());
        return (steps, index);
    }

    private static void EnsureCurrentApprover(Quote quote, int caller)
    {
        if (!ApprovalDecisionRules.QuoteApproverMayDecide(quote.ApprovalApproverUserId, quote.SubmittedByUserId,
                quote.OwnerUserId, quote.CreatedByUserId, caller))
            throw new QuoteOperationException(
                "Người lập, người gửi duyệt và người phụ trách báo giá không tự duyệt, từ chối hay trả lại báo giá của mình. Nhờ người duyệt khác được chọn, hoặc người phụ trách rút về Nháp để chọn người khác.",
                "QUOTE_APPROVAL_AUTHOR", new Dictionary<string, object>());
    }

    /// <summary>The people who may not decide a quote: who made it, who sent it and who owns it now.</summary>
    private sealed record QuoteAuthors(int? SubmittedBy, int? Owner, int? Creator);

    private async Task<QuoteAuthors> QuoteAuthorsAsync(int id, CancellationToken ct) =>
        await db.Quotes.AsNoTracking().Where(q => q.Id == id)
            .Select(q => new QuoteAuthors(q.SubmittedByUserId, q.OwnerUserId, q.CreatedByUserId))
            .SingleOrDefaultAsync(ct) ?? new QuoteAuthors(null, null, null);

    private static bool MayStillDecide(int approverId, QuoteAuthors authors) =>
        ApprovalDecisionRules.QuoteApproverMayDecide(approverId, authors.SubmittedBy, authors.Owner, authors.Creator,
            approverId);

    private static void ClearApprovalChain(Quote quote)
    {
        quote.ApprovalApproverUserId = null;
        quote.ApprovalStepsJson = null;
        quote.ApprovalStepIndex = null;
    }

    public async Task<QuoteEmailPreviewResponse?> GetEmailPreviewAsync(
        int id, int caller, bool canSeeAll, bool canEdit, CancellationToken ct = default)
    {
        var quote = await db.Quotes.AsNoTracking()
            .Include(q => q.Items)
            .Include(q => q.Opportunity)
            .Include(q => q.Customer).ThenInclude(c => c.Contacts)
            .FirstOrDefaultAsync(q => q.Id == id, ct);
        if (quote is null || (!canSeeAll && quote.OwnerUserId != caller)) return null;
        if (quote.Method == QuoteMethod.File)
            throw FileQuoteError("QUOTE_FILE_CUSTOMER_EMAIL_DISABLED", "method");
        var settings = await db.SiteSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        return BuildEmailPreview(quote, canEdit, settings);
    }

    public async Task<QuoteResponse?> SendToCustomerAsync(
        int id, SendQuoteEmailRequest req, int caller, bool canSend, bool canSeeAll, bool canEdit,
        CancellationToken ct = default)
    {
        if (!canSend) throw new QuoteOperationException("Không có quyền gửi báo giá cho khách hàng.");
        using var lease = sendGate.TryEnter(id)
            ?? throw new QuoteOperationException("Báo giá đang được gửi hoặc lưu trữ. Đợi vài giây rồi tải lại trang.");
        var quote = await db.Quotes.AsNoTracking()
            .Include(q => q.Items)
            .Include(q => q.Opportunity)
            .Include(q => q.Customer).ThenInclude(c => c.Contacts)
            .FirstOrDefaultAsync(q => q.Id == id, ct);
        if (quote is null || (!canSeeAll && quote.OwnerUserId != caller)) return null;
        if (quote.Method == QuoteMethod.File)
            throw FileQuoteError("QUOTE_FILE_CUSTOMER_EMAIL_DISABLED", "method");
        // The email leaves before anything is saved, so the save guard would be too late.
        RecordArchiving.EnsureActive(quote.ArchivedAt);
        if (ClosedOpportunityReason(quote) is { } closed)
            throw new QuoteOperationException(closed);
        // One day for the whole send: an email that crosses midnight must not fail the transition.
        var today = await TodayAsync(ct);
        if (quote.Status != QuoteStatus.Approved || !quote.ValidUntil.HasValue || quote.ValidUntil < today)
            throw new QuoteOperationException("Chỉ gửi báo giá đã duyệt và còn hiệu lực.");
        // §5 pre-contract control: Finance – Accounting reviews contract
        // conditions, guarantees and payment terms after the quote is approved.
        // The review is recorded on a project work package, so the quote must
        // belong to a shared project before it can be sent to the customer.
        if (!quote.OperationalProjectId.HasValue)
            throw new QuoteOperationException("Gắn Dự án cho báo giá để Tài chính – Kế toán rà soát trước khi gửi khách hàng.");
        // Only the most recent review of this quote speaks for Finance: an older
        // one may have been approved for a version that has since changed.
        var financePackage = await LatestFinanceReviewAsync(quote.Id, quote.OperationalProjectId, ct);
        if (financePackage is null || financePackage.PackageStatus == WorkPackageStatus.Cancelled ||
            financePackage.ReviewStatus != FinanceReviewStatus.Approved)
            throw new QuoteOperationException("Báo giá phải được Tài chính – Kế toán rà soát và phê duyệt trước khi gửi khách hàng.");
        // A quote re-versioned after a material edit resets to Draft and is
        // re-approved, but the earlier review only covers its own version.
        if (financePackage.ReviewedQuoteVersion != quote.Version)
            throw new QuoteOperationException(
                $"Tài chính – Kế toán đã rà soát phiên bản {financePackage.ReviewedQuoteVersion?.ToString() ?? "trước"}; "
                + $"báo giá nay là phiên bản {quote.Version} nên cần rà soát lại trước khi gửi khách hàng.");
        if (quote.RowVersion.Length > 0)
            CrmConcurrency.EnsureMatches(quote.RowVersion, req.RowVersion);
        var toEmail = req.ToEmail.Trim();
        if (!ContactValidation.IsValidEmail(toEmail) || string.IsNullOrWhiteSpace(toEmail))
            throw new QuoteOperationException("Email khách hàng không hợp lệ. Ví dụ: khachhang@example.com.");
        var settings = await db.SiteSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        var preview = BuildEmailPreview(quote, canEdit, settings);
        var subject = req.Subject.Trim();
        var body = req.Body.Trim();
        if (subject.Length is < 1 or > 200 || body.Length is < 1 or > 8000)
            throw new QuoteOperationException("Tiêu đề email (1–200 ký tự) và nội dung (1–8,000 ký tự) là bắt buộc.");
        if (!canEdit && (subject != preview.Subject || body != preview.Body))
            throw new QuoteOperationException("Không có quyền chỉnh sửa nội dung email báo giá.");
        if (!EmailTemplateFormatter.IsSafeQuoteHtml(body))
            throw new QuoteOperationException("Nội dung email báo giá chứa HTML không được hỗ trợ hoặc không an toàn.");
        var export = await GetAsync(id, caller, canSeeAll, ct)
            ?? throw new QuoteOperationException("Không tìm thấy báo giá để tạo file Excel đính kèm.");
        var workbook = await quoteSpreadsheet.CreateAsync(export, req.LanguageCode, ct);
        // Archiving this customer waits on the lease, so no database lock is held while the mail server answers.
        lease.ForCustomer(quote.CustomerId);
        await EnsureStillSendableAsync(quote, today, ct);
        await emailService.SendEmailWithAttachmentAsync(
            toEmail,
            subject,
            body,
            new EmailAttachment(
                $"{quote.Code}.xlsx",
                QuoteSpreadsheetService.ContentType,
                workbook),
            ct);
        return await TransitionAsync(id, caller, canSeeAll,
            allowedFrom: [QuoteStatus.Approved],
            to: QuoteStatus.SentToCustomer,
            action: QuoteWorkflowAction.Send,
            permitted: canSend,
            note: req.Note,
            rowVersion: req.RowVersion,
            beforeSave: q => { q.SentAt = DateTime.UtcNow; q.SentByUserId = caller; },
            ct, requireOpenOpportunity: true, today: today);
    }

    /// <summary>The last look before the email leaves: the customer, the quote and its Finance review.</summary>
    private async Task EnsureStillSendableAsync(Quote quote, DateTime today, CancellationToken ct)
    {
        await using var tx = await RecordArchiving.BeginSerializableAsync(db, ct);
        await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, quote.CustomerId, ct);
        var current = await db.Quotes.AsNoTracking().Where(x => x.Id == quote.Id)
            .Select(x => new { x.Status, x.ValidUntil, x.Version, x.RowVersion }).SingleOrDefaultAsync(ct);
        if (current is null || current.Status != QuoteStatus.Approved || !current.ValidUntil.HasValue || current.ValidUntil < today
            || current.Version != quote.Version
            || !(current.RowVersion ?? []).SequenceEqual(quote.RowVersion ?? []))
            throw new CrmConcurrencyException("Báo giá vừa được thay đổi. Tải lại trang rồi gửi lại.");
        if (quote.Opportunity is { } linkedOpportunity)
        {
            var opportunity = await db.Opportunities.AsNoTracking().Where(x => x.Id == linkedOpportunity.Id)
                .Select(x => new { x.Stage, x.WonQuoteId }).SingleAsync(ct);
            linkedOpportunity.Stage = opportunity.Stage;
            linkedOpportunity.WonQuoteId = opportunity.WonQuoteId;
        }
        if (ClosedOpportunityReason(quote) is { } closed) throw new QuoteOperationException(closed);
        var review = await LatestFinanceReviewAsync(quote.Id, quote.OperationalProjectId, ct);
        if (review is null || review.PackageStatus == WorkPackageStatus.Cancelled
            || review.ReviewStatus != FinanceReviewStatus.Approved || review.ReviewedQuoteVersion != quote.Version)
            throw new QuoteOperationException("Báo giá phải được Tài chính – Kế toán rà soát và phê duyệt trước khi gửi khách hàng.");
        if (tx is not null) await tx.CommitAsync(ct);
    }

    private const int EmailQuoteLineLimit = 5;
    // Names reach 500 chars and HTML-encoding can grow Vietnamese text up to 6x; the workbook keeps the full name.
    private const int EmailQuoteNameLimit = 150;

    private static QuoteEmailPreviewResponse BuildEmailPreview(Quote quote, bool canEdit, SiteSettings? settings)
    {
        var customer = quote.Customer;
        var recipient = customer.Contacts
            .OrderByDescending(contact => contact.IsPrimary)
            .FirstOrDefault(contact => !string.IsNullOrWhiteSpace(contact.Email));
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var amount = quote.GrandTotal.ToString("N0", culture);
        var currency = quote.Currency;
        // The email lists only the first BOQ lines; the attached workbook carries every line,
        // so a long BOQ cannot push the body past the send limit or get clipped by mail clients.
        var boqLines = quote.Items.OrderBy(item => item.SortOrder).ToList();
        var details = quote.Method == QuoteMethod.Boq
            ? string.Join("\n", boqLines.Take(EmailQuoteLineLimit).Select(item =>
                $"- {(item.Name.Length > EmailQuoteNameLimit ? item.Name[..EmailQuoteNameLimit] + "…" : item.Name)}: {item.Quantity:N2} {item.Unit}" +
                // A missing price is named; "0" would read as free of charge (spec 002 FR-009c).
                (item.PriceMissing
                    ? ", chưa có đơn giá"
                    : $" × {item.UnitPrice.ToString("N0", culture)} {currency} = {item.Amount.ToString("N0", culture)} {currency}"))
                .Concat(boqLines.Count > EmailQuoteLineLimit
                    ? [$"… và {boqLines.Count - EmailQuoteLineLimit:#,##0} hạng mục khác. Chi tiết đầy đủ {boqLines.Count:#,##0} hạng mục trong file {quote.Code}.xlsx đính kèm."]
                    : []))
            : $"Diện tích: {quote.AreaSqm:N2} m²; đơn giá: {quote.UnitPricePerSqm?.ToString("N0", culture)} {currency}/m².";
        var tokens = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["customerName"] = customer.Name,
            ["quoteCode"] = quote.Code,
            ["opportunityName"] = quote.Opportunity?.Name ?? string.Empty,
            ["quoteLines"] = details,
            ["discountPercent"] = quote.DiscountPercent.ToString(culture),
            ["vatPercent"] = quote.VatPercent.ToString(culture),
            ["grandTotal"] = amount,
            ["currency"] = currency,
            ["validUntil"] = quote.ValidUntil?.ToString("dd/MM/yyyy", culture) ?? string.Empty,
        };
        var (subject, body) = EmailTemplateFormatter.BuildQuoteEmail(
            settings?.QuoteEmailSubjectTemplate, settings?.QuoteEmailBodyTemplate, tokens);
        return new QuoteEmailPreviewResponse
        {
            ToEmail = recipient?.Email?.Trim() ?? string.Empty,
            Subject = subject,
            Body = body,
            CanEdit = canEdit,
            AttachmentFileName = $"{quote.Code}.xlsx",
            AttachmentContentType = QuoteSpreadsheetService.ContentType,
        };
    }

    public Task<QuoteResponse?> MarkCustomerRejectedAsync(int id, QuoteWorkflowRequest req, int caller, bool canManage, bool canSeeAll, CancellationToken ct = default) =>
        TransitionAsync(id, caller, canSeeAll,
            allowedFrom: [QuoteStatus.Approved, QuoteStatus.SentToCustomer, QuoteStatus.Expired],
            to: QuoteStatus.Rejected,
            action: QuoteWorkflowAction.CustomerReject,
            permitted: canManage,
            note: req.Note?.Trim(),
            rowVersion: req.RowVersion,
            beforeSave: q => q.ClosedAt = DateTime.UtcNow,
            ct, prepareLog: async quote =>
            {
                if (string.IsNullOrWhiteSpace(req.Note))
                    throw FileQuoteError("QUOTE_UNSUCCESSFUL_REASON_REQUIRED", "note");
                if (await db.Contracts.AnyAsync(contract => contract.QuoteId == quote.Id &&
                        contract.Status != ContractStatus.Cancelled, ct))
                    throw new QuoteOperationException("QUOTE_ACTIVE_CONTRACT_EXISTS", "QUOTE_ACTIVE_CONTRACT_EXISTS",
                        new Dictionary<string, object> { ["field"] = "quoteId" }, 409);
                return null;
            });

    public Task<QuoteResponse?> CancelAsync(int id, QuoteWorkflowRequest req, int caller, bool canManage, bool canSeeAll, CancellationToken ct = default) =>
        TransitionAsync(id, caller, canSeeAll,
            allowedFrom: [
                QuoteStatus.Draft,
                QuoteStatus.PendingApproval,
                QuoteStatus.Approved,
                QuoteStatus.SentToCustomer,
                QuoteStatus.Expired,
            ],
            to: QuoteStatus.Cancelled,
            action: QuoteWorkflowAction.Cancel,
            permitted: canManage,
            note: req.Note,
            rowVersion: req.RowVersion,
            beforeSave: q => { q.ClosedAt = DateTime.UtcNow; }, ct);

    public async Task<QuoteResponse?> ExtendValidityAsync(
        int id, ExtendQuoteValidityRequest request, int callerUserId, bool canApprove, CancellationToken ct = default)
    {
        if (!canApprove) throw new QuoteOperationException("Không có quyền gia hạn báo giá.");

        await using var tx = await RecordArchiving.BeginSerializableAsync(db, ct);
        var quote = await db.Quotes.FirstOrDefaultAsync(q => q.Id == id, ct);
        if (quote is null) return null;
        RecordArchiving.EnsureActive(quote.ArchivedAt);
        await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, quote.CustomerId, ct);

        CrmConcurrency.Apply(db, quote, request.RowVersion);

        if (quote.Status is not QuoteStatus.Expired and not QuoteStatus.Approved and not QuoteStatus.SentToCustomer)
        {
            throw new QuoteOperationException("Chỉ báo giá đã duyệt / đã gửi / hết hạn mới có thể gia hạn.");
        }
        if (request.NewValidUntil.Date <= DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct)))
        {
            throw new QuoteOperationException("Hạn mới phải sau ngày hôm nay.");
        }
        // An extension never shortens a quote: changing its terms is a new version.
        if (request.NewValidUntil.Date <= quote.ValidUntil?.Date)
        {
            throw new QuoteOperationException("Hạn mới phải sau hạn hiện tại.");
        }

        var now = DateTime.UtcNow;
        var previousStatus = quote.Status;
        var change = string.Create(CultureInfo.InvariantCulture, $"{quote.ValidUntil:dd/MM/yyyy} → {request.NewValidUntil:dd/MM/yyyy}");
        quote.ValidUntil = request.NewValidUntil;
        if (quote.Status == QuoteStatus.Expired) quote.Status = QuoteStatus.Approved;
        quote.UpdatedAt = now;
        quote.UpdatedByUserId = callerUserId;

        db.QuoteApprovalLogs.Add(new QuoteApprovalLog
        {
            QuoteId = quote.Id,
            Action = QuoteWorkflowAction.ExtendValidity,
            FromStatus = previousStatus,
            ToStatus = quote.Status,
            ByUserId = callerUserId,
            Note = string.IsNullOrWhiteSpace(request.Note) ? change : $"{change}: {request.Note.Trim()}",
            CreatedAt = now,
        });
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return await GetAsync(quote.Id, callerUserId, canSeeAll: true, ct);
    }

    // ------------------------------ Delete ------------------------------

    public async Task<DeletionImpactResponse?> GetDeletionImpactAsync(
        int id,
        int callerUserId,
        bool canPurge,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        if (!canPurge) throw new QuoteOperationException("Không có quyền xoá báo giá.");
        var row = await db.Quotes.AsNoTracking()
            .Where(item => item.Id == id && (canSeeAll || item.OwnerUserId == callerUserId))
            .Select(item => new { item.ArchivedAt })
            .SingleOrDefaultAsync(ct);
        if (row is null) return null;
        RecordArchiving.EnsureArchived(row.ArchivedAt);
        return (await hardDeletePlans.ForQuoteAsync(id, ct))?.Impact;
    }

    public async Task<HardDeleteOperationResult?> DeleteAsync(
        int id,
        ConfirmDeletionRequest request,
        int callerUserId,
        bool canPurge,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        if (!canPurge) throw new QuoteOperationException("Không có quyền xoá báo giá.");
        Quote? currentQuote = null;
        var result = await DurableHardDeleteStarter.StartAsync(db, hardDeleteOperations, async () =>
        {
            currentQuote = await db.Quotes.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == id && (canSeeAll || item.OwnerUserId == callerUserId), ct);
            if (currentQuote is null) return null;
            RecordArchiving.EnsureArchived(currentQuote.ArchivedAt);
            return await hardDeletePlans.ForQuoteAsync(id, ct);
        }, plan =>
        {
            if (!plan.Impact.CanDelete)
                throw new QuoteOperationException("Không thể xoá báo giá vì còn Hợp đồng tham chiếu hoặc tệp cần được xử lý an toàn.");
            if (!string.Equals(request.PlanToken?.Trim(), plan.Impact.PlanToken, StringComparison.Ordinal))
                throw new DeletionPlanChangedException(
                    "Dữ liệu liên quan đã thay đổi. Vui lòng xem lại danh sách ảnh hưởng trước khi xoá.");
            if (!string.Equals(request.Confirmation, plan.Impact.RequiredConfirmation, StringComparison.Ordinal))
                throw new QuoteOperationException(
                    $"Mã xác nhận không đúng. Vui lòng nhập chính xác '{plan.Impact.RequiredConfirmation}'.");
            CrmConcurrency.EnsureMatches(currentQuote!.RowVersion, request.RowVersion);
            return new CreateHardDeleteOperationRequest(
                EntityTypes.Quote,
                id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                plan.Impact.ResourceLabel,
                plan.Impact.PlanToken,
                request.Confirmation,
                callerUserId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                plan.Items);
        }, ct);
        if (result is null) return null;
        logger.LogInformation("Quote {Id} durable hard-delete is {Status}", id, result.Status);
        return result;
    }

    // ------------------------------ Versions ------------------------------

    public async Task<QuoteVersionsResponse?> GetVersionsAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var quote = await db.Quotes.AsNoTracking()
            .Include(q => q.Items)
            .Include(q => q.VersionSnapshots)
            .Include(q => q.MaterialRateRevision).ThenInclude(revision => revision!.Catalog)
            .Include(q => q.InputPriceOffer).ThenInclude(offer => offer!.Vendor)
            .FirstOrDefaultAsync(q => q.Id == id, ct);
        if (quote is null) return null;
        if (!canSeeAll && !await QuoteApprovalChain.CanReadAsync(db, id, quote.OwnerUserId,
                quote.ApprovalApproverUserId, callerUserId, ct))
            return null;

        var snapshotRevisionIds = quote.VersionSnapshots
            .Where(snapshot => snapshot.MaterialRateRevisionId.HasValue)
            .Select(snapshot => snapshot.MaterialRateRevisionId!.Value)
            .Distinct()
            .ToList();
        var snapshotRevisions = await db.MaterialRateRevisions.AsNoTracking()
            .Include(revision => revision.Catalog)
            .Where(revision => snapshotRevisionIds.Contains(revision.Id))
            .ToDictionaryAsync(revision => revision.Id, ct);

        var versions = quote.VersionSnapshots
            .OrderBy(s => s.VersionNumber)
            .Select(s =>
            {
                MaterialRateRevision? revision = null;
                if (s.MaterialRateRevisionId.HasValue)
                    snapshotRevisions.TryGetValue(s.MaterialRateRevisionId.Value, out revision);
                return new QuoteVersionResponse
                {
                    Version = s.VersionNumber,
                    Method = s.Method.ToString(),
                    Currency = quote.Currency,
                    Type = s.Type?.ToString(),
                    ExpectedCost = s.ExpectedCost,
                    ExpectedMarginPercent = ExpectedMarginPercent(s.Subtotal, s.DiscountPercent, s.ExpectedCost),
                    AreaSqm = s.AreaSqm,
                    UnitPricePerSqm = s.UnitPricePerSqm,
                    PackageDescription = s.PackageDescription,
                    MaterialRateRevisionId = s.MaterialRateRevisionId,
                    InputPriceOfferId = s.InputPriceOfferId,
                    InputPriceSnapshotJson = s.InputPriceSnapshotJson,
                    MaterialRateCatalogId = revision?.CatalogId,
                    MaterialRateCatalogCode = revision?.Catalog.Code,
                    MaterialRateCatalogName = revision?.Catalog.Name,
                    MaterialRateRevisionVersion = revision?.Version,
                    PricingEffectiveDate = s.PricingEffectiveDate,
                    CatalogUnitPricePerSqm = s.CatalogUnitPricePerSqm,
                    RateSource = s.RateSource.ToString(),
                    RateOverrideReason = s.RateOverrideReason,
                    RateOverrideByUserId = s.RateOverrideByUserId,
                    RateOverrideAt = s.RateOverrideAt,
                    Subtotal = s.Subtotal,
                    DiscountPercent = s.DiscountPercent,
                    VatPercent = s.VatPercent,
                    GrandTotal = s.GrandTotal,
                    Items = DeserializeItems(s.ItemsJson),
                    CapturedAt = s.CreatedAt,
                    IsCurrent = false,
                };
            }).ToList();

        versions.Add(new QuoteVersionResponse
        {
            Version = quote.Version,
            Method = quote.Method.ToString(),
            Currency = quote.Currency,
            Type = quote.Type?.ToString(),
            ExpectedCost = quote.ExpectedCost,
            ExpectedMarginPercent = ExpectedMarginPercent(quote.Subtotal, quote.DiscountPercent, quote.ExpectedCost),
            AreaSqm = quote.AreaSqm,
            UnitPricePerSqm = quote.UnitPricePerSqm,
            PackageDescription = quote.PackageDescription,
            MaterialRateRevisionId = quote.MaterialRateRevisionId,
            InputPriceOfferId = quote.InputPriceOfferId,
            InputPriceVendorName = quote.InputPriceOffer?.Vendor.CompanyName,
            InputPriceSupplierReference = quote.InputPriceOffer?.SupplierReference,
            InputPriceSnapshotJson = quote.InputPriceSnapshotJson,
            MaterialRateCatalogId = quote.MaterialRateRevision?.CatalogId,
            MaterialRateCatalogCode = quote.MaterialRateRevision?.Catalog?.Code,
            MaterialRateCatalogName = quote.MaterialRateRevision?.Catalog?.Name,
            MaterialRateRevisionVersion = quote.MaterialRateRevision?.Version,
            PricingEffectiveDate = quote.PricingEffectiveDate,
            CatalogUnitPricePerSqm = quote.CatalogUnitPricePerSqm,
            RateSource = quote.RateSource.ToString(),
            RateOverrideReason = quote.RateOverrideReason,
            RateOverrideByUserId = quote.RateOverrideByUserId,
            RateOverrideAt = quote.RateOverrideAt,
            Subtotal = quote.Subtotal,
            DiscountPercent = quote.DiscountPercent,
            VatPercent = quote.VatPercent,
            GrandTotal = quote.GrandTotal,
            Items = quote.Items.OrderBy(i => i.SortOrder).Select(MapItem).ToList(),
            CapturedAt = quote.UpdatedAt,
            IsCurrent = true,
        });

        return new QuoteVersionsResponse { QuoteId = quote.Id, Versions = versions };
    }

    public async Task<byte[]?> ExportSpreadsheetAsync(
        int id, int callerUserId, bool canSeeAll, string languageCode, CancellationToken ct = default)
    {
        var quote = await GetAsync(id, callerUserId, canSeeAll, ct);
        return quote is null ? null : await quoteSpreadsheet.CreateAsync(quote, languageCode, ct);
    }

    // ============================== Internals ==============================

    private async Task<QuoteResponse?> TransitionAsync(
        int id,
        int callerUserId,
        bool canSeeAll,
        QuoteStatus[] allowedFrom,
        QuoteStatus to,
        QuoteWorkflowAction action,
        bool permitted,
        string? note,
        string? rowVersion,
        Action<Quote> beforeSave,
        CancellationToken ct,
        bool requireOpenOpportunity = false,
        DateTime? today = null,
        Func<Quote, Task<string?>>? prepareLog = null,
        int? decisionByUserId = null)
    {
        if (!permitted)
        {
            throw new QuoteOperationException($"Không có quyền thực hiện thao tác {action}.");
        }

        // Include Items so guards like Submit's "BOQ needs ≥ 1 item" can inspect
        // the true row count instead of the default-empty navigation collection.
        await using var tx = (requireOpenOpportunity || prepareLog is not null) && db.Database.CurrentTransaction is null
            ? await RecordArchiving.BeginSerializableAsync(db, ct)
            : null;
        var quote = await ArchivedRecordGuard.Locked<Quote>(db)
            .Include(q => q.Items)
            .Include(q => q.Opportunity)
            .FirstOrDefaultAsync(q => q.Id == id, ct);
        if (quote is null) return null;
        if (!canSeeAll && quote.OwnerUserId != callerUserId) return null;
        RecordArchiving.EnsureActive(quote.ArchivedAt);

        // An opportunity can close after its quote was drafted, so guarding at
        // create is not enough. This sits after the ownership check so a caller
        // without rights hears about the permission, never about the deal's state.
        if (requireOpenOpportunity && ClosedOpportunityReason(quote) is { } reason)
            throw new QuoteOperationException(reason);

        if (requireOpenOpportunity)
            await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, quote.CustomerId, ct);
        CrmConcurrency.Apply(db, quote, rowVersion);

        // Auto-expire before evaluating allowed-from.
        AutoExpireIfNeeded(quote, today ?? await TodayAsync(ct));

        if (!allowedFrom.Contains(quote.Status))
        {
            throw new QuoteOperationException(
                $"Không thể chuyển báo giá từ {quote.Status} sang {to}.");
        }

        var from = quote.Status;
        var evidenceJson = prepareLog is null ? null : await prepareLog(quote);
        beforeSave(quote);
        quote.Status = to;

        var now = DateTime.UtcNow;
        quote.UpdatedAt = now;
        quote.UpdatedByUserId = callerUserId;

        db.QuoteApprovalLogs.Add(new QuoteApprovalLog
        {
            QuoteId = quote.Id,
            Action = action,
            FromStatus = from,
            ToStatus = to,
            ByUserId = decisionByUserId ?? callerUserId,
            EvidenceJson = evidenceJson,
            Note = note,
            CreatedAt = now,
        });
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);

        // Best-effort notification hooks. Failures are logged, never bubble up.
        try
        {
            await FireStatusNotificationsAsync(quote, from, to, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Quote {QuoteId} notification for {Action} failed.", quote.Id, action);
        }

        return await GetAsync(quote.Id, callerUserId, canSeeAll: true, ct);
    }

    private async Task FireStatusNotificationsAsync(Quote quote, QuoteStatus from, QuoteStatus to, CancellationToken ct)
    {
        // Slice 1: emit an in-app notification for the Sales owner on approve /
        // reject / customer-approve / customer-reject / cancel. Recipient
        // lookup for Sales Manager on Submit is deferred to a follow-up slice
        // (needs "users with permission" resolver — parked in NIH-84).
        _ = ct;
        // The chosen approver may not work in CRM (e.g. the Procurement head):
        // tell them in-app with a direct link, not only by email.
        if (to == QuoteStatus.PendingApproval && quote.ApprovalApproverUserId is int approverId)
        {
            await notifications.NotifyFromTemplateAsync(approverId, "quote.approval-requested",
                new Dictionary<string, string> { ["quoteCode"] = quote.Code },
                "Quote", quote.Id, $"/admin/quotes/{quote.Id}");
        }
        if (quote.OwnerUserId is not int ownerId) return;
        if (to is not (QuoteStatus.Approved or QuoteStatus.SentToCustomer
            or QuoteStatus.CustomerApproved or QuoteStatus.Rejected or QuoteStatus.Cancelled))
        {
            return;
        }

        var title = $"Báo giá {quote.Code} · {StatusVi(to)}";
        var body = $"Báo giá {quote.Code} chuyển từ {StatusVi(from)} sang {StatusVi(to)}.";
        await notifications.CreateAsync(ownerId, "crm.quote.status-changed", title, body);
    }

    private static string StatusVi(QuoteStatus s) => s switch
    {
        QuoteStatus.Draft => "Nháp",
        QuoteStatus.PendingApproval => "Chờ duyệt nội bộ",
        QuoteStatus.Approved => "Đã duyệt",
        QuoteStatus.SentToCustomer => "Đã gửi khách",
        QuoteStatus.CustomerApproved => "Đã chốt",
        QuoteStatus.Rejected => "Không thành công",
        QuoteStatus.Expired => "Hết hạn",
        QuoteStatus.Cancelled => "Đã huỷ",
        _ => s.ToString(),
    };

    /// <summary>
    /// Why a quote may no longer move forward, or null. A lost opportunity closes every
    /// quote; a won one keeps its winning quote open so it can be approved for the
    /// contract (an opportunity is sometimes marked Won before its quote exists).
    /// </summary>
    private static string? ClosedOpportunityReason(Quote quote) => quote.Opportunity?.Stage switch
    {
        OpportunityStage.Lost =>
            "Cơ hội của báo giá đã Thua nên báo giá không chuyển tiếp được. Mở lại Cơ hội nếu khách hàng quay lại.",
        OpportunityStage.Won when quote.Opportunity?.WonQuoteId is null =>
            "Cơ hội đã Thắng nhưng chưa gắn báo giá thắng. Hãy chọn báo giá thắng trên Cơ hội trước khi chuyển tiếp báo giá.",
        OpportunityStage.Won when quote.Opportunity?.WonQuoteId != quote.Id =>
            "Cơ hội của báo giá đã Thắng với báo giá khác nên báo giá này không chuyển tiếp được. Dùng báo giá thắng để lập hợp đồng.",
        _ => null,
    };

    private async Task<DateTime> TodayAsync(CancellationToken ct) =>
        DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));

    /// <summary>A quote is valid through its ValidUntil day in the display time zone.</summary>
    private static void AutoExpireIfNeeded(Quote quote, DateTime today)
    {
        if (IsNonTerminal(quote.Status)
            && quote.Status != QuoteStatus.Draft
            && quote.Status != QuoteStatus.PendingApproval
            && quote.ValidUntil < today)
        {
            quote.Status = QuoteStatus.Expired;
        }
    }

    private sealed record FinanceReviewSnapshot(
        WorkPackageStatus PackageStatus,
        FinanceReviewStatus ReviewStatus,
        int? ReviewedQuoteVersion);

    private Task<FinanceReviewSnapshot?> LatestFinanceReviewAsync(
        int quoteId, int? operationalProjectId, CancellationToken ct) =>
        !operationalProjectId.HasValue
            ? Task.FromResult<FinanceReviewSnapshot?>(null)
            : db.DepartmentWorkPackages.AsNoTracking()
                .Where(package => package.SourceQuoteId == quoteId &&
                    package.OperationalProjectId == operationalProjectId &&
                    package.Purpose == WorkPackagePurpose.FinanceCommercialReview &&
                    package.FinanceReview != null)
                .OrderByDescending(package => package.FinanceReview!.ReviewedAt ?? package.FinanceReview!.UpdatedAt)
                .Select(package => new FinanceReviewSnapshot(
                    package.Status,
                    package.FinanceReview!.Status,
                    package.FinanceReview!.ReviewedQuoteVersion))
                .FirstOrDefaultAsync(ct);

    /// <summary>Vietnamese reading of the currency for "bằng chữ" totals.</summary>
    private static string CurrencyWords(string? currency) =>
        string.Equals(currency, "USD", StringComparison.OrdinalIgnoreCase) ? "đô la Mỹ" : "đồng";

    private static bool IsNonTerminal(QuoteStatus s) =>
        s is not QuoteStatus.CustomerApproved
          and not QuoteStatus.Rejected
          and not QuoteStatus.Cancelled;

    private IQueryable<Quote> BuildFiltered(
        int callerUserId, bool canSeeAll,
        QuoteStatus? status, int? opportunityId, int? customerId, int? ownerUserId,
        DateTime? createdFrom, DateTime? createdTo,
        decimal? minValue, decimal? maxValue, string? search,
        string displayCurrency, decimal usdVndRate, bool archived)
    {
        var q = db.Quotes.AsNoTracking().Where(x => (x.ArchivedAt != null) == archived);
        // Everyone in a quote's approval chain sees it: before their turn, while deciding,
        // and after approving, without needing to see every quote (an indexed lookup).
        if (!canSeeAll) q = q.Where(x => x.OwnerUserId == callerUserId ||
            x.ApprovalApproverUserId == callerUserId ||
            x.ChainApprovers.Any(item => item.UserId == callerUserId));
        else if (ownerUserId.HasValue) q = q.Where(x => x.OwnerUserId == ownerUserId.Value);

        if (status.HasValue) q = q.Where(x => x.Status == status.Value);
        if (opportunityId.HasValue) q = q.Where(x => x.OpportunityId == opportunityId.Value);
        if (customerId.HasValue) q = q.Where(x => x.CustomerId == customerId.Value);
        if (createdFrom.HasValue) q = q.Where(x => x.CreatedAt >= createdFrom.Value);
        if (createdTo.HasValue) q = q.Where(x => x.CreatedAt <= createdTo.Value);
        // Filters are entered in the display currency; compare them against each
        // quote's stored amount brought to the same currency.
        var minVnd = minValue.HasValue
            ? MoneyDisplay.Convert(minValue.Value, displayCurrency, "VND", usdVndRate)
            : (decimal?)null;
        var maxVnd = maxValue.HasValue
            ? MoneyDisplay.Convert(maxValue.Value, displayCurrency, "VND", usdVndRate)
            : (decimal?)null;
        var rate = usdVndRate > 0 ? usdVndRate : SiteSettings.DefaultUsdVndRate;
        if (minVnd.HasValue)
        {
            q = q.Where(x => (x.Currency == "USD" ? x.GrandTotal * rate : x.GrandTotal) >= minVnd.Value);
        }
        if (maxVnd.HasValue)
        {
            q = q.Where(x => (x.Currency == "USD" ? x.GrandTotal * rate : x.GrandTotal) <= maxVnd.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var like = $"%{search.Trim()}%";
            q = q.Where(x =>
                EF.Functions.Like(x.Code, like)
                || x.Opportunity != null && EF.Functions.Like(x.Opportunity.Name, like)
                || EF.Functions.Like(x.Customer.Name, like));
        }
        return q;
    }

    private async Task LockQuoteCodeAsync(int year, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null || !db.Database.IsSqlServer()) return;
        var codeLockResource = $"QuoteCode:{year}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @lockResult int; EXEC @lockResult = sp_getapplock @Resource={codeLockResource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @lockResult < 0 THROW 51000, 'Unable to acquire Quote code lock.', 1;",
            ct);
    }

    private async Task<string> GenerateCodeAsync(int year, CancellationToken ct)
    {
        var prefix = $"QT-{year}-";
        var lastNumber = await db.Quotes.AsNoTracking()
            .Where(q => q.Code.StartsWith(prefix))
            .OrderByDescending(q => q.Code)
            .Select(q => q.Code)
            .FirstOrDefaultAsync(ct);
        int next = 1;
        if (lastNumber is not null && int.TryParse(lastNumber[prefix.Length..], out var parsed))
        {
            next = parsed + 1;
        }
        return $"{prefix}{next:D4}";
    }

    private static async Task<IDisposable> AcquireQuoteCodeGateAsync(CancellationToken ct)
    {
        await QuoteCodeGate.WaitAsync(ct);
        return new QuoteCodeGateLease();
    }

    private sealed class QuoteCodeGateLease : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            QuoteCodeGate.Release();
        }
    }

    private sealed record ResolvedRate(
        MaterialRateRevision Revision,
        DateOnly EffectiveDate,
        decimal CatalogUnitPrice,
        decimal AppliedUnitPrice,
        string Currency,
        QuoteRateSource Source,
        string? OverrideReason,
        int? OverrideByUserId,
        DateTime? OverrideAt);

    private async Task<ResolvedRate> ResolveNewRateAsync(
        int? catalogId,
        DateOnly? effectiveDate,
        decimal? requestedUnitPrice,
        string? overrideReason,
        int callerUserId,
        bool canOverrideRate,
        CancellationToken ct)
    {
        if (!catalogId.HasValue)
            throw new QuoteOperationException("Báo giá Suất đầu tư phải chọn danh mục đơn giá vật liệu.");
        if (!effectiveDate.HasValue)
            throw new QuoteOperationException("Báo giá Suất đầu tư phải chọn ngày áp dụng đơn giá.");
        return await ResolveCatalogRateAsync(catalogId.Value, effectiveDate.Value, requestedUnitPrice,
            overrideReason, callerUserId, canOverrideRate, ct);
    }

    private async Task<ResolvedRate?> ResolveUpdatedRateAsync(
        Quote quote,
        UpdateQuoteRequest request,
        int callerUserId,
        bool canOverrideRate,
        CancellationToken ct)
    {
        if (!quote.MaterialRateRevisionId.HasValue && !request.MaterialRateCatalogId.HasValue)
            return null;

        var catalogId = request.MaterialRateCatalogId ?? await db.MaterialRateRevisions.AsNoTracking()
            .Where(revision => revision.Id == quote.MaterialRateRevisionId)
            .Select(revision => (int?)revision.CatalogId)
            .SingleOrDefaultAsync(ct)
            ?? throw new QuoteOperationException("Không tìm thấy nguồn đơn giá của báo giá.");
        var effectiveDate = request.PricingEffectiveDate ?? quote.PricingEffectiveDate
            ?? throw new QuoteOperationException("Báo giá thiếu ngày áp dụng đơn giá.");
        return await ResolveCatalogRateAsync(catalogId, effectiveDate, request.UnitPricePerSqm,
            request.RateOverrideReason, callerUserId, canOverrideRate, ct);
    }

    private async Task<ResolvedRate> ResolveCatalogRateAsync(
        int catalogId,
        DateOnly effectiveDate,
        decimal? requestedUnitPrice,
        string? overrideReason,
        int callerUserId,
        bool canOverrideRate,
        CancellationToken ct)
    {
        var revision = await db.MaterialRateRevisions.AsNoTracking()
            .Include(item => item.Catalog)
            .Include(item => item.Lines)
            .Where(item => item.CatalogId == catalogId &&
                item.Catalog.CatalogType == MaterialRateCatalogType.InvestmentRate && item.Catalog.IsActive &&
                item.Status == MaterialRateRevisionStatus.Approved &&
                item.EffectiveFrom <= effectiveDate &&
                (!item.EffectiveTo.HasValue || item.EffectiveTo.Value >= effectiveDate))
            .OrderByDescending(item => item.EffectiveFrom)
            .ThenByDescending(item => item.Version)
            .FirstOrDefaultAsync(ct)
            ?? throw new QuoteOperationException("Không có phiên bản đơn giá đã duyệt có hiệu lực cho ngày đã chọn.");
        var catalogUnitPrice = RoundMoney(revision.TotalRatePerSqm);
        if (catalogUnitPrice <= 0)
            throw new QuoteOperationException("Phiên bản đơn giá có hiệu lực phải có tổng đơn giá/m² lớn hơn 0.");
        var currency = DisplaySettings.NormalizeCurrencyOrDefault(revision.Catalog.Currency);

        var appliedUnitPrice = requestedUnitPrice ?? catalogUnitPrice;
        if (appliedUnitPrice == catalogUnitPrice)
            return new ResolvedRate(revision, effectiveDate, catalogUnitPrice, appliedUnitPrice,
                currency, QuoteRateSource.Catalog, null, null, null);

        if (!canOverrideRate)
            throw new QuoteOperationException("Không có quyền ghi đè đơn giá danh mục.");
        var reason = overrideReason?.Trim();
        if (reason is null || reason.Length is < 10 or > 500 || !ContainsVietnamese(reason))
            throw new QuoteOperationException("Lý do ghi đè đơn giá phải bằng tiếng Việt và dài từ 10 đến 500 ký tự.");
        return new ResolvedRate(revision, effectiveDate, catalogUnitPrice, appliedUnitPrice,
            currency, QuoteRateSource.Override, reason, callerUserId, DateTime.UtcNow);
    }

    private static bool ContainsVietnamese(string value) => value.Any(character =>
        "ăâđêôơưĂÂĐÊÔƠƯáàảãạấầẩẫậắằẳẵặéèẻẽẹếềểễệíìỉĩịóòỏõọốồổỗộớờởỡợúùủũụứừửữựýỳỷỹỵÁÀẢÃẠẤẦẨẪẬẮẰẲẴẶÉÈẺẼẸẾỀỂỄỆÍÌỈĨỊÓÒỎÕỌỐỒỔỖỘỚỜỞỠỢÚÙỦŨỤỨỪỬỮỰÝỲỶỸỴ".Contains(character));

    /// <summary>
    /// Whether the payload differs from the stored quote at all, and whether it
    /// differs in a way that affects price.
    ///
    /// <c>Material</c> decides the version bump; <c>Any</c> decides whether an
    /// Update log is written. Separating the two matters: "nothing changed" and
    /// "something changed that does not move the price" are different events.
    /// </summary>
    private readonly record struct QuoteChangeSet(bool Any, bool Material);

    private async Task<ProcurementInputPriceOffer?> ResolveInputPriceOfferAsync(
        int? offerId, int? projectId, int? quoteId, CancellationToken ct)
    {
        if (!offerId.HasValue) return null;
        if (!projectId.HasValue)
            throw new QuoteOperationException("Báo giá phải gắn Dự án trước khi sử dụng giá đầu vào Cung ứng.");
        var offer = await db.ProcurementInputPriceOffers.AsNoTracking()
            .Include(item => item.Vendor).Include(item => item.Lines)
            .Include(item => item.WorkPackage)
            .SingleOrDefaultAsync(item => item.Id == offerId.Value, ct)
            ?? throw new QuoteOperationException("Giá đầu vào Cung ứng không tồn tại.");
        if (offer.WorkPackage.OperationalProjectId != projectId ||
            offer.WorkPackage.Purpose != WorkPackagePurpose.ProcurementInputPricing)
            throw new QuoteOperationException("Giá đầu vào phải thuộc đúng Dự án và nhóm việc Cung ứng tiền hợp đồng.");
        if (offer.WorkPackage.SourceQuoteId.HasValue && offer.WorkPackage.SourceQuoteId != quoteId)
            throw new QuoteOperationException("Giá đầu vào đã gắn với Báo giá khác và không thể dùng cho Báo giá này.");
        if (offer.Status != InputPriceOfferStatus.Approved)
            throw new QuoteOperationException("Chỉ giá đầu vào đã duyệt mới được dùng cho báo giá đầu ra.");
        if (offer.ValidUntil < DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct)))
            throw new QuoteOperationException("Giá đầu vào đã hết hiệu lực và không thể dùng cho báo giá.");
        return offer;
    }

    private static string SerializeInputPriceOffer(ProcurementInputPriceOffer offer) => JsonSerializer.Serialize(new
    {
        offer.Id,
        offer.WorkPackageId,
        offer.VendorId,
        VendorCode = offer.Vendor.VendorCode,
        VendorName = offer.Vendor.CompanyName,
        VendorType = offer.Vendor.VendorType.ToString(),
        offer.SupplierReference,
        offer.Currency,
        offer.ValidUntil,
        Lines = offer.Lines.OrderBy(line => line.SortOrder).Select(line => new
        {
            line.ItemCode,
            line.Description,
            line.Unit,
            line.Quantity,
            line.UnitPrice,
            line.VatPercent,
            line.Amount,
            line.SortOrder,
        }),
    });

    private static QuoteChangeSet DetectChanges(Quote quote, UpdateQuoteRequest request, QuoteMethod method, bool keptFileRepriced)
    {
        // Normalise null to zero before comparing: the frontend sends 0 for a blank
        // field, and without this every save would look like a change.
        static decimal N(decimal? value) => value ?? 0m;
        static string? S(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        var material = quote.Method != method;
        // Omitted (null) keeps the current value, so only a given value counts as a change.
        material |= request.Type.HasValue && request.Type != quote.Type;
        material |= request.ExpectedCost.HasValue && request.ExpectedCost != quote.ExpectedCost;

        if (method == QuoteMethod.UnitCost)
        {
            material |= N(quote.AreaSqm) != N(request.AreaSqm);
            material |= N(quote.UnitPricePerSqm) != N(request.UnitPricePerSqm);
            material |= S(quote.PackageDescription) != S(request.PackageDescription);
        }
        else
        {
            material |= quote.ProjectBoqRevisionId != request.ProjectBoqRevisionId;
            material |= keptFileRepriced;
        }

        material |= quote.DiscountPercent != request.DiscountPercent;
        material |= quote.InputPriceOfferId != request.InputPriceOfferId;
        material |= quote.VatPercent != (request.VatPercent ?? 8m);

        if (request.ValidUntil.HasValue)
        {
            // Validity is a day: the same day with another clock time is not a change.
            material |= quote.ValidUntil?.Date != request.ValidUntil.Value.Date;
        }

        // Not price-affecting, but still worth a trace.
        var cosmetic = S(quote.Note) != S(request.Note)
            || (request.OwnerUserId.HasValue && request.OwnerUserId.Value != quote.OwnerUserId)
            || (request.ExpiryReminderDays.HasValue && request.ExpiryReminderDays.Value != quote.ExpiryReminderDays);

        return new QuoteChangeSet(Any: material || cosmetic, Material: material);
    }

    private static void RejectBoqLineSources(int? catalogId, List<QuoteItemInput>? items)
    {
        if (catalogId.HasValue)
            throw new QuoteOperationException("Báo giá BOQ không dùng danh mục đơn giá; số liệu lấy từ BOQ dự án đã duyệt.");
        if (items is { Count: > 0 })
            throw new QuoteOperationException("Dòng báo giá BOQ lấy từ BOQ dự án đã duyệt, không nhập tay.");
    }

    private static IQueryable<ProjectBoqRevision> ApprovedProjectBoqs(AppDbContext db, int projectId) =>
        db.ProjectBoqRevisions.AsNoTracking().Where(revision => revision.OperationalProjectId == projectId &&
            (revision.Status == ProjectBoqRevisionStatus.Approved || revision.Status == ProjectBoqRevisionStatus.TenderApproved));

    // Returns the revision to copy, or null when the quote keeps the revision it already has.
    private async Task<ProjectBoqRevision?> ResolveProjectBoqAsync(
        int? projectId, int? requestedId, int? currentId, CancellationToken ct)
    {
        if (!requestedId.HasValue)
            throw new QuoteOperationException("Báo giá BOQ phải lấy số liệu từ BOQ dự án đã duyệt.");
        if (requestedId == currentId) return null;
        if (!projectId.HasValue)
            throw new QuoteOperationException("Báo giá phải gắn Dự án trước khi lấy BOQ dự án.");
        var latest = await ApprovedProjectBoqs(db, projectId.Value).Include(revision => revision.Lines)
            .OrderByDescending(revision => revision.RevisionNumber).FirstOrDefaultAsync(ct)
            ?? throw new QuoteOperationException("Dự án chưa có BOQ đã duyệt. Cung ứng upload BOQ trong nhóm công việc yêu cầu giá đầu vào để người phụ trách nhóm duyệt.");
        if (latest.Id != requestedId)
            throw new QuoteOperationException($"Chỉ áp dụng được BOQ dự án đã duyệt mới nhất (R{latest.RevisionNumber}).");
        if (!string.Equals(latest.Currency, "VND", StringComparison.OrdinalIgnoreCase))
            throw new QuoteOperationException("Báo giá chỉ lập bằng VND; BOQ dự án dùng tiền tệ khác.");
        // A kept-file BOQ ("Mẫu BOQ khác") has no lines by design; Sales types the price instead (FR-004b).
        if (latest.Lines.Count == 0 && !latest.IsKeptFile)
            throw new QuoteOperationException("BOQ dự án đã duyệt không có dòng nào.");
        return latest;
    }

    private static void ApplyProjectBoq(Quote quote, ProjectBoqRevision revision, decimal? manualSubtotal)
    {
        quote.ProjectBoqRevisionId = revision.Id;
        if (revision.IsKeptFile)
        {
            // Owner decision 2026-12-09: a kept-file BOQ does not block the quote; Sales types the price from the file.
            if (manualSubtotal is not > 0m || manualSubtotal > ProjectBoqTemplateCatalog.MaxKeptFileTotal)
                throw new QuoteOperationException(
                    $"BOQ dự án R{revision.RevisionNumber} là Mẫu BOQ khác: chỉ có file, không có dòng hạng mục. Nhập tổng giá trị báo giá (trước chiết khấu và VAT) theo file BOQ, ví dụ 1.250.000.000.",
                    "QUOTE_BOQ_MANUAL_SUBTOTAL_REQUIRED", new Dictionary<string, object> { ["revision"] = revision.RevisionNumber });
            var amount = RoundMoney(manualSubtotal.Value);
            quote.Items = [new QuoteItem
            {
                Name = revision.SourceFileName ?? $"BOQ R{revision.RevisionNumber}",
                Quantity = 1m,
                UnitPrice = amount,
                Amount = amount,
                SortOrder = 1,
            }];
            return;
        }
        quote.Items = revision.Lines.OrderBy(line => line.SortOrder).ThenBy(line => line.Id)
            .Select((line, index) => new QuoteItem
            {
                ItemCode = line.ItemCode,
                Name = line.Description,
                Unit = line.Unit,
                Quantity = line.ApprovedQuantity,
                UnitPrice = line.BudgetUnitPrice,
                Amount = RoundMoney(line.Amount),
                SortOrder = index + 1,
                SheetName = line.SheetName,
                PriceMissing = line.PriceMissing,
            }).ToList();
    }

    private static async Task EnsureProjectBoqCurrentAsync(AppDbContext db, Quote quote, CancellationToken ct)
    {
        if (quote.Method != QuoteMethod.Boq) return;
        if (!quote.ProjectBoqRevisionId.HasValue || !quote.OperationalProjectId.HasValue)
            throw new QuoteOperationException("Báo giá BOQ phải lấy số liệu từ BOQ dự án đã duyệt. Hãy áp dụng BOQ dự án trước khi gửi duyệt.");
        var latest = await ApprovedProjectBoqs(db, quote.OperationalProjectId.Value)
            .OrderByDescending(revision => revision.RevisionNumber)
            .Select(revision => new { revision.Id, revision.RevisionNumber }).FirstOrDefaultAsync(ct);
        if (latest is null)
            throw new QuoteOperationException("Báo giá BOQ phải lấy số liệu từ BOQ dự án đã duyệt. Hãy áp dụng BOQ dự án trước khi gửi duyệt.");
        if (latest.Id != quote.ProjectBoqRevisionId)
            throw new QuoteOperationException($"BOQ dự án đã có bản duyệt mới hơn (R{latest.RevisionNumber}). Hãy áp dụng lại trước khi gửi duyệt.");
    }

    private static readonly ContractType[] QuoteTypes =
        [ContractType.Design, ContractType.Construction, ContractType.DesignAndBuild];

    private static void EnsureQuoteType(ContractType? type)
    {
        if (type.HasValue && !QuoteTypes.Contains(type.Value))
            throw new QuoteOperationException("Loại báo giá phải là Thiết kế, Thi công hoặc Thiết kế và thi công.");
    }

    /// <summary>
    /// Expected margin in percent of the price before VAT after discount, to one decimal.
    /// Null when the cost is missing or the price is not above 0.
    /// </summary>
    public static decimal? ExpectedMarginPercent(decimal subtotal, decimal discountPercent, decimal? expectedCost)
    {
        var price = subtotal * (1 - discountPercent / 100m);
        if (expectedCost is not { } cost || price <= 0m) return null;
        return Math.Round((price - cost) / price * 100m, 1, MidpointRounding.AwayFromZero);
    }

    internal static async Task EnsureReadyForApprovalAsync(AppDbContext db, Quote quote, CancellationToken ct)
    {
        var today = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));
        if (!quote.ValidUntil.HasValue || quote.ValidUntil < today)
            throw new QuoteOperationException("Hãy nhập hạn hiệu lực còn hạn trước khi gửi duyệt.",
                "QUOTE_VALIDITY_REQUIRED", new Dictionary<string, object> { ["field"] = "validUntil" });
        if (quote.Method == QuoteMethod.File)
        {
            var mainFiles = await db.QuoteDocuments.AsNoTracking()
                .Where(document => document.QuoteId == quote.Id && document.IsMain)
                .Select(document => document.Id).Take(2).ToListAsync(ct);
            if (mainFiles.Count != 1)
                throw FileQuoteError("QUOTE_FILE_MAIN_REQUIRED", "file");

            var submittedEvidence = await db.QuoteApprovalLogs.AsNoTracking()
                .Where(log => log.QuoteId == quote.Id && log.Action == QuoteWorkflowAction.Submit)
                .OrderByDescending(log => log.CreatedAt).ThenByDescending(log => log.Id)
                .Select(log => log.EvidenceJson).FirstOrDefaultAsync(ct);
            if (submittedEvidence is not null &&
                JsonSerializer.Deserialize<QuoteApprovalEvidence>(submittedEvidence, EvidenceJsonOptions) is { } evidence &&
                evidence.MainDocumentId == mainFiles[0] &&
                (evidence.SubtotalBeforeTax != quote.Subtotal || evidence.GrandTotal != quote.GrandTotal ||
                 evidence.QuoteType.HasValue && evidence.QuoteType != quote.Type))
                throw FileQuoteError("QUOTE_FILE_MAIN_UPDATE_REQUIRED", "file");
        }
        if (quote.Subtotal <= 0 || quote.GrandTotal <= 0)
            throw new QuoteOperationException("Báo giá phải có tổng > 0.",
                "QUOTE_TOTAL_REQUIRED", new Dictionary<string, object> { ["field"] = "subtotal" });

        await EnsureProjectBoqCurrentAsync(db, quote, ct);
        if (quote.Method == QuoteMethod.Boq && !await db.QuoteItems.AnyAsync(item => item.QuoteId == quote.Id, ct))
            throw new QuoteOperationException("Báo giá BOQ phải có ít nhất 1 dòng hạng mục.");
        if (quote.Type is null)
            throw new QuoteOperationException("Chọn loại báo giá trước khi gửi duyệt.",
                "QUOTE_TYPE_REQUIRED", new Dictionary<string, object> { ["field"] = "type" });
        EnsureQuoteType(quote.Type);
        if (quote.ExpectedCost is not >= 0m)
            throw new QuoteOperationException("Nhập chi phí dự kiến (từ 0 trở lên) trước khi gửi duyệt.",
                "QUOTE_EXPECTED_COST_REQUIRED", new Dictionary<string, object> { ["field"] = "expectedCost" });
        var threshold = await SiteSettingsService.GetQuoteMinMarginPercentAsync(db, ct);
        var margin = ExpectedMarginPercent(quote.Subtotal, quote.DiscountPercent, quote.ExpectedCost);
        if (threshold is { } minimum && margin is { } actual && actual < minimum)
        {
            var vi = System.Globalization.CultureInfo.InvariantCulture;
            throw new QuoteOperationException(
                $"Biên lợi nhuận dự kiến {actual.ToString("0.0", vi)}% thấp hơn ngưỡng tối thiểu {minimum.ToString("0.#", vi)}%. Điều chỉnh giá hoặc chi phí trước khi gửi duyệt.",
                "QUOTE_MARGIN_BELOW_THRESHOLD",
                new Dictionary<string, object> { ["margin"] = actual, ["threshold"] = minimum });
        }
    }

    private static void RecomputeTotals(Quote quote)
    {
        var subtotal = quote.Method switch
        {
            QuoteMethod.File => quote.Subtotal,
            QuoteMethod.Boq => quote.Items.Sum(i => i.Amount),
            _ => RoundMoney((quote.AreaSqm ?? 0m) * (quote.UnitPricePerSqm ?? 0m)),
        };
        if (quote.Method == QuoteMethod.File) quote.DiscountPercent = 0m;

        var afterDiscount = subtotal * (1 - quote.DiscountPercent / 100m);
        var vat = afterDiscount * (quote.VatPercent / 100m);
        var grand = RoundMoney(afterDiscount + vat);

        quote.Subtotal = RoundMoney(subtotal);
        quote.GrandTotal = grand;
    }

    private static void ValidateMethodPayload(
        QuoteMethod method,
        decimal? area,
        decimal? unitPrice,
        decimal discountPercent,
        decimal vatPercent)
    {
        if (discountPercent is < 0 or > 100 || vatPercent is < 0 or > 100)
            throw new QuoteOperationException("Thuế và chiết khấu phải nằm trong khoảng từ 0 đến 100%.");
        if (!HasScale(discountPercent, 2) || !HasScale(vatPercent, 2))
            throw new QuoteOperationException("Thuế và chiết khấu tối đa 2 số lẻ, ví dụ: 8.25%.");

        if (method == QuoteMethod.UnitCost)
        {
            if (area is null || area <= 0)
                throw new QuoteOperationException("Suất đầu tư: Diện tích m² phải > 0.");
            if (unitPrice is null || unitPrice <= 0)
                throw new QuoteOperationException("Suất đầu tư: Đơn giá/m² phải > 0.");
            if (!HasScale(area.Value, 2) || !HasScale(unitPrice.Value, 2))
                throw new QuoteOperationException("Suất đầu tư: diện tích và đơn giá/m² tối đa 2 số lẻ, ví dụ: 125,50.");
            if (area > MaxMoney || unitPrice > MaxMoney || area > MaxMoney / unitPrice)
                throw new QuoteOperationException("Suất đầu tư: giá trị Báo giá vượt giới hạn lưu trữ.");
        }
        // BOQ lines are copied from the approved project BOQ; RecomputeTotals bounds their sum.
    }

    private static decimal RoundMoney(decimal value)
    {
        var rounded = decimal.Round(value, 2, MidpointRounding.AwayFromZero);
        if (rounded < 0 || rounded > MaxMoney)
        {
            throw new QuoteOperationException("Giá trị Báo giá vượt giới hạn lưu trữ.");
        }
        return rounded;
    }

    private static bool HasScale(decimal value, int scale) => decimal.Round(value, scale) == value;

    private static QuoteVersionSnapshot SnapshotOf(Quote q, DateTime now, int by) => new()
    {
        QuoteId = q.Id,
        VersionNumber = q.Version,
        Method = q.Method,
        Type = q.Type,
        ExpectedCost = q.ExpectedCost,
        AreaSqm = q.AreaSqm,
        UnitPricePerSqm = q.UnitPricePerSqm,
        PackageDescription = q.PackageDescription,
        MaterialRateRevisionId = q.MaterialRateRevisionId,
        ProjectBoqRevisionId = q.ProjectBoqRevisionId,
        InputPriceOfferId = q.InputPriceOfferId,
        InputPriceSnapshotJson = q.InputPriceSnapshotJson,
        PricingEffectiveDate = q.PricingEffectiveDate,
        CatalogUnitPricePerSqm = q.CatalogUnitPricePerSqm,
        RateSource = q.RateSource,
        RateOverrideReason = q.RateOverrideReason,
        RateOverrideByUserId = q.RateOverrideByUserId,
        RateOverrideAt = q.RateOverrideAt,
        Subtotal = q.Subtotal,
        DiscountPercent = q.DiscountPercent,
        VatPercent = q.VatPercent,
        GrandTotal = q.GrandTotal,
        ItemsJson = JsonSerializer.Serialize(q.Items.OrderBy(i => i.SortOrder).Select(MapItem)),
        CreatedAt = now,
        CreatedByUserId = by,
    };

    private static List<QuoteItemResponse> DeserializeItems(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<QuoteItemResponse>>(json) ?? new();
        }
        catch (JsonException)
        {
            return new List<QuoteItemResponse>();
        }
    }

    private static QuoteItemResponse MapItem(QuoteItem i) => new()
    {
        Id = i.Id,
        ItemCode = i.ItemCode,
        Name = i.Name,
        Unit = i.Unit,
        Quantity = i.Quantity,
        UnitPrice = i.UnitPrice,
        Amount = i.Amount,
        SortOrder = i.SortOrder,
        SheetName = i.SheetName,
        PriceMissing = i.PriceMissing,
    };

    /// <summary>
    /// Marks waiting approvers who can no longer approve, so the quote says so before anyone
    /// presses a button, and Sales can take it back when the current one is affected.
    /// </summary>
    private async Task<QuoteResponse> WithApproverAvailabilityAsync(QuoteResponse response, CancellationToken ct)
    {
        if (response.Status != nameof(QuoteStatus.PendingApproval)) return response;
        // The person the quote is with, judged by the rule deciding and withdrawing use: the
        // current step's, or none when there is no valid current step.
        var currentRuleKey = response.ApprovalSteps.FirstOrDefault(step => step.State == "Current")?.RuleKey ?? "";
        var open = response.ApprovalSteps.Where(step => step.State != "Approved")
            .Select(step => (step.ApproverUserId, step.RuleKey)).ToList();
        if (response.ApprovalApproverUserId is int approverId) open.Add((approverId, currentRuleKey));
        var canDecide = await approvalEmails.CanDecideAsync(open, ct);
        var authors = await QuoteAuthorsAsync(response.Id, ct);
        response.ApprovalApproverAvailable = response.ApprovalApproverUserId is int current &&
            MayStillDecide(current, authors) && canDecide.Contains((current, currentRuleKey));
        for (var index = 0; index < response.ApprovalSteps.Count; index++)
        {
            var step = response.ApprovalSteps[index];
            if (step.State == "Approved") continue;
            response.ApprovalSteps[index] = step with
            {
                Available = MayStillDecide(step.ApproverUserId, authors) &&
                    canDecide.Contains((step.ApproverUserId, step.RuleKey)),
            };
        }
        return response;
    }

    private static List<QuoteApprovalStepResponse> MapApprovalSteps(Quote q) =>
        QuoteApprovalChain.MapSteps(q.ApprovalStepsJson, q.Status == QuoteStatus.PendingApproval, q.ApprovalStepIndex);

    private static QuoteResponse Map(Quote q, DateTime today) => new()
    {
        Id = q.Id,
        ArchivedAt = q.ArchivedAt,
        ArchiveReason = q.ArchiveReason,
        RestoreUntil = q.RestoreUntil,
        Code = q.Code,
        OpportunityId = q.OpportunityId,
        OpportunityName = q.Opportunity?.Name,
        CustomerId = q.CustomerId,
        CustomerName = q.Customer?.Name,
        CustomerArchived = q.Customer?.ArchivedAt != null,
        ProjectNameText = q.ProjectNameText,
        ProjectName = q.OperationalProject?.Name,
        OperationalProjectId = q.OperationalProjectId,
        OwnerUserId = q.OwnerUserId,
        CreatedByUserId = q.CreatedByUserId,
        OwnerName = q.Owner?.FullName,
        Method = q.Method.ToString(),
        Version = q.Version,
        Currency = q.Currency,
        Type = q.Type?.ToString(),
        ExpectedCost = q.ExpectedCost,
        ExpectedMarginPercent = ExpectedMarginPercent(q.Subtotal, q.DiscountPercent, q.ExpectedCost),
        AreaSqm = q.AreaSqm,
        UnitPricePerSqm = q.UnitPricePerSqm,
        PackageDescription = q.PackageDescription,
        MaterialRateRevisionId = q.MaterialRateRevisionId,
        InputPriceOfferId = q.InputPriceOfferId,
        InputPriceVendorName = q.InputPriceOffer?.Vendor.CompanyName,
        InputPriceSupplierReference = q.InputPriceOffer?.SupplierReference,
        InputPriceSnapshotJson = q.InputPriceSnapshotJson,
        MaterialRateCatalogId = q.MaterialRateRevision?.CatalogId,
        MaterialRateCatalogCode = q.MaterialRateRevision?.Catalog?.Code,
        MaterialRateCatalogName = q.MaterialRateRevision?.Catalog?.Name,
        MaterialRateRevisionVersion = q.MaterialRateRevision?.Version,
        ProjectBoqRevisionId = q.ProjectBoqRevisionId,
        ProjectBoqRevisionNumber = q.ProjectBoqRevision?.RevisionNumber,
        PricingEffectiveDate = q.PricingEffectiveDate,
        CatalogUnitPricePerSqm = q.CatalogUnitPricePerSqm,
        RateSource = q.RateSource.ToString(),
        RateOverrideReason = q.RateOverrideReason,
        RateOverrideByUserId = q.RateOverrideByUserId,
        RateOverrideAt = q.RateOverrideAt,
        Subtotal = q.Subtotal,
        DiscountPercent = q.DiscountPercent,
        VatPercent = q.VatPercent,
        GrandTotal = q.GrandTotal,
        GrandTotalInWords = VietnameseNumberFormatter.ToWords(q.GrandTotal, CurrencyWords(q.Currency)),
        Status = q.Status.ToString(),
        ValidUntil = q.ValidUntil,
        ExpiryReminderDays = q.ExpiryReminderDays,
        IsExpired = IsNonTerminal(q.Status) && q.ValidUntil < today,
        Note = q.Note,
        SubmittedAt = q.SubmittedAt,
        ApprovalApproverUserId = q.ApprovalApproverUserId,
        ApprovalApproverName = q.ApprovalApprover?.FullName,
        ApprovedAt = q.ApprovedAt,
        SentAt = q.SentAt,
        ClosedAt = q.ClosedAt,
        CreatedAt = q.CreatedAt,
        UpdatedAt = q.UpdatedAt,
        RowVersion = CrmConcurrency.Encode(q.RowVersion),
        Items = q.Items?.OrderBy(i => i.SortOrder).Select(MapItem).ToList() ?? new(),
        ApprovalSteps = MapApprovalSteps(q),
        ApprovalLogs = MapApprovalLogs(q.ApprovalLogs),
    };

    private static List<QuoteApprovalLogResponse> MapApprovalLogs(IEnumerable<QuoteApprovalLog> logs)
    {
        int? submitLogId = null;
        var mapped = new List<QuoteApprovalLogResponse>();
        foreach (var log in logs.OrderBy(item => item.CreatedAt).ThenBy(item => item.Id))
        {
            if (log.Action == QuoteWorkflowAction.Submit) submitLogId = log.Id;
            mapped.Add(new QuoteApprovalLogResponse
            {
                Id = log.Id,
                Action = log.Action.ToString(),
                FromStatus = log.FromStatus?.ToString(),
                ToStatus = log.ToStatus.ToString(),
                ByUserId = log.ByUserId,
                ByUserName = log.By?.FullName,
                Note = log.Note,
                CreatedAt = log.CreatedAt,
                Evidence = log.Action == QuoteWorkflowAction.Submit && log.EvidenceJson is not null
                    ? JsonSerializer.Deserialize<QuoteApprovalEvidence>(log.EvidenceJson, EvidenceJsonOptions) : null,
                SubmitLogId = log.Action is QuoteWorkflowAction.ApproveStep or QuoteWorkflowAction.Approve
                    or QuoteWorkflowAction.RejectInternal or QuoteWorkflowAction.WithdrawApproval ? submitLogId : null,
            });
        }
        return mapped;
    }
}
