using NihomeBackend.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public partial class ConstructionTaskService
{
    /// <summary>
    /// Released drawings of every design dossier in the task's Project (Q-16). <paramref name="visibleDossierIds"/>
    /// limits them to the dossiers the caller can see; null means all of them.
    /// </summary>
    public async Task<ConstructionTaskDrawingsResponse?> GetDrawingsAsync(int id,
        IReadOnlySet<int>? visibleDossierIds = null, CancellationToken ct = default)
    {
        var task = await db.ConstructionTasks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (task is null) return null;
        var available = await ReleasedDrawings(db, task.OperationalProjectId, visibleDossierIds)
            .Where(x => x.SupersededAt == null).ToListAsync(ct);
        var linkedIds = await db.ConstructionTaskDrawings.AsNoTracking()
            .Where(x => x.ConstructionTaskId == id).Select(x => x.IfcReleaseItemId).ToListAsync(ct);
        // A drawing replaced by a newer Rev stays on the task, marked expired, so its file can still be opened.
        var linked = await ReleasedDrawings(db, task.OperationalProjectId, visibleDossierIds)
            .Where(x => linkedIds.Contains(x.IfcReleaseItemId)).ToListAsync(ct);
        await MarkExpiredAsync(linked, task, ct);
        return new ConstructionTaskDrawingsResponse
        {
            Version = task.DrawingLinksVersion,
            Available = available,
            Linked = linked,
        };
    }

    private async Task MarkExpiredAsync(List<ConstructionDrawingResponse> linked, ConstructionTask task, CancellationToken ct)
    {
        var expired = linked.Where(x => x.SupersededAt != null).ToList();
        if (expired.Count == 0) return;
        var successors = await db.ShopDrawings.AsNoTracking()
            .Where(x => x.DesignProject.OperationalProjectId == task.OperationalProjectId && x.SupersedesShopDrawingId != null
                && x.Status == ShopDrawingStatus.Released)
            .ToDictionaryAsync(x => x.SupersedesShopDrawingId!.Value, x => x.Id, ct);
        var released = await db.IfcReleaseItems.AsNoTracking()
            .Where(x => x.IfcRelease.DesignProject.OperationalProjectId == task.OperationalProjectId &&
                x.IfcRelease.Status == IfcReleaseStatus.Released)
            .Select(x => new { x.ShopDrawingId, x.Id }).ToListAsync(ct);
        var canSwitch = task.Status is not (ConstructionTaskStatus.Completed or ConstructionTaskStatus.Cancelled);
        foreach (var drawing in expired)
        {
            var newest = drawing.ShopDrawingId;
            while (successors.TryGetValue(newest, out var next)) newest = next;
            drawing.Expired = true;
            drawing.ReplacementIfcReleaseItemId = newest == drawing.ShopDrawingId
                ? null : released.FirstOrDefault(x => x.ShopDrawingId == newest)?.Id;
            drawing.CanSwitch = canSwitch && drawing.ReplacementIfcReleaseItemId != null;
        }
    }

    public async Task<ConstructionTaskDrawingsResponse?> SetDrawingsAsync(int id,
        SetConstructionTaskDrawingsRequest request, int callerUserId, IReadOnlySet<int>? visibleDossierIds = null,
        CancellationToken ct = default)
    {
        if (request.Version is null || request.IfcReleaseItemIds is null ||
            request.IfcReleaseItemIds.Count > 200 || request.IfcReleaseItemIds.Any(x => x <= 0) ||
            request.IfcReleaseItemIds.Distinct().Count() != request.IfcReleaseItemIds.Count)
            throw new ConstructionTaskOperationException(
                "Danh sách bản vẽ cần tối đa 200 ID dương, không trùng, và phiên bản dữ liệu hợp lệ.");

        var task = await db.ConstructionTasks.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (task is null) return null;
        RecordArchiving.EnsureActive(task.ArchivedAt);
        var links = await db.ConstructionTaskDrawings.Where(x => x.ConstructionTaskId == id).ToListAsync(ct);
        var linkedIds = links.Select(x => x.IfcReleaseItemId).ToList();
        // A link to a dossier the caller cannot see stays as it is; the caller never sees it to keep it.
        var hidden = visibleDossierIds is null ? [] : (await db.IfcReleaseItems.AsNoTracking()
            .Where(x => linkedIds.Contains(x.Id) && !visibleDossierIds.Contains(x.IfcRelease.DesignProjectId))
            .Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        var requested = request.IfcReleaseItemIds.Where(x => !hidden.Contains(x)).ToHashSet();
        // A retry of the same desired state is harmless, including after a lost response.
        if (linkedIds.ToHashSet().SetEquals(requested.Union(hidden)))
            return await GetDrawingsAsync(id, visibleDossierIds, ct);
        if (task.DrawingLinksVersion != request.Version.Value)
            throw new CrmConcurrencyException("Liên kết bản vẽ đã thay đổi. Vui lòng tải lại trước khi lưu.");

        // A link that is already on the task may stay even after its drawing expired; a new link must be in force.
        var existing = links.Select(x => x.IfcReleaseItemId).ToHashSet();
        var added = requested.Where(x => !existing.Contains(x)).ToList();
        var validIds = await ReleasedDrawings(db, task.OperationalProjectId, visibleDossierIds)
            .Where(x => requested.Contains(x.IfcReleaseItemId) && (x.SupersededAt == null || existing.Contains(x.IfcReleaseItemId)))
            .Select(x => x.IfcReleaseItemId).ToListAsync(ct);
        if (validIds.Count != requested.Count)
            throw new ConstructionTaskOperationException(
                added.Count > 0 && await ReleasedDrawings(db, task.OperationalProjectId, visibleDossierIds).AnyAsync(x => added.Contains(x.IfcReleaseItemId) && x.SupersededAt != null, ct)
                    ? "Bản vẽ đã hết hiệu lực vì có Rev mới. Chọn Rev mới nhất."
                    : "Bản vẽ phải thuộc cùng dự án và nằm trong gói IFC đã phát hành.");
        // A finished or cancelled task keeps its drawings as they were, so an expired link is not swapped there.
        var dropped = links.Where(x => !requested.Contains(x.IfcReleaseItemId) && !hidden.Contains(x.IfcReleaseItemId)).ToList();
        var droppedExpired = dropped.Select(x => x.IfcReleaseItemId).ToList();
        if (task.Status is ConstructionTaskStatus.Completed or ConstructionTaskStatus.Cancelled && droppedExpired.Count > 0
            && await ReleasedDrawings(db, task.OperationalProjectId, visibleDossierIds).AnyAsync(x => droppedExpired.Contains(x.IfcReleaseItemId) && x.SupersededAt != null, ct))
            throw new ConstructionTaskOperationException(
                "Công việc đã hoàn thành hoặc đã hủy nên giữ nguyên bản vẽ đã gắn.");

        db.ConstructionTaskDrawings.RemoveRange(dropped);
        db.ConstructionTaskDrawings.AddRange(added.Select(itemId =>
            new ConstructionTaskDrawing
            {
                ConstructionTaskId = id,
                IfcReleaseItemId = itemId,
                CreatedByUserId = callerUserId,
            }));
        // UpdatedAt stays: the task form sends it back, and drawing links have their own version.
        task.DrawingLinksVersion = Guid.NewGuid();
        task.UpdatedByUserId = callerUserId;
        try
        {
            await CrmConcurrency.SaveChangesAsync(db, ct);
        }
        catch (DbUpdateException exception) when (SequentialCodes.IsUniqueViolation(exception) ||
            exception.InnerException is SqlException { Number: 547 })
        {
            // SQL may insert child links before checking the parent's version.
            // A competing add or principal deletion follows the stale-write contract.
            throw new CrmConcurrencyException("Liên kết bản vẽ đã thay đổi. Vui lòng tải lại trước khi lưu.");
        }
        return await GetDrawingsAsync(id, visibleDossierIds, ct);
    }

    internal static IQueryable<ConstructionDrawingResponse> ReleasedDrawings(AppDbContext db, int operationalProjectId,
        IReadOnlySet<int>? visibleDossierIds) =>
        db.IfcReleaseItems.AsNoTracking()
            .Where(x => x.IfcRelease.DesignProject.OperationalProjectId == operationalProjectId &&
                (visibleDossierIds == null || visibleDossierIds.Contains(x.IfcRelease.DesignProjectId)) &&
                x.ShopDrawing.DesignProjectId == x.IfcRelease.DesignProjectId &&
                x.IfcRelease.Status == IfcReleaseStatus.Released &&
                x.IfcRelease.ReleaseDate != null && x.ShopDrawing.Status == ShopDrawingStatus.Released)
            .OrderBy(x => x.ShopDrawing.DrawingCode).ThenBy(x => x.IfcRelease.ReleaseNumber)
            .Select(x => new ConstructionDrawingResponse
            {
                IfcReleaseItemId = x.Id,
                IfcReleaseId = x.IfcReleaseId,
                ReleaseNumber = x.IfcRelease.ReleaseNumber,
                ReleaseDate = x.IfcRelease.ReleaseDate,
                ShopDrawingId = x.ShopDrawingId,
                DrawingCode = x.ShopDrawing.DrawingCode,
                Title = x.ShopDrawing.Title,
                ConstructionItem = x.ShopDrawing.ConstructionItem,
                FileName = x.ShopDrawing.OriginalFileName,
                ContentType = x.ShopDrawing.ContentType,
                HasFile = x.ShopDrawing.FilePath != null,
                // R0 is the original drawing. Later revision metadata cannot relabel a released packet.
                // A Rev row carries its own number; an original drawing counts its revisions up to the release.
                RevisionNumber = x.ShopDrawing.SupersedesShopDrawingId != null ? x.ShopDrawing.RevisionNumber
                    : db.DrawingRevisions.Where(r => r.TargetType == DrawingRevisionTargetType.ShopDrawing &&
                        r.TargetId == x.ShopDrawingId && r.CreatedAt <= x.IfcRelease.ReleaseDate)
                        .Select(r => (int?)r.RevisionNumber).Max() ?? 0,
                SupersededAt = x.ShopDrawing.SupersededAt,
            });
}
