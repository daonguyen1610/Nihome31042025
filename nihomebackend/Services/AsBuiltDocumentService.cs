using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

using NihomeBackend.Services.GoogleDrive;

namespace NihomeBackend.Services;

/// <summary>
/// Implementation of the M4 as-built dossier workflow (NIH-145).
/// State machine, category-aware completeness roll-up, and bulk delete.
/// </summary>
public class AsBuiltDocumentService(
    AppDbContext db,
    ILogger<AsBuiltDocumentService> logger,
    AsBuiltDocumentCategoryService categoryService,
    IBusinessDocumentStorageService? documentStorage = null,
    IProjectDocumentStagingService? projectDocuments = null,
    IGoogleDriveSettingsStore? driveSettings = null) : IAsBuiltDocumentService
{
    private const int MaxPageSize = 200;

    // --------------------------------------------------------------------
    //  Read paths
    // --------------------------------------------------------------------

    public async Task<AsBuiltDocumentListResponse> ListAsync(AsBuiltDocumentListParams p, CancellationToken ct = default,
        int? scopeUserId = null)
    {
        var page = p.Page < 1 ? 1 : p.Page;
        var pageSize = Math.Clamp(p.PageSize <= 0 ? 20 : p.PageSize, 1, MaxPageSize);
        var filtered = BuildFilteredQuery(p, scopeUserId);
        // Quick views show what each would hold, so count before applying the chosen one.
        var statusCounts = await filtered
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status.ToString(), x => x.Count, ct);
        var q = ApplyStatus(filtered, p.Status);

        var total = await q.CountAsync(ct);

        var rows = await ApplySort(q, p)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        // Roll-ups on the project-scoped set (ignoring paging and filters).
        var all = ApplyScope(db.AsBuiltDocuments.AsNoTracking(), scopeUserId);
        if (p.OperationalProjectId.HasValue) all = all.Where(a => a.OperationalProjectId == p.OperationalProjectId.Value);
        if (p.DesignProjectId.HasValue) all = all.Where(a => a.DesignProjectId == p.DesignProjectId.Value);
        var scope = all.Where(a => (a.RemovedAt != null) == p.Archived);

        var categoryCounts = await scope
            .Include(a => a.Category)
            .GroupBy(a => a.Category.Code)
            .Select(g => new { CategoryCode = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CategoryCode, x => x.Count, ct);

        // Completeness only makes sense when we're looking at one project.
        var completedRequired = 0;
        var requiredCategoryIds = await categoryService.GetRequiredCategoryIdsAsync();
        if (p.OperationalProjectId.HasValue || p.DesignProjectId.HasValue)
        {
            // Completeness always describes the active documents, also in the archived view.
            var approvedCatIds = await all
                .Where(a => a.RemovedAt == null)
                .Where(a => a.Status == AsBuiltStatus.Approved || a.Status == AsBuiltStatus.Archived)
                .Select(a => a.CategoryId)
                .Distinct()
                .ToListAsync(ct);
            completedRequired = requiredCategoryIds.Count(approvedCatIds.Contains);
        }

        return new AsBuiltDocumentListResponse
        {
            Items = rows.Select(Map).ToList(),
            Total = total,
            Page = page,
            PageSize = pageSize,
            StatusCounts = statusCounts,
            CategoryCounts = categoryCounts,
            CompletedRequiredCategories = completedRequired,
            TotalRequiredCategories = requiredCategoryIds.Length,
        };
    }

    public async Task<List<AsBuiltDocumentResponse>> ExportAsync(
        AsBuiltDocumentListParams p,
        CancellationToken ct = default,
        int? scopeUserId = null)
    {
        var rows = await ApplySort(ApplyStatus(BuildFilteredQuery(p, scopeUserId), p.Status), p).ToListAsync(ct);
        return rows.Select(Map).ToList();
    }

    public async Task<AsBuiltDocumentResponse?> GetAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.AsBuiltDocuments
            .AsNoTracking()
            .Include(a => a.OperationalProject)
            .Include(a => a.DesignProject)
            .Include(a => a.Category)
            .Include(a => a.SubmittedBy)
            .Include(a => a.ApprovedBy)
            .Include(a => a.RemovedBy)
            .FirstOrDefaultAsync(a => a.Id == id, ct);
        return entity is null ? null : Map(entity);
    }

    // --------------------------------------------------------------------
    //  Write paths
    // --------------------------------------------------------------------

    public async Task<AsBuiltDocumentResponse> CreateAsync(CreateAsBuiltDocumentRequest request, int callerUserId, CancellationToken ct = default)
    {
        var title = (request.Title ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(title))
        {
            throw new AsBuiltDocumentOperationException("Tiêu đề tài liệu là bắt buộc.");
        }

        var categoryId = await ResolveCategoryIdAsync(request.Category);

        var dossier = await ConstructionProjectKey.FindDossierAsync(db, request.DesignProjectId, ct);
        var operationalProjectId = await ConstructionProjectKey.ResolveAsync(db, request.OperationalProjectId, dossier, ct);
        await EnsureUniqueTitleAsync(operationalProjectId, title, null, ct);

        var code = await AllocateCodeAsync(operationalProjectId, ct);

        var entity = new AsBuiltDocument
        {
            DesignProjectId = request.DesignProjectId,
            OperationalProjectId = operationalProjectId,
            DocumentCode = code,
            Title = title,
            Description = TrimOrNull(request.Description),
            CategoryId = categoryId,
            FileUrl = TrimOrNull(request.FileUrl),
            Note = TrimOrNull(request.Note),
            Status = AsBuiltStatus.Draft,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        try
        {
            db.AsBuiltDocuments.Add(entity);
            await db.SaveChangesAsync(ct);
            await StageFileDiffAsync(entity, null, entity.FileUrl, callerUserId, ct);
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
        logger.LogInformation("AsBuiltDocument {Id} ({Code}) created on project {ProjectId}",
            entity.Id, entity.DocumentCode, entity.OperationalProjectId);
        return (await GetAsync(entity.Id, ct))!;
    }

    public async Task<AsBuiltDocumentResponse?> UpdateAsync(int id, UpdateAsBuiltDocumentRequest request, int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.AsBuiltDocuments.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.RemovedAt);

        if (entity.Status is AsBuiltStatus.Approved or AsBuiltStatus.Archived or AsBuiltStatus.Cancelled)
        {
            throw new AsBuiltDocumentOperationException(
                $"Không thể chỉnh sửa tài liệu ở trạng thái '{entity.Status}'.");
        }

        var title = (request.Title ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(title))
        {
            throw new AsBuiltDocumentOperationException("Tiêu đề tài liệu là bắt buộc.");
        }

        var categoryId = await ResolveCategoryIdAsync(request.Category, entity.CategoryId);

        // Only a changed title is checked, so two documents with one title from dossiers merged by Q-16 stay editable.
        if (!string.Equals(entity.Title, title, StringComparison.OrdinalIgnoreCase))
            await EnsureUniqueTitleAsync(entity.OperationalProjectId, title, entity.Id, ct);

        var previousFileUrl = entity.FileUrl;
        entity.Title = title;
        entity.CategoryId = categoryId;
        entity.Description = TrimOrNull(request.Description);
        entity.FileUrl = TrimOrNull(request.FileUrl);
        entity.Note = TrimOrNull(request.Note);
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await StageFileDiffAsync(entity, previousFileUrl, entity.FileUrl, callerUserId, ct);
        await db.SaveChangesAsync(ct);
        if (!string.Equals(previousFileUrl, entity.FileUrl, StringComparison.Ordinal))
            documentStorage?.Delete(previousFileUrl, BusinessDocumentArea.AsBuilt);
        return await GetAsync(id, ct);
    }

    public async Task<AsBuiltDocumentResponse?> TransitionAsync(int id, TransitionAsBuiltStatusRequest request, int callerUserId,
        bool canApprove = false, CancellationToken ct = default)
    {
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var entity = await db.AsBuiltDocuments.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.RemovedAt);

        if (!Enum.TryParse<AsBuiltStatus>(request.Status, true, out var next))
        {
            throw new AsBuiltDocumentOperationException($"Trạng thái '{request.Status}' không hợp lệ.");
        }
        if (next == AsBuiltStatus.Approved)
        {
            throw new AsBuiltDocumentOperationException(
                "Dùng POST /approve để duyệt tài liệu — thao tác cần quyền construction.asbuilt.approve.");
        }

        EnsureTransitionAllowed(entity.Status, next);
        // Locking (Archived) keeps the document as evidence; reopening or cancelling does not.
        if (entity.Status == AsBuiltStatus.Approved && next != AsBuiltStatus.Archived)
            await RecordArchiving.EnsureEvidenceMayLeaveApprovedAsync(db, entity.OperationalProjectId, canApprove, ct);
        ApplyTransition(entity, next, callerUserId, request.Note);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        logger.LogInformation("AsBuiltDocument {Id} transitioned -> {To}", id, next);
        return await GetAsync(id, ct);
    }

    public async Task<AsBuiltDocumentResponse?> ApproveAsync(int id, TransitionAsBuiltStatusRequest request, int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.AsBuiltDocuments.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureActive(entity.RemovedAt);

        EnsureTransitionAllowed(entity.Status, AsBuiltStatus.Approved);
        ApplyTransition(entity, AsBuiltStatus.Approved, callerUserId, request.Note);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("AsBuiltDocument {Id} approved by user {UserId}", id, callerUserId);
        return await GetAsync(id, ct);
    }

    public async Task<bool> ArchiveAsync(
        int id, string reason, int callerUserId, bool canApprove, CancellationToken ct = default)
    {
        var text = RecordArchiving.RequireReason(reason);
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var entity = await db.AsBuiltDocuments.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (entity is null) return false;
        RecordArchiving.EnsureNotYetArchived(entity.RemovedAt);
        if (entity.Status == AsBuiltStatus.Archived)
            throw new AsBuiltDocumentOperationException(
                $"Tài liệu {entity.DocumentCode} đã khóa nên không lưu trữ được.", ConstructionProjectKey.RecordLockedCode);
        RecordArchiving.EnsureApprover(IsEvidence(entity), canApprove);
        if (entity.Status == AsBuiltStatus.Approved)
            await RecordArchiving.EnsureNotGateEvidenceAsync(db, entity.OperationalProjectId, ct);

        var (archivedAt, restoreUntil) = await RecordArchiving.WindowAsync(db, ct);
        entity.RemovedAt = archivedAt;
        entity.RemovedByUserId = callerUserId;
        entity.RemoveReason = text;
        entity.RestoreUntil = restoreUntil;
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        logger.LogInformation("AsBuiltDocument {Id} archived by user {UserId}", id, callerUserId);
        return true;
    }

    public async Task<BulkArchiveRecordsResponse> BulkArchiveAsync(
        IReadOnlyList<int> ids, string reason, int callerUserId, bool canApprove, CancellationToken ct = default)
    {
        var distinct = (ids ?? []).Distinct().ToList();
        if (distinct.Count == 0)
            throw new AsBuiltDocumentOperationException("Danh sách tài liệu cần lưu trữ là bắt buộc.");
        if (distinct.Count > RecordArchiving.MaxBulk)
            throw new AsBuiltDocumentOperationException($"Chỉ lưu trữ tối đa {RecordArchiving.MaxBulk} tài liệu mỗi lần.");
        var text = RecordArchiving.RequireReason(reason);

        var response = new BulkArchiveRecordsResponse { Requested = distinct.Count };
        foreach (var id in distinct)
        {
            try
            {
                if (await ArchiveAsync(id, text, callerUserId, canApprove, ct)) response.ArchivedIds.Add(id);
                else response.Failures.Add(new() { Id = id, Message = $"Tài liệu #{id} không tồn tại." });
            }
            catch (RecordArchiveException ex)
            {
                response.Failures.Add(new() { Id = id, Message = ex.Message, Code = ex.Code });
            }
            catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException)
            {
                // A racing edit or a deadlock fails this row only; the earlier rows are saved and still get logged.
                db.ChangeTracker.Clear();
                logger.LogWarning(ex, "AsBuiltDocument {Id} was not archived in a bulk run", id);
                response.Failures.Add(new()
                {
                    Id = id,
                    Message = "Hồ sơ vừa bị thay đổi nên chưa lưu trữ được. Hãy thử lại.",
                    Code = RecordArchiving.BulkConflictCode,
                });
            }
            catch (AsBuiltDocumentOperationException ex)
            {
                response.Failures.Add(new() { Id = id, Message = ex.Message, Code = ex.Code });
            }
        }
        return response;
    }

    public async Task<AsBuiltDocumentResponse?> RestoreAsync(
        int id, int callerUserId, bool canApprove, CancellationToken ct = default)
    {
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var entity = await db.AsBuiltDocuments.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (entity is null) return null;
        RecordArchiving.EnsureRestorable(entity.RemovedAt, entity.RestoreUntil);
        RecordArchiving.EnsureApprover(IsEvidence(entity), canApprove);
        if (await TitleTakenAsync(entity.OperationalProjectId, entity.Title, entity.Id, ct))
            throw new RecordArchiveException(
                $"Đã có tài liệu đang dùng trùng tiêu đề '{entity.Title}'. Hãy đổi tên tài liệu đó rồi khôi phục.",
                "RECORD_TITLE_TAKEN", StatusCodes.Status409Conflict);

        entity.RemovedAt = null;
        entity.RemovedByUserId = null;
        entity.RemoveReason = null;
        entity.RestoreUntil = null;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerUserId;
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        logger.LogInformation("AsBuiltDocument {Id} restored by user {UserId}", id, callerUserId);
        return await GetAsync(id, ct);
    }

    public async Task<DeletionImpactResponse?> GetDeletionImpactAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.AsBuiltDocuments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        return entity is null ? null : await ImpactAsync(entity, ct);
    }

    public async Task<bool> PurgeAsync(int id, ConfirmDeletionRequest request, int callerUserId, CancellationToken ct = default)
    {
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var entity = await db.AsBuiltDocuments.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (entity is null) return false;
        RecordArchiving.EnsureConfirmed(await ImpactAsync(entity, ct), request.PlanToken, request.Confirmation);

        var fileUrl = entity.FileUrl;
        await StageFileDiffAsync(entity, fileUrl, null, callerUserId, ct);
        db.EntityTranslations.RemoveRange(await db.EntityTranslations
            .Where(x => x.EntityType == EntityTypes.AsBuiltDocument && x.EntityId == id).ToListAsync(ct));
        db.AsBuiltDocuments.Remove(entity);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        documentStorage?.Delete(fileUrl, BusinessDocumentArea.AsBuilt);
        logger.LogInformation("AsBuiltDocument {Id} permanently deleted by user {UserId}", id, callerUserId);
        return true;
    }

    private static bool IsEvidence(AsBuiltDocument entity) =>
        entity.Status is AsBuiltStatus.Submitted or AsBuiltStatus.Approved;

    private async Task<DeletionImpactResponse> ImpactAsync(AsBuiltDocument entity, CancellationToken ct)
    {
        RecordArchiving.EnsureArchived(entity.RemovedAt);
        var impact = await DeletionImpactPlanner.ForConstructionRecordAsync(db, "construction.asBuiltDocument",
            EntityTypes.AsBuiltDocument, entity.Id, entity.DocumentCode,
            string.IsNullOrWhiteSpace(entity.FileUrl) ? [] : [entity.FileUrl], 0, driveSettings, ct);
        return RecordArchiving.Stamp(impact, entity.RemovedAt, entity.Status.ToString());
    }

    // --------------------------------------------------------------------
    //  Helpers
    // --------------------------------------------------------------------

    private async Task StageFileDiffAsync(AsBuiltDocument entity,
        string? previous, string? current, int? userId, CancellationToken ct)
    {
        if (projectDocuments is null) return;
        var oldPath = ManagedPath(previous);
        var newPath = ManagedPath(current);
        if (oldPath is not null && !string.Equals(oldPath, newPath, StringComparison.Ordinal))
            await projectDocuments.StageExistingManagedFileDeleteAsync(entity.OperationalProjectId,
                ProjectDocumentSourceModule.Acceptance, nameof(AsBuiltDocument), "file",
                entity.Id, oldPath, userId, ct);
        if (newPath is not null && !string.Equals(oldPath, newPath, StringComparison.Ordinal))
        {
            var (customerId, contractId) = await ConstructionProjectKey.DocumentOwnersAsync(db,
                entity.OperationalProjectId, entity.DesignProjectId, ct);
            await projectDocuments.StageExistingManagedFileAsync(entity.OperationalProjectId,
                ProjectDocumentCategory.Handover, ProjectDocumentSourceModule.Acceptance,
                nameof(AsBuiltDocument), "file", entity.Id, newPath, Path.GetFileName(newPath),
                customerId, contractId, userId, ct);
        }
    }

    private static string? ManagedPath(string? path)
    {
        var value = path?.Trim();
        return value?.StartsWith("/files/business-documents/as-built/", StringComparison.OrdinalIgnoreCase) == true
            ? value
            : null;
    }

    private async Task RollbackCreateAsync(AsBuiltDocument entity, CancellationToken ct)
    {
        db.ProjectDocuments.RemoveRange(db.ChangeTracker.Entries<ProjectDocument>()
            .Where(entry => entry.Entity.SourceEntityType == nameof(AsBuiltDocument)
                && entry.Entity.SourceRecordId == entity.Id)
            .Select(entry => entry.Entity));
        db.AsBuiltDocuments.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<AsBuiltDocument> ApplyScope(IQueryable<AsBuiltDocument> query, int? scopeUserId)
    {
        if (scopeUserId is not { } userId) return query;
        var teamProjectIds = ProjectAccessService.TeamProjects(db, userId).Select(project => project.Id);
        return query.Where(a => teamProjectIds.Contains(a.OperationalProjectId));
    }

    private IQueryable<AsBuiltDocument> BuildFilteredQuery(AsBuiltDocumentListParams p, int? scopeUserId)
    {
        var query = ApplyScope(db.AsBuiltDocuments, scopeUserId)
            .AsNoTracking()
            .Include(a => a.OperationalProject)
            .Include(a => a.DesignProject)
            .Include(a => a.Category)
            .Include(a => a.SubmittedBy)
            .Include(a => a.ApprovedBy)
            .Include(a => a.RemovedBy)
            .Where(a => (a.RemovedAt != null) == p.Archived)
            .AsQueryable();

        if (p.OperationalProjectId.HasValue) query = query.Where(a => a.OperationalProjectId == p.OperationalProjectId.Value);
        if (p.DesignProjectId.HasValue)
        {
            query = query.Where(a => a.DesignProjectId == p.DesignProjectId.Value);
        }

        if (!string.IsNullOrWhiteSpace(p.Category))
        {
            var categoryCodes = p.Category
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            if (categoryCodes.Count > 0) query = query.Where(a => categoryCodes.Contains(a.Category.Code));
        }

        if (!string.IsNullOrWhiteSpace(p.Search))
        {
            var term = p.Search.Trim();
            query = query.Where(a => EF.Functions.Like(a.Title, $"%{term}%")
                                  || EF.Functions.Like(a.DocumentCode, $"%{term}%"));
        }

        if (p.OpenOnly)
        {
            query = query.Where(a => a.Status == AsBuiltStatus.Draft || a.Status == AsBuiltStatus.Submitted);
        }

        return query;
    }

    /// <summary>The status view, kept apart so the list can count every status before narrowing to one.</summary>
    private static IQueryable<AsBuiltDocument> ApplyStatus(IQueryable<AsBuiltDocument> query, string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return query;
        var statuses = status
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => Enum.TryParse<AsBuiltStatus>(value, true, out var parsed)
                ? (AsBuiltStatus?)parsed
                : null)
            .Where(value => value.HasValue)
            .Select(value => value!.Value)
            .ToList();
        return statuses.Count > 0 ? query.Where(a => statuses.Contains(a.Status)) : query;
    }

    private static IOrderedQueryable<AsBuiltDocument> ApplySort(
        IQueryable<AsBuiltDocument> query,
        AsBuiltDocumentListParams p)
    {
        var descending = string.Equals(p.SortDirection, "desc", StringComparison.OrdinalIgnoreCase);
        return (p.SortBy?.Trim().ToLowerInvariant(), descending) switch
        {
            ("code", true) => query.OrderByDescending(a => a.DocumentCode).ThenByDescending(a => a.Id),
            ("code", false) => query.OrderBy(a => a.DocumentCode).ThenBy(a => a.Id),
            ("title", true) => query.OrderByDescending(a => a.Title).ThenByDescending(a => a.Id),
            ("title", false) => query.OrderBy(a => a.Title).ThenBy(a => a.Id),
            ("project", true) => query.OrderByDescending(a => a.OperationalProject.Name).ThenByDescending(a => a.Id),
            ("project", false) => query.OrderBy(a => a.OperationalProject.Name).ThenBy(a => a.Id),
            ("status", true) => query.OrderByDescending(a => a.Status).ThenByDescending(a => a.Id),
            ("status", false) => query.OrderBy(a => a.Status).ThenBy(a => a.Id),
            ("updatedat", true) => query.OrderByDescending(a => a.UpdatedAt).ThenByDescending(a => a.Id),
            ("updatedat", false) => query.OrderBy(a => a.UpdatedAt).ThenBy(a => a.Id),
            (_, true) => query.OrderByDescending(a => a.Category).ThenByDescending(a => a.DocumentCode),
            _ => query.OrderBy(a => a.Category).ThenBy(a => a.DocumentCode),
        };
    }

    private async Task EnsureUniqueTitleAsync(
        int projectId,
        string title,
        int? excludedId,
        CancellationToken ct)
    {
        if (await TitleTakenAsync(projectId, title, excludedId, ct))
        {
            throw new AsBuiltDocumentOperationException(
                $"Tiêu đề tài liệu '{title}' đã tồn tại trong dự án.");
        }
    }

    // An archived document keeps its code but frees its title.
    private Task<bool> TitleTakenAsync(int projectId, string title, int? excludedId, CancellationToken ct)
    {
        var normalizedTitle = title.ToLower();
        return db.AsBuiltDocuments.AnyAsync(
            document => document.OperationalProjectId == projectId
                && document.RemovedAt == null
                && document.Title.ToLower() == normalizedTitle
                && (!excludedId.HasValue || document.Id != excludedId.Value),
            ct);
    }

    private async Task<string> AllocateCodeAsync(int projectId, CancellationToken ct)
    {
        var codes = await db.AsBuiltDocuments
            .Where(a => a.OperationalProjectId == projectId)
            .Select(a => a.DocumentCode)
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
        return $"AB-{maxSeq + 1:D3}";
    }

    /// <summary>
    /// State machine allowances:
    ///   Draft      → Submitted, Cancelled
    ///   Submitted  → Approved, Draft (revise), Cancelled
    ///   Approved   → Archived, Draft (revise), Cancelled
    ///   Archived   → (terminal)
    ///   Cancelled  → Draft (restore)
    /// </summary>
    private static void EnsureTransitionAllowed(AsBuiltStatus from, AsBuiltStatus to)
    {
        if (from == to)
        {
            throw new AsBuiltDocumentOperationException($"Trạng thái đã là '{from}'.");
        }
        var allowed = from switch
        {
            AsBuiltStatus.Draft => to is AsBuiltStatus.Submitted or AsBuiltStatus.Cancelled,
            AsBuiltStatus.Submitted => to is AsBuiltStatus.Approved or AsBuiltStatus.Draft or AsBuiltStatus.Cancelled,
            AsBuiltStatus.Approved => to is AsBuiltStatus.Archived or AsBuiltStatus.Draft or AsBuiltStatus.Cancelled,
            AsBuiltStatus.Archived => false,
            AsBuiltStatus.Cancelled => to is AsBuiltStatus.Draft,
            _ => false,
        };
        if (!allowed)
        {
            throw new AsBuiltDocumentOperationException($"Không thể chuyển '{from}' sang '{to}'.");
        }
    }

    private static void ApplyTransition(AsBuiltDocument entity, AsBuiltStatus next, int userId, string? note)
    {
        var now = DateTime.UtcNow;
        switch (next)
        {
            case AsBuiltStatus.Submitted:
                entity.SubmittedAt = now;
                entity.SubmittedByUserId = userId;
                break;
            case AsBuiltStatus.Approved:
                entity.ApprovedAt = now;
                entity.ApprovedByUserId = userId;
                break;
            case AsBuiltStatus.Archived:
                entity.ArchivedAt = now;
                break;
            case AsBuiltStatus.Draft when entity.Status == AsBuiltStatus.Approved:
                // Revised back from Approved — clear the approval signature so
                // the completeness roll-up drops this doc until it's re-approved.
                entity.ApprovedAt = null;
                entity.ApprovedByUserId = null;
                break;
        }
        if (!string.IsNullOrWhiteSpace(note))
        {
            entity.Note = note.Trim();
        }
        entity.Status = next;
        entity.UpdatedByUserId = userId;
        entity.UpdatedAt = now;
    }

    private static AsBuiltDocumentResponse Map(AsBuiltDocument e) => new()
    {
        RemovedAt = e.RemovedAt,
        RemovedByName = e.RemovedBy?.FullName,
        RemoveReason = e.RemoveReason,
        RestoreUntil = e.RestoreUntil,
        Id = e.Id,
        OperationalProjectId = e.OperationalProjectId,
        OperationalProjectCode = e.OperationalProject?.Code,
        OperationalProjectName = e.OperationalProject?.Name,
        DesignProjectId = e.DesignProjectId,
        DesignProjectName = e.DesignProject?.Name ?? string.Empty,
        DocumentCode = e.DocumentCode,
        Title = e.Title,
        CategoryId = e.CategoryId,
        Category = e.Category?.Code ?? string.Empty,
        CategoryName = e.Category?.Name ?? string.Empty,
        Description = e.Description,
        FileUrl = e.FileUrl,
        Status = e.Status.ToString(),
        Note = e.Note,
        SubmittedAt = e.SubmittedAt,
        SubmittedByUserId = e.SubmittedByUserId,
        SubmittedByName = e.SubmittedBy?.FullName,
        ApprovedAt = e.ApprovedAt,
        ApprovedByUserId = e.ApprovedByUserId,
        ApprovedByName = e.ApprovedBy?.FullName,
        ArchivedAt = e.ArchivedAt,
        CreatedAt = e.CreatedAt,
        CreatedByUserId = e.CreatedByUserId,
        UpdatedAt = e.UpdatedAt,
        UpdatedByUserId = e.UpdatedByUserId,
    };

    private static string? TrimOrNull(string? value)
    {
        if (value is null) return null;
        var trimmed = value.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    private async Task<int> ResolveCategoryIdAsync(string? categoryCode, int? allowedInactiveCategoryId = null)
    {
        try
        {
            return await categoryService.ResolveCategoryIdAsync(null, categoryCode, allowedInactiveCategoryId);
        }
        catch (InvalidOperationException exception)
        {
            throw new AsBuiltDocumentOperationException(exception.Message);
        }
    }
}
