using System.Linq.Expressions;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

using NihomeBackend.Services.GoogleDrive;

namespace NihomeBackend.Services;

public class HandoverRecordService(
    AppDbContext db,
    ILogger<HandoverRecordService> logger,
    AsBuiltDocumentCategoryService categoryService,
    IProjectAccessService access,
    IBusinessDocumentStorageService? documentStorage = null,
    IProjectDocumentStagingService? projectDocuments = null,
    IGoogleDriveSettingsStore? driveSettings = null,
    ILockedRecordPdfService? lockedPdfs = null) : IHandoverRecordService
{
    private const int MaxPageSize = 200;
    public const string ResponsibleChangeForbiddenCode = "HANDOVER_RESPONSIBLE_CHANGE_FORBIDDEN";

    public const string TrialRunRequiredCode = "HANDOVER_TRIAL_RUN_REQUIRED";
    public const string TrialRunNoteRequiredCode = "HANDOVER_TRIAL_RUN_NOTE_REQUIRED";
    public const string ReturnReasonRequiredCode = "HANDOVER_RETURN_REASON_REQUIRED";
    public const string RequiredTemplatesMissingCode = "HANDOVER_REQUIRED_TEMPLATES_MISSING";
    private const int MinNoteLength = 3;

    private static readonly HandoverStatus[] EditableStatuses =
        [HandoverStatus.Draft, HandoverStatus.Reopened, HandoverStatus.ReturnedByClient];

    // What the record itself must hold to be "ready". The list filter, the ready count, IsReady and the
    // submit check share it. Records already handed over are not asked for a trial run note (#742).
    private static readonly Expression<Func<HandoverRecord, bool>> OwnConditionsMet = row =>
        row.CommissioningCompleted && row.ChecklistCompleted
        && (row.Status == HandoverStatus.HandedOver
            || (row.CommissioningNotes != null && row.CommissioningNotes.Trim().Length >= MinNoteLength));
    private static readonly Func<HandoverRecord, bool> MeetsOwnConditions = OwnConditionsMet.Compile();

    public async Task<HandoverRecordListResponse> ListAsync(
        HandoverRecordListParams parameters,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        var page = Math.Max(parameters.Page, 1);
        var pageSize = Math.Clamp(parameters.PageSize <= 0 ? 20 : parameters.PageSize, 1, MaxPageSize);
        var scope = ApplyFilters(ApplyScope(BaseQuery(), callerUserId, canSeeAll), parameters);
        var statusCounts = await scope.GroupBy(row => row.Status)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToListAsync(ct);
        var ownReadyProjectIds = await scope.Where(OwnConditionsMet).Select(row => row.OperationalProjectId).ToListAsync(ct);
        var summaryReadiness = await GetReadinessAsync(ownReadyProjectIds, ct);
        var readyProjectIds = summaryReadiness.Where(item => item.Value.IsReady).Select(item => item.Key).ToHashSet();
        var readyCount = ownReadyProjectIds.Count(readyProjectIds.Contains);

        var query = ApplyStatus(scope, parameters.Status);
        if (parameters.ReadyOnly)
            query = query.Where(row => readyProjectIds.Contains(row.OperationalProjectId)).Where(OwnConditionsMet);

        var total = await query.CountAsync(ct);
        var rows = await ApplySort(query, parameters.SortBy, parameters.SortDirection)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);
        var readiness = await GetReadinessAsync(rows.Select(row => row.OperationalProjectId), ct);

        return new HandoverRecordListResponse
        {
            Items = rows.Select(row => Map(row, readiness[row.OperationalProjectId])).ToList(),
            Total = total,
            Page = page,
            PageSize = pageSize,
            StatusCounts = statusCounts.ToDictionary(item => item.Key.ToString(), item => item.Count),
            ReadyCount = readyCount,
        };
    }

    public async Task<List<HandoverRecordResponse>> ExportAsync(
        HandoverRecordListParams parameters,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        var query = ApplyStatus(ApplyFilters(ApplyScope(BaseQuery(), callerUserId, canSeeAll), parameters), parameters.Status);
        if (parameters.ReadyOnly)
        {
            var readyProjectIds = await GetReadyProjectIdsAsync(ct);
            query = query.Where(row => readyProjectIds.Contains(row.OperationalProjectId)).Where(OwnConditionsMet);
        }
        var rows = await ApplySort(query, parameters.SortBy, parameters.SortDirection).ToListAsync(ct);
        var readiness = await GetReadinessAsync(rows.Select(row => row.OperationalProjectId), ct);
        return rows.Select(row => Map(row, readiness[row.OperationalProjectId])).ToList();
    }

    public async Task<HandoverRecordResponse?> GetAsync(
        int id,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        var entity = await ApplyScope(BaseQuery(), callerUserId, canSeeAll)
            .FirstOrDefaultAsync(row => row.Id == id, ct);
        if (entity is null) return null;
        var readiness = await GetReadinessAsync([entity.OperationalProjectId], ct);
        return Map(entity, readiness[entity.OperationalProjectId]);
    }

    public async Task<HandoverRecordResponse> CreateAsync(
        CreateHandoverRecordRequest request,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        NormalizeCollections(request);
        ValidateRequest(request.Title, request.PlannedHandoverDate, request.Description,
            request.Location, request.CommissioningNotes, request.ChecklistItems,
            request.Documents, request.Signatories);
        var dossier = await ConstructionProjectKey.FindDossierAsync(db, request.DesignProjectId, ct);
        var operationalProjectId = await ConstructionProjectKey.ResolveAsync(db, request.OperationalProjectId, dossier, ct);
        await EnsureUserAsync(request.ResponsibleUserId, ct);
        await ConstructionProjectKey.RequireTeamMemberAsync(db, callerUserId, operationalProjectId, canSeeAll, ct);
        await ConstructionProjectKey.RequireAssigneeAsync(access, request.ResponsibleUserId, operationalProjectId,
            "responsibleUserId", ct, ConstructionProjectKey.HandoverViewAll);
        // One handover per Project, whichever design dossier it came from (Q-16).
        if (await HasActiveHandoverAsync(operationalProjectId, ct))
            throw new HandoverRecordOperationException("Dự án đã có hồ sơ bàn giao.");

        var entity = new HandoverRecord
        {
            DesignProjectId = request.DesignProjectId,
            OperationalProjectId = operationalProjectId,
            HandoverCode = await AllocateCodeAsync(ct),
            Title = request.Title.Trim(),
            Description = TrimOrNull(request.Description),
            PlannedHandoverDate = request.PlannedHandoverDate,
            Location = TrimOrNull(request.Location),
            ResponsibleUserId = request.ResponsibleUserId,
            CommissioningCompleted = request.CommissioningCompleted,
            CommissioningNotes = TrimOrNull(request.CommissioningNotes),
            ChecklistItems = JsonSerializer.Serialize(request.ChecklistItems),
            ChecklistCompleted = IsChecklistComplete(request.ChecklistItems),
            Documents = JsonSerializer.Serialize(request.Documents.Select(item => item.Trim())),
            Signatories = JsonSerializer.Serialize(request.Signatories.Select(item => item.Trim())),
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };
        entity.StatusHistory.Add(NewHistory(null, HandoverStatus.Draft, callerUserId, null));
        db.HandoverRecords.Add(entity);
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        try
        {
            await db.SaveChangesAsync(ct);
            await StageDocumentDiffAsync(entity, [], request.Documents, callerUserId, ct);
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException exception)
        {
            if (transaction is not null) await transaction.RollbackAsync(CancellationToken.None);
            else await RollbackCreateAsync(entity, CancellationToken.None);
            logger.LogWarning(exception, "Concurrent handover creation failed for project {ProjectId}", operationalProjectId);
            throw new HandoverRecordConflictException("Dự án đã có hồ sơ bàn giao hoặc mã bàn giao vừa được sử dụng. Vui lòng tải lại và thử lại.");
        }
        catch
        {
            if (transaction is not null) await transaction.RollbackAsync(CancellationToken.None);
            else await RollbackCreateAsync(entity, CancellationToken.None);
            throw;
        }
        logger.LogInformation("HandoverRecord {Id} created for project {ProjectId}", entity.Id, entity.OperationalProjectId);
        return (await GetAsync(entity.Id, callerUserId, true, ct))!;
    }

    public async Task<HandoverRecordResponse?> UpdateAsync(
        int id,
        UpdateHandoverRecordRequest request,
        int callerUserId,
        bool canSeeAll,
        bool canChangeResponsible = false,
        CancellationToken ct = default)
    {
        var entity = await ApplyScope(db.HandoverRecords.Include(row => row.OperationalProject), callerUserId, canSeeAll)
            .FirstOrDefaultAsync(row => row.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.ArchivedAt);
        if (!EditableStatuses.Contains(entity.Status))
            throw new HandoverRecordOperationException($"Không thể chỉnh sửa hồ sơ ở trạng thái '{entity.Status}'.");
        NormalizeCollections(request);
        ValidateRequest(request.Title, request.PlannedHandoverDate, request.Description,
            request.Location, request.CommissioningNotes, request.ChecklistItems,
            request.Documents, request.Signatories);
        await EnsureUserAsync(request.ResponsibleUserId, ct);
        if (request.ResponsibleUserId != entity.ResponsibleUserId)
        {
            // Owner decision 2026-12-08: handover is CM and PM work, so only the Project PM or a view-all role changes it.
            if (!canChangeResponsible && entity.OperationalProject.ProjectManagerUserId != callerUserId)
                throw new HandoverRecordOperationException(
                    "Chỉ PM của Dự án hoặc người có quyền xem tất cả hồ sơ bàn giao mới được đổi người phụ trách.",
                    ResponsibleChangeForbiddenCode);
            await ConstructionProjectKey.RequireAssigneeAsync(access, request.ResponsibleUserId, entity.OperationalProjectId,
                "responsibleUserId", ct, ConstructionProjectKey.HandoverViewAll);
        }

        var previousDocuments = DeserializeStrings(entity.Documents);
        entity.Title = request.Title.Trim();
        entity.Description = TrimOrNull(request.Description);
        entity.PlannedHandoverDate = request.PlannedHandoverDate;
        entity.Location = TrimOrNull(request.Location);
        entity.ResponsibleUserId = request.ResponsibleUserId;
        entity.CommissioningCompleted = request.CommissioningCompleted;
        entity.CommissioningNotes = TrimOrNull(request.CommissioningNotes);
        entity.ChecklistItems = JsonSerializer.Serialize(request.ChecklistItems);
        entity.ChecklistCompleted = IsChecklistComplete(request.ChecklistItems);
        entity.Documents = JsonSerializer.Serialize(request.Documents.Select(item => item.Trim()));
        entity.Signatories = JsonSerializer.Serialize(request.Signatories.Select(item => item.Trim()));
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await StageDocumentDiffAsync(entity, previousDocuments, request.Documents, callerUserId, ct);
        await SaveWithConcurrencyAsync(ct);
        DeleteRemovedDocuments(previousDocuments, request.Documents);
        return await GetAsync(id, callerUserId, true, ct);
    }

    public async Task<HandoverRecordResponse?> TransitionAsync(
        int id,
        TransitionHandoverStatusRequest request,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        var entity = await ApplyScope(db.HandoverRecords, callerUserId, canSeeAll)
            .FirstOrDefaultAsync(row => row.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.ArchivedAt);
        if (!Enum.TryParse<HandoverStatus>(request.Status, true, out var next))
            throw new HandoverRecordOperationException($"Trạng thái '{request.Status}' không hợp lệ.");
        if (next == HandoverStatus.HandedOver)
            throw new HandoverRecordOperationException("Sử dụng endpoint /complete để hoàn tất bàn giao.");
        ValidateTransitionNote(request.Note);
        EnsureTransitionAllowed(entity.Status, next);
        if (next == HandoverStatus.ReturnedByClient && (request.Note?.Trim().Length ?? 0) < MinNoteLength)
            throw new HandoverRecordOperationException(
                "Ghi lý do chủ đầu tư trả lại hồ sơ (ít nhất 3 ký tự).", ReturnReasonRequiredCode);
        if (next == HandoverStatus.ReadyForHandover)
            await EnsureReadyAsync(entity, ct);
        ApplyTransition(entity, next, callerUserId, request.Note, await DisplaySettings.TodayAsync(db, ct));
        await SaveWithConcurrencyAsync(ct);
        return await GetAsync(id, callerUserId, true, ct);
    }

    public async Task<HandoverRecordResponse?> CompleteAsync(
        int id,
        TransitionHandoverStatusRequest request,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        // Serializable: an archive of the evidence must not slip between the readiness check and the save.
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var entity = await ApplyScope(db.HandoverRecords, callerUserId, canSeeAll)
            .FirstOrDefaultAsync(row => row.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.ArchivedAt);
        ValidateTransitionNote(request.Note);
        EnsureTransitionAllowed(entity.Status, HandoverStatus.HandedOver);
        await EnsureReadyAsync(entity, ct);
        if (DeserializeStrings(entity.Signatories).Count == 0)
            throw new HandoverRecordOperationException("Cần ít nhất một bên ký trước khi hoàn tất bàn giao.");
        ApplyTransition(entity, HandoverStatus.HandedOver, callerUserId, request.Note, await DisplaySettings.TodayAsync(db, ct));
        using var pdf = lockedPdfs is null ? null : await lockedPdfs.StageAsync(entity, callerUserId, ct);
        await SaveWithConcurrencyAsync(CancellationToken.None);
        if (transaction is not null) await transaction.CommitAsync(CancellationToken.None);
        pdf?.Keep();
        return await GetAsync(id, callerUserId, true, ct);
    }

    public async Task<bool> ArchiveAsync(
        int id, string reason, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var text = RecordArchiving.RequireReason(reason);
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var entity = await ApplyScope(db.HandoverRecords, callerUserId, canSeeAll)
            .FirstOrDefaultAsync(row => row.Id == id, ct);
        if (entity is null) return false;
        RecordArchiving.EnsureNotYetArchived(entity.ArchivedAt);
        // Owner decision 2026-12-08: a handover past draft is gate evidence; cancel it instead.
        if (entity.Status is not (HandoverStatus.Draft or HandoverStatus.Cancelled))
            throw new HandoverRecordOperationException(
                $"Hồ sơ bàn giao {entity.HandoverCode} đã gửi, đã bàn giao hoặc đang mở lại nên chưa lưu trữ được. Hãy huỷ hồ sơ trước, rồi lưu trữ.",
                ConstructionProjectKey.RecordLockedCode);
        // Once handed over, it may be what gate 6 or 7 still counts on, whatever its status is now (FR-074).
        if (entity.ReopenCount > 0)
            await RecordArchiving.EnsureNotGateEvidenceAsync(db, entity.OperationalProjectId, ct);

        var (archivedAt, restoreUntil) = await RecordArchiving.WindowAsync(db, ct);
        entity.ArchivedAt = archivedAt;
        entity.ArchivedByUserId = callerUserId;
        entity.ArchiveReason = text;
        entity.RestoreUntil = restoreUntil;
        await SaveWithConcurrencyAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<HandoverRecordResponse?> RestoreAsync(
        int id, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var entity = await ApplyScope(db.HandoverRecords, callerUserId, canSeeAll)
            .FirstOrDefaultAsync(row => row.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureRestorable(entity.ArchivedAt, entity.RestoreUntil);
        if (await HasActiveHandoverAsync(entity.OperationalProjectId, ct))
            throw new RecordArchiveException(
                "Dự án đã có biên bản bàn giao khác nên không khôi phục được. Hãy lưu trữ biên bản đó trước.",
                "RECORD_HANDOVER_EXISTS", StatusCodes.Status409Conflict);

        entity.ArchivedAt = null;
        entity.ArchivedByUserId = null;
        entity.ArchiveReason = null;
        entity.RestoreUntil = null;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerUserId;
        await SaveWithConcurrencyAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetAsync(id, callerUserId, true, ct);
    }

    public async Task<DeletionImpactResponse?> GetDeletionImpactAsync(
        int id, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var entity = await ApplyScope(db.HandoverRecords.AsNoTracking(), callerUserId, canSeeAll)
            .Include(row => row.StatusHistory)
            .FirstOrDefaultAsync(row => row.Id == id, ct);
        return entity is null ? null : await ImpactAsync(entity, ct);
    }

    public async Task<bool> PurgeAsync(
        int id, ConfirmDeletionRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var entity = await ApplyScope(db.HandoverRecords, callerUserId, canSeeAll)
            .Include(row => row.StatusHistory)
            .FirstOrDefaultAsync(row => row.Id == id, ct);
        if (entity is null) return false;
        RecordArchiving.EnsureConfirmed(await ImpactAsync(entity, ct), request.PlanToken, request.Confirmation);

        var documents = DeserializeStrings(entity.Documents);
        await StageDocumentDiffAsync(entity, documents, [], callerUserId, ct);
        var deletePdfs = lockedPdfs is null
            ? null
            : await lockedPdfs.StageDeleteAsync(nameof(HandoverRecord), id, callerUserId, ct);
        db.EntityTranslations.RemoveRange(await db.EntityTranslations
            .Where(x => x.EntityType == EntityTypes.HandoverRecord && x.EntityId == id).ToListAsync(ct));
        db.HandoverStatusHistory.RemoveRange(entity.StatusHistory);
        db.HandoverRecords.Remove(entity);
        await SaveWithConcurrencyAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        DeleteRemovedDocuments(documents, []);
        deletePdfs?.Invoke();
        return true;
    }

    private async Task<DeletionImpactResponse> ImpactAsync(HandoverRecord entity, CancellationToken ct)
    {
        RecordArchiving.EnsureArchived(entity.ArchivedAt);
        var pdfs = await LockedRecordPdfs.PathsAsync(db, nameof(HandoverRecord), entity.Id, ct);
        var impact = await DeletionImpactPlanner.ForConstructionRecordAsync(db, "construction.handoverRecord",
            EntityTypes.HandoverRecord, entity.Id, entity.HandoverCode,
            [.. DeserializeStrings(entity.Documents), .. pdfs], entity.StatusHistory.Count, driveSettings, ct);
        return RecordArchiving.Stamp(impact, entity.ArchivedAt, entity.Status.ToString());
    }

    // An archived handover frees the one-per-Project slot (005-construction FR-075).
    private Task<bool> HasActiveHandoverAsync(int projectId, CancellationToken ct) =>
        db.HandoverRecords.AnyAsync(row => row.OperationalProjectId == projectId && row.ArchivedAt == null, ct);

    private IQueryable<HandoverRecord> BaseQuery() => db.HandoverRecords.AsNoTracking()
        .Include(row => row.ArchivedBy)
        .Include(row => row.OperationalProject)
        .Include(row => row.DesignProject)
        .Include(row => row.ResponsibleUser)
        .Include(row => row.SubmittedBy)
        .Include(row => row.HandedOverBy)
        .Include(row => row.StatusHistory)
            .ThenInclude(history => history.ChangedByUser);

    private void DeleteRemovedDocuments(IEnumerable<string> previous, IEnumerable<string> current)
    {
        var retained = current.ToHashSet(StringComparer.Ordinal);
        foreach (var path in previous.Where(path => !retained.Contains(path)))
            documentStorage?.Delete(path, BusinessDocumentArea.Handover);
    }

    private async Task StageDocumentDiffAsync(HandoverRecord entity,
        IEnumerable<string> previous, IEnumerable<string> current, int? userId, CancellationToken ct)
    {
        if (projectDocuments is null) return;
        var oldPaths = ManagedPaths(previous);
        var newPaths = ManagedPaths(current);
        foreach (var path in oldPaths.Except(newPaths, StringComparer.Ordinal))
            await projectDocuments.StageExistingManagedFileDeleteAsync(entity.OperationalProjectId,
                ProjectDocumentSourceModule.Handover, nameof(HandoverRecord), "documents",
                entity.Id, path, userId, ct);
        var added = newPaths.Except(oldPaths, StringComparer.Ordinal).ToList();
        if (added.Count == 0) return;
        var (customerId, contractId) = await ConstructionProjectKey.DocumentOwnersAsync(db,
            entity.OperationalProjectId, entity.DesignProjectId, ct);
        foreach (var path in added)
            await projectDocuments.StageExistingManagedFileAsync(entity.OperationalProjectId,
                ProjectDocumentCategory.Handover, ProjectDocumentSourceModule.Handover,
                nameof(HandoverRecord), "documents", entity.Id, path, Path.GetFileName(path),
                customerId, contractId, userId, ct);
    }

    private static HashSet<string> ManagedPaths(IEnumerable<string> paths) => paths
        .Select(path => path.Trim())
        .Where(path => path.StartsWith("/files/business-documents/handover/", StringComparison.OrdinalIgnoreCase))
        .ToHashSet(StringComparer.Ordinal);

    private async Task RollbackCreateAsync(HandoverRecord entity, CancellationToken ct)
    {
        db.ProjectDocuments.RemoveRange(db.ChangeTracker.Entries<ProjectDocument>()
            .Where(entry => entry.Entity.SourceEntityType == nameof(HandoverRecord)
                && entry.Entity.SourceRecordId == entity.Id)
            .Select(entry => entry.Entity));
        db.HandoverStatusHistory.RemoveRange(entity.StatusHistory);
        db.HandoverRecords.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<HandoverRecord> ApplyScope(
        IQueryable<HandoverRecord> query, int callerUserId, bool canSeeAll)
    {
        if (canSeeAll) return query;
        var teamProjectIds = ProjectAccessService.TeamProjects(db, callerUserId).Select(project => project.Id);
        return query.Where(row => teamProjectIds.Contains(row.OperationalProjectId));
    }

    private static IQueryable<HandoverRecord> ApplyFilters(
        IQueryable<HandoverRecord> query, HandoverRecordListParams parameters)
    {
        query = query.Where(row => (row.ArchivedAt != null) == parameters.Archived);
        if (parameters.OperationalProjectId.HasValue)
            query = query.Where(row => row.OperationalProjectId == parameters.OperationalProjectId.Value);
        if (parameters.DesignProjectId.HasValue)
            query = query.Where(row => row.DesignProjectId == parameters.DesignProjectId.Value);
        if (parameters.ResponsibleUserId.HasValue)
            query = query.Where(row => row.ResponsibleUserId == parameters.ResponsibleUserId.Value);
        if (parameters.PlannedFrom.HasValue)
            query = query.Where(row => row.PlannedHandoverDate >= parameters.PlannedFrom.Value);
        if (parameters.PlannedTo.HasValue)
            query = query.Where(row => row.PlannedHandoverDate <= parameters.PlannedTo.Value);
        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            var term = parameters.Search.Trim();
            query = query.Where(row => EF.Functions.Like(row.Title, $"%{term}%")
                || EF.Functions.Like(row.HandoverCode, $"%{term}%")
                || EF.Functions.Like(row.OperationalProject.Name, $"%{term}%")
                || EF.Functions.Like(row.OperationalProject.Code, $"%{term}%"));
        }
        return query;
    }

    private static IQueryable<HandoverRecord> ApplyStatus(IQueryable<HandoverRecord> query, string? status) =>
        Enum.TryParse<HandoverStatus>(status, true, out var value)
            ? query.Where(row => row.Status == value)
            : query;

    private static IOrderedQueryable<HandoverRecord> ApplySort(
        IQueryable<HandoverRecord> query, string? sortBy, string? sortDirection)
    {
        var desc = !string.Equals(sortDirection, "asc", StringComparison.OrdinalIgnoreCase);
        return (sortBy?.Trim().ToLowerInvariant(), desc) switch
        {
            ("code", false) => query.OrderBy(row => row.HandoverCode),
            ("code", true) => query.OrderByDescending(row => row.HandoverCode),
            ("title", false) => query.OrderBy(row => row.Title),
            ("title", true) => query.OrderByDescending(row => row.Title),
            ("project", false) => query.OrderBy(row => row.OperationalProject.Name),
            ("project", true) => query.OrderByDescending(row => row.OperationalProject.Name),
            ("status", false) => query.OrderBy(row => row.Status),
            ("status", true) => query.OrderByDescending(row => row.Status),
            ("updatedat", false) => query.OrderBy(row => row.UpdatedAt),
            ("updatedat", true) => query.OrderByDescending(row => row.UpdatedAt),
            (_, false) => query.OrderBy(row => row.PlannedHandoverDate),
            _ => query.OrderByDescending(row => row.PlannedHandoverDate),
        };
    }

    private async Task<HashSet<int>> GetReadyProjectIdsAsync(CancellationToken ct)
    {
        var projectIds = await db.HandoverRecords.AsNoTracking().Select(item => item.OperationalProjectId).Distinct().ToListAsync(ct);
        var readiness = await GetReadinessAsync(projectIds, ct);
        return readiness.Where(item => item.Value.IsReady).Select(item => item.Key).ToHashSet();
    }

    public async Task<HandoverReadinessResponse> GetProjectReadinessAsync(
        int operationalProjectId, CancellationToken ct = default) =>
        (await GetReadinessAsync([operationalProjectId], ct))[operationalProjectId];

    private async Task<Dictionary<int, HandoverReadinessResponse>> GetReadinessAsync(
        IEnumerable<int> projectIds,
        CancellationToken ct)
    {
        var ids = projectIds.Distinct().ToList();
        var requiredCategoryIds = await categoryService.GetRequiredCategoryIdsAsync();
        var result = ids.ToDictionary(id => id, _ => new HandoverReadinessResponse
        {
            RequiredAsBuiltCategories = requiredCategoryIds.Length,
        });
        if (ids.Count == 0) return result;

        // Q-16: one handover per Project, so it waits for the as-built, punch and acceptance records of every dossier.
        var approvedCategories = await db.AsBuiltDocuments.AsNoTracking()
            .Where(item => ids.Contains(item.OperationalProjectId)
                && item.RemovedAt == null
                && (item.Status == AsBuiltStatus.Approved || item.Status == AsBuiltStatus.Archived))
            .Select(item => new { item.OperationalProjectId, item.CategoryId })
            .Distinct().ToListAsync(ct);
        foreach (var group in approvedCategories.GroupBy(item => item.OperationalProjectId))
            result[group.Key].ApprovedRequiredAsBuiltCategories = group.Count(item => requiredCategoryIds.Contains(item.CategoryId));

        var unresolved = await db.PunchItems.AsNoTracking()
            .Where(item => item.ArchivedAt == null && ids.Contains(item.OperationalProjectId)
                && item.Status != PunchStatus.Verified && item.Status != PunchStatus.Cancelled)
            .GroupBy(item => item.OperationalProjectId)
            .Select(group => new { ProjectId = group.Key, Count = group.Count() })
            .ToListAsync(ct);
        foreach (var item in unresolved) result[item.ProjectId].UnresolvedPunchItems = item.Count;

        var acceptances = await db.AcceptanceRecords.AsNoTracking()
            .Where(item => ids.Contains(item.OperationalProjectId) && item.Status == AcceptanceStatus.Approved && item.ArchivedAt == null)
            .GroupBy(item => item.OperationalProjectId)
            .Select(group => new { ProjectId = group.Key, Count = group.Count() })
            .ToListAsync(ct);
        foreach (var item in acceptances) result[item.ProjectId].ApprovedAcceptanceRecords = item.Count;

        var requiredTemplates = await db.ProjectRequiredQaQcTemplates.AsNoTracking()
            .Where(x => ids.Contains(x.OperationalProjectId) && x.ApprovedAt != null)
            .Select(x => new
            {
                x.OperationalProjectId,
                x.TemplateCode,
                x.NotApplicableApprovedAt,
                x.QaQcTemplate.NameVi,
                x.QaQcTemplate.Name,
                x.QaQcTemplate.NameZh,
                x.QaQcTemplate.NameJa,
            })
            .ToListAsync(ct);
        var covered = await RequiredQaQcTemplates.CoveredAsync(db, ids, ct);
        foreach (var group in requiredTemplates.GroupBy(x => x.OperationalProjectId))
        {
            result[group.Key].HasRequiredTemplateList = true;
            result[group.Key].MissingRequiredTemplates = group
                .Where(x => x.NotApplicableApprovedAt == null && !covered.Contains((group.Key, x.TemplateCode)))
                .OrderBy(x => x.TemplateCode)
                .Select(x => new MissingTemplateResponse(x.TemplateCode, x.NameVi, x.Name, x.NameZh, x.NameJa))
                .ToList();
        }

        foreach (var item in result)
        {
            item.Value.IsReady = item.Value.MissingRequiredTemplates.Count == 0
                && item.Value.RequiredAsBuiltCategories > 0
                && item.Value.ApprovedRequiredAsBuiltCategories == item.Value.RequiredAsBuiltCategories
                && item.Value.UnresolvedPunchItems == 0
                && item.Value.ApprovedAcceptanceRecords > 0;
        }
        return result;
    }

    private async Task EnsureReadyAsync(HandoverRecord entity, CancellationToken ct)
    {
        var readiness = (await GetReadinessAsync([entity.OperationalProjectId], ct))[entity.OperationalProjectId];
        if (!entity.CommissioningCompleted)
            throw new HandoverRecordOperationException(
                "Chưa đánh dấu đã chạy thử liên động có tải, hoặc không áp dụng.", TrialRunRequiredCode);
        if (!entity.ChecklistCompleted)
            throw new HandoverRecordOperationException("Checklist bàn giao chưa hoàn tất.");
        // Only the trial run note is left of the record's own conditions.
        if (!MeetsOwnConditions(entity))
            throw new HandoverRecordOperationException(
                "Ghi kết quả chạy thử liên động có tải, hoặc lý do không áp dụng (ít nhất 3 ký tự).", TrialRunNoteRequiredCode);
        if (readiness.ApprovedAcceptanceRecords == 0)
            throw new HandoverRecordOperationException("Dự án chưa có biên bản nghiệm thu từng phần được duyệt.");
        if (readiness.UnresolvedPunchItems > 0)
            throw new HandoverRecordOperationException("Dự án còn lỗi tồn đọng chưa được xác minh.");
        if (readiness.RequiredAsBuiltCategories == 0)
            throw new HandoverRecordOperationException("Chưa cấu hình nhóm hồ sơ hoàn công bắt buộc. Vui lòng tạo danh mục trước khi bàn giao.");
        if (readiness.ApprovedRequiredAsBuiltCategories < readiness.RequiredAsBuiltCategories)
            throw new HandoverRecordOperationException("Hồ sơ hoàn công chưa đủ các nhóm tài liệu bắt buộc đã duyệt.");
        if (readiness.MissingRequiredTemplates.Count > 0)
            throw new HandoverRecordOperationException(
                $"Còn thiếu hồ sơ nghiệm thu đã duyệt cho mẫu bắt buộc: {string.Join(", ", readiness.MissingRequiredTemplates.Select(x => x.Code))}.",
                RequiredTemplatesMissingCode);
    }

    private static void EnsureTransitionAllowed(HandoverStatus from, HandoverStatus to)
    {
        var allowed = (from, to) switch
        {
            (HandoverStatus.Draft, HandoverStatus.ReadyForHandover) => true,
            (HandoverStatus.Draft, HandoverStatus.Cancelled) => true,
            (HandoverStatus.ReadyForHandover, HandoverStatus.Draft) => true,
            (HandoverStatus.ReadyForHandover, HandoverStatus.HandedOver) => true,
            (HandoverStatus.ReadyForHandover, HandoverStatus.Cancelled) => true,
            (HandoverStatus.ReadyForHandover, HandoverStatus.ReturnedByClient) => true,
            (HandoverStatus.ReturnedByClient, HandoverStatus.ReadyForHandover) => true,
            (HandoverStatus.ReturnedByClient, HandoverStatus.Cancelled) => true,
            (HandoverStatus.HandedOver, HandoverStatus.Reopened) => true,
            (HandoverStatus.Reopened, HandoverStatus.ReadyForHandover) => true,
            (HandoverStatus.Reopened, HandoverStatus.Cancelled) => true,
            _ => false,
        };
        if (!allowed)
            throw new HandoverRecordOperationException($"Không thể chuyển trạng thái từ '{from}' sang '{to}'.");
    }

    private static void ApplyTransition(
        HandoverRecord entity, HandoverStatus next, int userId, string? note, DateOnly today)
    {
        var previous = entity.Status;
        entity.Status = next;
        entity.ResolutionNote = TrimOrNull(note);
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = userId;
        if (next == HandoverStatus.ReadyForHandover)
        {
            entity.SubmittedAt = DateTime.UtcNow;
            entity.SubmittedByUserId = userId;
        }
        if (next == HandoverStatus.HandedOver)
        {
            entity.HandedOverAt = DateTime.UtcNow;
            entity.HandedOverByUserId = userId;
            entity.ActualHandoverDate = today;
        }
        if (next == HandoverStatus.Reopened)
        {
            entity.ReopenCount++;
            entity.ActualHandoverDate = null;
            entity.HandedOverAt = null;
            entity.HandedOverByUserId = null;
        }
        entity.StatusHistory.Add(NewHistory(previous, next, userId, note));
    }

    private static HandoverStatusHistory NewHistory(
        HandoverStatus? from, HandoverStatus to, int userId, string? note) => new()
        {
            FromStatus = from,
            ToStatus = to,
            ChangedByUserId = userId,
            Note = TrimOrNull(note),
        };

    private static void ValidateRequest(
        string? title,
        DateOnly plannedDate,
        string? description,
        string? location,
        string? commissioningNotes,
        List<HandoverChecklistItemRequest>? checklist,
        List<string>? documents,
        List<string>? signatories)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new HandoverRecordOperationException("Tiêu đề bàn giao là bắt buộc.");
        if (title.Trim().Length > 300)
            throw new HandoverRecordOperationException("Tiêu đề không được vượt quá 300 ký tự.");
        if (plannedDate == default)
            throw new HandoverRecordOperationException("Ngày bàn giao dự kiến là bắt buộc.");
        EnsureLength(description, 4000, "Mô tả");
        EnsureLength(location, 300, "Địa điểm");
        EnsureLength(commissioningNotes, 4000, "Ghi chú chạy thử");

        checklist ??= new();
        if (checklist.Count > 50 || checklist.Any(item => string.IsNullOrWhiteSpace(item.Name)))
            throw new HandoverRecordOperationException("Checklist gồm tối đa 50 mục có tên hợp lệ.");
        if (checklist.Any(item => item.Name.Trim().Length > 300 || item.Note?.Trim().Length > 1000))
            throw new HandoverRecordOperationException("Mục checklist hoặc ghi chú vượt quá độ dài cho phép.");
        if (checklist.GroupBy(item => item.Name.Trim(), StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
            throw new HandoverRecordOperationException("Checklist không được trùng tên mục.");
        if (JsonSerializer.Serialize(checklist).Length > 16000)
            throw new HandoverRecordOperationException("Checklist không được vượt quá 16,000 ký tự.");

        documents ??= new();
        if (documents.Count > 20 || documents.Any(item => string.IsNullOrWhiteSpace(item)
            || item.Trim().Length > 500 || !IsSafeDocumentUrl(item)))
            throw new HandoverRecordOperationException("Tài liệu gồm tối đa 20 đường dẫn bắt đầu bằng / hoặc URL HTTP(S).");
        if (JsonSerializer.Serialize(documents).Length > 4000)
            throw new HandoverRecordOperationException("Danh sách tài liệu không được vượt quá 4,000 ký tự.");

        signatories ??= new();
        if (signatories.Count > 20 || signatories.Any(item => string.IsNullOrWhiteSpace(item) || item.Trim().Length > 200))
            throw new HandoverRecordOperationException("Danh sách bên ký gồm tối đa 20 tên, mỗi tên tối đa 200 ký tự.");
        if (JsonSerializer.Serialize(signatories).Length > 5000)
            throw new HandoverRecordOperationException("Danh sách bên ký không được vượt quá 5,000 ký tự.");
    }

    private static void NormalizeCollections(CreateHandoverRecordRequest request)
    {
        request.ChecklistItems ??= [];
        request.Documents ??= [];
        request.Signatories ??= [];
    }

    private static void NormalizeCollections(UpdateHandoverRecordRequest request)
    {
        request.ChecklistItems ??= [];
        request.Documents ??= [];
        request.Signatories ??= [];
    }

    private static void ValidateTransitionNote(string? note) =>
        EnsureLength(note, 2000, "Ghi chú chuyển trạng thái");

    private async Task SaveWithConcurrencyAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            logger.LogWarning(exception, "Concurrent handover update rejected");
            throw new HandoverRecordConflictException("Hồ sơ đã được người khác cập nhật. Vui lòng tải lại trước khi thử lại.");
        }
    }

    private static bool IsSafeDocumentUrl(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith("/", StringComparison.Ordinal))
            return !trimmed.StartsWith("//", StringComparison.Ordinal)
                && !trimmed.StartsWith("/\\", StringComparison.Ordinal);
        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && !string.IsNullOrWhiteSpace(uri.Host);
    }

    private async Task EnsureUserAsync(int userId, CancellationToken ct)
    {
        if (!await db.Users.AsNoTracking().AnyAsync(user => user.Id == userId && user.IsActive, ct))
            throw new HandoverRecordOperationException($"Người phụ trách #{userId} không tồn tại hoặc đã ngừng hoạt động.");
    }

    private async Task<string> AllocateCodeAsync(CancellationToken ct)
    {
        var codes = await db.HandoverRecords.AsNoTracking().Select(item => item.HandoverCode).ToListAsync(ct);
        var next = codes.Select(code => int.TryParse(code.Replace("HO-", "", StringComparison.OrdinalIgnoreCase), out var value) ? value : 0)
            .DefaultIfEmpty().Max() + 1;
        return $"HO-{next:D4}";
    }

    private static bool IsChecklistComplete(List<HandoverChecklistItemRequest> items) =>
        items.Count > 0 && items.All(item => item.IsCompleted);

    private static void EnsureLength(string? value, int maxLength, string field)
    {
        if (value?.Trim().Length > maxLength)
            throw new HandoverRecordOperationException($"{field} không được vượt quá {maxLength:#,##0} ký tự.");
    }

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static List<string> DeserializeStrings(string json) =>
        JsonSerializer.Deserialize<List<string>>(json) ?? new();

    private static HandoverRecordResponse Map(HandoverRecord entity, HandoverReadinessResponse projectReadiness)
    {
        // Each row gets its own copy: the archived view can hold several handovers of one Project.
        var readiness = projectReadiness.Copy();
        readiness.CommissioningCompleted = entity.CommissioningCompleted;
        readiness.ChecklistCompleted = entity.ChecklistCompleted;
        readiness.IsReady = readiness.IsReady && MeetsOwnConditions(entity);
        return new HandoverRecordResponse
        {
            ArchivedAt = entity.ArchivedAt,
            ArchivedByName = entity.ArchivedBy?.FullName,
            ArchiveReason = entity.ArchiveReason,
            RestoreUntil = entity.RestoreUntil,
            Id = entity.Id,
            OperationalProjectId = entity.OperationalProjectId,
            OperationalProjectCode = entity.OperationalProject?.Code,
            OperationalProjectName = entity.OperationalProject?.Name,
            ProjectManagerUserId = entity.OperationalProject?.ProjectManagerUserId,
            DesignProjectId = entity.DesignProjectId,
            DesignProjectName = entity.DesignProject?.Name ?? string.Empty,
            HandoverCode = entity.HandoverCode,
            Title = entity.Title,
            Description = entity.Description,
            PlannedHandoverDate = entity.PlannedHandoverDate,
            ActualHandoverDate = entity.ActualHandoverDate,
            Location = entity.Location,
            ResponsibleUserId = entity.ResponsibleUserId,
            ResponsibleUserName = entity.ResponsibleUser.FullName ?? string.Empty,
            CommissioningCompleted = entity.CommissioningCompleted,
            CommissioningNotes = entity.CommissioningNotes,
            ChecklistItems = JsonSerializer.Deserialize<List<HandoverChecklistItemResponse>>(entity.ChecklistItems) ?? new(),
            Documents = DeserializeStrings(entity.Documents),
            Signatories = DeserializeStrings(entity.Signatories),
            ResolutionNote = entity.ResolutionNote,
            Status = entity.Status.ToString(),
            Readiness = readiness,
            StatusHistory = entity.StatusHistory.OrderByDescending(item => item.ChangedAt).Select(item => new HandoverStatusHistoryResponse
            {
                FromStatus = item.FromStatus?.ToString(),
                ToStatus = item.ToStatus.ToString(),
                Note = item.Note,
                ChangedByUserId = item.ChangedByUserId,
                ChangedByName = item.ChangedByUser.FullName ?? string.Empty,
                ChangedAt = item.ChangedAt,
            }).ToList(),
            SubmittedAt = entity.SubmittedAt,
            SubmittedByName = entity.SubmittedBy?.FullName,
            HandedOverAt = entity.HandedOverAt,
            HandedOverByName = entity.HandedOverBy?.FullName,
            ReopenCount = entity.ReopenCount,
            CreatedAt = entity.CreatedAt,
            CreatedByUserId = entity.CreatedByUserId,
            UpdatedAt = entity.UpdatedAt,
        };
    }
}
