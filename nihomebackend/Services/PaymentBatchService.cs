using System.Data;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IPaymentBatchService
{
    Task<PaymentBatchBoardResponse> GetBoardAsync(int userId, CancellationToken ct = default);
    Task<PaymentBatchResponse?> GetAsync(int id, int userId, CancellationToken ct = default);
    /// <summary>Who may be picked for the run that can be locked now, or (with an id) for the lines still waiting in a locked run.</summary>
    Task<IReadOnlyList<PaymentBatchApproverResponse>?> ListApproversAsync(int? batchId, int userId, CancellationToken ct = default);
    Task<PaymentBatchResponse> SubmitAsync(PaymentBatchSubmitRequest request, int userId, CancellationToken ct = default);
    Task<PaymentBatchResponse?> ReassignAsync(int id, PaymentBatchApproverRequest request, int userId, CancellationToken ct = default);
    /// <param name="actor">Whose approval right is used: the delegator when a delegate decides.</param>
    /// <param name="actedByUserId">Who pressed the button.</param>
    Task<PaymentBatchResponse?> DecideAsync(int id, int itemId, PaymentBatchDecisionRequest request, int actor, int actedByUserId,
        CancellationToken ct = default);
    Task<bool> CanReplayDecisionAsync(int id, int itemId, int userId, CancellationToken ct);
    Task<(byte[] Content, string FileName)?> ExportAsync(int id, int userId, CancellationToken ct = default);
}

/// <summary>The weekly payment run (HD-03, #526): the accountant locks it, one chosen approver decides each line.</summary>
public sealed class PaymentBatchService(
    AppDbContext db, IPermissionService permissions, IProjectAccessService access, PaymentBatchEmails approvalEmails)
    : IPaymentBatchService
{
    public const string Module = "finance.payments";
    public const string SubmitPermission = Module + ".submit-batch";
    public const string ApprovePermission = Module + ".approve";
    private const int MinReasonLength = 3;

    /// <summary>Creating, revising, sending or checking a request, or being its accountant, rules out approving it.</summary>
    public static bool IsInvolved(PaymentRequest request, int userId) =>
        request.CreatedByUserId == userId || request.RevisionCreatedByUserId == userId ||
        request.SubmittedByUserId == userId || request.ValidatedByUserId == userId ||
        request.AssignedAccountantUserId == userId;

    public async Task<PaymentBatchBoardResponse> GetBoardAsync(int userId, CancellationToken ct = default)
    {
        var canSubmit = await permissions.HasAsync(userId, SubmitPermission, ct);
        var visible = canSubmit ? null : await access.GetAccessibleOperationalProjectIdsAsync(userId, ct);
        var run = await OpenRunAsync(ct);
        var items = run.Lines.Where(line => visible is null || visible.Contains(line.Item.OperationalProjectId)).ToList();
        var batches = await BatchQuery().OrderByDescending(x => x.CutoffDate).ToListAsync(ct);
        var summaries = new List<PaymentBatchSummaryResponse>();
        foreach (var batch in batches)
        {
            // The approver reads the whole run they were asked to decide.
            var shown = batch.Items.Where(x => visible is null || batch.ApproverUserId == userId || visible.Contains(x.OperationalProjectId))
                .ToList();
            if (shown.Count == 0) continue;
            summaries.Add(new PaymentBatchSummaryResponse(batch.Id, batch.Code, batch.CutoffDate, batch.PayDate,
                StatusOf(batch), Name(batch.Approver), shown.Count, TotalsOf(shown)));
        }

        var open = new PaymentBatchOpenRunResponse(DateOnly.FromDateTime(run.Cutoff), run.CutoffUtc, run.PayDate,
            run.CutoffPassed, canSubmit && run.CutoffPassed && items.Count > 0, run.LaterCount,
            await WithQsAsync(items.Select(line => line.Item).ToList(),
                items.Select(line => Map(line.Item, line.Request)).ToList(), ct), TotalsOf(items.Select(line => line.Item)),
            ProjectTotalsOf(items.Select(line => line.Item)),
            run.Blocked.Where(x => visible is null || visible.Contains(x.ProjectId)).Select(x => x.Code).ToList());
        return new PaymentBatchBoardResponse(open, summaries);
    }

    public async Task<PaymentBatchResponse?> GetAsync(int id, int userId, CancellationToken ct = default)
    {
        var batch = await BatchQuery().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return null;
        var canSubmit = await permissions.HasAsync(userId, SubmitPermission, ct);
        var canDecide = await CanDecideAsync(batch, userId, ct);
        var seesAll = canSubmit || canDecide || batch.ApproverUserId == userId;
        var visible = seesAll ? null : await access.GetAccessibleOperationalProjectIdsAsync(userId, ct);
        var shown = batch.Items.Where(x => visible is null || visible.Contains(x.OperationalProjectId))
            .OrderBy(x => x.ProjectCode).ThenBy(x => x.VendorName).ThenBy(x => x.Id).ToList();
        if (shown.Count == 0) return null;

        var today = await DisplaySettings.TodayAsync(db, ct);
        var canPay = await permissions.HasAsync(userId, Module + ".pay", ct) && batch.PayDate <= today;
        var blocked = await HseFineLedger.BlockedIdsAsync(db, shown.Select(x => x.PaymentRequestId).ToArray(), ct);
        var items = shown.Select(item => Map(item, item.PaymentRequest) with
        {
            CanDecide = canDecide && IsWaiting(item) && !IsInvolved(item.PaymentRequest, userId),
            CanPay = canPay && !blocked.Contains(item.PaymentRequestId) && item.Decision == PaymentBatchDecision.Approved &&
                item.PaymentRequest.Status == PaymentRequestStatus.Approved &&
                item.PaymentRequest.RevisionNumber == item.RevisionNumber,
        }).ToList();
        return new PaymentBatchResponse(batch.Id, batch.Code, batch.CutoffDate, batch.PayDate, StatusOf(batch),
            Name(batch.SubmittedBy), DateTime.SpecifyKind(batch.SubmittedAt, DateTimeKind.Utc), batch.ApproverUserId,
            Name(batch.Approver), canSubmit && batch.Items.Any(IsWaiting), CrmConcurrency.Encode(batch.RowVersion),
            await WithQsAsync(shown, items, ct), TotalsOf(shown), ProjectTotalsOf(shown));
    }

    public async Task<IReadOnlyList<PaymentBatchApproverResponse>?> ListApproversAsync(int? batchId, int userId,
        CancellationToken ct = default)
    {
        List<PaymentRequest> requests;
        var submitterId = userId;
        if (batchId is { } id)
        {
            var batch = await BatchQuery().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (batch is null) return null;
            submitterId = batch.SubmittedByUserId;
            requests = batch.Items.Where(IsWaiting).Select(x => x.PaymentRequest).ToList();
        }
        else
        {
            requests = (await OpenRunAsync(ct)).Lines.Select(x => x.Request).ToList();
        }

        var ids = await EligibleApproverIdsAsync(requests, [submitterId, userId], ct);
        return await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).OrderBy(x => x.FullName)
            .Select(x => new PaymentBatchApproverResponse(x.Id, x.FullName ?? x.PhoneNumber,
                x.RoleEntity == null ? null : x.RoleEntity.LabelKey, x.RoleEntity == null ? null : x.RoleEntity.Name,
                x.DepartmentRoleGroupId, x.Department == null ? null : x.Department.LabelKey, x.Email)).ToListAsync(ct);
    }

    public async Task<PaymentBatchResponse> SubmitAsync(PaymentBatchSubmitRequest request, int userId,
        CancellationToken ct = default)
    {
        // Read the run once to know which projects to lock, then build it again under those locks.
        var planned = (await OpenRunAsync(ct)).Lines.Select(x => (int?)x.Item.OperationalProjectId).ToHashSet();
        await using var transaction = await BeginSerializableAsync(ct);
        await ProjectMutationLock.AcquireAsync(db, planned, ct);
        var run = await OpenRunAsync(ct);
        if (DateOnly.FromDateTime(run.Cutoff) != request.CutoffDate ||
            run.Lines.Any(x => !planned.Contains(x.Item.OperationalProjectId)))
            throw Error("PAYMENT_BATCH_RUN_CHANGED", "Đợt chi đã thay đổi. Tải lại trang rồi khóa lại.", 409);
        if (!run.CutoffPassed)
            throw Error("PAYMENT_BATCH_CUTOFF_NOT_PASSED", "Chưa đến giờ chốt nên chưa khóa được đợt chi.");
        if (run.Lines.Count == 0)
            throw Error("PAYMENT_BATCH_EMPTY", "Đợt chi chưa có đề nghị nào đã kiểm tra.");
        foreach (var projectId in run.Lines.Select(x => x.Item.OperationalProjectId).Distinct().Order())
            await ProjectMutationLock.EnsureNotCancelledAsync(db, projectId, ct);
        await EnsureApproverAsync(request.ApproverUserId, run.Lines.Select(x => x.Request).ToList(), [userId], ct);

        var batch = new PaymentBatch
        {
            Code = $"DC-{run.Cutoff:yyyyMMdd}",
            CutoffDate = request.CutoffDate,
            PayDate = run.PayDate,
            SubmittedByUserId = userId,
            SubmittedAt = DateTime.UtcNow,
            ApproverUserId = request.ApproverUserId,
            Items = run.Lines.Select(x => x.Item).ToList(),
        };
        db.PaymentBatches.Add(batch);
        try
        {
            await CrmConcurrency.SaveChangesAsync(db, ct);
        }
        catch (DbUpdateException)
        {
            // The unique cut-off date or a deadlock: someone else locked this run first.
            throw Error("PAYMENT_BATCH_RUN_CHANGED", "Đợt chi đã thay đổi. Tải lại trang rồi khóa lại.", 409);
        }
        Notify(batch, batch.ApproverUserId, "finance.batch.notice.approval");
        await approvalEmails.EnqueueRequestAsync(batch, TotalsOf(batch.Items), ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await GetAsync(batch.Id, userId, ct))!;
    }

    public async Task<PaymentBatchResponse?> ReassignAsync(int id, PaymentBatchApproverRequest request, int userId,
        CancellationToken ct = default)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        var batch = await TrackedQuery().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return null;
        var waiting = batch.Items.Where(IsWaiting).ToList();
        if (waiting.Count == 0)
            throw Error("PAYMENT_BATCH_DECIDED", "Đợt chi không còn khoản nào chờ duyệt.", 409);
        await EnsureApproverAsync(request.ApproverUserId, waiting.Select(x => x.PaymentRequest).ToList(),
            [batch.SubmittedByUserId, userId], ct);
        CrmConcurrency.Apply(db, batch, request.RowVersion);
        if (batch.ApproverUserId != request.ApproverUserId)
        {
            batch.ApproverUserId = request.ApproverUserId;
            Notify(batch, batch.ApproverUserId, "finance.batch.notice.approval");
            await approvalEmails.EnqueueRequestAsync(batch, TotalsOf(waiting), ct);
            await CrmConcurrency.SaveChangesAsync(db, ct);
        }
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetAsync(id, userId, ct);
    }

    public async Task<PaymentBatchResponse?> DecideAsync(int id, int itemId, PaymentBatchDecisionRequest request, int actor,
        int actedByUserId, CancellationToken ct = default)
    {
        // Only an approval moves money forward, so only it waits for a cancellation; a return stays open.
        var planned = request.Approved
            ? await db.PaymentBatchItems.AsNoTracking().Where(x => x.Id == itemId && x.PaymentBatchId == id)
                .Select(x => x.PaymentRequest.Contract.OperationalProjectId).SingleOrDefaultAsync(ct)
            : null;
        await using var transaction = await BeginSerializableAsync(ct);
        await ProjectMutationLock.AcquireAsync(db, [planned], ct);
        var batch = await TrackedQuery().SingleOrDefaultAsync(x => x.Id == id, ct);
        var item = batch?.Items.SingleOrDefault(x => x.Id == itemId);
        if (batch is null || item is null) return null;
        if (!await IsChosenApproverAsync(batch, actor, ct))
            throw Error("PAYMENT_BATCH_NOT_APPROVER", "Chỉ người được chọn duyệt (hoặc người được ủy quyền) mới quyết định đợt chi này.", 403);
        var payment = item.PaymentRequest;
        if (IsInvolved(payment, actor) || IsInvolved(payment, actedByUserId) || batch.SubmittedByUserId == actedByUserId)
            throw Error("PAYMENT_BATCH_SELF_APPROVAL", "Người lập, gửi, kiểm tra đề nghị hoặc người trình đợt không được tự duyệt khoản này.", 403);
        if (request.Approved)
        {
            var projectId = await db.Contracts.AsNoTracking().Where(x => x.Id == payment.ContractId)
                .Select(x => x.OperationalProjectId).SingleOrDefaultAsync(ct);
            if (projectId != planned)
                throw Error("PAYMENT_BATCH_RUN_CHANGED", "Đợt chi đã thay đổi. Tải lại trang rồi khóa lại.", 409);
            if (projectId is int target) await ProjectMutationLock.EnsureNotCancelledAsync(db, target, ct);
        }
        if (!IsWaiting(item))
            throw Error("PAYMENT_BATCH_ITEM_DECIDED", "Khoản này đã được quyết định hoặc đã rút để lập lại.", 409);
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        if (!request.Approved && (reason?.Length ?? 0) < MinReasonLength)
            throw Error("PAYMENT_BATCH_REASON_REQUIRED", "Hãy ghi lý do trả lại (ít nhất 3 ký tự).");
        if (request.Approved && payment.ConstructionQsBatchId is { } qsId &&
            !await FinanceService.IsPaymentQsValidAsync(db, qsId, payment.ContractId, ct))
            throw Error("PAYMENT_BATCH_QS_INVALID", "QS đã liên kết không còn hiệu lực. Trả lại khoản này để lập revision.");
        if (request.Approved) await HseFineLedger.EnsurePayableAsync(db, payment, ct);
        if (request.Approved) await PaymentCeilings.EnsureAsync(db, payment, PaymentCeilings.CountedAtApproval, ct);

        CrmConcurrency.Apply(db, payment, request.RowVersion);
        var now = DateTime.UtcNow;
        var from = payment.Status;
        payment.Status = request.Approved ? PaymentRequestStatus.Approved : PaymentRequestStatus.Rejected;
        payment.ApprovedAt = request.Approved ? now : null;
        payment.ApprovedByUserId = request.Approved ? actor : null;
        payment.RejectedAt = request.Approved ? null : now;
        payment.RejectedByUserId = request.Approved ? null : actor;
        payment.DecisionReason = reason;
        payment.UpdatedAt = now;
        payment.Events.Add(new PaymentRequestEvent
        {
            FromStatus = from,
            ToStatus = payment.Status,
            Reason = reason,
            ChangedByUserId = actor,
            ChangedAt = now,
        });
        item.Decision = request.Approved ? PaymentBatchDecision.Approved : PaymentBatchDecision.Returned;
        item.DecisionReason = reason;
        item.DecidedByUserId = actor;
        item.DecidedAt = now;
        if (!batch.Items.Any(IsWaiting))
        {
            Notify(batch, batch.SubmittedByUserId, "finance.batch.notice.decided");
            await approvalEmails.EnqueueResultAsync(batch, actor, actedByUserId, ct);
        }
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetAsync(id, actedByUserId, ct);
    }

    public async Task<(byte[] Content, string FileName)?> ExportAsync(int id, int userId, CancellationToken ct = default)
    {
        var batch = await GetAsync(id, userId, ct);
        return batch is null ? null : (PaymentBatchWorkbook.Build(batch), $"{batch.Code}.xlsx");
    }

    private sealed record RunLine(PaymentBatchItem Item, PaymentRequest Request);

    private sealed record OpenRun(DateTime Cutoff, DateTime CutoffUtc, DateOnly PayDate, bool CutoffPassed,
        List<RunLine> Lines, int LaterCount, List<(string Code, int ProjectId)> Blocked);

    /// <summary>
    /// The run to lock next: the last passed cut-off while it has no batch and something was checked before it,
    /// otherwise the coming one. A request that missed an earlier run joins this one.
    /// </summary>
    private async Task<OpenRun> OpenRunAsync(CancellationToken ct)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var schedule = await PaymentRunSchedule.LoadAsync(db, ct);
        var now = DisplaySettings.UtcNowIn(zone);
        var ready = await db.PaymentRequests.AsNoTracking()
            .Include(x => x.Vendor).Include(x => x.Contract).ThenInclude(x => x.OperationalProject)
            .Where(x => x.Status == PaymentRequestStatus.ReadyForApproval && x.ValidatedAt != null &&
                x.Contract.OperationalProjectId != null &&
                !db.PaymentBatchItems.Any(item => item.PaymentRequestId == x.Id && item.RevisionNumber == x.RevisionNumber))
            .OrderBy(x => x.Contract.OperationalProject!.Code).ThenBy(x => x.Vendor.CompanyName).ThenBy(x => x.Id)
            .ToListAsync(ct);

        DateTime Utc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone);
        var last = schedule.LastCutoff(now);
        var lastDate = DateOnly.FromDateTime(last);
        var held = await HseFineLedger.BlockedIdsAsync(db, ready.Select(x => x.Id).ToArray(), ct);
        foreach (var request in ready)
            if (request.Contract.OperationalProject!.Status == OperationalProjectStatus.Cancelled ||
                request.ConstructionQsBatchId is { } qsId &&
                !await FinanceService.IsPaymentQsValidAsync(db, qsId, request.ContractId, ct))
                held.Add(request.Id);
        // A held request cannot be paid, so it must not pull the run back to a past cut-off (FR-053).
        var cutoff = !await db.PaymentBatches.AnyAsync(x => x.CutoffDate == lastDate, ct) &&
            ready.Any(x => x.ValidatedAt < Utc(last) && !held.Contains(x.Id))
            ? last
            : schedule.CutoffFor(now);
        var cutoffUtc = Utc(cutoff);

        var lines = new List<RunLine>();
        var blocked = new List<(string, int)>();
        foreach (var request in ready.Where(x => x.ValidatedAt < cutoffUtc))
        {
            if (held.Contains(request.Id))
                blocked.Add((request.Code, request.Contract.OperationalProjectId!.Value));
            else
                lines.Add(new RunLine(Snapshot(request), request));
        }

        return new OpenRun(cutoff, cutoffUtc, schedule.PayDateFor(cutoff), cutoff <= now, lines,
            ready.Count(x => x.ValidatedAt >= cutoffUtc), blocked);
    }

    private static PaymentBatchItem Snapshot(PaymentRequest request) => new()
    {
        PaymentRequestId = request.Id,
        RevisionNumber = request.RevisionNumber,
        OperationalProjectId = request.Contract.OperationalProjectId!.Value,
        ProjectCode = request.Contract.OperationalProject!.Code,
        ProjectName = request.Contract.OperationalProject.Name,
        VendorName = request.Vendor.CompanyName,
        ContractNumber = request.Contract.ContractNumber,
        SupplierInvoiceNumber = request.SupplierInvoiceNumber,
        Amount = request.InvoiceAmount - request.FineDeduction,
        Currency = request.Currency,
    };

    private IQueryable<PaymentBatch> TrackedQuery() => db.PaymentBatches
        .Include(x => x.SubmittedBy).Include(x => x.Approver)
        .Include(x => x.Items).ThenInclude(x => x.PaymentRequest)
        .Include(x => x.Items).ThenInclude(x => x.DecidedBy);

    private IQueryable<PaymentBatch> BatchQuery() => TrackedQuery().AsNoTracking();

    /// <summary>Undecided and still the revision that was sent: a revised request leaves the run.</summary>
    private static bool IsWaiting(PaymentBatchItem item) =>
        item.Decision is null && item.PaymentRequest.RevisionNumber == item.RevisionNumber &&
        item.PaymentRequest.Status == PaymentRequestStatus.ReadyForApproval;

    /// <summary>Holders of the approve permission, minus the submitter and everyone involved in a line (Principle X).</summary>
    private async Task<IReadOnlySet<int>> EligibleApproverIdsAsync(IReadOnlyCollection<PaymentRequest> requests,
        IReadOnlyCollection<int> submitterIds, CancellationToken ct)
    {
        var holders = await permissions.ActiveHoldersAsync(db, ApprovePermission, ct);
        return holders.Where(id => !submitterIds.Contains(id) && !requests.Any(x => IsInvolved(x, id))).ToHashSet();
    }

    private async Task EnsureApproverAsync(int approverId, IReadOnlyCollection<PaymentRequest> requests,
        IReadOnlyCollection<int> submitterIds, CancellationToken ct)
    {
        var eligible = await EligibleApproverIdsAsync(requests, submitterIds, ct);
        if (eligible.Count == 0)
            throw Error("PAYMENT_BATCH_NO_APPROVER", "Chưa có ai duyệt được đợt này. Nhờ quản trị viên cấp quyền \"Duyệt đề nghị thanh toán\" cho một người khác.");
        if (!eligible.Contains(approverId))
            throw Error("PAYMENT_BATCH_APPROVER_INVALID", "Người được chọn không duyệt được đợt này.");
        await approvalEmails.EnsureReachableAsync(approverId, ct);
    }

    /// <summary>The person the accountant picked, still holding the approve permission and never the submitter.</summary>
    private async Task<bool> IsChosenApproverAsync(PaymentBatch batch, int userId, CancellationToken ct) =>
        batch.ApproverUserId == userId && batch.SubmittedByUserId != userId &&
        await permissions.HasAsync(userId, ApprovePermission, ct);

    private async Task<bool> CanDecideAsync(PaymentBatch batch, int userId, CancellationToken ct) =>
        await IsChosenApproverAsync(batch, userId, ct) ||
        (batch.SubmittedByUserId != userId && await access.ReachesDelegatedRecordAsync(userId, entry =>
            entry.Item.Source == PendingApprovalSources.PaymentBatch && entry.Key == batch.Id, ct));

    public async Task<bool> CanReplayDecisionAsync(int id, int itemId, int userId, CancellationToken ct)
    {
        var item = await db.PaymentBatchItems.AsNoTracking().Include(x => x.PaymentBatch)
            .SingleOrDefaultAsync(x => x.Id == itemId && x.PaymentBatchId == id, ct);
        // A replay is bound to the original caller, including when a delegate saved it.
        // The decider's approve permission is checked here because the action has no permission filter.
        return item?.DecidedByUserId is int actor && item.PaymentBatch.SubmittedByUserId != userId &&
            await IsChosenApproverAsync(item.PaymentBatch, actor, ct);
    }

    private void Notify(PaymentBatch batch, int recipientUserId, string titleKey) =>
        db.Notifications.Add(new Notification
        {
            UserId = recipientUserId,
            Module = Module,
            Title = titleKey,
            Body = batch.Code,
            LinkUrl = LinkOf(batch.Id),
            RefEntityType = nameof(PaymentBatch),
            RefEntityId = batch.Id,
        });

    public static string LinkOf(int batchId) => $"/admin/finance-control?tab=batches&batch={batchId}";

    private static string StatusOf(PaymentBatch batch) =>
        batch.Items.Any(IsWaiting) ? PaymentBatchStatuses.AwaitingApproval
        : batch.Items.Any(x => x.Decision == PaymentBatchDecision.Approved && x.PaymentRequest.RevisionNumber == x.RevisionNumber &&
            x.PaymentRequest.Status == PaymentRequestStatus.Approved)
            ? PaymentBatchStatuses.AwaitingPayment
            : PaymentBatchStatuses.Completed;

    private static PaymentBatchItemResponse Map(PaymentBatchItem item, PaymentRequest request) => new(
        item.Id, item.PaymentRequestId, request.Code, item.VendorName, item.ProjectCode, item.ProjectName, item.ContractNumber,
        item.SupplierInvoiceNumber, item.Amount, item.Currency,
        item.Decision?.ToString() ?? (item.Id == 0 || IsWaiting(item) ? "Pending" : "Withdrawn"),
        item.DecisionReason, item.DecidedBy is null ? null : Name(item.DecidedBy),
        // A newer revision's status says nothing about the amount this line was sent with.
        item.RevisionNumber == request.RevisionNumber ? request.Status.ToString() : "Superseded",
        CrmConcurrency.Encode(request.RowVersion), false, false)
    { ContractId = request.ContractId };

    /// <summary>FR-052. Read from the request, so only for a line whose sent revision is still the current one.</summary>
    private async Task<List<PaymentBatchItemResponse>> WithQsAsync(IReadOnlyList<PaymentBatchItem> items,
        IReadOnlyList<PaymentBatchItemResponse> responses, CancellationToken ct)
    {
        var ids = items.Select(x => x.PaymentRequestId).ToList();
        var requests = await db.PaymentRequests.AsNoTracking()
            .Include(x => x.Contract).Include(x => x.ConstructionQsBatch).Include(x => x.Events)
            .Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var contractIds = requests.Values.Where(x => PaymentQsRules.Applies(x.Contract)).Select(x => x.ContractId)
            .Distinct().ToList();
        var pending = await PaymentQsRules.PendingCodesAsync(db, contractIds, ct);
        var counted = await PaymentQsRules.CountedTotalsAsync(db, contractIds, ct);
        return items.Zip(responses, (item, response) =>
        {
            var request = requests[item.PaymentRequestId];
            if (!PaymentQsRules.Applies(request.Contract) || request.RevisionNumber != item.RevisionNumber) return response;
            // Id 0 is a line of the run not locked yet.
            var open = item.Id == 0 || IsWaiting(item);
            var linked = request.ConstructionQsBatchId is not null;
            return response with
            {
                Qs = new PaymentLineQs(request.ConstructionQsBatch?.Code, PaymentQsRules.NoQsReason(request),
                    open && !linked ? pending[request.ContractId].ToList() : [],
                    open ? counted[(request.ContractId, !linked)].ToList() : []),
            };
        }).ToList();
    }

    public static List<PaymentBatchTotalResponse> TotalsOf(IEnumerable<PaymentBatchItem> items) => items
        .GroupBy(x => x.Currency).OrderBy(x => x.Key)
        .Select(x => new PaymentBatchTotalResponse(x.Key, x.Sum(i => i.Amount),
            x.Where(i => i.Decision == PaymentBatchDecision.Approved).Sum(i => i.Amount))).ToList();

    private static List<PaymentBatchProjectTotalResponse> ProjectTotalsOf(IEnumerable<PaymentBatchItem> items) => items
        .GroupBy(x => new { x.ProjectCode, x.ProjectName, x.Currency }).OrderBy(x => x.Key.ProjectCode).ThenBy(x => x.Key.Currency)
        .Select(x => new PaymentBatchProjectTotalResponse(x.Key.ProjectCode, x.Key.ProjectName, x.Key.Currency,
            x.Sum(i => i.Amount), x.Where(i => i.Decision == PaymentBatchDecision.Approved).Sum(i => i.Amount))).ToList();

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginSerializableAsync(CancellationToken ct) =>
        db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;

    private static string Name(ApplicationUser user) => user.FullName ?? user.PhoneNumber ?? "";

    private static FinanceOperationException Error(string code, string message, int status = 400) => new(message, code, status);
}
