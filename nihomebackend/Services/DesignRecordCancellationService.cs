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
/// manager (Chủ nhiệm thiết kế) cancels it with a reason and it stays as a record, but only while it is a
/// draft nobody has submitted internally. A submitted record is returned and fixed as a new Rev; a record
/// that reached the customer is replaced by a new Rev (Góp ý v2 câu 7).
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
    private static readonly Refusal SentRefusal = new(
        "Hồ sơ đã trình khách hoặc đã phát hành nên không hủy được. Hãy lập Rev mới để thay bản này.",
        DesignRecordCancellation.AlreadySent);

    private static readonly Refusal SubmittedInternallyRefusal = new(
        "Hồ sơ đã trình duyệt nội bộ nên không hủy được. Nếu chưa đạt, hãy trả lại để sửa và lập Rev mới.",
        DesignRecordCancellation.SubmittedInternally);

    private static readonly Refusal AlreadyCancelledRefusal = new(
        "Bản ghi này đã được hủy hoặc loại bỏ trước đó.", DesignRecordCancellation.AlreadyCancelled);

    private static readonly Refusal PendingIfcRefusal = new(
        "Phiếu IFC đang chờ duyệt. Hãy rút về Nháp rồi mới hủy.", DesignRecordCancellation.AlreadySent);

    private static readonly Refusal StageLockedRefusal = new(
        "Hồ sơ thiết kế đã sang giai đoạn khác nên bản ghi này chỉ xem, không hủy được.",
        DesignRecordCancellation.StageLocked);

    private static readonly Refusal InIfcRefusal = new(
        "Bản vẽ đang nằm trong một phiếu IFC. Hãy bỏ bản vẽ khỏi phiếu hoặc hủy phiếu trước.",
        DesignRecordCancellation.InIfcRelease);

    private sealed record Refusal(string Message, string Code);

    private static Refusal? RefusalFor(bool draft, bool submittedInternally, bool alreadyCancelled) =>
        draft ? null
        : alreadyCancelled ? AlreadyCancelledRefusal
        : submittedInternally ? SubmittedInternallyRefusal
        : SentRefusal;

    /// <summary>What the cancel acts on, whatever the record type. A null Refusal means its status allows it.</summary>
    private sealed record Target(
        int DesignProjectId, int? CreatedByUserId, Refusal? Refusal, DesignProjectStage[] Stages,
        Action<string, int, DateTime> Apply);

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
                $"Lý do hủy tối đa {DesignRecordCancellation.MaxReasonLength:#,##0} ký tự.", DesignRecordCancellation.ReasonTooLong);

        var designIds = resourceType switch
        {
            DesignProjectResourceType.BasicDesignDoc => db.BasicDesignDocs.Where(item => item.Id == resourceId).Select(item => item.DesignProjectId),
            DesignProjectResourceType.ConceptOption => db.ConceptOptions.Where(item => item.Id == resourceId).Select(item => item.DesignProjectId),
            DesignProjectResourceType.ShopDrawing => db.ShopDrawings.Where(item => item.Id == resourceId).Select(item => item.DesignProjectId),
            DesignProjectResourceType.IfcRelease => db.IfcReleases.Where(item => item.Id == resourceId).Select(item => item.DesignProjectId),
            _ => null,
        };
        var designProjectId = designIds is null ? null : await designIds.Select(id => (int?)id).SingleOrDefaultAsync(ct);
        if (designProjectId is null) return false;
        await using var projectTransaction = await ProjectMutationLock.BeginForDesignAsync(db, designProjectId.Value, ct);
        var target = await LoadAsync(resourceType, resourceId, ct);
        if (target is null) return false;

        var project = await db.DesignProjects.AsNoTracking()
            .Where(item => item.Id == target.DesignProjectId)
            .Select(item => new { item.ProjectManagerUserId, item.CurrentStage })
            .FirstAsync(ct);
        if (callerUserId != target.CreatedByUserId && callerUserId != project.ProjectManagerUserId)
            throw new DesignRecordCancellationException(
                "Chỉ người lập hoặc Chủ nhiệm thiết kế của hồ sơ mới được hủy.", DesignRecordCancellation.NotAllowed);
        // Like editing, cancelling only works while the dossier is at the stage the record belongs to.
        var refusal = target.Refusal
            ?? (target.Stages.Contains(project.CurrentStage) ? null : StageLockedRefusal)
            ?? await SentToCustomerAsync(resourceType, resourceId, ct)
            ?? (resourceType == DesignProjectResourceType.ShopDrawing ? await InLiveIfcReleaseAsync(resourceId, ct) : null);
        if (refusal is not null)
            throw new DesignRecordCancellationException(refusal.Message, refusal.Code);

        target.Apply(text, callerUserId, DateTime.UtcNow);
        try
        {
            await db.SaveChangesAsync(ct);
            if (projectTransaction is not null) await projectTransaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DesignRecordCancellationException(
                "Hồ sơ vừa được người khác cập nhật. Tải lại trang rồi thử lại.", DesignRecordCancellation.Conflict);
        }
        return true;
    }

    /// <summary>A record in a review that already went to the customer is evidence; only a new Rev replaces it.</summary>
    private async Task<Refusal?> SentToCustomerAsync(DesignProjectResourceType type, int id, CancellationToken ct)
    {
        var entityType = type.ToString();
        var sent = await db.DesignReviews.AsNoTracking().AnyAsync(review =>
            review.ClientSubmittedAt != null && review.Documents.Any(document =>
                document.SourceEntityTypeSnapshot == entityType && document.SourceRecordIdSnapshot == id), ct);
        return sent ? SentRefusal : null;
    }

    private async Task<Refusal?> InLiveIfcReleaseAsync(int shopDrawingId, CancellationToken ct) =>
        await db.IfcReleaseItems.AnyAsync(
            item => item.ShopDrawingId == shopDrawingId && item.IfcRelease.Status != IfcReleaseStatus.Cancelled, ct)
            ? InIfcRefusal
            : null;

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
        var draft = entity.Status == BasicDesignDocStatus.InProgress;
        var submitted = entity.Status is BasicDesignDocStatus.SubmittedForReview or BasicDesignDocStatus.InternallyApproved;
        return new Target(entity.DesignProjectId, entity.CreatedByUserId, RefusalFor(draft, submitted, entity.Status == BasicDesignDocStatus.Cancelled), [DesignProjectStage.BasicDesign], (reason, userId, now) =>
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
        var draft = entity.Status == ConceptOptionStatus.Drafting;
        var submitted = entity.Status == ConceptOptionStatus.PendingInternalReview;
        return new Target(entity.DesignProjectId, entity.CreatedByUserId, RefusalFor(draft, submitted, entity.Status == ConceptOptionStatus.Discarded), [DesignProjectStage.Concept], (reason, userId, now) =>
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
        var draft = entity.Status == ShopDrawingStatus.Drafting;
        var submitted = entity.Status is ShopDrawingStatus.InReview or ShopDrawingStatus.Approved;
        return new Target(entity.DesignProjectId, entity.CreatedByUserId, RefusalFor(draft, submitted, entity.Status == ShopDrawingStatus.Cancelled), [DesignProjectStage.ShopDrawing], (reason, userId, now) =>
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
        var refusal = entity.Status == IfcReleaseStatus.Cancelled ? AlreadyCancelledRefusal
            : entity.Status == IfcReleaseStatus.Draft ? null : pending ? PendingIfcRefusal : SentRefusal;
        return new Target(
            entity.DesignProjectId, entity.CreatedByUserId, refusal,
            [DesignProjectStage.ShopDrawing, DesignProjectStage.Completed], (reason, userId, now) =>
            {
                entity.Status = IfcReleaseStatus.Cancelled;
                entity.CancelReason = reason;
                entity.UpdatedAt = now;
                entity.UpdatedByUserId = userId;
            });
    }
}
