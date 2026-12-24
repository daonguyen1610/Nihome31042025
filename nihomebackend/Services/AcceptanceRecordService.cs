using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

using NihomeBackend.Services.GoogleDrive;

namespace NihomeBackend.Services;

/// <summary>
/// Implementation of the M4 partial acceptance workflow (NIH-143).
/// Owns state machine, code allocation and roll-ups; approval is
/// permission-guarded at the controller so the service exposes two
/// entry points (<see cref="TransitionAsync"/> for non-approval
/// transitions and <see cref="ApproveAsync"/> for the approve gate).
/// </summary>
public class AcceptanceRecordService(
    AppDbContext db,
    ILogger<AcceptanceRecordService> logger,
    IBusinessDocumentStorageService? documentStorage = null,
    IProjectDocumentStagingService? projectDocuments = null,
    IGoogleDriveSettingsStore? driveSettings = null,
    ILockedRecordPdfService? lockedPdfs = null) : IAcceptanceRecordService
{
    private const int MaxPageSize = 200;
    private const int MaxDocuments = 20;

    // --------------------------------------------------------------------
    //  Read paths
    // --------------------------------------------------------------------

    public async Task<AcceptanceRecordListResponse> ListAsync(
        AcceptanceRecordListParams p, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var page = p.Page < 1 ? 1 : p.Page;
        var pageSize = Math.Clamp(p.PageSize <= 0 ? 20 : p.PageSize, 1, MaxPageSize);

        var q = ApplyScope(db.AcceptanceRecords.AsNoTracking(), callerUserId, canSeeAll)
            .Include(a => a.OperationalProject)
            .Include(a => a.DesignProject)
            .Include(a => a.ConstructionTask)
            .Include(a => a.SubmittedBy)
            .Include(a => a.ApprovedBy)
            .Include(a => a.RejectedBy)
            .Include(a => a.ArchivedBy)
            .Where(a => (a.ArchivedAt != null) == p.Archived)
            .AsQueryable();

        if (p.OperationalProjectId.HasValue) q = q.Where(a => a.OperationalProjectId == p.OperationalProjectId.Value);
        if (p.DesignProjectId.HasValue) q = q.Where(a => a.DesignProjectId == p.DesignProjectId.Value);
        if (p.ConstructionTaskId.HasValue) q = q.Where(a => a.ConstructionTaskId == p.ConstructionTaskId.Value);
        if (p.ResponsibleUserId.HasValue)
        {
            // Owner decision 2026-12-08: creator, submitter, linked task owner and the Project PM.
            var responsibleUserId = p.ResponsibleUserId.Value;
            q = q.Where(a => a.CreatedByUserId == responsibleUserId
                          || a.SubmittedByUserId == responsibleUserId
                          || a.OperationalProject.ProjectManagerUserId == responsibleUserId
                          || (a.ConstructionTask != null && a.ConstructionTask.OwnerUserId == responsibleUserId));
        }
        if (p.AcceptanceFrom.HasValue) q = q.Where(a => a.AcceptanceDate >= p.AcceptanceFrom.Value);
        if (p.AcceptanceTo.HasValue) q = q.Where(a => a.AcceptanceDate <= p.AcceptanceTo.Value);

        if (!string.IsNullOrWhiteSpace(p.Status))
        {
            var statuses = p.Status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Enum.TryParse<AcceptanceStatus>(s, true, out var v) ? (AcceptanceStatus?)v : null)
                .Where(v => v.HasValue)
                .Select(v => v!.Value)
                .ToList();
            if (statuses.Count > 0) q = q.Where(a => statuses.Contains(a.Status));
        }

        if (!string.IsNullOrWhiteSpace(p.Search))
        {
            var term = p.Search.Trim();
            q = q.Where(a => EF.Functions.Like(a.Title, $"%{term}%")
                          || EF.Functions.Like(a.AcceptanceCode, $"%{term}%")
                          || (a.Location != null && EF.Functions.Like(a.Location, $"%{term}%")));
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (p.OpenOnly)
        {
            q = q.Where(a => a.Status == AcceptanceStatus.Draft
                          || a.Status == AcceptanceStatus.Submitted
                          || a.Status == AcceptanceStatus.Rejected);
        }
        if (p.OverdueOnly)
        {
            q = q.Where(a => a.AcceptanceDate < today
                          && (a.Status == AcceptanceStatus.Draft || a.Status == AcceptanceStatus.Submitted));
        }

        var total = await q.CountAsync(ct);

        var ordered = ApplySort(q, p.SortBy, p.SortDirection);
        var rows = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        // Per-status + overdue roll-up in the same project scope so the
        // stat tiles stay aligned with the current filter.
        var scope = ApplyScope(db.AcceptanceRecords.AsNoTracking(), callerUserId, canSeeAll)
            .Where(a => (a.ArchivedAt != null) == p.Archived);
        if (p.OperationalProjectId.HasValue) scope = scope.Where(a => a.OperationalProjectId == p.OperationalProjectId.Value);
        if (p.DesignProjectId.HasValue) scope = scope.Where(a => a.DesignProjectId == p.DesignProjectId.Value);
        if (p.ConstructionTaskId.HasValue) scope = scope.Where(a => a.ConstructionTaskId == p.ConstructionTaskId.Value);

        var statusCounts = await scope
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status.ToString(), x => x.Count, ct);

        var overdueCount = await scope.CountAsync(a => a.AcceptanceDate < today
            && (a.Status == AcceptanceStatus.Draft || a.Status == AcceptanceStatus.Submitted), ct);

        return new AcceptanceRecordListResponse
        {
            Items = rows.Select(r => Map(r, today)).ToList(),
            Total = total,
            Page = page,
            PageSize = pageSize,
            StatusCounts = statusCounts,
            OverdueCount = overdueCount,
        };
    }

    public async Task<AcceptanceRecordResponse?> GetAsync(
        int id, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var entity = await ApplyScope(db.AcceptanceRecords.AsNoTracking(), callerUserId, canSeeAll)
            .Include(a => a.OperationalProject)
            .Include(a => a.DesignProject)
            .Include(a => a.ConstructionTask)
            .Include(a => a.SubmittedBy)
            .Include(a => a.ApprovedBy)
            .Include(a => a.RejectedBy)
            .Include(a => a.ArchivedBy)
            .FirstOrDefaultAsync(a => a.Id == id, ct);
        return entity is null ? null : Map(entity, DateOnly.FromDateTime(DateTime.UtcNow));
    }

    // --------------------------------------------------------------------
    //  Write paths
    // --------------------------------------------------------------------

    public async Task<AcceptanceRecordResponse> CreateAsync(
        CreateAcceptanceRecordRequest request, int callerUserId, bool canSeeAll = true, CancellationToken ct = default)
    {
        ValidateRequest(request.Title, request.AcceptanceDate, request.Description, request.Location,
            request.Participants, request.Findings, request.Documents);
        var title = request.Title.Trim();

        var dossier = await ConstructionProjectKey.FindDossierAsync(db, request.DesignProjectId, ct);
        var operationalProjectId = await ConstructionProjectKey.ResolveAsync(db, request.OperationalProjectId, dossier, ct);
        if (request.ConstructionTaskId.HasValue)
        {
            var taskProjectId = await db.ConstructionTasks
                .Where(t => t.Id == request.ConstructionTaskId.Value)
                .Select(t => (int?)t.OperationalProjectId)
                .FirstOrDefaultAsync(ct)
                ?? throw new AcceptanceRecordOperationException($"Hạng mục #{request.ConstructionTaskId} không tồn tại.");
            if (taskProjectId != operationalProjectId)
            {
                throw new AcceptanceRecordOperationException("Hạng mục không thuộc dự án đã chọn.");
            }
        }
        // Owner decision 2026-12-08: any active team member with acceptance manage may create.
        await ConstructionProjectKey.RequireTeamMemberAsync(db, callerUserId, operationalProjectId, canSeeAll, ct);

        var code = await AllocateCodeAsync(operationalProjectId, ct);

        var entity = new AcceptanceRecord
        {
            DesignProjectId = request.DesignProjectId,
            OperationalProjectId = operationalProjectId,
            AcceptanceCode = code,
            Title = title,
            Description = TrimOrNull(request.Description),
            ConstructionTaskId = request.ConstructionTaskId,
            AcceptanceDate = request.AcceptanceDate,
            Location = TrimOrNull(request.Location),
            Participants = TrimOrNull(request.Participants),
            Findings = TrimOrNull(request.Findings),
            Documents = TrimOrNull(request.Documents),
            Status = AcceptanceStatus.Draft,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        try
        {
            db.AcceptanceRecords.Add(entity);
            await db.SaveChangesAsync(ct);
            await StageDocumentDiffAsync(entity, [], DeserializeDocuments(entity.Documents), callerUserId, ct);
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException exception) when (SequentialCodes.IsUniqueViolation(exception))
        {
            if (transaction is not null) await transaction.RollbackAsync(CancellationToken.None);
            else await RollbackCreateAsync(entity, CancellationToken.None);
            throw new ConstructionCodeConflictException();
        }
        catch
        {
            if (transaction is not null) await transaction.RollbackAsync(CancellationToken.None);
            else await RollbackCreateAsync(entity, CancellationToken.None);
            throw;
        }
        logger.LogInformation("AcceptanceRecord {Id} ({Code}) created on project {ProjectId}",
            entity.Id, entity.AcceptanceCode, entity.OperationalProjectId);
        return (await GetAsync(entity.Id, callerUserId, true, ct))!;
    }

    public async Task<AcceptanceRecordResponse?> UpdateAsync(
        int id, UpdateAcceptanceRecordRequest request, int callerUserId, bool canSeeAll = true, CancellationToken ct = default)
    {
        var entity = await ApplyScope(db.AcceptanceRecords, callerUserId, canSeeAll)
            .FirstOrDefaultAsync(a => a.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.ArchivedAt);

        if (entity.Status is AcceptanceStatus.Approved or AcceptanceStatus.Cancelled)
        {
            throw new AcceptanceRecordOperationException(
                $"Không thể chỉnh sửa biên bản đã ở trạng thái '{entity.Status}'.");
        }

        ValidateRequest(request.Title, request.AcceptanceDate, request.Description, request.Location,
            request.Participants, request.Findings, request.Documents);
        var title = request.Title.Trim();

        if (request.ConstructionTaskId.HasValue)
        {
            var taskProject = await db.ConstructionTasks
                .Where(t => t.Id == request.ConstructionTaskId.Value)
                .Select(t => (int?)t.OperationalProjectId)
                .FirstOrDefaultAsync(ct);
            if (taskProject is null)
            {
                throw new AcceptanceRecordOperationException($"Hạng mục #{request.ConstructionTaskId} không tồn tại.");
            }
            if (taskProject.Value != entity.OperationalProjectId)
            {
                throw new AcceptanceRecordOperationException("Hạng mục không thuộc dự án của biên bản.");
            }
        }

        var previousDocuments = DeserializeDocuments(entity.Documents);
        entity.Title = title;
        entity.Description = TrimOrNull(request.Description);
        entity.ConstructionTaskId = request.ConstructionTaskId;
        entity.AcceptanceDate = request.AcceptanceDate;
        entity.Location = TrimOrNull(request.Location);
        entity.Participants = TrimOrNull(request.Participants);
        entity.Findings = TrimOrNull(request.Findings);
        if (request.Documents is not null) entity.Documents = TrimOrNull(request.Documents);
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await StageDocumentDiffAsync(entity, previousDocuments, DeserializeDocuments(entity.Documents), callerUserId, ct);
        await db.SaveChangesAsync(ct);
        DeleteRemovedDocuments(previousDocuments, DeserializeDocuments(entity.Documents));
        return await GetAsync(id, callerUserId, true, ct);
    }

    public async Task<AcceptanceRecordResponse?> TransitionAsync(
        int id, TransitionAcceptanceStatusRequest request, int callerUserId, bool canSeeAll = true,
        bool canApprove = false, CancellationToken ct = default)
    {
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var entity = await ApplyScope(db.AcceptanceRecords, callerUserId, canSeeAll)
            .FirstOrDefaultAsync(a => a.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.ArchivedAt);

        if (!Enum.TryParse<AcceptanceStatus>(request.Status, true, out var next))
        {
            throw new AcceptanceRecordOperationException($"Trạng thái '{request.Status}' không hợp lệ.");
        }
        if (next == AcceptanceStatus.Approved)
        {
            throw new AcceptanceRecordOperationException(
                "Sử dụng endpoint /approve — thao tác duyệt cần quyền construction.acceptance.approve.");
        }

        EnsureTransitionAllowed(entity.Status, next);
        if (next == AcceptanceStatus.Rejected) EnsureNotOwnRecord(entity, callerUserId);
        if (entity.Status == AcceptanceStatus.Approved)
            await RecordArchiving.EnsureEvidenceMayLeaveApprovedAsync(db, entity.OperationalProjectId, canApprove, ct);

        var previous = entity.Status;
        ApplyTransition(entity, next, callerUserId, request.ResolutionNote);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        logger.LogInformation("AcceptanceRecord {Id} transitioned {From} -> {To}",
            id, previous, next);
        return await GetAsync(id, callerUserId, true, ct);
    }

    public async Task<AcceptanceRecordResponse?> ApproveAsync(
        int id, TransitionAcceptanceStatusRequest request, int callerUserId, bool canSeeAll = true, CancellationToken ct = default)
    {
        // Serializable: an edit must not slip between reading the record and locking it, or the PDF shows old content.
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var entity = await ApplyScope(db.AcceptanceRecords, callerUserId, canSeeAll)
            .FirstOrDefaultAsync(a => a.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.ArchivedAt);

        EnsureTransitionAllowed(entity.Status, AcceptanceStatus.Approved);
        EnsureNotOwnRecord(entity, callerUserId);
        ApplyTransition(entity, AcceptanceStatus.Approved, callerUserId, request.ResolutionNote);
        using var pdf = lockedPdfs is null ? null : await lockedPdfs.StageAsync(entity, callerUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, CancellationToken.None);
        if (transaction is not null) await transaction.CommitAsync(CancellationToken.None);
        pdf?.Keep();
        logger.LogInformation("AcceptanceRecord {Id} approved by user {UserId}", id, callerUserId);
        return await GetAsync(id, callerUserId, true, ct);
    }

    public async Task<bool> ArchiveAsync(
        int id, string reason, int callerUserId, bool canSeeAll, bool canApprove, CancellationToken ct = default)
    {
        var text = RecordArchiving.RequireReason(reason);
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var entity = await ApplyScope(db.AcceptanceRecords, callerUserId, canSeeAll)
            .FirstOrDefaultAsync(a => a.Id == id, ct);
        if (entity is null) return false;
        await ArchiveRowAsync(entity, text, callerUserId, canApprove, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<BulkArchiveRecordsResponse> BulkArchiveAsync(
        IReadOnlyList<int> ids, string reason, int callerUserId, bool canSeeAll, bool canApprove,
        CancellationToken ct = default)
    {
        var distinct = (ids ?? []).Distinct().ToList();
        if (distinct.Count == 0)
            throw new AcceptanceRecordOperationException("Danh sách biên bản cần lưu trữ là bắt buộc.");
        if (distinct.Count > RecordArchiving.MaxBulk)
            throw new AcceptanceRecordOperationException($"Chỉ lưu trữ tối đa {RecordArchiving.MaxBulk} biên bản mỗi lần.");
        var text = RecordArchiving.RequireReason(reason);

        var response = new BulkArchiveRecordsResponse { Requested = distinct.Count };
        foreach (var id in distinct)
        {
            try
            {
                if (await ArchiveAsync(id, text, callerUserId, canSeeAll, canApprove, ct)) response.ArchivedIds.Add(id);
                else response.Failures.Add(new() { Id = id, Message = $"Biên bản #{id} không tồn tại." });
            }
            catch (RecordArchiveException ex)
            {
                response.Failures.Add(new() { Id = id, Message = ex.Message, Code = ex.Code });
            }
            catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException)
            {
                // A racing edit or a deadlock fails this row only; the earlier rows are saved and still get logged.
                db.ChangeTracker.Clear();
                logger.LogWarning(ex, "AcceptanceRecord {Id} was not archived in a bulk run", id);
                response.Failures.Add(new()
                {
                    Id = id,
                    Message = "Hồ sơ vừa bị thay đổi nên chưa lưu trữ được. Hãy thử lại.",
                    Code = RecordArchiving.BulkConflictCode,
                });
            }
        }
        return response;
    }

    public async Task<AcceptanceRecordResponse?> RestoreAsync(
        int id, int callerUserId, bool canSeeAll, bool canApprove, CancellationToken ct = default)
    {
        var entity = await ApplyScope(db.AcceptanceRecords, callerUserId, canSeeAll)
            .FirstOrDefaultAsync(a => a.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureRestorable(entity.ArchivedAt, entity.RestoreUntil);
        RecordArchiving.EnsureApprover(IsEvidence(entity), canApprove);

        entity.ArchivedAt = null;
        entity.ArchivedByUserId = null;
        entity.ArchiveReason = null;
        entity.RestoreUntil = null;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerUserId;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("AcceptanceRecord {Id} restored by user {UserId}", id, callerUserId);
        return await GetAsync(id, callerUserId, true, ct);
    }

    public async Task<DeletionImpactResponse?> GetDeletionImpactAsync(
        int id, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var entity = await ApplyScope(db.AcceptanceRecords.AsNoTracking(), callerUserId, canSeeAll)
            .FirstOrDefaultAsync(a => a.Id == id, ct);
        return entity is null ? null : await ImpactAsync(entity, ct);
    }

    public async Task<bool> PurgeAsync(
        int id, ConfirmDeletionRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var entity = await ApplyScope(db.AcceptanceRecords, callerUserId, canSeeAll)
            .FirstOrDefaultAsync(a => a.Id == id, ct);
        if (entity is null) return false;
        RecordArchiving.EnsureConfirmed(await ImpactAsync(entity, ct), request.PlanToken, request.Confirmation);

        var documents = DeserializeDocuments(entity.Documents);
        await StageDocumentDiffAsync(entity, documents, [], callerUserId, ct);
        var deletePdfs = lockedPdfs is null
            ? null
            : await lockedPdfs.StageDeleteAsync(nameof(AcceptanceRecord), id, callerUserId, ct);
        db.EntityTranslations.RemoveRange(await db.EntityTranslations
            .Where(x => x.EntityType == EntityTypes.AcceptanceRecord && x.EntityId == id).ToListAsync(ct));
        db.AcceptanceRecords.Remove(entity);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        DeleteRemovedDocuments(documents, []);
        deletePdfs?.Invoke();
        logger.LogInformation("AcceptanceRecord {Id} permanently deleted by user {UserId}", id, callerUserId);
        return true;
    }

    private async Task ArchiveRowAsync(
        AcceptanceRecord entity, string reason, int callerUserId, bool canApprove, CancellationToken ct)
    {
        RecordArchiving.EnsureNotYetArchived(entity.ArchivedAt);
        RecordArchiving.EnsureApprover(IsEvidence(entity), canApprove);
        if (entity.Status == AcceptanceStatus.Approved)
            await RecordArchiving.EnsureNotGateEvidenceAsync(db, entity.OperationalProjectId, ct);

        var (archivedAt, restoreUntil) = await RecordArchiving.WindowAsync(db, ct);
        entity.ArchivedAt = archivedAt;
        entity.ArchivedByUserId = callerUserId;
        entity.ArchiveReason = reason;
        entity.RestoreUntil = restoreUntil;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("AcceptanceRecord {Id} archived by user {UserId}", entity.Id, callerUserId);
    }

    private static bool IsEvidence(AcceptanceRecord entity) =>
        entity.Status is AcceptanceStatus.Submitted or AcceptanceStatus.Approved;

    private async Task<DeletionImpactResponse> ImpactAsync(AcceptanceRecord entity, CancellationToken ct)
    {
        RecordArchiving.EnsureArchived(entity.ArchivedAt);
        var pdfs = await LockedRecordPdfs.PathsAsync(db, nameof(AcceptanceRecord), entity.Id, ct);
        var impact = await DeletionImpactPlanner.ForConstructionRecordAsync(db, "construction.acceptanceRecord",
            EntityTypes.AcceptanceRecord, entity.Id, entity.AcceptanceCode,
            [.. DeserializeDocuments(entity.Documents), .. pdfs], 0, driveSettings, ct);
        return RecordArchiving.Stamp(impact, entity.ArchivedAt, entity.Status.ToString());
    }

    // --------------------------------------------------------------------
    //  Helpers
    // --------------------------------------------------------------------

    private static List<string> DeserializeDocuments(string? documents)
    {
        if (string.IsNullOrWhiteSpace(documents)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<string>>(documents) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private void DeleteRemovedDocuments(IEnumerable<string> previous, IEnumerable<string> current)
    {
        var retained = current.ToHashSet(StringComparer.Ordinal);
        foreach (var path in previous.Where(path => !retained.Contains(path)))
            documentStorage?.Delete(path, BusinessDocumentArea.Acceptance);
    }

    // The Project owns the Drive folder; the source dossier, when there is one, only names the contract.
    private async Task StageDocumentDiffAsync(AcceptanceRecord entity,
        IEnumerable<string> previous, IEnumerable<string> current, int? userId, CancellationToken ct)
    {
        if (projectDocuments is null) return;
        var oldPaths = ManagedPaths(previous);
        var newPaths = ManagedPaths(current);
        foreach (var path in oldPaths.Except(newPaths, StringComparer.Ordinal))
            await projectDocuments.StageExistingManagedFileDeleteAsync(entity.OperationalProjectId,
                ProjectDocumentSourceModule.Acceptance, nameof(AcceptanceRecord), "documents",
                entity.Id, path, userId, ct);
        var added = newPaths.Except(oldPaths, StringComparer.Ordinal).ToList();
        if (added.Count == 0) return;
        var (customerId, contractId) = await ConstructionProjectKey.DocumentOwnersAsync(db,
            entity.OperationalProjectId, entity.DesignProjectId, ct);
        foreach (var path in added)
            await projectDocuments.StageExistingManagedFileAsync(entity.OperationalProjectId,
                ProjectDocumentCategory.ConstructionAcceptance, ProjectDocumentSourceModule.Acceptance,
                nameof(AcceptanceRecord), "documents", entity.Id, path, Path.GetFileName(path),
                customerId, contractId, userId, ct);
    }

    private static HashSet<string> ManagedPaths(IEnumerable<string> paths) => paths
        .Select(path => path.Trim())
        .Where(path => path.StartsWith("/files/business-documents/acceptance/", StringComparison.OrdinalIgnoreCase))
        .ToHashSet(StringComparer.Ordinal);

    private async Task RollbackCreateAsync(AcceptanceRecord entity, CancellationToken ct)
    {
        db.ProjectDocuments.RemoveRange(db.ChangeTracker.Entries<ProjectDocument>()
            .Where(entry => entry.Entity.SourceEntityType == nameof(AcceptanceRecord)
                && entry.Entity.SourceRecordId == entity.Id)
            .Select(entry => entry.Entity));
        db.AcceptanceRecords.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    // The approval matrix keeps the reviewer apart from the person who drafted or submitted the record.
    private static void EnsureNotOwnRecord(AcceptanceRecord entity, int callerUserId)
    {
        if (callerUserId == entity.CreatedByUserId || callerUserId == entity.SubmittedByUserId)
        {
            throw new AcceptanceRecordOperationException(
                "Người lập hoặc người gửi biên bản không tự duyệt hay từ chối được. Nhờ PM khác hoặc Phòng CM xem xét.",
                "ACCEPTANCE_SELF_REVIEW");
        }
    }

    private IQueryable<AcceptanceRecord> ApplyScope(
        IQueryable<AcceptanceRecord> query, int callerUserId, bool canSeeAll)
    {
        if (canSeeAll) return query;
        var teamProjectIds = ProjectAccessService.TeamProjects(db, callerUserId).Select(project => project.Id);
        return query.Where(a => teamProjectIds.Contains(a.OperationalProjectId));
    }

    private static IOrderedQueryable<AcceptanceRecord> ApplySort(
        IQueryable<AcceptanceRecord> query, string? sortBy, string? sortDirection)
    {
        var descending = !string.Equals(sortDirection, "asc", StringComparison.OrdinalIgnoreCase);
        return (sortBy?.Trim().ToLowerInvariant(), descending) switch
        {
            ("code", false) => query.OrderBy(a => a.AcceptanceCode),
            ("code", true) => query.OrderByDescending(a => a.AcceptanceCode),
            ("title", false) => query.OrderBy(a => a.Title),
            ("title", true) => query.OrderByDescending(a => a.Title),
            ("project", false) => query.OrderBy(a => a.OperationalProject.Name),
            ("project", true) => query.OrderByDescending(a => a.OperationalProject.Name),
            ("status", false) => query.OrderBy(a => a.Status),
            ("status", true) => query.OrderByDescending(a => a.Status),
            ("updatedat", false) => query.OrderBy(a => a.UpdatedAt),
            ("updatedat", true) => query.OrderByDescending(a => a.UpdatedAt),
            (_, false) => query.OrderBy(a => a.AcceptanceDate).ThenBy(a => a.AcceptanceCode),
            _ => query.OrderByDescending(a => a.AcceptanceDate).ThenBy(a => a.AcceptanceCode),
        };
    }

    private static void ValidateRequest(
        string? title, DateOnly acceptanceDate, string? description, string? location,
        string? participants, string? findings, string? documents)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new AcceptanceRecordOperationException("Tiêu đề biên bản nghiệm thu là bắt buộc.");
        if (title.Trim().Length > 300)
            throw new AcceptanceRecordOperationException("Tiêu đề không được vượt quá 300 ký tự.");
        if (acceptanceDate == default)
            throw new AcceptanceRecordOperationException("Ngày nghiệm thu là bắt buộc.");
        EnsureMaxLength(description, 4000, "Mô tả");
        EnsureMaxLength(location, 200, "Địa điểm");
        EnsureMaxLength(participants, 1000, "Thành phần tham gia");
        EnsureMaxLength(findings, 4000, "Ghi nhận");
        ValidateDocuments(documents);
    }

    private static void EnsureMaxLength(string? value, int maxLength, string field)
    {
        if (value?.Trim().Length > maxLength)
            throw new AcceptanceRecordOperationException($"{field} không được vượt quá {maxLength:#,##0} ký tự.");
    }

    private static void ValidateDocuments(string? documents)
    {
        if (string.IsNullOrWhiteSpace(documents)) return;
        if (documents.Length > 4000)
            throw new AcceptanceRecordOperationException("Danh sách tài liệu không được vượt quá 4,000 ký tự.");
        try
        {
            var paths = JsonSerializer.Deserialize<List<string>>(documents);
            if (paths is null || paths.Count > MaxDocuments || paths.Any(string.IsNullOrWhiteSpace))
                throw new JsonException();
            if (paths.Any(path => path.Trim().Length > 500))
                throw new AcceptanceRecordOperationException("Mỗi đường dẫn tài liệu không được vượt quá 500 ký tự.");
            if (paths.Any(path => !IsSafeDocumentUrl(path)))
                throw new AcceptanceRecordOperationException(
                    "Đường dẫn tài liệu phải bắt đầu bằng / hoặc là URL HTTP(S) tuyệt đối.");
        }
        catch (AcceptanceRecordOperationException)
        {
            throw;
        }
        catch (JsonException)
        {
            throw new AcceptanceRecordOperationException(
                $"Tài liệu phải là mảng JSON gồm tối đa {MaxDocuments} đường dẫn hợp lệ.");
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

    private async Task<string> AllocateCodeAsync(int projectId, CancellationToken ct)
    {
        var codes = await db.AcceptanceRecords
            .Where(a => a.OperationalProjectId == projectId)
            .Select(a => a.AcceptanceCode)
            .ToListAsync(ct);
        var maxSeq = codes
            .Select(c =>
            {
                var idx = c.LastIndexOf('-');
                if (idx < 0 || idx == c.Length - 1) return 0;
                return int.TryParse(c[(idx + 1)..], out var n) ? n : 0;
            })
            .DefaultIfEmpty(0)
            .Max();
        return $"A-{maxSeq + 1:D3}";
    }

    /// <summary>
    /// State machine table. Anything not listed here is rejected as an
    /// invalid transition.
    ///
    ///   Draft      -> Submitted, Cancelled
    ///   Submitted  -> Approved, Rejected, Cancelled, Draft (recall)
    ///   Rejected   -> Draft (revision), Cancelled
    ///   Approved   -> Cancelled  (only path out — reopens as a new record)
    ///   Cancelled  -> (terminal)
    /// </summary>
    private static void EnsureTransitionAllowed(AcceptanceStatus from, AcceptanceStatus to)
    {
        if (from == to)
        {
            throw new AcceptanceRecordOperationException(
                $"Trạng thái đã là '{from}'.");
        }

        var allowed = from switch
        {
            AcceptanceStatus.Draft => to is AcceptanceStatus.Submitted or AcceptanceStatus.Cancelled,
            AcceptanceStatus.Submitted => to is AcceptanceStatus.Approved or AcceptanceStatus.Rejected
                                              or AcceptanceStatus.Cancelled or AcceptanceStatus.Draft,
            AcceptanceStatus.Rejected => to is AcceptanceStatus.Draft or AcceptanceStatus.Cancelled,
            AcceptanceStatus.Approved => to is AcceptanceStatus.Cancelled,
            AcceptanceStatus.Cancelled => false,
            _ => false,
        };
        if (!allowed)
        {
            throw new AcceptanceRecordOperationException(
                $"Không thể chuyển '{from}' sang '{to}'.");
        }
    }

    private static void ApplyTransition(AcceptanceRecord entity, AcceptanceStatus next, int userId, string? note)
    {
        var now = DateTime.UtcNow;

        // Reset per-transition metadata so a re-submit doesn't carry over
        // the old approve/reject signatures.
        switch (next)
        {
            case AcceptanceStatus.Submitted:
                entity.SubmittedAt = now;
                entity.SubmittedByUserId = userId;
                entity.RejectedAt = null;
                entity.RejectedByUserId = null;
                break;
            case AcceptanceStatus.Approved:
                entity.ApprovedAt = now;
                entity.ApprovedByUserId = userId;
                break;
            case AcceptanceStatus.Rejected:
                entity.RejectedAt = now;
                entity.RejectedByUserId = userId;
                break;
            case AcceptanceStatus.Draft when entity.Status == AcceptanceStatus.Rejected:
                // Rejected -> Draft is the 'revise' branch.
                entity.RevisionCount += 1;
                break;
        }

        if (!string.IsNullOrWhiteSpace(note))
        {
            entity.ResolutionNote = note.Trim();
        }
        entity.Status = next;
        entity.UpdatedByUserId = userId;
        entity.UpdatedAt = now;
    }

    private static AcceptanceRecordResponse Map(AcceptanceRecord entity, DateOnly today)
    {
        var isOverdue = entity.AcceptanceDate < today
            && (entity.Status == AcceptanceStatus.Draft || entity.Status == AcceptanceStatus.Submitted);
        return new AcceptanceRecordResponse
        {
            Id = entity.Id,
            OperationalProjectId = entity.OperationalProjectId,
            OperationalProjectCode = entity.OperationalProject?.Code,
            OperationalProjectName = entity.OperationalProject?.Name,
            DesignProjectId = entity.DesignProjectId,
            DesignProjectName = entity.DesignProject?.Name ?? string.Empty,
            AcceptanceCode = entity.AcceptanceCode,
            Title = entity.Title,
            Description = entity.Description,
            ConstructionTaskId = entity.ConstructionTaskId,
            ConstructionTaskName = entity.ConstructionTask?.Name,
            AcceptanceDate = entity.AcceptanceDate,
            Location = entity.Location,
            Participants = entity.Participants,
            Findings = entity.Findings,
            ResolutionNote = entity.ResolutionNote,
            Documents = entity.Documents,
            Status = entity.Status.ToString(),
            IsOverdue = isOverdue,
            RevisionCount = entity.RevisionCount,
            SubmittedAt = entity.SubmittedAt,
            SubmittedByUserId = entity.SubmittedByUserId,
            SubmittedByName = entity.SubmittedBy?.FullName,
            ApprovedAt = entity.ApprovedAt,
            ApprovedByUserId = entity.ApprovedByUserId,
            ApprovedByName = entity.ApprovedBy?.FullName,
            RejectedAt = entity.RejectedAt,
            RejectedByUserId = entity.RejectedByUserId,
            RejectedByName = entity.RejectedBy?.FullName,
            CreatedAt = entity.CreatedAt,
            CreatedByUserId = entity.CreatedByUserId,
            UpdatedAt = entity.UpdatedAt,
            ArchivedAt = entity.ArchivedAt,
            ArchivedByName = entity.ArchivedBy?.FullName,
            ArchiveReason = entity.ArchiveReason,
            RestoreUntil = entity.RestoreUntil,
            UpdatedByUserId = entity.UpdatedByUserId,
        };
    }

    private static string? TrimOrNull(string? value)
    {
        if (value is null) return null;
        var trimmed = value.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }
}
