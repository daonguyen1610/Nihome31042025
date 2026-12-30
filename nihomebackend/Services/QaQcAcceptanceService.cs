using System.Data;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
namespace NihomeBackend.Services;

public sealed class QaQcAcceptanceException(string code, string message, string? field = null) : Exception(message)
{
    public string Code { get; } = code;
    public string? Field { get; } = field;
}

public static class QaQcAcceptanceCodes
{
    public const string NotInStep = "QAQC_NOT_IN_STEP";
    public const string NoSiteManager = "QAQC_NO_SITE_MANAGER";
    public const string NotSiteManager = "QAQC_NOT_SITE_MANAGER";
    public const string SelfReview = "QAQC_SELF_REVIEW";
    public const string ReasonRequired = "QAQC_REASON_REQUIRED";
    public const string NotPreparer = "QAQC_NOT_PREPARER";
    public const string DateInvalid = "QAQC_DATE_INVALID";
    public const string DateOutOfRange = "QAQC_DATE_OUT_OF_RANGE";
    public const string SignedScanRequired = "QAQC_SIGNED_SCAN_REQUIRED";
    public const string SignedScanInvalid = "QAQC_SIGNED_SCAN_INVALID";
}

public interface IQaQcAcceptanceService
{
    Task<QaQcDossierResponse?> SubmitAsync(int projectId, int id, string rowVersion, int userId, bool supervisor, CancellationToken ct);
    Task<QaQcDossierResponse?> SiteCheckAsync(int projectId, int id, QaQcSiteCheckRequest request, int userId, CancellationToken ct);
    Task<QaQcDossierResponse?> CmDecideAsync(int projectId, int id, CmDecisionRequest request, int userId, CancellationToken ct);
    Task<QaQcDossierResponse?> InviteOwnerAsync(int projectId, int id, QaQcOwnerInviteRequest request, int userId, CancellationToken ct);
    Task<QaQcDossierResponse?> RecordOwnerResultAsync(int projectId, int id, QaQcOwnerResultRequest request, int userId, CancellationToken ct);
}

/// <summary>
/// The way a QA/QC dossier goes from its preparer to the owner's acceptance (issue 521): the site
/// commander (CHT) checks, Phòng CM approves, and only a dossier that passed both is taken to the owner.
/// </summary>
public sealed class QaQcAcceptanceService(
    AppDbContext db, IConstructionOperationsService operations, IProjectDocumentService projectDocuments,
    IPermissionService permissions, ILockedRecordPdfService? lockedPdfs = null)
    : IQaQcAcceptanceService
{
    /// <summary>
    /// The CHT of a project: the site manager of its latest published schedule baseline, if still on the team.
    /// Read live, like the IFC release and the site progress report do.
    /// </summary>
    public static async Task<int?> SiteManagerOfAsync(AppDbContext db, int projectId, CancellationToken ct)
    {
        var siteManager = await db.CmScheduleBaselines.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status == "Published")
            .OrderByDescending(x => x.Version).Select(x => (int?)x.SiteManagerUserId).FirstOrDefaultAsync(ct);
        if (siteManager is null) return null;
        var now = DateTime.UtcNow;
        var onTeam = await db.OperationalProjectMembers.AsNoTracking().AnyAsync(x => x.OperationalProjectId == projectId &&
            x.UserId == siteManager && x.StartedAt <= now && x.EndedAt == null && x.User.IsActive, ct);
        return onTeam ? siteManager : null;
    }

    public Task<QaQcDossierResponse?> SubmitAsync(int projectId, int id, string rowVersion, int userId, bool supervisor, CancellationToken ct) =>
        Step(projectId, id, rowVersion, ct, async (item, now) =>
        {
            Require(item.Status == QaQcDossierStatus.Draft, QaQcAcceptanceCodes.NotInStep, "Chỉ gửi được hồ sơ đang ở trạng thái Nháp.");
            Require(supervisor || item.CreatedByUserId == userId, QaQcAcceptanceCodes.NotPreparer, "Chỉ người lập hoặc CM giám sát mới được gửi hồ sơ này.");
            var siteManager = await SiteManagerOfAsync(db, projectId, ct);
            if (siteManager is null)
                throw Error(QaQcAcceptanceCodes.NoSiteManager, "Dự án chưa có Chỉ huy trưởng. Phòng CM cần công bố tiến độ kế hoạch và chọn người quản lý công trường trước khi gửi hồ sơ.");
            // A dossier the CHT made has no one else on site to check it, so it goes straight to Phòng CM.
            item.Status = item.CreatedByUserId == siteManager ? QaQcDossierStatus.PendingCm : QaQcDossierStatus.PendingSiteCheck;
            item.SubmittedAt = now;
            item.CmReviewedByUserId = null; item.CmReviewedAt = null; item.CmDecisionReason = null; item.OwnerInvitedDate = null;
            Log(item, QaQcReviewAction.Submitted, userId, now);
        });

    public Task<QaQcDossierResponse?> SiteCheckAsync(int projectId, int id, QaQcSiteCheckRequest request, int userId, CancellationToken ct) =>
        Step(projectId, id, request.RowVersion, ct, async (item, now) =>
        {
            Require(item.Status == QaQcDossierStatus.PendingSiteCheck, QaQcAcceptanceCodes.NotInStep, "Hồ sơ không ở bước Chỉ huy trưởng kiểm tra.");
            await EnsureSiteManagerAsync(projectId, userId, ct);
            Require(item.CreatedByUserId != userId && item.LastEditedByUserId != userId, QaQcAcceptanceCodes.SelfReview, "Người lập hoặc chỉnh sửa gần nhất không được tự kiểm tra hồ sơ.");
            var reason = Clean(request.Reason);
            if (request.Approved)
            {
                item.Status = QaQcDossierStatus.PendingCm;
                Log(item, QaQcReviewAction.SiteChecked, userId, now, comment: reason);
                return;
            }
            Require(reason is not null, QaQcAcceptanceCodes.ReasonRequired, "Nhập lý do trả lại hồ sơ.", "reason");
            item.Status = QaQcDossierStatus.Draft;
            Log(item, QaQcReviewAction.SiteReturned, userId, now, comment: reason);
        });

    public Task<QaQcDossierResponse?> CmDecideAsync(int projectId, int id, CmDecisionRequest request, int userId, CancellationToken ct) =>
        Step(projectId, id, request.RowVersion, ct, (item, now) =>
        {
            Require(item.Status == QaQcDossierStatus.PendingCm, QaQcAcceptanceCodes.NotInStep, "Hồ sơ không ở bước Phòng CM duyệt.");
            // Two levels stay apart: whoever did the site check of this round cannot also approve it.
            var checkedByUser = item.Reviews.Any(x => x.Action == QaQcReviewAction.SiteChecked && x.ActorUserId == userId);
            Require(item.CreatedByUserId != userId && item.LastEditedByUserId != userId && !checkedByUser, QaQcAcceptanceCodes.SelfReview, "Người lập, người chỉnh sửa gần nhất hoặc người đã kiểm tra hồ sơ không được tự duyệt hồ sơ.");
            var reason = Clean(request.Reason);
            Require(reason is not null, QaQcAcceptanceCodes.ReasonRequired, "Nhập ý kiến của Phòng CM.", "reason");
            item.CmReviewedByUserId = userId; item.CmReviewedAt = now; item.CmDecisionReason = reason;
            if (request.Approved)
            {
                item.Status = QaQcDossierStatus.InternallyAccepted;
                Log(item, QaQcReviewAction.CmApproved, userId, now, comment: reason);
                return Task.CompletedTask;
            }
            // Back to the step before: the site check, unless this round skipped it (a dossier the CHT made), then Nháp.
            var lastSubmit = item.Reviews.Where(x => x.Action == QaQcReviewAction.Submitted).Max(x => (DateTime?)x.At);
            var sitePassed = item.Reviews.Any(x => x.Action == QaQcReviewAction.SiteChecked && (lastSubmit is null || x.At >= lastSubmit));
            item.Status = sitePassed ? QaQcDossierStatus.PendingSiteCheck : QaQcDossierStatus.Draft;
            Log(item, QaQcReviewAction.CmReturned, userId, now, comment: reason);
            return Task.CompletedTask;
        });

    public Task<QaQcDossierResponse?> InviteOwnerAsync(int projectId, int id, QaQcOwnerInviteRequest request, int userId, CancellationToken ct) =>
        Step(projectId, id, request.RowVersion, ct, async (item, now) =>
        {
            Require(item.Status == QaQcDossierStatus.InternallyAccepted, QaQcAcceptanceCodes.NotInStep, "Chỉ ghi được ngày mời chủ đầu tư khi hồ sơ đã Đạt nội bộ.");
            await EnsureSiteManagerAsync(projectId, userId, ct);
            var zone = await DisplaySettings.ZoneAsync(db, ct);
            var date = ParseDate(request.InvitedDate, "invitedDate");
            var passed = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(item.CmReviewedAt ?? now, zone));
            Require(date >= passed && date <= DateOnly.FromDateTime(DisplaySettings.TodayIn(zone)), QaQcAcceptanceCodes.DateOutOfRange,
                $"Ngày mời không được trước ngày Đạt nội bộ ({passed:dd/MM/yyyy}) và không được sau hôm nay.", "invitedDate");
            item.OwnerInvitedDate = date.ToDateTime(TimeOnly.MinValue);
            item.Status = QaQcDossierStatus.PendingOwner;
            Log(item, QaQcReviewAction.OwnerInvited, userId, now, date);
        });

    public Task<QaQcDossierResponse?> RecordOwnerResultAsync(int projectId, int id, QaQcOwnerResultRequest request, int userId, CancellationToken ct) =>
        Step(projectId, id, request.RowVersion, ct, async (item, now) =>
        {
            Require(item.Status == QaQcDossierStatus.PendingOwner, QaQcAcceptanceCodes.NotInStep, "Chỉ ghi được kết quả của chủ đầu tư khi hồ sơ đang Chờ chủ đầu tư.");
            await EnsureSiteManagerAsync(projectId, userId, ct);
            var zone = await DisplaySettings.ZoneAsync(db, ct);
            var date = ParseDate(request.ResultDate, "resultDate");
            var invited = DateOnly.FromDateTime(item.OwnerInvitedDate ?? now);
            Require(date >= invited && date <= DateOnly.FromDateTime(DisplaySettings.TodayIn(zone)), QaQcAcceptanceCodes.DateOutOfRange,
                $"Ngày có kết quả không được trước ngày mời ({invited:dd/MM/yyyy}) và không được sau hôm nay.", "resultDate");
            var comment = Clean(request.Comment);
            if (!request.Accepted)
            {
                Require(comment is not null, QaQcAcceptanceCodes.ReasonRequired, "Nhập lý do chủ đầu tư không đạt.", "comment");
                item.Status = QaQcDossierStatus.Draft;
                item.OwnerInvitedDate = null;
                Log(item, QaQcReviewAction.OwnerRejected, userId, now, date, comment);
                return;
            }
            Require(request.SignedDocumentId is not null, QaQcAcceptanceCodes.SignedScanRequired, "Chọn bản scan biên bản đã ký của chủ đầu tư.", "signedDocumentId");
            var documentId = request.SignedDocumentId!.Value;
            var valid = await db.ProjectDocuments.AnyAsync(x => x.Id == documentId && x.OperationalProjectId == projectId && x.DeletedAt == null &&
                x.DesiredOperation != ProjectDocumentDesiredOperation.Delete && x.SyncStatus != ProjectDocumentSyncStatus.Deleted, ct);
            Require(valid, QaQcAcceptanceCodes.SignedScanInvalid, "Bản scan phải là tài liệu còn hiệu lực của dự án này.", "signedDocumentId");
            // As evidence the scan is protected from deletion by the same guard as the rest of the dossier.
            if (item.Evidence.All(x => x.ProjectDocumentId != documentId))
            {
                Require(await projectDocuments.CanReadAllAsync(permissions, projectId, userId, [documentId], ct),
                    ProjectDocumentReadability.Code, ProjectDocumentReadability.Message, "signedDocumentId");
                item.Evidence.Add(new QaQcDossierEvidence { ProjectDocumentId = documentId, EvidenceType = QaQcEvidenceType.AcceptanceRecord });
            }
            item.Status = QaQcDossierStatus.OwnerAccepted;
            Log(item, QaQcReviewAction.OwnerAccepted, userId, now, date, comment, documentId);
        }, async item => lockedPdfs is not null && item.Status == QaQcDossierStatus.OwnerAccepted
            ? await lockedPdfs.StageAsync(item, userId, ct)
            : null);

    /// <summary>One transaction: load the dossier, check its row version, run the step, save, return it as the page shows it.</summary>
    private async Task<QaQcDossierResponse?> Step(int projectId, int id, string? rowVersion, CancellationToken ct,
        Func<QaQcDossier, DateTime, Task> apply, Func<QaQcDossier, Task<LockedRecordPdfFile?>>? lockedCopy = null)
    {
        await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var item = await db.QaQcDossiers.Include(x => x.Evidence).Include(x => x.Reviews)
            .SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (item is null) return null;
        RecordArchiving.EnsureActive(item.ArchivedAt);
        CrmConcurrency.Apply(db, item, rowVersion);
        var now = DateTime.UtcNow;
        await apply(item, now);
        item.UpdatedAt = now;
        using var pdf = lockedCopy is null ? null : await lockedCopy(item);
        var saveToken = pdf is null ? ct : CancellationToken.None;
        await CrmConcurrency.SaveChangesAsync(db, saveToken);
        if (tx is not null) await tx.CommitAsync(saveToken);
        pdf?.Keep();
        return await operations.GetDossierAsync(projectId, id, ct);
    }

    private async Task EnsureSiteManagerAsync(int projectId, int userId, CancellationToken ct)
    {
        var siteManager = await SiteManagerOfAsync(db, projectId, ct);
        if (siteManager is null)
            throw Error(QaQcAcceptanceCodes.NoSiteManager, "Dự án chưa có Chỉ huy trưởng. Phòng CM cần công bố tiến độ kế hoạch và chọn người quản lý công trường trước.");
        Require(siteManager == userId, QaQcAcceptanceCodes.NotSiteManager, "Chỉ Chỉ huy trưởng của dự án mới làm được bước này.");
    }

    private void Log(QaQcDossier item, QaQcReviewAction action, int userId, DateTime now, DateOnly? eventDate = null, string? comment = null, long? signedDocumentId = null) =>
        item.Reviews.Add(new QaQcDossierReview
        {
            Action = action,
            ActorUserId = userId,
            At = now,
            Comment = comment,
            SignedDocumentId = signedDocumentId,
            EventDate = eventDate?.ToDateTime(TimeOnly.MinValue),
        });

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static DateOnly ParseDate(string text, string field) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", out var date) ? date
        : throw Error(QaQcAcceptanceCodes.DateInvalid, "Nhập ngày theo dạng năm-tháng-ngày, ví dụ 2026-12-07.", field);

    private static void Require(bool condition, string code, string message, string? field = null)
    {
        if (!condition) throw Error(code, message, field);
    }

    private static QaQcAcceptanceException Error(string code, string message, string? field = null) => new(code, message, field);
}
