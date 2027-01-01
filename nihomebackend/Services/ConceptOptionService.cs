using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// M2 Concept option service — see <see cref="IConceptOptionService"/>.
/// </summary>
public class ConceptOptionService(
    AppDbContext db,
    ILogger<ConceptOptionService> logger) : IConceptOptionService
{
    private const int MaxPageSize = 100;

    public async Task<ConceptOptionListResponse> ListAsync(ConceptOptionListParams p, CancellationToken ct = default)
    {
        var page = p.Page < 1 ? 1 : p.Page;
        var pageSize = Math.Clamp(p.PageSize <= 0 ? 20 : p.PageSize, 1, MaxPageSize);

        var q = db.ConceptOptions
            .AsNoTracking()
            .Include(c => c.DesignProject)
            .Include(c => c.Owner)
            .AsQueryable();

        if (p.DesignProjectId.HasValue) q = q.Where(c => c.DesignProjectId == p.DesignProjectId.Value);
        if (!string.IsNullOrWhiteSpace(p.Status))
        {
            var statuses = p.Status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Enum.TryParse<ConceptOptionStatus>(s, true, out var v) ? (ConceptOptionStatus?)v : null)
                .Where(v => v.HasValue)
                .Select(v => v!.Value)
                .ToList();
            if (statuses.Count > 0) q = q.Where(c => statuses.Contains(c.Status));
        }

        var total = await q.CountAsync(ct);

        // Finalized surfaces first, then in-progress rows by newest update.
        var rows = await q
            .OrderBy(c => c.Status == ConceptOptionStatus.Finalized ? 0 : 1)
            .ThenByDescending(c => c.UpdatedAt)
            .ThenBy(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new ConceptOptionListResponse
        {
            Total = total,
            Page = page,
            PageSize = pageSize,
            Items = rows.Select(Map).ToList(),
        };
    }

    public async Task<ConceptOptionResponse?> GetAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.ConceptOptions
            .AsNoTracking()
            .Include(c => c.DesignProject)
            .Include(c => c.Owner)
            .FirstOrDefaultAsync(c => c.Id == id, ct);
        return entity is null ? null : Map(entity);
    }

    public async Task<ConceptOptionResponse> CreateAsync(CreateConceptOptionRequest request, int callerUserId, CancellationToken ct = default)
    {
        await using var projectTransaction = await ProjectMutationLock.BeginForDesignAsync(db, request.DesignProjectId, ct);
        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ConceptOptionOperationException("Tên phương án là bắt buộc.");
        }

        var project = await db.DesignProjects.FirstOrDefaultAsync(dp => dp.Id == request.DesignProjectId, ct);
        if (project is null)
        {
            throw new ConceptOptionOperationException($"Dự án #{request.DesignProjectId} không tồn tại.");
        }

        // Guard: once the parent has moved past Concept the option list is
        // frozen — new options can't be created retroactively.
        if (project.CurrentStage != DesignProjectStage.Concept)
        {
            throw new ConceptOptionOperationException(
                "Không thể tạo phương án Concept khi dự án đã chuyển sang giai đoạn khác.");
        }

        if (request.OwnerUserId.HasValue &&
            !await DesignTeamMembership.ContainsActiveUserAsync(db, request.DesignProjectId, request.OwnerUserId.Value, ct))
        {
            throw new ConceptOptionOperationException("Người phụ trách phải là thành viên đang hiệu lực trong đội ngũ Hợp đồng Thiết kế.");
        }

        var entity = new ConceptOption
        {
            DesignProjectId = request.DesignProjectId,
            Name = name,
            Description = TrimOrNull(request.Description),
            InternalNote = TrimOrNull(request.InternalNote),
            OwnerUserId = request.OwnerUserId,
            PresentedAt = null,
            Status = ConceptOptionStatus.Drafting,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        if (request.PresentedAt.HasValue)
            throw new ConceptOptionOperationException("Ngày trình khách do sự kiện trình hồ sơ ghi nhận, không nhập tay.");
        db.ConceptOptions.Add(entity);
        db.ConceptRevisions.Add(new ConceptRevision
        {
            ConceptOption = entity,
            Number = 0,
            CreatedByUserId = callerUserId,
        });
        await db.SaveChangesAsync(ct);
        logger.LogInformation("ConceptOption {Id} created for project {ProjectId} by user {UserId}",
            entity.Id, request.DesignProjectId, callerUserId);
        if (projectTransaction is not null) await projectTransaction.CommitAsync(ct);
        return (await GetAsync(entity.Id, ct))!;
    }

    public async Task<ConceptOptionResponse?> UpdateAsync(int id, UpdateConceptOptionRequest request,
        int callerUserId, CancellationToken ct = default)
    {
        var dossierId = await db.ConceptOptions.AsNoTracking().Where(item => item.Id == id)
            .Select(item => item.DesignProjectId).SingleOrDefaultAsync(ct);
        await using var projectTransaction = await ProjectMutationLock.BeginForDesignAsync(db, dossierId, ct);
        var entity = await db.ConceptOptions.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entity is null) return null;

        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ConceptOptionOperationException("Tên phương án là bắt buộc.");
        }

        // Locked once the option (or the parent project) is past the Concept
        // window — the FE hides the edit button but re-check server-side.
        if (entity.Status is ConceptOptionStatus.Finalized or ConceptOptionStatus.Discarded)
        {
            throw new ConceptOptionOperationException(
                "Phương án đã chốt / loại bỏ không thể chỉnh sửa.");
        }
        if (request.PresentedAt.HasValue || await db.ConceptRevisions.AnyAsync(item =>
            item.ConceptOptionId == id && item.FrozenAt != null, ct))
            throw new ConceptOptionOperationException("Hồ sơ đã trình được giữ bất biến; hãy tạo revision mới.");

        if (request.OwnerUserId.HasValue &&
            !await DesignTeamMembership.ContainsActiveUserAsync(db, entity.DesignProjectId, request.OwnerUserId.Value, ct))
        {
            throw new ConceptOptionOperationException("Người phụ trách phải là thành viên đang hiệu lực trong đội ngũ Hợp đồng Thiết kế.");
        }

        entity.Name = name;
        entity.Description = TrimOrNull(request.Description);
        entity.InternalNote = TrimOrNull(request.InternalNote);
        entity.OwnerUserId = request.OwnerUserId;
        entity.UpdatedByUserId = callerUserId;
        entity.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        if (projectTransaction is not null) await projectTransaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<ConceptOptionResponse?> TransitionStatusAsync(int id,
        TransitionConceptOptionStatusRequest request, int callerUserId, CancellationToken ct = default)
    {
        await using var transaction = await ConceptDossierTransaction.BeginAsync(db, id, ct);
        if (!Enum.TryParse<ConceptOptionStatus>(request.Status, true, out var next) || !Enum.IsDefined(next))
        {
            throw new ConceptOptionOperationException($"Trạng thái '{request.Status}' không hợp lệ.");
        }

        var entity = await db.ConceptOptions.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entity is null) return null;

        var project = await db.DesignProjects.FirstAsync(item => item.Id == entity.DesignProjectId, ct);
        if (project.CurrentStage != DesignProjectStage.Concept || project.Status == DesignProjectStatus.Cancelled)
            throw new ConceptOptionOperationException("Chỉ đổi trạng thái phương án ở giai đoạn Ý tưởng đang mở.");
        EnsureTransitionAllowed(entity.Status, next);

        var now = DateTime.UtcNow;

        if (next == ConceptOptionStatus.Finalized)
        {
            var latestRevision = await db.ConceptRevisions.AsNoTracking()
                .Where(item => item.ConceptOptionId == id)
                .OrderByDescending(item => item.Number)
                .Select(item => new { item.Id, item.Number }).FirstOrDefaultAsync(ct);
            if (latestRevision is null || await ConceptDossierService.HasUnansweredFeedbackAsync(db, id, latestRevision.Number, ct))
                throw new ConceptOptionOperationException("Phải phản hồi mọi ý kiến khách trước khi chốt phương án.");
            var latestRevisionId = latestRevision.Id;
            var clientApproved = await db.DesignReviews.AsNoTracking()
                .Where(review => review.DesignProjectId == entity.DesignProjectId &&
                    review.Stage == DesignReviewStage.Concept &&
                    review.ConceptRevisionId == latestRevisionId && review.Status != DesignReviewStatus.Draft)
                .OrderByDescending(review => review.RevisionNumber)
                .Select(review => review.Status == DesignReviewStatus.ClientApproved &&
                    review.ClientAcceptanceDocumentId != null &&
                    review.ClientAcceptanceSignedBy != null &&
                    review.ClientAcceptanceSignedAt != null &&
                    review.ClientAcceptanceDocument!.DeletedAt == null &&
                    review.ClientAcceptanceDocument.SyncStatus == ProjectDocumentSyncStatus.Synced &&
                    review.ClientAcceptanceDocument.SourceEntityType == nameof(ConceptOption) &&
                    review.ClientAcceptanceDocument.SourceRecordId == id &&
                    review.Documents.All(document =>
                        document.ProjectDocument.DeletedAt == null &&
                        document.ProjectDocument.SyncStatus == ProjectDocumentSyncStatus.Synced &&
                        document.ProjectDocument.Sha256 == document.Sha256Snapshot))
                .FirstOrDefaultAsync(ct);
            if (!clientApproved)
                throw new ConceptOptionOperationException(
                    "Phải ghi nhận khách hàng duyệt hồ sơ Concept mới được chốt phương án.");

            // Guard: at most one Finalized per project.
            var alreadyFinal = await db.ConceptOptions.AsNoTracking()
                .AnyAsync(c => c.DesignProjectId == entity.DesignProjectId
                            && c.Id != entity.Id
                            && c.Status == ConceptOptionStatus.Finalized, ct);
            if (alreadyFinal)
            {
                throw new ConceptOptionOperationException(
                    "Dự án đã có phương án Concept được chốt.");
            }

            entity.Status = ConceptOptionStatus.Finalized;
            entity.UpdatedAt = now;
            entity.UpdatedByUserId = callerUserId;

            // Discard all sibling options that are still active. Already-
            // Discarded rows stay as-is (idempotency).
            var siblings = await db.ConceptOptions
                .Where(c => c.DesignProjectId == entity.DesignProjectId
                         && c.Id != entity.Id
                         && c.Status != ConceptOptionStatus.Discarded
                         && c.Status != ConceptOptionStatus.Finalized)
                .ToListAsync(ct);
            foreach (var sib in siblings)
            {
                sib.Status = ConceptOptionStatus.Discarded;
                sib.UpdatedAt = now;
                sib.UpdatedByUserId = callerUserId;
            }

            // Unlock the parent's Basic Design stage.
            project.CurrentStage = DesignProjectStage.BasicDesign;
            project.UpdatedAt = now;
            project.UpdatedByUserId = callerUserId;
        }
        else
        {
            if (next != ConceptOptionStatus.Discarded && next != entity.Status)
                throw new ConceptOptionOperationException("Trạng thái trình duyệt do hồ sơ và revision Concept ghi nhận.");
            entity.Status = next;
            entity.UpdatedAt = now;
            entity.UpdatedByUserId = callerUserId;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (next == ConceptOptionStatus.Finalized)
        {
            throw new ConceptOptionOperationException("Dự án đã có phương án Concept được chốt.");
        }
        if (transaction is not null) await transaction.CommitAsync(ct);
        logger.LogInformation(
            "ConceptOption {Id} transitioned to {Status} by user {UserId}", id, next, callerUserId);
        return await GetAsync(id, ct);
    }

    // ------------------------------ Helpers ---------------------------------

    /// <summary>
    /// State machine for a Concept option:
    /// <list type="bullet">
    ///   <item>Drafting → PendingInternalReview | Discarded</item>
    ///   <item>PendingInternalReview → Drafting | PresentedToClient | Discarded</item>
    ///   <item>PresentedToClient → ClientRequestedChanges | Finalized | Discarded</item>
    ///   <item>ClientRequestedChanges → Drafting | Discarded</item>
    /// </list>
    /// Finalized + Discarded are terminal.
    /// </summary>
    private static void EnsureTransitionAllowed(ConceptOptionStatus from, ConceptOptionStatus to)
    {
        if (from == to) return; // idempotent no-op
        bool ok = (from, to) switch
        {
            (ConceptOptionStatus.Drafting, ConceptOptionStatus.PendingInternalReview) => true,
            (ConceptOptionStatus.Drafting, ConceptOptionStatus.Discarded) => true,
            (ConceptOptionStatus.PendingInternalReview, ConceptOptionStatus.Drafting) => true,
            (ConceptOptionStatus.PendingInternalReview, ConceptOptionStatus.PresentedToClient) => true,
            (ConceptOptionStatus.PendingInternalReview, ConceptOptionStatus.Discarded) => true,
            (ConceptOptionStatus.PresentedToClient, ConceptOptionStatus.ClientRequestedChanges) => true,
            (ConceptOptionStatus.PresentedToClient, ConceptOptionStatus.Finalized) => true,
            (ConceptOptionStatus.PresentedToClient, ConceptOptionStatus.Discarded) => true,
            (ConceptOptionStatus.ClientRequestedChanges, ConceptOptionStatus.Drafting) => true,
            (ConceptOptionStatus.ClientRequestedChanges, ConceptOptionStatus.Discarded) => true,
            _ => false,
        };
        if (!ok)
        {
            throw new ConceptOptionOperationException(
                $"Không thể chuyển từ '{from}' sang '{to}'.");
        }
    }

    private static string? TrimOrNull(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static ConceptOptionResponse Map(ConceptOption c) => new()
    {
        Id = c.Id,
        DesignProjectId = c.DesignProjectId,
        DesignProjectCode = c.DesignProject?.ProjectCode,
        Name = c.Name,
        Description = c.Description,
        InternalNote = c.InternalNote,
        OwnerUserId = c.OwnerUserId,
        OwnerName = c.Owner?.FullName,
        PresentedAt = c.PresentedAt,
        Status = c.Status.ToString(),
        CancelReason = c.CancelReason,
        CreatedAt = c.CreatedAt,
        UpdatedAt = c.UpdatedAt,
    };
}
