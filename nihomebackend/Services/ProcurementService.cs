using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services;

public sealed partial class ProcurementService(
    AppDbContext db,
    INotificationService notifications,
    IMaterialAlertService materialAlerts,
    ILogger<ProcurementService> logger,
    IPermissionService permissions,
    ProcurementEmails? approvalEmails = null,
    IAuditLogger? audit = null,
    ILockedRecordPdfService? lockedPdfs = null) : IProcurementService
{
    /// <summary>Whoever holds it can be named the buyer of a request, the owner of a contract line or of an RFQ.</summary>
    public const string BuyerPermission = "proc.purchasing.be-buyer";
    private const string BoqSubmittedTemplate = "procurement.boq.submitted";
    private const string BoqApprovedTemplate = "procurement.boq.approved";
    private const string BoqRejectedTemplate = "procurement.boq.rejected";
    private const string MaterialRequestSubmittedTemplate = "procurement.material-request.submitted";
    private const string MaterialRequestApprovedTemplate = "procurement.material-request.approved";
    private const string MaterialRequestRejectedTemplate = "procurement.material-request.rejected";
    private const string MaterialRequestCancelledTemplate = "procurement.material-request.cancelled";

    public async Task<ProjectBoqRevisionListResponse> ListBoqRevisionsAsync(
        int projectId,
        ProjectBoqRevisionListQuery query,
        int userId,
        CancellationToken ct = default)
    {
        await EnsureProjectAsync(projectId, mutable: false, ct);
        var filtered = ApplyBoqListFilters(projectId, query);
        var total = await filtered.CountAsync(ct);
        var items = await SelectBoqListItems(ApplyBoqListSort(filtered, query)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize), await CanReadContractsAsync(userId, ct))
            .ToListAsync(ct);
        return new ProjectBoqRevisionListResponse
        {
            Total = total,
            Page = query.Page,
            PageSize = query.PageSize,
            Items = items,
        };
    }

    public async Task<IReadOnlyList<ProjectBoqRevisionListItemResponse>> ExportBoqRevisionsAsync(
        int projectId,
        ProjectBoqRevisionListQuery query,
        CancellationToken ct = default)
    {
        await EnsureProjectAsync(projectId, mutable: false, ct);
        return await SelectBoqListItems(
            ApplyBoqListSort(ApplyBoqListFilters(projectId, query), query), canReadContracts: false)
            .ToListAsync(ct);
    }

    public async Task<ProjectBoqRevisionResponse?> GetBoqRevisionAsync(
        int projectId, int id, int userId, CancellationToken ct = default)
    {
        await EnsureProjectAsync(projectId, mutable: false, ct);
        return await GetBoqAsync(projectId, id, userId, ct);
    }

    public async Task<BoqLinesResponse?> GetBoqLinesAsync(int projectId, int id, CancellationToken ct = default)
    {
        var item = await BoqQuery().SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (item is null) return null;
        var response = MapBoq(item, finalId: null);
        return new BoqLinesResponse(response.Currency, response.Sheets, response.Lines);
    }

    public async Task<IReadOnlyList<ProcurementBuyerResponse>> ListBuyersAsync(int projectId, CancellationToken ct = default)
    {
        var members = await db.Users.AsNoTracking()
            .Where(user => user.IsActive &&
                (db.OperationalProjects.Any(project => project.Id == projectId && project.ProjectManagerUserId == user.Id) ||
                 db.OperationalProjectMembers.Any(item => item.OperationalProjectId == projectId && item.UserId == user.Id && item.EndedAt == null)))
            .Select(user => user.Id)
            .ToListAsync(ct);
        var buyers = await permissions.FilterByRolePermissionAsync(members, BuyerPermission, ct);
        return await db.Users.AsNoTracking().Where(user => buyers.Contains(user.Id))
            .OrderBy(user => user.FullName).ThenBy(user => user.Id)
            .Select(user => new ProcurementBuyerResponse(user.Id, user.FullName ?? user.Email ?? "",
                user.RoleEntity!.Code, user.RoleEntity.Name, user.RoleEntity.LabelKey,
                user.Department != null && user.Department.IsActive ? user.DepartmentRoleGroupId : null,
                user.Department != null && user.Department.IsActive ? user.Department.LabelKey : null))
            .ToListAsync(ct);
    }

    public async Task<ProcurementWorkspaceResponse> GetWorkspaceAsync(int projectId, int userId, CancellationToken ct = default)
    {
        await EnsureProjectAsync(projectId, mutable: false, ct);
        var finalRevisionId = await db.OperationalProjects.AsNoTracking()
            .Where(item => item.Id == projectId)
            .Select(item => item.FinalProjectBoqRevisionId)
            .SingleAsync(ct);
        var canReadContracts = await CanReadContractsAsync(userId, ct);
        var boq = await BoqQuery(canReadContracts).Where(item => item.OperationalProjectId == projectId)
            .OrderByDescending(item => item.RevisionNumber).ToListAsync(ct);
        var requests = await RequestQuery().Where(item => item.OperationalProjectId == projectId)
            .OrderByDescending(item => item.CreatedAt).ToListAsync(ct);
        var currentBoq = await GetMaterialRequestBoqContextAsync(projectId, ct);
        var levels = currentBoq?.Lines.ToDictionary(line => line.Id, line => line.BoqUsageLevel);
        var materialRequests = await MapRequestsAsync(requests, currentBoq, ct);
        var contractLines = await ContractLineQuery().Where(item => item.Contract.OperationalProjectId == projectId)
            .OrderByDescending(item => item.Id).ToListAsync(ct);
        var receipts = await ReceiptQuery(canReadContracts).Where(item => item.OperationalProjectId == projectId)
            .OrderByDescending(item => item.Id).ToListAsync(ct);
        var issues = await IssueQuery().Where(item => item.OperationalProjectId == projectId)
            .OrderByDescending(item => item.Id).ToListAsync(ct);
        var ratings = await RatingQuery().Where(item => item.OperationalProjectId == projectId)
            .OrderByDescending(item => item.Id).ToListAsync(ct);
        return new ProcurementWorkspaceResponse
        {
            BoqRevisions = boq.Select(item => MapBoq(item, finalRevisionId, levels)).ToList(),
            MaterialRequests = materialRequests,
            ContractLines = contractLines.Select(MapContractLine).ToList(),
            Receipts = receipts.Select(MapReceipt).ToList(),
            Issues = issues.Select(MapIssue).ToList(),
            VendorRatings = ratings.Select(MapRating).ToList(),
        };
    }

    public async Task<MaterialRequestListResponse> ListMaterialRequestsAsync(
        int projectId,
        MaterialRequestListParams parameters,
        CancellationToken ct = default,
        bool canReadSource = false)
    {
        await EnsureProjectAsync(projectId, mutable: false, ct);
        if (parameters.RequiredFrom > parameters.RequiredTo)
            throw new ProcurementOperationException("Ngày bắt đầu không được sau ngày kết thúc.");
        parameters.Page = Math.Max(parameters.Page, 1);
        parameters.PageSize = Math.Clamp(parameters.PageSize, 1, 100);
        var query = RequestQuery().Where(item => item.OperationalProjectId == projectId);
        if (parameters.Status.HasValue)
            query = query.Where(item => item.Status == parameters.Status.Value);
        if (parameters.PendingDelivery)
            query = query.Where(item => item.Status == MaterialRequestStatus.Approved ||
                item.Status == MaterialRequestStatus.PartiallyFulfilled);
        if (parameters.SiteRequesterUserId.HasValue)
            query = query.Where(item => item.SiteRequesterUserId == parameters.SiteRequesterUserId.Value);
        if (parameters.ResponsibleSiteUserId.HasValue)
            query = query.Where(item => item.ResponsibleSiteUserId == parameters.ResponsibleSiteUserId.Value);
        if (parameters.AssignedProcurementUserId.HasValue)
            query = query.Where(item => item.AssignedProcurementUserId == parameters.AssignedProcurementUserId.Value);
        // One read, so both ends of the range use the same zone.
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        if (parameters.RequiredFrom.HasValue)
        {
            var requiredFrom = DisplaySettings.UtcStartOf(parameters.RequiredFrom.Value, zone);
            query = query.Where(item => item.RequiredAt >= requiredFrom);
        }
        if (parameters.RequiredTo.HasValue)
        {
            var requiredTo = DisplaySettings.UtcEndOf(parameters.RequiredTo.Value, zone);
            query = query.Where(item => item.RequiredAt < requiredTo);
        }
        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            var pattern = $"%{parameters.Search.Trim()}%";
            query = query.Where(item =>
                EF.Functions.Like(item.Code, pattern) ||
                (item.Note != null && EF.Functions.Like(item.Note, pattern)) ||
                EF.Functions.Like(item.SiteRequester.FullName, pattern) ||
                EF.Functions.Like(item.ResponsibleSiteUser.FullName, pattern) ||
                EF.Functions.Like(item.AssignedProcurementUser.FullName, pattern) ||
                item.Lines.Any(line =>
                    EF.Functions.Like(line.ProjectBoqLine.ItemCode, pattern) ||
                    EF.Functions.Like(line.ProjectBoqLine.Description, pattern)));
        }

        var descending = string.Equals(parameters.SortDirection, "desc", StringComparison.OrdinalIgnoreCase);
        IOrderedQueryable<MaterialRequest> ordered = (parameters.SortBy?.Trim().ToLowerInvariant(), descending) switch
        {
            ("code", false) => query.OrderBy(item => item.Code),
            ("code", true) => query.OrderByDescending(item => item.Code),
            ("status", false) => query.OrderBy(item => item.Status),
            ("status", true) => query.OrderByDescending(item => item.Status),
            ("requiredat", false) => query.OrderBy(item => item.RequiredAt),
            ("requiredat", true) => query.OrderByDescending(item => item.RequiredAt),
            ("updatedat", false) => query.OrderBy(item => item.UpdatedAt),
            _ => query.OrderByDescending(item => item.UpdatedAt),
        };

        var items = await ordered.ThenByDescending(item => item.Id)
            .Skip((parameters.Page - 1) * parameters.PageSize)
            .Take(parameters.PageSize)
            .ToListAsync(ct);
        var currentBoq = await GetMaterialRequestBoqContextAsync(projectId, ct);
        var mapped = await MapRequestsAsync(items, currentBoq, ct);
        await ApplySiteProposalsAsync(mapped, canReadSource, ct);
        // A reduction to zero can still warn on a saved MR but cannot be selected for a new one.
        currentBoq?.Lines.RemoveAll(line => !BoqLimitRules.IsSelectable(line.ApprovedQuantity));
        return new MaterialRequestListResponse
        {
            Total = await query.CountAsync(ct),
            Page = parameters.Page,
            PageSize = parameters.PageSize,
            Items = mapped,
            CurrentApprovedBoq = currentBoq,
        };
    }

    private async Task ApplySiteProposalsAsync(
        IReadOnlyCollection<MaterialRequestResponse> requests, bool canReadSource, CancellationToken ct)
    {
        var proposals = await MaterialRequestSources.FindAsync(db, requests.Select(item => item.Id).ToArray(), ct);
        foreach (var item in requests)
        {
            var proposal = proposals[item.Id].FirstOrDefault();
            if (proposal is null) continue;
            item.FromSiteProposal = true;
            if (!canReadSource) continue;
            item.SiteProposalId = proposal.Id;
            item.SiteProposalCode = proposal.Code;
        }
    }

    public async Task<MaterialRequestDetailResponse?> GetMaterialRequestAsync(
        int projectId, int id, int userId, CancellationToken ct = default)
    {
        await EnsureProjectAsync(projectId, mutable: false, ct);
        var request = await RequestQuery().SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (request is null) return null;
        var currentBoq = await GetMaterialRequestBoqContextAsync(projectId, ct, request);
        var response = MapRequestDetail(request, (await MapRequestsAsync([request], currentBoq, ct)).Single());
        await ApplySiteProposalsAsync(
            [response], await permissions.HasAsync(userId, MaterialRequestSources.ViewPermission, ct), ct);
        var sources = await MaterialRequestSources.FindAsync(db, [id], ct);
        if (sources[id].FirstOrDefault() is { } source)
        {
            var sourceLines = await db.ConstructionResourceRequestLines.AsNoTracking()
                .Where(x => x.ConstructionResourceRequestId == source.Id && x.ProjectBoqLine != null)
                .Select(x => new { x.ProjectBoqLineId, x.ProjectBoqLine!.ItemCode, x.Unit, x.Location, x.Note })
                .ToListAsync(ct);
            foreach (var line in response.Lines)
            {
                var match = sourceLines.FirstOrDefault(x => x.ProjectBoqLineId == line.ProjectBoqLineId) ??
                    sourceLines.FirstOrDefault(x => x.ItemCode == line.ItemCode && BoqLimitRules.SameUnit(x.Unit, line.Unit));
                line.SiteLocation = match?.Location;
                line.SiteNote = match?.Note;
            }
        }
        var context = await GetProjectContextAsync(projectId, await CanReadContractsAsync(userId, ct), ct);
        response.OperationalProjectCode = context.ProjectCode;
        response.OperationalProjectName = context.ProjectName;
        response.CustomerId = context.CustomerId;
        response.CustomerName = context.CustomerName;
        response.Contracts = context.Contracts;
        return response;
    }

    private async Task<MaterialRequestBoqContextResponse?> GetMaterialRequestBoqContextAsync(
        int projectId,
        CancellationToken ct, MaterialRequest? request = null)
    {
        var allItems = request is null;
        var itemCodes = request?.Lines.Select(line => line.ProjectBoqLine.ItemCode).ToList() ?? [];
        var revision = await db.ProjectBoqRevisions.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId && item.Status == ProjectBoqRevisionStatus.Approved)
            .OrderByDescending(item => item.ApprovedAt)
            .ThenByDescending(item => item.RevisionNumber)
            .Select(item => new
            {
                item.Id,
                item.RevisionNumber,
                Lines = item.Lines.AsQueryable()
                    .Where(line => allItems || itemCodes.Contains(line.ItemCode))
                    .OrderBy(line => line.SortOrder).Select(line => new
                    {
                        line.Id,
                        line.ItemCode,
                        line.Description,
                        line.Unit,
                        line.ApprovedQuantity,
                    }).ToList(),
            })
            .FirstOrDefaultAsync(ct);
        if (revision is null) return null;

        var lineIds = revision.Lines.Select(line => line.Id).ToList();
        var committed = await ApprovedCommitmentsAsync(lineIds, null, ct);
        var usage = await ResourceBoqCommitments.ReadAsync(db, lineIds, ct);

        return new MaterialRequestBoqContextResponse
        {
            RevisionId = revision.Id,
            RevisionNumber = revision.RevisionNumber,
            Lines = revision.Lines.Where(line => BoqLimitRules.IsSelectable(line.ApprovedQuantity) || usage.GetValueOrDefault(line.Id) > 0m)
                .Select(line => new MaterialRequestBoqLineOptionResponse
                {
                    Id = line.Id,
                    ItemCode = line.ItemCode,
                    Description = line.Description,
                    Unit = line.Unit,
                    ApprovedQuantity = line.ApprovedQuantity,
                    RemainingQuantity = Math.Max(line.ApprovedQuantity - committed.GetValueOrDefault(line.Id), 0m),
                    BoqUsageLevel = BoqLimitRules.Classify(line.ApprovedQuantity, usage.GetValueOrDefault(line.Id)),
                }).ToList(),
        };
    }

    public async Task<ProjectBoqRevisionResponse> CreateBoqRevisionAsync(
        int projectId, ProjectBoqRevisionRequest request, int userId, CancellationToken ct = default)
    {
        await EnsureProjectAsync(projectId, mutable: true, ct);
        await using var transaction = await BeginSerializableAsync(ct);
        await ValidateBoqAsync(projectId, request, ct);
        var entity = new ProjectBoqRevision
        {
            OperationalProjectId = projectId,
            Currency = await SystemCurrency.ResolveAsync(db, ct),
            RevisionNumber = await NextBoqRevisionNumberAsync(projectId, ct),
            PreparedByUserId = userId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        ApplyBoq(entity, request);
        db.ProjectBoqRevisions.Add(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        var response = (await GetBoqAsync(projectId, entity.Id, userId, ct))!;
        if (transaction is not null) await transaction.CommitAsync(ct);
        return response;
    }

    private async Task<int> NextBoqRevisionNumberAsync(int projectId, CancellationToken ct)
    {
        var revisions = db.Database.IsSqlServer()
            ? db.ProjectBoqRevisions.FromSqlRaw("SELECT * FROM [project_boq_revisions] WITH (UPDLOCK)")
            : db.ProjectBoqRevisions;
        return (await revisions.Where(item => item.OperationalProjectId == projectId)
            .MaxAsync(item => (int?)item.RevisionNumber, ct) ?? 0) + 1;
    }

    public async Task EnsureBoqUploadAllowedAsync(int projectId, int? upstreamContractId, CancellationToken ct = default)
    {
        await EnsureProjectAsync(projectId, mutable: true, ct);
        if (upstreamContractId.HasValue && !await IsValidUpstreamContractAsync(projectId, upstreamContractId.Value, ct))
            throw new BoqWorkbookException("contract");
    }

    // A repeated confirm of the same file returns the Draft it already created.
    public async Task<ProjectBoqRevisionResponse?> FindDraftWorkbookRevisionAsync(
        int projectId, string templateCode, string sha256, int? upstreamContractId, int userId, CancellationToken ct = default,
        int? sourceWorkPackageId = null, decimal? costTotal = null)
    {
        var id = await db.ProjectBoqRevisions.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId && item.Status == ProjectBoqRevisionStatus.Draft &&
                item.TemplateCode == templateCode && item.SourceSha256 == sha256 && item.UpstreamContractId == upstreamContractId &&
                item.SourceWorkPackageId == sourceWorkPackageId && (costTotal == null || item.CostTotal == costTotal))
            .Select(item => (int?)item.Id).FirstOrDefaultAsync(ct);
        return id.HasValue ? await GetBoqAsync(projectId, id.Value, userId, ct) : null;
    }

    public async Task<ProjectBoqRevisionResponse> CreateBoqRevisionFromWorkbookAsync(
        int projectId, ProjectBoqWorkbookImport import, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        var parsed = import.Parsed;
        var entity = new ProjectBoqRevision
        {
            OperationalProjectId = projectId,
            RevisionNumber = await NextBoqRevisionNumberAsync(projectId, ct),
            UpstreamContractId = import.UpstreamContractId,
            SourceWorkPackageId = import.SourceWorkPackageId,
            Currency = import.Template.Currency,
            PreparedByUserId = userId,
            TemplateCode = import.Template.Code,
            SourceFileName = import.FileName,
            SourceSha256 = parsed.Sha256,
            SourceWorkbookPath = import.WorkbookPath,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            CostTotal = import.ManualTotal ?? parsed.Lines.Sum(line => line.Amount),
            Lines = parsed.Lines.Select((line, index) =>
            {
                var entity = new ProjectBoqLine
                {
                    ItemCode = line.ItemCode,
                    Description = line.Description,
                    Unit = line.Unit,
                    ApprovedQuantity = line.Quantity,
                    BudgetUnitPrice = line.UnitPrice ?? 0,
                    Amount = line.Amount,
                    SortOrder = index,
                    SheetName = line.SheetName,
                    SourceRow = line.SourceRow,
                    Stt = line.Stt,
                    GroupName = line.GroupName,
                    PriceMissing = !line.UnitPrice.HasValue,
                };
                entity.ApplyDetail(line.Detail);
                return entity;
            }).ToList(),
            Sheets = parsed.Sheets.Select((sheet, index) => new ProjectBoqSheet
            {
                Name = sheet.Name,
                ItemCount = sheet.ItemCount,
                MissingPriceCount = sheet.MissingPriceCount,
                Total = sheet.Total,
                SortOrder = index,
            }).ToList(),
        };
        db.ProjectBoqRevisions.Add(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        var response = (await GetBoqAsync(projectId, entity.Id, userId, ct))!;
        if (transaction is not null) await transaction.CommitAsync(ct);
        return response;
    }

    public Task<string?> GetBoqWorkbookPathAsync(int projectId, int id, CancellationToken ct = default) =>
        db.ProjectBoqRevisions.AsNoTracking()
            .Where(item => item.Id == id && item.OperationalProjectId == projectId)
            .Select(item => item.SourceWorkbookPath).SingleOrDefaultAsync(ct);

    public async Task<ProjectBoqRevisionResponse?> UpdateBoqRevisionAsync(
        int projectId, int id, ProjectBoqRevisionRequest request, int userId, CancellationToken ct = default)
    {
        await EnsureProjectAsync(projectId, mutable: true, ct);
        await using var transaction = request.SourceContractAppendixId.HasValue ? await BeginSerializableAsync(ct) : null;
        var entity = await db.ProjectBoqRevisions.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (entity.Status is not (ProjectBoqRevisionStatus.Draft or ProjectBoqRevisionStatus.Rejected))
            throw new ProcurementOperationException("Chỉ được sửa BOQ ở trạng thái Nháp hoặc Bị từ chối.");
        // Lines of an uploaded BOQ must keep matching its stored workbook.
        if (entity.SourceWorkbookPath != null) throw new BoqWorkbookException("workbookReadOnly");
        await ValidateBoqAsync(projectId, request, ct);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        db.ProjectBoqLines.RemoveRange(entity.Lines);
        entity.Lines.Clear();
        entity.Status = ProjectBoqRevisionStatus.Draft;
        entity.DecisionReason = null;
        entity.RejectedAt = null;
        entity.RejectedByUserId = null;
        entity.PreparedByUserId = userId;
        entity.UpdatedAt = DateTime.UtcNow;
        ApplyBoq(entity, request);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetBoqAsync(projectId, id, userId, ct);
    }

    public async Task<ProjectBoqRevisionResponse?> SubmitBoqRevisionAsync(
        int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct = default)
    {
        await EnsureProjectAsync(projectId, mutable: true, ct);
        var entity = await db.ProjectBoqRevisions.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (entity.SourceWorkPackageId.HasValue) throw new BoqWorkbookException("workPackageReview");
        if (entity.Status == ProjectBoqRevisionStatus.Submitted) return await GetBoqAsync(projectId, id, userId, ct);
        if (entity.Status is not (ProjectBoqRevisionStatus.Draft or ProjectBoqRevisionStatus.Rejected))
            throw new ProcurementOperationException("BOQ không thể được gửi từ trạng thái hiện tại.");
        // A BOQ kept as a file only ("Mẫu BOQ khác", FR-004b) has no lines by design.
        if (entity.Lines.Count == 0 && !entity.IsKeptFile)
            throw new ProcurementOperationException("BOQ phải có ít nhất một dòng.");
        var unpriced = entity.Lines.Count(line => line.PriceMissing);
        if (unpriced > 0)
        {
            var allowed = ProjectBoqTemplateCatalog.Find(entity.TemplateCode)?.AllowUnpricedSubmit == true;
            var code = !allowed ? "missingPrices" : request.AcknowledgeUnpricedLines ? null : "unpricedNotAcknowledged";
            if (code is not null) throw new BoqWorkbookException(code, limit: unpriced.ToString(CultureInfo.InvariantCulture));
        }
        if (approvalEmails is not null) await approvalEmails.EnsureBoqDecidersAsync(entity, userId, ct);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        entity.Status = ProjectBoqRevisionStatus.Submitted;
        entity.SubmittedAt = DateTime.UtcNow;
        entity.SubmittedByUserId = userId;
        entity.DecisionReason = null;
        entity.UpdatedAt = DateTime.UtcNow;
        if (approvalEmails is not null) await approvalEmails.EnqueueBoqRequestsAsync(entity, userId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        // Only here the status really moved, and the template allowed it, so this line is the confirmation (FR-045).
        if (unpriced > 0)
            audit?.Log(new AuditEvent
            {
                Action = "proc.boq.unpriced-lines-acknowledged",
                ResourceType = EntityTypes.ProjectBoqRevision,
                ResourceId = entity.Id.ToString(CultureInfo.InvariantCulture),
                Message = $"BOQ revision #{entity.Id} was sent with {unpriced} lines that have no unit price, confirmed by the submitter.",
                NewValue = new { UnpricedLineCount = unpriced },
                Metadata = new { operationalProjectId = projectId },
            });
        await NotifyBoqSubmittedAsync(entity, userId, ct);
        return await GetBoqAsync(projectId, id, userId, ct);
    }

    /// <summary>
    /// Only the project's PM or a member of BGĐ decides a material request or BOQ revision, never its author.
    /// A material request above limit A is decided by BGĐ only.
    /// </summary>
    private async Task<ProjectRecordDecisionBlock> ProjectRecordDecisionBlockAsync(int projectId, int authorUserId,
        int? submittedByUserId, bool boardOnly, int userId, CancellationToken ct)
    {
        var projectManagerUserId = await db.OperationalProjects.AsNoTracking().Where(project => project.Id == projectId)
            .Select(project => project.ProjectManagerUserId).SingleAsync(ct);
        return ApprovalDecisionRules.ProjectRecordDecisionBlockOf(projectManagerUserId,
            await permissions.HasAsync(userId, ApprovalDecisionRules.OverLimitPermission, ct),
            authorUserId, submittedByUserId, boardOnly, userId);
    }

    public async Task<bool> MayDecideProjectRecordAsync(int projectId, int authorUserId, int? submittedByUserId, bool boardOnly,
        int userId, CancellationToken ct = default) =>
        await ProjectRecordDecisionBlockAsync(projectId, authorUserId, submittedByUserId, boardOnly, userId, ct)
            == ProjectRecordDecisionBlock.None;

    private async Task EnsureProjectRecordDeciderAsync(int projectId, int authorUserId, int? submittedByUserId, bool boardOnly,
        decimal? approvalLimit, int userId, CancellationToken ct)
    {
        var block = await ProjectRecordDecisionBlockAsync(projectId, authorUserId, submittedByUserId, boardOnly, userId, ct);
        if (block == ProjectRecordDecisionBlock.Author)
            throw new ProcurementOperationException("Người lập hoặc người gửi duyệt không được tự phê duyệt hoặc từ chối hồ sơ này.",
                "PROJECT_RECORD_AUTHOR_CANNOT_DECIDE");
        if (block == ProjectRecordDecisionBlock.BoardOnly)
        {
            var values = new { limitName = "A" };
            throw approvalLimit is null
                ? new ProcurementOperationException("Chưa đặt hạn mức A. Hồ sơ cần Ban giám đốc duyệt.",
                    "BOARD_APPROVAL_LIMIT_UNSET", values)
                : new ProcurementOperationException("Hồ sơ vượt hạn mức A và cần Ban giám đốc duyệt.",
                    "MATERIAL_REQUEST_BOARD_ONLY", values);
        }
        if (block == ProjectRecordDecisionBlock.NotProjectManagerOrBoard)
            throw new ProcurementOperationException("Chỉ PM của dự án hoặc người có quyền Duyệt vượt hạn mức A được phê duyệt hoặc từ chối hồ sơ này.",
                "PROJECT_RECORD_PM_OR_BOARD_ONLY");
    }

    public async Task<ProjectBoqRevisionResponse?> DecideBoqRevisionAsync(
        int projectId, int id, ProcurementDecisionRequest request, int userId, CancellationToken ct = default,
        int? actedByUserId = null)
    {
        await EnsureProjectAsync(projectId, mutable: true, ct);
        var entity = await db.ProjectBoqRevisions.SingleOrDefaultAsync(item =>
            item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (entity.SourceWorkPackageId.HasValue) throw new BoqWorkbookException("workPackageReview");
        await EnsureProjectRecordDeciderAsync(projectId, entity.PreparedByUserId, entity.SubmittedByUserId, false, null, userId, ct);
        var approvedStatus = entity.SourceWorkbookPath != null && entity.UpstreamContractId == null
            ? ProjectBoqRevisionStatus.TenderApproved
            : ProjectBoqRevisionStatus.Approved;
        if (entity.Status == (request.Approved ? approvedStatus : ProjectBoqRevisionStatus.Rejected))
            return await GetBoqAsync(projectId, id, userId, ct);
        if (entity.Status != ProjectBoqRevisionStatus.Submitted)
            throw new ProcurementOperationException("Chỉ BOQ đã gửi mới có thể được phê duyệt hoặc từ chối.");
        if (!request.Approved && (request.Reason?.Trim().Length ?? 0) < 3)
            throw new ProcurementOperationException("Lý do từ chối BOQ phải có ít nhất 3 ký tự.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var now = DateTime.UtcNow;
        entity.Status = request.Approved ? approvedStatus : ProjectBoqRevisionStatus.Rejected;
        entity.ApprovedAt = request.Approved ? now : null;
        entity.ApprovedByUserId = request.Approved ? userId : null;
        entity.RejectedAt = request.Approved ? null : now;
        entity.RejectedByUserId = request.Approved ? null : userId;
        entity.DecisionReason = TrimOrNull(request.Reason);
        entity.UpdatedAt = now;
        if (approvalEmails is not null)
            await approvalEmails.EnqueueBoqResultAsync(request.Approved ? ProcurementEmails.BoqApproved : ProcurementEmails.BoqRejected,
                entity, userId, actedByUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await NotifyBoqDecisionAsync(entity, userId, ct);
        if (entity.Status == ProjectBoqRevisionStatus.Approved) await EvaluateAlertsBestEffortAsync(projectId, userId, ct);
        return await GetBoqAsync(projectId, id, userId, ct);
    }

    // MoM 31/10: the won tender BOQ becomes the contract BOQ without a new file. Only the latest approved
    // tender BOQ of a project with no contract BOQ yet; later contract changes are new uploaded revisions.
    public async Task<ProjectBoqRevisionResponse?> ConvertTenderBoqToContractAsync(
        int projectId, int id, ProjectBoqContractRequest request, int userId, CancellationToken ct = default)
    {
        await EnsureProjectAsync(projectId, mutable: true, ct);
        var entity = await db.ProjectBoqRevisions.SingleOrDefaultAsync(item =>
            item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (entity.Status == ProjectBoqRevisionStatus.Approved && entity.UpstreamContractId == request.UpstreamContractId)
            return await GetBoqAsync(projectId, id, userId, ct);
        if (entity.Status != ProjectBoqRevisionStatus.TenderApproved) throw new BoqWorkbookException("notTender");
        if (await db.ProjectBoqRevisions.AnyAsync(item => item.OperationalProjectId == projectId &&
                item.Status == ProjectBoqRevisionStatus.Approved, ct))
            throw new BoqWorkbookException("contractBoqExists");
        if (await db.ProjectBoqRevisions.AnyAsync(item => item.OperationalProjectId == projectId &&
                item.Status == ProjectBoqRevisionStatus.TenderApproved && item.RevisionNumber > entity.RevisionNumber, ct))
            throw new BoqWorkbookException("notLatestTender");
        if (!await IsValidUpstreamContractAsync(projectId, request.UpstreamContractId, ct))
            throw new BoqWorkbookException("contract");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        entity.UpstreamContractId = request.UpstreamContractId;
        entity.Status = ProjectBoqRevisionStatus.Approved;
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await EvaluateAlertsBestEffortAsync(projectId, userId, ct);
        return await GetBoqAsync(projectId, id, userId, ct);
    }

    private async Task NotifyBoqSubmittedAsync(ProjectBoqRevision entity, int submittingUserId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking()
            .Where(item => item.Id == entity.OperationalProjectId)
            .Select(item => new { item.Code, item.ProjectManagerUserId })
            .SingleAsync(ct);
        if (!project.ProjectManagerUserId.HasValue || project.ProjectManagerUserId == submittingUserId) return;

        try
        {
            await notifications.NotifyFromTemplateAsync(
                project.ProjectManagerUserId.Value,
                BoqSubmittedTemplate,
                new Dictionary<string, string>
                {
                    ["revision"] = $"R{entity.RevisionNumber}",
                    ["projectCode"] = project.Code,
                },
                refEntityType: EntityTypes.ProjectBoqRevision,
                refEntityId: entity.Id,
                linkUrl: $"/admin/procurement-control/projects/{entity.OperationalProjectId}/boq/{entity.Id}");
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "BOQ {BoqId} was submitted but notification dispatch failed.", entity.Id);
        }
    }

    private async Task NotifyBoqDecisionAsync(ProjectBoqRevision entity, int decidingUserId, CancellationToken ct)
    {
        if (entity.PreparedByUserId == decidingUserId) return;
        var projectCode = await db.OperationalProjects.AsNoTracking()
            .Where(item => item.Id == entity.OperationalProjectId)
            .Select(item => item.Code)
            .SingleAsync(ct);

        try
        {
            await notifications.NotifyFromTemplateAsync(
                entity.PreparedByUserId,
                entity.Status == ProjectBoqRevisionStatus.Rejected ? BoqRejectedTemplate : BoqApprovedTemplate,
                new Dictionary<string, string>
                {
                    ["revision"] = $"R{entity.RevisionNumber}",
                    ["projectCode"] = projectCode,
                    ["reason"] = entity.DecisionReason ?? "-",
                },
                refEntityType: EntityTypes.ProjectBoqRevision,
                refEntityId: entity.Id,
                linkUrl: $"/admin/procurement-control/projects/{entity.OperationalProjectId}/boq/{entity.Id}");
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "BOQ {BoqId} was decided but notification dispatch failed.", entity.Id);
        }
    }

    public Task<MaterialRequestResponse> CreateMaterialRequestAsync(
        int projectId, MaterialRequestUpsertRequest request, int userId, CancellationToken ct = default) =>
        AddMaterialRequestAsync(projectId, request, userId, refusePastNeedDate: true, ct);

    // The need date may pass while a proposal waits for its site check; that does not refuse the approval (006 FR-052).
    public Task<MaterialRequestResponse> CreateHandoffMaterialRequestAsync(
        int projectId, MaterialRequestUpsertRequest request, int userId, CancellationToken ct = default) =>
        AddMaterialRequestAsync(projectId, request, userId, refusePastNeedDate: false, ct);

    private async Task<MaterialRequestResponse> AddMaterialRequestAsync(
        int projectId, MaterialRequestUpsertRequest request, int userId, bool refusePastNeedDate, CancellationToken ct)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        await LockProjectForRequestAsync(projectId, closesRequest: false, ct);
        await ValidateMaterialRequestAsync(projectId, request, refusePastNeedDate, ct);
        var entity = new MaterialRequest
        {
            OperationalProjectId = projectId,
            Code = await AllocateCodeAsync<MaterialRequest>(projectId, "MR", ct),
            SiteRequesterUserId = userId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        ApplyMaterialRequest(entity, request);
        db.MaterialRequests.Add(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await GetRequestAsync(projectId, entity.Id, ct))!;
    }

    public async Task<MaterialRequestResponse?> UpdateMaterialRequestAsync(
        int projectId, int id, MaterialRequestUpsertRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        await LockProjectForRequestAsync(projectId, closesRequest: false, ct);
        var entity = await db.MaterialRequests.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (entity.Status is not (MaterialRequestStatus.Draft or MaterialRequestStatus.ReturnedForRevision))
            throw new ProcurementOperationException("Chỉ được sửa yêu cầu vật tư ở trạng thái Nháp hoặc Trả về.");
        if (entity.SiteRequesterUserId != userId)
            throw new ProcurementOperationException("Chỉ người yêu cầu tại công trường được sửa bản nháp này.");
        await ValidateMaterialRequestAsync(projectId, request, refusePastNeedDate: true, ct);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        db.MaterialRequestLines.RemoveRange(entity.Lines);
        entity.Lines.Clear();
        ApplyMaterialRequest(entity, request);
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetRequestAsync(projectId, id, ct);
    }

    public async Task<IReadOnlyList<QuoteApprovalChainStepResponse>?> GetMaterialRequestApprovalCandidatesAsync(
        int projectId, int id, int userId, CancellationToken ct = default)
    {
        var request = await ReadOwnEditableRequestAsync(projectId, id, userId, ct);
        if (request is null) return null;
        // Only the part inside the BOQ goes to approval, so it alone decides the approvers.
        foreach (var row in await ExcessRowsAsync(request, ct))
            request.Lines.Single(x => x.ProjectBoqLineId == row.BoqLineId).RequestedQuantity = row.Sent;
        var limit = await SiteSettingsService.GetProcurementApprovalLimitAsync(db, ct);
        return await ResourceApprovalChain.CandidatesAsync(db, permissions, ResourceApprovalChain.MaterialModule, projectId,
            ApprovalDecisionRules.RequiresBoardApproval(ResourceApprovalChain.Amount(RequestedAmount(request)), limit),
            [userId], ct);
    }

    public async Task<IReadOnlyList<BoqExcessRow>?> GetMaterialRequestBoqExcessAsync(
        int projectId, int id, int userId, CancellationToken ct = default)
    {
        var request = await ReadOwnEditableRequestAsync(projectId, id, userId, ct);
        return request is null ? null : await ExcessRowsAsync(request, ct);
    }

    private async Task<MaterialRequest?> ReadOwnEditableRequestAsync(int projectId, int id, int userId, CancellationToken ct)
    {
        // The previews come before sending, so they name a cancelled project the way sending does (001 FR-101).
        if (await ProjectMutationLock.CancelledCodeAsync(db, projectId, ct) is { } code)
            throw ProjectCancelledException.RecordAction(code);
        await EnsureProjectAsync(projectId, mutable: true, ct);
        var request = await db.MaterialRequests.AsNoTracking().Include(x => x.Lines).ThenInclude(x => x.ProjectBoqLine)
            .SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId && x.SiteRequesterUserId == userId, ct);
        if (request is null) return null;
        if (request.Status is not (MaterialRequestStatus.Draft or MaterialRequestStatus.ReturnedForRevision))
            throw new ProcurementOperationException("Chỉ chọn người duyệt cho phiếu nháp hoặc phiếu đã trả về.",
                "RESOURCE_APPROVAL_NOT_EDITABLE");
        await EnsureCurrentBoqRevisionAsync(request, ct);
        return request;
    }

    private Task<List<BoqExcessRow>> ExcessRowsAsync(MaterialRequest request, CancellationToken ct) =>
        BoqExcess.RowsAsync(db, [.. request.Lines.Select(x => (x.ProjectBoqLine, x.RequestedQuantity))], ct,
            excludeMaterialRequestId: request.Id);

    public Task<MaterialRequestResponse?> SubmitMaterialRequestAsync(
        int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct = default) =>
        SubmitMaterialRequestAsync(projectId, id, request, userId, legacyConstructionSubmission: false, ct);

    public Task<MaterialRequestResponse?> SubmitLegacyConstructionMaterialRequestAsync(
        int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct = default) =>
        SubmitMaterialRequestAsync(projectId, id, request, userId, legacyConstructionSubmission: true, ct);

    public async Task<MaterialRequestResponse?> TransferCheckedConstructionMaterialRequestAsync(
        ConstructionResourceRequest source, int materialRequestId, CancellationToken ct)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        await LockProjectForRequestAsync(source.OperationalProjectId, closesRequest: false, ct);
        await LockBoqReservationsAsync(source.OperationalProjectId, ct);
        var entity = await db.MaterialRequests.Include(x => x.Lines).ThenInclude(x => x.ProjectBoqLine)
            .SingleOrDefaultAsync(x => x.Id == materialRequestId && x.OperationalProjectId == source.OperationalProjectId, ct);
        if (entity is null) return null;
        var steps = QuoteApprovalChain.Read(source.ApprovalStepsJson);
        if (source.Status != ConstructionReviewStatus.MaterialRequestSubmitted || steps.Count != 2 ||
            steps[0].DecidedAt is null || source.Type != ConstructionResourceType.Material ||
            entity.Status != MaterialRequestStatus.Draft || entity.SiteRequesterUserId != source.CreatedByUserId)
            throw new ProcurementOperationException("Chỉ chuyển đề xuất vật tư đã được xác nhận sang duyệt chi.",
                "RESOURCE_APPROVAL_WRONG_SITE_CHECKER");
        entity.ApprovalStepsJson = source.ApprovalStepsJson;
        entity.ApprovalHistoryJson = source.ApprovalHistoryJson;
        entity.ApprovalLimit = source.ApprovalLimit;
        entity.SubmittedAmount = source.SubmittedAmount;
        entity.RequiresBoardApproval = source.RequiresBoardApproval;
        entity.SubmittedAt = source.SubmittedAt;
        entity.UpdatedAt = DateTime.UtcNow;
        await EnsureBoqAllowanceAsync(entity, ct, includePending: true);
        if (!await CanDecideMaterialRequestAsync(entity, steps[1].ApproverUserId, ct))
            throw new ProcurementOperationException("Người duyệt chi đã chọn thiếu quyền. Trả phiếu để người lập chọn lại.",
                "RESOURCE_APPROVAL_DECIDER_INVALID");
        await PrepareMaterialDecisionAsync(entity, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetRequestAsync(entity.OperationalProjectId, entity.Id, ct);
    }

    private async Task<MaterialRequestResponse?> SubmitMaterialRequestAsync(
        int projectId, int id, ProcurementTransitionRequest request, int userId, bool legacyConstructionSubmission, CancellationToken ct)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        await LockProjectForRequestAsync(projectId, closesRequest: false, ct);
        await LockBoqReservationsAsync(projectId, ct);
        var entity = await db.MaterialRequests.Include(item => item.Lines).ThenInclude(line => line.ProjectBoqLine)
            .SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (entity.SiteRequesterUserId != userId ||
            entity.Status is not (MaterialRequestStatus.Draft or MaterialRequestStatus.ReturnedForRevision or
                MaterialRequestStatus.PendingSiteCheck or MaterialRequestStatus.Submitted))
            throw new ProcurementOperationException("Chỉ người yêu cầu được gửi phiếu nháp hoặc phiếu đã trả về.",
                "RESOURCE_APPROVAL_NOT_EDITABLE");
        if (entity.Status is MaterialRequestStatus.PendingSiteCheck or MaterialRequestStatus.Submitted)
            return await GetRequestAsync(projectId, id, ct);

        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var now = DateTime.UtcNow;
        MaterialRequest? waiting = null;
        if (!legacyConstructionSubmission)
        {
            foreach (var line in entity.Lines) EnsureBoqUnit(line.ProjectBoqLine);
            if (!IsNeedDateAhead(entity.RequiredAt, now, await DisplaySettings.ZoneAsync(db, ct)))
                throw NeedDateBehind();
            await EnsureCurrentBoqRevisionAsync(entity, ct);
            var excess = await ExcessRowsAsync(entity, ct);
            if (BoqExcess.NeedsConfirmation(excess, request.ConfirmedBoqSplit))
                throw new ProcurementOperationException(
                    BoqExcess.ConfirmRequiredMessage, BoqExcess.ConfirmRequiredCode, new { rows = excess });
            if (excess.Count == entity.Lines.Count && excess.All(x => x.Sent == 0))
            {
                await HoldForVariationAsync(entity, userId, now, transaction, ct);
                return await GetRequestAsync(projectId, id, ct);
            }
            // Checked before the split, so a refused request stays in one piece.
            var late = await LateResourceRequest.CheckAsync(db,
                await LateResourceRequest.LocalDateAsync(db, entity.RequiredAt, ct), request.Reason, now, ct);
            if (late is not null)
                entity.ApprovalHistoryJson = LateResourceRequest.Record(entity.ApprovalHistoryJson, userId, late, now);
            if (excess.Count > 0) waiting = await SplitExcessAsync(entity, excess, userId, now, ct);
        }
        var limit = await SiteSettingsService.GetProcurementApprovalLimitAsync(db, ct);
        var amount = ResourceApprovalChain.Amount(RequestedAmount(entity));
        entity.SubmittedAmount = amount;
        entity.ApprovalLimit = limit;
        entity.RequiresBoardApproval = ApprovalDecisionRules.RequiresBoardApproval(amount, limit);
        entity.SubmittedAt = now;
        entity.UpdatedAt = now;
        entity.DecisionReason = null;
        entity.RejectedAt = null;
        entity.RejectedByUserId = null;

        if (legacyConstructionSubmission)
        {
            await EnsureBoqAllowanceAsync(entity, ct, includePending: true);
            await PrepareMaterialDecisionAsync(entity, ct);
            await CrmConcurrency.SaveChangesAsync(db, ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            await NotifyMaterialRequestAsync(entity, userId, MaterialRequestSubmittedTemplate, entity.AssignedProcurementUserId, ct);
            await NotifyMaterialRequestDecidersAsync(entity, userId, ct);
        }
        else
        {
            await EnsureBoqAllowanceAsync(entity, ct, includePending: true);
            var steps = await ResourceApprovalChain.CandidatesAsync(db, permissions, ResourceApprovalChain.MaterialModule,
                projectId, entity.RequiresBoardApproval, [userId], ct);
            var snapshot = ResourceApprovalChain.Pick(steps, request.ApproverUserIds ?? [], now);
            entity.ApprovalStepsJson = QuoteApprovalChain.Write(snapshot);
            entity.Status = MaterialRequestStatus.PendingSiteCheck;
            entity.ApprovalHistoryJson = ResourceApprovalChain.Record(
                entity.ApprovalHistoryJson, userId, entity.Status.ToString(), null, now);
            if (approvalEmails is not null)
            {
                await approvalEmails.EnsureRequestDecidersAsync(entity, ct);
                await approvalEmails.EnqueueSiteCheckAsync(entity, snapshot[0].ApproverUserId, ct);
            }
            await CrmConcurrency.SaveChangesAsync(db, ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            await NotifyMaterialRequestAsync(entity, userId, MaterialRequestSubmittedTemplate, snapshot[0].ApproverUserId, ct);
            var told = waiting is null ? null : await SendWaitingNoticeAsync(waiting);
            await BoqLimitNotices.SendAsync(db, permissions, notifications, logger, projectId,
                entity.Lines.Select(line => line.ProjectBoqLineId), told);
        }
        return await GetRequestAsync(projectId, id, ct);
    }

    /// <summary>A quantity without a unit cannot be bought or checked against the BOQ.</summary>
    internal static void EnsureBoqUnit(ProjectBoqLine line)
    {
        if (string.IsNullOrWhiteSpace(line.Unit))
            throw new ProcurementOperationException(
                $"Dòng BOQ “{line.Description}” chưa có đơn vị nên không trình được. Bổ sung đơn vị trong bản BOQ mới, rồi sửa phiếu, chọn lại dòng đó từ bản mới và trình lại.",
                "BOQ_LINE_UNIT_MISSING", new { line = line.Description });
    }

    private async Task HoldForVariationAsync(MaterialRequest entity, int userId, DateTime now,
        IDbContextTransaction? transaction, CancellationToken ct)
    {
        if (BoqExcess.WaitingSource(entity.ApprovalHistoryJson) is null)
            entity.ApprovalHistoryJson = ResourceApprovalChain.Record(
                entity.ApprovalHistoryJson, userId, BoqExcess.WaitingState, null, now);
        entity.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        await SendWaitingNoticeAsync(entity);
    }

    /// <summary>Keeps the part inside the BOQ on <paramref name="entity"/> and moves the excess to a new draft.</summary>
    private async Task<MaterialRequest> SplitExcessAsync(MaterialRequest entity, List<BoqExcessRow> excess,
        int userId, DateTime now, CancellationToken ct)
    {
        var waiting = new MaterialRequest
        {
            OperationalProjectId = entity.OperationalProjectId,
            Code = await AllocateCodeAsync<MaterialRequest>(entity.OperationalProjectId, "MR", ct),
            SiteRequesterUserId = entity.SiteRequesterUserId,
            ResponsibleSiteUserId = entity.ResponsibleSiteUserId,
            AssignedProcurementUserId = entity.AssignedProcurementUserId,
            RequiredAt = entity.RequiredAt,
            Note = entity.Note,
            CreatedAt = now,
            UpdatedAt = now,
            ApprovalHistoryJson = ResourceApprovalChain.Record(null, userId, BoqExcess.WaitingState, entity.Code, now),
        };
        foreach (var row in excess)
        {
            var line = entity.Lines.Single(x => x.ProjectBoqLineId == row.BoqLineId);
            waiting.Lines.Add(new MaterialRequestLine
            {
                ProjectBoqLineId = row.BoqLineId,
                RequestedQuantity = row.Waiting,
                SortOrder = line.SortOrder,
            });
            line.RequestedQuantity = row.Sent;
            if (row.Sent > 0) continue;
            db.MaterialRequestLines.Remove(line);
            entity.Lines.Remove(line);
        }
        db.MaterialRequests.Add(waiting);
        entity.ApprovalHistoryJson = ResourceApprovalChain.Record(
            entity.ApprovalHistoryJson, userId, BoqExcess.SplitState, waiting.Code, now);
        return waiting;
    }

    private async Task<HashSet<int>> SendWaitingNoticeAsync(MaterialRequest waiting)
    {
        var lineIds = waiting.Lines.Select(x => x.ProjectBoqLineId).ToList();
        return await BoqLimitNotices.SendRedAsync(db, permissions, notifications, logger, waiting.OperationalProjectId,
            EntityTypes.MaterialRequest, waiting.Id, waiting.Code, lineIds,
            $"/admin/procurement-control/projects/{waiting.OperationalProjectId}/material-requests/{waiting.Id}",
            BoqLimitNotices.MaterialViewPermission);
    }

    public async Task<(bool Check, bool Return)> MaterialSiteCheckAccessAsync(
        int projectId, int id, int userId, CancellationToken ct)
    {
        var request = await db.MaterialRequests.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        return request is null ? (false, false) : await MaterialSiteCheckAccessAsync(request, userId, ct);
    }

    private async Task<(bool Check, bool Return)> MaterialSiteCheckAccessAsync(
        MaterialRequest request, int userId, CancellationToken ct)
    {
        if (request.Status != MaterialRequestStatus.PendingSiteCheck) return (false, false);
        if (request.SiteRequesterUserId == userId)
            return (false, await permissions.HasAsync(userId, "proc.material-requests.manage", ct));
        if (await QaQcAcceptanceService.SiteManagerOfAsync(db, request.OperationalProjectId, ct) != userId ||
            !await permissions.HasAsync(userId, "proc.material-requests.site-check", ct))
            return (false, false);
        var steps = QuoteApprovalChain.Read(request.ApprovalStepsJson);
        var selected = steps.Count == 2 && steps[0].ApproverUserId == userId &&
            await ResourceApprovalChain.MaySiteCheckAsync(db, permissions, ResourceApprovalChain.MaterialModule,
                userId, steps[0].RuleKey, ct);
        return (selected, true);
    }

    public async Task<MaterialRequestResponse?> CheckMaterialRequestAtSiteAsync(
        int projectId, int id, ProcurementDecisionRequest request, int userId, CancellationToken ct)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        // A cancelled project takes no pass, return or withdrawal here: Cancel is its way out.
        await LockProjectForRequestAsync(projectId, closesRequest: false, ct);
        await LockBoqReservationsAsync(projectId, ct);
        var entity = await db.MaterialRequests.Include(x => x.Lines).ThenInclude(x => x.ProjectBoqLine)
            .SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        var access = await MaterialSiteCheckAccessAsync(entity, userId, ct);
        if (request.Approved ? !access.Check : !access.Return)
            throw new ProcurementOperationException("Phiếu cần đúng Chỉ huy trưởng đã được chọn để xác nhận.",
                "RESOURCE_APPROVAL_WRONG_SITE_CHECKER");
        if (!request.Approved && string.IsNullOrWhiteSpace(request.Reason))
            throw new ProcurementOperationException("Nhập lý do trả phiếu hoặc rút phiếu về.",
                "RESOURCE_APPROVAL_RETURN_REASON_REQUIRED");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var steps = QuoteApprovalChain.Read(entity.ApprovalStepsJson);
        var now = DateTime.UtcNow;
        entity.UpdatedAt = now;
        entity.DecisionReason = TrimOrNull(request.Reason);
        if (request.Approved)
        {
            await EnsureBoqAllowanceAsync(entity, ct, includePending: true);
            if (!await CanDecideMaterialRequestAsync(entity, steps[1].ApproverUserId, ct))
                throw new ProcurementOperationException("Người duyệt chi đã chọn thiếu quyền. Trả phiếu để người lập chọn lại.",
                    "RESOURCE_APPROVAL_DECIDER_INVALID");
            steps[0] = steps[0] with { DecidedAt = now };
            steps[1] = steps[1] with { StartedAt = now };
            entity.ApprovalStepsJson = QuoteApprovalChain.Write(steps);
            await PrepareMaterialDecisionAsync(entity, ct);
        }
        else
        {
            entity.Status = MaterialRequestStatus.ReturnedForRevision;
            entity.RejectedAt = now;
            entity.RejectedByUserId = userId;
        }

        entity.ApprovalHistoryJson = ResourceApprovalChain.Record(
            entity.ApprovalHistoryJson, userId, entity.Status.ToString(), entity.DecisionReason, now);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        await NotifyMaterialRequestAsync(entity, userId,
            request.Approved ? MaterialRequestSubmittedTemplate : MaterialRequestRejectedTemplate,
            request.Approved ? steps[1].ApproverUserId : entity.SiteRequesterUserId, ct);
        return await GetRequestAsync(projectId, id, ct);
    }

    private async Task PrepareMaterialDecisionAsync(MaterialRequest entity, CancellationToken ct)
    {
        entity.Status = MaterialRequestStatus.Submitted;
        if (approvalEmails is null) return;
        await approvalEmails.EnsureRequestDecidersAsync(entity, ct);
        await approvalEmails.EnqueueRequestRequestsAsync(entity, ct);
    }

    private async Task<bool> CanDecideMaterialRequestAsync(MaterialRequest entity, int userId, CancellationToken ct)
    {
        return (await ResourceApprovalChain.MaterialRequestDeciderIdsAsync(db, permissions, entity, ct, userId)).Contains(userId);
    }

    public async Task<bool> MayDecideStoredMaterialRequestAsync(int projectId, int id, int userId, CancellationToken ct)
    {
        var entity = await db.MaterialRequests.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        return entity is { Status: MaterialRequestStatus.Submitted } &&
            await CanDecideMaterialRequestAsync(entity, userId, ct);
    }

    /// <summary>
    /// Notify eligible legacy approvers, skipping the sender and the buyer already notified.
    /// </summary>
    private async Task NotifyMaterialRequestDecidersAsync(MaterialRequest entity, int actorUserId, CancellationToken ct)
    {
        try
        {
            var deciders = await ResourceApprovalChain.MaterialRequestDeciderIdsAsync(db, permissions, entity, ct);
            var recipients = deciders.Where(id => id != actorUserId && id != entity.AssignedProcurementUserId).ToList();
            if (recipients.Count == 0) return;
            var projectCode = await db.OperationalProjects.AsNoTracking().Where(item => item.Id == entity.OperationalProjectId)
                .Select(item => item.Code).SingleAsync(ct);
            await notifications.NotifyManyFromTemplateAsync(recipients, MaterialRequestSubmittedTemplate,
                new Dictionary<string, string>
                {
                    ["requestCode"] = entity.Code,
                    ["projectCode"] = projectCode,
                    ["reason"] = "-",
                },
                EntityTypes.MaterialRequest, entity.Id,
                $"/admin/procurement-control/projects/{entity.OperationalProjectId}/material-requests/{entity.Id}");
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception,
                "Material request {MaterialRequestId} was sent but the deciders were not notified.", entity.Id);
        }
    }

    public async Task<MaterialRequestResponse?> DecideMaterialRequestAsync(
        int projectId, int id, ProcurementDecisionRequest request, int userId, CancellationToken ct = default,
        int? actedByUserId = null)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        await LockProjectForRequestAsync(projectId, closesRequest: !request.Approved, ct);
        await LockBoqReservationsAsync(projectId, ct);
        var entity = await db.MaterialRequests.Include(item => item.Lines)
            .ThenInclude(line => line.ProjectBoqLine).ThenInclude(line => line.ProjectBoqRevision)
            .SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (actedByUserId == entity.SiteRequesterUserId ||
            actedByUserId is int actor && actor != userId && !await ResourceApprovalChain.CanViewMaterialRequestAsync(permissions, actor, ct) ||
            !await CanDecideMaterialRequestAsync(entity, userId, ct))
        {
            // Preserve the legacy author and limit errors when the shared eligibility check fails.
            if (entity.ApprovalStepsJson is null)
                await EnsureProjectRecordDeciderAsync(projectId, entity.SiteRequesterUserId, null, entity.RequiresBoardApproval,
                    entity.ApprovalLimit, userId, ct);
            throw new ProcurementOperationException("Chỉ người đã được chọn hoặc người được ủy quyền hợp lệ mới được duyệt phiếu.",
                "RESOURCE_APPROVAL_WRONG_DECIDER");
        }
        var target = request.Approved ? MaterialRequestStatus.Approved : MaterialRequestStatus.Rejected;
        if (entity.Status == target) return await GetRequestAsync(projectId, id, ct);
        if (entity.Status != MaterialRequestStatus.Submitted)
            throw new ProcurementOperationException("Chỉ yêu cầu vật tư đã gửi mới có thể được phê duyệt hoặc từ chối.");
        if (!request.Approved && string.IsNullOrWhiteSpace(request.Reason))
            throw new ProcurementOperationException("Lý do từ chối yêu cầu vật tư là bắt buộc.");
        if (request.Approved) await EnsureBoqAllowanceAsync(entity, ct, includePending: entity.ApprovalStepsJson is not null);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var now = DateTime.UtcNow;
        var approvalSteps = QuoteApprovalChain.Read(entity.ApprovalStepsJson);
        if (approvalSteps.Count == 2 && request.Approved)
        {
            approvalSteps[1] = approvalSteps[1] with { DecidedAt = now };
            entity.ApprovalStepsJson = QuoteApprovalChain.Write(approvalSteps);
        }
        entity.Status = target;
        if (approvalSteps.Count == 2)
            entity.ApprovalHistoryJson = ResourceApprovalChain.Record(
                entity.ApprovalHistoryJson, actedByUserId ?? userId, entity.Status.ToString(), TrimOrNull(request.Reason), now);
        entity.ApprovedAt = request.Approved ? now : null;
        entity.ApprovedByUserId = request.Approved ? userId : null;
        entity.RejectedAt = request.Approved ? null : now;
        entity.RejectedByUserId = request.Approved ? null : userId;
        entity.DecisionReason = TrimOrNull(request.Reason);
        entity.UpdatedAt = now;
        if (approvalEmails is not null)
            await approvalEmails.EnqueueRequestResultAsync(request.Approved ? ProcurementEmails.RequestApproved : ProcurementEmails.RequestRejected,
                entity, userId, actedByUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        await NotifyMaterialRequestAsync(entity, userId,
            request.Approved ? MaterialRequestApprovedTemplate : MaterialRequestRejectedTemplate,
            entity.SiteRequesterUserId, ct);
        await EvaluateAlertsBestEffortAsync(projectId, userId, ct);
        return await GetRequestAsync(projectId, id, ct);
    }

    public async Task<MaterialRequestResponse?> CancelMaterialRequestAsync(
        int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        await LockProjectForRequestAsync(projectId, closesRequest: true, ct);
        var entity = await db.MaterialRequests.SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (entity.Status == MaterialRequestStatus.Cancelled) return await GetRequestAsync(projectId, id, ct);
        if (entity.Status is MaterialRequestStatus.Fulfilled or MaterialRequestStatus.Rejected)
            throw new ProcurementOperationException("Yêu cầu đã hoàn tất hoặc bị từ chối không thể hủy.");
        if ((request.Reason?.Trim().Length ?? 0) < 3)
            throw new ProcurementOperationException("Lý do hủy yêu cầu vật tư phải có ít nhất 3 ký tự.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var previousStatus = entity.Status;
        entity.Status = MaterialRequestStatus.Cancelled;
        entity.CancelledAt = DateTime.UtcNow;
        entity.DecisionReason = request.Reason!.Trim();
        entity.UpdatedAt = DateTime.UtcNow;
        if (approvalEmails is not null) await approvalEmails.EnqueueCancelledAsync(entity, previousStatus, userId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        var recipientUserId = userId == entity.SiteRequesterUserId
            ? entity.AssignedProcurementUserId
            : entity.SiteRequesterUserId;
        await NotifyMaterialRequestAsync(entity, userId, MaterialRequestCancelledTemplate, recipientUserId, ct);
        await EvaluateAlertsBestEffortAsync(projectId, userId, ct);
        return await GetRequestAsync(projectId, id, ct);
    }

    private async Task NotifyMaterialRequestAsync(
        MaterialRequest entity,
        int actorUserId,
        string templateCode,
        int recipientUserId,
        CancellationToken ct)
    {
        if (recipientUserId == actorUserId) return;
        var projectCode = await db.OperationalProjects.AsNoTracking()
            .Where(item => item.Id == entity.OperationalProjectId)
            .Select(item => item.Code)
            .SingleAsync(ct);
        try
        {
            await notifications.NotifyFromTemplateAsync(
                recipientUserId,
                templateCode,
                new Dictionary<string, string>
                {
                    ["requestCode"] = entity.Code,
                    ["projectCode"] = projectCode,
                    ["reason"] = entity.DecisionReason ?? "-",
                },
                refEntityType: EntityTypes.MaterialRequest,
                refEntityId: entity.Id,
                linkUrl: $"/admin/procurement-control/projects/{entity.OperationalProjectId}/material-requests/{entity.Id}");
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception,
                "Material request {MaterialRequestId} changed state but notification dispatch failed.", entity.Id);
        }
    }

    private async Task EvaluateAlertsBestEffortAsync(
        int projectId,
        int actorUserId,
        CancellationToken ct)
    {
        try
        {
            await materialAlerts.EvaluateProjectAsync(projectId, actorUserId, ct);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception,
                "Procurement mutation committed but material-alert evaluation failed for project {ProjectId}.",
                projectId);
        }
    }

    public async Task<ContractLineResponse> CreateContractLineAsync(
        int projectId, ContractLineUpsertRequest request, CancellationToken ct = default)
    {
        await using var transaction = await ProjectMutationLock.BeginAsync(db, projectId, ct);
        await EnsureProjectAsync(projectId, mutable: true, ct);
        await ValidateContractLineAsync(projectId, request, null, ct);
        var entity = new ContractLine { CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        ApplyContractLine(entity, request);
        db.ContractLines.Add(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await GetContractLineAsync(projectId, entity.Id, ct))!;
    }

    public async Task<ContractLineResponse?> UpdateContractLineAsync(
        int projectId, int id, ContractLineUpsertRequest request, CancellationToken ct = default)
    {
        await using var transaction = await ProjectMutationLock.BeginAsync(db, projectId, ct);
        await EnsureProjectAsync(projectId, mutable: true, ct);
        var entity = await db.ContractLines.Include(item => item.Contract)
            .SingleOrDefaultAsync(item => item.Id == id && item.Contract.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (entity.Contract.Status != ContractStatus.Draft)
            throw new ProcurementOperationException("Dòng hợp đồng đã ký là bất biến.");
        // Check the source as well as the requested destination: otherwise a
        // caller could move awarded lines out to an ordinary draft contract.
        await EnsureContractNotAwardedAsync(entity.ContractId, ct);
        await ValidateContractLineAsync(projectId, request, id, ct);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        ApplyContractLine(entity, request);
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetContractLineAsync(projectId, id, ct);
    }

    public async Task<WarehouseReceiptResponse> CreateReceiptAsync(
        int projectId, WarehouseReceiptCreateRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginWarehouseAsync(ct);
        await EnsureProjectAsync(projectId, mutable: true, ct);
        if (request.InspectedAt > DateTime.UtcNow)
            throw new ProcurementOperationException("Thời điểm kiểm nhận không được ở tương lai.");
        if (request.ReceivedByUserId != userId)
            throw new ProcurementOperationException("Người nhận kho phải là người dùng đang thực hiện thao tác.");
        await ValidateReceiptLinesAsync(projectId, request.Lines, ct);
        await ValidateReceiptQuantitiesAsync(request.Lines, null, ct);
        var entity = new WarehouseReceipt
        {
            OperationalProjectId = projectId,
            Code = await AllocateCodeAsync<WarehouseReceipt>(projectId, "WR", ct),
            ReceivedByUserId = userId,
            InspectedAt = request.InspectedAt!.Value.ToUniversalTime(),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            Lines = request.Lines.Select(line => new WarehouseReceiptLine
            {
                MaterialRequestLineId = line.MaterialRequestLineId,
                ContractLineId = line.ContractLineId,
                ReceivedQuantity = line.ReceivedQuantity,
            }).ToList(),
        };
        db.WarehouseReceipts.Add(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await GetReceiptAsync(projectId, entity.Id, userId, ct))!;
    }

    public async Task<WarehouseTransactionListResponse> ListWarehouseTransactionsAsync(
        int projectId,
        WarehouseTransactionListParams parameters,
        CancellationToken ct = default)
    {
        // This list has no snapshot contract. Set its isolation explicitly so
        // pooled sessions cannot leave its split reads holding Serializable
        // ranges against concurrent ledger root/line inserts.
        await using var readTransaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct)
            : null;
        await EnsureProjectAsync(projectId, mutable: false, ct);
        if (parameters.OccurredFrom > parameters.OccurredTo)
            throw new ProcurementOperationException("Ngày bắt đầu không được sau ngày kết thúc.");

        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var normalizedType = parameters.Type?.Trim().ToLowerInvariant();
        var rows = new List<WarehouseTransactionListItemResponse>();
        if (normalizedType is null or "receipt")
        {
            var query = ReceiptQuery().Where(item => item.OperationalProjectId == projectId);
            if (parameters.Status.HasValue) query = query.Where(item => item.Status == parameters.Status.Value);
            if (parameters.ResponsibleUserId.HasValue) query = query.Where(item => item.ReceivedByUserId == parameters.ResponsibleUserId.Value);
            if (parameters.OccurredFrom.HasValue)
            {
                var from = DisplaySettings.UtcStartOf(parameters.OccurredFrom.Value, zone);
                query = query.Where(item => item.InspectedAt >= from);
            }
            if (parameters.OccurredTo.HasValue)
            {
                var to = DisplaySettings.UtcEndOf(parameters.OccurredTo.Value, zone);
                query = query.Where(item => item.InspectedAt < to);
            }
            if (!string.IsNullOrWhiteSpace(parameters.Search))
            {
                var pattern = $"%{parameters.Search.Trim()}%";
                query = query.Where(item => EF.Functions.Like(item.Code, pattern) ||
                    EF.Functions.Like(item.ReceivedBy.FullName, pattern) ||
                    item.Lines.Any(line => EF.Functions.Like(line.MaterialRequestLine.ProjectBoqLine.ItemCode, pattern) ||
                        EF.Functions.Like(line.MaterialRequestLine.ProjectBoqLine.Description, pattern)));
            }
            rows.AddRange((await query.ToListAsync(ct)).Select(item => MapWarehouseTransaction(item)));
        }
        if (normalizedType is null or "issue")
        {
            var query = IssueQuery().Where(item => item.OperationalProjectId == projectId);
            if (parameters.Status.HasValue) query = query.Where(item => item.Status == parameters.Status.Value);
            if (parameters.ResponsibleUserId.HasValue) query = query.Where(item => item.ResponsibleSiteUserId == parameters.ResponsibleUserId.Value);
            if (parameters.OccurredFrom.HasValue)
            {
                var from = DisplaySettings.UtcStartOf(parameters.OccurredFrom.Value, zone);
                query = query.Where(item => item.IssuedAt >= from);
            }
            if (parameters.OccurredTo.HasValue)
            {
                var to = DisplaySettings.UtcEndOf(parameters.OccurredTo.Value, zone);
                query = query.Where(item => item.IssuedAt < to);
            }
            if (!string.IsNullOrWhiteSpace(parameters.Search))
            {
                var pattern = $"%{parameters.Search.Trim()}%";
                query = query.Where(item => EF.Functions.Like(item.Code, pattern) ||
                    (item.WorkItemCode != null && EF.Functions.Like(item.WorkItemCode, pattern)) ||
                    EF.Functions.Like(item.IssuedBy.FullName, pattern) ||
                    EF.Functions.Like(item.ResponsibleSiteUser.FullName, pattern) ||
                    item.Lines.Any(line => EF.Functions.Like(line.ProjectBoqLine.ItemCode, pattern) ||
                        EF.Functions.Like(line.ProjectBoqLine.Description, pattern)));
            }
            rows.AddRange((await query.ToListAsync(ct)).Select(item => MapWarehouseTransaction(item)));
        }

        var descending = string.Equals(parameters.SortDirection, "desc", StringComparison.OrdinalIgnoreCase);
        Func<WarehouseTransactionListItemResponse, object> sort = parameters.SortBy switch
        {
            "code" => item => item.Code,
            "status" => item => item.Status,
            "type" => item => item.Type,
            "updatedAt" => item => item.UpdatedAt,
            _ => item => item.OccurredAt,
        };
        var ordered = descending
            ? rows.OrderByDescending(sort).ThenByDescending(item => item.Id)
            : rows.OrderBy(sort).ThenBy(item => item.Id);
        var response = new WarehouseTransactionListResponse
        {
            Total = rows.Count,
            Page = parameters.Page,
            PageSize = parameters.PageSize,
            Items = ordered.Skip((parameters.Page - 1) * parameters.PageSize).Take(parameters.PageSize).ToList(),
            Stock = await GetWarehouseStockAsync(projectId, ct),
        };
        if (readTransaction is not null) await readTransaction.CommitAsync(ct);
        return response;
    }

    public async Task<WarehouseReceiptDetailResponse?> GetWarehouseReceiptAsync(
        int projectId, int id, int userId, CancellationToken ct = default)
    {
        await EnsureProjectAsync(projectId, mutable: false, ct);
        var canReadContracts = await CanReadContractsAsync(userId, ct);
        var item = await ReceiptQuery(canReadContracts)
            .SingleOrDefaultAsync(entity => entity.Id == id && entity.OperationalProjectId == projectId, ct);
        if (item is null) return null;
        var netReceived = new Dictionary<int, decimal>();
        foreach (var line in item.Lines)
            netReceived[line.MaterialRequestLineId] = await NetReceivedAsync(line.MaterialRequestLineId, null, ct);
        var result = MapReceiptDetail(item, netReceived);
        if (item.Status == WarehouseLedgerStatus.Reversed)
        {
            var reversal = await db.WarehouseReceipts.AsNoTracking()
                .Where(entity => entity.ReversalOfReceiptId == item.Id)
                .Select(entity => new { entity.Id, entity.ReversalReason })
                .SingleOrDefaultAsync(ct);
            result.ReversalTransactionId = reversal?.Id;
            result.ReversalReason = reversal?.ReversalReason;
        }
        await PopulateWarehouseContextAsync(projectId, result, canReadContracts, ct);
        return result;
    }

    public async Task<WarehouseReceiptResponse?> UpdateReceiptAsync(
        int projectId, int id, WarehouseReceiptCreateRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginWarehouseAsync(ct);
        await EnsureProjectAsync(projectId, mutable: true, ct);
        var entity = await db.WarehouseReceipts.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (entity.Status != WarehouseLedgerStatus.Draft)
            throw new ProcurementOperationException("Chỉ phiếu nhập kho ở trạng thái Nháp mới được chỉnh sửa.");
        if (entity.ReceivedByUserId != userId || request.ReceivedByUserId != userId)
            throw new ProcurementOperationException("Người nhận kho phải là người dùng đang thực hiện thao tác.");
        if (request.InspectedAt > DateTime.UtcNow)
            throw new ProcurementOperationException("Thời điểm kiểm nhận không được ở tương lai.");
        await ValidateReceiptLinesAsync(projectId, request.Lines, ct);
        await ValidateReceiptQuantitiesAsync(request.Lines, id, ct);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        db.WarehouseReceiptLines.RemoveRange(entity.Lines);
        entity.Lines = request.Lines.Select(line => new WarehouseReceiptLine
        {
            MaterialRequestLineId = line.MaterialRequestLineId,
            ContractLineId = line.ContractLineId,
            ReceivedQuantity = line.ReceivedQuantity,
        }).ToList();
        entity.InspectedAt = request.InspectedAt!.Value.ToUniversalTime();
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetReceiptAsync(projectId, id, userId, ct);
    }

    public async Task<WarehouseReceiptResponse?> PostReceiptAsync(
        int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginWarehouseAsync(ct, projectId);
        await ProjectMutationLock.EnsureNotCancelledAsync(db, projectId, ct);
        await EnsureProjectAsync(projectId, mutable: true, ct);
        var entity = await db.WarehouseReceipts.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (entity.Status == WarehouseLedgerStatus.Posted) return await GetReceiptAsync(projectId, id, userId, ct);
        if (entity.Status != WarehouseLedgerStatus.Draft)
            throw new ProcurementOperationException("Chỉ phiếu nhập kho ở trạng thái Nháp mới được ghi sổ.");
        await EnsureReceiptDoesNotOverfillAsync(entity, ct);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        entity.Status = WarehouseLedgerStatus.Posted;
        entity.PostedAt = DateTime.UtcNow;
        entity.PostedByUserId = userId;
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await RefreshRequestStatusesAsync(entity.Lines.Select(item => item.MaterialRequestLineId), entity.PostedAt.Value, ct);
        using var pdf = lockedPdfs is null ? null : await lockedPdfs.StageAsync(entity, userId, ct);
        // The PDF is staged: a client that leaves now must not split the commit from its file.
        await CrmConcurrency.SaveChangesAsync(db, CancellationToken.None);
        if (transaction is not null) await transaction.CommitAsync(CancellationToken.None);
        pdf?.Keep();
        await EvaluateAlertsBestEffortAsync(projectId, userId, ct);
        return await GetReceiptAsync(projectId, id, userId, ct);
    }

    public async Task<WarehouseReceiptResponse?> ReverseReceiptAsync(
        int projectId, int id, WarehouseReversalRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginWarehouseAsync(ct, projectId);
        await ProjectMutationLock.EnsureNotCancelledAsync(db, projectId, ct);
        await EnsureProjectAsync(projectId, mutable: true, ct);
        var original = await db.WarehouseReceipts.Include(item => item.Lines)
            .ThenInclude(line => line.MaterialRequestLine).ThenInclude(line => line.ProjectBoqLine)
            .SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (original is null) return null;
        if (original.Status == WarehouseLedgerStatus.Reversed)
            return await ReceiptQuery(await CanReadContractsAsync(userId, ct))
                .Where(item => item.ReversalOfReceiptId == id).Select(item => MapReceipt(item)).SingleAsync(ct);
        if (original.Status != WarehouseLedgerStatus.Posted || original.ReversalOfReceiptId.HasValue)
            throw new ProcurementOperationException("Chỉ phiếu nhập kho gốc đã ghi sổ mới được đảo.");
        CrmConcurrency.Apply(db, original, request.RowVersion);
        var stock = await StockByItemCodeAsync(projectId, ct);
        foreach (var line in original.Lines)
        {
            var code = line.MaterialRequestLine.ProjectBoqLine.ItemCode;
            if (stock.GetValueOrDefault(code) < line.ReceivedQuantity)
                throw new ProcurementOperationException($"Không thể đảo phiếu nhập vì tồn kho mã '{code}' sẽ âm.");
            stock[code] -= line.ReceivedQuantity;
        }
        var reversal = new WarehouseReceipt
        {
            OperationalProjectId = projectId,
            Code = await AllocateCodeAsync<WarehouseReceipt>(projectId, "WR", ct),
            Status = WarehouseLedgerStatus.Posted,
            ReversalOfReceiptId = original.Id,
            ReceivedByUserId = userId,
            InspectedAt = DateTime.UtcNow,
            PostedAt = DateTime.UtcNow,
            PostedByUserId = userId,
            ReversalReason = request.Reason.Trim(),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            Lines = original.Lines.Select(line => new WarehouseReceiptLine
            {
                MaterialRequestLineId = line.MaterialRequestLineId,
                ContractLineId = line.ContractLineId,
                ReceivedQuantity = line.ReceivedQuantity,
            }).ToList(),
        };
        original.Status = WarehouseLedgerStatus.Reversed;
        original.UpdatedAt = DateTime.UtcNow;
        db.WarehouseReceipts.Add(reversal);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await RefreshRequestStatusesAsync(original.Lines.Select(item => item.MaterialRequestLineId), reversal.PostedAt.Value, ct);
        using var pdf = lockedPdfs is null ? null : await lockedPdfs.StageAsync(reversal, userId, ct);
        await CrmConcurrency.SaveChangesAsync(db, CancellationToken.None);
        if (transaction is not null) await transaction.CommitAsync(CancellationToken.None);
        pdf?.Keep();
        await EvaluateAlertsBestEffortAsync(projectId, userId, ct);
        return await GetReceiptAsync(projectId, reversal.Id, userId, ct);
    }

    public async Task<WarehouseIssueResponse> CreateIssueAsync(
        int projectId, WarehouseIssueCreateRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginWarehouseAsync(ct);
        await EnsureProjectAsync(projectId, mutable: true, ct);
        if (request.IssuedAt > DateTime.UtcNow)
            throw new ProcurementOperationException("Thời điểm xuất kho không được ở tương lai.");
        if (request.IssuedByUserId != userId)
            throw new ProcurementOperationException("Người xuất kho phải là người dùng đang thực hiện thao tác.");
        await ValidateProjectUserAsync(projectId, request.ResponsibleSiteUserId, null, "Người chịu trách nhiệm tại công trường", ct);
        await ValidateIssueLinesAsync(projectId, request.Lines, ct);
        await ValidateIssueQuantitiesAsync(projectId, request.Lines, ct);
        var entity = new WarehouseIssue
        {
            OperationalProjectId = projectId,
            Code = await AllocateCodeAsync<WarehouseIssue>(projectId, "WI", ct),
            ResponsibleSiteUserId = request.ResponsibleSiteUserId,
            IssuedByUserId = userId,
            IssuedAt = request.IssuedAt!.Value.ToUniversalTime(),
            WorkItemCode = TrimOrNull(request.WorkItemCode),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            Lines = request.Lines.Select(line => new WarehouseIssueLine
            {
                ProjectBoqLineId = line.ProjectBoqLineId,
                IssuedQuantity = line.IssuedQuantity,
            }).ToList(),
        };
        db.WarehouseIssues.Add(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await GetIssueAsync(projectId, entity.Id, ct))!;
    }

    public async Task<WarehouseIssueDetailResponse?> GetWarehouseIssueAsync(
        int projectId, int id, int userId, CancellationToken ct = default)
    {
        await EnsureProjectAsync(projectId, mutable: false, ct);
        var item = await IssueQuery().SingleOrDefaultAsync(entity => entity.Id == id && entity.OperationalProjectId == projectId, ct);
        if (item is null) return null;
        var stock = await StockByItemCodeAsync(projectId, ct);
        var result = MapIssueDetail(item, stock);
        if (item.Status == WarehouseLedgerStatus.Reversed)
        {
            var reversal = await db.WarehouseIssues.AsNoTracking()
                .Where(entity => entity.ReversalOfIssueId == item.Id)
                .Select(entity => new { entity.Id, entity.ReversalReason })
                .SingleOrDefaultAsync(ct);
            result.ReversalTransactionId = reversal?.Id;
            result.ReversalReason = reversal?.ReversalReason;
        }
        await PopulateWarehouseContextAsync(projectId, result, await CanReadContractsAsync(userId, ct), ct);
        return result;
    }

    public async Task<WarehouseIssueResponse?> UpdateIssueAsync(
        int projectId, int id, WarehouseIssueCreateRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginWarehouseAsync(ct);
        await EnsureProjectAsync(projectId, mutable: true, ct);
        var entity = await db.WarehouseIssues.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (entity.Status != WarehouseLedgerStatus.Draft)
            throw new ProcurementOperationException("Chỉ phiếu xuất kho ở trạng thái Nháp mới được chỉnh sửa.");
        if (entity.IssuedByUserId != userId || request.IssuedByUserId != userId)
            throw new ProcurementOperationException("Người xuất kho phải là người dùng đang thực hiện thao tác.");
        if (request.IssuedAt > DateTime.UtcNow)
            throw new ProcurementOperationException("Thời điểm xuất kho không được ở tương lai.");
        await ValidateProjectUserAsync(projectId, request.ResponsibleSiteUserId, null, "Người chịu trách nhiệm tại công trường", ct);
        await ValidateIssueLinesAsync(projectId, request.Lines, ct);
        await ValidateIssueQuantitiesAsync(projectId, request.Lines, ct);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        db.WarehouseIssueLines.RemoveRange(entity.Lines);
        entity.Lines = request.Lines.Select(line => new WarehouseIssueLine
        {
            ProjectBoqLineId = line.ProjectBoqLineId,
            IssuedQuantity = line.IssuedQuantity,
        }).ToList();
        entity.ResponsibleSiteUserId = request.ResponsibleSiteUserId;
        entity.IssuedAt = request.IssuedAt!.Value.ToUniversalTime();
        entity.WorkItemCode = TrimOrNull(request.WorkItemCode);
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetIssueAsync(projectId, id, ct);
    }

    public async Task<WarehouseIssueResponse?> PostIssueAsync(
        int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginWarehouseAsync(ct);
        await EnsureProjectAsync(projectId, mutable: true, ct);
        var entity = await db.WarehouseIssues.Include(item => item.Lines).ThenInclude(line => line.ProjectBoqLine)
            .SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (entity.Status == WarehouseLedgerStatus.Posted) return await GetIssueAsync(projectId, id, ct);
        if (entity.Status != WarehouseLedgerStatus.Draft)
            throw new ProcurementOperationException("Chỉ phiếu xuất kho ở trạng thái Nháp mới được ghi sổ.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var stock = await StockByItemCodeAsync(projectId, ct);
        foreach (var group in entity.Lines.GroupBy(line => line.ProjectBoqLine.ItemCode, StringComparer.OrdinalIgnoreCase))
        {
            var required = group.Sum(line => line.IssuedQuantity);
            if (stock.GetValueOrDefault(group.Key) < required)
                throw new ProcurementOperationException($"Tồn kho mã '{group.Key}' không đủ để ghi sổ phiếu xuất.");
        }
        entity.Status = WarehouseLedgerStatus.Posted;
        entity.PostedAt = DateTime.UtcNow;
        entity.PostedByUserId = userId;
        entity.UpdatedAt = DateTime.UtcNow;
        using var pdf = lockedPdfs is null ? null : await lockedPdfs.StageAsync(entity, userId, ct);
        await CrmConcurrency.SaveChangesAsync(db, CancellationToken.None);
        if (transaction is not null) await transaction.CommitAsync(CancellationToken.None);
        pdf?.Keep();
        await EvaluateAlertsBestEffortAsync(projectId, userId, ct);
        return await GetIssueAsync(projectId, id, ct);
    }

    public async Task<WarehouseIssueResponse?> ReverseIssueAsync(
        int projectId, int id, WarehouseReversalRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginWarehouseAsync(ct);
        await EnsureProjectAsync(projectId, mutable: true, ct);
        var original = await db.WarehouseIssues.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (original is null) return null;
        if (original.Status == WarehouseLedgerStatus.Reversed)
            return await IssueQuery().Where(item => item.ReversalOfIssueId == id).Select(item => MapIssue(item)).SingleAsync(ct);
        if (original.Status != WarehouseLedgerStatus.Posted || original.ReversalOfIssueId.HasValue)
            throw new ProcurementOperationException("Chỉ phiếu xuất kho gốc đã ghi sổ mới được đảo.");
        CrmConcurrency.Apply(db, original, request.RowVersion);
        var reversal = new WarehouseIssue
        {
            OperationalProjectId = projectId,
            Code = await AllocateCodeAsync<WarehouseIssue>(projectId, "WI", ct),
            Status = WarehouseLedgerStatus.Posted,
            ReversalOfIssueId = original.Id,
            ResponsibleSiteUserId = original.ResponsibleSiteUserId,
            IssuedByUserId = userId,
            IssuedAt = DateTime.UtcNow,
            PostedAt = DateTime.UtcNow,
            PostedByUserId = userId,
            WorkItemCode = original.WorkItemCode,
            ReversalReason = request.Reason.Trim(),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            Lines = original.Lines.Select(line => new WarehouseIssueLine
            {
                ProjectBoqLineId = line.ProjectBoqLineId,
                IssuedQuantity = line.IssuedQuantity,
            }).ToList(),
        };
        original.Status = WarehouseLedgerStatus.Reversed;
        original.UpdatedAt = DateTime.UtcNow;
        db.WarehouseIssues.Add(reversal);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        // Saved first: the PDF of the reversal carries its id.
        using var pdf = lockedPdfs is null ? null : await lockedPdfs.StageAsync(reversal, userId, ct);
        await CrmConcurrency.SaveChangesAsync(db, CancellationToken.None);
        if (transaction is not null) await transaction.CommitAsync(CancellationToken.None);
        pdf?.Keep();
        await EvaluateAlertsBestEffortAsync(projectId, userId, ct);
        return await GetIssueAsync(projectId, reversal.Id, ct);
    }

    public async Task<VendorRatingResponse> CreateVendorRatingAsync(
        int projectId, VendorRatingUpsertRequest request, int userId, CancellationToken ct = default)
    {
        await EnsureProjectAsync(projectId, mutable: false, ct);
        var source = await ValidateRatingAsync(projectId, request, null, ct);
        if (await db.VendorRatings.AnyAsync(item => item.ContractId == request.ContractId &&
            (item.Status == VendorRatingStatus.Draft || item.Status == VendorRatingStatus.Submitted), ct))
            throw new ProcurementOperationException("Hợp đồng đã có một bản đánh giá đang xử lý.");
        var previous = await db.VendorRatings.Where(item => item.ContractId == request.ContractId && item.Status == VendorRatingStatus.Approved)
            .OrderByDescending(item => item.VersionNumber).FirstOrDefaultAsync(ct);
        var version = (await db.VendorRatings.Where(item => item.ContractId == request.ContractId)
            .MaxAsync(item => (int?)item.VersionNumber, ct) ?? 0) + 1;
        var entity = new VendorRating
        {
            OperationalProjectId = projectId,
            ContractId = request.ContractId,
            VendorId = source.VendorId,
            ProcurementOwnerUserId = source.ProcurementOwnerUserId,
            PreparedByUserId = userId,
            VersionNumber = version,
            SupersedesVendorRatingId = previous?.Id,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        ApplyRating(entity, request);
        db.VendorRatings.Add(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return (await GetRatingAsync(projectId, entity.Id, ct))!;
    }

    public async Task<VendorRatingResponse?> UpdateVendorRatingAsync(
        int projectId, int id, VendorRatingUpsertRequest request, CancellationToken ct = default)
    {
        var entity = await db.VendorRatings.SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (entity.Status != VendorRatingStatus.Draft)
            throw new ProcurementOperationException("Chỉ được sửa đánh giá nhà cung cấp ở trạng thái Nháp.");
        if (request.ContractId != entity.ContractId)
            throw new ProcurementOperationException("Không được thay đổi hợp đồng của bản đánh giá.");
        await ValidateRatingAsync(projectId, request, id, ct);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        ApplyRating(entity, request);
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetRatingAsync(projectId, id, ct);
    }

    public async Task<VendorRatingResponse?> SubmitVendorRatingAsync(
        int projectId, int id, ProcurementTransitionRequest request, CancellationToken ct = default)
    {
        var entity = await db.VendorRatings.SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        if (entity.Status == VendorRatingStatus.Submitted) return await GetRatingAsync(projectId, id, ct);
        if (entity.Status != VendorRatingStatus.Draft)
            throw new ProcurementOperationException("Chỉ bản đánh giá Nháp mới được gửi.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        entity.Status = VendorRatingStatus.Submitted;
        entity.SubmittedAt = DateTime.UtcNow;
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetRatingAsync(projectId, id, ct);
    }

    public async Task<VendorRatingResponse?> DecideVendorRatingAsync(
        int projectId, int id, ProcurementDecisionRequest request, int userId, CancellationToken ct = default)
    {
        var project = await db.OperationalProjects.AsNoTracking().SingleOrDefaultAsync(item => item.Id == projectId, ct);
        if (project is null) return null;
        if (project.ProjectManagerUserId != userId)
            throw new ProcurementOperationException("Chỉ PM chịu trách nhiệm của dự án được phê duyệt đánh giá nhà cung cấp.");
        await using var transaction = await BeginSerializableAsync(ct);
        var entity = await db.VendorRatings.SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (entity is null) return null;
        var target = request.Approved ? VendorRatingStatus.Approved : VendorRatingStatus.Rejected;
        if (entity.Status == target) return await GetRatingAsync(projectId, id, ct);
        if (entity.Status != VendorRatingStatus.Submitted)
            throw new ProcurementOperationException("Chỉ bản đánh giá đã gửi mới được phê duyệt hoặc từ chối.");
        if (entity.PreparedByUserId == userId)
            throw new ProcurementOperationException("Người lập không được tự phê duyệt đánh giá nhà cung cấp.");
        if (!request.Approved && string.IsNullOrWhiteSpace(request.Reason))
            throw new ProcurementOperationException("Lý do từ chối đánh giá là bắt buộc.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var now = DateTime.UtcNow;
        if (request.Approved)
        {
            var previous = await db.VendorRatings.SingleOrDefaultAsync(item =>
                item.ContractId == entity.ContractId && item.Status == VendorRatingStatus.Approved, ct);
            if (previous is not null)
            {
                if (entity.SupersedesVendorRatingId != previous.Id)
                    throw new ProcurementOperationException("Bản đánh giá thay thế không còn khớp với phiên bản đang được duyệt.");
                previous.Status = VendorRatingStatus.Superseded;
                previous.UpdatedAt = now;
            }
        }
        entity.Status = target;
        entity.ApprovedAt = request.Approved ? now : null;
        entity.ApprovedByUserId = request.Approved ? userId : null;
        entity.RejectedAt = request.Approved ? null : now;
        entity.RejectedByUserId = request.Approved ? null : userId;
        entity.DecisionReason = TrimOrNull(request.Reason);
        entity.UpdatedAt = now;
        using var pdf = lockedPdfs is null || !request.Approved ? null : await lockedPdfs.StageAsync(entity, userId, ct);
        await CrmConcurrency.SaveChangesAsync(db, CancellationToken.None);
        if (transaction is not null) await transaction.CommitAsync(CancellationToken.None);
        pdf?.Keep();
        return await GetRatingAsync(projectId, id, ct);
    }

    private Task<bool> IsValidUpstreamContractAsync(int projectId, int contractId, CancellationToken ct) =>
        db.Contracts.AsNoTracking().AnyAsync(contract =>
            contract.Id == contractId &&
            contract.OperationalProjectId == projectId &&
            contract.Direction == ContractDirection.Upstream &&
            contract.SignedDate != null &&
            contract.Status != ContractStatus.Draft &&
            contract.Status != ContractStatus.Cancelled, ct);

    private async Task ValidateBoqAsync(int projectId, ProjectBoqRevisionRequest request, CancellationToken ct)
    {
        if (!await IsValidUpstreamContractAsync(projectId, request.UpstreamContractId, ct))
            throw new ProcurementOperationException("Execution BOQ phải gắn với hợp đồng đầu ra đã ký, còn hiệu lực và thuộc đúng Dự án.");
        var codes = request.Lines.Select(item => item.ItemCode.Trim().ToUpperInvariant()).ToList();
        if (codes.Count != codes.Distinct(StringComparer.OrdinalIgnoreCase).Count())
            throw new ProcurementOperationException("Mã hạng mục BOQ phải duy nhất trong mỗi phiên bản.");
        if (request.SourceTenderEstimateRevisionId.HasValue)
        {
            var valid = await db.TenderEstimateRevisions.AsNoTracking().AnyAsync(revision =>
                revision.Id == request.SourceTenderEstimateRevisionId &&
                revision.Status == TenderEstimateRevisionStatus.Approved &&
                revision.Tender.WonOpportunityId != null &&
                db.Opportunities.Any(opportunity => opportunity.Id == revision.Tender.WonOpportunityId &&
                    opportunity.OperationalProjectId == projectId), ct);
            if (!valid) throw new ProcurementOperationException("Dự toán thầu nguồn phải được duyệt và thuộc dự án này.");
        }
        if (request.SourceContractAppendixId.HasValue)
        {
            var valid = await db.ContractAppendices.AsNoTracking().AnyAsync(appendix =>
                appendix.Id == request.SourceContractAppendixId &&
                appendix.Status == ContractAppendixStatus.Approved &&
                appendix.Contract.OperationalProjectId == projectId, ct);
            if (!valid) throw new ProcurementOperationException("VO nguồn phải được duyệt và thuộc dự án này.");
        }
    }

    private static void ApplyBoq(ProjectBoqRevision entity, ProjectBoqRevisionRequest request)
    {
        entity.UpstreamContractId = request.UpstreamContractId;
        entity.SourceTenderEstimateRevisionId = request.SourceTenderEstimateRevisionId;
        entity.SourceContractAppendixId = request.SourceContractAppendixId;
        entity.Lines = request.Lines.Select((line, index) => new ProjectBoqLine
        {
            ItemCode = line.ItemCode.Trim().ToUpperInvariant(),
            Description = line.Description.Trim(),
            Unit = line.Unit.Trim(),
            ApprovedQuantity = line.ApprovedQuantity,
            BudgetUnitPrice = line.BudgetUnitPrice,
            Amount = Math.Round(line.ApprovedQuantity * line.BudgetUnitPrice, 4, MidpointRounding.AwayFromZero),
            SortOrder = index,
        }).ToList();
        entity.CostTotal = entity.Lines.Sum(item => item.Amount);
    }

    /// <summary>A need date counts to the end of its day in the company time zone (006 FR-052).</summary>
    public static bool IsNeedDateAhead(DateTime needBy, DateTime nowUtc, TimeZoneInfo zone) =>
        LocalDay(needBy, zone) >= LocalDay(nowUtc, zone);

    private static DateTime LocalDay(DateTime instant, TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeFromUtc(
        instant.Kind == DateTimeKind.Local ? instant.ToUniversalTime() : DateTime.SpecifyKind(instant, DateTimeKind.Utc),
        zone).Date;

    public static ProcurementOperationException NeedDateBehind() =>
        new("Ngày cần đã qua. Chọn ngày cần từ hôm nay trở đi rồi gửi lại.", "MATERIAL_REQUEST_NEED_DATE_PAST");

    private async Task ValidateMaterialRequestAsync(
        int projectId, MaterialRequestUpsertRequest request, bool refusePastNeedDate, CancellationToken ct)
    {
        if (refusePastNeedDate && request.RequiredAt is { } needBy &&
            !IsNeedDateAhead(needBy, DateTime.UtcNow, await DisplaySettings.ZoneAsync(db, ct)))
            throw NeedDateBehind();
        await ValidateProjectUserAsync(projectId, request.ResponsibleSiteUserId, null, "Người chịu trách nhiệm tại công trường", ct);
        await ValidateProjectUserAsync(projectId, request.AssignedProcurementUserId, BuyerPermission, "Nhân viên mua hàng", ct);
        var ids = request.Lines.Select(item => item.ProjectBoqLineId).ToList();
        if (ids.Count != ids.Distinct().Count())
            throw new ProcurementOperationException("Mỗi dòng BOQ chỉ được xuất hiện một lần trong yêu cầu vật tư.");
        var currentRevisionId = await CurrentApprovedRevisionIdAsync(projectId, ct);
        if (!currentRevisionId.HasValue)
            throw new ProcurementOperationException("Dự án chưa có BOQ thi công được duyệt.");
        var boqLines = await db.ProjectBoqLines.AsNoTracking()
            .Where(item => ids.Contains(item.Id) && item.ProjectBoqRevisionId == currentRevisionId)
            .Select(item => new { item.Id, item.ItemCode, item.ApprovedQuantity })
            .ToListAsync(ct);
        if (boqLines.Count != ids.Count)
            throw new ProcurementOperationException("Tất cả dòng yêu cầu phải thuộc phiên bản BOQ đang được duyệt của dự án.");
        // #740: an over-limit quantity may be saved; submit splits it. A line with nothing approved stays refused.
        var closed = boqLines.FirstOrDefault(item => !BoqLimitRules.IsSelectable(item.ApprovedQuantity));
        if (closed is not null)
            throw new ProcurementOperationException(
                $"Mã '{closed.ItemCode}' có khối lượng bằng hoặc nhỏ hơn 0 nên không chọn được.",
                BoqLimitRules.NotSelectableCode, new { itemCode = closed.ItemCode });
    }

    /// <summary>
    /// Approved material request quantity per BOQ line, counting requests raised on earlier
    /// revisions of the same item (M-10: an approved VO creates a new revision).
    /// </summary>
    private async Task<Dictionary<int, decimal>> ApprovedCommitmentsAsync(
        List<int> lineIds, int? excludeRequestId, CancellationToken ct)
    {
        var lineage = await BoqLineage.SameItemLinesAsync(db, lineIds, ct);
        var sameItemIds = lineage.Keys.ToList();
        var rows = await db.MaterialRequestLines.AsNoTracking()
            .Where(item => sameItemIds.Contains(item.ProjectBoqLineId) && item.MaterialRequestId != excludeRequestId &&
                (item.MaterialRequest.Status == MaterialRequestStatus.Approved ||
                 item.MaterialRequest.Status == MaterialRequestStatus.PartiallyFulfilled ||
                 item.MaterialRequest.Status == MaterialRequestStatus.Fulfilled))
            .GroupBy(item => item.ProjectBoqLineId)
            .Select(group => new { BoqLineId = group.Key, Quantity = group.Sum(item => item.RequestedQuantity) })
            .ToListAsync(ct);
        return BoqLineage.Fold(rows.Select(item => (item.BoqLineId, item.Quantity)), lineage);
    }

    private static void ApplyMaterialRequest(MaterialRequest entity, MaterialRequestUpsertRequest request)
    {
        entity.ResponsibleSiteUserId = request.ResponsibleSiteUserId;
        entity.AssignedProcurementUserId = request.AssignedProcurementUserId;
        entity.RequiredAt = request.RequiredAt!.Value.ToUniversalTime();
        entity.Note = TrimOrNull(request.Note);
        entity.Lines = request.Lines.Select((line, index) => new MaterialRequestLine
        {
            ProjectBoqLineId = line.ProjectBoqLineId,
            RequestedQuantity = line.RequestedQuantity,
            SortOrder = index,
        }).ToList();
    }

    private async Task EnsureBoqAllowanceAsync(MaterialRequest request, CancellationToken ct, bool includePending = false)
    {
        await EnsureCurrentBoqRevisionAsync(request, ct);
        var lineIds = request.Lines.Select(item => item.ProjectBoqLineId).ToList();
        var allowance = includePending
            ? await ResourceBoqCommitments.ReadAsync(db, lineIds, ct, excludeMaterialRequestId: request.Id)
            : await ApprovedCommitmentsAsync(lineIds, request.Id, ct);
        foreach (var line in request.Lines)
        {
            var committed = allowance.GetValueOrDefault(line.ProjectBoqLineId);
            if (committed + line.RequestedQuantity > line.ProjectBoqLine.ApprovedQuantity)
                throw new ProcurementOperationException($"Yêu cầu vượt hạn mức còn lại của mã '{line.ProjectBoqLine.ItemCode}'.");
        }
    }

    private async Task EnsureCurrentBoqRevisionAsync(MaterialRequest request, CancellationToken ct)
    {
        var currentRevisionId = await CurrentApprovedRevisionIdAsync(request.OperationalProjectId, ct);
        if (!currentRevisionId.HasValue || request.Lines.Any(item => item.ProjectBoqLine.ProjectBoqRevisionId != currentRevisionId))
            throw new ProcurementOperationException("Yêu cầu phải được đối chiếu lại với phiên bản BOQ đang được duyệt.");
    }

    private async Task EnsureContractNotAwardedAsync(int contractId, CancellationToken ct)
    {
        if (await db.Rfqs.AsNoTracking().AnyAsync(rfq => rfq.ContractId == contractId, ct) ||
            await db.RfqAwards.AsNoTracking().AnyAsync(award => award.ContractId == contractId, ct))
            throw new ProcurementOperationException("Các dòng hợp đồng đã được chọn qua RFQ là bất biến; không được thêm, sửa hoặc chuyển sang hợp đồng khác.");
    }

    private async Task ValidateContractLineAsync(int projectId, ContractLineUpsertRequest request, int? excludeId, CancellationToken ct)
    {
        var contract = await db.Contracts.AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.ContractId, ct);
        if (contract is null || contract.OperationalProjectId != projectId || contract.Direction != ContractDirection.Downstream ||
            contract.Type is not (ContractType.Supply or ContractType.Subcontract))
            throw new ProcurementOperationException("Dòng mua sắm chỉ được gắn với hợp đồng cung ứng hoặc thầu phụ của dự án.");
        if (contract.Status != ContractStatus.Draft)
            throw new ProcurementOperationException("Chỉ được sửa dòng mua sắm khi hợp đồng còn ở trạng thái Nháp.");
        await EnsureContractNotAwardedAsync(contract.Id, ct);
        var currentRevisionId = await CurrentApprovedRevisionIdAsync(projectId, ct);
        var boqLine = await db.ProjectBoqLines.AsNoTracking()
            .Where(item => item.Id == request.ProjectBoqLineId && item.ProjectBoqRevisionId == currentRevisionId)
            .Select(item => new { item.ItemCode, item.ApprovedQuantity }).SingleOrDefaultAsync(ct);
        if (boqLine is null)
            throw new ProcurementOperationException("Dòng hợp đồng phải tham chiếu BOQ đang được duyệt.");
        if (!BoqLimitRules.IsSelectable(boqLine.ApprovedQuantity))
            throw new ProcurementOperationException(
                $"Mã '{boqLine.ItemCode}' có khối lượng bằng hoặc nhỏ hơn 0 nên không chọn được vào hợp đồng.",
                BoqLimitRules.NotSelectableCode, new { itemCode = boqLine.ItemCode });
        await ValidateProjectUserAsync(projectId, request.ProcurementOwnerUserId, BuyerPermission, "Chủ sở hữu mua hàng", ct);
        if (await db.ContractLines.AnyAsync(item => item.ContractId == request.ContractId &&
            item.ProjectBoqLineId == request.ProjectBoqLineId && item.Id != excludeId, ct))
            throw new ProcurementOperationException("Hợp đồng đã có dòng cho mã BOQ này.");
    }

    private static void ApplyContractLine(ContractLine entity, ContractLineUpsertRequest request)
    {
        entity.ContractId = request.ContractId;
        entity.ProjectBoqLineId = request.ProjectBoqLineId;
        entity.ProcurementOwnerUserId = request.ProcurementOwnerUserId;
        entity.Quantity = request.Quantity;
        entity.NegotiatedUnitPrice = request.NegotiatedUnitPrice;
    }

    private async Task ValidateReceiptLinesAsync(int projectId, IReadOnlyCollection<WarehouseReceiptLineRequest> lines, CancellationToken ct)
    {
        var ids = lines.Select(item => item.MaterialRequestLineId).ToList();
        if (ids.Count != ids.Distinct().Count())
            throw new ProcurementOperationException("Mỗi dòng yêu cầu chỉ được xuất hiện một lần trên phiếu nhập.");
        var sourceLines = await db.MaterialRequestLines.AsNoTracking()
            .Where(item => ids.Contains(item.Id) && item.MaterialRequest.OperationalProjectId == projectId &&
                (item.MaterialRequest.Status == MaterialRequestStatus.Approved || item.MaterialRequest.Status == MaterialRequestStatus.PartiallyFulfilled))
            .Select(item => new { item.Id, item.ProjectBoqLineId }).ToListAsync(ct);
        if (sourceLines.Count != ids.Count)
            throw new ProcurementOperationException("Dòng nhập kho phải thuộc yêu cầu vật tư đã duyệt và chưa hoàn tất.");
        foreach (var line in lines.Where(item => item.ContractLineId.HasValue))
        {
            var boqLineId = sourceLines.Single(item => item.Id == line.MaterialRequestLineId).ProjectBoqLineId;
            if (!await db.ContractLines.AnyAsync(item => item.Id == line.ContractLineId && item.Contract.OperationalProjectId == projectId &&
                item.ProjectBoqLineId == boqLineId && item.Contract.Status != ContractStatus.Cancelled, ct))
                throw new ProcurementOperationException("Dòng hợp đồng trên phiếu nhập không khớp với dự án và dòng BOQ.");
        }
    }

    private async Task EnsureReceiptDoesNotOverfillAsync(WarehouseReceipt receipt, CancellationToken ct)
    {
        foreach (var line in receipt.Lines)
        {
            var requested = await db.MaterialRequestLines.Where(item => item.Id == line.MaterialRequestLineId)
                .Select(item => item.RequestedQuantity).SingleAsync(ct);
            var received = await NetReceivedAsync(line.MaterialRequestLineId, receipt.Id, ct);
            if (received + line.ReceivedQuantity > requested)
                throw new ProcurementOperationException("Số lượng nhập vượt quá số lượng đã duyệt của yêu cầu vật tư.");
        }
    }

    private async Task ValidateReceiptQuantitiesAsync(
        IReadOnlyCollection<WarehouseReceiptLineRequest> lines,
        int? excludeReceiptId,
        CancellationToken ct)
    {
        foreach (var line in lines)
        {
            var requested = await db.MaterialRequestLines.AsNoTracking()
                .Where(item => item.Id == line.MaterialRequestLineId)
                .Select(item => item.RequestedQuantity).SingleAsync(ct);
            var received = await NetReceivedAsync(line.MaterialRequestLineId, excludeReceiptId, ct);
            if (received + line.ReceivedQuantity > requested)
                throw new ProcurementOperationException("Số lượng nhập vượt quá số lượng còn lại của yêu cầu vật tư.");
        }
    }

    private async Task RefreshRequestStatusesAsync(IEnumerable<int> requestLineIds, DateTime eventAt, CancellationToken ct)
    {
        var requestIds = await db.MaterialRequestLines.Where(item => requestLineIds.Contains(item.Id))
            .Select(item => item.MaterialRequestId).Distinct().ToListAsync(ct);
        foreach (var request in await db.MaterialRequests.Include(item => item.Lines)
            .Where(item => requestIds.Contains(item.Id)).ToListAsync(ct))
        {
            var received = new List<decimal>();
            foreach (var line in request.Lines) received.Add(await NetReceivedAsync(line.Id, null, ct));
            if (received.Count > 0 && received.Zip(request.Lines, (actual, line) => actual >= line.RequestedQuantity).All(value => value))
            {
                request.Status = MaterialRequestStatus.Fulfilled;
                request.FulfilledAt = eventAt;
            }
            else if (received.Any(value => value > 0))
            {
                request.Status = MaterialRequestStatus.PartiallyFulfilled;
                request.FulfilledAt = null;
            }
            else
            {
                request.Status = MaterialRequestStatus.Approved;
                request.FulfilledAt = null;
            }
            request.UpdatedAt = DateTime.UtcNow;
        }
    }

    private async Task<decimal> NetReceivedAsync(int requestLineId, int? excludeReceiptId, CancellationToken ct)
    {
        var rows = await db.WarehouseReceiptLines.AsNoTracking().Where(line =>
            line.MaterialRequestLineId == requestLineId && line.WarehouseReceiptId != excludeReceiptId &&
            (line.WarehouseReceipt.Status == WarehouseLedgerStatus.Posted || line.WarehouseReceipt.Status == WarehouseLedgerStatus.Reversed))
            .Select(line => new { line.ReceivedQuantity, line.WarehouseReceipt.ReversalOfReceiptId }).ToListAsync(ct);
        return rows.Sum(item => item.ReversalOfReceiptId.HasValue ? -item.ReceivedQuantity : item.ReceivedQuantity);
    }

    private async Task ValidateIssueLinesAsync(int projectId, IReadOnlyCollection<WarehouseIssueLineRequest> lines, CancellationToken ct)
    {
        var ids = lines.Select(item => item.ProjectBoqLineId).ToList();
        if (ids.Count != ids.Distinct().Count())
            throw new ProcurementOperationException("Mỗi dòng BOQ chỉ được xuất hiện một lần trên phiếu xuất.");
        var count = await db.ProjectBoqLines.CountAsync(item => ids.Contains(item.Id) &&
            item.ProjectBoqRevision.OperationalProjectId == projectId && item.ProjectBoqRevision.Status == ProjectBoqRevisionStatus.Approved, ct);
        if (count != ids.Count) throw new ProcurementOperationException("Dòng xuất kho phải tham chiếu BOQ đã được duyệt của dự án.");
    }

    private async Task ValidateIssueQuantitiesAsync(
        int projectId,
        IReadOnlyCollection<WarehouseIssueLineRequest> lines,
        CancellationToken ct)
    {
        var stock = await StockByItemCodeAsync(projectId, ct);
        var codes = await db.ProjectBoqLines.AsNoTracking()
            .Where(item => lines.Select(line => line.ProjectBoqLineId).Contains(item.Id))
            .Select(item => new { item.Id, item.ItemCode }).ToDictionaryAsync(item => item.Id, item => item.ItemCode, ct);
        foreach (var line in lines)
        {
            var code = codes[line.ProjectBoqLineId];
            if (line.IssuedQuantity > stock.GetValueOrDefault(code))
                throw new ProcurementOperationException($"Số lượng xuất vượt tồn kho hiện tại của mã '{code}'.");
        }
    }

    private async Task<Dictionary<string, decimal>> StockByItemCodeAsync(int projectId, CancellationToken ct)
    {
        var receipts = await db.WarehouseReceiptLines.AsNoTracking().Where(line =>
            line.WarehouseReceipt.OperationalProjectId == projectId &&
            (line.WarehouseReceipt.Status == WarehouseLedgerStatus.Posted || line.WarehouseReceipt.Status == WarehouseLedgerStatus.Reversed))
            .Select(line => new { line.MaterialRequestLine.ProjectBoqLine.ItemCode, line.ReceivedQuantity, line.WarehouseReceipt.ReversalOfReceiptId })
            .ToListAsync(ct);
        var issues = await db.WarehouseIssueLines.AsNoTracking().Where(line =>
            line.WarehouseIssue.OperationalProjectId == projectId &&
            (line.WarehouseIssue.Status == WarehouseLedgerStatus.Posted || line.WarehouseIssue.Status == WarehouseLedgerStatus.Reversed))
            .Select(line => new { line.ProjectBoqLine.ItemCode, line.IssuedQuantity, line.WarehouseIssue.ReversalOfIssueId })
            .ToListAsync(ct);
        var stock = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in receipts)
            stock[line.ItemCode] = stock.GetValueOrDefault(line.ItemCode) + (line.ReversalOfReceiptId.HasValue ? -line.ReceivedQuantity : line.ReceivedQuantity);
        foreach (var line in issues)
            stock[line.ItemCode] = stock.GetValueOrDefault(line.ItemCode) + (line.ReversalOfIssueId.HasValue ? line.IssuedQuantity : -line.IssuedQuantity);
        return stock;
    }

    private async Task<List<WarehouseStockItemResponse>> GetWarehouseStockAsync(int projectId, CancellationToken ct)
    {
        var lines = await db.ProjectBoqLines.AsNoTracking()
            .Where(line => line.ProjectBoqRevision.OperationalProjectId == projectId &&
                line.ProjectBoqRevision.Status == ProjectBoqRevisionStatus.Approved)
            .OrderBy(line => line.SortOrder)
            .Select(line => new
            {
                line.Id,
                line.ItemCode,
                line.Description,
                line.Unit,
                line.ApprovedQuantity,
            }).ToListAsync(ct);
        var receipts = await db.WarehouseReceiptLines.AsNoTracking().Where(line =>
                line.WarehouseReceipt.OperationalProjectId == projectId &&
                (line.WarehouseReceipt.Status == WarehouseLedgerStatus.Posted || line.WarehouseReceipt.Status == WarehouseLedgerStatus.Reversed))
            .Select(line => new
            {
                line.MaterialRequestLine.ProjectBoqLine.ItemCode,
                Quantity = line.WarehouseReceipt.ReversalOfReceiptId.HasValue ? -line.ReceivedQuantity : line.ReceivedQuantity,
            }).ToListAsync(ct);
        var issues = await db.WarehouseIssueLines.AsNoTracking().Where(line =>
                line.WarehouseIssue.OperationalProjectId == projectId &&
                (line.WarehouseIssue.Status == WarehouseLedgerStatus.Posted || line.WarehouseIssue.Status == WarehouseLedgerStatus.Reversed))
            .Select(line => new
            {
                line.ProjectBoqLine.ItemCode,
                Quantity = line.WarehouseIssue.ReversalOfIssueId.HasValue ? -line.IssuedQuantity : line.IssuedQuantity,
            }).ToListAsync(ct);
        var receivedByCode = receipts.GroupBy(item => item.ItemCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Quantity), StringComparer.OrdinalIgnoreCase);
        var issuedByCode = issues.GroupBy(item => item.ItemCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Quantity), StringComparer.OrdinalIgnoreCase);
        return lines.Select(line => new WarehouseStockItemResponse
        {
            ProjectBoqLineId = line.Id,
            ItemCode = line.ItemCode,
            Description = line.Description,
            Unit = line.Unit,
            BoqApprovedQuantity = line.ApprovedQuantity,
            ReceivedQuantity = receivedByCode.GetValueOrDefault(line.ItemCode),
            IssuedQuantity = issuedByCode.GetValueOrDefault(line.ItemCode),
            OnHandQuantity = receivedByCode.GetValueOrDefault(line.ItemCode) - issuedByCode.GetValueOrDefault(line.ItemCode),
        }).ToList();
    }

    private async Task PopulateWarehouseContextAsync(
        int projectId, WarehouseReceiptDetailResponse response, bool canReadContracts, CancellationToken ct)
    {
        var context = await GetProjectContextAsync(projectId, canReadContracts, ct);
        response.OperationalProjectCode = context.ProjectCode;
        response.OperationalProjectName = context.ProjectName;
        response.CustomerId = context.CustomerId;
        response.CustomerName = context.CustomerName;
        response.Contracts = context.Contracts;
    }

    private async Task PopulateWarehouseContextAsync(
        int projectId, WarehouseIssueDetailResponse response, bool canReadContracts, CancellationToken ct)
    {
        var context = await GetProjectContextAsync(projectId, canReadContracts, ct);
        response.OperationalProjectCode = context.ProjectCode;
        response.OperationalProjectName = context.ProjectName;
        response.CustomerId = context.CustomerId;
        response.CustomerName = context.CustomerName;
        response.Contracts = context.Contracts;
    }

    private async Task<(string ProjectCode, string ProjectName, int CustomerId, string CustomerName,
        List<MaterialRequestContractContextResponse> Contracts)> GetProjectContextAsync(
            int projectId, bool canReadContracts, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking()
            .Where(item => item.Id == projectId)
            .Select(item => new { item.Code, item.Name, item.CustomerId, CustomerName = item.Customer.Name })
            .SingleAsync(ct);
        if (!canReadContracts) return (project.Code, project.Name, project.CustomerId, project.CustomerName, []);
        var contracts = await db.Contracts.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId)
            .OrderBy(item => item.ContractNumber)
            .Select(item => new MaterialRequestContractContextResponse
            {
                Id = item.Id,
                ContractNumber = item.ContractNumber,
                Direction = item.Direction.ToString(),
                Type = item.Type.ToString(),
                VendorId = item.VendorId,
                VendorName = item.Vendor != null ? item.Vendor.CompanyName : null,
                Status = item.Status.ToString(),
            }).ToListAsync(ct);
        return (project.Code, project.Name, project.CustomerId, project.CustomerName, contracts);
    }

    private async Task<(int VendorId, int ProcurementOwnerUserId)> ValidateRatingAsync(
        int projectId, VendorRatingUpsertRequest request, int? excludeId, CancellationToken ct)
    {
        var contract = await db.Contracts.AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.ContractId, ct);
        if (contract is null || contract.OperationalProjectId != projectId || contract.Direction != ContractDirection.Downstream ||
            contract.VendorId is null || !ContractStatuses.Closed.Contains(contract.Status))
            throw new ProcurementOperationException("Chỉ hợp đồng đối tác đầu ra đã quyết toán hoặc thanh lý của dự án mới được đánh giá.");
        var owners = await db.ContractLines.AsNoTracking().Where(item => item.ContractId == contract.Id)
            .Select(item => item.ProcurementOwnerUserId).Distinct().ToListAsync(ct);
        if (owners.Count != 1)
            throw new ProcurementOperationException("Hợp đồng phải có một chủ sở hữu mua hàng thống nhất trước khi đánh giá.");
        return (contract.VendorId.Value, owners[0]);
    }

    private static void ApplyRating(VendorRating entity, VendorRatingUpsertRequest request)
    {
        entity.QualityScore = request.QualityScore;
        entity.ScheduleScore = request.ScheduleScore;
        entity.CostScore = request.CostScore;
        entity.HseScore = request.HseScore;
        entity.OverallScore = Math.Round((request.QualityScore + request.ScheduleScore + request.CostScore + request.HseScore) / 4m, 2, MidpointRounding.AwayFromZero);
        entity.Comments = TrimOrNull(request.Comments);
    }

    /// <summary>
    /// The project lock, then its state (001 FR-101). A cancelled project only lets a request end
    /// (reject or cancel); a completed one changes nothing.
    /// </summary>
    private async Task LockProjectForRequestAsync(int projectId, bool closesRequest, CancellationToken ct)
    {
        await ProjectMutationLock.AcquireAsync(db, projectId, ct);
        if (await ProjectMutationLock.CancelledCodeAsync(db, projectId, ct) is not { } code)
            await EnsureProjectAsync(projectId, mutable: true, ct);
        else if (!closesRequest)
            throw ProjectCancelledException.RecordAction(code);
    }

    private async Task EnsureProjectAsync(int projectId, bool mutable, CancellationToken ct)
    {
        var status = await db.OperationalProjects.AsNoTracking().Where(item => item.Id == projectId)
            .Select(item => (OperationalProjectStatus?)item.Status).SingleOrDefaultAsync(ct);
        if (!status.HasValue) throw new ProcurementOperationException("Dự án không tồn tại.");
        if (mutable && status is OperationalProjectStatus.Completed or OperationalProjectStatus.Cancelled)
            throw new ProcurementOperationException(
                "Không thể thay đổi dữ liệu mua sắm của dự án đã hoàn thành hoặc đã hủy.", "PROCUREMENT_PROJECT_CLOSED");
    }

    private async Task ValidateProjectUserAsync(int projectId, int userId, string? requiredPermission, string field, CancellationToken ct)
    {
        var member = await db.Users.AsNoTracking().AnyAsync(user => user.Id == userId && user.IsActive &&
            (db.OperationalProjects.Any(project => project.Id == projectId && project.ProjectManagerUserId == userId) ||
             db.OperationalProjectMembers.Any(item => item.OperationalProjectId == projectId && item.UserId == userId && item.EndedAt == null)), ct);
        if (!member) throw new ProcurementOperationException($"{field} phải là thành viên đang hoạt động của dự án.");
        if (requiredPermission is not null && !await permissions.HasAsync(userId, requiredPermission, ct))
            throw new ProcurementOperationException($"{field} phải là người được cấp quyền mua hàng ở Phân quyền.");
    }

    private Task<int?> CurrentApprovedRevisionIdAsync(int projectId, CancellationToken ct) =>
        BoqLineage.CurrentApprovedRevisionIdAsync(db, projectId, ct);

    private async Task<string> AllocateCodeAsync<TEntity>(int projectId, string prefix, CancellationToken ct) where TEntity : class
    {
        // A new project's empty code range can share an index gap with another
        // project. Reserve it for update before reading, so parallel inserts do
        // not both hold shared ranges and then deadlock while converting them.
        List<string> codes = typeof(TEntity) == typeof(MaterialRequest)
            ? await (db.Database.IsSqlServer() ? db.MaterialRequests.FromSqlRaw("SELECT * FROM [material_requests] WITH (UPDLOCK)") : db.MaterialRequests)
                .Where(item => item.OperationalProjectId == projectId).Select(item => item.Code).ToListAsync(ct)
            : typeof(TEntity) == typeof(WarehouseReceipt)
                ? await (db.Database.IsSqlServer() ? db.WarehouseReceipts.FromSqlRaw("SELECT * FROM [warehouse_receipts] WITH (UPDLOCK)") : db.WarehouseReceipts)
                    .Where(item => item.OperationalProjectId == projectId).Select(item => item.Code).ToListAsync(ct)
                : await (db.Database.IsSqlServer() ? db.WarehouseIssues.FromSqlRaw("SELECT * FROM [warehouse_issues] WITH (UPDLOCK)") : db.WarehouseIssues)
                    .Where(item => item.OperationalProjectId == projectId).Select(item => item.Code).ToListAsync(ct);
        var marker = prefix + "-";
        var sequence = codes.Select(code => code.StartsWith(marker, StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(code[marker.Length..], out var value) ? value : 0).DefaultIfEmpty(0).Max() + 1;
        return $"{prefix}-{sequence:D4}";
    }

    /// <param name="receiptProjectId">For posting or reversing a receipt: that project's lock comes before the warehouse lock.</param>
    private async Task<IDbContextTransaction?> BeginWarehouseAsync(CancellationToken ct, int? receiptProjectId = null)
    {
        var transaction = await BeginSerializableAsync(ct);
        if (transaction is null || !db.Database.IsSqlServer()) return transaction;
        try
        {
            if (receiptProjectId is int projectId) await ProjectMutationLock.AcquireAsync(db, projectId, ct);
            // Stock/receipt totals can scan ledger roots from other projects.
            // Serialize only warehouse writes before their first read so those
            // shared ranges cannot deadlock with another ledger root/line write.
            // This deliberately trades cross-project warehouse write throughput
            // for atomic stock checks; other procurement mutations are unaffected.
            await ProjectMutationLock.AcquireResourceAsync(db, "warehouse:ledger-mutation",
                "Warehouse transactions are busy. Reload and retry the operation.", ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    // Two submissions can read each other's drafts and deadlock when both reserve the same BOQ.
    public Task LockBoqReservationsAsync(int projectId, CancellationToken ct = default) =>
        LockBoqReservationsAsync(db, projectId, ct);

    /// <summary>One lock per project for everything that reserves or moves BOQ quantity on requests.</summary>
    internal static Task LockBoqReservationsAsync(AppDbContext db, int projectId, CancellationToken ct) =>
        db.Database.IsSqlServer()
            ? ProjectMutationLock.AcquireResourceAsync(db, $"procurement:mr-submit:{projectId}",
                "Dự án đang xử lý yêu cầu vật tư khác. Vui lòng tải lại và thử lại.", ct)
            : Task.CompletedTask;

    private async Task<IDbContextTransaction?> BeginSerializableAsync(CancellationToken ct) =>
        db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

    private IQueryable<ProjectBoqRevision> BoqQuery(bool canReadContracts = false)
    {
        var query = db.ProjectBoqRevisions.AsNoTracking()
            .Include(item => item.PreparedBy)
            .Include(item => item.Sheets)
            .Include(item => item.Lines.OrderBy(line => line.SortOrder));
        return canReadContracts ? query.Include(item => item.UpstreamContract) : query;
    }

    private IQueryable<ProjectBoqRevision> ApplyBoqListFilters(
        int projectId,
        ProjectBoqRevisionListQuery query)
    {
        var result = db.ProjectBoqRevisions.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId);
        if (query.Status.HasValue) result = result.Where(item => item.Status == query.Status.Value);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            result = result.Where(item =>
                item.RevisionNumber.ToString().Contains(term) ||
                item.PreparedBy != null && item.PreparedBy.FullName != null && item.PreparedBy.FullName.Contains(term) ||
                item.Lines.Any(line => line.ItemCode.Contains(term) || line.Description.Contains(term)));
        }
        return result;
    }

    private static IOrderedQueryable<ProjectBoqRevision> ApplyBoqListSort(
        IQueryable<ProjectBoqRevision> query,
        ProjectBoqRevisionListQuery parameters)
    {
        var descending = string.Equals(parameters.SortDirection, "desc", StringComparison.OrdinalIgnoreCase);
        return parameters.SortBy switch
        {
            "status" => descending ? query.OrderByDescending(item => item.Status).ThenByDescending(item => item.Id) : query.OrderBy(item => item.Status).ThenBy(item => item.Id),
            "total" => descending ? query.OrderByDescending(item => item.CostTotal).ThenByDescending(item => item.Id) : query.OrderBy(item => item.CostTotal).ThenBy(item => item.Id),
            "preparedBy" => descending
                ? query.OrderByDescending(item => item.PreparedBy == null ? string.Empty : item.PreparedBy.FullName).ThenByDescending(item => item.Id)
                : query.OrderBy(item => item.PreparedBy == null ? string.Empty : item.PreparedBy.FullName).ThenBy(item => item.Id),
            "createdAt" => descending ? query.OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id) : query.OrderBy(item => item.CreatedAt).ThenBy(item => item.Id),
            "updatedAt" => descending ? query.OrderByDescending(item => item.UpdatedAt).ThenByDescending(item => item.Id) : query.OrderBy(item => item.UpdatedAt).ThenBy(item => item.Id),
            _ => descending ? query.OrderByDescending(item => item.RevisionNumber).ThenByDescending(item => item.Id) : query.OrderBy(item => item.RevisionNumber).ThenBy(item => item.Id),
        };
    }

    private static IQueryable<ProjectBoqRevisionListItemResponse> SelectBoqListItems(
        IQueryable<ProjectBoqRevision> query, bool canReadContracts)
    {
        // The template catalog lives in code, so the query gets the codes that allow unpriced lines (FR-045).
        var unpricedAllowed = ProjectBoqTemplateCatalog.All.Where(template => template.AllowUnpricedSubmit)
            .Select(template => template.Code).ToList();
        return query.Select(item => new ProjectBoqRevisionListItemResponse
        {
            Id = item.Id,
            OperationalProjectId = item.OperationalProjectId,
            UpstreamContractId = item.UpstreamContractId,
            UpstreamContractNumber = canReadContracts && item.UpstreamContract != null ? item.UpstreamContract.ContractNumber : null,
            RevisionNumber = item.RevisionNumber,
            Currency = item.Currency,
            Status = item.Status,
            CostTotal = item.CostTotal,
            LineCount = item.Lines.Count,
            UnpricedConfirmCount = unpricedAllowed.Contains(item.TemplateCode!)
                ? item.Lines.Count(line => line.PriceMissing)
                : 0,
            ItemCodes = item.Lines.OrderBy(line => line.SortOrder).Select(line => line.ItemCode).ToList(),
            PreparedByUserId = item.PreparedByUserId,
            PreparedByName = item.PreparedBy.FullName,
            SubmittedAt = item.SubmittedAt,
            ApprovedAt = item.ApprovedAt,
            RejectedAt = item.RejectedAt,
            IsFinal = item.OperationalProject != null && item.OperationalProject.FinalProjectBoqRevisionId == item.Id,
            CreatedAt = item.CreatedAt,
            UpdatedAt = item.UpdatedAt,
            RowVersion = CrmConcurrency.Encode(item.RowVersion),
        });
    }

    private IQueryable<MaterialRequest> RequestQuery() => db.MaterialRequests.AsNoTracking()
        .Include(item => item.SiteRequester).Include(item => item.ResponsibleSiteUser).Include(item => item.AssignedProcurementUser)
        .Include(item => item.ApprovedBy).Include(item => item.RejectedBy)
        .Include(item => item.Lines.OrderBy(line => line.SortOrder)).ThenInclude(line => line.ProjectBoqLine);
    private IQueryable<ContractLine> ContractLineQuery() => db.ContractLines.AsNoTracking()
        .Include(item => item.Contract).Include(item => item.ProjectBoqLine).Include(item => item.ProcurementOwner);

    private Task<bool> CanReadContractsAsync(int userId, CancellationToken ct) =>
        permissions.HasAsync(userId, "crm.contracts.view", ct);

    private IQueryable<WarehouseReceipt> ReceiptQuery(bool canReadContracts = false)
    {
        var query = db.WarehouseReceipts.AsNoTracking()
            .Include(item => item.ReceivedBy).Include(item => item.PostedBy)
            .Include(item => item.Lines).ThenInclude(line => line.MaterialRequestLine).ThenInclude(line => line.MaterialRequest)
            .Include(item => item.Lines).ThenInclude(line => line.MaterialRequestLine).ThenInclude(line => line.ProjectBoqLine);
        return canReadContracts
            ? query.Include(item => item.Lines).ThenInclude(line => line.ContractLine)
                .ThenInclude(line => line!.Contract).ThenInclude(contract => contract.Vendor)
            : query;
    }

    private IQueryable<WarehouseIssue> IssueQuery() => db.WarehouseIssues.AsNoTracking()
        .Include(item => item.ResponsibleSiteUser).Include(item => item.IssuedBy).Include(item => item.PostedBy)
        .Include(item => item.Lines).ThenInclude(line => line.ProjectBoqLine);
    private IQueryable<VendorRating> RatingQuery() => db.VendorRatings.AsNoTracking()
        .Include(item => item.Contract).Include(item => item.Vendor).Include(item => item.ProcurementOwner);

    private async Task<ProjectBoqRevisionResponse?> GetBoqAsync(int projectId, int id, int userId, CancellationToken ct)
    {
        var finalId = await db.OperationalProjects.AsNoTracking().Where(item => item.Id == projectId)
            .Select(item => item.FinalProjectBoqRevisionId).SingleAsync(ct);
        var item = await BoqQuery(await CanReadContractsAsync(userId, ct))
            .SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (item is null) return null;
        var response = MapBoq(item, finalId);
        if (item.Status == ProjectBoqRevisionStatus.Approved && id == await CurrentApprovedRevisionIdAsync(projectId, ct))
        {
            var ids = item.Lines.Select(line => line.Id).ToList();
            var usage = await ResourceBoqCommitments.ReadAsync(db, ids, ct);
            foreach (var line in response.Lines.Where(line => BoqLimitRules.IsSelectable(line.ApprovedQuantity) || usage.GetValueOrDefault(line.Id) > 0m))
                line.BoqUsageLevel = BoqLimitRules.Classify(line.ApprovedQuantity, usage.GetValueOrDefault(line.Id));
            await AddForecastsAsync(projectId, response.Lines, usage, ct);
        }
        return response;
    }
    private async Task<MaterialRequestResponse?> GetRequestAsync(int projectId, int id, CancellationToken ct)
    {
        var item = await RequestQuery().SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        if (item is null) return null;
        var currentBoq = await GetMaterialRequestBoqContextAsync(projectId, ct, item);
        return (await MapRequestsAsync([item], currentBoq, ct)).Single();
    }

    private async Task<List<MaterialRequestResponse>> MapRequestsAsync(
        IReadOnlyCollection<MaterialRequest> requests, MaterialRequestBoqContextResponse? currentBoq, CancellationToken ct)
    {
        var quantities = await GetMaterialRequestQuantitiesAsync(requests, currentBoq, ct);
        var limit = requests.Any(IsEditable)
            ? await SiteSettingsService.GetProcurementApprovalLimitAsync(db, ct)
            : null;
        var mapped = requests.Select(item => MapRequest(item, quantities, limit)).ToList();
        await AddSampleWarningsAsync(mapped, ct);
        return mapped;
    }

    /// <summary>Marks the lines whose BOQ item has a material sample that is not approved yet (PH-06). A warning never blocks.</summary>
    private async Task AddSampleWarningsAsync(IReadOnlyCollection<MaterialRequestResponse> requests, CancellationToken ct)
    {
        var warnings = await MaterialSampleWarnings.ForItemsAsync(
            db, requests.SelectMany(request => request.Lines.Select(line => (request.OperationalProjectId, line.ItemCode))), ct);
        foreach (var request in requests)
            foreach (var line in request.Lines)
                if (warnings.TryGetValue((request.OperationalProjectId, line.ItemCode), out var found))
                    line.MaterialSampleWarnings = found;
    }
    private async Task<ContractLineResponse?> GetContractLineAsync(int projectId, int id, CancellationToken ct)
    {
        var item = await ContractLineQuery().SingleOrDefaultAsync(item => item.Id == id && item.Contract.OperationalProjectId == projectId, ct);
        return item is null ? null : MapContractLine(item);
    }
    private async Task<WarehouseReceiptResponse?> GetReceiptAsync(int projectId, int id, int userId, CancellationToken ct)
    {
        var item = await ReceiptQuery(await CanReadContractsAsync(userId, ct))
            .SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        return item is null ? null : MapReceipt(item);
    }
    private async Task<WarehouseIssueResponse?> GetIssueAsync(int projectId, int id, CancellationToken ct)
    {
        var item = await IssueQuery().SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        return item is null ? null : MapIssue(item);
    }
    private async Task<VendorRatingResponse?> GetRatingAsync(int projectId, int id, CancellationToken ct)
    {
        var item = await RatingQuery().SingleOrDefaultAsync(item => item.Id == id && item.OperationalProjectId == projectId, ct);
        return item is null ? null : MapRating(item);
    }

    private static ProjectBoqRevisionResponse MapBoq(ProjectBoqRevision item, int? finalId, IReadOnlyDictionary<int, BoqUsageLevel>? levels = null) => new()
    {
        Id = item.Id,
        OperationalProjectId = item.OperationalProjectId,
        UpstreamContractId = item.UpstreamContractId,
        UpstreamContractNumber = item.UpstreamContract == null ? null : item.UpstreamContract.ContractNumber,
        RevisionNumber = item.RevisionNumber,
        Currency = item.Currency,
        Status = item.Status.ToString(),
        SourceTenderEstimateRevisionId = item.SourceTenderEstimateRevisionId,
        SourceContractAppendixId = item.SourceContractAppendixId,
        CostTotal = item.CostTotal,
        PreparedByUserId = item.PreparedByUserId,
        PreparedByName = item.PreparedBy.FullName,
        SubmittedAt = item.SubmittedAt,
        SubmittedByUserId = item.SubmittedByUserId,
        ApprovedAt = item.ApprovedAt,
        RejectedAt = item.RejectedAt,
        DecisionReason = item.DecisionReason,
        IsFinal = finalId == item.Id,
        CreatedAt = item.CreatedAt,
        UpdatedAt = item.UpdatedAt,
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
        TemplateCode = item.TemplateCode,
        SourceFileName = item.SourceFileName,
        HasWorkbook = item.SourceWorkbookPath != null,
        AllowsUnpricedSubmit = ProjectBoqTemplateCatalog.Find(item.TemplateCode)?.AllowUnpricedSubmit == true,
        SourceWorkPackageId = item.SourceWorkPackageId,
        Sheets = item.Sheets.OrderBy(sheet => sheet.SortOrder).Select(sheet => new ProjectBoqSheetResponse
        {
            Name = sheet.Name,
            ItemCount = sheet.ItemCount,
            MissingPriceCount = sheet.MissingPriceCount,
            Total = sheet.Total,
        }).ToList(),
        Lines = item.Lines.Select(line => new ProjectBoqLineResponse
        {
            BoqUsageLevel = levels != null && levels.TryGetValue(line.Id, out var level) ? level : null,
            Id = line.Id,
            ItemCode = line.ItemCode,
            Description = line.Description,
            Unit = line.Unit,
            ApprovedQuantity = line.ApprovedQuantity,
            BudgetUnitPrice = line.BudgetUnitPrice,
            Amount = line.Amount,
            SheetName = line.SheetName,
            SourceRow = line.SourceRow,
            Stt = line.Stt,
            GroupName = line.GroupName,
            PriceMissing = line.PriceMissing,
            Detail = line.Detail,
        }).ToList(),
    };

    private async Task<Dictionary<int, (decimal Received, decimal Approved, decimal Remaining, BoqUsageLevel? Level)>> GetMaterialRequestQuantitiesAsync(
        IReadOnlyCollection<MaterialRequest> requests,
        MaterialRequestBoqContextResponse? currentBoq,
        CancellationToken ct)
    {
        var lineIds = requests.SelectMany(item => item.Lines).Select(line => line.Id).ToList();
        var currentLines = currentBoq?.Lines.ToDictionary(line => line.ItemCode, StringComparer.OrdinalIgnoreCase);
        var received = await db.WarehouseReceiptLines.AsNoTracking()
            .Where(line => lineIds.Contains(line.MaterialRequestLineId) &&
                (line.WarehouseReceipt.Status == WarehouseLedgerStatus.Posted ||
                 line.WarehouseReceipt.Status == WarehouseLedgerStatus.Reversed))
            .GroupBy(line => line.MaterialRequestLineId)
            .Select(group => new
            {
                LineId = group.Key,
                Quantity = group.Sum(line => line.WarehouseReceipt.ReversalOfReceiptId.HasValue
                    ? -line.ReceivedQuantity
                    : line.ReceivedQuantity),
            }).ToDictionaryAsync(item => item.LineId, item => item.Quantity, ct);
        return requests.SelectMany(item => item.Lines).ToDictionary(
            line => line.Id,
            line =>
            {
                var current = currentLines?.GetValueOrDefault(line.ProjectBoqLine.ItemCode);
                return (
                    received.GetValueOrDefault(line.Id),
                    current?.ApprovedQuantity ?? line.ProjectBoqLine.ApprovedQuantity,
                    current?.RemainingQuantity ?? 0m,
                    current?.BoqUsageLevel);
            });
    }

    private static MaterialRequestResponse MapRequest(
        MaterialRequest item,
        IReadOnlyDictionary<int, (decimal Received, decimal Approved, decimal Remaining, BoqUsageLevel? Level)> quantities,
        decimal? currentLimit)
    {
        var editable = IsEditable(item);
        var amount = editable
            ? ResourceApprovalChain.Amount(RequestedAmount(item))
            : item.SubmittedAmount ?? RequestedAmount(item);
        return new MaterialRequestResponse
        {
            Id = item.Id,
            OperationalProjectId = item.OperationalProjectId,
            Code = item.Code,
            Status = item.Status.ToString(),
            SiteRequesterUserId = item.SiteRequesterUserId,
            SiteRequesterName = item.SiteRequester.FullName,
            ResponsibleSiteUserId = item.ResponsibleSiteUserId,
            ResponsibleSiteUserName = item.ResponsibleSiteUser.FullName,
            AssignedProcurementUserId = item.AssignedProcurementUserId,
            AssignedProcurementUserName = item.AssignedProcurementUser.FullName,
            RequiredAt = item.RequiredAt,
            Note = item.Note,
            SubmittedAt = item.SubmittedAt,
            SubmittedByUserId = item.SubmittedAt.HasValue ? item.SiteRequesterUserId : null,
            SubmittedByName = item.SubmittedAt.HasValue ? item.SiteRequester.FullName : null,
            RequestedAmount = amount,
            UnpricedLineCount = item.Lines.Count(line => line.ProjectBoqLine.PriceMissing || line.ProjectBoqLine.BudgetUnitPrice <= 0),
            ApprovalLimit = editable ? currentLimit : item.ApprovalLimit,
            RequiresBoardApproval = editable
                ? ApprovalDecisionRules.RequiresBoardApproval(amount, currentLimit)
                : item.RequiresBoardApproval,
            ApprovedAt = item.ApprovedAt,
            ApprovedByUserId = item.ApprovedByUserId,
            ApprovedByName = item.ApprovedBy?.FullName,
            RejectedAt = item.RejectedAt,
            RejectedByUserId = item.RejectedByUserId,
            RejectedByName = item.RejectedBy?.FullName,
            FulfilledAt = item.FulfilledAt,
            CancelledAt = item.CancelledAt,
            DecisionReason = item.DecisionReason,
            CreatedAt = item.CreatedAt,
            UpdatedAt = item.UpdatedAt,
            RowVersion = CrmConcurrency.Encode(item.RowVersion),
            ApprovalHistory = ResourceApprovalChain.History(item.ApprovalHistoryJson),
            WaitingForVariation = WaitingSource(item) is not null,
            WaitingSourceCode = WaitingSource(item) is { Length: > 0 } source ? source : null,
            Lines = item.Lines.Select(line => new MaterialRequestLineResponse
            {
                Id = line.Id,
                ProjectBoqLineId = line.ProjectBoqLineId,
                ItemCode = line.ProjectBoqLine.ItemCode,
                Description = line.ProjectBoqLine.Description,
                Unit = line.ProjectBoqLine.Unit,
                RequestedQuantity = line.RequestedQuantity,
                ReceivedQuantity = quantities.GetValueOrDefault(line.Id).Received,
                BoqApprovedQuantity = quantities.GetValueOrDefault(line.Id).Approved,
                BoqRemainingQuantity = quantities.GetValueOrDefault(line.Id).Remaining,
                BoqUsageLevel = quantities.GetValueOrDefault(line.Id).Level,
            }).ToList(),
        };
    }

    private static bool IsEditable(MaterialRequest item) =>
        item.Status is MaterialRequestStatus.Draft or MaterialRequestStatus.ReturnedForRevision;

    // A cancelled or decided request no longer waits for anything.
    private static string? WaitingSource(MaterialRequest item) =>
        IsEditable(item)
            ? BoqExcess.WaitingSource(item.ApprovalHistoryJson)
            : null;

    private static decimal RequestedAmount(MaterialRequest item) =>
        item.Lines.Sum(line => line.RequestedQuantity * line.ProjectBoqLine.BudgetUnitPrice);

    private static MaterialRequestDetailResponse MapRequestDetail(MaterialRequest item, MaterialRequestResponse source)
    {
        return new MaterialRequestDetailResponse
        {
            Id = source.Id,
            OperationalProjectId = source.OperationalProjectId,
            Code = source.Code,
            Status = source.Status,
            SiteRequesterUserId = source.SiteRequesterUserId,
            SiteRequesterName = source.SiteRequesterName,
            ResponsibleSiteUserId = source.ResponsibleSiteUserId,
            ResponsibleSiteUserName = source.ResponsibleSiteUserName,
            AssignedProcurementUserId = source.AssignedProcurementUserId,
            AssignedProcurementUserName = source.AssignedProcurementUserName,
            RequiredAt = source.RequiredAt,
            Note = source.Note,
            SubmittedAt = source.SubmittedAt,
            SubmittedByUserId = source.SubmittedByUserId,
            SubmittedByName = source.SubmittedByName,
            RequestedAmount = source.RequestedAmount,
            UnpricedLineCount = source.UnpricedLineCount,
            ApprovalHistory = source.ApprovalHistory,
            ApprovalSteps = QuoteApprovalChain.MapSteps(item.ApprovalStepsJson,
                item.Status is MaterialRequestStatus.PendingSiteCheck or MaterialRequestStatus.Submitted,
                item.Status == MaterialRequestStatus.PendingSiteCheck ? 0 : 1),
            ApprovalLimit = source.ApprovalLimit,
            RequiresBoardApproval = source.RequiresBoardApproval,
            ApprovedAt = source.ApprovedAt,
            ApprovedByUserId = source.ApprovedByUserId,
            ApprovedByName = source.ApprovedByName,
            RejectedAt = source.RejectedAt,
            RejectedByUserId = source.RejectedByUserId,
            RejectedByName = source.RejectedByName,
            FulfilledAt = source.FulfilledAt,
            CancelledAt = source.CancelledAt,
            DecisionReason = source.DecisionReason,
            CreatedAt = source.CreatedAt,
            UpdatedAt = source.UpdatedAt,
            WaitingForVariation = source.WaitingForVariation,
            WaitingSourceCode = source.WaitingSourceCode,
            RowVersion = source.RowVersion,
            Lines = source.Lines,
        };
    }

    private static ContractLineResponse MapContractLine(ContractLine item) => new()
    {
        Id = item.Id,
        ContractId = item.ContractId,
        ContractNumber = item.Contract.ContractNumber,
        ProjectBoqLineId = item.ProjectBoqLineId,
        ItemCode = item.ProjectBoqLine.ItemCode,
        ProcurementOwnerUserId = item.ProcurementOwnerUserId,
        ProcurementOwnerName = item.ProcurementOwner.FullName,
        Quantity = item.Quantity,
        BudgetUnitPrice = item.ProjectBoqLine.BudgetUnitPrice,
        NegotiatedUnitPrice = item.NegotiatedUnitPrice,
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
    };

    private static WarehouseReceiptResponse MapReceipt(WarehouseReceipt item) => new()
    {
        Id = item.Id,
        OperationalProjectId = item.OperationalProjectId,
        Code = item.Code,
        Status = item.Status.ToString(),
        ReversalOfReceiptId = item.ReversalOfReceiptId,
        ReceivedByUserId = item.ReceivedByUserId,
        ReceivedByName = item.ReceivedBy.FullName,
        InspectedAt = item.InspectedAt,
        PostedAt = item.PostedAt,
        PostedByUserId = item.PostedByUserId,
        PostedByName = item.PostedBy?.FullName,
        ReversalReason = item.ReversalReason,
        CreatedAt = item.CreatedAt,
        UpdatedAt = item.UpdatedAt,
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
        Lines = item.Lines.Select(line => new WarehouseReceiptLineResponse
        {
            Id = line.Id,
            MaterialRequestLineId = line.MaterialRequestLineId,
            ContractLineId = line.ContractLineId,
            MaterialRequestCode = line.MaterialRequestLine.MaterialRequest.Code,
            ItemCode = line.MaterialRequestLine.ProjectBoqLine.ItemCode,
            Description = line.MaterialRequestLine.ProjectBoqLine.Description,
            Unit = line.MaterialRequestLine.ProjectBoqLine.Unit,
            RequestedQuantity = line.MaterialRequestLine.RequestedQuantity,
            ContractNumber = line.ContractLine?.Contract.ContractNumber,
            VendorName = line.ContractLine?.Contract.Vendor?.CompanyName,
            ReceivedQuantity = line.ReceivedQuantity,
        }).ToList(),
    };

    private static WarehouseReceiptDetailResponse MapReceiptDetail(
        WarehouseReceipt item,
        IReadOnlyDictionary<int, decimal> netReceived)
    {
        var source = MapReceipt(item);
        foreach (var line in source.Lines)
            line.NetReceivedQuantity = netReceived.GetValueOrDefault(line.MaterialRequestLineId);
        return new WarehouseReceiptDetailResponse
        {
            Id = source.Id,
            OperationalProjectId = source.OperationalProjectId,
            Code = source.Code,
            Status = source.Status,
            ReversalOfReceiptId = source.ReversalOfReceiptId,
            ReversalTransactionId = source.ReversalTransactionId,
            ReceivedByUserId = source.ReceivedByUserId,
            ReceivedByName = source.ReceivedByName,
            InspectedAt = source.InspectedAt,
            PostedAt = source.PostedAt,
            PostedByUserId = source.PostedByUserId,
            PostedByName = source.PostedByName,
            ReversalReason = source.ReversalReason,
            CreatedAt = source.CreatedAt,
            UpdatedAt = source.UpdatedAt,
            RowVersion = source.RowVersion,
            Lines = source.Lines,
        };
    }

    private static WarehouseIssueResponse MapIssue(WarehouseIssue item) => new()
    {
        Id = item.Id,
        OperationalProjectId = item.OperationalProjectId,
        Code = item.Code,
        Status = item.Status.ToString(),
        ReversalOfIssueId = item.ReversalOfIssueId,
        ResponsibleSiteUserId = item.ResponsibleSiteUserId,
        ResponsibleSiteUserName = item.ResponsibleSiteUser.FullName,
        IssuedByUserId = item.IssuedByUserId,
        IssuedByName = item.IssuedBy.FullName,
        IssuedAt = item.IssuedAt,
        PostedAt = item.PostedAt,
        PostedByUserId = item.PostedByUserId,
        PostedByName = item.PostedBy?.FullName,
        WorkItemCode = item.WorkItemCode,
        ReversalReason = item.ReversalReason,
        CreatedAt = item.CreatedAt,
        UpdatedAt = item.UpdatedAt,
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
        Lines = item.Lines.Select(line => new WarehouseIssueLineResponse
        {
            Id = line.Id,
            ProjectBoqLineId = line.ProjectBoqLineId,
            ItemCode = line.ProjectBoqLine.ItemCode,
            Description = line.ProjectBoqLine.Description,
            Unit = line.ProjectBoqLine.Unit,
            BoqApprovedQuantity = line.ProjectBoqLine.ApprovedQuantity,
            IssuedQuantity = line.IssuedQuantity,
        }).ToList(),
    };

    private static WarehouseIssueDetailResponse MapIssueDetail(
        WarehouseIssue item,
        IReadOnlyDictionary<string, decimal> stock)
    {
        var source = MapIssue(item);
        foreach (var line in source.Lines)
            line.StockOnHand = stock.GetValueOrDefault(line.ItemCode);
        return new WarehouseIssueDetailResponse
        {
            Id = source.Id,
            OperationalProjectId = source.OperationalProjectId,
            Code = source.Code,
            Status = source.Status,
            ReversalOfIssueId = source.ReversalOfIssueId,
            ReversalTransactionId = source.ReversalTransactionId,
            ResponsibleSiteUserId = source.ResponsibleSiteUserId,
            ResponsibleSiteUserName = source.ResponsibleSiteUserName,
            IssuedByUserId = source.IssuedByUserId,
            IssuedByName = source.IssuedByName,
            IssuedAt = source.IssuedAt,
            PostedAt = source.PostedAt,
            PostedByUserId = source.PostedByUserId,
            PostedByName = source.PostedByName,
            WorkItemCode = source.WorkItemCode,
            ReversalReason = source.ReversalReason,
            CreatedAt = source.CreatedAt,
            UpdatedAt = source.UpdatedAt,
            RowVersion = source.RowVersion,
            Lines = source.Lines,
        };
    }

    private static WarehouseTransactionListItemResponse MapWarehouseTransaction(WarehouseReceipt item) => new()
    {
        Id = item.Id,
        OperationalProjectId = item.OperationalProjectId,
        Type = "Receipt",
        Code = item.Code,
        Status = item.Status.ToString(),
        OccurredAt = item.InspectedAt,
        PostedAt = item.PostedAt,
        ActorUserId = item.ReceivedByUserId,
        ActorName = item.ReceivedBy.FullName,
        ReversalOfId = item.ReversalOfReceiptId,
        ReversalReason = item.ReversalReason,
        LineCount = item.Lines.Count,
        TotalQuantity = item.Lines.Sum(line => line.ReceivedQuantity),
        ItemCodes = item.Lines.Select(line => line.MaterialRequestLine.ProjectBoqLine.ItemCode).Distinct().ToList(),
        CreatedAt = item.CreatedAt,
        UpdatedAt = item.UpdatedAt,
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
    };

    private static WarehouseTransactionListItemResponse MapWarehouseTransaction(WarehouseIssue item) => new()
    {
        Id = item.Id,
        OperationalProjectId = item.OperationalProjectId,
        Type = "Issue",
        Code = item.Code,
        Status = item.Status.ToString(),
        OccurredAt = item.IssuedAt,
        PostedAt = item.PostedAt,
        ActorUserId = item.IssuedByUserId,
        ActorName = item.IssuedBy.FullName,
        ResponsibleUserId = item.ResponsibleSiteUserId,
        ResponsibleUserName = item.ResponsibleSiteUser.FullName,
        WorkItemCode = item.WorkItemCode,
        ReversalOfId = item.ReversalOfIssueId,
        ReversalReason = item.ReversalReason,
        LineCount = item.Lines.Count,
        TotalQuantity = item.Lines.Sum(line => line.IssuedQuantity),
        ItemCodes = item.Lines.Select(line => line.ProjectBoqLine.ItemCode).Distinct().ToList(),
        CreatedAt = item.CreatedAt,
        UpdatedAt = item.UpdatedAt,
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
    };

    private static VendorRatingResponse MapRating(VendorRating item) => new()
    {
        Id = item.Id,
        OperationalProjectId = item.OperationalProjectId,
        ContractId = item.ContractId,
        ContractNumber = item.Contract.ContractNumber,
        VendorId = item.VendorId,
        VendorName = item.Vendor.CompanyName,
        VersionNumber = item.VersionNumber,
        Status = item.Status.ToString(),
        ProcurementOwnerUserId = item.ProcurementOwnerUserId,
        ProcurementOwnerName = item.ProcurementOwner.FullName,
        QualityScore = item.QualityScore,
        ScheduleScore = item.ScheduleScore,
        CostScore = item.CostScore,
        HseScore = item.HseScore,
        OverallScore = item.OverallScore,
        Comments = item.Comments,
        PreparedByUserId = item.PreparedByUserId,
        SubmittedAt = item.SubmittedAt,
        ApprovedAt = item.ApprovedAt,
        DecisionReason = item.DecisionReason,
        SupersedesVendorRatingId = item.SupersedesVendorRatingId,
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
    };

    private static string? TrimOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
