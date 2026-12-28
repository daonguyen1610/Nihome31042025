using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>The approval email the sender previews: To, CC and content, or no content when the email is switched off.</summary>
public sealed record WorkPackageApprovalPreview(string PreviewToken, string ToEmail, string Subject, string Body,
    IReadOnlyList<string>? CcEmails = null, bool EmailEnabled = true);

/// <summary>What a submit fixes on the record: when it was sent, to whom, and who is copied on the result.</summary>
public sealed record WorkPackageApprovalQueued(DateTime SubmittedAt, int ApproverUserId, string CcUserIdsJson);

/// <summary>
/// The approval emails of a work package's input price offer, finance review and BOQ, on the shared approval
/// queue (FR-036). The sender picks the approver and the CC from active NICON users (decision 10/12/2026).
/// </summary>
public sealed class WorkPackageApprovalEmailService(AppDbContext db, IDataProtectionProvider protection,
    IPermissionService permissions, ApprovalEmailService emails, ILogger<WorkPackageApprovalEmailService> logger,
    IHttpContextAccessor httpContextAccessor) : ApprovalEmailNotifier(emails, httpContextAccessor, logger)
{
    public const string InputPriceOfferType = "InputPriceOffer";
    public const string FinanceReviewType = "FinanceReview";
    public const string BoqType = "ProjectBoqRevision";
    public const int MaxCc = 20;
    public const string FinanceReviewPermission = "work.packages.review-finance";
    public const string FinanceApproverNotEligibleCode = "WORK_PACKAGE_FINANCE_APPROVER_NOT_ELIGIBLE";
    public const string PriceApprovalPermission = "work.packages.approve-price";
    public const string PriceApproverNotEligibleCode = "WORK_PACKAGE_PRICE_APPROVER_NOT_ELIGIBLE";
    public const string PriceApprovalRevokedCode = "WORK_PACKAGE_PRICE_APPROVAL_REVOKED";

    private sealed record Flow(string CodePrefix, string RefType, string Label);

    private static readonly Dictionary<string, Flow> Flows = new()
    {
        [InputPriceOfferType] = new("input-price-offer", EntityTypes.ProcurementInputPriceOffer, "Báo giá đầu vào"),
        [FinanceReviewType] = new("finance-review", EntityTypes.DepartmentFinanceReview, "Hồ sơ rà soát tài chính"),
        [BoqType] = new("work-package-boq", EntityTypes.ProjectBoqRevision, "BOQ báo giá đầu vào"),
    };

    private readonly IDataProtector protector = protection.CreateProtector("WorkPackageApproval.Preview.v2");
    private sealed record Preview(int UserId, string Hash, DateTime ExpiresAt, int ApproverId, int[] CcUserIds);
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static Flow FlowOf(string recordType) => Flows[recordType];

    /// <summary>The record type a queued row belongs to, from its ref.</summary>
    public static string RecordTypeOf(string refType) => Flows.First(flow => flow.Value.RefType == refType).Key;

    /// <summary>The approval emails of a work package's records on the shared queue.</summary>
    public static IQueryable<ApprovalEmail> EmailsOf(AppDbContext db, int packageId) => db.ApprovalEmails.Where(email =>
        (email.RefEntityType == EntityTypes.ProcurementInputPriceOffer &&
            db.ProcurementInputPriceOffers.Any(offer => offer.Id == email.RefEntityId && offer.WorkPackageId == packageId)) ||
        (email.RefEntityType == EntityTypes.DepartmentFinanceReview &&
            db.DepartmentFinanceReviews.Any(review => review.Id == email.RefEntityId && review.WorkPackageId == packageId)) ||
        (email.RefEntityType == EntityTypes.ProjectBoqRevision && email.TemplateCode.StartsWith("work-package-boq.") &&
            db.ProjectBoqRevisions.Any(revision => revision.Id == email.RefEntityId && revision.SourceWorkPackageId == packageId)));

    private sealed record Rendered(ApprovalEmail? Row, int ApproverId, int[] CcUserIds, Dictionary<string, string> Values,
        string Link, string Hash);

    private async Task<Rendered> RenderAsync(DepartmentWorkPackage package, string recordType, int recordId, string reference,
        int authorId, string rowVersion, int callerId, int? chosenApproverId, IReadOnlyCollection<int> ccUserIds,
        CancellationToken ct)
    {
        // The sender names the approver (NICON); the department lead when none is chosen.
        var approverId = chosenApproverId ?? package.LeadUserId;
        var approver = await db.Users.AsNoTracking().SingleOrDefaultAsync(item => item.Id == approverId, ct);
        if (approver is not null && approver.Id == authorId)
            throw new DepartmentWorkPackageOperationException("Người duyệt phải khác người lập hồ sơ. Hãy chọn một người duyệt khác.");
        if (approver is null || !approver.IsActive || !await permissions.HasAsync(approver.Id, "work.packages.verify", ct))
            throw new DepartmentWorkPackageOperationException("Người duyệt phải đang hoạt động và có quyền duyệt nhóm công việc. Hãy chọn người duyệt khác.");
        if (IsFinanceReview(package) && !(await FinanceMembersAsync([approver.Id], ct)).Contains(approver.Id))
            throw new DepartmentWorkPackageOperationException(
                "Hồ sơ rà soát tài chính chỉ do người được cấp quyền duyệt phần tài chính duyệt. Hãy chọn người duyệt khác.",
                FinanceApproverNotEligibleCode, "approverUserId");
        if (IsInputPricing(package) && !await permissions.HasAsync(approver.Id, PriceApprovalPermission, ct))
            throw new DepartmentWorkPackageOperationException(
                "Báo giá đầu vào và BOQ chỉ do người được cấp quyền duyệt giá duyệt. Hãy chọn người duyệt khác.",
                PriceApproverNotEligibleCode, "approverUserId");
        var flow = FlowOf(recordType);
        await Emails.EnsureReachableAsync(flow.CodePrefix + ".requested", [approver.Id], ct);
        var cc = await NormalizeCcAsync(ccUserIds, approver.Id, ct);
        var values = await ValuesAsync(package, flow, reference, callerId, ct);
        var link = PackageLink(package.Id);
        var row = await Emails.PreviewRequestAsync(flow.CodePrefix + ".requested", flow.RefType, recordId, approver.Id,
            callerId, new HashSet<int> { authorId, callerId }, values, link, ct, cc);
        var hash = Hash(JsonSerializer.Serialize(new
        {
            PackageId = package.Id,
            package.UpdatedAt,
            package.Purpose,
            recordType,
            recordId,
            authorId,
            rowVersion,
            ApproverId = approver.Id,
            cc,
            Email = row is null ? null : new { row.ToEmail, row.CcEmailsJson, row.Subject, row.Body },
        }));
        return new(row, approver.Id, cc, values, link, hash);
    }

    private async Task<Dictionary<string, string>> ValuesAsync(DepartmentWorkPackage package, Flow flow, string reference,
        int senderId, CancellationToken ct) => new()
        {
            ["senderName"] = await Emails.NameOfAsync(senderId, ct),
            ["workPackageCode"] = package.Code,
            ["workPackageName"] = package.Name,
            ["recordType"] = flow.Label,
            ["recordReference"] = reference,
        };

    /// <summary>CC is picked from active NICON users by id: at most 20, without the approver.</summary>
    private async Task<int[]> NormalizeCcAsync(IReadOnlyCollection<int> userIds, int approverId, CancellationToken ct)
    {
        var ids = userIds.Where(id => id != approverId).Distinct().Order().ToArray();
        if (ids.Length > MaxCc)
            throw new DepartmentWorkPackageOperationException($"CC chỉ được có tối đa {MaxCc} người.");
        var active = await db.Users.AsNoTracking().Where(user => ids.Contains(user.Id) && user.IsActive)
            .Select(user => user.Id).ToListAsync(ct);
        if (active.Count != ids.Length)
            throw new DepartmentWorkPackageOperationException("Người nhận CC phải là người dùng NICON đang hoạt động. Hãy chọn lại CC.");
        return ids;
    }

    /// <summary>
    /// An absolute link for a notification email, or the relative path when the address is unknown:
    /// an assignment must not fail over a link.
    /// </summary>
    public string PublicLinkOrPath(string path) => RequestOrigin is { } origin ? origin + path : path;

    // Links use the address the user is working on (no configuration on production).
    private string PackageLink(int packageId) =>
        (RequestOrigin ?? throw new DepartmentWorkPackageOperationException(
            "Không xác định được địa chỉ trang NICON để gửi link nhóm công việc. Hãy thao tác lại từ trình duyệt."))
        + $"/admin/work-packages/{packageId}";

    public async Task<WorkPackageApprovalPreview> PreviewAsync(DepartmentWorkPackage package, string type,
        int id, string reference, int authorId, string rowVersion, int callerId, CancellationToken ct,
        WorkPackageApprovalRecipientsRequest? recipients = null)
    {
        var rendered = await RenderAsync(package, type, id, reference, authorId, rowVersion, callerId,
            recipients?.ApproverUserId, recipients?.CcUserIds ?? [], ct);
        var token = protector.Protect(JsonSerializer.Serialize(new Preview(callerId, rendered.Hash,
            DateTime.UtcNow.AddMinutes(15), rendered.ApproverId, rendered.CcUserIds)));
        var row = rendered.Row;
        var toEmail = row?.ToEmail ?? await db.Users.AsNoTracking().Where(user => user.Id == rendered.ApproverId)
            .Select(user => user.Email!.Trim()).SingleAsync(ct);
        return new(token, toEmail, row?.Subject ?? "", row?.Body ?? "",
            JsonSerializer.Deserialize<string[]>(row?.CcEmailsJson ?? "[]"), row is not null);
    }

    /// <summary>
    /// Active NICON users with an email who may approve work package records,
    /// any department: NICON chooses the approver per submission.
    /// </summary>
    public async Task<IReadOnlyList<WorkPackageApproverOption>> ListApproverCandidatesAsync(
        DepartmentWorkPackage package, int callerUserId, CancellationToken ct)
    {
        // People without an email are listed too, so the dialog can name them; choosing one is refused (FR-042).
        var users = await ListContactsAsync(package, includeWithoutEmail: true, ct);
        var approvers = await permissions.FilterByRolePermissionAsync(
            users.Select(user => user.UserId).ToList(), "work.packages.verify", ct);
        var candidates = users.Where(user => approvers.Contains(user.UserId)).ToList();
        if (IsInputPricing(package))
        {
            var priced = await permissions.FilterByRolePermissionAsync(
                candidates.Select(user => user.UserId).ToList(), PriceApprovalPermission, ct);
            return candidates.Where(user => priced.Contains(user.UserId)).ToList();
        }
        if (!IsFinanceReview(package)) return candidates;
        // The sender never approves their own record, so the Finance picker leaves them out.
        var finance = await FinanceMembersAsync(candidates.Select(user => user.UserId).ToList(), ct);
        return candidates.Where(user => finance.Contains(user.UserId) && user.UserId != callerUserId).ToList();
    }

    /// <summary>Input prices and their BOQ: approving them also needs the price approval right (001-projects FR-099).</summary>
    private static bool IsInputPricing(DepartmentWorkPackage package) =>
        package.Purpose == WorkPackagePurpose.ProcurementInputPricing;

    private static bool IsFinanceReview(DepartmentWorkPackage package) =>
        package.Purpose is WorkPackagePurpose.FinanceTenderReview or WorkPackagePurpose.FinanceCommercialReview;

    /// <summary>People among <paramref name="userIds"/> who hold the finance review permission.</summary>
    private async Task<IReadOnlySet<int>> FinanceMembersAsync(IReadOnlyCollection<int> userIds, CancellationToken ct) =>
        await permissions.FilterByRolePermissionAsync(userIds, FinanceReviewPermission, ct);

    /// <summary>The people among <paramref name="userIds"/> whose role opens work packages, and those who read every one.</summary>
    public async Task<(IReadOnlySet<int> Openers, IReadOnlySet<int> ViewAll)> PackageRightsAsync(
        IReadOnlyCollection<int> userIds, CancellationToken ct) =>
        (await permissions.FilterByRolePermissionAsync(userIds, "work.packages.view", ct),
            await permissions.FilterByRolePermissionAsync(userIds, "work.packages.view.all", ct));

    /// <summary>Every active NICON user with a valid email; the package service keeps only those who may open the package.</summary>
    public Task<IReadOnlyList<WorkPackageApproverOption>> ListEmailContactsAsync(
        DepartmentWorkPackage package, CancellationToken ct) =>
        ListContactsAsync(package, includeWithoutEmail: false, ct);

    private async Task<IReadOnlyList<WorkPackageApproverOption>> ListContactsAsync(
        DepartmentWorkPackage package, bool includeWithoutEmail, CancellationToken ct)
    {
        var users = await db.Users.AsNoTracking()
            .Where(user => user.IsActive && (includeWithoutEmail || (user.Email != null && user.Email != "")))
            .Select(user => new
            {
                user.Id,
                user.FullName,
                user.Email,
                RoleLabelKey = user.RoleEntity == null ? null : user.RoleEntity.LabelKey,
                RoleName = user.RoleEntity == null ? null : user.RoleEntity.Name,
                DepartmentLabelKey = user.Department == null
                    ? null : user.Department.LabelKey,
            }).ToListAsync(ct);
        return users
            .Where(user => includeWithoutEmail || ContactValidation.IsValidEmail(user.Email!))
            .Select(user => new WorkPackageApproverOption(user.Id, user.FullName ?? user.Email ?? "", user.Email?.Trim() ?? "",
                user.RoleLabelKey, user.RoleName, user.DepartmentLabelKey, user.Id == package.LeadUserId))
            .OrderByDescending(user => user.IsDepartmentLead).ThenBy(user => user.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    /// <summary>Queues the request the sender previewed; saved by the caller together with the record.</summary>
    public async Task<WorkPackageApprovalQueued> QueueAsync(DepartmentWorkPackage package, string type, int id, string reference,
        int authorId, string rowVersion, int callerId, string? token, CancellationToken ct)
    {
        Preview? preview;
        try { preview = JsonSerializer.Deserialize<Preview>(protector.Unprotect(token ?? "")); }
        catch (Exception error) when (error is CryptographicException or JsonException or ArgumentException)
        { throw new DepartmentWorkPackageOperationException("Vui lòng xem trước email trước khi gửi duyệt."); }
        if (preview is null || preview.UserId != callerId || preview.ExpiresAt < DateTime.UtcNow)
            throw new DepartmentWorkPackageOperationException("Bản xem trước đã hết hạn. Vui lòng xem trước email lại trước khi gửi duyệt.");
        var rendered = await RenderAsync(package, type, id, reference, authorId, rowVersion, callerId,
            preview.ApproverId, preview.CcUserIds, ct);
        if (preview.Hash != rendered.Hash)
            throw new DepartmentWorkPackageOperationException("Hồ sơ, người nhận hoặc mẫu email đã thay đổi. Vui lòng xem trước email lại trước khi gửi duyệt.");
        var flow = FlowOf(type);
        await Emails.EnqueueRequestAsync(flow.CodePrefix + ".requested", flow.RefType, id, rendered.ApproverId, callerId,
            new HashSet<int> { authorId, callerId }, rendered.Values, rendered.Link, ct, rendered.CcUserIds);
        return new(DateTime.UtcNow, rendered.ApproverId, JsonSerializer.Serialize(rendered.CcUserIds));
    }

    /// <summary>
    /// The result goes to the sender (the author for records sent before phase 5), copying the approver, a delegate
    /// who decided and the CC chosen at send. Saved by the caller together with the decision.
    /// </summary>
    public async Task QueueResultAsync(DepartmentWorkPackage package, string type, int id, string reference, int submitterId,
        string ccUserIdsJson, bool approved, string? reason, int deciderId, int? actedByUserId, CancellationToken ct)
    {
        if (RequestOrigin is null)
        {
            Logger.LogWarning("Approval email skipped: operation=enqueue outcome=no-origin refType={RefType} refId={RefId}",
                FlowOf(type).RefType, id);
            return;
        }
        var flow = FlowOf(type);
        var values = await ValuesAsync(package, flow, reference, deciderId, ct);
        if (!approved) values["reason"] = reason ?? "";
        var cc = (JsonSerializer.Deserialize<int[]>(ccUserIdsJson) ?? []).Where(userId => userId != submitterId).ToList();
        await EnqueueResultAsync(flow.CodePrefix + (approved ? ".approved" : ".rejected"), flow.RefType, id, submitterId,
            deciderId, actedByUserId, values, PackageLink(package.Id), ct, cc);
    }
}
