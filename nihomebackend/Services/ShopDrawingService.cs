using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// M2 Shop Drawing service (NIH-116 slice 1) — see
/// <see cref="IShopDrawingService"/>.
/// </summary>
public class ShopDrawingService(
    AppDbContext db,
    ILogger<ShopDrawingService> logger,
    IProjectDocumentStagingService projectDocuments,
    IWebHostEnvironment? env = null,
    IDrawingRevisionService? revisions = null) : IShopDrawingService
{
    private readonly string _contentRoot = env?.ContentRootPath ?? Directory.GetCurrentDirectory();
    private const int MaxPageSize = 200;
    private const int MaxBulkDelete = 100;
    private const string DisciplineCategory = "design_discipline";

    /// <summary>Human-friendly prefixes used when auto-generating <c>DrawingCode</c>.</summary>
    private static readonly Dictionary<string, string> CodePrefix = new(StringComparer.OrdinalIgnoreCase)
    {
        ["architecture"] = "KT-SD",
        ["structure"] = "KC-SD",
        ["mep"] = "MEP-SD",
        ["interior"] = "NT-SD",
    };

    public async Task<ShopDrawingListResponse> ListAsync(
        ShopDrawingListParams p,
        CancellationToken ct = default,
        IReadOnlySet<string>? accessibleDisciplines = null)
    {
        var page = p.Page < 1 ? 1 : p.Page;
        var pageSize = Math.Clamp(p.PageSize <= 0 ? 50 : p.PageSize, 1, MaxPageSize);

        var q = db.ShopDrawings
            .AsNoTracking()
            .Include(d => d.DesignProject)
            .Include(d => d.Owner)
            .AsQueryable();

        if (p.DesignProjectId.HasValue) q = q.Where(d => d.DesignProjectId == p.DesignProjectId.Value);
        if (accessibleDisciplines is not null)
        {
            var accessibleCodes = accessibleDisciplines.ToList();
            q = q.Where(d => accessibleCodes.Contains(d.DisciplineCode));
        }
        if (!string.IsNullOrWhiteSpace(p.DisciplineCode))
        {
            var code = p.DisciplineCode.Trim();
            q = q.Where(d => d.DisciplineCode == code);
        }
        if (!string.IsNullOrWhiteSpace(p.ConstructionItem))
        {
            var term = p.ConstructionItem.Trim();
            q = q.Where(d => EF.Functions.Like(d.ConstructionItem, $"%{term}%"));
        }
        if (!string.IsNullOrWhiteSpace(p.Status))
        {
            var statuses = p.Status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Enum.TryParse<ShopDrawingStatus>(s, true, out var v) ? (ShopDrawingStatus?)v : null)
                .Where(v => v.HasValue)
                .Select(v => v!.Value)
                .ToList();
            if (statuses.Count > 0) q = q.Where(d => statuses.Contains(d.Status));
        }
        if (!string.IsNullOrWhiteSpace(p.Search))
        {
            var term = p.Search.Trim();
            q = q.Where(d => EF.Functions.Like(d.Title, $"%{term}%")
                          || EF.Functions.Like(d.DrawingCode, $"%{term}%")
                          || EF.Functions.Like(d.ConstructionItem, $"%{term}%"));
        }

        var total = await q.CountAsync(ct);
        var rows = await q
            .OrderBy(d => d.DisciplineCode)
            .ThenBy(d => d.ConstructionItem)
            .ThenBy(d => d.DrawingCode)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var disciplineCodes = rows.Select(r => r.DisciplineCode).Distinct().ToList();
        var labelByCode = disciplineCodes.Count == 0
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : await db.MasterDataOptions.AsNoTracking()
                .Where(m => m.Category == DisciplineCategory && disciplineCodes.Contains(m.Code))
                .ToDictionaryAsync(m => m.Code, m => m.Name, StringComparer.OrdinalIgnoreCase, ct);

        // Per-status roll-up computed against the same scope (project +
        // discipline filter) so the header pills line up with the visible
        // list even when pagination is in play.
        var statusScope = db.ShopDrawings.AsNoTracking();
        if (p.DesignProjectId.HasValue) statusScope = statusScope.Where(d => d.DesignProjectId == p.DesignProjectId.Value);
        if (accessibleDisciplines is not null)
        {
            var accessibleStatusCodes = accessibleDisciplines.ToList();
            statusScope = statusScope.Where(d => accessibleStatusCodes.Contains(d.DisciplineCode));
        }
        if (!string.IsNullOrWhiteSpace(p.DisciplineCode))
        {
            var code = p.DisciplineCode.Trim();
            statusScope = statusScope.Where(d => d.DisciplineCode == code);
        }
        var statusCounts = await statusScope
            .GroupBy(d => d.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status.ToString(), x => x.Count, ct);

        return new ShopDrawingListResponse
        {
            Total = total,
            Page = page,
            PageSize = pageSize,
            Items = rows.Select(r => Map(r, labelByCode)).ToList(),
            StatusCounts = statusCounts,
        };
    }

    public async Task<ShopDrawingResponse?> GetAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.ShopDrawings
            .AsNoTracking()
            .Include(d => d.DesignProject)
            .Include(d => d.Owner)
            .FirstOrDefaultAsync(d => d.Id == id, ct);
        if (entity is null) return null;

        var label = await db.MasterDataOptions.AsNoTracking()
            .Where(m => m.Category == DisciplineCategory && m.Code == entity.DisciplineCode)
            .Select(m => m.Name)
            .FirstOrDefaultAsync(ct);
        var lookup = label is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [entity.DisciplineCode] = label };
        return Map(entity, lookup);
    }

    public async Task<ShopDrawingResponse> CreateAsync(CreateShopDrawingRequest request, int callerUserId, CancellationToken ct = default)
    {
        var title = (request.Title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ShopDrawingOperationException("Tên bản vẽ là bắt buộc.");
        }

        var discipline = (request.DisciplineCode ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(discipline))
        {
            throw new ShopDrawingOperationException("Bộ môn là bắt buộc.");
        }

        var constructionItem = (request.ConstructionItem ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(constructionItem))
        {
            throw new ShopDrawingOperationException("Hạng mục thi công là bắt buộc.");
        }

        var project = await db.DesignProjects.FirstOrDefaultAsync(dp => dp.Id == request.DesignProjectId, ct);
        if (project is null)
        {
            throw new ShopDrawingOperationException($"Dự án #{request.DesignProjectId} không tồn tại.");
        }

        // Guard: only create Shop Drawings while the parent project is
        // actually at the Shop Drawing stage. Otherwise the drawing list
        // would grow retroactively while the workflow is closed.
        if (project.CurrentStage != DesignProjectStage.ShopDrawing)
        {
            throw new ShopDrawingOperationException(
                "Chỉ tạo được bản vẽ Thiết kế chi tiết khi dự án đang ở giai đoạn Thiết kế chi tiết.");
        }

        var disciplineExists = await db.MasterDataOptions
            .AnyAsync(m => m.Category == DisciplineCategory && m.Code == discipline && m.IsActive, ct);
        if (!disciplineExists)
        {
            throw new ShopDrawingOperationException($"Bộ môn '{discipline}' không hợp lệ.");
        }

        if (request.OwnerUserId.HasValue &&
            !await DesignTeamMembership.ContainsActiveUserAsync(db, request.DesignProjectId, request.OwnerUserId.Value, ct))
        {
            throw new ShopDrawingOperationException("Người phụ trách phải là thành viên đang hiệu lực trong đội ngũ Hợp đồng Thiết kế.");
        }

        var code = await AllocateDrawingCodeAsync(request.DesignProjectId, discipline, ct);

        var entity = new ShopDrawing
        {
            DesignProjectId = request.DesignProjectId,
            DisciplineCode = discipline,
            ConstructionItem = constructionItem,
            DrawingCode = code,
            Title = title,
            Description = TrimOrNull(request.Description),
            OwnerUserId = request.OwnerUserId,
            Note = TrimOrNull(request.Note),
            Status = ShopDrawingStatus.Drafting,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        db.ShopDrawings.Add(entity);
        await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "ShopDrawing {Id} ({Code}) created for project {ProjectId} by user {UserId}",
            entity.Id, entity.DrawingCode, request.DesignProjectId, callerUserId);
        return (await GetAsync(entity.Id, ct))!;
    }

    public async Task<ShopDrawingResponse?> UpdateAsync(int id, UpdateShopDrawingRequest request,
        int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.ShopDrawings
            .Include(drawing => drawing.DesignProject)
            .FirstOrDefaultAsync(d => d.Id == id, ct);
        if (entity is null) return null;
        if (entity.DesignProject.CurrentStage != DesignProjectStage.ShopDrawing)
        {
            throw new ShopDrawingOperationException(
                "Chỉ chỉnh sửa bản vẽ Thiết kế chi tiết khi dự án đang ở giai đoạn Thiết kế chi tiết.");
        }

        var title = (request.Title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ShopDrawingOperationException("Tên bản vẽ là bắt buộc.");
        }
        var discipline = (request.DisciplineCode ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(discipline))
        {
            throw new ShopDrawingOperationException("Bộ môn là bắt buộc.");
        }
        var constructionItem = (request.ConstructionItem ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(constructionItem))
        {
            throw new ShopDrawingOperationException("Hạng mục thi công là bắt buộc.");
        }

        // Locked once the drawing has hit released / rejected. FE hides
        // the edit button; the server re-checks defensively.
        if (entity.Status is ShopDrawingStatus.Released or ShopDrawingStatus.Rejected)
        {
            throw new ShopDrawingOperationException(
                "Bản vẽ đã ở trạng thái kết thúc không thể chỉnh sửa.");
        }

        // A new Rev keeps the code of the drawing it replaces.
        if (entity.SupersedesShopDrawingId.HasValue
            && !string.Equals(discipline, entity.DisciplineCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new ShopDrawingOperationException("Rev mới giữ nguyên mã bản vẽ nên không đổi được bộ môn.");
        }

        // Metadata like discipline / construction item change the grouping
        // and (for discipline) invalidate the drawing code. Only allow
        // while the drawing is still a draft to avoid rewriting history
        // rows that reviewers already looked at.
        if (!string.Equals(discipline, entity.DisciplineCode, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(constructionItem, entity.ConstructionItem, StringComparison.Ordinal))
        {
            if (entity.Status != ShopDrawingStatus.Drafting)
            {
                throw new ShopDrawingOperationException(
                    "Không thể đổi bộ môn/hạng mục khi bản vẽ đã qua bước Đang vẽ.");
            }
            if (!string.Equals(discipline, entity.DisciplineCode, StringComparison.OrdinalIgnoreCase))
            {
                var newDisciplineExists = await db.MasterDataOptions
                    .AnyAsync(m => m.Category == DisciplineCategory && m.Code == discipline && m.IsActive, ct);
                if (!newDisciplineExists)
                {
                    throw new ShopDrawingOperationException($"Bộ môn '{discipline}' không hợp lệ.");
                }
                entity.DisciplineCode = discipline;
                entity.DrawingCode = await AllocateDrawingCodeAsync(entity.DesignProjectId, discipline, ct);
            }
            entity.ConstructionItem = constructionItem;
        }

        if (request.OwnerUserId.HasValue &&
            !await DesignTeamMembership.ContainsActiveUserAsync(db, entity.DesignProjectId, request.OwnerUserId.Value, ct))
        {
            throw new ShopDrawingOperationException("Người phụ trách phải là thành viên đang hiệu lực trong đội ngũ Hợp đồng Thiết kế.");
        }

        entity.Title = title;
        entity.Description = TrimOrNull(request.Description);
        entity.OwnerUserId = request.OwnerUserId;
        entity.Note = TrimOrNull(request.Note);
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<ShopDrawingResponse?> CreateRevisionAsync(
        int id, CreateShopDrawingRevisionRequest request, int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.ShopDrawings.Include(drawing => drawing.DesignProject)
            .FirstOrDefaultAsync(d => d.Id == id, ct);
        if (entity is null) return null;
        if (entity.DesignProject.CurrentStage != DesignProjectStage.ShopDrawing)
            throw new ShopDrawingOperationException(
                "Chỉ lập Rev mới khi dự án đang ở giai đoạn Thiết kế chi tiết.", "SHOP_REV_STAGE");
        if (entity.Status != ShopDrawingStatus.Released)
            throw new ShopDrawingOperationException(
                "Chỉ lập Rev mới cho bản vẽ đã phát hành IFC.", "SHOP_REV_NOT_RELEASED");
        if (entity.SupersededAt.HasValue)
            throw new ShopDrawingOperationException(
                "Bản vẽ này đã có Rev mới hơn được phát hành. Lập Rev từ bản mới nhất.", "SHOP_REV_SUPERSEDED");
        if (await db.ShopDrawings.AnyAsync(d => d.SupersedesShopDrawingId == id
                && d.Status != ShopDrawingStatus.Released && d.Status != ShopDrawingStatus.Rejected, ct))
            throw new ShopDrawingOperationException(
                "Bản vẽ đã có một Rev đang làm. Phát hành hoặc hủy Rev đó trước khi lập Rev khác.", "SHOP_REV_OPEN_EXISTS");

        var service = revisions ?? throw new InvalidOperationException("IDrawingRevisionService is required to create a Rev.");
        // The number the site sees for the drawing being replaced: stored on a Rev, counted up to its release on an original.
        var shown = entity.SupersedesShopDrawingId.HasValue
            ? entity.RevisionNumber
            : await db.DrawingRevisions
                .Where(r => r.TargetType == DrawingRevisionTargetType.ShopDrawing && r.TargetId == id
                    && db.IfcReleaseItems.Any(i => i.ShopDrawingId == id && i.IfcRelease.ReleaseDate != null
                        && r.CreatedAt <= i.IfcRelease.ReleaseDate))
                .Select(r => (int?)r.RevisionNumber).MaxAsync(ct) ?? 0;
        // A rejected Rev keeps its number, so the next one counts on from the highest row with this code.
        var highest = await db.ShopDrawings
            .Where(d => d.DesignProjectId == entity.DesignProjectId && d.DrawingCode == entity.DrawingCode)
            .MaxAsync(d => d.RevisionNumber, ct);
        var ownerStillOnTeam = entity.OwnerUserId.HasValue
            && await DesignTeamMembership.ContainsActiveUserAsync(db, entity.DesignProjectId, entity.OwnerUserId.Value, ct);

        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        DrawingRevisionResponse record;
        try
        {
            record = await service.CreateAsync(new CreateDrawingRevisionRequest
            {
                TargetType = nameof(DrawingRevisionTargetType.ShopDrawing),
                TargetId = id,
                ReasonCode = request.ReasonCode,
                Note = request.Note,
            }, callerUserId, ct);
        }
        catch (DrawingRevisionOperationException exception)
        {
            var code = string.IsNullOrWhiteSpace(request.Note) ? "SHOP_REV_NOTE_REQUIRED" : "SHOP_REV_REASON_INVALID";
            throw new ShopDrawingOperationException(exception.Message, code);
        }
        var now = DateTime.UtcNow;
        var next = new ShopDrawing
        {
            DesignProjectId = entity.DesignProjectId,
            DisciplineCode = entity.DisciplineCode,
            ConstructionItem = entity.ConstructionItem,
            DrawingCode = entity.DrawingCode,
            Title = entity.Title,
            Description = entity.Description,
            OwnerUserId = ownerStillOnTeam ? entity.OwnerUserId : callerUserId,
            Status = ShopDrawingStatus.Drafting,
            RevisionNumber = Math.Max(shown, highest) + 1,
            SupersedesShopDrawingId = id,
            RevisionRecordId = record.Id,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.ShopDrawings.Add(next);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception) when (SequentialCodes.IsUniqueViolation(exception))
        {
            // The filtered unique index: another person started a Rev of this drawing first.
            throw new ShopDrawingOperationException(
                "Bản vẽ vừa có một Rev đang làm do người khác lập. Tải lại trang.", "SHOP_REV_OPEN_EXISTS");
        }
        if (transaction is not null) await transaction.CommitAsync(ct);
        logger.LogInformation("ShopDrawing {Id} ({Code}) got Rev R{Rev} by user {UserId}", next.Id, next.DrawingCode, next.RevisionNumber, callerUserId);
        return await GetAsync(next.Id, ct);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.ShopDrawings
            .Include(drawing => drawing.DesignProject)
            .FirstOrDefaultAsync(d => d.Id == id, ct);
        if (entity is null) return false;
        if (entity.Status != ShopDrawingStatus.Rejected)
            throw new ShopDrawingOperationException(
                "Chỉ bản vẽ bị từ chối mới được xóa vĩnh viễn.");
        if (entity.DesignProject.CurrentStage is DesignProjectStage.Concept or DesignProjectStage.BasicDesign)
        {
            throw new ShopDrawingOperationException(
                "Chỉ xoá bản vẽ Thiết kế chi tiết từ giai đoạn Thiết kế chi tiết trở đi.");
        }

        var releaseItems = await db.IfcReleaseItems
            .Where(item => item.ShopDrawingId == id)
            .ToListAsync(ct);
        var revisions = await db.DrawingRevisions
            .Where(revision => revision.TargetType == DrawingRevisionTargetType.ShopDrawing
                && revision.TargetId == id)
            .ToListAsync(ct);
        var managedFile = ToManagedFullPath(entity.FilePath);
        var projectId = entity.DesignProject.OperationalProjectId;
        if (projectId.HasValue && !string.IsNullOrWhiteSpace(entity.FilePath))
        {
            await RequireManagedFileDeleteStagingAsync(entity, projectId.Value, ct);
        }
        db.IfcReleaseItems.RemoveRange(releaseItems);
        db.DrawingRevisions.RemoveRange(revisions);
        db.ShopDrawings.Remove(entity);
        await db.SaveChangesAsync(ct);
        DeleteManagedFile(managedFile);
        logger.LogInformation("ShopDrawing {Id} deleted", id);
        return true;
    }

    public async Task<ShopDrawingBulkDeleteResponse> BulkDeleteAsync(IReadOnlyList<int> ids, CancellationToken ct = default)
    {
        if (ids is null || ids.Count == 0)
        {
            throw new ShopDrawingOperationException("Danh sách bản vẽ cần xoá là bắt buộc.");
        }
        if (ids.Count > MaxBulkDelete)
        {
            throw new ShopDrawingOperationException(
                $"Chỉ xoá tối đa {MaxBulkDelete} bản vẽ mỗi lần.");
        }

        var distinctIds = ids.Distinct().ToList();
        var rows = await db.ShopDrawings
            .Include(drawing => drawing.DesignProject)
            .Where(d => distinctIds.Contains(d.Id))
            .ToListAsync(ct);
        if (rows.Any(row => row.Status != ShopDrawingStatus.Rejected))
            throw new ShopDrawingOperationException(
                "Chỉ bản vẽ bị từ chối mới được xóa vĩnh viễn.");
        if (rows.Any(row => row.DesignProject.CurrentStage is DesignProjectStage.Concept or DesignProjectStage.BasicDesign))
        {
            throw new ShopDrawingOperationException(
                "Chỉ xoá bản vẽ Thiết kế chi tiết từ giai đoạn Thiết kế chi tiết trở đi.");
        }

        var response = new ShopDrawingBulkDeleteResponse { Requested = distinctIds.Count };
        var found = rows.Select(r => r.Id).ToHashSet();
        foreach (var missing in distinctIds.Where(id => !found.Contains(id)))
        {
            response.Failures.Add(new ShopDrawingBulkDeleteFailure
            {
                Id = missing,
                Message = $"Bản vẽ #{missing} không tồn tại.",
            });
        }

        if (rows.Count > 0)
        {
            var managedFiles = rows.Select(row => ToManagedFullPath(row.FilePath)).ToList();
            var drawingIds = rows.Select(row => row.Id).ToList();
            var releaseItems = await db.IfcReleaseItems
                .Where(item => drawingIds.Contains(item.ShopDrawingId))
                .ToListAsync(ct);
            var revisions = await db.DrawingRevisions
                .Where(revision => revision.TargetType == DrawingRevisionTargetType.ShopDrawing
                    && drawingIds.Contains(revision.TargetId))
                .ToListAsync(ct);

            foreach (var row in rows.Where(row => !string.IsNullOrWhiteSpace(row.FilePath)))
            {
                if (row.DesignProject.OperationalProjectId is not int projectId) continue;
                await RequireManagedFileDeleteStagingAsync(row, projectId, ct);
            }

            db.IfcReleaseItems.RemoveRange(releaseItems);
            db.DrawingRevisions.RemoveRange(revisions);
            db.ShopDrawings.RemoveRange(rows);
            await db.SaveChangesAsync(ct);
            foreach (var managedFile in managedFiles) DeleteManagedFile(managedFile);
            response.Deleted = rows.Count;
            logger.LogInformation("ShopDrawing bulk-deleted {Count} rows ({Ids})",
                rows.Count, string.Join(",", drawingIds));
        }
        return response;
    }

    public async Task<ShopDrawingResponse?> TransitionStatusAsync(int id,
        TransitionShopDrawingStatusRequest request, int callerUserId, CancellationToken ct = default)
    {
        if (!Enum.TryParse<ShopDrawingStatus>(request.Status, true, out var next))
        {
            throw new ShopDrawingOperationException($"Trạng thái '{request.Status}' không hợp lệ.");
        }

        var entity = await db.ShopDrawings
            .Include(drawing => drawing.DesignProject)
            .FirstOrDefaultAsync(d => d.Id == id, ct);
        if (entity is null) return null;
        if (entity.DesignProject.CurrentStage != DesignProjectStage.ShopDrawing)
        {
            throw new ShopDrawingOperationException(
                "Chỉ cập nhật trạng thái bản vẽ Thiết kế chi tiết khi dự án đang ở giai đoạn Thiết kế chi tiết.");
        }

        EnsureTransitionAllowed(entity.Status, next);

        entity.Status = next;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedByUserId = callerUserId;
        await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "ShopDrawing {Id} transitioned to {Status} by user {UserId}", id, next, callerUserId);
        return await GetAsync(id, ct);
    }

    // ------------------------------ Helpers ---------------------------------

    private async Task<string> AllocateDrawingCodeAsync(int designProjectId, string discipline, CancellationToken ct)
    {
        var prefix = CodePrefix.TryGetValue(discipline, out var p) ? p : $"{discipline.ToUpperInvariant()}-SD";
        var used = await db.ShopDrawings
            .Where(d => d.DesignProjectId == designProjectId
                     && d.DisciplineCode == discipline)
            .Select(d => d.DrawingCode)
            .ToListAsync(ct);
        var maxSeq = used
            .Select(c =>
            {
                var idx = c.LastIndexOf('-');
                if (idx < 0 || idx == c.Length - 1) return 0;
                return int.TryParse(c[(idx + 1)..], out var n) ? n : 0;
            })
            .DefaultIfEmpty(0)
            .Max();
        return $"{prefix}-{maxSeq + 1:D3}";
    }

    /// <summary>
    /// Slice-1 state machine for a Shop Drawing:
    /// <list type="bullet">
    ///   <item>Drafting → InReview | Rejected</item>
    ///   <item>InReview → Approved | Drafting | Rejected</item>
    ///   <item>Approved → PendingIfc | Drafting | Rejected</item>
    ///   <item>PendingIfc → Approved | Rejected</item>
    ///   <item>Released is set by the NIH-118 IFC release flow (not this endpoint)</item>
    ///   <item>Rejected is terminal</item>
    /// </list>
    /// </summary>
    private static void EnsureTransitionAllowed(ShopDrawingStatus from, ShopDrawingStatus to)
    {
        if (from == to) return; // idempotent no-op
        bool ok = (from, to) switch
        {
            (ShopDrawingStatus.Drafting, ShopDrawingStatus.InReview) => true,
            (ShopDrawingStatus.Drafting, ShopDrawingStatus.Rejected) => true,

            (ShopDrawingStatus.InReview, ShopDrawingStatus.Approved) => true,
            (ShopDrawingStatus.InReview, ShopDrawingStatus.Drafting) => true,
            (ShopDrawingStatus.InReview, ShopDrawingStatus.Rejected) => true,

            (ShopDrawingStatus.Approved, ShopDrawingStatus.PendingIfc) => true,
            (ShopDrawingStatus.Approved, ShopDrawingStatus.Drafting) => true,
            (ShopDrawingStatus.Approved, ShopDrawingStatus.Rejected) => true,

            (ShopDrawingStatus.PendingIfc, ShopDrawingStatus.Approved) => true,
            (ShopDrawingStatus.PendingIfc, ShopDrawingStatus.Rejected) => true,

            // Released is intentionally NOT reachable here — the NIH-118
            // IFC release flow is the only writer for that state so the
            // dated stamp / watermark side-effect can never be bypassed.
            _ => false,
        };
        if (!ok)
        {
            throw new ShopDrawingOperationException(
                $"Không thể chuyển từ '{from}' sang '{to}'.");
        }
    }

    private static string? TrimOrNull(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public async Task<ShopDrawingResponse?> UploadFileAsync(int id, IFormFile file, int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.ShopDrawings
            .Include(drawing => drawing.DesignProject)
            .FirstOrDefaultAsync(d => d.Id == id, ct);
        if (entity is null) return null;
        if (entity.DesignProject.CurrentStage != DesignProjectStage.ShopDrawing)
        {
            throw new ShopDrawingOperationException(
                "Chỉ tải tệp bản vẽ Thiết kế chi tiết khi dự án đang ở giai đoạn Thiết kế chi tiết.");
        }
        if (entity.Status == ShopDrawingStatus.Released ||
            await db.IfcReleaseItems.AnyAsync(item => item.ShopDrawingId == id &&
                item.IfcRelease.Status == IfcReleaseStatus.Released, ct))
            throw new ShopDrawingOperationException(
                "Bản vẽ đã phát hành IFC không được thay tệp. Hãy lập bản vẽ mới cho lần phát hành tiếp theo.");

        var now = DateTime.UtcNow;
        var previousPath = entity.FilePath;
        var previousFile = ToManagedFullPath(previousPath);
        var relativeDir = Path.Combine("files", "design", "shop");
        var uploadDir = Path.Combine(_contentRoot, "wwwroot", relativeDir);
        Directory.CreateDirectory(uploadDir);

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        var fileName = $"{id}_{Guid.NewGuid():N}{ext}";
        var diskPath = Path.Combine(uploadDir, fileName);

        await using (var stream = new FileStream(diskPath, FileMode.CreateNew))
        {
            await file.CopyToAsync(stream, ct);
        }

        // Store as host-relative path for frontend access
        entity.FilePath = $"/{relativeDir.Replace('\\', '/')}/{fileName}";
        entity.OriginalFileName = Path.GetFileName(file.FileName);
        entity.FileSize = file.Length;
        entity.ContentType = string.IsNullOrWhiteSpace(file.ContentType)
            ? "application/octet-stream"
            : file.ContentType.Trim();
        entity.UpdatedAt = now;
        entity.UpdatedByUserId = callerUserId;

        try
        {
            if (entity.DesignProject.OperationalProjectId.HasValue)
            {
                if (!string.IsNullOrWhiteSpace(previousPath))
                {
                    await projectDocuments.StageExistingManagedFileDeleteAsync(
                        entity.DesignProject.OperationalProjectId.Value, ProjectDocumentSourceModule.Design,
                        nameof(ShopDrawing), "file", entity.Id, previousPath, callerUserId, ct);
                }
                await projectDocuments.StageExistingManagedFileAsync(
                    entity.DesignProject.OperationalProjectId.Value, ProjectDocumentCategory.DesignShopDrawing,
                    ProjectDocumentSourceModule.Design, nameof(ShopDrawing), "file", entity.Id,
                    entity.FilePath, entity.OriginalFileName!, entity.DesignProject.CustomerId,
                    entity.DesignProject.ContractId, callerUserId, ct);
            }
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            DeleteManagedFile(diskPath);
            throw;
        }
        DeleteManagedFile(previousFile);
        logger.LogInformation("File uploaded to ShopDrawing {Id}: {FileName}", id, file.FileName);

        return await GetAsync(id, ct);
    }

    public async Task<ManagedDocumentContent?> GetContentAsync(int id, CancellationToken ct = default)
    {
        var document = await db.ShopDrawings.AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new { item.FilePath, item.OriginalFileName, item.ContentType })
            .SingleOrDefaultAsync(ct);
        return document is null ? null : ResolvePrimaryContent(document.FilePath, document.OriginalFileName, document.ContentType);
    }

    public ManagedDocumentContent? ResolvePrimaryContent(ShopDrawing drawing) =>
        ResolvePrimaryContent(drawing.FilePath, drawing.OriginalFileName, drawing.ContentType);

    private ManagedDocumentContent? ResolvePrimaryContent(string? filePath, string? originalFileName, string? contentType)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return null;
        var fullPath = ToManagedFullPath(filePath);
        return fullPath is not null && File.Exists(fullPath)
            ? new ManagedDocumentContent(fullPath, originalFileName ?? Path.GetFileName(fullPath), contentType ?? "application/octet-stream")
            : null;
    }

    private string? ToManagedFullPath(string? filePath)
    {
        const string prefix = "/files/design/shop/";
        if (string.IsNullOrWhiteSpace(filePath) ||
            !filePath.StartsWith(prefix, StringComparison.Ordinal)) return null;
        var fileName = Path.GetFileName(filePath);
        return string.IsNullOrWhiteSpace(fileName)
            ? null
            : Path.Combine(_contentRoot, "wwwroot", "files", "design", "shop", fileName);
    }

    private void DeleteManagedFile(string? fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath)) return;
        try
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not delete Shop Drawing file {Path}", fullPath);
        }
    }

    private async Task RequireManagedFileDeleteStagingAsync(
        ShopDrawing entity, int projectId, CancellationToken ct)
    {
        try
        {
            if (await projectDocuments.StageExistingManagedFileDeleteAsync(
                    projectId, ProjectDocumentSourceModule.Design, nameof(ShopDrawing), "file",
                    entity.Id, entity.FilePath!, entity.UpdatedByUserId, ct))
                return;

            await projectDocuments.StageExistingManagedFileAsync(
                projectId, ProjectDocumentCategory.DesignShopDrawing, ProjectDocumentSourceModule.Design,
                nameof(ShopDrawing), "file", entity.Id, entity.FilePath!,
                entity.OriginalFileName ?? Path.GetFileName(entity.FilePath) ?? $"shop-drawing-{entity.Id}",
                entity.DesignProject.CustomerId, entity.DesignProject.ContractId,
                entity.UpdatedByUserId, ct);
            if (!await projectDocuments.StageExistingManagedFileDeleteAsync(
                    projectId, ProjectDocumentSourceModule.Design, nameof(ShopDrawing), "file",
                    entity.Id, entity.FilePath!, entity.UpdatedByUserId, ct))
                throw new ShopDrawingOperationException(
                    "Không thể tạo hàng đợi xoá an toàn cho tệp Thiết kế chi tiết. Dữ liệu được giữ nguyên.");
        }
        catch (ProjectDocumentConflictException exception)
        {
            throw new ShopDrawingOperationException(exception.Message);
        }
        catch (ProjectDocumentValidationException exception)
        {
            throw new ShopDrawingOperationException(exception.Message);
        }
    }

    private static ShopDrawingResponse Map(ShopDrawing d, IReadOnlyDictionary<string, string> labelByCode) => new()
    {
        Id = d.Id,
        DesignProjectId = d.DesignProjectId,
        DesignProjectCode = d.DesignProject?.ProjectCode,
        DisciplineCode = d.DisciplineCode,
        DisciplineLabel = labelByCode.TryGetValue(d.DisciplineCode, out var label) ? label : null,
        ConstructionItem = d.ConstructionItem,
        DrawingCode = d.DrawingCode,
        Title = d.Title,
        Description = d.Description,
        OwnerUserId = d.OwnerUserId,
        OwnerName = d.Owner?.FullName,
        Status = d.Status.ToString(),
        Note = d.Note,
        FilePath = d.FilePath,
        OriginalFileName = d.OriginalFileName,
        FileSize = d.FileSize,
        ContentType = d.ContentType,
        RevisionNumber = d.RevisionNumber,
        SupersedesShopDrawingId = d.SupersedesShopDrawingId,
        SupersededAt = d.SupersededAt,
        CreatedAt = d.CreatedAt,
        UpdatedAt = d.UpdatedAt,
    };
}
