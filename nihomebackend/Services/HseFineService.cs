using System.Data;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

public interface IHseFineService
{
    Task<List<HseFineContractResponse>> ContractsAsync(int projectId, int violationId, CancellationToken ct);
    Task<IReadOnlyList<HseFineResponse>> ListAsync(int projectId, int violationId, CancellationToken ct);
    Task<QuoteApprovalChainStepResponse?> CandidatesAsync(int projectId, int violationId, int id, int userId, CancellationToken ct);
    Task<HseFineResponse?> ProposeAsync(int projectId, int violationId, ProposeHseFineRequest request, int userId, CancellationToken ct);
    Task<HseFineResponse?> ActAsync(int projectId, int violationId, int id, HseFineAction action,
        HseFineActionRequest request, int userId, int actor, CancellationToken ct);
}

public sealed class HseFineService(AppDbContext db, IPermissionService permissions, IProjectAccessService access)
    : IHseFineService
{
    private const string Module = "construction.hse";
    private const string Approval = "fine.approve";

    internal static bool CanRead(IReadOnlySet<string> codes) => codes.Contains("construction.hse.view") &&
        (codes.Contains("construction.hse.confirm") ||
         codes.Contains("construction.hse.fine.approve") ||
         codes.Contains("finance.payments.manage") ||
         codes.Contains("finance.corrections.reverse"));

    private static readonly IReadOnlyList<string> Rights = ApprovalRecordPermissions.For(Module, Approval);

    private IQueryable<HseFine> Scoped(int projectId, int violationId) =>
        HseFineLedger.WithHistory(db).Include(x => x.Contract).Include(x => x.HseViolation)
            .Where(x => x.HseViolationId == violationId && x.HseViolation.OperationalProjectId == projectId);

    public Task<List<HseFineContractResponse>> ContractsAsync(int projectId, int violationId, CancellationToken ct) =>
        db.Contracts.AsNoTracking().Where(x => x.OperationalProjectId == projectId &&
            x.Direction == ContractDirection.Downstream && x.VendorId != null && x.SignedDate != null &&
            ContractStatuses.Signed.Contains(x.Status) && db.HseViolations.Any(v => v.Id == violationId &&
                v.OperationalProjectId == projectId && v.RecordType == HseRecordType.Violation && v.ArchivedAt == null))
            .OrderBy(x => x.ContractNumber)
            .Select(x => new HseFineContractResponse(x.Id, x.ContractNumber, x.Vendor!.CompanyName, x.Currency))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<HseFineResponse>> ListAsync(int projectId, int violationId, CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        var rows = await Scoped(projectId, violationId).AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var names = await ActorNamesAsync(rows, ct);
        return rows.Select(x => Map(x, today, names)).ToList();
    }

    public async Task<HseFineResponse?> ProposeAsync(int projectId, int violationId, ProposeHseFineRequest request,
        int userId, CancellationToken ct)
    {
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        await ProjectMutationLock.AcquireAsync(db, projectId, ct);
        await ProjectMutationLock.EnsureNotCancelledAsync(db, projectId, ct);
        var violation = await db.HseViolations.SingleOrDefaultAsync(x =>
            x.Id == violationId && x.OperationalProjectId == projectId, ct);
        if (violation is null) return null;
        RecordArchiving.EnsureActive(violation.ArchivedAt);
        var contract = await db.Contracts.SingleOrDefaultAsync(x => x.Id == request.ContractId &&
            x.OperationalProjectId == projectId, ct);
        if (contract?.VendorId is not int vendor) throw ContractError();
        var fine = new HseFine
        {
            HseViolation = violation,
            HseViolationId = violationId,
            ProposedByUserId = userId,
            Contract = contract,
            ContractId = contract.Id,
            VendorId = vendor,
            Currency = contract.Currency,
            PenaltyClause = request.PenaltyClause?.Trim() ?? "",
            DeductionClause = request.DeductionClause?.Trim() ?? "",
            MaximumAmount = request.MaximumAmount,
            Amount = request.Amount,
            EvidenceDocumentId = request.EvidenceDocumentId,
            UpdatedAt = DateTime.UtcNow,
        };
        await CheckBasisAsync(fine, ct);
        // Compete with cancellation, correction and archiving on the violation's row version.
        violation.UpdatedAt = fine.UpdatedAt;
        violation.UpdatedByUserId = userId;
        fine.Events.Add(new HseFineEvent { Action = HseFineAction.Propose, UserId = userId, DocumentId = fine.EvidenceDocumentId });
        db.HseFines.Add(fine);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx != null) await tx.CommitAsync(ct);
        return Map(fine, await DisplaySettings.TodayAsync(db, ct), await ActorNamesAsync([fine], ct));
    }

    private static HseViolationOperationException ContractError() =>
        new("Chọn hợp đồng đầu vào đã ký của nhà cung cấp trong cùng dự án.", "HSE_FINE_CONTRACT");

    private static HseViolationOperationException WrongState() =>
        new("Trạng thái khoản phạt không cho phép thao tác này. Tải lại hồ sơ.", "HSE_FINE_STATE");

    private static bool Money(decimal value) => value >= 0 && CashRules.ValidAmount(value);

    private async Task CheckBasisAsync(HseFine fine, CancellationToken ct)
    {
        var violation = fine.HseViolation;
        if (violation.RecordType != HseRecordType.Violation ||
            violation.Status is not (HseViolationStatus.Confirmed or HseViolationStatus.Remediated or HseViolationStatus.Closed))
            throw new HseViolationOperationException("Chọn vi phạm đã xác nhận.", "HSE_FINE_VIOLATION");
        var contract = fine.Contract;
        if (contract.Direction != ContractDirection.Downstream || contract.OperationalProjectId != violation.OperationalProjectId ||
            contract.VendorId != fine.VendorId || contract.Currency != fine.Currency ||
            !ContractStatuses.Signed.Contains(contract.Status) || contract.SignedDate == null)
            throw ContractError();
        if (string.IsNullOrWhiteSpace(fine.PenaltyClause) || string.IsNullOrWhiteSpace(fine.DeductionClause))
            throw new HseViolationOperationException(
                "Ghi điều khoản phạt và điều khoản khấu trừ theo hợp đồng.", "HSE_FINE_CLAUSES");
        if (!Money(fine.Amount) || !Money(fine.MaximumAmount) || fine.Amount <= 0 || fine.Amount > fine.MaximumAmount)
            throw AmountError();
        await CheckDocumentAsync(fine, fine.EvidenceDocumentId, true, ct);
    }

    private async Task CheckDocumentAsync(HseFine fine, long? documentId, bool evidence, CancellationToken ct)
    {
        if (documentId is null || !await db.HseViolationEvidences.AnyAsync(x => x.HseViolationId == fine.HseViolationId &&
            x.ProjectDocumentId == documentId && (x.Kind == HseEvidenceKind.FineDocument ||
                evidence && x.Kind == HseEvidenceKind.Violation), ct))
            throw new HseViolationOperationException("Chọn tệp chứng minh của vi phạm này.", "HSE_FINE_DOCUMENT");
    }

    private static HseViolationOperationException AmountError() =>
        new("Kiểm tra số tiền, mức tối đa và số còn phải thu. Chỉ nhập đến hai chữ số thập phân.", "HSE_FINE_AMOUNT");

    public async Task<QuoteApprovalChainStepResponse?> CandidatesAsync(int projectId, int violationId, int id,
        int userId, CancellationToken ct)
    {
        var fine = await Scoped(projectId, violationId).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return fine is null ? null : await CandidatesAsync(fine, userId, ct);
    }

    private async Task<QuoteApprovalChainStepResponse> CandidatesAsync(HseFine fine, int userId, CancellationToken ct)
    {
        if (fine.ProposedByUserId != userId || fine.Status != HseFineStatus.Proposed) throw WrongState();
        var steps = await QuoteApprovalChain.ConfiguredAsync(db, Module, Approval, ct);
        if (steps.Count != 1)
            throw new HseViolationOperationException(
                "Nhờ quản trị viên cấu hình một bước duyệt tiền phạt thầu phụ.", "HSE_FINE_WORKFLOW");
        var violation = fine.HseViolation;
        var step = (await QuoteApprovalChain.WithCandidatesAsync(db, permissions, steps,
            [violation.CreatedByUserId, violation.ReportedByUserId ?? 0, userId], Rights, ct))[0];
        var people = new List<QuoteApprovalCandidateResponse>();
        foreach (var person in step.Candidates)
            if (await access.CanViewOperationalProjectAsync(person.Id, violation.OperationalProjectId, ct)) people.Add(person);
        if (people.Count == 0)
            throw new HseViolationOperationException(
                $"Không có người duyệt. Nhờ quản trị viên kiểm tra bước {step.Name}.", "HSE_FINE_NO_APPROVER");
        return step with { Candidates = people };
    }

    private static bool Involved(HseFine fine, int userId) => fine.ProposedByUserId == userId ||
        fine.HseViolation.CreatedByUserId == userId || fine.HseViolation.ReportedByUserId == userId;

    internal static async Task<bool> CanDecideAsync(AppDbContext db, IPermissionService permissions,
        IProjectAccessService access, HseFine fine, int actor, CancellationToken ct) =>
        actor == fine.ApproverUserId && !Involved(fine, actor) && fine.ApprovalRule is { Length: > 0 } rule &&
        await access.CanViewOperationalProjectAsync(actor, fine.HseViolation.OperationalProjectId, ct) &&
        (await QuoteApprovalChain.CanDecideAsync(db, permissions, [(actor, rule)], Rights, ct)).Count == 1;

    public async Task<HseFineResponse?> ActAsync(int projectId, int violationId, int id, HseFineAction action,
        HseFineActionRequest request, int userId, int actor, CancellationToken ct)
    {
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        await ProjectMutationLock.AcquireAsync(db, projectId, ct);
        var fine = await Scoped(projectId, violationId).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (fine == null) return null;
        RecordArchiving.EnsureActive(fine.HseViolation.ArchivedAt);
        CrmConcurrency.EnsureMatches(fine.RowVersion, request.RowVersion);
        CrmConcurrency.Apply(db, fine, request.RowVersion);
        var today = await DisplaySettings.TodayAsync(db, ct);
        var entry = new HseFineEvent { Action = action, UserId = userId, Reason = request.Reason?.Trim() };
        if (action is HseFineAction.Approve or HseFineAction.Reject or HseFineAction.Resolve)
        {
            if (Involved(fine, userId) || !await CanDecideAsync(db, permissions, access, fine, actor, ct))
                throw new HseViolationOperationException("Chỉ người duyệt đã chọn hoặc người được ủy quyền mới được quyết định.",
                    "HSE_FINE_NOT_APPROVER");
        }
        var previousNotice = action == HseFineAction.Notify && fine.NotifiedOn != null
            ? new { fine.NotifiedOn, fine.ReplyDueOn, fine.ConsentDocumentId }
            : null;
        var needsReason = action is HseFineAction.Reject
            or HseFineAction.Cancel
            or HseFineAction.Dispute
            or HseFineAction.Reverse ||
            previousNotice != null;
        if (needsReason && entry.Reason is not { Length: >= 3 })
        {
            var maxLength = action == HseFineAction.Reverse ? 500 : 2000;
            throw new HseViolationOperationException($"Nhập lý do từ 3 đến {maxLength} ký tự.", "HSE_FINE_REASON");
        }
        if (action is HseFineAction.Notify or HseFineAction.Consent or HseFineAction.Resolve or HseFineAction.Collect)
        {
            await CheckDocumentAsync(fine, request.DocumentId, false, ct);
            entry.DocumentId = request.DocumentId;
        }

        switch (action)
        {
            case HseFineAction.Submit:
                await ProjectMutationLock.EnsureNotCancelledAsync(db, projectId, ct);
                await CheckBasisAsync(fine, ct);
                var step = await CandidatesAsync(fine, userId, ct);
                if (!step.Candidates.Any(x => x.Id == request.ApproverUserId))
                    throw new HseViolationOperationException("Chọn một người duyệt trong danh sách.", "HSE_FINE_APPROVER");
                fine.ApproverUserId = request.ApproverUserId;
                fine.ApprovalRule = step.RuleKey;
                fine.StepName = step.Name;
                fine.SubmittedAt = entry.CreatedAt;
                fine.Status = HseFineStatus.PendingApproval;
                break;
            case HseFineAction.Cancel when fine.Status is HseFineStatus.Proposed or HseFineStatus.PendingApproval:
                fine.Status = HseFineStatus.Cancelled;
                break;
            case HseFineAction.Reject when fine.Status == HseFineStatus.PendingApproval:
                fine.Status = HseFineStatus.Rejected;
                break;
            case HseFineAction.Approve when fine.Status == HseFineStatus.PendingApproval:
                await CheckBasisAsync(fine, ct);
                fine.ApprovedAt = entry.CreatedAt;
                fine.Status = HseFineStatus.Approved;
                break;
            case HseFineAction.Notify when fine.Status == HseFineStatus.Approved:
                if (previousNotice != null && HseFineLedger.HasLiveAllocation(fine))
                    throw new HseViolationOperationException(
                        "Đề nghị thanh toán còn phân bổ khoản phạt này. Không thể ghi lại thông báo.",
                        "HSE_FINE_NOTICE_LOCKED");
                var approved = CashRules.LocalDate(DateTime.SpecifyKind(fine.ApprovedAt!.Value, DateTimeKind.Utc),
                    await DisplaySettings.ZoneAsync(db, ct));
                if (request.NotifiedOn is not { } sent || sent < approved || sent > today ||
                    request.ReplyDueOn is not { } due || due < sent)
                    throw new HseViolationOperationException(
                        "Ngày gửi phải từ ngày duyệt đến hôm nay. Hạn phản hồi không được trước ngày gửi.", "HSE_FINE_NOTICE");
                fine.ConsentDocumentId = null;
                fine.NotifiedOn = sent;
                fine.ReplyDueOn = due;
                break;
            case HseFineAction.Consent when fine.Status == HseFineStatus.Approved &&
                fine.NotifiedOn != null && fine.ConsentDocumentId == null:
                if (fine.Events.Any(x => x.Action == HseFineAction.Notify && x.DocumentId == entry.DocumentId))
                    throw new HseViolationOperationException(
                        "Chọn văn bản đồng ý của thầu phụ khác tệp thông báo.", "HSE_FINE_CONSENT");
                fine.ConsentDocumentId = entry.DocumentId;
                break;
            case HseFineAction.Dispute when fine.Status == HseFineStatus.Approved &&
                fine.HseViolation.Status != HseViolationStatus.Cancelled:
                // Compete with cancellation on the violation's row version.
                fine.HseViolation.UpdatedAt = entry.CreatedAt;
                fine.HseViolation.UpdatedByUserId = userId;
                fine.Status = HseFineStatus.Disputed;
                fine.DisputeRound++;
                break;
            case HseFineAction.Resolve when fine.Status == HseFineStatus.Disputed:
                if (request.Amount is not decimal result || !Money(result) || result > fine.Amount) throw AmountError();
                fine.ResolvedAmount = entry.Amount = result;
                fine.Status = HseFineStatus.Approved;
                break;
            case HseFineAction.Collect when fine.Status == HseFineStatus.Approved:
                if (request.Amount is not decimal amount || !Money(amount) || amount <= 0 ||
                    amount > HseFineLedger.Available(fine)) throw AmountError();
                if (fine.Events.Any(x => x.Action == HseFineAction.Collect &&
                    x.DocumentId == request.DocumentId &&
                    !HseFineLedger.Reversed(fine, x)))
                    throw new HseViolationOperationException("Chứng từ này đã ghi thu.", "HSE_FINE_RECEIPT_USED");
                if (request.BookedOn is not { } received || received > today)
                    throw new HseViolationOperationException("Chọn ngày thu không sau hôm nay.", "HSE_FINE_RECEIPT_DATE");
                if (request.Reference?.Trim() is not { Length: > 0 and <= 100 } reference)
                    throw new HseViolationOperationException("Nhập số chứng từ từ 1 đến 100 ký tự.", "HSE_FINE_RECEIPT_REFERENCE");
                await CashRules.EnsureOpenAsync(db, received, ct);
                entry.Amount = amount;
                entry.BookedOn = received;
                entry.Reference = reference;
                entry.ExchangeRateToVnd = await CashRules.RateAsync(db, fine.Currency, request.ExchangeRateToVnd, ct);
                break;
            case HseFineAction.Reverse when fine.Status == HseFineStatus.Approved &&
                fine.HseViolation.Status != HseViolationStatus.Cancelled:
                var collection = fine.Events.SingleOrDefault(x =>
                    x.Id == request.CollectionId && x.Action == HseFineAction.Collect);
                if (collection == null || HseFineLedger.Reversed(fine, collection))
                    throw new HseViolationOperationException(
                        "Chọn khoản thu riêng chưa đảo trong lịch sử.",
                        "HSE_FINE_COLLECTION_INVALID");
                if (request.BookedOn is not { } reversedOn)
                    throw new HseViolationOperationException("Chọn ngày đảo.", "HSE_FINE_REVERSAL_DATE");
                var collectedOn = collection.BookedOn ??
                    CashRules.LocalDate(collection.CreatedAt, await DisplaySettings.ZoneAsync(db, ct));
                entry.Reason = await CashRules.ReversalReasonAsync(db, new(reversedOn, entry.Reason, null), collectedOn, ct);
                entry.Amount = -collection.Amount;
                entry.DocumentId = collection.DocumentId;
                entry.BookedOn = reversedOn;
                entry.Reference = collection.Reference;
                entry.ExchangeRateToVnd = collection.ExchangeRateToVnd;
                fine.HseViolation.UpdatedAt = entry.CreatedAt;
                fine.HseViolation.UpdatedByUserId = userId;
                break;
            default:
                throw WrongState();
        }

        fine.UpdatedAt = entry.CreatedAt;
        fine.Events.Add(entry);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (tx != null) await tx.CommitAsync(ct);
        return Map(fine, today, await ActorNamesAsync([fine], ct)) with { PreviousNotice = previousNotice };
    }

    private async Task<Dictionary<int, string>> ActorNamesAsync(IEnumerable<HseFine> fines, CancellationToken ct)
    {
        var ids = fines.SelectMany(x => x.Events).Select(x => x.UserId).Distinct().ToList();
        return await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, Name = x.FullName ?? x.Email })
            .ToDictionaryAsync(x => x.Id, x => x.Name ?? "", ct);
    }

    private static HseFineResponse Map(
        HseFine x,
        DateOnly today,
        Dictionary<int, string> names) => new(
            x.Id,
            x.HseViolationId,
            x.ContractId,
            x.Contract.ContractNumber,
            x.VendorId,
            x.Currency,
            x.PenaltyClause,
            x.DeductionClause,
            x.MaximumAmount,
            x.Amount,
            x.EvidenceDocumentId,
            x.ProposedByUserId,
            x.Status == HseFineStatus.Approved && !HseFineLedger.Open(x) ? "Collected" : x.Status.ToString(),
            x.ApproverUserId,
            x.ApprovedAt,
            x.NotifiedOn,
            x.ReplyDueOn,
            x.ConsentDocumentId,
            x.ResolvedAmount,
            HseFineLedger.Received(x),
            HseFineLedger.Outstanding(x),
            HseFineLedger.Available(x),
            HseFineLedger.Eligible(x, today),
            HseFineLedger.HasLiveAllocation(x),
            CrmConcurrency.Encode(x.RowVersion),
            x.Events.OrderBy(e => e.Id).Select(e => new HseFineEventResponse(
                e.Id,
                e.Action.ToString(),
                HseFineLedger.Reversed(x, e),
                e.UserId,
                names.GetValueOrDefault(e.UserId, ""),
                e.CreatedAt,
                e.Reason,
                e.DocumentId,
                e.Amount,
                e.PaymentRequestId,
                e.RevisionNumber,
                e.PaymentRequest is null ? null : e.PaymentRequest.RevisionNumber != e.RevisionNumber
                    ? "Superseded" : e.PaymentRequest.Status.ToString(),
                e.BookedOn,
                e.Reference,
                e.ExchangeRateToVnd)).ToList());
}
