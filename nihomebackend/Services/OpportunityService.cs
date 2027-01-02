using System.Data;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public class OpportunityService(
    AppDbContext db,
    INotificationService notifications,
    IQuoteDocumentService quoteDocumentService,
    ILogger<OpportunityService> logger,
    IProjectDocumentStagingService projectDocuments,
    IOpportunityClosureInvariantService closureInvariant,
    IDesignProjectService designProjects,
    IProjectAccessService projectAccess, IPermissionService? permissions = null,
    IDesignProjectCreatedNotifier? designCreatedNotifier = null,
    IHttpContextAccessor? httpContext = null) : IOpportunityService
{
    private const int MaxPageSize = 100;
    private const string LostReasonMasterDataCategory = "opportunity_lost_reason";
    private const string OpportunityAssignedTemplate = "opportunity.assigned";
    private const string OpportunityStageChangedTemplate = "opportunity.stage-changed";
    private const string SignedContractRequiredCode = "OPPORTUNITY_SIGNED_CONTRACT_REQUIRED";

    // -------- List / Pipeline / Get --------

    public async Task<OpportunityListResponse> ListAsync(
        int callerUserId,
        bool canSeeAll,
        OpportunityStage? stage = null,
        int? customerId = null,
        int? ownerUserId = null,
        DateTime? expectedCloseFrom = null,
        DateTime? expectedCloseTo = null,
        decimal? minValue = null,
        decimal? maxValue = null,
        string? search = null,
        int page = 1,
        int pageSize = 20,
        bool quoteEligibleOnly = false,
        bool archived = false,
        CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 1;
        if (pageSize > MaxPageSize) pageSize = MaxPageSize;

        var (displayCurrency, usdVndRate) = await SystemCurrency.ResolveDisplayAsync(db, ct);
        var query = BuildFilteredQuery(
            callerUserId, canSeeAll, stage: null, customerId, ownerUserId,
            expectedCloseFrom, expectedCloseTo, minValue, maxValue, search,
            displayCurrency, usdVndRate, archived);

        if (quoteEligibleOnly)
        {
            var eligibleIds = QuoteService.EligibleOpportunityIds(db);
            query = query.Where(opportunity => eligibleIds.Contains(opportunity.Id));
        }

        // Quick views show what each would hold, so count before applying the chosen one.
        var stageCounts = await query.GroupBy(o => o.Stage)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToListAsync(ct);
        if (stage.HasValue) query = query.Where(o => o.Stage == stage.Value);

        var total = await query.CountAsync(ct);

        // Spec NIH-88: default sort = ExpectedCloseDate ASC so the deals
        // closing soonest surface first. Nulls (no expected close date set)
        // land at the bottom via the OrderBy(x => x.ExpectedCloseDate == null)
        // trick so they don't hide near-term deals.
        var rows = await query
            .OrderBy(o => o.ExpectedCloseDate == null)
            .ThenBy(o => o.ExpectedCloseDate)
            .ThenByDescending(o => o.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new
            {
                Opportunity = o,
                CustomerName = o.Customer.Name,
                CustomerArchived = o.Customer.ArchivedAt != null,
                OwnerName = o.Owner != null ? o.Owner.FullName : null,
            })
            .ToListAsync(ct);

        return new OpportunityListResponse
        {
            Total = total,
            StageCounts = stageCounts.ToDictionary(row => row.Key.ToString(), row => row.Count),
            Page = page,
            PageSize = pageSize,
            Items = rows
                .Select(r => Map(r.Opportunity, r.CustomerName, r.OwnerName, activities: null, customerArchived: r.CustomerArchived))
                .ToList(),
        };
    }

    public async Task<OpportunityPipelineResponse> GetPipelineAsync(
        int callerUserId,
        bool canSeeAll,
        int? ownerUserId = null,
        int? customerId = null,
        DateTime? expectedCloseFrom = null,
        DateTime? expectedCloseTo = null,
        decimal? minValue = null,
        decimal? maxValue = null,
        CancellationToken ct = default)
    {
        var (displayCurrency, usdVndRate) = await SystemCurrency.ResolveDisplayAsync(db, ct);
        var query = BuildFilteredQuery(
            callerUserId, canSeeAll,
            stage: null, customerId, ownerUserId,
            expectedCloseFrom, expectedCloseTo, minValue, maxValue, search: null,
            displayCurrency, usdVndRate);

        var rows = await query
            .Select(o => new
            {
                Opportunity = o,
                CustomerName = o.Customer.Name,
                CustomerArchived = o.Customer.ArchivedAt != null,
                OwnerName = o.Owner != null ? o.Owner.FullName : null,
            })
            .ToListAsync(ct);

        // Ordering by the display value keeps mixed-currency columns sorted by
        // the number the board is actually showing.
        rows = rows
            .OrderBy(r => r.Opportunity.ExpectedCloseDate ?? DateTime.MaxValue)
            .ThenByDescending(r => MoneyDisplay.Convert(
                r.Opportunity.EstimatedValue, r.Opportunity.Currency, displayCurrency, usdVndRate))
            .ToList();

        var byStage = rows
            .GroupBy(r => r.Opportunity.Stage)
            .ToDictionary(g => g.Key, g => g.ToList());

        var columns = new List<OpportunityPipelineColumn>();
        foreach (var stage in Enum.GetValues<OpportunityStage>())
        {
            var bucket = byStage.TryGetValue(stage, out var b) ? b : new();
            columns.Add(new OpportunityPipelineColumn
            {
                Stage = stage,
                Count = bucket.Count,
                TotalValue = bucket.Sum(r => MoneyDisplay.Convert(
                    r.Opportunity.EstimatedValue, r.Opportunity.Currency, displayCurrency, usdVndRate)),
                Items = bucket
                    .Select(r => Map(r.Opportunity, r.CustomerName, r.OwnerName, activities: null, customerArchived: r.CustomerArchived))
                    .ToList(),
            });
        }
        return new OpportunityPipelineResponse { Columns = columns };
    }

    public async Task<OpportunityResponse?> GetAsync(
        int id,
        int callerUserId,
        bool canSeeAll,
        bool canViewContracts = false,
        bool canViewAllContracts = false,
        CancellationToken ct = default)
    {
        var op = await db.Opportunities
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.Owner)
            .Include(o => o.OperationalProject)
            .Include(o => o.Activities)
                .ThenInclude(a => a.CreatedBy)
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        if (op is null) return null;
        if (!canSeeAll && op.OwnerUserId != callerUserId) return null;

        var contracts = canViewContracts
            ? await db.Contracts
                .AsNoTracking()
                .Where(contract => contract.OpportunityId == op.Id &&
                    (canViewAllContracts || contract.OwnerUserId == callerUserId))
                .OrderByDescending(contract => contract.SignedDate)
                .ThenByDescending(contract => contract.UpdatedAt)
                .ThenByDescending(contract => contract.Id)
                .Select(contract => new OpportunityContractLinkResponse
                {
                    Id = contract.Id,
                    ContractNumber = contract.ContractNumber,
                    QuoteId = contract.QuoteId,
                    Status = contract.Status,
                    SignedDate = contract.SignedDate,
                })
                .ToListAsync(ct)
            : [];

        var response = Map(op, op.Customer.Name, op.Owner?.FullName, op.Activities, contracts, op.Customer.ArchivedAt != null);
        if (op.OperationalProjectId is { } projectId)
        {
            var design = await FindCurrentDossierAsync(projectId, ct);
            if (design is not null && await projectAccess.CanOpenDesignDossierAsync(callerUserId, design.Id, ct))
            {
                response.DesignProjectId = design.Id;
                response.DesignProjectCode = design.ProjectCode;
            }
        }
        response.Gate1Passed = await OpportunityAssessmentService.PassedAsync(db, op.Id, ct);
        response.WonQuoteArchived = op.WonQuoteId is int wonQuoteId
            && await db.Quotes.AnyAsync(q => q.Id == wonQuoteId && q.ArchivedAt != null, ct);
        response.WonTenderArchived = op.WonTenderId is int wonTenderId
            && await db.Tenders.AnyAsync(t => t.Id == wonTenderId && t.ArchivedAt != null, ct);
        return response;
    }

    public async Task<IReadOnlyList<OpportunityOwnerOptionResponse>> ListOwnerOptionsAsync(
        CancellationToken ct = default) =>
        await db.Users.AsNoTracking()
            .Where(user => user.IsActive &&
                user.RoleEntity != null && user.RoleEntity.IsActive &&
                user.RoleEntity.RolePermissions.Any(grant =>
                    (grant.RoleGroupId == null || grant.RoleGroupId == user.DepartmentRoleGroupId) &&
                    grant.Permission.Module == "crm.opportunities" && grant.Permission.Action == "manage"))
            .OrderBy(user => user.FullName)
            .Select(OpportunityOwnerOptionResponse.FromUser)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<OpportunityHistoryItemResponse>?> ListHistoryAsync(
        int id, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var ownerUserId = await db.Opportunities.AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new { item.OwnerUserId })
            .SingleOrDefaultAsync(ct);
        if (ownerUserId is null) return null;
        if (!canSeeAll && ownerUserId.OwnerUserId != callerUserId) return null;

        var resourceId = id.ToString();
        var entries = await db.AuditLogs.AsNoTracking()
            .Where(entry => entry.ResourceType == EntityTypes.Opportunity && entry.ResourceId == resourceId)
            .OrderByDescending(entry => entry.CreatedAt)
            .ThenByDescending(entry => entry.Id)
            .Take(100)
            .Select(entry => new
            {
                entry.Id,
                entry.CreatedAt,
                entry.Action,
                entry.Message,
                entry.ActorUserId,
                entry.Status,
                StageJson = entry.Action == StageChangeAuditAction ? entry.NewValueJson : null,
            })
            .ToListAsync(ct);
        var actorIds = entries.Where(entry => entry.ActorUserId.HasValue).Select(entry => entry.ActorUserId!.Value).Distinct().ToList();
        var actorNames = await db.Users.AsNoTracking()
            .Where(user => actorIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName ?? user.Email, ct);
        return entries.Select(entry => new OpportunityHistoryItemResponse
        {
            Id = entry.Id,
            CreatedAt = entry.CreatedAt,
            Action = entry.Action,
            Message = entry.Message,
            ActorName = entry.ActorUserId.HasValue && actorNames.TryGetValue(entry.ActorUserId.Value, out var name) ? name : null,
            Status = entry.Status,
            Stage = ReadAuditedStage(entry.StageJson),
        }).ToList();
    }

    private const string StageChangeAuditAction = "opportunity.stage-change";

    /// <summary>
    /// Reads the top-level Stage from a stage-change audit snapshot. The audit logger truncates long
    /// snapshots, so the JSON is scanned token by token and only the part before Stage must be intact.
    /// </summary>
    private static OpportunityStage? ReadAuditedStage(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        var reader = new System.Text.Json.Utf8JsonReader(
            System.Text.Encoding.UTF8.GetBytes(json), isFinalBlock: false, state: default);
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType != System.Text.Json.JsonTokenType.PropertyName || reader.CurrentDepth != 1)
                    continue;
                var isStage = reader.ValueTextEquals("Stage");
                if (!reader.Read()) return null;
                if (!isStage)
                {
                    if (!reader.TrySkip()) return null;
                    continue;
                }
                if (reader.TokenType == System.Text.Json.JsonTokenType.Number &&
                    reader.TryGetInt32(out var number) && Enum.IsDefined(typeof(OpportunityStage), number))
                    return (OpportunityStage)number;
                if (reader.TokenType == System.Text.Json.JsonTokenType.String &&
                    Enum.TryParse<OpportunityStage>(reader.GetString(), out var named))
                    return named;
                return null;
            }
            return null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    // -------- Create / Update --------

    public async Task<OpportunityResponse> CreateAsync(
        CreateOpportunityRequest request,
        int callerUserId,
        bool canManage,
        CancellationToken ct = default,
        bool canSeeAll = false,
        bool canSeeAllCustomers = false)
    {
        if (!canManage)
        {
            throw new OpportunityOperationException("Không có quyền tạo cơ hội.");
        }

        if (request.Stage != OpportunityStage.Prospecting)
        {
            throw new OpportunityOperationException(
            "Cơ hội mới phải bắt đầu ở giai đoạn Tiếp cận.");
        }

        await using var transaction = request.SourceContractId.HasValue && db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        try
        {
            await ContractContinuationRules.ValidateAsync(db, permissions, request.SourceContractId, request.ContinuationKind,
                request.ContinuationReason, request.SourceContractRowVersion, request.CustomerId, callerUserId, ct);
        }
        catch (ContractValidationException ex) { throw new OpportunityOperationException(ex.Message); }
        var customer = await db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct)
            ?? throw new OpportunityOperationException($"Không tìm thấy khách hàng #{request.CustomerId}.");
        EnsureCustomerAccess(customer, callerUserId, canSeeAllCustomers);
        if (request.OperationalProjectId.HasValue &&
            !await projectAccess.CanViewOperationalProjectAsync(callerUserId, request.OperationalProjectId.Value, ct))
        {
            throw new OpportunityOperationException("Dự án không tồn tại hoặc nằm ngoài phạm vi của bạn.");
        }
        await EnsureProjectMatchesCustomerAsync(request.OperationalProjectId, request.CustomerId, ct);

        if (!canSeeAll && request.OwnerUserId.HasValue && request.OwnerUserId.Value != callerUserId)
            throw new OpportunityOperationException("Bạn không có quyền gán cơ hội cho người khác.");
        if (request.OwnerUserId.HasValue &&
            !await db.Users.AsNoTracking().AnyAsync(user => user.Id == request.OwnerUserId.Value && user.IsActive, ct))
            throw new OpportunityOperationException($"Người phụ trách #{request.OwnerUserId} không tồn tại hoặc đã ngừng hoạt động.");

        var now = DateTime.UtcNow;
        var ownerId = request.OwnerUserId
            ?? throw new OpportunityOperationException("Hãy chọn người phụ trách cơ hội.");

        var op = new Opportunity
        {
            SourceContractId = request.SourceContractId,
            ContinuationKind = request.ContinuationKind,
            ContinuationReason = request.ContinuationReason?.Trim(),
            Name = request.Name.Trim(),
            CustomerId = request.CustomerId,
            OperationalProjectId = request.OperationalProjectId,
            OwnerUserId = ownerId,
            EstimatedValue = request.EstimatedValue,
            Currency = await SystemCurrency.ResolveAsync(db, ct),
            WinProbability = request.WinProbability,
            ExpectedCloseDate = request.ExpectedCloseDate,
            Stage = request.Stage,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            CreatedAt = now,
            UpdatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };

        db.Opportunities.Add(op);
        await db.SaveChangesAsync(ct);

        if (transaction is not null) await transaction.CommitAsync(ct);

        if (ownerId != callerUserId)
        {
            await FireAssignedAsync(op, customer.Name, ownerId);
        }

        return await GetAsync(op.Id, callerUserId, canSeeAll: true, ct: ct)
            ?? throw new InvalidOperationException("Newly created opportunity missing.");
    }

    public async Task<OpportunityResponse?> UpdateAsync(
        int id,
        UpdateOpportunityRequest request,
        int callerUserId,
        bool canManage,
        bool canSeeAll,
        CancellationToken ct = default,
        bool canSeeAllCustomers = false)
    {
        if (!canManage) throw new OpportunityOperationException("Không có quyền chỉnh sửa cơ hội.");

        var op = await db.Opportunities.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (op is null) return null;
        if (!canSeeAll && op.OwnerUserId != callerUserId) return null;
        RecordArchiving.EnsureActive(op.ArchivedAt);
        if (op.Stage is OpportunityStage.Won or OpportunityStage.Lost)
        {
            throw new OpportunityOperationException(
                "Cơ hội đã kết thúc, không thể chỉnh sửa thông tin.");
        }

        if (op.SourceContractId.HasValue && request.CustomerId != op.CustomerId)
            throw new OpportunityOperationException("A continuation opportunity cannot change customer.");
        CrmConcurrency.Apply(db, op, request.RowVersion);

        var customer = await db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct)
            ?? throw new OpportunityOperationException($"Không tìm thấy khách hàng #{request.CustomerId}.");
        EnsureCustomerAccess(customer, callerUserId, canSeeAllCustomers);
        var operationalProjectId = request.OperationalProjectId ?? op.OperationalProjectId;
        if (operationalProjectId.HasValue && operationalProjectId != op.OperationalProjectId &&
            !await projectAccess.CanViewOperationalProjectAsync(callerUserId, operationalProjectId.Value, ct))
        {
            throw new OpportunityOperationException("Dự án không tồn tại hoặc nằm ngoài phạm vi của bạn.");
        }
        await EnsureProjectMatchesCustomerAsync(operationalProjectId, request.CustomerId, ct);

        var previousOwnerId = op.OwnerUserId;
        var previousProjectId = op.OperationalProjectId;

        // Sales without view.all cannot reassign the opportunity to another user.
        if (!canSeeAll && request.OwnerUserId.HasValue && request.OwnerUserId.Value != callerUserId)
        {
            throw new OpportunityOperationException("Bạn không có quyền gán cơ hội cho người khác.");
        }
        if (request.OwnerUserId.HasValue &&
            !await db.Users.AsNoTracking().AnyAsync(user => user.Id == request.OwnerUserId.Value && user.IsActive, ct))
            throw new OpportunityOperationException($"Người phụ trách #{request.OwnerUserId} không tồn tại hoặc đã ngừng hoạt động.");

        var linksChanged = previousProjectId != operationalProjectId || op.CustomerId != request.CustomerId;
        await using var transaction = linksChanged ? await RecordArchiving.BeginSerializableAsync(db, ct) : null;
        if (linksChanged)
        {
            await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, request.CustomerId, ct);
            await EnsureProjectMatchesCustomerAsync(operationalProjectId, request.CustomerId, ct);
            var quotes = await ArchivedRecordGuard.Locked<Quote>(db)
                .Where(quote => quote.OpportunityId == op.Id).ToListAsync(ct);
            var quoteIds = quotes.Select(quote => quote.Id).ToList();
            if (!operationalProjectId.HasValue && await db.Quotes.AnyAsync(quote =>
                    quoteIds.Contains(quote.Id) && quote.OperationalProject != null &&
                    quote.OperationalProject.CustomerId != request.CustomerId, ct))
                throw new OpportunityOperationException("OPPORTUNITY_QUOTE_PROJECT_CUSTOMER_MISMATCH",
                    "OPPORTUNITY_QUOTE_PROJECT_CUSTOMER_MISMATCH");

            if (operationalProjectId.HasValue)
            {
                foreach (var group in quotes.Where(quote => quote.OperationalProjectId != operationalProjectId)
                             .GroupBy(quote => quote.OperationalProjectId))
                {
                    var movingQuoteIds = group.Select(quote => quote.Id).ToList();
                    var files = await db.QuoteDocuments.Where(document => movingQuoteIds.Contains(document.QuoteId))
                        .Select(document => new ProjectDocumentMoveDescriptor(
                            ProjectDocumentCategory.CrmPreDesign, ProjectDocumentSourceModule.Crm,
                            nameof(QuoteDocument), "file", document.Id, document.FilePath,
                            document.OriginalFileName, request.CustomerId, null)).ToListAsync(ct);
                    if (files.Count > 0)
                        await projectDocuments.StageExistingManagedFilesMoveAsync(group.Key, operationalProjectId,
                            files, callerUserId, ct);
                }
            }

            foreach (var quote in quotes)
            {
                quote.CustomerId = request.CustomerId;
                quote.OperationalProjectId = operationalProjectId ?? quote.OperationalProjectId;
            }
        }

        op.Name = request.Name.Trim();
        op.CustomerId = request.CustomerId;
        op.OperationalProjectId = operationalProjectId;
        op.OwnerUserId = request.OwnerUserId ?? previousOwnerId;
        op.EstimatedValue = request.EstimatedValue;
        op.WinProbability = request.WinProbability;
        op.ExpectedCloseDate = request.ExpectedCloseDate;
        op.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        op.UpdatedAt = DateTime.UtcNow;
        op.UpdatedByUserId = callerUserId;

        using (db.AllowArchivedChanges())
            await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);

        if (op.OwnerUserId.HasValue
            && op.OwnerUserId.Value != previousOwnerId
            && op.OwnerUserId.Value != callerUserId)
        {
            await FireAssignedAsync(op, customer.Name, op.OwnerUserId.Value);
        }

        return await GetAsync(op.Id, callerUserId, canSeeAll: true, ct: ct);
    }

    // -------- Stage change --------

    public async Task<OpportunityResponse?> ChangeStageAsync(
        int id,
        ChangeOpportunityStageRequest request,
        int callerUserId,
        bool canManage,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        if (!canManage) throw new OpportunityOperationException("Không có quyền đổi giai đoạn cơ hội.");

        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var op = await ArchivedRecordGuard.Locked<Opportunity>(db).FirstOrDefaultAsync(o => o.Id == id, ct);
        if (op is null) return null;
        if (!canSeeAll && op.OwnerUserId != callerUserId) return null;
        RecordArchiving.EnsureActive(op.ArchivedAt);

        CrmConcurrency.Apply(db, op, request.RowVersion);

        var from = op.Stage;
        var to = request.TargetStage;
        if (from != to) await CustomerArchivePolicy.EnsureCustomerActiveAsync(db, op.CustomerId, ct);
        if (from == to)
        {
            return await GetAsync(op.Id, callerUserId, canSeeAll: true, ct: ct);
        }

        // Terminal stages (Won/Lost) cannot revert to earlier stages nor swap sideways.
        if (from is OpportunityStage.Won or OpportunityStage.Lost)
        {
            throw new OpportunityOperationException(
                $"Cơ hội đã ở giai đoạn {from}. Không thể chuyển sang giai đoạn khác.");
        }

        if (to != OpportunityStage.Lost && (int)to != (int)from + 1)
        {
            throw new OpportunityOperationException(
                "Cơ hội chỉ được chuyển tuần tự: Tiếp cận → Khảo sát → Báo giá/Đấu thầu → Thương thảo → Ký hợp đồng.");
        }

        if (to is OpportunityStage.Proposal && !await OpportunityAssessmentService.PassedAsync(db, op.Id, ct))
        {
            throw new OpportunityOperationException(
                OpportunityAssessmentService.GateRequiredMessage, OpportunityAssessmentService.GateRequiredCode);
        }

        if (to is OpportunityStage.Won)
        {
            var hasSignedContract = await closureInvariant.HasQualifyingContractAsync(op.Id, op.CustomerId, ct: ct);
            if (!hasSignedContract)
            {
                throw new OpportunityOperationException(
                    "Chưa thể xác nhận ký hợp đồng. Kiểm tra hợp đồng đã liên kết với cơ hội, có ngày ký và không ở trạng thái Nháp hoặc Đã hủy.",
                    SignedContractRequiredCode);
            }

            await ValidateWinningReferencesAsync(op, request, ct);
            op.WonQuoteId = request.WonQuoteId;
            op.WonTenderId = request.WonTenderId;
            op.LostReasonCode = null;
            op.LostNote = null;
            op.WinProbability = 100;
        }
        else if (to is OpportunityStage.Lost)
        {
            if (string.IsNullOrWhiteSpace(request.LostReasonCode))
            {
                throw new OpportunityOperationException("Cơ hội chuyển sang Lost phải chọn lý do thua.");
            }
            var reasonExists = await db.MasterDataOptions
                .AsNoTracking()
                .AnyAsync(m =>
                    m.Category == LostReasonMasterDataCategory
                    && m.Code == request.LostReasonCode
                    && m.IsActive, ct);
            if (!reasonExists)
            {
                throw new OpportunityOperationException(
                    $"Lý do thua '{request.LostReasonCode}' không hợp lệ.");
            }
            if (string.IsNullOrWhiteSpace(request.LostNote))
            {
                throw new OpportunityOperationException("Cơ hội chuyển sang Lost phải kèm ghi chú.");
            }

            op.LostReasonCode = request.LostReasonCode.Trim();
            op.LostNote = request.LostNote.Trim();
            op.WonQuoteId = null;
            op.WonTenderId = null;
            op.WinProbability = 0;
        }
        else
        {
            // Non-terminal target: clear any residual terminal metadata that
            // may exist from a previous state (defensive; shouldn't happen).
            op.LostReasonCode = null;
            op.LostNote = null;
            op.WonQuoteId = null;
            op.WonTenderId = null;
        }

        op.Stage = to;
        var now = DateTime.UtcNow;
        op.ClosedAt = to is OpportunityStage.Won or OpportunityStage.Lost ? now : null;
        op.UpdatedAt = now;
        op.UpdatedByUserId = callerUserId;

        db.OpportunityActivities.Add(new OpportunityActivity
        {
            OpportunityId = op.Id,
            Type = OpportunityActivityType.StageChange,
            OccurredAt = now,
            Content = BuildStageChangeContent(from, to, request),
            CreatedByUserId = callerUserId,
            CreatedAt = now,
        });

        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);

        if (to is OpportunityStage.Won or OpportunityStage.Lost && op.OwnerUserId.HasValue)
        {
            var customerName = await db.Customers.AsNoTracking()
                .Where(c => c.Id == op.CustomerId)
                .Select(c => c.Name)
                .FirstOrDefaultAsync(ct) ?? string.Empty;
            await FireStageChangedAsync(op, customerName, op.OwnerUserId.Value, to);
        }

        return await GetAsync(op.Id, callerUserId, canSeeAll: true, ct: ct);
    }

    public async Task<OpportunityDesignPreviewResponse?> PreviewDesignAsync(
        int id, int callerUserId, bool canSeeAll, int? operationalProjectId, CancellationToken ct = default)
    {
        var opportunity = await db.Opportunities.AsNoTracking()
            .Where(item => item.Id == id && (canSeeAll || item.OwnerUserId == callerUserId))
            .Select(item => new { item.OperationalProjectId, item.CustomerId, item.ArchivedAt, item.Stage })
            .SingleOrDefaultAsync(ct);
        if (opportunity is null) return null;
        RecordArchiving.EnsureActive(opportunity.ArchivedAt);
        if (opportunity.Stage == OpportunityStage.Lost)
            throw new OpportunityOperationException("Cơ hội đã đánh dấu Thua.");

        var projectId = opportunity.OperationalProjectId ?? operationalProjectId
            ?? throw new DesignProjectOperationException("Vui lòng chọn Dự án.",
                "DESIGN_CREATE_PROJECT_REQUIRED", "operationalProjectId");
        if (!await projectAccess.CanViewOperationalProjectAsync(callerUserId, projectId, ct)) return null;
        if (operationalProjectId.HasValue && operationalProjectId.Value != projectId)
            throw new DesignProjectOperationException("Dự án của Cơ hội đã đổi. Hãy tải lại.",
                "DESIGN_CREATE_PROJECT_CHANGED", "operationalProjectId", 409);
        if (!await db.OperationalProjects.AnyAsync(item => item.Id == projectId && item.CustomerId == opportunity.CustomerId, ct))
            return null;

        var existing = await FindCurrentDossierAsync(projectId, ct);
        if (existing is not null)
        {
            var canView = await projectAccess.CanOpenDesignDossierAsync(callerUserId, existing.Id, ct);
            return new(canView ? "existing" : "hidden", projectId, opportunity.CustomerId, canView ? existing : null, null);
        }

        var canViewContracts = permissions is not null && await permissions.HasAsync(callerUserId, "crm.contracts.view", ct);
        var canViewAll = canViewContracts && await ContractAccess.CanListAcrossOwnersAsync(
            permissions!, callerUserId, ContractDirection.Upstream, ct);
        var suggested = canViewContracts
            ? await db.Contracts.AsNoTracking()
                .Where(contract => contract.OpportunityId == id && contract.OperationalProjectId == projectId &&
                    contract.CustomerId == opportunity.CustomerId && contract.Direction == ContractDirection.Upstream &&
                    contract.SignedDate != null && contract.Status != ContractStatus.Draft &&
                    contract.Status != ContractStatus.Cancelled && (canViewAll || contract.OwnerUserId == callerUserId) &&
                    !db.DesignProjects.Any(dossier => dossier.ContractId == contract.Id))
                .OrderByDescending(contract => contract.SignedDate).ThenByDescending(contract => contract.Id)
                .Select(contract => new OpportunityDesignContractResponse(contract.Id, contract.ContractNumber))
                .FirstOrDefaultAsync(ct)
            : null;
        var canAssignTeam = await projectAccess.CanManageTeamAsync(callerUserId, projectId, ct);
        return new("create", projectId, opportunity.CustomerId, null, suggested, canAssignTeam);
    }

    private Task<OpportunityDesignDossierResponse?> FindCurrentDossierAsync(int projectId, CancellationToken ct) =>
        db.DesignProjects.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId && item.Status != DesignProjectStatus.Cancelled)
            .OrderBy(item => item.Id)
            .Select(item => new OpportunityDesignDossierResponse(item.Id, item.ProjectCode, item.Name))
            .FirstOrDefaultAsync(ct);

    public async Task<OpportunityDesignStartResponse?> StartDesignAsync(
        int id,
        int callerUserId,
        bool canSeeAll,
        StartOpportunityDesignRequest request,
        CancellationToken ct = default)
    {
        var opportunity = await db.Opportunities.AsNoTracking()
            .Where(item => item.Id == id && (canSeeAll || item.OwnerUserId == callerUserId))
            .Select(item => new { item.Id, item.Name, item.Stage, item.OperationalProjectId, item.ArchivedAt })
            .SingleOrDefaultAsync(ct);
        if (opportunity is null) return null;
        RecordArchiving.EnsureActive(opportunity.ArchivedAt);
        if (opportunity.Stage == OpportunityStage.Lost)
        {
            throw new OpportunityOperationException(
                "Không thể tạo dự án thiết kế từ Cơ hội đã đánh dấu Thua.");
        }
        var projectId = opportunity.OperationalProjectId ?? request.OperationalProjectId
            ?? throw new DesignProjectOperationException("Vui lòng chọn Dự án.",
                "DESIGN_CREATE_PROJECT_REQUIRED", "operationalProjectId");
        if (!await projectAccess.CanViewOperationalProjectAsync(callerUserId, projectId, ct))
        {
            return null;
        }

        var result = await designProjects.EnsureForOpportunityAsync(id, callerUserId, canSeeAll, request, ct);
        if (result.Created && designCreatedNotifier is not null)
            await IdempotencyAttribute.AfterCommitAsync(httpContext?.HttpContext,
                () => designCreatedNotifier.NotifyAsync(result.DesignProject, callerUserId, opportunity.Name, ct));
        return new OpportunityDesignStartResponse
        {
            Created = result.Created,
            DesignProject = result.DesignProject,
        };
    }

    private async Task ValidateWinningReferencesAsync(
        Opportunity opportunity,
        ChangeOpportunityStageRequest request,
        CancellationToken ct)
    {
        if (request.WonQuoteId.HasValue && !await db.Quotes.AsNoTracking().AnyAsync(
                quote => quote.Id == request.WonQuoteId.Value && quote.OpportunityId == opportunity.Id,
                ct))
        {
            throw new OpportunityOperationException(
                $"Báo giá #{request.WonQuoteId.Value} không thuộc cơ hội đang chuyển sang Ký hợp đồng.");
        }

        if (request.WonTenderId.HasValue && !await db.Tenders.AsNoTracking().AnyAsync(
                tender => tender.Id == request.WonTenderId.Value &&
                    tender.CustomerId == opportunity.CustomerId &&
                    tender.WonOpportunityId == opportunity.Id,
                ct))
        {
            throw new OpportunityOperationException(
                $"Gói thầu #{request.WonTenderId.Value} không thuộc khách hàng hoặc chưa được đánh dấu thắng cho cơ hội này.");
        }
    }

    // -------- Delete --------

    public async Task<bool> DeleteAsync(
        int id,
        int callerUserId,
        bool canManage,
        bool canSeeAll,
        CancellationToken ct = default,
        string? rowVersion = null)
    {
        if (!canManage) return false;

        var op = await db.Opportunities.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (op is null) return false;
        if (!canSeeAll && op.OwnerUserId != callerUserId) return false;

        CrmConcurrency.Apply(db, op, rowVersion);

        var quoteIds = await AggregateDeletionService.DeleteOpportunitiesAsync(
            db, new[] { id }, projectDocuments, callerUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        foreach (var quoteId in quoteIds) quoteDocumentService.DeleteQuoteFiles(quoteId);
        logger.LogInformation("Deleted opportunity {Id} and its dependent quote aggregates", id);
        return true;
    }

    // -------- Activities --------

    public async Task<OpportunityActivityResponse?> AddActivityAsync(
        int opportunityId,
        AddOpportunityActivityRequest request,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        var op = await db.Opportunities.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == opportunityId, ct);
        if (op is null) return null;
        if (!canSeeAll && op.OwnerUserId != callerUserId) return null;
        RecordArchiving.EnsureActive(op.ArchivedAt);

        var now = DateTime.UtcNow;
        var entity = new OpportunityActivity
        {
            OpportunityId = opportunityId,
            Type = request.Type,
            OccurredAt = request.OccurredAt ?? now,
            Content = request.Content.Trim(),
            CreatedByUserId = callerUserId,
            CreatedAt = now,
        };
        db.OpportunityActivities.Add(entity);
        await db.SaveChangesAsync(ct);

        // Bump the opportunity's UpdatedAt so timeline entries surface in listings.
        var track = await db.Opportunities.FirstAsync(o => o.Id == opportunityId, ct);
        track.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        var name = await db.Users.AsNoTracking()
            .Where(u => u.Id == callerUserId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(ct);

        return new OpportunityActivityResponse
        {
            Id = entity.Id,
            Type = entity.Type,
            OccurredAt = entity.OccurredAt,
            Content = entity.Content,
            CreatedByUserId = entity.CreatedByUserId,
            CreatedByName = name,
            CreatedAt = entity.CreatedAt,
        };
    }

    // -------- Helpers --------

    private IQueryable<Opportunity> BuildFilteredQuery(
        int callerUserId,
        bool canSeeAll,
        OpportunityStage? stage,
        int? customerId,
        int? ownerUserId,
        DateTime? expectedCloseFrom,
        DateTime? expectedCloseTo,
        decimal? minValue,
        decimal? maxValue,
        string? search,
        string displayCurrency,
        decimal usdVndRate,
        bool archived = false)
    {
        var query = db.Opportunities.AsNoTracking()
            .Include(o => o.OperationalProject)
                .ThenInclude(project => project!.DesignProjects)
            .Where(o => (o.ArchivedAt != null) == archived);

        if (!canSeeAll)
        {
            query = query.Where(o => o.OwnerUserId == callerUserId);
        }
        else if (ownerUserId.HasValue)
        {
            query = query.Where(o => o.OwnerUserId == ownerUserId.Value);
        }

        if (stage.HasValue)
        {
            query = query.Where(o => o.Stage == stage.Value);
        }
        if (customerId.HasValue)
        {
            query = query.Where(o => o.CustomerId == customerId.Value);
        }
        if (expectedCloseFrom.HasValue)
        {
            query = query.Where(o => o.ExpectedCloseDate >= expectedCloseFrom.Value);
        }
        if (expectedCloseTo.HasValue)
        {
            query = query.Where(o => o.ExpectedCloseDate <= expectedCloseTo.Value);
        }
        // Filters are entered in the display currency; compare them against each
        // opportunity's stored value brought to the same currency.
        var rate = usdVndRate > 0 ? usdVndRate : SiteSettings.DefaultUsdVndRate;
        if (minValue.HasValue)
        {
            var minVnd = MoneyDisplay.Convert(minValue.Value, displayCurrency, "VND", rate);
            query = query.Where(o => (o.Currency == "USD" ? o.EstimatedValue * rate : o.EstimatedValue) >= minVnd);
        }
        if (maxValue.HasValue)
        {
            var maxVnd = MoneyDisplay.Convert(maxValue.Value, displayCurrency, "VND", rate);
            query = query.Where(o => (o.Currency == "USD" ? o.EstimatedValue * rate : o.EstimatedValue) <= maxVnd);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var normalized = search.Trim();
            var like = $"%{normalized}%";
            var hasId = int.TryParse(normalized.TrimStart('#'), out var opportunityId);
            query = query.Where(o =>
                EF.Functions.Like(o.Name, like)
                || EF.Functions.Like(o.Customer.Name, like)
                || (o.Owner != null && EF.Functions.Like(o.Owner.FullName, like))
                || (hasId && o.Id == opportunityId));
        }

        return query;
    }

    private static string BuildStageChangeContent(
        OpportunityStage from,
        OpportunityStage to,
        ChangeOpportunityStageRequest request)
    {
        var extra = to switch
        {
            OpportunityStage.Won => request.WonQuoteId.HasValue
                ? $" · quote={request.WonQuoteId.Value}"
                : request.WonTenderId.HasValue
                    ? $" · tender={request.WonTenderId.Value}"
                    : string.Empty,
            OpportunityStage.Lost => $" · reason={request.LostReasonCode}",
            _ => string.Empty,
        };
        return $"Stage {from} → {to}{extra}";
    }

    private async Task FireAssignedAsync(Opportunity op, string customerName, int ownerUserId)
    {
        try
        {
            await notifications.NotifyFromTemplateAsync(
                ownerUserId,
                OpportunityAssignedTemplate,
                new Dictionary<string, string>
                {
                    ["opportunityName"] = op.Name,
                    ["customerName"] = customerName,
                    ["estimatedValue"] = op.EstimatedValue.ToString("N0"),
                },
                refEntityType: EntityTypes.Opportunity,
                refEntityId: op.Id,
                linkUrl: $"/admin/opportunities/{op.Id}");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "Opportunity {OpportunityId} assigned to user {OwnerId} but notification dispatch failed.",
                op.Id, ownerUserId);
        }
    }

    private async Task FireStageChangedAsync(
        Opportunity op,
        string customerName,
        int ownerUserId,
        OpportunityStage stage)
    {
        try
        {
            await notifications.NotifyFromTemplateAsync(
                ownerUserId,
                OpportunityStageChangedTemplate,
                new Dictionary<string, string>
                {
                    ["opportunityName"] = op.Name,
                    ["customerName"] = customerName,
                    ["stage"] = NotificationService.Label($"opportunities.stage.{stage}"),
                },
                refEntityType: EntityTypes.Opportunity,
                refEntityId: op.Id,
                linkUrl: $"/admin/opportunities/{op.Id}");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "Opportunity {OpportunityId} stage change notification failed.", op.Id);
        }
    }

    private static OpportunityResponse Map(
        Opportunity op,
        string? customerName,
        string? ownerName,
        IEnumerable<OpportunityActivity>? activities,
        IEnumerable<OpportunityContractLinkResponse>? contracts = null,
        bool customerArchived = false)
    {
        return new OpportunityResponse
        {
            SourceContractId = op.SourceContractId,
            ArchivedAt = op.ArchivedAt,
            ArchiveReason = op.ArchiveReason,
            RestoreUntil = op.RestoreUntil,
            ContinuationKind = op.ContinuationKind,
            ContinuationReason = op.ContinuationReason,
            Id = op.Id,
            Name = op.Name,
            CustomerId = op.CustomerId,
            CustomerName = customerName,
            CustomerArchived = customerArchived,
            OperationalProjectId = op.OperationalProjectId,
            OwnerUserId = op.OwnerUserId,
            OwnerName = ownerName,
            EstimatedValue = op.EstimatedValue,
            Currency = op.Currency,
            WinProbability = op.WinProbability,
            ExpectedCloseDate = op.ExpectedCloseDate,
            Stage = op.Stage,
            LostReasonCode = op.LostReasonCode,
            LostNote = op.LostNote,
            ClosedAt = op.ClosedAt,
            WonQuoteId = op.WonQuoteId,
            WonTenderId = op.WonTenderId,
            Note = op.Note,
            CreatedAt = op.CreatedAt,
            UpdatedAt = op.UpdatedAt,
            RowVersion = CrmConcurrency.Encode(op.RowVersion),
            Activities = activities is null
                ? new()
                : activities
                    .OrderByDescending(a => a.OccurredAt)
                    .ThenByDescending(a => a.Id)
                    .Select(a => new OpportunityActivityResponse
                    {
                        Id = a.Id,
                        Type = a.Type,
                        OccurredAt = a.OccurredAt,
                        Content = a.Content,
                        CreatedByUserId = a.CreatedByUserId,
                        CreatedByName = a.CreatedBy?.FullName,
                        CreatedAt = a.CreatedAt,
                    })
                    .ToList(),
            Contracts = contracts?.ToList() ?? [],
        };
    }

    private async Task EnsureProjectMatchesCustomerAsync(
        int? projectId,
        int customerId,
        CancellationToken ct)
    {
        if (!projectId.HasValue) return;
        var projectCustomerId = await db.OperationalProjects
            .AsNoTracking()
            .Where(project => project.Id == projectId.Value)
            .Select(project => (int?)project.CustomerId)
            .FirstOrDefaultAsync(ct);
        if (!projectCustomerId.HasValue)
        {
            throw new OpportunityOperationException($"Không tìm thấy Dự án #{projectId.Value}.");
        }
        if (projectCustomerId.Value != customerId)
        {
            throw new OpportunityOperationException(
                "Cơ hội và Dự án phải thuộc cùng một Khách hàng.");
        }
    }

    private static void EnsureCustomerAccess(Customer customer, int callerUserId, bool canSeeAllCustomers)
    {
        if (!canSeeAllCustomers && customer.OwnerUserId != callerUserId)
        {
            throw new OpportunityOperationException("Khách hàng nằm ngoài phạm vi phụ trách của bạn.");
        }
    }
}
