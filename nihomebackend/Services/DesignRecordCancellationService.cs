using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed class DesignRecordCancellationException(string message, string code) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>
/// N-03: a design record is never deleted. Before it reaches the customer its author or the design
/// manager (Chủ nhiệm thiết kế) cancels it with a reason and it stays as a record; after that only a new
/// Rev replaces it.
/// </summary>
public interface IDesignRecordCancellationService
{
    /// <returns>False when the record does not exist.</returns>
    Task<bool> CancelAsync(
        DesignProjectResourceType resourceType, int resourceId, string? reason, int callerUserId,
        CancellationToken ct = default);
}

public sealed class DesignRecordCancellationService(AppDbContext db) : IDesignRecordCancellationService
{
    private const string SentMessage =
        "Hồ sơ đã trình khách hoặc đã phát hành nên không hủy được. Hãy lập Rev mới để thay bản này.";

    private const string PendingIfcMessage =
        "Phiếu IFC đang chờ duyệt. Hãy rút về Nháp rồi mới hủy.";

    /// <summary>What the cancel acts on, whatever the record type.</summary>
    private sealed record Target(
        int DesignProjectId, int? CreatedByUserId, bool CanCancel, string RefusalMessage, Action<string, int, DateTime> Apply);

    public async Task<bool> CancelAsync(
        DesignProjectResourceType resourceType, int resourceId, string? reason, int callerUserId,
        CancellationToken ct = default)
    {
        var text = reason?.Trim();
        if (string.IsNullOrEmpty(text))
            throw new DesignRecordCancellationException(
                "Cần ghi lý do hủy. Ví dụ: lập nhầm hạng mục, trùng với bản khác.", DesignRecordCancellation.ReasonRequired);
        if (text.Length > DesignRecordCancellation.MaxReasonLength)
            throw new DesignRecordCancellationException(
                $"Lý do hủy tối đa {DesignRecordCancellation.MaxReasonLength} ký tự.", DesignRecordCancellation.ReasonTooLong);

        var target = await LoadAsync(resourceType, resourceId, ct);
        if (target is null) return false;

        var managerId = await db.DesignProjects.AsNoTracking()
            .Where(project => project.Id == target.DesignProjectId)
            .Select(project => project.ProjectManagerUserId)
            .FirstOrDefaultAsync(ct);
        if (callerUserId != target.CreatedByUserId && callerUserId != managerId)
            throw new DesignRecordCancellationException(
                "Chỉ người lập hoặc Chủ nhiệm thiết kế của hồ sơ mới được hủy.", DesignRecordCancellation.NotAllowed);
        if (!target.CanCancel)
            throw new DesignRecordCancellationException(target.RefusalMessage, DesignRecordCancellation.AlreadySent);

        target.Apply(text, callerUserId, DateTime.UtcNow);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DesignRecordCancellationException(
                "Hồ sơ vừa được người khác cập nhật. Tải lại trang rồi thử lại.", DesignRecordCancellation.Conflict);
        }
        return true;
    }

    private async Task<Target?> LoadAsync(DesignProjectResourceType type, int id, CancellationToken ct) =>
        type switch
        {
            DesignProjectResourceType.BasicDesignDoc => await LoadBasicAsync(id, ct),
            DesignProjectResourceType.ConceptOption => await LoadConceptAsync(id, ct),
            DesignProjectResourceType.ShopDrawing => await LoadShopAsync(id, ct),
            DesignProjectResourceType.IfcRelease => await LoadIfcAsync(id, ct),
            _ => throw new DesignRecordCancellationException(
                "Loại hồ sơ thiết kế này không có thao tác hủy.", DesignRecordCancellation.AlreadySent),
        };

    private async Task<Target?> LoadBasicAsync(int id, CancellationToken ct)
    {
        var entity = await db.BasicDesignDocs.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (entity is null) return null;
        // Not yet sent to the permit authority.
        var open = entity.Status is BasicDesignDocStatus.InProgress
            or BasicDesignDocStatus.SubmittedForReview or BasicDesignDocStatus.InternallyApproved;
        return new Target(entity.DesignProjectId, entity.CreatedByUserId, open, SentMessage, (reason, userId, now) =>
        {
            entity.Status = BasicDesignDocStatus.Cancelled;
            entity.CancelReason = reason;
            entity.UpdatedAt = now;
            entity.UpdatedByUserId = userId;
        });
    }

    // A cancelled concept option is shown as Discarded: the status already means "locked, not chosen".
    private async Task<Target?> LoadConceptAsync(int id, CancellationToken ct)
    {
        var entity = await db.ConceptOptions.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (entity is null) return null;
        var open = entity.Status is ConceptOptionStatus.Drafting or ConceptOptionStatus.PendingInternalReview;
        return new Target(entity.DesignProjectId, entity.CreatedByUserId, open, SentMessage, (reason, userId, now) =>
        {
            entity.Status = ConceptOptionStatus.Discarded;
            entity.CancelReason = reason;
            entity.UpdatedAt = now;
            entity.UpdatedByUserId = userId;
        });
    }

    private async Task<Target?> LoadShopAsync(int id, CancellationToken ct)
    {
        var entity = await db.ShopDrawings.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (entity is null) return null;
        var open = entity.Status is ShopDrawingStatus.Drafting or ShopDrawingStatus.InReview or ShopDrawingStatus.Approved;
        if (open && await db.IfcReleaseItems.AnyAsync(
                item => item.ShopDrawingId == id && item.IfcRelease.Status != IfcReleaseStatus.Cancelled, ct))
            throw new DesignRecordCancellationException(
                "Bản vẽ đang nằm trong một phiếu IFC. Hãy bỏ bản vẽ khỏi phiếu hoặc hủy phiếu trước.",
                DesignRecordCancellation.InIfcRelease);
        return new Target(entity.DesignProjectId, entity.CreatedByUserId, open, SentMessage, (reason, userId, now) =>
        {
            entity.Status = ShopDrawingStatus.Cancelled;
            entity.CancelReason = reason;
            entity.UpdatedAt = now;
            entity.UpdatedByUserId = userId;
        });
    }

    private async Task<Target?> LoadIfcAsync(int id, CancellationToken ct)
    {
        var entity = await db.IfcReleases.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (entity is null) return null;
        var pending = entity.Status is IfcReleaseStatus.PendingCheck or IfcReleaseStatus.PendingApproval;
        return new Target(
            entity.DesignProjectId, entity.CreatedByUserId, entity.Status == IfcReleaseStatus.Draft,
            pending ? PendingIfcMessage : SentMessage, (reason, userId, now) =>
            {
                entity.Status = IfcReleaseStatus.Cancelled;
                entity.CancelReason = reason;
                entity.UpdatedAt = now;
                entity.UpdatedByUserId = userId;
            });
    }
}
