using System.Text.Json;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

public sealed class ConstructionOperationException(string message, string? code = null,
    IReadOnlyDictionary<string, object>? values = null) : Exception(message)
{
    /// <summary>Set for errors the client translates; <see cref="Values"/> fills the text.</summary>
    public string? Code { get; } = code;
    public IReadOnlyDictionary<string, object>? Values { get; } = values;
}

public interface IConstructionOperationsService
{
    Task<(ProjectDocumentDownload? File, bool? Approved)> GetSitePreparationDocumentAsync(int projectId, int userId, bool safetyPlan, CancellationToken ct);
    Task<ConstructionPreparationResponse?> GetPreparationAsync(int projectId, CancellationToken ct);
    Task<ConstructionPreparationResponse> UpsertPreparationAsync(int projectId, UpsertConstructionPreparationRequest request, int userId, CancellationToken ct);
    Task<ConstructionPreparationResponse> EvaluateReadinessAsync(int projectId, string rowVersion, int userId, CancellationToken ct);
    Task<ConstructionPreparationResponse> StartAsync(int projectId, string rowVersion, int userId, CancellationToken ct);
    Task<List<RequiredQaQcTemplateResponse>> ListRequiredTemplatesAsync(int projectId, CancellationToken ct);
    Task<List<RequiredQaQcTemplateResponse>> AddRequiredTemplatesAsync(int projectId, AddRequiredQaQcTemplatesRequest request, int userId, CancellationToken ct);
    Task<string?> RemoveRequiredTemplateAsync(int projectId, int id, string rowVersion, CancellationToken ct);
    Task<string?> RequestTemplateNotApplicableAsync(int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct);
    Task<string?> ApproveRequiredTemplateAsync(int projectId, int id, string rowVersion, int userId, CancellationToken ct);
    Task<string?> RequireTemplateAgainAsync(int projectId, int id, string rowVersion, CancellationToken ct);
    Task EnsureQsRestorableAsync(ConstructionQsBatch item, CancellationToken ct);
    Task<List<ConstructionResourceRequestResponse>> ListResourcesAsync(int projectId, CancellationToken ct, int? caller = null, ConstructionProjectPage? page = null);
    Task<ConstructionResourceReferenceDataResponse> GetResourceReferencesAsync(int projectId, CancellationToken ct);
    Task<MaterialSampleRegisterExport?> ExportMaterialResourceAsync(int projectId, int id, CancellationToken ct);
    Task<ConstructionResourceRequestResponse?> GetResourceAsync(int projectId, int id, CancellationToken ct);
    Task<ConstructionResourceRequestResponse> CreateResourceAsync(int projectId, UpsertConstructionResourceRequest request, int userId, CancellationToken ct);
    Task<ConstructionResourceRequestResponse?> UpdateResourceAsync(int projectId, int id, UpsertConstructionResourceRequest request, int userId, CancellationToken ct, bool supervisor = false);
    Task<IReadOnlyList<BoqExcessRow>?> GetResourceBoqExcessAsync(int projectId, int id, int userId, CancellationToken ct);
    Task<IReadOnlyList<QuoteApprovalChainStepResponse>?> ResourceApprovalCandidatesAsync(int projectId, int id, int userId, CancellationToken ct);
    Task<ConstructionResourceRequestResponse?> SubmitResourceForSiteCheckAsync(int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct);
    Task<ConstructionResourceRequestResponse?> ReviewResourceApprovalAsync(int projectId, int id, ProcurementDecisionRequest request, int userId, bool siteCheck, CancellationToken ct);
    Task<ConstructionResourceRequestResponse?> SubmitResourceAsync(int projectId, int id, string rowVersion, int userId, CancellationToken ct, bool supervisor = false);
    Task<ConstructionResourceRequestResponse?> DecideResourceAsync(int projectId, int id, CmDecisionRequest request, int userId, CancellationToken ct);
    Task<List<QaQcTemplateResponse>> ListTemplatesAsync(CancellationToken ct);
    Task<QaQcTemplateResponse> CreateTemplateAsync(CreateQaQcTemplateRequest request, int userId, CancellationToken ct);
    Task<QaQcTemplateResponse?> PublishTemplateAsync(int id, string rowVersion, CancellationToken ct);
    Task<DeletionImpactResponse?> GetTemplateDeletionImpactAsync(int id, CancellationToken ct);
    Task<bool> DeleteTemplateAsync(int id, ConfirmDeletionRequest request, CancellationToken ct);
    Task<List<QaQcDossierResponse>> ListDossiersAsync(int projectId, CancellationToken ct, ConstructionProjectPage? page = null);
    Task<QaQcDossierResponse?> GetDossierAsync(int projectId, int id, CancellationToken ct);
    Task<QaQcDossierResponse> CreateDossierAsync(int projectId, CreateQaQcDossierRequest request, int userId, CancellationToken ct);
    Task<QaQcDossierResponse?> UpdateDossierAsync(int projectId, int id, CreateQaQcDossierRequest request, string rowVersion, int userId, CancellationToken ct, bool supervisor = false);
    Task<List<ConstructionQsBatchResponse>> ListQsAsync(int projectId, CancellationToken ct, ConstructionProjectPage? page = null, int? viewer = null);
    Task<ConstructionQsReferenceDataResponse> GetQsReferencesAsync(int projectId, CancellationToken ct);
    Task<ConstructionQsBatchResponse?> GetQsAsync(int projectId, int id, CancellationToken ct, int? viewer = null);
    Task<ConstructionQsBatchResponse> CreateQsAsync(int projectId, CreateConstructionQsBatchRequest request, int userId, CancellationToken ct);
    Task<ConstructionQsBatchResponse?> UpdateQsAsync(int projectId, int id, CreateConstructionQsBatchRequest request, string rowVersion, int userId, CancellationToken ct);
    Task<IReadOnlyList<QuoteApprovalChainStepResponse>?> QsApprovalCandidatesAsync(int projectId, int id, int userId, CancellationToken ct);
    Task<ConstructionQsBatchResponse?> SubmitQsAsync(int projectId, int id, SubmitConstructionQsRequest request, int userId, CancellationToken ct);
    Task<ConstructionQsBatchResponse?> DecideQsAsync(int projectId, int id, CmDecisionRequest request,
        int userId, CancellationToken ct, bool pm = false, int? callerUserId = null);
    Task<ConstructionQsBatchResponse?> WithdrawQsAsync(int projectId, int id, QsReasonRequest request, int userId, CancellationToken ct);
    Task<ConstructionQsBatchResponse?> TakeOverQsAsync(int projectId, int id, QsReasonRequest request, int userId, CancellationToken ct);
    Task<ConstructionQsBatchResponse?> RecordQsOwnerDispatchAsync(int projectId, int id, QsOwnerDispatchRequest request, int userId, CancellationToken ct);
}

public sealed partial class ConstructionOperationsService(AppDbContext db, IProcurementService procurement, IPermissionService permissions,
    IProjectDocumentService projectDocuments, INotificationService? notifications = null,
    ILogger<ConstructionOperationsService>? logger = null, ILockedRecordPdfService? lockedPdfs = null)
    : IConstructionOperationsService
{
    private const string PermitCondition = "valid required permits";

    public async Task<(ProjectDocumentDownload? File, bool? Approved)> GetSitePreparationDocumentAsync(
        int projectId, int userId, bool safetyPlan, CancellationToken ct)
    {
        var preparation = await db.ConstructionPreparations.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId && item.PublishedAt != null)
            .OrderByDescending(item => item.Version)
            .Select(item => new
            {
                DocumentId = safetyPlan ? item.HsePlanDocumentId : item.BchOrganizationDocumentId,
                item.HsePlanApproved,
            })
            .FirstOrDefaultAsync(ct);
        var file = preparation?.DocumentId is { } id
            ? await projectDocuments.DownloadLinkedAsync(projectId, id, userId, ct)
            : null;
        return (file, safetyPlan ? file is not null && preparation!.HsePlanApproved : null);
    }

    public async Task<ConstructionPreparationResponse?> GetPreparationAsync(int projectId, CancellationToken ct)
    {
        var item = await db.ConstructionPreparations.AsNoTracking().Where(x => x.OperationalProjectId == projectId)
            .OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        if (item is null) return null;
        var (missing, permits) = await MissingReadinessAsync(projectId, item, ct);
        // Permits gate only the start, so a started project reports none.
        if (item.Status == ConstructionPreparationStatus.InConstruction)
        {
            missing.Remove(PermitCondition);
            return Map(item, missing);
        }
        return Map(item, missing, permits.Blocking);
    }

    public async Task<ConstructionPreparationResponse> UpsertPreparationAsync(int projectId, UpsertConstructionPreparationRequest request, int userId, CancellationToken ct)
    {
        EnsureRequiredReferences(request);
        await ValidatePreparationDocumentsAsync(db, projectId, request, ct);
        var current = await db.ConstructionPreparations.Where(x => x.OperationalProjectId == projectId)
            .OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        if (current is { Status: not ConstructionPreparationStatus.Draft })
        {
            if (current.Status == ConstructionPreparationStatus.InConstruction)
                throw ConstructionPreparationChangeService.Error("REQUEST_REQUIRED");
            CrmConcurrency.Apply(db, current, request.RowVersion);
            var previous = current;
            previous.Status = ConstructionPreparationStatus.Superseded;
            previous.UpdatedAt = DateTime.UtcNow;
            previous.UpdatedByUserId = userId;
            current = new ConstructionPreparation { OperationalProjectId = projectId, Version = previous.Version + 1, SupersedesPreparationId = previous.Id, CreatedByUserId = userId };
            db.ConstructionPreparations.Add(current);
        }
        else if (current is null)
        {
            current = new ConstructionPreparation { OperationalProjectId = projectId, CreatedByUserId = userId };
            db.ConstructionPreparations.Add(current);
        }
        else CrmConcurrency.Apply(db, current, request.RowVersion);
        Apply(current, request, userId);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return Map(current)!;
    }

    public async Task<ConstructionPreparationResponse> EvaluateReadinessAsync(int projectId, string rowVersion, int userId, CancellationToken ct)
    {
        var item = await LatestPreparation(projectId, ct);
        if (item.Status == ConstructionPreparationStatus.InConstruction) return Map(item)!;
        CrmConcurrency.Apply(db, item, rowVersion);
        var (missing, permits) = await MissingReadinessAsync(projectId, item, ct);
        item.BudgetBaselineLocked = !missing.Contains("locked budget baseline");
        item.SiteHandoverComplete = !missing.Contains("site handover evidence");
        item.MethodStatementApproved = !item.MethodStatementRequired || !missing.Contains("approved method statement evidence");
        item.HsePlanApproved = !item.HsePlanRequired || !missing.Contains("approved HSE plan evidence");
        item.ReadinessSnapshotJson = await BuildReadinessSnapshot(projectId, item, missing, permits, userId, ct);
        item.Status = missing.Count == 0 ? ConstructionPreparationStatus.ReadyToStart : ConstructionPreparationStatus.Published;
        item.PublishedAt ??= DateTime.UtcNow;
        item.PublishedByUserId ??= userId;
        item.UpdatedAt = DateTime.UtcNow;
        item.UpdatedByUserId = userId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return Map(item, missing, permits.Blocking)!;
    }

    public async Task<ConstructionPreparationResponse> StartAsync(int projectId, string rowVersion, int userId, CancellationToken ct)
    {
        var item = await LatestPreparation(projectId, ct);
        if (item.Status == ConstructionPreparationStatus.InConstruction) return Map(item)!;
        if (item.Status != ConstructionPreparationStatus.ReadyToStart) throw new ConstructionOperationException("Phải hoàn tất đánh giá mức độ sẵn sàng trước khi khởi công.", "CONSTRUCTION_READINESS_NOT_EVALUATED");
        CrmConcurrency.Apply(db, item, rowVersion);
        var (missing, permits) = await MissingReadinessAsync(projectId, item, ct);
        if (missing.Count != 0)
            throw new ConstructionOperationException(
                $"Không thể khởi công. Còn {missing.Count} điều kiện chưa đạt.",
                "CONSTRUCTION_START_BLOCKED", new Dictionary<string, object> { ["count"] = missing.Count });
        item.Status = ConstructionPreparationStatus.InConstruction;
        item.StartedAt = DateTime.UtcNow;
        item.StartedByUserId = userId;
        await ApproveRequiredTemplatesAtStartAsync(projectId, userId, ct);
        item.ReadinessSnapshotJson = await BuildReadinessSnapshot(projectId, item, missing, permits, userId, ct);
        item.UpdatedAt = DateTime.UtcNow;
        item.UpdatedByUserId = userId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return Map(item, missing)!;
    }

    public async Task<List<ConstructionResourceRequestResponse>> ListResourcesAsync(int projectId, CancellationToken ct, int? caller = null, ConstructionProjectPage? page = null)
    {
        var archived = page?.Archived == true;
        var query = db.ConstructionResourceRequests.AsNoTracking().Include(x => x.Lines).ThenInclude(x => x.ProjectBoqLine).Where(x => x.OperationalProjectId == projectId &&
            (page != null && page.Id != null || (x.ArchivedAt != null) == archived));
        if (page?.Id is int id) query = query.Where(x => x.Id == id);
        else
        {
            if (page?.ResourceType is ConstructionResourceType type) query = query.Where(x => x.Type == type);
            if (page?.ResourceStatus is ConstructionReviewStatus status) query = query.Where(x => x.Status == status);
            if (page?.Search?.Trim() is { Length: > 0 } term)
                query = query.Where(x => x.Code.Contains(term) || x.Reason.Contains(term));
        }
        if (page?.ContractId is int contractId) query = query.Where(x => x.ProcurementContractId == contractId);
        var ordered = query.OrderBy(x => x.NeedByDate).ThenBy(x => x.Id);
        var items = page is null ? await ordered.ToListAsync(ct) : await page.ReadAsync(ordered, ct);
        // Level shows where an open material request would take its BOQ line once approved.
        var open = items.Where(x => x.ArchivedAt == null && x.Type == ConstructionResourceType.Material &&
            x.Status is ConstructionReviewStatus.Draft or ConstructionReviewStatus.PendingCmReview or
                ConstructionReviewStatus.PendingResourceSiteCheck).ToList();
        var lineIds = open.SelectMany(ResourceBoqIds).Distinct().ToList();
        var committed = await ResourceBoqCommitments.ReadAsync(db, lineIds, ct);
        var levels = open.ToDictionary(x => x.Id, x => x.Lines.Where(line => line.ProjectBoqLine != null)
            .Select(line => BoqLimitRules.Classify(line.ProjectBoqLine!.ApprovedQuantity,
                committed.GetValueOrDefault(line.ProjectBoqLine.Id) +
                (x.Status == ConstructionReviewStatus.Draft ? line.Quantity : 0m))).DefaultIfEmpty().Max());
        // FR-041: every material request with a BOQ line shows the warning, whatever its status.
        var warnings = await SampleWarningsAsync(projectId, items.Where(x => x.Type == ConstructionResourceType.Material).ToList(), ct);
        var currentSiteManager = caller.HasValue && await permissions.HasAsync(caller.Value, "construction.resource-request.site-check", ct)
            ? await QaQcAcceptanceService.SiteManagerOfAsync(db, projectId, ct) : null;
        var records = await ResourceRecordInfoAsync(items, ct);
        var schedule = await ResourceScheduleAsync(projectId, items, ct);
        return items.Select(x =>
        {
            var item = Map(x);
            var canActAtSite = caller.HasValue && caller == currentSiteManager &&
                x.CreatedByUserId != caller && x.LastEditedByUserId != caller;
            return item with
            {
                BoqUsageLevel = levels.TryGetValue(x.Id, out var level) ? level : null,
                Record = records.Info(x),
                PlannedStart = x.ProjectScheduleNodeId is Guid startNode ? schedule.GetValueOrDefault(startNode)?.PlannedStart : null,
                PlannedEnd = x.ProjectScheduleNodeId is Guid endNode ? schedule.GetValueOrDefault(endNode)?.PlannedEnd : null,
                ApprovalHistory = item.ApprovalHistory?.Select(h => h with { UserName = records.Name(h.UserId) }).ToList(),
                MaterialSampleWarnings = warnings.GetValueOrDefault(x.Id),
                CanSiteCheck = x.Status == ConstructionReviewStatus.PendingResourceSiteCheck && canActAtSite &&
                    item.ApprovalSteps?.FirstOrDefault()?.ApproverUserId == caller,
                CanReturnFromSiteCheck = x.Status == ConstructionReviewStatus.PendingResourceSiteCheck &&
                    (canActAtSite || x.CreatedByUserId == caller),
                CanWithdrawFromApproval = x.Status == ConstructionReviewStatus.PendingResourceApproval && x.CreatedByUserId == caller,
            };
        }).ToList();
    }

    /// <summary>
    /// Warns on material requests whose BOQ item has a sample slip that is not approved yet (PH-06). BCH raises
    /// these, and CM approves them before the system turns them into material requests that BCH cannot open.
    /// </summary>
    private async Task<Dictionary<int, IReadOnlyList<MaterialSampleWarning>>> SampleWarningsAsync(
        int projectId, IReadOnlyCollection<ConstructionResourceRequest> items, CancellationToken ct)
    {
        var keyed = items.SelectMany(x => x.Lines.Where(line => line.ProjectBoqLine != null)
            .Select(line => (x.Id, Key: (projectId, ItemCode: line.ProjectBoqLine!.ItemCode)))).ToList();
        var found = await MaterialSampleWarnings.ForItemsAsync(db, keyed.Select(x => x.Key), ct);
        return keyed.Where(x => found.ContainsKey(x.Key)).GroupBy(x => x.Id)
            .ToDictionary(x => x.Key, x => (IReadOnlyList<MaterialSampleWarning>)x.SelectMany(line => found[line.Key]).ToList());
    }

    private static List<int> ResourceBoqIds(ConstructionResourceRequest row) =>
        row.Lines.Select(x => x.ProjectBoqLineId).OfType<int>().ToList();

    private async Task<Dictionary<Guid, ProjectScheduleItem>> ResourceScheduleAsync(
        int projectId, IReadOnlyList<ConstructionResourceRequest> rows, CancellationToken ct)
    {
        var nodes = rows.Select(x => x.ProjectScheduleNodeId).OfType<Guid>().Distinct().ToList();
        if (nodes.Count == 0) return [];
        var revisionId = await db.ProjectScheduleRevisions.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == ProjectScheduleRevisionStatus.Published)
            .OrderByDescending(x => x.Version).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
        return await db.ProjectScheduleItems.AsNoTracking()
            .Where(x => x.RevisionId == revisionId && nodes.Contains(x.NodeId)).ToDictionaryAsync(x => x.NodeId, ct);
    }

    public async Task<ConstructionResourceReferenceDataResponse> GetResourceReferencesAsync(int projectId, CancellationToken ct)
    {
        // Same current BOQ as Cung ứng and VO: the latest approved revision (an approved VO adds one).
        var revisionId = await db.ProjectBoqRevisions.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == ProjectBoqRevisionStatus.Approved)
            .OrderByDescending(x => x.ApprovedAt)
            .ThenByDescending(x => x.RevisionNumber)
            .Select(x => (int?)x.Id)
            .FirstOrDefaultAsync(ct);

        var boqLines = new List<ConstructionResourceBoqLineReferenceResponse>();
        if (revisionId.HasValue)
        {
            var lines = await db.ProjectBoqLines.AsNoTracking()
                .Where(x => x.ProjectBoqRevisionId == revisionId.Value)
                .Where(BoqLimitRules.Selectable)
                .OrderBy(x => x.SortOrder)
                .Select(x => new { x.Id, x.ItemCode, x.Description, x.Unit, x.ApprovedQuantity, x.Brand, x.IsMaterial })
                .ToListAsync(ct);
            var lineIds = lines.Select(x => x.Id).ToList();
            var committed = await ResourceBoqCommitments.ReadAsync(db, lineIds, ct);
            var issued = await ResourceIssuedQuantitiesAsync(lineIds, ct);
            boqLines.AddRange(lines.Select(x => new ConstructionResourceBoqLineReferenceResponse(
                x.Id, x.ItemCode, x.Description, x.Unit, x.ApprovedQuantity,
                Math.Max(x.ApprovedQuantity - committed.GetValueOrDefault(x.Id), 0m),
                issued.GetValueOrDefault(x.Id), x.Brand, x.IsMaterial)));
        }

        var projectManagerId = await db.OperationalProjects.AsNoTracking()
            .Where(x => x.Id == projectId)
            .Select(x => x.ProjectManagerUserId)
            .SingleAsync(ct);
        var memberIds = await db.OperationalProjectMembers.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.EndedAt == null)
            .Select(x => x.UserId)
            .ToListAsync(ct);
        if (projectManagerId.HasValue) memberIds.Add(projectManagerId.Value);
        memberIds = memberIds.Distinct().ToList();

        var users = await db.Users.AsNoTracking()
            .Where(x => memberIds.Contains(x.Id) && x.IsActive)
            .Select(x => new
            {
                x.Id,
                Name = x.FullName ?? x.Email,
                RoleCode = x.RoleEntity != null ? x.RoleEntity.Code : x.Role.ToString(),
                RoleName = x.RoleEntity != null ? x.RoleEntity.Name : x.Role.ToString(),
                RoleLabelKey = x.RoleEntity != null ? x.RoleEntity.LabelKey : null,
                DepartmentId = x.Department != null && x.Department.IsActive ? x.DepartmentRoleGroupId : null,
                DepartmentLabelKey = x.Department != null && x.Department.IsActive ? x.Department.LabelKey : null,
            })
            .OrderBy(x => x.Name)
            .ToListAsync(ct);
        var siteUsers = users.Select(x => new ConstructionResourceUserReferenceResponse(x.Id, x.Name, x.RoleCode, x.RoleName, x.RoleLabelKey, x.DepartmentId, x.DepartmentLabelKey)).ToList();
        var buyerIds = await permissions.FilterByRolePermissionAsync(users.Select(x => x.Id).ToList(), ProcurementService.BuyerPermission, ct);
        var procurementUsers = users.Where(x => buyerIds.Contains(x.Id))
            .Select(x => new ConstructionResourceUserReferenceResponse(x.Id, x.Name, x.RoleCode, x.RoleName, x.RoleLabelKey, x.DepartmentId, x.DepartmentLabelKey)).ToList();
        return new ConstructionResourceReferenceDataResponse(boqLines, siteUsers, procurementUsers);
    }
    private async Task<Dictionary<int, decimal>> ResourceIssuedQuantitiesAsync(List<int> lineIds, CancellationToken ct)
    {
    var lineage = await BoqLineage.SameItemLinesAsync(db, lineIds, ct);
    var siblings = lineage.Keys.ToList();
    var receipts = await db.WarehouseReceiptLines.AsNoTracking()
        .Where(x => siblings.Contains(x.MaterialRequestLine.ProjectBoqLineId) &&
            x.MaterialRequestLine.ProjectBoqLine.ProjectBoqRevision.Status == ProjectBoqRevisionStatus.Approved &&
            (x.WarehouseReceipt.Status == WarehouseLedgerStatus.Posted ||
             x.WarehouseReceipt.Status == WarehouseLedgerStatus.Reversed))
        .Select(x => new { x.MaterialRequestLine.ProjectBoqLineId,
            Quantity = x.WarehouseReceipt.ReversalOfReceiptId.HasValue ? -x.ReceivedQuantity : x.ReceivedQuantity })
        .ToListAsync(ct);
    return BoqLineage.Fold(receipts.Select(x => (x.ProjectBoqLineId, x.Quantity)), lineage);
    }

    public async Task<ConstructionResourceRequestResponse?> GetResourceAsync(int projectId, int id, CancellationToken ct)
    {
        var item = await db.ConstructionResourceRequests.AsNoTracking().Include(x => x.Lines).ThenInclude(x => x.ProjectBoqLine)
            .SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (item is null) return null;
        var warnings = item.Type == ConstructionResourceType.Material ? await SampleWarningsAsync(projectId, [item], ct) : [];
        var schedule = await ResourceScheduleAsync(projectId, [item], ct);
        var planned = item.ProjectScheduleNodeId is Guid node ? schedule.GetValueOrDefault(node) : null;
        return Map(item) with
        {
            MaterialSampleWarnings = warnings.GetValueOrDefault(item.Id),
            PlannedStart = planned?.PlannedStart,
            PlannedEnd = planned?.PlannedEnd,
        };
    }

    private async Task<ResourceRecords> ResourceRecordInfoAsync(
        IReadOnlyList<ConstructionResourceRequest> items, CancellationToken ct)
    {
        var userIds = items.SelectMany(x => new int?[]
            {
                x.CreatedByUserId, x.SubmittedByUserId, x.CmReviewedByUserId, x.SuppliedByUserId,
                x.ResponsibleSiteUserId, x.AssignedProcurementUserId,
            }.Concat(ResourceApprovalChain.History(x.ApprovalHistoryJson).Select(h => (int?)h.UserId)))
            .OfType<int>().Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(x => userIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FullName ?? x.Email, ct);
        return new ResourceRecords(names);
    }

    private sealed record ResourceRecords(Dictionary<int, string> Names)
    {
        public string? Name(int? userId) => userId is int id ? Names.GetValueOrDefault(id) : null;

        public ResourceRequestRecordInfo Info(ConstructionResourceRequest x) => new(
            x.CreatedAt, Name(x.CreatedByUserId), x.SubmittedAt, Name(x.SubmittedByUserId),
            x.CmReviewedAt, Name(x.CmReviewedByUserId), Name(x.SuppliedByUserId),
            Name(x.ResponsibleSiteUserId), Name(x.AssignedProcurementUserId),
            x.Lines.Count == 1 && x.Lines[0].ProjectBoqLine is { } line ? line.ItemCode + " · " + line.Description : null);
    }

    public async Task<ConstructionResourceRequestResponse> CreateResourceAsync(int projectId, UpsertConstructionResourceRequest request, int userId, CancellationToken ct)
    {
        await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        request.WbsCode = await ResolveWbsCodeAsync(projectId, request.ProjectScheduleNodeId, null, null, false, ct);
        await ValidateResource(projectId, request, ct);
        var code = await SequentialCodes.NextAsync(db.ConstructionResourceRequests.Select(x => x.Code), $"RR-{projectId:D4}-", 4, ct);
        var item = new ConstructionResourceRequest { OperationalProjectId = projectId, Code = code, CreatedByUserId = userId, LastEditedByUserId = userId };
        ApplyResource(item, request); db.ConstructionResourceRequests.Add(item);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return Map(item);
    }

    public async Task<ConstructionResourceRequestResponse?> UpdateResourceAsync(int projectId, int id, UpsertConstructionResourceRequest request, int userId, CancellationToken ct, bool supervisor = false)
    {
        var item = await db.ConstructionResourceRequests.Include(x => x.Lines).SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (item is null) return null;
        RecordArchiving.EnsureActive(item.ArchivedAt);
        if (item.Status is ConstructionReviewStatus.ResourceReturned or ConstructionReviewStatus.CmRejected)
            EnsureResourceCanSubmit(item, userId);
        else
            EnsureDraftOwner(item.Status, item.CreatedByUserId, userId, supervisor);
        request.WbsCode = await ResolveWbsCodeAsync(projectId, request.ProjectScheduleNodeId,
            item.ProjectScheduleNodeId, item.WbsCode, true, ct);
        await ValidateResource(projectId, request, ct); CrmConcurrency.Apply(db, item, request.RowVersion); ApplyResource(item, request); item.LastEditedByUserId = userId;
        await CrmConcurrency.SaveChangesAsync(db, ct); return Map(item);
    }

    public async Task<IReadOnlyList<QuoteApprovalChainStepResponse>?> ResourceApprovalCandidatesAsync(
        int projectId, int id, int userId, CancellationToken ct)
    {
        var row = await ReadOwnSubmittableResourceAsync(projectId, id, userId, ct);
        if (row is null) return null;
        // Only the part inside the BOQ goes to approval, so it alone decides the approvers.
        foreach (var part in await ResourceExcessRowsAsync(row, ct))
            row.Lines.Single(x => x.ProjectBoqLineId == part.BoqLineId).Quantity = part.Sent;
        var valuation = await ResourceValuationAsync(row, ct);
        return await ResourceCandidatesAsync(row, valuation.OverLimit, ct);
    }

    public async Task<IReadOnlyList<BoqExcessRow>?> GetResourceBoqExcessAsync(
        int projectId, int id, int userId, CancellationToken ct)
    {
        var row = await ReadOwnSubmittableResourceAsync(projectId, id, userId, ct);
        return row is null ? null : await ResourceExcessRowsAsync(row, ct);
    }

    private async Task<ConstructionResourceRequest?> ReadOwnSubmittableResourceAsync(
        int projectId, int id, int userId, CancellationToken ct)
    {
        var row = await db.ConstructionResourceRequests.AsNoTracking().Include(x => x.Lines).ThenInclude(x => x.ProjectBoqLine)
            .SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id && x.CreatedByUserId == userId, ct);
        if (row is null) return null;
        RecordArchiving.EnsureActive(row.ArchivedAt);
        EnsureResourceCanSubmit(row, userId);
        await EnsureNeedDateAheadAsync(row, ct);
        return row;
    }

    /// <summary>Only material is split; equipment and labour keep the whole-request block of the valuation.</summary>
    private async Task<List<BoqExcessRow>> ResourceExcessRowsAsync(ConstructionResourceRequest row, CancellationToken ct) =>
        row.Type != ConstructionResourceType.Material
            ? []
            : await BoqExcess.RowsAsync(db, await CurrentResourceLinesAsync(row, ct), ct,
                excludeResourceRequestId: row.Id);

    public async Task<ConstructionResourceRequestResponse?> SubmitResourceForSiteCheckAsync(
        int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct)
    {
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        await procurement.LockBoqReservationsAsync(projectId, ct);
        var row = await db.ConstructionResourceRequests.Include(x => x.Lines).SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (row is null) return null;
        RecordArchiving.EnsureActive(row.ArchivedAt);
        if (row.CreatedByUserId == userId &&
            row.Status is ConstructionReviewStatus.PendingCmReview or ConstructionReviewStatus.PendingResourceSiteCheck)
            return Map(row);

        EnsureResourceCanSubmit(row, userId);
        await EnsureNeedDateAheadAsync(row, ct);
        CrmConcurrency.Apply(db, row, request.RowVersion!);
        var now = DateTime.UtcNow;
        ConstructionResourceRequest? waiting = null;
        // Only at sending: a request sent before the unit rule keeps its approval path (FR-054b).
        await CurrentResourceLinesAsync(row, ct, sending: true);
        var excess = await ResourceExcessRowsAsync(row, ct);
        if (BoqExcess.NeedsConfirmation(excess, request.ConfirmedBoqSplit))
            throw new ProcurementOperationException(
                BoqExcess.ConfirmRequiredMessage, BoqExcess.ConfirmRequiredCode, new { rows = excess });
        if (excess.Count == row.Lines.Count && excess.All(x => x.Sent == 0))
        {
            await HoldResourceForVariationAsync(row, userId, now, ct);
            if (tx is not null) await tx.CommitAsync(ct);
            await SendWaitingNoticeAsync(row);
            return Map(row);
        }
        // Checked before the split, so a refused request stays in one piece. The need date is a plain date.
        var late = await LateResourceRequest.CheckAsync(
            db, DateOnly.FromDateTime(row.NeedByDate), request.Reason, now, ct);
        if (late is not null)
            row.ApprovalHistoryJson = LateResourceRequest.Record(row.ApprovalHistoryJson, userId, late, now);
        if (excess.Count > 0) waiting = await SplitResourceAsync(row, excess, userId, now, ct);
        var valuation = await ResourceValuationAsync(row, ct);
        var options = await ResourceCandidatesAsync(row, valuation.OverLimit, ct);
        var approval = ResourceApprovalChain.Pick(options, request.ApproverUserIds ?? [], now);
        row.SubmittedAmount = valuation.Amount;
        row.ApprovalLimit = valuation.Limit;
        row.RequiresBoardApproval = valuation.OverLimit;
        row.SubmittedWithoutPrice = valuation.Unpriced;
        row.SubmittedByUserId = userId;
        row.ApprovalStepsJson = QuoteApprovalChain.Write(approval);
        row.Status = ConstructionReviewStatus.PendingResourceSiteCheck;
        row.ApprovalHistoryJson = ResourceApprovalChain.Record(row.ApprovalHistoryJson, userId, row.Status.ToString(), null, now);
        row.SubmittedAt = now;
        row.UpdatedAt = now;
        row.CmDecisionReason = null;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        await NotifyResourceAsync(row, userId, approval[0].ApproverUserId);
        var told = waiting is null ? null : await SendWaitingNoticeAsync(waiting);
        await NotifyBoqLimitAsync(row, told);
        return Map(row);
    }

    private async Task HoldResourceForVariationAsync(
        ConstructionResourceRequest row, int userId, DateTime now, CancellationToken ct)
    {
        if (BoqExcess.WaitingSource(row.ApprovalHistoryJson) is null)
            row.ApprovalHistoryJson = ResourceApprovalChain.Record(
                row.ApprovalHistoryJson, userId, BoqExcess.WaitingState, null, now);
        row.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
    }

    /// <summary>Keeps the part inside the BOQ on <paramref name="row"/> and moves the excess to a new draft.</summary>
    private async Task<ConstructionResourceRequest> SplitResourceAsync(
        ConstructionResourceRequest row, IReadOnlyList<BoqExcessRow> excess, int userId, DateTime now, CancellationToken ct)
    {
        var waiting = new ConstructionResourceRequest
        {
            OperationalProjectId = row.OperationalProjectId,
            Code = await SequentialCodes.NextAsync(db.ConstructionResourceRequests.Select(x => x.Code),
                $"RR-{row.OperationalProjectId:D4}-", 4, ct),
            Type = row.Type,
            ProjectScheduleNodeId = row.ProjectScheduleNodeId,
            WbsCode = row.WbsCode,
            NeedByDate = row.NeedByDate,
            Reason = row.Reason,
            ResponsibleSiteUserId = row.ResponsibleSiteUserId,
            AssignedProcurementUserId = row.AssignedProcurementUserId,
            CreatedByUserId = row.CreatedByUserId,
            LastEditedByUserId = row.LastEditedByUserId,
            ApprovalHistoryJson = ResourceApprovalChain.Record(null, userId, BoqExcess.WaitingState, row.Code, now),
        };
        db.ConstructionResourceRequests.Add(waiting);
        foreach (var part in excess)
        {
            var line = row.Lines.Single(x => x.ProjectBoqLineId == part.BoqLineId);
            waiting.Lines.Add(new ConstructionResourceRequestLine
            {
                ProjectBoqLineId = line.ProjectBoqLineId, Quantity = part.Waiting, Unit = line.Unit,
                Location = line.Location, Note = line.Note, SortOrder = line.SortOrder,
            });
            if (part.Sent == 0)
            {
                db.ConstructionResourceRequestLines.Remove(line);
                row.Lines.Remove(line);
            }
            else line.Quantity = part.Sent;
        }
        row.ApprovalHistoryJson = ResourceApprovalChain.Record(
            row.ApprovalHistoryJson, userId, BoqExcess.SplitState, waiting.Code, now);
        return waiting;
    }

    private async Task<HashSet<int>?> SendWaitingNoticeAsync(ConstructionResourceRequest waiting) =>
        notifications is null || ResourceBoqIds(waiting).Count == 0
            ? null
            : await BoqLimitNotices.SendRedAsync(db, permissions, notifications, logger, waiting.OperationalProjectId,
                EntityTypes.ConstructionResourceRequest, waiting.Id, waiting.Code, ResourceBoqIds(waiting),
                $"/admin/construction/bch/resource-requests?projectId={waiting.OperationalProjectId}",
                BoqLimitNotices.ResourceViewPermission);

    public async Task<ConstructionResourceRequestResponse?> ReviewResourceApprovalAsync(
        int projectId, int id, ProcurementDecisionRequest request, int userId, bool siteCheck, CancellationToken ct)
    {
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        // A passed material proposal creates an MR: project lock first, then BOQ.
        await ProjectMutationLock.AcquireAsync(db, projectId, ct);
        await procurement.LockBoqReservationsAsync(projectId, ct);
        var row = await db.ConstructionResourceRequests.Include(x => x.Lines).SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (row is null) return null;
        RecordArchiving.EnsureActive(row.ArchivedAt);
        var steps = QuoteApprovalChain.Read(row.ApprovalStepsJson);
        var expected = siteCheck ? ConstructionReviewStatus.PendingResourceSiteCheck : ConstructionReviewStatus.PendingResourceApproval;
        var withdraw = siteCheck && !request.Approved && row.CreatedByUserId == userId &&
            await permissions.HasAsync(userId, "construction.resource-request.create", ct);
        var withdrawingFinal = withdraw && row.Status == ConstructionReviewStatus.PendingResourceApproval;
        if (steps.Count != 2 || row.Status != expected && !withdrawingFinal)
            throw new ProcurementOperationException("Phiếu không còn ở bước này.", "RESOURCE_APPROVAL_WRONG_STATE");
        if (siteCheck)
        {
            var checker = row.CreatedByUserId != userId && row.LastEditedByUserId != userId &&
                await QaQcAcceptanceService.SiteManagerOfAsync(db, projectId, ct) == userId &&
                await permissions.HasAsync(userId, "construction.resource-request.site-check", ct);
            if (!withdraw && (!checker || request.Approved && (steps[0].ApproverUserId != userId ||
                    !await ResourceApprovalChain.MaySiteCheckAsync(db, permissions,
                        ResourceApprovalChain.ConstructionModule, userId, steps[0].RuleKey, ct))))
                throw new ProcurementOperationException("Phiếu cần đúng Chỉ huy trưởng đã chọn để xác nhận.",
                    "RESOURCE_APPROVAL_WRONG_SITE_CHECKER");
        }
        else if (row.Type == ConstructionResourceType.Material || steps[1].ApproverUserId != userId ||
            !await MayDecideSpendingAsync(row, ResourceApprovalChain.ConstructionModule, steps[1], ct))
            throw new ProcurementOperationException("Chỉ người được chọn mới có thể duyệt phiếu.",
                "RESOURCE_APPROVAL_WRONG_DECIDER");

        if (!request.Approved && string.IsNullOrWhiteSpace(request.Reason))
            throw new ProcurementOperationException("Nhập lý do trả phiếu.", "RESOURCE_APPROVAL_RETURN_REASON_REQUIRED");
        if (request.Approved && row.Type == ConstructionResourceType.Material)
            await ProjectMutationLock.EnsureNotCancelledAsync(db, projectId, ct);

        CrmConcurrency.Apply(db, row, request.RowVersion!);
        var now = DateTime.UtcNow;
        row.UpdatedAt = now;
        row.CmDecisionReason = request.Reason?.Trim();
        if (!request.Approved)
        {
            row.Status = ConstructionReviewStatus.ResourceReturned;
        }
        else if (siteCheck)
        {
            await ResourceValuationAsync(row, ct, reserve: true);
            var finalModule = row.Type == ConstructionResourceType.Material
                ? ResourceApprovalChain.MaterialModule : ResourceApprovalChain.ConstructionModule;
            if (!await MayDecideSpendingAsync(row, finalModule, steps[1], ct))
                throw new ProcurementOperationException("Người duyệt chi đã chọn thiếu quyền. Trả phiếu để người lập chọn lại.",
                    "RESOURCE_APPROVAL_DECIDER_INVALID");
            steps[0] = steps[0] with { DecidedAt = now };
            steps[1] = steps[1] with { StartedAt = now };
            row.ApprovalStepsJson = QuoteApprovalChain.Write(steps);
            if (row.Type == ConstructionResourceType.Material)
            {
                row.Status = ConstructionReviewStatus.MaterialRequestSubmitted;
                row.ApprovalHistoryJson = ResourceApprovalChain.Record(
                    row.ApprovalHistoryJson, userId, row.Status.ToString(), row.CmDecisionReason, now);
                await CrmConcurrency.SaveChangesAsync(db, ct);
                await CreateResourceHandoff(row, userId, ct);
            }
            else
            {
                row.Status = ConstructionReviewStatus.PendingResourceApproval;
            }
        }
        else
        {
            await ResourceValuationAsync(row, ct, reserve: true);
            steps[1] = steps[1] with { DecidedAt = now };
            row.ApprovalStepsJson = QuoteApprovalChain.Write(steps);
            row.Status = ConstructionReviewStatus.ResourceApproved;
            await CreateResourceHandoff(row, userId, ct);
        }
        if (row.Status != ConstructionReviewStatus.MaterialRequestSubmitted)
            row.ApprovalHistoryJson = ResourceApprovalChain.Record(
                row.ApprovalHistoryJson, userId, row.Status.ToString(), row.CmDecisionReason, now);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        var recipient = request.Approved && siteCheck ? steps[1].ApproverUserId : row.CreatedByUserId;
        await NotifyResourceAsync(row, userId, recipient);
        return Map(row);
    }

    private Task<bool> MayDecideSpendingAsync(
        ConstructionResourceRequest row, string module, QuoteApprovalStep step, CancellationToken ct) =>
        ResourceApprovalChain.MayDecideAsync(db, permissions, module, row.OperationalProjectId, step.ApproverUserId,
            row.RequiresBoardApproval, step.RuleKey, [row.CreatedByUserId, row.LastEditedByUserId], ct);

    private async Task NotifyResourceAsync(ConstructionResourceRequest row, int actor, int recipient)
    {
        if (notifications is null || actor == recipient) return;
        var link = row.Status == ConstructionReviewStatus.MaterialRequestSubmitted && row.HandoffEntityId.HasValue
            ? $"/admin/procurement-control/projects/{row.OperationalProjectId}/material-requests/{row.HandoffEntityId}"
            : $"/admin/construction/bch/resource-requests?projectId={row.OperationalProjectId}";
        try
        {
            await notifications.NotifyFromTemplateAsync(recipient, "construction.resource-request.changed",
                new Dictionary<string, string> { ["requestCode"] = row.Code },
                EntityTypes.ConstructionResourceRequest, row.Id, link);
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Could not notify user {UserId} for resource request {RequestId}", recipient, row.Id);
        }
    }

    private static void EnsureResourceCanSubmit(ConstructionResourceRequest row, int userId)
    {
        if (row.CreatedByUserId != userId ||
            row.Status is not (ConstructionReviewStatus.Draft or ConstructionReviewStatus.ResourceReturned or ConstructionReviewStatus.CmRejected))
            throw new ProcurementOperationException("Chỉ người lập có thể gửi phiếu nháp hoặc phiếu đã trả về.",
                "RESOURCE_APPROVAL_NOT_EDITABLE");
    }

    /// <summary>
    /// Every step of sending refuses a date already behind, before any split. Editing does not: that is where
    /// the date is corrected. A date that passes while the request waits for its check does not refuse the
    /// approval; the MR keeps it (006 FR-052).
    /// </summary>
    private async Task EnsureNeedDateAheadAsync(ConstructionResourceRequest row, CancellationToken ct)
    {
        if (row.Type == ConstructionResourceType.Material && !ProcurementService.IsNeedDateAhead(
                await NeedInstantAsync(row.NeedByDate, ct), DateTime.UtcNow, await DisplaySettings.ZoneAsync(db, ct)))
            throw ProcurementService.NeedDateBehind();
    }

    private Task<IReadOnlyList<QuoteApprovalChainStepResponse>> ResourceCandidatesAsync(
        ConstructionResourceRequest row, bool overLimit, CancellationToken ct) =>
        ResourceApprovalChain.CandidatesAsync(db, permissions, ResourceApprovalChain.ConstructionModule,
            row.OperationalProjectId, overLimit, [row.CreatedByUserId, row.LastEditedByUserId], ct,
            row.Type == ConstructionResourceType.Material ? ResourceApprovalChain.MaterialModule : null);

    private async Task<List<(ProjectBoqLine Line, decimal Quantity)>> CurrentResourceLinesAsync(
        ConstructionResourceRequest row, CancellationToken ct, bool sending = false)
    {
        var revisionId = await BoqLineage.CurrentApprovedRevisionIdAsync(db, row.OperationalProjectId, ct);
        var ids = ResourceBoqIds(row);
        var current = await db.ProjectBoqLines.AsNoTracking()
            .Where(x => ids.Contains(x.Id) && x.ProjectBoqRevisionId == revisionId).ToDictionaryAsync(x => x.Id, ct);
        var result = new List<(ProjectBoqLine Line, decimal Quantity)>();
        foreach (var requestLine in row.Lines)
        {
            if (requestLine.ProjectBoqLineId is not int id || !current.TryGetValue(id, out var line))
                throw new ProcurementOperationException("construction.resource.currentBoqRequired", "RESOURCE_APPROVAL_BOQ_REQUIRED");
            if (sending) ProcurementService.EnsureBoqUnit(line);
            if (!string.Equals(line.Unit.Trim(), requestLine.Unit.Trim(), StringComparison.OrdinalIgnoreCase) ||
                row.Type != ConstructionResourceType.Material && line.IsMaterial == true)
                throw new ProcurementOperationException("construction.resource.currentBoqRequired", "RESOURCE_APPROVAL_BOQ_REQUIRED");
            result.Add((line, requestLine.Quantity));
        }
        if (result.Count == 0)
            throw new ProcurementOperationException("construction.resource.currentBoqRequired", "RESOURCE_APPROVAL_BOQ_REQUIRED");
        return result;
    }

    private async Task<(decimal Amount, decimal? Limit, bool OverLimit, bool Unpriced)> ResourceValuationAsync(
        ConstructionResourceRequest row, CancellationToken ct, bool reserve = false)
    {
        var lines = await CurrentResourceLinesAsync(row, ct);
        var committed = await ResourceBoqCommitments.ReadAsync(db, ResourceBoqIds(row), ct, excludeResourceRequestId: row.Id);
        var unpriced = false;
        var total = 0m;
        foreach (var (line, quantity) in lines.Where(x => x.Quantity > 0))
        {
            if (line.BudgetUnitPrice <= 0 &&
                (line.ApprovedQuantity <= 0 || row.Type != ConstructionResourceType.Material && !line.PriceMissing))
                throw new ProcurementOperationException("Dòng BOQ chưa có đơn giá hoặc giới hạn khối lượng phù hợp.",
                    "RESOURCE_APPROVAL_BUDGET_REQUIRED");
            if (committed.GetValueOrDefault(line.Id) + quantity > line.ApprovedQuantity)
                throw new ProcurementOperationException("Đề xuất vượt khối lượng còn lại của dòng BOQ.",
                    "RESOURCE_APPROVAL_BOQ_EXCEEDED");
            unpriced |= line.BudgetUnitPrice <= 0;
            total += quantity * Math.Max(0, line.BudgetUnitPrice);
        }
        var amount = ResourceApprovalChain.Amount(total);
        // A sent request keeps the branch it was sent with.
        if (reserve) return (amount, row.ApprovalLimit, row.RequiresBoardApproval, unpriced);
        var limit = await SiteSettingsService.GetProcurementApprovalLimitAsync(db, ct);
        return (amount, limit, ApprovalDecisionRules.RequiresBoardApproval(amount, limit), unpriced);
    }

    public async Task<ConstructionResourceRequestResponse?> SubmitResourceAsync(int projectId, int id, string rowVersion, int userId, CancellationToken ct, bool supervisor = false)
    {
        var item = await db.ConstructionResourceRequests.Include(x => x.Lines).SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (item is null) return null;
        RecordArchiving.EnsureActive(item.ArchivedAt);
        if (item.Status == ConstructionReviewStatus.PendingCmReview) return Map(item);
        EnsureDraftOwner(item.Status, item.CreatedByUserId, userId, supervisor);
        if (item.Type == ConstructionResourceType.Material)
        {
            List<BoqExcessRow> excess;
            try { excess = await ResourceExcessRowsAsync(item, ct); }
            catch (ProcurementOperationException ex) { throw new ConstructionOperationException(ex.Message, ex.Code); }
            if (excess.Count != 0)
                throw new ConstructionOperationException(
                    $"Số lượng yêu cầu vượt hạn mức BOQ còn lại ({excess[0].Sent:#,##0.######}).");
        }
        CrmConcurrency.Apply(db, item, rowVersion); item.Status = ConstructionReviewStatus.PendingCmReview; item.SubmittedAt = DateTime.UtcNow; item.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await NotifyBoqLimitAsync(item);
        return Map(item);
    }

    private Task NotifyBoqLimitAsync(ConstructionResourceRequest item, IReadOnlySet<int>? toldRed = null) =>
        notifications is null || ResourceBoqIds(item).Count == 0
            ? Task.CompletedTask
            : BoqLimitNotices.SendAsync(db, permissions, notifications, logger, item.OperationalProjectId, ResourceBoqIds(item), toldRed);

    public async Task<ConstructionResourceRequestResponse?> DecideResourceAsync(int projectId, int id, CmDecisionRequest request, int userId, CancellationToken ct)
    {
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        // Creates an MR: take the project lock before any row, in the same order as a VO approval.
        await ProjectMutationLock.AcquireAsync(db, projectId, ct);
        await procurement.LockBoqReservationsAsync(projectId, ct);
        var item = await db.ConstructionResourceRequests.Include(x => x.Lines).SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (item is null) return null;
        RecordArchiving.EnsureActive(item.ArchivedAt);
        EnsureDecision(item.Status, item.CreatedByUserId, item.LastEditedByUserId, userId, request.Reason);
        if (request.Approved && item.Type == ConstructionResourceType.Material)
            await ProjectMutationLock.EnsureNotCancelledAsync(db, projectId, ct);
        CrmConcurrency.Apply(db, item, request.RowVersion);
        item.Status = request.Approved ? ConstructionReviewStatus.CmApproved : ConstructionReviewStatus.CmRejected;
        item.CmReviewedAt = DateTime.UtcNow; item.CmReviewedByUserId = userId; item.CmDecisionReason = request.Reason.Trim(); item.UpdatedAt = DateTime.UtcNow;
        if (request.Approved) await CreateResourceHandoff(item, userId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return Map(item);
    }

    public async Task<List<QaQcTemplateResponse>> ListTemplatesAsync(CancellationToken ct) => (await db.QaQcTemplates.AsNoTracking().OrderBy(x => x.Code).ThenByDescending(x => x.Version).ToListAsync(ct)).Select(Map).ToList();
    public async Task<QaQcTemplateResponse> CreateTemplateAsync(CreateQaQcTemplateRequest request, int userId, CancellationToken ct)
    {
        await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        EnsureText(request.Code, "Mã mẫu"); EnsureText(request.NameVi, "Tên mẫu tiếng Việt");
        ValidateQaQcTemplateSchema(request.SchemaJson, requireAcceptanceCriteria: true);
        var code = request.Code.Trim().ToUpperInvariant();
        var version = (await db.QaQcTemplates.Where(x => x.Code == code).MaxAsync(x => (int?)x.Version, ct) ?? 0) + 1;
        // The source language is Vietnamese. Other languages are managed in
        // Content translations, so a new template starts with the source name
        // in every language field instead of an empty required value.
        var nameVi = request.NameVi.Trim();
        var item = new QaQcTemplate { Code = code, Version = version, NameVi = nameVi, Name = NameOrSource(request.Name, nameVi), NameZh = NameOrSource(request.NameZh, nameVi), NameJa = NameOrSource(request.NameJa, nameVi), SchemaJson = request.SchemaJson, CreatedByUserId = userId };
        db.QaQcTemplates.Add(item); await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return Map(item);
    }
    public async Task<QaQcTemplateResponse?> PublishTemplateAsync(int id, string rowVersion, CancellationToken ct)
    {
        var item = await db.QaQcTemplates.SingleOrDefaultAsync(x => x.Id == id, ct); if (item is null) return null;
        CrmConcurrency.Apply(db, item, rowVersion); item.IsPublished = true; item.PublishedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct); return Map(item);
    }

    // A published version is pinned by dossiers and kept as history; only a draft that nothing uses can go.
    public async Task<DeletionImpactResponse?> GetTemplateDeletionImpactAsync(int id, CancellationToken ct)
    {
        var item = await db.QaQcTemplates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return item is null ? null : BuildDeletionImpact(nameof(QaQcTemplate), item.Id, $"{item.Code}-V{item.Version}",
            item.IsPublished ? QaQcTemplateState.Published : QaQcTemplateState.Draft, item.RowVersion, item.IsPublished);
    }
    public async Task<bool> DeleteTemplateAsync(int id, ConfirmDeletionRequest request, CancellationToken ct)
    {
        var impact = await GetTemplateDeletionImpactAsync(id, ct);
        if (impact is null) return false;
        ValidateDeletion(impact, request);
        var item = await db.QaQcTemplates.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return false;
        if (item.IsPublished) throw new ConstructionOperationException("Chỉ xoá được mẫu QA/QC ở trạng thái Nháp.");
        CrmConcurrency.Apply(db, item, request.RowVersion!);
        db.QaQcTemplates.Remove(item);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return true;
    }
    public async Task<List<QaQcDossierResponse>> ListDossiersAsync(int projectId, CancellationToken ct, ConstructionProjectPage? page = null)
    {
        var archived = page?.Archived == true;
        var query = Dossiers().AsNoTracking().Where(x => x.OperationalProjectId == projectId &&
            (page != null && page.Id != null || (x.ArchivedAt != null) == archived));
        if (page?.Id is int id) query = query.Where(x => x.Id == id);
        var ordered = query.OrderByDescending(x => x.Id);
        var items = page is null ? await ordered.ToListAsync(ct) : await page.ReadAsync(ordered, ct);
        return items.Select(x => Map(x)!).ToList();
    }
    public async Task<QaQcDossierResponse?> GetDossierAsync(int projectId, int id, CancellationToken ct) => Map(await Dossiers().AsNoTracking().SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct));
    public async Task<QaQcDossierResponse> CreateDossierAsync(int projectId, CreateQaQcDossierRequest request, int userId, CancellationToken ct)
    {
        await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        request.WbsCode = await ResolveWbsCodeAsync(projectId, request.ProjectScheduleNodeId, null, null, false, ct);
        var template = await ValidateDossier(projectId, request, pinnedTemplateId: null, ct);
        await PinEvidenceAsync(projectId, request.Evidence.Count > 0
            ? request.Evidence.Select(x => x.ProjectDocumentId).ToList() : request.EvidenceDocumentIds, userId, ct);
        var code = await SequentialCodes.NextAsync(db.QaQcDossiers.Select(x => x.Code), $"QA-{projectId:D4}-", 4, ct);
        var item = new QaQcDossier { OperationalProjectId = projectId, Code = code, CreatedByUserId = userId, LastEditedByUserId = userId };
        Apply(item, request, template); db.QaQcDossiers.Add(item); await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return Map(item)!;
    }
    public async Task<QaQcDossierResponse?> UpdateDossierAsync(int projectId, int id, CreateQaQcDossierRequest request, string rowVersion, int userId, CancellationToken ct, bool supervisor = false)
    {
        await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var item = await Dossiers().SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct); if (item is null) return null;
        RecordArchiving.EnsureActive(item.ArchivedAt);
        EnsureDraftOwner(item.Status, item.CreatedByUserId, userId, supervisor);
        request.WbsCode = await ResolveWbsCodeAsync(projectId, request.ProjectScheduleNodeId,
            item.ProjectScheduleNodeId, item.WbsCode, true, ct);
        var template = await ValidateDossier(projectId, request, item.QaQcTemplateId, ct);
        await PinEvidenceAsync(projectId, request.Evidence.Count > 0
            ? request.Evidence.Select(x => x.ProjectDocumentId).ToList() : request.EvidenceDocumentIds, userId, ct,
            item.Evidence.Select(x => x.ProjectDocumentId).ToList());
        CrmConcurrency.Apply(db, item, rowVersion); Apply(item, request, template); item.LastEditedByUserId = userId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return Map(item);
    }

    public async Task<List<ConstructionQsBatchResponse>> ListQsAsync(int projectId, CancellationToken ct, ConstructionProjectPage? page = null, int? viewer = null)
    {
        var archived = page?.Archived == true;
        var query = Qs().AsNoTracking().Where(x => x.OperationalProjectId == projectId &&
            (page != null && page.Id != null || (x.ArchivedAt != null) == archived));
        if (page?.Id is int id) query = query.Where(x => x.Id == id);
        if (page?.ContractId is int contractId) query = query.Where(x => x.ContractId == contractId);
        if (page?.PredecessorDirection is ConstructionQsDirection direction)
            query = query.Where(x => x.ArchivedAt == null && x.Direction == direction && x.Status == ConstructionReviewStatus.CmApproved &&
                x.RecordState == ConstructionQsRecordState.Active);
        if (page?.Search?.Trim() is { Length: > 0 } term)
            query = query.Where(x => x.Code.Contains(term));
        var ordered = query.OrderByDescending(x => x.Id);
        var items = page is null ? await ordered.ToListAsync(ct) : await page.ReadAsync(ordered, ct);
        return await MapQsAsync(projectId, items, ct, viewer);
    }
    public async Task<ConstructionQsReferenceDataResponse> GetQsReferencesAsync(int projectId, CancellationToken ct)
    {
        var contracts = await db.Contracts.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId &&
                x.Status != ContractStatus.Draft && x.Status != ContractStatus.Cancelled)
            .OrderBy(x => x.ContractNumber)
            .Select(x => new ConstructionQsContractReferenceResponse(
                x.Id, x.ContractNumber, x.Direction, x.Status,
                db.ContractPaymentMilestones.Where(m => m.ContractId == x.Id).OrderBy(m => m.Order)
                    .Select(m => new ConstructionQsMilestoneReferenceResponse(
                        m.Id, m.Order, m.Name, CashRules.Share(x.Value, m.PercentValue, x.Currency), m.Status)).ToList(),
                db.ContractAppendices.Where(a => a.ContractId == x.Id && a.Status == ContractAppendixStatus.Approved)
                    .OrderBy(a => a.VoNumber)
                    .Select(a => new ConstructionQsAppendixReferenceResponse(a.Id, a.VoNumber, a.Title)).ToList(),
                x.Currency))
            .ToListAsync(ct);
        var revisions = await db.ProjectBoqRevisions.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == ProjectBoqRevisionStatus.Approved)
            .OrderByDescending(x => x.RevisionNumber)
            .Select(x => new ConstructionQsBoqReferenceResponse(x.Id, x.RevisionNumber, x.Currency))
            .ToListAsync(ct);
        return new ConstructionQsReferenceDataResponse(contracts, revisions);
    }
    public async Task<ConstructionQsBatchResponse?> GetQsAsync(int projectId, int id, CancellationToken ct, int? viewer = null)
    {
        var item = await Qs().AsNoTracking().SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        return item is null ? null : await MapQsAsync(item, ct, viewer);
    }
    public async Task<ConstructionQsBatchResponse> CreateQsAsync(int projectId, CreateConstructionQsBatchRequest request, int userId, CancellationToken ct)
    {
        await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        request.WbsCode = await ResolveWbsCodeAsync(projectId, request.ProjectScheduleNodeId, null, null, false, ct);
        await ValidateQs(projectId, request, ct);
        await PinEvidenceAsync(projectId, request.EvidenceDocumentIds, userId, ct);
        var code = await SequentialCodes.NextAsync(db.ConstructionQsBatches.Select(x => x.Code), $"QS-{projectId:D4}-", 4, ct);
        var item = new ConstructionQsBatch { OperationalProjectId = projectId, Code = code, CreatedByUserId = userId, LastEditedByUserId = userId }; Apply(item, request);
        await SplitQsAsync(item, ct);
        RecordQsStep(item, userId, "QsCreated", item.Description, item.CreatedAt);
        db.ConstructionQsBatches.Add(item); await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return await MapQsAsync(item, ct, userId);
    }
    public async Task<ConstructionQsBatchResponse?> UpdateQsAsync(int projectId, int id, CreateConstructionQsBatchRequest request, string rowVersion, int userId, CancellationToken ct)
    {
        await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var item = await Qs().SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct); if (item is null) return null;
        RecordArchiving.EnsureActive(item.ArchivedAt);
        // A batch that must be sent again may no longer fit the BOQ, so its creator can correct it first.
        // Only the creator edits: an approver who changed the figures could then approve their own change.
        if ((!IsEditableQs(item.Status) && !NeedsQsResubmission(item)) || item.CreatedByUserId != userId)
            throw QsError("QS_EDIT_NOT_ALLOWED");
        request.WbsCode = await ResolveWbsCodeAsync(projectId, request.ProjectScheduleNodeId,
            item.ProjectScheduleNodeId, item.WbsCode, true, ct);
        await ValidateQs(projectId, request, ct);
        await PinEvidenceAsync(projectId, request.EvidenceDocumentIds, userId, ct,
            item.Evidence.Select(x => x.ProjectDocumentId).ToList());
        CrmConcurrency.Apply(db, item, rowVersion); Apply(item, request); item.LastEditedByUserId = userId;
        await SplitQsAsync(item, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return await MapQsAsync(item, ct, userId);
    }
    /// <summary>The BOQ limit of this batch, or null when the rule does not apply or no contract BOQ exists.</summary>
    private async Task<Dictionary<string, QsItemAllowance>?> QsAllowanceAsync(ConstructionQsBatch item, CancellationToken ct)
    {
        var contractType = await db.Contracts.AsNoTracking().Where(x => x.Id == item.ContractId)
            .Select(x => x.Type).SingleAsync(ct);
        if (!QsBoqAllowance.AppliesTo(item.Direction, item.AdjustmentKind, contractType)) return null;
        int[] excluded = [item.Id, item.SupersedesBatchId ?? 0];
        return await QsBoqAllowance.LoadAsync(db, item.OperationalProjectId, item.ContractId, excluded, ct);
    }

    public async Task EnsureQsRestorableAsync(ConstructionQsBatch item, CancellationToken ct)
    {
        if (!RecordArchiving.ReservesQsBoq(item.Status)) return;
        await db.Entry(item).Collection(x => x.Lines).LoadAsync(ct);
        try { await EnsureQsFitsAsync(item, ct); }
        catch (ConstructionOperationException ex)
        {
            throw new RecordArchiveException(ex.Message, ex.Code ?? "RECORD_RESTORE_BOQ_EXCEEDED",
                StatusCodes.Status409Conflict, ex.Values);
        }
    }

    private async Task SplitQsAsync(ConstructionQsBatch item, CancellationToken ct)
    {
        if (await QsAllowanceAsync(item, ct) is { } allowance) QsBoqAllowance.Split(item.Lines, allowance);
        item.CertifiedAmount = QsTotal(item.Lines.Select(x => (x.Quantity, x.UnitPrice)));
    }

    private async Task EnsureQsFitsAsync(ConstructionQsBatch item, CancellationToken ct)
    {
        if (await QsAllowanceAsync(item, ct) is { } allowance) QsBoqAllowance.EnsureFits(item.Lines, allowance);
    }

    /// <summary>One rounding rule for the measured total, the billed total and a reversal.</summary>
    private static decimal QsTotal(IEnumerable<(decimal Quantity, decimal UnitPrice)> lines) =>
        Math.Round(lines.Sum(x => x.Quantity * x.UnitPrice), 2, MidpointRounding.AwayFromZero);

    /// <summary>The need date is a calendar day; a material request holds the instant it starts.</summary>
    private async Task<DateTime> NeedInstantAsync(DateTime needBy, CancellationToken ct) =>
        DisplaySettings.UtcStartOf(DateOnly.FromDateTime(needBy), await DisplaySettings.ZoneAsync(db, ct));

    private async Task CreateResourceHandoff(ConstructionResourceRequest item, int cmUserId, CancellationToken ct)
    {
        if (item.HandoffStatus != ConstructionHandoffStatus.NotReady) return;
        if (item.Type != ConstructionResourceType.Material) { item.HandoffEntityType = "ConstructionResourceRequest"; item.HandoffEntityId = item.Id; item.HandoffStatus = ConstructionHandoffStatus.ReadyForProcurementAndFinance; return; }
        if (item.Lines.Count == 0 || item.Lines.Any(x => x.ProjectBoqLineId is null) || item.ResponsibleSiteUserId is null || item.AssignedProcurementUserId is null)
            throw new ConstructionOperationException("Yêu cầu vật tư phải có dòng BOQ, người phụ trách tại công trường và người mua hàng được phân công trước khi CM duyệt.");
        var created = await procurement.CreateHandoffMaterialRequestAsync(item.OperationalProjectId, new MaterialRequestUpsertRequest
        {
            ResponsibleSiteUserId = item.ResponsibleSiteUserId.Value,
            AssignedProcurementUserId = item.AssignedProcurementUserId.Value,
            RequiredAt = await NeedInstantAsync(item.NeedByDate, ct),
            Note = $"{item.Code}: {item.Reason}",
            Lines = item.Lines.OrderBy(x => x.SortOrder).ThenBy(x => x.Id).Select(x => new MaterialRequestLineRequest
            {
                ProjectBoqLineId = x.ProjectBoqLineId!.Value, RequestedQuantity = x.Quantity,
            }).ToList(),
        }, item.CreatedByUserId, ct);
        if (item.Status == ConstructionReviewStatus.MaterialRequestSubmitted)
            await procurement.TransferCheckedConstructionMaterialRequestAsync(item, created.Id, ct);
        else
            await procurement.SubmitLegacyConstructionMaterialRequestAsync(item.OperationalProjectId, created.Id,
                new ProcurementTransitionRequest { RowVersion = created.RowVersion, Reason = $"CM approval by user #{cmUserId}." },
                item.CreatedByUserId, ct);
        item.HandoffEntityType = "MaterialRequest"; item.HandoffEntityId = created.Id; item.HandoffStatus = ConstructionHandoffStatus.MaterialRequestCreated;
    }

    private async Task<string> ResolveWbsCodeAsync(
        int projectId,
        Guid? nodeId,
        Guid? existingNodeId,
        string? existingWbsCode,
        bool allowUnlinkedLegacyRecord,
        CancellationToken ct)
    {
        if (!nodeId.HasValue)
        {
            if (allowUnlinkedLegacyRecord && !existingNodeId.HasValue &&
                !string.IsNullOrWhiteSpace(existingWbsCode))
                return existingWbsCode.Trim();

            throw new ConstructionOperationException(
                "Hãy chọn một hạng mục từ tiến độ tổng thể đã phát hành của dự án.");
        }

        var latestPublishedRevisionId = await db.ProjectScheduleRevisions.AsNoTracking()
            .Where(revision => revision.OperationalProjectId == projectId &&
                revision.Status == ProjectScheduleRevisionStatus.Published)
            .OrderByDescending(revision => revision.Version)
            .Select(revision => (int?)revision.Id)
            .FirstOrDefaultAsync(ct);

        var selected = latestPublishedRevisionId.HasValue
            ? await db.ProjectScheduleItems.AsNoTracking()
                .Where(item => item.RevisionId == latestPublishedRevisionId.Value &&
                    item.NodeId == nodeId.Value)
                .Select(item => new { item.NodeId, item.WbsCode })
                .FirstOrDefaultAsync(ct)
            : null;

        if (selected is null)
            throw new ConstructionOperationException(
                "Hạng mục WBS không thuộc tiến độ tổng thể đang có hiệu lực của dự án. Hãy tải lại danh sách và chọn lại.");

        return selected.WbsCode.Trim();
    }

    private async Task ValidateResource(int projectId, UpsertConstructionResourceRequest request, CancellationToken ct)
    {
        if (!Enum.IsDefined(request.Type)) throw new ConstructionOperationException("Loại nguồn lực phải là vật tư, thiết bị hoặc nhân công.");
        EnsureText(request.WbsCode, "Mã WBS"); EnsureText(request.Reason, "Lý do");
        if (request.NeedByDate!.Value.Date < DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct))) throw new ConstructionOperationException("Ngày cần không được ở trong quá khứ.");
        if (request.Type == ConstructionResourceType.Material &&
            (request.ResponsibleSiteUserId is null || request.AssignedProcurementUserId is null))
            throw new ConstructionOperationException("Yêu cầu vật tư phải có người phụ trách tại công trường và người mua hàng được phân công.");
        if (request.Lines is not { Count: >= 1 and <= 50 } ||
            (request.Type != ConstructionResourceType.Material && request.Lines.Count != 1) ||
            request.Lines.Any(x => x is null || x.Quantity is < 0.000001m or > 999999999999.999999m ||
                decimal.Round(x.Quantity, 6) != x.Quantity || string.IsNullOrWhiteSpace(x.Unit) ||
                x.Unit.Length > 50 || x.Location?.Length > 300 || x.Note?.Length > 2000 || x.SortOrder < 0))
            throw new ConstructionOperationException("construction.resource.invalidLines");
        var ids = request.Lines.Select(x => x.ProjectBoqLineId).OfType<int>().ToList();
        if (ids.Count != ids.Distinct().Count())
            throw new ConstructionOperationException("construction.resource.duplicateBoq");
        var boq = await db.ProjectBoqLines.AsNoTracking()
            .Where(x => ids.Contains(x.Id) && x.ProjectBoqRevision.OperationalProjectId == projectId &&
                x.ProjectBoqRevision.Status == ProjectBoqRevisionStatus.Approved).ToDictionaryAsync(x => x.Id, ct);
        foreach (var line in request.Lines.Where(x => x.ProjectBoqLineId.HasValue))
        {
            if (!boq.TryGetValue(line.ProjectBoqLineId!.Value, out var source) ||
                request.Type != ConstructionResourceType.Material && source.IsMaterial == true)
                throw new ConstructionOperationException("construction.resource.currentBoqRequired");
            if (!string.Equals(line.Unit.Trim(), source.Unit.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new ConstructionOperationException("construction.resource.boqUnitMismatch");
            if (request.Type == ConstructionResourceType.Material && !BoqLimitRules.IsSelectable(source.ApprovedQuantity))
                throw new ConstructionOperationException(
                    $"Mã '{source.ItemCode}' có khối lượng bằng hoặc nhỏ hơn 0 nên không chọn được.",
                    BoqLimitRules.NotSelectableCode, new Dictionary<string, object> { ["itemCode"] = source.ItemCode });
        }
        if (request.ResponsibleSiteUserId is int siteUserId &&
            !await IsActiveProjectUserAsync(projectId, siteUserId, ct))
            throw new ConstructionOperationException("Người phụ trách tại công trường phải là thành viên đang hoạt động của dự án.");
        if (request.AssignedProcurementUserId is int procurementUserId)
        {
            if (!await IsActiveProjectUserAsync(projectId, procurementUserId, ct))
                throw new ConstructionOperationException("Người mua hàng được phân công phải là thành viên đang hoạt động của dự án.");
            if (!await permissions.HasAsync(procurementUserId, ProcurementService.BuyerPermission, ct))
                throw new ConstructionOperationException("Người mua hàng được phân công phải là người được cấp quyền mua hàng ở Phân quyền.");
        }
    }

    private Task<bool> IsActiveProjectUserAsync(int projectId, int userId, CancellationToken ct) =>
        db.Users.AsNoTracking().AnyAsync(user => user.Id == userId && user.IsActive &&
            (db.OperationalProjects.Any(project => project.Id == projectId && project.ProjectManagerUserId == userId) ||
             db.OperationalProjectMembers.Any(member => member.OperationalProjectId == projectId &&
                 member.UserId == userId && member.EndedAt == null)), ct);

    private async Task PinEvidenceAsync(int projectId, IReadOnlyCollection<long> documentIds, int actor, CancellationToken ct,
        IEnumerable<long>? alreadyAttached = null)
    {
        var documents = await db.ProjectDocuments.Where(item => documentIds.Contains(item.Id) &&
            item.OperationalProjectId == projectId && item.DeletedAt == null &&
            item.DesiredOperation != ProjectDocumentDesiredOperation.Delete &&
            item.SyncStatus != ProjectDocumentSyncStatus.Deleted).ToListAsync(ct);
        if (documents.Count != documentIds.Count)
            throw new ConstructionOperationException("Mọi tài liệu minh chứng phải còn hiệu lực trong dự án này.");
        // A file already attached stays: saving a record again must not fail on a folder closed to the person saving.
        if (!await projectDocuments.CanReadAllAsync(permissions, projectId, actor,
                documentIds.Except(alreadyAttached ?? []).ToList(), ct))
            throw new ConstructionOperationException(ProjectDocumentReadability.Message, ProjectDocumentReadability.Code);
        foreach (var document in documents)
        {
            // Fence deletes that passed their reference check before this link
            // was committed, including source-managed file removal.
            document.UpdatedAt = DateTime.UtcNow;
            document.UpdatedByUserId = actor;
            db.Entry(document).Property(item => item.UpdatedAt).IsModified = true;
        }
    }

    private async Task<QaQcTemplate> ValidateDossier(
        int projectId, CreateQaQcDossierRequest request, int? pinnedTemplateId, CancellationToken ct)
    {
        EnsureText(request.WbsCode, "Mã WBS"); EnsureText(request.Title, "Tên hồ sơ");
        var template = await db.QaQcTemplates.SingleOrDefaultAsync(x => x.Id == request.TemplateId && x.IsPublished, ct) ?? throw new ConstructionOperationException("Cần có mẫu QA/QC đã phát hành.");
        if (template.Id != pinnedTemplateId) await EnsureLatestVersionAsync(template, ct);
        ValidateQaQcChecklistResults(template.SchemaJson, request.ChecklistResultsJson);
        if (request.IfcReleaseId is null) throw new ConstructionOperationException("Mỗi hồ sơ QA/QC phải tham chiếu một gói IFC đã phát hành.");
        if (!await db.IfcReleases.AnyAsync(x => x.Id == request.IfcReleaseId && x.Status == IfcReleaseStatus.Released && x.DesignProject.OperationalProjectId == projectId, ct)) throw new ConstructionOperationException("Hồ sơ QA/QC chỉ được tham chiếu gói IFC đã phát hành của cùng dự án.");
        if (request.Evidence is null || request.EvidenceDocumentIds is null || request.Evidence.Any(x => x is null))
            throw new ConstructionOperationException("Danh sách và hạng mục minh chứng QA/QC không được để trống.");
        if (request.Evidence.Count > 0 && request.EvidenceDocumentIds.Count > 0)
            throw new ConstructionOperationException("Chỉ chọn một trong hai: minh chứng QA/QC có kiểu hoặc mã tài liệu minh chứng cũ.");
        if (request.Evidence.Any(x => x.ProjectDocumentId <= 0 || !Enum.IsDefined(x.EvidenceType)))
            throw new ConstructionOperationException("Mỗi hạng mục minh chứng QA/QC cần mã tài liệu dương và kiểu minh chứng hợp lệ.");
        var evidenceIds = request.Evidence.Count > 0
            ? request.Evidence.Select(x => x.ProjectDocumentId).ToList()
            : request.EvidenceDocumentIds;
        if (evidenceIds.Count != evidenceIds.Distinct().Count() ||
            await db.ProjectDocuments.CountAsync(x => evidenceIds.Contains(x.Id) &&
                x.OperationalProjectId == projectId && x.DeletedAt == null, ct) != evidenceIds.Count)
            throw new ConstructionOperationException("Mọi tài liệu minh chứng phải là tài liệu đã đưa vào dự án, còn hiệu lực và chỉ xuất hiện một lần.");
        return template;
    }

    /// <summary>A newer published version replaces the older ones for new dossiers (#756).</summary>
    private async Task EnsureLatestVersionAsync(QaQcTemplate template, CancellationToken ct)
    {
        var latest = await db.QaQcTemplates.Where(x => x.Code == template.Code && x.IsPublished)
            .MaxAsync(x => x.Version, ct);
        if (latest > template.Version)
            throw new ConstructionOperationException(
                $"Mẫu {template.Code} phiên bản {template.Version} đã hết hiệu lực. Chọn phiên bản {latest}.");
    }

    private async Task ValidateQs(int projectId, CreateConstructionQsBatchRequest request, CancellationToken ct)
    {
        if (!Enum.IsDefined(request.Direction)) throw new ConstructionOperationException("Chiều QS phải là Upstream hoặc Downstream.");
        EnsureText(request.WbsCode, "Mã WBS"); EnsureText(request.Description, "Mô tả QS");
        if (request.Lines.Any(x => string.IsNullOrWhiteSpace(x.ItemCode) || string.IsNullOrWhiteSpace(x.Description) || string.IsNullOrWhiteSpace(x.Unit))) throw new ConstructionOperationException("Mỗi dòng QS phải có mã hạng mục, mô tả và đơn vị tính.");
        if (request.PeriodFrom > request.PeriodTo) throw new ConstructionOperationException("Ngày bắt đầu kỳ QS không được sau ngày kết thúc.");
        var contract = await db.Contracts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.ContractId && x.OperationalProjectId == projectId, ct) ?? throw new ConstructionOperationException("Hợp đồng phải thuộc dự án.");
        if (contract.Status is ContractStatus.Draft or ContractStatus.Cancelled)
            throw new ConstructionOperationException("Lô QS phải gắn với hợp đồng đã ký hoặc đang hiệu lực.");
        if ((request.Direction == ConstructionQsDirection.Upstream) != (contract.Direction == ContractDirection.Upstream)) throw new ConstructionOperationException("Chiều QS phải khớp với chiều của hợp đồng được liên kết.");
        if (request.ContractPaymentMilestoneId is not null && !await db.ContractPaymentMilestones.AnyAsync(x => x.Id == request.ContractPaymentMilestoneId && x.ContractId == request.ContractId, ct)) throw new ConstructionOperationException("Mốc thanh toán phải thuộc hợp đồng được liên kết.");
        if (request.ContractAppendixId is not null && !await db.ContractAppendices.AnyAsync(x =>
                x.Id == request.ContractAppendixId && x.ContractId == request.ContractId &&
                x.Status == ContractAppendixStatus.Approved, ct))
            throw new ConstructionOperationException("VO/phụ lục phải được duyệt và thuộc hợp đồng được liên kết.");
        if (request.ProjectBoqRevisionId is not null && !await db.ProjectBoqRevisions.AnyAsync(x => x.Id == request.ProjectBoqRevisionId && x.OperationalProjectId == projectId && x.Status == ProjectBoqRevisionStatus.Approved, ct)) throw new ConstructionOperationException("Phiên bản BOQ phải được duyệt và thuộc dự án.");
        if (request.Direction == ConstructionQsDirection.Upstream && request.ContractPaymentMilestoneId is null) throw new ConstructionOperationException("QS Đầu vào cần có mốc thanh toán phải thu.");
        if (request.SupersedesBatchId is not null && request.ReversesBatchId is not null) throw new ConstructionOperationException("Điều chỉnh QS chỉ được thay thế hoặc đảo một lô trước đó, không được làm cả hai.");
        var correctionId = request.SupersedesBatchId ?? request.ReversesBatchId;
        ConstructionQsBatch? predecessor = null;
        if (correctionId is not null)
        {
            predecessor = await db.ConstructionQsBatches.Include(x => x.Lines).SingleOrDefaultAsync(x =>
                x.ArchivedAt == null && x.Id == correctionId && x.OperationalProjectId == projectId && x.Direction == request.Direction &&
                x.Status == ConstructionReviewStatus.CmApproved && x.RecordState == ConstructionQsRecordState.Active, ct);
            if (predecessor is null) throw new ConstructionOperationException("Điều chỉnh QS phải tham chiếu một lô đã duyệt còn hiệu lực trong cùng dự án và cùng chiều.");
            var sameWbs = predecessor.ProjectScheduleNodeId.HasValue
                ? predecessor.ProjectScheduleNodeId == request.ProjectScheduleNodeId
                : string.Equals(predecessor.WbsCode.Trim(), request.WbsCode.Trim(), StringComparison.OrdinalIgnoreCase);
            if (predecessor.ContractId != request.ContractId || !sameWbs)
                throw new ConstructionOperationException("Điều chỉnh hoặc đảo QS phải giữ nguyên hợp đồng và WBS của lô trước.");
            if (await db.ConstructionQsBatches.AnyAsync(x =>
                    (x.SupersedesBatchId == correctionId || x.ReversesBatchId == correctionId) && x.IsActiveLineage, ct))
                throw new ConstructionOperationException("Lô QS được tham chiếu đã có lô kế nhiệm đang hiệu lực.");
        }
        if (request.EvidenceDocumentIds.Count != request.EvidenceDocumentIds.Distinct().Count() || await db.ProjectDocuments.CountAsync(x => request.EvidenceDocumentIds.Contains(x.Id) && x.OperationalProjectId == projectId && x.DeletedAt == null, ct) != request.EvidenceDocumentIds.Count) throw new ConstructionOperationException("Mọi tài liệu minh chứng QS phải còn hiệu lực và thuộc dự án.");
        if (QsTotal(request.Lines.Select(x => (x.Quantity, x.UnitPrice))) != Math.Round(request.CertifiedAmount, 2, MidpointRounding.AwayFromZero))
            throw new ConstructionOperationException("Giá trị xác nhận phải bằng tổng giá trị các dòng khối lượng QS.");
        if (request.ReversesBatchId is not null && predecessor is not null)
        {
            var requestedLines = request.Lines.OrderBy(x => x.ItemCode).ToList();
            // A line that is fully waiting for a VO billed nothing, so there is nothing to reverse.
            var predecessorLines = predecessor.Lines.Where(x => x.Quantity > 0).OrderBy(x => x.ItemCode).ToList();
            if (request.CertifiedAmount != predecessor.CertifiedAmount || requestedLines.Count != predecessorLines.Count ||
                requestedLines.Where((line, index) => line.ItemCode.Trim() != predecessorLines[index].ItemCode ||
                    line.Quantity != predecessorLines[index].Quantity || line.UnitPrice != predecessorLines[index].UnitPrice).Any())
                throw new ConstructionOperationException("Đảo QS phải phản chiếu chính xác giá trị và các dòng khối lượng của lô trước.");
        }
    }

    private sealed record PermitCheck(List<PermitChecklistItem> Items, List<ConstructionBlockingPermitResponse> Blocking);

    private async Task<(List<string> Missing, PermitCheck Permits)> MissingReadinessAsync(
        int projectId, ConstructionPreparation item, CancellationToken ct)
    {
        var missing = new List<string>();
        var crmId = await db.ProjectScheduleRevisions.Where(x => x.OperationalProjectId == projectId && x.Status == ProjectScheduleRevisionStatus.Published).OrderByDescending(x => x.Version).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
        var cmBaseline = await db.CmScheduleBaselines.AsNoTracking().Where(x => x.OperationalProjectId == projectId && x.Status == "Published").OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        var tasks = await db.ConstructionTasks.AsNoTracking().Include(x => x.Predecessors).Where(x => x.ArchivedAt == null && x.OperationalProjectId == projectId && x.Status != ConstructionTaskStatus.Cancelled).ToListAsync(ct);
        if (cmBaseline is null || crmId != cmBaseline.CrmRevisionId || !CmScheduleScope.Matches(JsonSerializer.Deserialize<List<CmScheduleLine>>(cmBaseline.ItemsJson)!, tasks)) missing.Add("published CM schedule baseline");
        var evidenceIds = PreparationDocumentIds(item).Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList();
        var activeEvidenceIds = await ActiveConstructionDocumentIdsAsync(projectId, evidenceIds, ct);
        if (!HasEvidence(item.WbsBaselineDocumentId, activeEvidenceIds)) missing.Add("published WBS baseline evidence");
        if (!HasEvidence(item.ScheduleBaselineDocumentId, activeEvidenceIds)) missing.Add("published schedule baseline evidence");
        if (!HasEvidence(item.SCurveBaselineDocumentId, activeEvidenceIds)) missing.Add("published S-curve baseline evidence");
        if (!HasEvidence(item.BchOrganizationDocumentId, activeEvidenceIds)) missing.Add("approved BCH organization evidence");
        if (!HasEvidence(item.ResourcePlanDocumentId, activeEvidenceIds)) missing.Add("approved resource plan evidence");
        if (!HasEvidence(item.BudgetBaselineDocumentId, activeEvidenceIds)) missing.Add("locked budget baseline");
        if (!await db.Contracts.AnyAsync(x => x.OperationalProjectId == projectId && x.Direction == ContractDirection.Upstream && (x.Type == ContractType.Construction || x.Type == ContractType.DesignAndBuild || x.Type == ContractType.PermitAndConstruction || x.Type == ContractType.DesignPermitAndConstruction) && x.Status != ContractStatus.Draft && x.Status != ContractStatus.Cancelled && x.SignedDate != null, ct)) missing.Add("signed upstream construction contract");
        if (!await db.IfcReleases.AnyAsync(x => x.DesignProject.OperationalProjectId == projectId && x.Status == IfcReleaseStatus.Released, ct)) missing.Add("released IFC");
        var permits = await CheckPermitsAsync(projectId, ct);
        if (permits.Items.Count == 0 || permits.Blocking.Count > 0) missing.Add(PermitCondition);
        if (!HasEvidence(item.QualityPlanDocumentId, activeEvidenceIds)) missing.Add("quality plan evidence");
        if (!HasEvidence(item.SiteHandoverDocumentId, activeEvidenceIds)) missing.Add("site handover evidence");
        if (item.MethodStatementRequired && !HasEvidence(item.MethodStatementDocumentId, activeEvidenceIds)) missing.Add("approved method statement evidence");
        if (item.HsePlanRequired && !HasEvidence(item.HsePlanDocumentId, activeEvidenceIds)) missing.Add("approved HSE plan evidence");
        return (missing, permits);
    }

    private async Task<PermitCheck> CheckPermitsAsync(int projectId, CancellationToken ct)
    {
        var permits = await db.PermitChecklistItems.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId)
            .Include(x => x.Exemptions.Where(e => e.Status == PermitExemptionStatus.Pending || e.Status == PermitExemptionStatus.Approved))
            .ToListAsync(ct);
        var hasRequired = permits.Any(x => x.IsRequired);
        var today = await DisplaySettings.TodayAsync(db, ct);
        var blocking = new List<ConstructionBlockingPermitResponse>();
        foreach (var permit in permits)
        {
            if (!PermitStartGate.GatesStart(permit.IsRequired, hasRequired) || PermitStartGate.IsValid(permit, today))
                continue;
            var exemption = permit.Exemptions.SingleOrDefault();
            if (exemption?.Status == PermitExemptionStatus.Approved) continue;
            var expired = permit.Status is PermitStatus.Expired or PermitStatus.Issued;
            // A renewed permit can still be marked expired, so its date is sent only once it has passed.
            blocking.Add(new(permit.Id, permit.PermitTypeCode, permit.Status,
                PermitStartGate.DatePassed(permit.ExpiresAt, today) ? permit.ExpiresAt : null,
                expired ? "Expired" : "NotIssued", exemption?.Status == PermitExemptionStatus.Pending));
        }
        return new(permits, blocking);
    }

    private async Task<string> BuildReadinessSnapshot(int projectId, ConstructionPreparation item,
        IReadOnlyList<string> missing, PermitCheck check, int userId, CancellationToken ct)
    {
        var contractIds = await db.Contracts.AsNoTracking().Where(x => x.OperationalProjectId == projectId && x.Direction == ContractDirection.Upstream && (x.Type == ContractType.Construction || x.Type == ContractType.DesignAndBuild || x.Type == ContractType.PermitAndConstruction || x.Type == ContractType.DesignPermitAndConstruction) && x.Status != ContractStatus.Draft && x.Status != ContractStatus.Cancelled && x.SignedDate != null).Select(x => x.Id).ToListAsync(ct);
        var ifcReleaseIds = await db.IfcReleases.AsNoTracking().Where(x => x.DesignProject.OperationalProjectId == projectId && x.Status == IfcReleaseStatus.Released).Select(x => x.Id).ToListAsync(ct);
        var permits = check.Items.Select(x => new { x.Id, x.PermitTypeCode, x.IsRequired, x.Status, x.ExpiresAt });
        var exemptions = check.Items.SelectMany(permit => permit.Exemptions
            .Where(x => x.Status == PermitExemptionStatus.Approved)
            .Select(x => new
            {
                x.Id,
                x.PermitChecklistItemId,
                permit.PermitTypeCode,
                x.Reason,
                x.RequestedByUserId,
                x.RequestedAt,
                x.DecidedByUserId,
                x.DecidedAt,
            }));
        var cmScheduleBaseline = await db.CmScheduleBaselines.AsNoTracking().Where(x => x.OperationalProjectId == projectId && x.Status == "Published").OrderByDescending(x => x.Version)
            .Select(x => new { x.Id, x.Version, x.CrmRevisionId, x.PublishedAt, x.ReviewedByUserId }).FirstOrDefaultAsync(ct);
        // Tracked rows, so a start records the approval it is about to save.
        var requiredTemplates = (await db.ProjectRequiredQaQcTemplates.Where(x => x.OperationalProjectId == projectId).ToListAsync(ct))
            .Select(x => new { x.TemplateCode, x.QaQcTemplateId, x.SelectedByUserId, x.ApprovedByUserId, x.ApprovedAt, x.NotApplicableReason, x.NotApplicableApprovedByUserId });
        return JsonSerializer.Serialize(new { cmScheduleBaseline, requiredTemplates, evaluatedAt = DateTime.UtcNow, evaluatedByUserId = userId, preparationId = item.Id, preparationVersion = item.Version, baselines = new { item.WbsBaselineDocumentId, item.ScheduleBaselineDocumentId, item.SCurveBaselineDocumentId, item.BchOrganizationDocumentId, item.ResourcePlanDocumentId, item.BudgetBaselineDocumentId, item.BudgetBaselineLocked }, conditionalEvidence = new { item.QualityPlanDocumentId, item.SiteHandoverDocumentId, item.MethodStatementDocumentId, item.HsePlanDocumentId }, contractIds, ifcReleaseIds, permits, exemptions, missing });
    }
    internal static async Task ValidatePreparationDocumentsAsync(AppDbContext db, int projectId,
        UpsertConstructionPreparationRequest request, CancellationToken ct)
    {
        var ids = PreparationDocumentIds(request).Where(x => x.HasValue).Select(x => x!.Value).ToList();
        if (ids.Count != ids.Distinct().Count())
            throw ConstructionPreparationChangeService.Error("DOCUMENT_DUPLICATE");
        var active = await ActiveConstructionDocumentIdsAsync(db, projectId, ids, ct);
        if (active.Count != ids.Count)
            throw ConstructionPreparationChangeService.Error("DOCUMENT_INVALID");
    }
    private Task<HashSet<long>> ActiveConstructionDocumentIdsAsync(int projectId, IReadOnlyCollection<long> ids, CancellationToken ct) =>
        ActiveConstructionDocumentIdsAsync(db, projectId, ids, ct);

    /// <summary>True when the latest preparation of the project points at an active BB-04 site handover document.</summary>
    internal static async Task<bool> HasActiveSiteHandoverAsync(AppDbContext db, int? operationalProjectId, CancellationToken ct)
    {
        if (operationalProjectId is not { } projectId) return false;
        var documentId = await db.ConstructionPreparations.AsNoTracking().Where(x => x.OperationalProjectId == projectId)
            .OrderByDescending(x => x.Version).Select(x => x.SiteHandoverDocumentId).FirstOrDefaultAsync(ct);
        return documentId is { } id && (await ActiveConstructionDocumentIdsAsync(db, projectId, [id], ct)).Contains(id);
    }

    private static async Task<HashSet<long>> ActiveConstructionDocumentIdsAsync(AppDbContext db, int projectId, IReadOnlyCollection<long> ids, CancellationToken ct) =>
        (await db.ProjectDocuments.AsNoTracking().Where(x => ids.Contains(x.Id) && x.OperationalProjectId == projectId &&
            (x.Category == ProjectDocumentCategory.ConstructionAcceptance ||
             x.Category == ProjectDocumentCategory.ConstructionPreparation ||
             x.Category == ProjectDocumentCategory.Handover) && x.DeletedAt == null &&
            x.DesiredOperation != ProjectDocumentDesiredOperation.Delete && x.SyncStatus != ProjectDocumentSyncStatus.Deleted)
            .Select(x => x.Id).ToListAsync(ct)).ToHashSet();
    private static IEnumerable<long?> PreparationDocumentIds(ConstructionPreparation x) =>
        [x.WbsBaselineDocumentId,
            x.ScheduleBaselineDocumentId,
            x.SCurveBaselineDocumentId,
            x.BchOrganizationDocumentId,
            x.ResourcePlanDocumentId,
            x.BudgetBaselineDocumentId,
            x.SiteHandoverDocumentId,
            x.MethodStatementDocumentId,
            x.HsePlanDocumentId,
            x.QualityPlanDocumentId];
    internal static IEnumerable<long?> PreparationDocumentIds(UpsertConstructionPreparationRequest x) =>
        [x.WbsBaselineDocumentId,
            x.ScheduleBaselineDocumentId,
            x.SCurveBaselineDocumentId,
            x.BchOrganizationDocumentId,
            x.ResourcePlanDocumentId,
            x.BudgetBaselineDocumentId,
            x.SiteHandoverDocumentId,
            x.MethodStatementDocumentId,
            x.HsePlanDocumentId,
            x.QualityPlanDocumentId];
    private static bool HasEvidence(long? id, IReadOnlySet<long> activeIds) => id.HasValue && activeIds.Contains(id.Value);
    private async Task<ConstructionPreparation> LatestPreparation(int projectId, CancellationToken ct) => await db.ConstructionPreparations.Where(x => x.OperationalProjectId == projectId).OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct) ?? throw new ConstructionOperationException("Chưa có thông tin chuẩn bị khởi công cho dự án này.");
    internal static void EnsureRequiredReferences(UpsertConstructionPreparationRequest x)
    {
        if (new[] { x.WbsBaselineReference, x.ScheduleBaselineReference, x.SCurveBaselineReference,
            x.BchOrganizationReference, x.ResourcePlanReference, x.BudgetBaselineReference }
            .Any(string.IsNullOrWhiteSpace))
            throw ConstructionPreparationChangeService.Error("REFERENCES_REQUIRED");
    }
    private static void EnsureDraftOwner(QaQcDossierStatus status, int creator, int user, bool supervisor) { if (status != QaQcDossierStatus.Draft || (!supervisor && creator != user)) throw new ConstructionOperationException("Chỉ tác giả hoặc CM giám sát mới được sửa hoặc trình duyệt bản nháp."); }
    private static void EnsureDraftOwner(ConstructionReviewStatus status, int creator, int user, bool supervisor) { if (status != ConstructionReviewStatus.Draft || (!supervisor && creator != user)) throw new ConstructionOperationException("Chỉ tác giả hoặc CM giám sát mới được sửa hoặc trình duyệt bản nháp."); }
    private static DeletionImpactResponse BuildDeletionImpact(string resourceType, int id, string code,
        Enum status, byte[] rowVersion, bool blocked)
    {
        var encodedVersion = CrmConcurrency.Encode(rowVersion);
        var token = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{resourceType}:{id}:{code}:{status}:{encodedVersion}:{blocked}"))).ToLowerInvariant();
        var items = new List<DeletionImpactItemResponse>();
        if (blocked)
            items.Add(new DeletionImpactItemResponse
            {
                Key = "construction.recordState",
                Action = DeletionImpactActions.Block,
                Count = 1,
                Examples = [status.ToString()],
            });
        return new DeletionImpactResponse
        {
            ResourceType = resourceType,
            ResourceId = id,
            ResourceLabel = code,
            RequiredConfirmation = code,
            PlanToken = token,
            CanDelete = !blocked,
            TotalAffected = 1,
            Items = items,
        };
    }
    private static void ValidateDeletion(DeletionImpactResponse impact, ConfirmDeletionRequest request)
    {
        if (!string.Equals(request.PlanToken?.Trim(), impact.PlanToken, StringComparison.Ordinal))
            throw new DeletionPlanChangedException("Dữ liệu liên quan đã thay đổi. Vui lòng xem lại danh sách ảnh hưởng trước khi xoá.");
        if (!impact.CanDelete)
            throw new ConstructionOperationException("Chỉ có thể xoá bản ghi Nháp hoặc Từ chối chưa được bàn giao hay liên kết xử lý tiếp theo.");
        if (!string.Equals(request.Confirmation, impact.RequiredConfirmation, StringComparison.Ordinal))
            throw new ConstructionOperationException($"Mã xác nhận không đúng. Vui lòng nhập chính xác '{impact.RequiredConfirmation}'.");
        if (string.IsNullOrWhiteSpace(request.RowVersion))
            throw new ConstructionOperationException("Phiên bản dữ liệu là bắt buộc. Vui lòng tải lại ảnh hưởng xoá.");
    }
    private static void EnsureDecision(ConstructionReviewStatus status, int creator, int lastEditor, int reviewer, string reason) { if (status != ConstructionReviewStatus.PendingCmReview) throw new ConstructionOperationException("Chỉ bản ghi đang chờ duyệt mới được xem xét."); if (creator == reviewer || lastEditor == reviewer) throw new ConstructionOperationException("Người tạo hoặc chỉnh sửa gần nhất không được tự thực hiện bước duyệt CM độc lập."); EnsureText(reason, "Lý do duyệt CM"); }
    private static void EnsureText(string? value, string field) { if (string.IsNullOrWhiteSpace(value)) throw new ConstructionOperationException($"{field} là bắt buộc và không được chỉ gồm khoảng trắng."); }
    private static string NameOrSource(string? value, string source) => string.IsNullOrWhiteSpace(value) ? source : value.Trim();
    private static void ValidateJson(string value, string field, JsonValueKind expectedKind) { try { using var document = JsonDocument.Parse(value); if (document.RootElement.ValueKind != expectedKind) throw new ConstructionOperationException($"{field} phải là JSON dạng {expectedKind.ToString().ToLowerInvariant()}."); } catch (JsonException) { throw new ConstructionOperationException($"{field} phải là JSON hợp lệ."); } }
    private static HashSet<string> ValidateQaQcTemplateSchema(string value, bool requireAcceptanceCriteria)
    {
        try
        {
            using var document = JsonDocument.Parse(value);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("items", out var items) ||
                items.ValueKind != JsonValueKind.Array || items.GetArrayLength() == 0)
                throw new ConstructionOperationException("Mẫu QA/QC cần ít nhất một hạng mục kiểm tra.");

            var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !item.TryGetProperty("code", out var codeValue) ||
                    !item.TryGetProperty("title", out var titleValue) ||
                    codeValue.ValueKind != JsonValueKind.String ||
                    titleValue.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(codeValue.GetString()) ||
                    string.IsNullOrWhiteSpace(titleValue.GetString()))
                    throw new ConstructionOperationException("Mỗi hạng mục QA/QC cần có mã và tên nội dung kiểm tra.");
                if (!codes.Add(codeValue.GetString()!.Trim()))
                    throw new ConstructionOperationException("Mã hạng mục kiểm tra trong mẫu QA/QC không được trùng nhau.");
                if (requireAcceptanceCriteria &&
                    (!item.TryGetProperty("acceptanceCriteria", out var criteriaValue) ||
                     criteriaValue.ValueKind != JsonValueKind.String ||
                     string.IsNullOrWhiteSpace(criteriaValue.GetString())))
                    throw new ConstructionOperationException("Mỗi hạng mục QA/QC cần ghi rõ tiêu chí đạt.");
            }
            return codes;
        }
        catch (JsonException)
        {
            throw new ConstructionOperationException("Cấu trúc mẫu QA/QC phải là JSON hợp lệ.");
        }
    }

    private static void ValidateQaQcChecklistResults(string schemaJson, string resultsJson)
    {
        var templateCodes = ValidateQaQcTemplateSchema(schemaJson, requireAcceptanceCriteria: false);
        try
        {
            using var document = JsonDocument.Parse(resultsJson);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                throw new ConstructionOperationException("Kết quả kiểm tra phải là một danh sách.");
            var resultCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var allowedResults = new HashSet<string>(["Pending", "Pass", "Fail", "NotApplicable"], StringComparer.Ordinal);
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !item.TryGetProperty("code", out var codeValue) ||
                    !item.TryGetProperty("result", out var resultValue) ||
                    codeValue.ValueKind != JsonValueKind.String ||
                    resultValue.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(codeValue.GetString()) ||
                    !allowedResults.Contains(resultValue.GetString()!))
                    throw new ConstructionOperationException("Mỗi kết quả QA/QC cần có hạng mục và một trạng thái hợp lệ.");
                var code = codeValue.GetString()!.Trim();
                if (!templateCodes.Contains(code))
                    throw new ConstructionOperationException($"Hạng mục kiểm tra '{code}' không thuộc mẫu QA/QC đã chọn.");
                if (!resultCodes.Add(code))
                    throw new ConstructionOperationException($"Hạng mục kiểm tra '{code}' chỉ được ghi kết quả một lần.");
            }
        }
        catch (JsonException)
        {
            throw new ConstructionOperationException("Kết quả kiểm tra phải là JSON hợp lệ.");
        }
    }
    internal static void Apply(ConstructionPreparation x, UpsertConstructionPreparationRequest r, int user)
    {
        x.WbsBaselineReference = r.WbsBaselineReference.Trim();
        x.ScheduleBaselineReference = r.ScheduleBaselineReference.Trim();
        x.SCurveBaselineReference = r.SCurveBaselineReference.Trim();
        x.BchOrganizationReference = r.BchOrganizationReference.Trim();
        x.ResourcePlanReference = r.ResourcePlanReference.Trim();
        x.BudgetBaselineReference = r.BudgetBaselineReference.Trim();
        x.WbsBaselineDocumentId = r.WbsBaselineDocumentId;
        x.ScheduleBaselineDocumentId = r.ScheduleBaselineDocumentId;
        x.SCurveBaselineDocumentId = r.SCurveBaselineDocumentId;
        x.BchOrganizationDocumentId = r.BchOrganizationDocumentId;
        x.ResourcePlanDocumentId = r.ResourcePlanDocumentId;
        x.BudgetBaselineDocumentId = r.BudgetBaselineDocumentId;
        x.BudgetBaselineLocked = false;
        x.SiteHandoverRequired = true;
        x.SiteHandoverComplete = false;
        x.SiteHandoverDocumentId = r.SiteHandoverDocumentId;
        x.MethodStatementRequired = r.MethodStatementRequired;
        x.MethodStatementApproved = false;
        x.MethodStatementDocumentId = r.MethodStatementDocumentId;
        x.HsePlanRequired = r.HsePlanRequired;
        x.HsePlanApproved = false;
        x.HsePlanDocumentId = r.HsePlanDocumentId;
        x.QualityPlanDocumentId = r.QualityPlanDocumentId;
        x.UpdatedAt = DateTime.UtcNow;
        x.UpdatedByUserId = user;
    }
    private void ApplyResource(ConstructionResourceRequest x, UpsertConstructionResourceRequest request)
    {
        var existing = x.Lines.ToDictionary(line => line.Id);
        var ids = request.Lines.Select(line => line.Id).OfType<int>().ToList();
        if (ids.Count != ids.Distinct().Count() || ids.Any(id => !existing.ContainsKey(id)))
            throw new ConstructionOperationException("construction.resource.invalidLines");
        foreach (var removed in x.Lines.Where(line => !ids.Contains(line.Id)).ToList())
        {
            db.ConstructionResourceRequestLines.Remove(removed);
            x.Lines.Remove(removed);
        }
        foreach (var input in request.Lines)
        {
            var line = input.Id is int id ? existing[id] : new ConstructionResourceRequestLine();
            if (input.Id is null) x.Lines.Add(line);
            line.ProjectBoqLineId = input.ProjectBoqLineId;
            line.Quantity = input.Quantity;
            line.Unit = input.Unit.Trim();
            line.Location = string.IsNullOrWhiteSpace(input.Location) ? null : input.Location.Trim();
            line.Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
            line.SortOrder = input.SortOrder;
        }
        x.Type = request.Type;
        x.ProjectScheduleNodeId = request.ProjectScheduleNodeId;
        x.WbsCode = request.WbsCode.Trim();
        x.NeedByDate = request.NeedByDate!.Value;
        x.Reason = request.Reason.Trim();
        x.ResponsibleSiteUserId = request.ResponsibleSiteUserId;
        x.AssignedProcurementUserId = request.AssignedProcurementUserId;
        x.UpdatedAt = DateTime.UtcNow;
    }

    private static void Apply(QaQcDossier x, CreateQaQcDossierRequest r, QaQcTemplate t)
    {
        x.QaQcTemplateId = t.Id;
        x.TemplateVersion = t.Version;
        x.TemplateSnapshotJson = t.SchemaJson;
        x.IfcReleaseId = r.IfcReleaseId;
        x.ProjectScheduleNodeId = r.ProjectScheduleNodeId;
        x.ChecklistResultsJson = r.ChecklistResultsJson;
        x.WbsCode = r.WbsCode.Trim();
        x.Title = r.Title.Trim();
        var requestedTypes = r.Evidence.Count > 0
            ? r.Evidence.ToDictionary(item => item.ProjectDocumentId, item => item.EvidenceType)
            : r.EvidenceDocumentIds.ToDictionary(id => id, id => x.Evidence
                .FirstOrDefault(item => item.ProjectDocumentId == id)?.EvidenceType ?? QaQcEvidenceType.General);
        x.Evidence.RemoveAll(item => !requestedTypes.ContainsKey(item.ProjectDocumentId));
        foreach (var (documentId, evidenceType) in requestedTypes)
        {
            var existing = x.Evidence.FirstOrDefault(item => item.ProjectDocumentId == documentId);
            if (existing is not null) existing.EvidenceType = evidenceType;
            else x.Evidence.Add(new QaQcDossierEvidence
            {
                ProjectDocumentId = documentId,
                EvidenceType = evidenceType,
            });
        }
        x.UpdatedAt = DateTime.UtcNow;
    }
    private static void Apply(ConstructionQsBatch x, CreateConstructionQsBatchRequest r) { x.Direction = r.Direction; x.ContractId = r.ContractId; x.ProjectScheduleNodeId = r.ProjectScheduleNodeId; x.WbsCode = r.WbsCode.Trim(); x.PeriodFrom = r.PeriodFrom!.Value; x.PeriodTo = r.PeriodTo!.Value; x.ProjectBoqRevisionId = r.ProjectBoqRevisionId; x.ContractAppendixId = r.ContractAppendixId; x.ContractPaymentMilestoneId = r.ContractPaymentMilestoneId; x.CertifiedAmount = r.CertifiedAmount; x.Description = r.Description.Trim(); x.SupersedesBatchId = r.SupersedesBatchId; x.ReversesBatchId = r.ReversesBatchId; x.AdjustmentKind = r.SupersedesBatchId is not null ? ConstructionQsAdjustmentKind.SupersedingCorrection : r.ReversesBatchId is not null ? ConstructionQsAdjustmentKind.Reversal : ConstructionQsAdjustmentKind.Original; x.IsActiveLineage = false; x.Lines.Clear(); x.Lines.AddRange(r.Lines.Select((line, i) => new ConstructionQsBatchLine { ItemCode = line.ItemCode.Trim(), Description = line.Description.Trim(), Unit = line.Unit.Trim(), Quantity = line.Quantity, UnitPrice = line.UnitPrice, Amount = line.Quantity * line.UnitPrice, SortOrder = i })); x.Evidence.Clear(); x.Evidence.AddRange(r.EvidenceDocumentIds.Select(id => new ConstructionQsBatchEvidence { ProjectDocumentId = id })); x.UpdatedAt = DateTime.UtcNow; }
    private IQueryable<QaQcDossier> Dossiers() => db.QaQcDossiers.Include(x => x.Evidence).Include(x => x.Reviews).ThenInclude(x => x.Actor);
    private IQueryable<ConstructionQsBatch> Qs() => db.ConstructionQsBatches.Include(x => x.Lines).Include(x => x.Evidence);
    private static ConstructionPreparationResponse? Map(ConstructionPreparation? x, IReadOnlyList<string>? missing = null,
        IReadOnlyList<ConstructionBlockingPermitResponse>? blockingPermits = null) => x is null ? null : new(x.Id, x.OperationalProjectId, x.Version, x.Status, x.WbsBaselineReference, x.ScheduleBaselineReference, x.SCurveBaselineReference, x.BchOrganizationReference, x.ResourcePlanReference, x.BudgetBaselineReference, x.WbsBaselineDocumentId, x.ScheduleBaselineDocumentId, x.SCurveBaselineDocumentId, x.BchOrganizationDocumentId, x.ResourcePlanDocumentId, x.BudgetBaselineDocumentId, x.BudgetBaselineLocked, x.SiteHandoverRequired, x.SiteHandoverComplete, x.MethodStatementRequired, x.MethodStatementApproved, x.HsePlanRequired, x.HsePlanApproved, x.SiteHandoverDocumentId, x.MethodStatementDocumentId, x.HsePlanDocumentId, x.QualityPlanDocumentId, missing ?? [], x.ReadinessSnapshotJson, CrmConcurrency.Encode(x.RowVersion), blockingPermits ?? []);
    private static ConstructionResourceRequestResponse Map(ConstructionResourceRequest x) => new(x.Id, x.Code, x.Type, x.Status, x.WbsCode, x.NeedByDate,
        x.Lines.OrderBy(line => line.SortOrder).ThenBy(line => line.Id).Select(line => new ConstructionResourceLineResponse(
            line.Id, line.ProjectBoqLineId, line.Quantity, line.Unit, line.Location, line.Note, line.SortOrder,
            line.ProjectBoqLine?.ItemCode, line.ProjectBoqLine?.Description)).ToList(), x.Reason, x.ResponsibleSiteUserId, x.AssignedProcurementUserId, x.CreatedByUserId, x.LastEditedByUserId, x.CmDecisionReason, x.HandoffEntityType, x.HandoffEntityId, x.HandoffStatus, CrmConcurrency.Encode(x.RowVersion), x.ProcurementContractId, x.SuppliedAt, x.SuppliedByUserId, x.SupplyDocumentId, x.ProjectScheduleNodeId,
        ApprovalSteps: QuoteApprovalChain.MapSteps(x.ApprovalStepsJson,
            x.Status is ConstructionReviewStatus.PendingResourceSiteCheck or ConstructionReviewStatus.PendingResourceApproval,
            x.Status == ConstructionReviewStatus.PendingResourceSiteCheck ? 0 : 1),
        SubmittedAmount: x.SubmittedAmount, ApprovalLimit: x.ApprovalLimit,
        SubmittedWithoutPrice: x.SubmittedWithoutPrice, SubmittedByUserId: x.SubmittedByUserId,
        ApprovalHistory: ResourceApprovalChain.History(x.ApprovalHistoryJson),
        WaitingForVariation: WaitingSource(x) is not null,
        WaitingSourceCode: WaitingSource(x) is { Length: > 0 } source ? source : null,
        ArchivedAt: x.ArchivedAt, ArchivedByUserId: x.ArchivedByUserId, ArchiveReason: x.ArchiveReason, RestoreUntil: x.RestoreUntil);

    // A request under approval or already decided no longer waits for anything.
    private static string? WaitingSource(ConstructionResourceRequest x) =>
        x.Status is ConstructionReviewStatus.Draft or ConstructionReviewStatus.ResourceReturned or ConstructionReviewStatus.CmRejected
            ? BoqExcess.WaitingSource(x.ApprovalHistoryJson)
            : null;

    private static QaQcTemplateResponse Map(QaQcTemplate x) => new(x.Id, x.Code, x.Version, x.NameVi, x.Name, x.NameZh, x.NameJa, x.SchemaJson, x.IsPublished, CrmConcurrency.Encode(x.RowVersion));
    private static QaQcDossierResponse? Map(QaQcDossier? x) => x is null ? null : new(x.Id, x.Code, x.QaQcTemplateId, x.TemplateVersion, x.TemplateSnapshotJson, x.IfcReleaseId, x.ChecklistResultsJson, x.WbsCode, x.Title, x.Status, x.CreatedByUserId, x.LastEditedByUserId, x.Evidence.Select(e => e.ProjectDocumentId).ToList(), x.CmDecisionReason, CrmConcurrency.Encode(x.RowVersion), x.Evidence.Select(e => new QaQcEvidenceResponse(e.ProjectDocumentId, e.EvidenceType)).ToList(), x.ProjectScheduleNodeId,
        x.OwnerInvitedDate, x.Reviews.OrderBy(r => r.At).ThenBy(r => r.Id).Select(r => new QaQcReviewResponse(r.Id, r.Action, r.ActorUserId, r.Actor.FullName ?? r.Actor.Email, r.At, r.EventDate, r.Comment, r.SignedDocumentId)).ToList(), x.ArchivedAt, x.ArchivedByUserId, x.ArchiveReason, x.RestoreUntil);
    private static ConstructionQsBatchResponse? Map(ConstructionQsBatch? x) => x is null ? null : new(x.Id, x.Code, x.Direction, x.Status, x.ContractId, x.WbsCode, x.PeriodFrom, x.PeriodTo, x.ProjectBoqRevisionId, x.ContractAppendixId, x.ContractPaymentMilestoneId, x.CertifiedAmount, x.Description, x.CreatedByUserId, x.LastEditedByUserId, x.CmDecisionReason, x.SupersedesBatchId, x.ReversesBatchId, x.AdjustmentKind, x.RecordState, x.Lines.OrderBy(l => l.SortOrder).Select(l => new ConstructionQsBatchLineResponse(l.Id, l.ItemCode, l.Description, l.Unit, l.Quantity, l.UnitPrice, l.Amount, l.SortOrder, l.PendingVoQuantity)).ToList(), x.Evidence.Select(e => e.ProjectDocumentId).ToList(), CrmConcurrency.Encode(x.RowVersion), x.ProjectScheduleNodeId,
        ArchivedAt: x.ArchivedAt, ArchivedByUserId: x.ArchivedByUserId, ArchiveReason: x.ArchiveReason, RestoreUntil: x.RestoreUntil);

    private async Task<ConstructionQsBatchResponse> MapQsAsync(ConstructionQsBatch item, CancellationToken ct, int? viewer = null) =>
        (await MapQsAsync(item.OperationalProjectId, [item], ct, viewer))[0];

    /// <summary>
    /// Adds whether a contract BOQ exists to check an upstream batch against (null when the rule does not apply) and
    /// how far a downstream batch passes its purchase contract.
    /// </summary>
    private async Task<List<ConstructionQsBatchResponse>> MapQsAsync(int projectId, List<ConstructionQsBatch> items, CancellationToken ct, int? viewer = null)
    {
        var contractIds = items.Select(x => x.ContractId).Distinct().ToList();
        var types = await db.Contracts.AsNoTracking().Where(x => contractIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Type, ct);
        bool Applies(ConstructionQsBatch x) => types.TryGetValue(x.ContractId, out var type) &&
            QsBoqAllowance.AppliesTo(x.Direction, x.AdjustmentKind, type);
        var hasBoq = new Dictionary<int, bool>();
        foreach (var contractId in items.Where(Applies).Select(x => x.ContractId).Distinct())
            hasBoq[contractId] = await QsBoqAllowance.BaselineIdAsync(db, projectId, contractId, ct) is not null;
        var excess = await PaymentCeilings.QsContractExcessAsync(db,
            items.Where(x => x.Direction == ConstructionQsDirection.Downstream).Select(x => x.ContractId).Distinct().ToList(), ct);
        var histories = items.ToDictionary(x => x.Id, QsHistory);
        var users = histories.Values.SelectMany(history => history).Select(step => step.UserId).Distinct().ToArray();
        var names = await db.Users.AsNoTracking().Where(x => users.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FullName ?? x.Email, ct);
        var result = new List<ConstructionQsBatchResponse>(items.Count);
        var picks = new Dictionary<(int, string, int), bool>();
        foreach (var item in items)
        {
            var history = histories[item.Id];
            var needsResubmission = NeedsQsResubmission(item);
            var current = needsResubmission ? null : CurrentQsStep(item);
            result.Add(Map(item)! with
            {
                BoqCheckAvailable = Applies(item) ? hasBoq[item.ContractId] : null,
                ContractExcess = excess(item),
                ApprovalHistory = history.Select(step => step with { UserName = names.GetValueOrDefault(step.UserId) }).ToList(),
                CurrentApproverName = current?.ApproverName,
                CanDecide = item.ArchivedAt is null && current is not null && viewer is int userId &&
                    await QsDecisionBlockAsync(item, current, userId, ct) is null,
                NeedsResubmission = needsResubmission,
                LegacyApproval = item.Status == ConstructionReviewStatus.CmApproved && item.ApprovalStepsJson is null,
                UseBlock = QsUseBlock(item),
                OwnerDispatchRecorded = QsDispatched(item),
                CanWithdraw = viewer is int withdrawer && await CanWithdrawQsAsync(item, withdrawer, ct, picks),
                CanTakeOver = viewer is int successor && await CanTakeOverQsAsync(item, successor, ct),
            });
        }
        return result;
    }
}
