using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

public interface IQuoteApprovalEmailService
{
    Task QueueAsync(int quoteId, IReadOnlyList<int> chosenApprovers, string? rowVersion, string? previewToken,
        int callerId, bool canSeeAll, CancellationToken ct);

    /// <summary>
    /// Queues the approval request for the next step of a quote's chain, saved together
    /// with the step change.
    /// </summary>
    Task QueueNextStepAsync(int quoteId, int approverId, CancellationToken ct);

    /// <summary>
    /// Queues the outcome email for the person who submitted the quote, with the
    /// same project-team CC list as the request. It must be called before the
    /// workflow transition because rejecting clears the submitter fields.
    /// </summary>
    Task QueueDecisionAsync(int quoteId, int callerId, bool approved, string? note, int? actedByUserId, CancellationToken ct);

    /// <summary>
    /// Of the given approvers (each with the role their step needs), those who can decide that
    /// step now: active, in that active role, with permission to view and approve quotes. The
    /// one rule for deciding, handing over, flagging and withdrawing, in a fixed number of queries.
    /// </summary>
    Task<IReadOnlySet<(int UserId, string RoleCode)>> CanDecideAsync(
        IReadOnlyCollection<(int UserId, string RoleCode)> approvers, CancellationToken ct);
}

/// <summary>The quote approval chain and its emails on the shared approval queue (FR-036 to FR-042).</summary>
public sealed class QuoteApprovalEmailService(AppDbContext db, IDataProtectionProvider protection,
    IPermissionService permissions, ApprovalEmailService emails,
    IHttpContextAccessor httpContextAccessor, ILogger<QuoteApprovalEmailService> logger)
    : ApprovalEmailNotifier(emails, httpContextAccessor, logger), IQuoteApprovalEmailService
{
    public const string RefType = "Quote";
    public const string Requested = "quote.approval-requested";
    public const string Approved = "quote.approved";
    public const string Rejected = "quote.rejected";
    private readonly IDataProtector protector = protection.CreateProtector("QuoteApproval.Preview.v2");
    private sealed record Preview(int CallerId, int ApproverId, string Hash, DateTime ExpiresAt);
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    /// <summary>
    /// The quote workflow as it applies to the caller's next submission: each step with the
    /// people who may approve it (active, in the step's role, not the caller, the quote's owner
    /// or its creator, with permission to view and approve quotes). People without a valid email are
    /// listed too, so the screen can name them; submitting refuses them.
    /// </summary>
    public async Task<IReadOnlyList<QuoteApprovalChainStepResponse>> ChainAsync(int callerId, int? ownerUserId,
        int? creatorUserId, CancellationToken ct)
    {
        var chain = await QuoteApprovalChain.WithCandidatesAsync(db, permissions,
            await QuoteApprovalChain.ConfiguredAsync(db, ct),
            new int?[] { callerId, ownerUserId, creatorUserId }.OfType<int>().Distinct().ToList(),
            ApprovePermissions, ct);
        // People without an email stay listed so the screen can name them; submitting refuses them (FR-042).
        return chain;
    }

    /// <summary>
    /// The people who may approve the first step (kept for single-step clients). People without an email are left out
    /// only while the request email is on (decision 11/12/2026).
    /// </summary>
    public async Task<IReadOnlyList<QuoteApprovalCandidateResponse>> CandidatesAsync(int callerId, int? ownerUserId,
        int? creatorUserId, CancellationToken ct)
    {
        var emailRequired = await Emails.IsEnabledAsync(Requested, ct);
        return (await ChainAsync(callerId, ownerUserId, creatorUserId, ct))[0].Candidates
            .Where(user => !emailRequired || ApprovalEmailRecipients.HasEmail(user.Email)).ToList();
    }

    /// <summary>
    /// Fixes the chain for a submission: the chosen person for each step that needs a choice,
    /// and every eligible person, one after another, for a step everyone in the role approves.
    /// </summary>
    private async Task<List<QuoteApprovalStep>> BuildChainAsync(int callerId, int? ownerUserId, int? creatorUserId,
        IReadOnlyList<int> chosenApprovers, CancellationToken ct)
    {
        var chain = await ChainAsync(callerId, ownerUserId, creatorUserId, ct);
        var picks = new Queue<int>(chosenApprovers);
        var result = new List<QuoteApprovalStep>();
        for (var index = 0; index < chain.Count; index++)
        {
            var step = chain[index];
            if (step.Candidates.Count == 0)
                throw await StepErrorAsync(step, index, "QUOTE_APPROVAL_STEP_NO_APPROVER", label =>
                    $"Bước {index + 1} ({label}) chưa có ai đủ điều kiện duyệt báo giá: cần tài khoản đang hoạt động, khác người lập, người gửi và người phụ trách, có email hợp lệ và quyền xem, duyệt báo giá. Nhờ quản trị kiểm tra Phân quyền hoặc Cấu hình → Luồng duyệt.", ct);
            IReadOnlyList<QuoteApprovalCandidateResponse> people;
            if (step.EveryoneApproves)
            {
                people = step.Candidates;
            }
            else
            {
                if (!picks.TryDequeue(out var chosenId))
                    throw await StepErrorAsync(step, index, "QUOTE_APPROVAL_STEP_UNCHOSEN",
                        label => $"Chọn người duyệt cho bước {index + 1} ({label}).", ct);
                var person = step.Candidates.FirstOrDefault(candidate => candidate.Id == chosenId);
                if (person is null)
                    throw await StepErrorAsync(step, index, "QUOTE_APPROVAL_STEP_INVALID_APPROVER", label =>
                        $"Bước {index + 1}: chọn một {label} khác người lập, người gửi và người phụ trách, đang hoạt động, có quyền xem và duyệt báo giá cùng email hợp lệ (ví dụ: ten@nicon.vn).", ct);
                people = [person];
            }
            result.AddRange(people.Select(person => new QuoteApprovalStep(step.Order, step.Name, step.RoleCode,
                step.RoleLabelKey, step.SlaHours, person.Id, person.Name, null, null, step.DepartmentLabelKey)));
        }
        if (picks.Count > 0)
            throw new QuoteOperationException("Luồng duyệt vừa thay đổi. Tải lại trang rồi chọn lại người duyệt.",
                "QUOTE_APPROVAL_CHAIN_CHANGED", new Dictionary<string, object>());
        var repeated = result.GroupBy(step => step.ApproverUserId).FirstOrDefault(group => group.Count() > 1);
        if (repeated is not null)
            throw new QuoteOperationException(
                $"Mỗi người chỉ duyệt một bước: {repeated.First().ApproverName} đang ở nhiều bước. Chọn người khác cho các bước còn lại.",
                "QUOTE_APPROVAL_PERSON_TWICE", new Dictionary<string, object> { ["name"] = repeated.First().ApproverName });
        return result;
    }

    // The role name is read only for the error, never on the happy path.
    private async Task<QuoteOperationException> StepErrorAsync(QuoteApprovalChainStepResponse step, int index,
        string code, Func<string, string> message, CancellationToken ct)
    {
        var label = await SourceLabels.VietnameseAsync(db, step.RoleLabelKey, step.RoleName, ct);
        var values = new Dictionary<string, object>
        {
            ["step"] = index + 1,
            ["roleLabelKey"] = step.RoleLabelKey ?? "",
            ["roleName"] = step.RoleName,
        };
        // A "member of a department" step reads "Thành viên · Kinh doanh", not just "Thành viên".
        if (RoleReference.Parse(step.RoleCode).IsAnyRole && step.DepartmentLabelKey is { } departmentKey)
        {
            values["departmentLabelKey"] = departmentKey;
            label += " · " + await SourceLabels.VietnameseAsync(db, departmentKey, departmentKey, ct);
        }
        return new(message(label), code, values);
    }

    public Task<IReadOnlySet<(int UserId, string RoleCode)>> CanDecideAsync(
        IReadOnlyCollection<(int UserId, string RoleCode)> approvers, CancellationToken ct) =>
        QuoteApprovalChain.CanDecideAsync(db, permissions, approvers, ApprovePermissions, ct);

    private static readonly string[] ApprovePermissions = ["crm.quotes.view", "crm.quotes.approve"];

    private async Task<bool> CanDecideAsync(int userId, string roleCode, CancellationToken ct) =>
        (await CanDecideAsync([(userId, roleCode)], ct)).Count == 1;

    private async Task<(Quote Quote, ApplicationUser Approver, List<QuoteApprovalStep> Chain, List<int> CcIds,
        Dictionary<string, string> Values, string Link, ApprovalEmail? Row, string Hash)> RenderAsync(
        int quoteId, IReadOnlyList<int> chosenApprovers, string? rowVersion, int callerId, bool canSeeAll, CancellationToken ct)
    {
        var quote = await db.Quotes.Include(q => q.Opportunity).SingleOrDefaultAsync(q => q.Id == quoteId, ct);
        if (quote is null || (!canSeeAll && quote.OwnerUserId != callerId))
            throw new QuoteOperationException("Không tìm thấy báo giá được phép gửi duyệt.");
        if (quote.Status != QuoteStatus.Draft)
            throw new QuoteOperationException("Chỉ báo giá ở trạng thái Nháp mới được gửi duyệt.");
        if (string.IsNullOrWhiteSpace(rowVersion) || rowVersion != CrmConcurrency.Encode(quote.RowVersion))
            throw new QuoteOperationException("Báo giá đã thay đổi. Vui lòng tải lại và xem trước email lần nữa.");
        var chain = await BuildChainAsync(callerId, quote.OwnerUserId, quote.CreatedByUserId, chosenApprovers, ct);
        var approver = await db.Users.AsNoTracking().SingleAsync(u => u.Id == chain[0].ApproverUserId, ct);
        // Every approver in the chain gets a request by email in turn, so each needs a valid address now.
        await Emails.EnsureReachableAsync(Requested, chain.Select(step => step.ApproverUserId).Distinct(), ct);
        var ccIds = await GetCcIdsAsync(quote, approver.Id, ct);
        var values = await ValuesAsync(quote, callerId, ct);
        var link = QuoteLink(quote.Id);
        var row = await Emails.PreviewRequestAsync(Requested, RefType, quote.Id, approver.Id, callerId,
            AuthorsOf(quote, callerId), values, link, ct, ccIds);
        var hash = Hash(JsonSerializer.Serialize(new
        {
            QuoteId = quote.Id,
            quote.RowVersion,
            quote.Status,
            quote.Version,
            quote.GrandTotal,
            quote.ValidUntil,
            ApproverId = approver.Id,
            Chain = chain.Select(step => new { step.Order, step.RoleCode, step.ApproverUserId }),
            ccIds,
            callerId,
            Email = row is null ? null : new { row.ToEmail, row.CcEmailsJson, row.Subject, row.Body },
        }));
        return (quote, approver, chain, ccIds, values, link, row, hash);
    }

    private async Task<Dictionary<string, string>> ValuesAsync(Quote quote, int senderId, CancellationToken ct) => new()
    {
        ["senderName"] = await Emails.NameOfAsync(senderId, ct),
        ["quoteCode"] = quote.Code,
        ["quoteVersion"] = quote.Version.ToString(CultureInfo.InvariantCulture),
        ["grandTotal"] = quote.GrandTotal.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")),
        ["currency"] = quote.Currency,
        ["validUntil"] = quote.ValidUntil.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
    };

    // The author, the sender and the owner never decide the quote (FR-029), so their delegates get no request.
    private static HashSet<int> AuthorsOf(Quote quote, int senderId) =>
        new int?[] { quote.CreatedByUserId, senderId, quote.OwnerUserId }.OfType<int>().ToHashSet();

    // Links use the address the user is working on (no configuration on production).
    private string QuoteLink(int quoteId) =>
        (RequestOrigin ?? throw new QuoteOperationException(
            "Không xác định được địa chỉ trang NICON để gửi liên kết báo giá. Hãy thao tác lại từ trình duyệt."))
        + $"/admin/quotes/{quoteId}";

    public async Task<QuoteApprovalPreviewResponse> PreviewAsync(int quoteId, IReadOnlyList<int> chosenApprovers,
        string? rowVersion, int callerId, bool canSeeAll, CancellationToken ct)
    {
        var rendered = await RenderAsync(quoteId, chosenApprovers, rowVersion, callerId, canSeeAll, ct);
        var token = protector.Protect(JsonSerializer.Serialize(
            new Preview(callerId, rendered.Approver.Id, rendered.Hash, DateTime.UtcNow.AddMinutes(15))));
        var cc = JsonSerializer.Deserialize<string[]>(rendered.Row?.CcEmailsJson ?? "[]") ?? [];
        return new(token, rendered.Approver.Id, rendered.Approver.FullName ?? rendered.Approver.Email,
            rendered.Approver.Email, cc, rendered.Row?.Subject ?? "", rendered.Row?.Body ?? "", rendered.Row is not null);
    }

    public async Task QueueAsync(int quoteId, IReadOnlyList<int> chosenApprovers, string? rowVersion, string? previewToken,
        int callerId, bool canSeeAll, CancellationToken ct)
    {
        Preview? preview;
        try { preview = JsonSerializer.Deserialize<Preview>(protector.Unprotect(previewToken ?? "")); }
        catch (Exception error) when (error is CryptographicException or JsonException or ArgumentException)
        { throw new QuoteOperationException("Vui lòng chọn người duyệt và xem trước email trước khi gửi duyệt."); }
        var rendered = await RenderAsync(quoteId, chosenApprovers, rowVersion, callerId, canSeeAll, ct);
        if (preview is null || preview.CallerId != callerId || preview.ApproverId != rendered.Approver.Id ||
            preview.ExpiresAt < DateTime.UtcNow || preview.Hash != rendered.Hash)
            throw new QuoteOperationException("Báo giá, người duyệt hoặc mẫu email đã thay đổi. Vui lòng xem trước email lần nữa.");
        var now = DateTime.UtcNow;
        rendered.Chain[0] = rendered.Chain[0] with { StartedAt = now };
        rendered.Quote.ApprovalApproverUserId = rendered.Approver.Id;
        rendered.Quote.ApprovalStepsJson = QuoteApprovalChain.Write(rendered.Chain);
        rendered.Quote.ApprovalStepIndex = 0;
        await QuoteApprovalChain.SetApproversAsync(db, rendered.Quote, rendered.Chain, ct);
        await Emails.EnqueueRequestAsync(Requested, RefType, quoteId, rendered.Approver.Id, callerId,
            AuthorsOf(rendered.Quote, callerId), rendered.Values, rendered.Link, ct, rendered.CcIds);
    }

    public async Task QueueNextStepAsync(int quoteId, int approverId, CancellationToken ct)
    {
        await Emails.EnsureReachableAsync(Requested, [approverId], ct);
        var quote = await db.Quotes.SingleAsync(q => q.Id == quoteId, ct);
        var senderId = quote.SubmittedByUserId ?? throw new QuoteOperationException("Báo giá đang chờ duyệt nhưng thiếu người gửi duyệt.");
        await Emails.EnqueueRequestAsync(Requested, RefType, quoteId, approverId, senderId,
            AuthorsOf(quote, senderId), await ValuesAsync(quote, senderId, ct), QuoteLink(quoteId), ct,
            await GetCcIdsAsync(quote, approverId, ct));
    }

    public async Task QueueDecisionAsync(int quoteId, int callerId, bool approved, string? note, int? actedByUserId,
        CancellationToken ct)
    {
        var quote = await db.Quotes.SingleOrDefaultAsync(q => q.Id == quoteId, ct)
            ?? throw new QuoteOperationException("Không tìm thấy báo giá.");
        if (quote.Status != QuoteStatus.PendingApproval ||
            quote.ApprovalApproverUserId != callerId ||
            quote.SubmittedByUserId is not int authorId || authorId == callerId)
        {
            throw new QuoteOperationException(
                "Chỉ người được chọn duyệt, khác người gửi, mới ghi nhận kết quả báo giá.");
        }
        // A submitter without email never blocks the decision (FR-042): the result lands in Cần xử lý.
        var values = await ValuesAsync(quote, authorId, ct);
        values["approverName"] = await Emails.NameOfAsync(actedByUserId ?? callerId, ct);
        values["decisionLabel"] = approved ? "Đã phê duyệt" : "Từ chối";
        values["decisionNote"] = string.IsNullOrWhiteSpace(note) ? "—" : note.Trim();
        await EnqueueResultAsync(approved ? Approved : Rejected, RefType, quoteId, authorId, callerId, actedByUserId,
            values, QuoteLink(quoteId), ct, await GetCcIdsAsync(quote, callerId, ct));
    }

    /// <summary>Active project members who may read this quote: the request and the result copy them.</summary>
    private async Task<List<int>> GetCcIdsAsync(Quote quote, int approverId, CancellationToken ct)
    {
        if (!quote.OperationalProjectId.HasValue) return [];
        var members = await db.OperationalProjectMembers.AsNoTracking()
            .Where(member => member.OperationalProjectId == quote.OperationalProjectId &&
                member.EndedAt == null && member.User.IsActive && member.UserId != approverId)
            .Select(member => member.UserId).Distinct().ToListAsync(ct);
        var result = new List<int>();
        foreach (var member in members.Order())
        {
            if (!await permissions.HasAsync(member, "crm.quotes.view", ct) ||
                (member != quote.OwnerUserId && !await permissions.HasAsync(member, "crm.quotes.view.all", ct)))
                continue;
            result.Add(member);
        }
        return result;
    }
}
