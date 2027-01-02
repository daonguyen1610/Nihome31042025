using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

public sealed partial class FinanceService(
    AppDbContext db,
    IProjectAccessService projectAccess,
    IPermissionService permissions,
    IProjectDocumentService? projectDocuments = null,
    IProjectDocumentStorageService? documentStorage = null,
    SiteSettingsService? siteSettings = null,
    IProjectDocumentStagingService? documentStaging = null,
    ILogger<FinanceService>? logger = null)
    : IFinanceService
{
    /// <summary>Whoever holds it can be named the accountant in charge of a payment or milestone.</summary>
    public const string AccountantPermission = "finance.payments.be-accountant";
    private static readonly HashSet<string> CorrectionSourceTypes =
        [nameof(PaymentRequest), nameof(ContractPaymentMilestone), nameof(Contract)];

    // Payment preparation already authorizes these downstream contracts across
    // owners. Share its eligibility filter without exposing the CRM read model.
    private IQueryable<Contract> PaymentContracts(IReadOnlyCollection<int> accessibleProjectIds) =>
        db.Contracts.AsNoTracking().Where(item =>
        item.Direction == ContractDirection.Downstream && item.VendorId != null &&
        item.Status != ContractStatus.Draft && item.Status != ContractStatus.Cancelled &&
        item.OperationalProjectId.HasValue && accessibleProjectIds.Contains(item.OperationalProjectId.Value));

    public async Task<PaymentReferencesResponse> GetPaymentReferencesAsync(int userId, CancellationToken ct = default)
    {
        return await BuildPaymentReferencesAsync(userId, (await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId, ct)).ToArray(), null, ct);
    }

    private async Task<PaymentReferencesResponse> BuildPaymentReferencesAsync(
        int userId, IReadOnlyCollection<int> projectIds, int? siteProjectId, CancellationToken ct)
    {
        var eligibleContracts = PaymentContracts(projectIds);
        var contracts = await eligibleContracts.OrderBy(item => item.ContractNumber).ThenBy(item => item.Id)
            .Select(item => new PaymentContractOption(item.Id, item.ContractNumber, item.VendorId!.Value,
                item.Vendor!.CompanyName, PaymentQsRules.Applies(item.Type), db.ContractPaymentMilestones.Where(m => m.ContractId == item.Id).OrderBy(m => m.Order).ThenBy(m => m.Id)
                    .Select(m => new PaymentMilestoneOption(m.Id, m.Order, m.Name)).ToList())).ToListAsync(ct);
        var vendors = await db.Vendors.AsNoTracking().Where(vendor => eligibleContracts.Any(contract => contract.VendorId == vendor.Id))
            .OrderBy(vendor => vendor.CompanyName).ThenBy(vendor => vendor.Id)
            .Select(vendor => new PaymentVendorOption(vendor.Id, vendor.VendorCode, vendor.CompanyName)).ToListAsync(ct);
        var accountantIds = siteProjectId is int projectId
            ? await SiteAccountantsAsync(projectId, ct)
            : await permissions.ActiveHoldersAsync(db, AccountantPermission, ct);
        var accountants = await db.Users.AsNoTracking().Where(user => accountantIds.Contains(user.Id) && (!siteProjectId.HasValue || user.Id != userId))
            .OrderBy(user => user.FullName).ThenBy(user => user.Id)
            .Select(user => new PaymentAccountantOption(user.Id, user.FullName,
                user.RoleEntity!.Code, user.RoleEntity.Name, user.RoleEntity.LabelKey,
                user.Department != null && user.Department.IsActive ? user.DepartmentRoleGroupId : null,
                user.Department != null && user.Department.IsActive ? user.Department.LabelKey : null)).ToListAsync(ct);
        var contractIds = contracts.Select(contract => contract.Id).ToArray();
        var qsBatches = await db.ConstructionQsBatches.AsNoTracking()
            .Where(item => item.ArchivedAt == null && contractIds.Contains(item.ContractId) &&
                db.Contracts.Any(contract => contract.Id == item.ContractId &&
                    contract.OperationalProjectId == item.OperationalProjectId) &&
                item.Direction == ConstructionQsDirection.Downstream &&
                item.Status == ConstructionReviewStatus.CmApproved && item.RecordState == ConstructionQsRecordState.Active &&
                item.IsActiveLineage && item.AdjustmentKind != ConstructionQsAdjustmentKind.Reversal)
            .OrderBy(item => item.Code).ThenBy(item => item.Id)
            .Select(item => new PaymentQsOption(item.Id, item.ContractId, item.Code, item.CertifiedAmount))
            .ToListAsync(ct);
        var result = new PaymentReferencesResponse(contracts, vendors, accountants, qsBatches);
        if (siteProjectId is null) return result;
        return result with
        {
            PendingQs = await PaymentQsRules.ForContracts(db, contractIds)
                .Where(item => item.Status == ConstructionReviewStatus.PendingCmReview ||
                    item.Status == ConstructionReviewStatus.PendingQsPmApproval)
                .OrderBy(item => item.Code)
                .Select(item => new PaymentPendingQsOption(item.Id, item.ContractId, item.Code, item.Status.ToString()))
                .ToListAsync(ct),
        };
    }

    public async Task<IReadOnlyList<PaymentRequestResponse>> ListPaymentRequestsAsync(int userId, CancellationToken ct = default)
    {
        var accessibleProjectIds = (await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId, ct)).ToArray();
        var rows = (await PaymentQuery().Where(item => item.Contract.OperationalProjectId.HasValue &&
                accessibleProjectIds.Contains(item.Contract.OperationalProjectId.Value))
            .OrderByDescending(item => item.CreatedAt).ToListAsync(ct)).Select(MapPayment).ToList();
        await AttachBatchesAsync(rows, ct);
        await AttachPendingQsAsync(rows, ct);
        return rows;
    }

    public async Task<IReadOnlyList<AccountingPeriodResponse>> ListPeriodsAsync(CancellationToken ct = default) =>
        (await db.AccountingPeriods.AsNoTracking().OrderByDescending(item => item.Year)
            .ThenByDescending(item => item.Month).ToListAsync(ct)).Select(MapPeriod).ToList();

    public async Task<IReadOnlyList<AccountingCorrectionResponse>> ListCorrectionsAsync(CancellationToken ct = default) =>
        (await CorrectionQuery().OrderByDescending(item => item.CreatedAt).ToListAsync(ct)).Select(MapCorrection).ToList();

    public Task<PaymentRequestResponse> CreatePaymentRequestAsync(
        PaymentRequestUpsertRequest request, int userId, CancellationToken ct = default) =>
        CreatePaymentAsync(request, userId, null, ct);

    private async Task<PaymentRequestResponse> CreatePaymentAsync(
        PaymentRequestUpsertRequest request, int userId, int? siteProjectId, CancellationToken ct)
    {
        await using var transaction = await BeginPaymentWriteAsync(null, request.ContractId, userId, ct);
        await ValidatePaymentAsync(request, null, userId, ct, siteProjectId);
        var entity = new PaymentRequest
        {
            Code = await AllocatePaymentCodeAsync(ct),
            IsSiteRequest = siteProjectId.HasValue,
            Currency = await SystemCurrency.ResolveAsync(db, ct),
            CreatedByUserId = userId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        ApplyPayment(entity, request);
        entity.Events.Add(NewPaymentEvent(null, PaymentRequestStatus.Draft, userId, null));
        db.PaymentRequests.Add(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await GetPaymentAsync(entity.Id, ct))!;
    }

    public Task<PaymentRequestResponse?> UpdatePaymentRequestAsync(
        int id, PaymentRequestUpsertRequest request, int userId, CancellationToken ct = default) =>
        UpdatePaymentAsync(id, request, userId, null, ct);

    private async Task<PaymentRequestResponse?> UpdatePaymentAsync(
        int id, PaymentRequestUpsertRequest request, int userId, int? siteProjectId, CancellationToken ct)
    {
        await using var transaction = await BeginPaymentWriteAsync(id, request.ContractId, userId, ct);
        var accessibleProjectIds = (await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId, ct)).ToArray();
        var entity = await db.PaymentRequests.Include(item => item.Contract).Include(item => item.Attachments).SingleOrDefaultAsync(item =>
            item.Id == id && item.Contract.OperationalProjectId.HasValue &&
            accessibleProjectIds.Contains(item.Contract.OperationalProjectId.Value), ct);
        if (entity is null || siteProjectId.HasValue && entity.Contract.OperationalProjectId != siteProjectId) return null;
        var site = siteProjectId.HasValue || entity.IsSiteRequest;
        if (site && !await CanMutateSitePaymentAsync(entity, userId, ct)) return null;
        if (entity.Status != PaymentRequestStatus.Draft)
            throw new FinanceOperationException("Chỉ được sửa đề nghị thanh toán ở trạng thái Nháp.");
        await ValidatePaymentAsync(request, id, userId, ct, site ? entity.Contract.OperationalProjectId : null);
        if (request.ContractId != entity.ContractId &&
            (entity.Attachments.Any(item => item.ProjectDocumentId.HasValue) ||
                PaymentEvidence.Revisions(entity).Any(revision => revision.Attachments.Any(item => item.ProjectDocumentId.HasValue))) &&
            !await db.Contracts.AnyAsync(item => item.Id == request.ContractId &&
                item.OperationalProjectId == entity.Contract.OperationalProjectId, ct))
            throw new FinanceOperationException("Keep the contract in the project that owns the uploaded evidence.", "PAYMENT_FILE_PROJECT_CHANGE");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var legacy = entity.Attachments.Where(item => !site && !item.ProjectDocumentId.HasValue).ToList();
        db.PaymentRequestAttachments.RemoveRange(legacy);
        foreach (var attachment in legacy) entity.Attachments.Remove(attachment);
        entity.IsSiteRequest = site;
        ApplyPayment(entity, request);
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetPaymentAsync(id, ct);
    }

    public Task<PaymentRequestResponse?> SubmitPaymentRequestAsync(
        int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default) =>
        TransitionPaymentAsync(id, request, userId, PaymentRequestStatus.UnderValidation, ct);

    public async Task<PaymentRequestResponse?> RevisePaymentRequestAsync(
        int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginPaymentWriteAsync(id, null, userId, ct);
        var accessibleProjectIds = (await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId, ct)).ToArray();
        var entity = await db.PaymentRequests.Include(item => item.Attachments).SingleOrDefaultAsync(item =>
            item.Id == id && item.Contract.OperationalProjectId.HasValue &&
            accessibleProjectIds.Contains(item.Contract.OperationalProjectId.Value), ct);
        if (entity is null) return null;
        CrmConcurrency.EnsureMatches(entity.RowVersion, request.RowVersion);
        if (entity.ConstructionQsBatchId is int linkedBatchId &&
            await db.ConstructionQsBatches.Where(x => x.Id == linkedBatchId && x.ArchivedAt != null)
                .Select(x => x.Code).SingleOrDefaultAsync(ct) is string archivedBatch)
            throw RecordArchiving.QsBatchArchived(archivedBatch);
        if (entity.Status is PaymentRequestStatus.Draft or PaymentRequestStatus.Paid or PaymentRequestStatus.Reversed or PaymentRequestStatus.Cancelled)
            throw new FinanceOperationException("Chỉ hồ sơ đã gửi và chưa chi hoặc hủy mới được tạo revision.");
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 3)
            throw new FinanceOperationException("Lý do tạo revision phải có ít nhất 3 ký tự.");
        if (entity.Status != PaymentRequestStatus.Rejected &&
            !(entity.AssignedAccountantUserId == userId && await HseFineLedger.BlockedAsync(db, entity, ct)) &&
            (!entity.ConstructionQsBatchId.HasValue || await ValidPaymentQsAsync(
                entity.ConstructionQsBatchId.Value, entity.ContractId, ct)))
            throw new FinanceOperationException("Hồ sơ đã gửi chỉ được tạo revision khi QS liên kết không còn hiệu lực.");

        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var now = DateTime.UtcNow;
        var history = JsonSerializer.Deserialize<List<PaymentRequestRevisionResponse>>(entity.RevisionHistoryJson) ?? [];
        history.Add(new PaymentRequestRevisionResponse
        {
            RevisionNumber = entity.RevisionNumber,
            Status = entity.Status.ToString(),
            ContractId = entity.ContractId,
            VendorId = entity.VendorId,
            ContractPaymentMilestoneId = entity.ContractPaymentMilestoneId,
            ConstructionQsBatchId = entity.ConstructionQsBatchId,
            SupplierInvoiceNumber = entity.SupplierInvoiceNumber,
            InvoiceDate = entity.InvoiceDate,
            InvoiceAmount = entity.InvoiceAmount,
            FineDeduction = entity.FineDeduction,
            FineReductionReason = entity.FineReductionReason,
            Currency = entity.Currency,
            ReceivedAt = entity.ReceivedAt,
            AssignedAccountantUserId = entity.AssignedAccountantUserId,
            SubmittedAt = entity.SubmittedAt,
            SubmittedByUserId = entity.SubmittedByUserId,
            ValidatedAt = entity.ValidatedAt,
            ValidatedByUserId = entity.ValidatedByUserId,
            ApprovedAt = entity.ApprovedAt,
            ApprovedByUserId = entity.ApprovedByUserId,
            RejectedAt = entity.RejectedAt,
            DecisionReason = entity.DecisionReason,
            CapturedByUserId = userId,
            CapturedAt = now,
            RevisionReason = request.Reason.Trim(),
            Attachments = entity.Attachments.Select(item => new PaymentAttachmentResponse
            {
                Id = item.Id,
                FileName = item.FileName,
                FilePath = item.FilePath,
                ProjectDocumentId = item.ProjectDocumentId,
            }).ToList(),
        });
        entity.RevisionHistoryJson = JsonSerializer.Serialize(history);
        var from = entity.Status;
        entity.RevisionNumber++;
        entity.FineDeduction = 0;
        entity.FineReductionReason = null;
        entity.RevisionCreatedByUserId = userId;
        entity.Status = PaymentRequestStatus.Draft;
        entity.SubmittedAt = null;
        entity.SubmittedByUserId = null;
        entity.ValidatedAt = null;
        entity.ValidatedByUserId = null;
        entity.ApprovedAt = null;
        entity.ApprovedByUserId = null;
        entity.RejectedAt = null;
        entity.RejectedByUserId = null;
        entity.DecisionReason = null;
        entity.UpdatedAt = now;
        entity.Events.Add(NewPaymentEvent(from, PaymentRequestStatus.Draft, userId, request.Reason, now));
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetPaymentAsync(id, ct);
    }

    public Task<PaymentRequestResponse?> ValidatePaymentRequestAsync(
        int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default) =>
        TransitionPaymentAsync(id, request, userId, PaymentRequestStatus.ReadyForApproval, ct);

    /// <summary>Rejects a request outside a run. Approval happens only line by line in the weekly run (#526).</summary>
    public async Task<PaymentRequestResponse?> DecidePaymentRequestAsync(
        int id, FinanceDecisionRequest request, int userId, CancellationToken ct = default)
    {
        // Only an approval would move the request forward; a rejection ends it, cancelled project or not.
        await using var transaction = request.Approved
            ? await BeginPaymentWriteAsync(id, null, userId, ct)
            : await BeginSerializableAsync(ct);
        var entity = await ScopedPaymentRequestAsync(id, userId, ct);
        if (entity is null) return null;
        if (request.Approved)
            throw new FinanceOperationException("Đề nghị thanh toán chỉ được duyệt trong đợt chi tuần.", "PAYMENT_APPROVE_IN_BATCH_ONLY");
        if (entity.Status == PaymentRequestStatus.Rejected) return await GetPaymentAsync(id, ct);
        if (entity.Status is not (PaymentRequestStatus.UnderValidation or PaymentRequestStatus.ReadyForApproval))
            throw new FinanceOperationException("Chỉ đề nghị đang kiểm tra hoặc sẵn sàng phê duyệt mới được từ chối.");
        if (await db.PaymentBatchItems.AnyAsync(item => item.PaymentRequestId == id &&
                item.RevisionNumber == entity.RevisionNumber && item.Decision == null, ct))
            throw new FinanceOperationException("Đề nghị đang chờ duyệt trong đợt chi. Người được chọn duyệt trả lại ngay trong đợt.", "PAYMENT_IN_BATCH");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new FinanceOperationException("Lý do từ chối là bắt buộc.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var now = DateTime.UtcNow;
        var from = entity.Status;
        entity.Status = PaymentRequestStatus.Rejected;
        entity.RejectedAt = now;
        entity.RejectedByUserId = userId;
        entity.DecisionReason = TrimOrNull(request.Reason);
        entity.UpdatedAt = now;
        entity.Events.Add(NewPaymentEvent(from, PaymentRequestStatus.Rejected, userId, request.Reason, now));
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetPaymentAsync(id, ct);
    }

    public async Task<PaymentRequestResponse?> PayPaymentRequestAsync(
        int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        var entity = await ScopedPaymentRequestAsync(id, userId, ct);
        if (entity is null) return null;
        if (entity.Status == PaymentRequestStatus.Paid) return await GetPaymentAsync(id, ct);
        if (entity.Status != PaymentRequestStatus.Approved)
            throw new FinanceOperationException("Chỉ đề nghị đã phê duyệt mới được xác nhận thanh toán.");
        // A request approved before the weekly run existed has no line and is paid as before.
        var payDate = await db.PaymentBatchItems.Where(item => item.PaymentRequestId == id &&
                item.RevisionNumber == entity.RevisionNumber && item.Decision == PaymentBatchDecision.Approved)
            .Select(item => (DateOnly?)item.PaymentBatch.PayDate).FirstOrDefaultAsync(ct);
        var paidAt = DateTime.UtcNow;
        var today = CashRules.LocalDate(paidAt, await DisplaySettings.ZoneAsync(db, ct));
        await CashRules.EnsureOpenAsync(db, today, ct);
        if (payDate > today)
            throw new FinanceOperationException(
                $"Khoản này thuộc đợt chi ngày {payDate:dd/MM/yyyy}; chỉ ghi đã chi từ ngày đó.", "PAYMENT_BEFORE_PAY_DAY");
        if (entity.ConstructionQsBatchId.HasValue && !await ValidPaymentQsAsync(
                entity.ConstructionQsBatchId.Value, entity.ContractId, ct))
            throw new FinanceOperationException("QS phải trả đã thay thế hoặc không còn hiệu lực; cần tạo và duyệt revision mới trước khi chi.");
        await HseFineLedger.EnsurePayableAsync(db, entity, ct);
        await PaymentCeilings.EnsureAsync(db, entity, PaymentCeilings.CountedAtPayment, ct);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var from = entity.Status;
        entity.ExchangeRateToVnd = await CashRules.RateAsync(db, entity.Currency, request.ExchangeRateToVnd, ct);
        entity.Status = PaymentRequestStatus.Paid;
        entity.PaidAt = paidAt;
        entity.PaidOn = today;
        entity.PaidByUserId = userId;
        entity.UpdatedAt = entity.PaidAt.Value;
        entity.Events.Add(NewPaymentEvent(from, PaymentRequestStatus.Paid, userId, request.Reason, entity.PaidAt));
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetPaymentAsync(id, ct);
    }

    public async Task<PaymentRequestResponse?> ReversePaymentRequestAsync(
        int id, CashReversalRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        var entity = await ScopedPaymentRequestAsync(id, userId, ct);
        if (entity is null) return null;
        if (entity.Status != PaymentRequestStatus.Paid || entity.PaidAt is not DateTime paidAt)
            throw new FinanceOperationException("Chọn đề nghị đã chi và chưa đảo.", "PAYMENT_NOT_REVERSIBLE");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        if (await db.HseFineEvents.AnyAsync(x => x.PaymentRequestId == entity.Id &&
            x.RevisionNumber == entity.RevisionNumber && x.HseFine.HseViolation.ArchivedAt != null, ct))
            throw new FinanceOperationException(
                "Khôi phục vi phạm đã lưu trữ trước khi đảo khoản chi có tiền phạt.", "HSE_FINE_RESTORE_REQUIRED");
        entity.ReversalReason = await CashRules.ReversalReasonAsync(db, request,
            entity.PaidOn ?? CashRules.LocalDate(paidAt, await DisplaySettings.ZoneAsync(db, ct)), ct);
        entity.ReversedOn = request.ReversedOn;
        entity.ReversedByUserId = userId;
        entity.ReversedAt = entity.UpdatedAt = DateTime.UtcNow;
        entity.Status = PaymentRequestStatus.Reversed;
        entity.Events.Add(NewPaymentEvent(PaymentRequestStatus.Paid, entity.Status, userId, entity.ReversalReason, entity.ReversedAt));
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetPaymentAsync(id, ct);
    }

    public async Task<PaymentRequestResponse?> CancelPaymentRequestAsync(
        int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default)
    {
        var entity = await ScopedPaymentRequestAsync(id, userId, ct);
        if (entity is null) return null;
        if (entity.Status == PaymentRequestStatus.Cancelled) return await GetPaymentAsync(id, ct);
        if (entity.Status != PaymentRequestStatus.Approved)
            throw new FinanceOperationException("Chỉ đề nghị đã phê duyệt và chưa thanh toán mới được hủy.");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new FinanceOperationException("Lý do hủy là bắt buộc.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var from = entity.Status;
        entity.Status = PaymentRequestStatus.Cancelled;
        entity.CancelledAt = DateTime.UtcNow;
        entity.CancelledByUserId = userId;
        entity.DecisionReason = request.Reason.Trim();
        entity.UpdatedAt = entity.CancelledAt.Value;
        entity.Events.Add(NewPaymentEvent(from, PaymentRequestStatus.Cancelled, userId, request.Reason, entity.CancelledAt));
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetPaymentAsync(id, ct);
    }

    public async Task<AccountingPeriodResponse> CreatePeriodAsync(AccountingPeriodCreateRequest request, CancellationToken ct = default)
    {
        if (await db.AccountingPeriods.AnyAsync(item => item.Year == request.Year && item.Month == request.Month, ct))
            throw new FinanceOperationException("Kỳ kế toán tháng này đã tồn tại.");
        var (start, end) = MonthBoundaries(request.Year, request.Month, await DisplaySettings.ZoneAsync(db, ct));
        var entity = new AccountingPeriod
        {
            Year = request.Year,
            Month = request.Month,
            PeriodStartUtc = start,
            PeriodEndUtc = end,
        };
        db.AccountingPeriods.Add(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return MapPeriod(entity);
    }

    public async Task<AccountingPeriodResponse?> StartClosingPeriodAsync(
        int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default)
    {
        var entity = await db.AccountingPeriods.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (entity is null) return null;
        if (entity.Status == AccountingPeriodStatus.Closing) return MapPeriod(entity);
        if (entity.Status != AccountingPeriodStatus.Open)
            throw new FinanceOperationException("Chỉ kỳ kế toán đang mở mới có thể bắt đầu đóng.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        entity.Status = AccountingPeriodStatus.Closing;
        entity.ClosingAt = DateTime.UtcNow;
        entity.ClosingByUserId = userId;
        entity.UpdatedAt = entity.ClosingAt.Value;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return MapPeriod(entity);
    }

    public async Task<AccountingPeriodResponse?> ClosePeriodAsync(
        int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default)
    {
        var entity = await db.AccountingPeriods.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (entity is null) return null;
        if (entity.Status == AccountingPeriodStatus.Closed) return MapPeriod(entity);
        if (entity.Status != AccountingPeriodStatus.Closing)
            throw new FinanceOperationException("Kỳ kế toán phải ở trạng thái Đang đóng trước khi đóng sổ.");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new FinanceOperationException("Lý do đóng kỳ kế toán là bắt buộc.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        entity.Status = AccountingPeriodStatus.Closed;
        entity.ClosedAt = DateTime.UtcNow;
        entity.ClosedByUserId = userId;
        entity.CloseReason = request.Reason.Trim();
        entity.UpdatedAt = entity.ClosedAt.Value;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return MapPeriod(entity);
    }

    public async Task<AccountingCorrectionResponse> CreateCorrectionAsync(
        AccountingCorrectionUpsertRequest request, int userId, CancellationToken ct = default)
    {
        await ValidateCorrectionAsync(request, ct);
        await using var transaction = await BeginSerializableAsync(ct);
        var entity = new AccountingCorrection
        {
            Code = await AllocateCorrectionCodeAsync(ct),
            Currency = await SystemCurrency.ResolveAsync(db, ct),
            RecordedByUserId = userId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        ApplyCorrection(entity, request);
        db.AccountingCorrections.Add(entity);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await GetCorrectionAsync(entity.Id, ct))!;
    }

    public async Task<AccountingCorrectionResponse?> UpdateCorrectionAsync(
        int id, AccountingCorrectionUpsertRequest request, CancellationToken ct = default)
    {
        var entity = await db.AccountingCorrections.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (entity is null) return null;
        if (entity.Status != AccountingCorrectionStatus.Draft || entity.ReversalOfCorrectionId.HasValue)
            throw new FinanceOperationException("Chỉ được sửa bút toán điều chỉnh ở trạng thái Nháp.");
        await ValidateCorrectionAsync(request, ct);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        ApplyCorrection(entity, request);
        entity.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetCorrectionAsync(id, ct);
    }

    public async Task<AccountingCorrectionResponse?> SubmitCorrectionAsync(
        int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default)
    {
        var entity = await db.AccountingCorrections.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (entity is null) return null;
        if (entity.Status == AccountingCorrectionStatus.Submitted) return await GetCorrectionAsync(id, ct);
        if (entity.Status != AccountingCorrectionStatus.Draft || entity.ReversalOfCorrectionId.HasValue)
            throw new FinanceOperationException("Chỉ bút toán Nháp mới được gửi phê duyệt.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        entity.Status = AccountingCorrectionStatus.Submitted;
        entity.SubmittedAt = DateTime.UtcNow;
        entity.SubmittedByUserId = userId;
        entity.UpdatedAt = entity.SubmittedAt.Value;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetCorrectionAsync(id, ct);
    }

    public async Task<AccountingCorrectionResponse?> DecideCorrectionAsync(
        int id, FinanceDecisionRequest request, int userId, CancellationToken ct = default)
    {
        var entity = await db.AccountingCorrections.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (entity is null) return null;
        var target = request.Approved ? AccountingCorrectionStatus.Approved : AccountingCorrectionStatus.Rejected;
        if (entity.Status == target) return await GetCorrectionAsync(id, ct);
        if (entity.Status != AccountingCorrectionStatus.Submitted)
            throw new FinanceOperationException("Chỉ bút toán đã gửi mới được phê duyệt hoặc từ chối.");
        if (entity.ResponsibleAccountantUserId == userId || entity.RecordedByUserId == userId ||
            entity.SubmittedByUserId == userId)
            throw new FinanceOperationException("Người lập, gửi hoặc chịu trách nhiệm bút toán không được tự phê duyệt điều chỉnh.");
        if (!request.Approved && string.IsNullOrWhiteSpace(request.Reason))
            throw new FinanceOperationException("Lý do từ chối là bắt buộc.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var now = DateTime.UtcNow;
        entity.Status = target;
        entity.ApprovedAt = request.Approved ? now : null;
        entity.ApprovedByUserId = request.Approved ? userId : null;
        entity.RejectedAt = request.Approved ? null : now;
        entity.RejectedByUserId = request.Approved ? null : userId;
        entity.DecisionReason = TrimOrNull(request.Reason);
        entity.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetCorrectionAsync(id, ct);
    }

    public async Task<AccountingCorrectionResponse?> ReverseCorrectionAsync(
        int id, AccountingCorrectionReversalRequest request, int userId, CancellationToken ct = default)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        var original = await db.AccountingCorrections.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (original is null) return null;
        if (original.Status == AccountingCorrectionStatus.Reversed)
        {
            var existingReversal = await CorrectionQuery().SingleAsync(item => item.ReversalOfCorrectionId == id, ct);
            return MapCorrection(existingReversal);
        }
        if (original.Status != AccountingCorrectionStatus.Approved || original.ReversalOfCorrectionId.HasValue)
            throw new FinanceOperationException("Chỉ bút toán gốc đã phê duyệt mới được đảo.");
        CrmConcurrency.Apply(db, original, request.RowVersion);
        var now = DateTime.UtcNow;
        var reversal = new AccountingCorrection
        {
            Code = await AllocateCorrectionCodeAsync(ct),
            OperationalProjectId = original.OperationalProjectId,
            AccountingPeriodId = original.AccountingPeriodId,
            SourceEntityType = original.SourceEntityType,
            SourceEntityId = original.SourceEntityId,
            ReasonCode = "REVERSAL",
            OriginalValue = original.CorrectedValue,
            CorrectedValue = original.OriginalValue,
            Currency = original.Currency,
            Note = request.Reason.Trim(),
            ResponsibleAccountantUserId = original.ResponsibleAccountantUserId,
            Status = AccountingCorrectionStatus.Approved,
            RecordedByUserId = userId,
            SubmittedAt = now,
            SubmittedByUserId = userId,
            ApprovedAt = now,
            ApprovedByUserId = userId,
            ReversalOfCorrectionId = original.Id,
            CreatedAt = now,
            UpdatedAt = now,
        };
        original.Status = AccountingCorrectionStatus.Reversed;
        original.ReversedAt = now;
        original.ReversedByUserId = userId;
        original.UpdatedAt = now;
        db.AccountingCorrections.Add(reversal);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetCorrectionAsync(reversal.Id, ct);
    }

    private async Task<PaymentRequestResponse?> TransitionPaymentAsync(
        int id, FinanceTransitionRequest request, int userId, PaymentRequestStatus target, CancellationToken ct, int? siteProjectId = null)
    {
        // The ceiling check and the status change must not interleave with another payment of the contract.
        await using var transaction = await BeginPaymentWriteAsync(id, null, userId, ct);
        var accessibleProjectIds = (await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId, ct)).ToArray();
        var entity = await db.PaymentRequests.Include(item => item.Attachments)
            .Include(item => item.Contract).Include(item => item.Events).SingleOrDefaultAsync(item =>
            item.Id == id && item.Contract.OperationalProjectId.HasValue &&
            accessibleProjectIds.Contains(item.Contract.OperationalProjectId.Value), ct);
        if (entity is null || siteProjectId.HasValue && entity.Contract.OperationalProjectId != siteProjectId) return null;
        var siteSubmission = target == PaymentRequestStatus.UnderValidation && (siteProjectId.HasValue || entity.IsSiteRequest);
        if (siteSubmission && !await CanMutateSitePaymentAsync(entity, userId, ct)) return null;
        if (entity.Status == target) return await GetPaymentAsync(id, ct);
        if (target == PaymentRequestStatus.UnderValidation && entity.Status != PaymentRequestStatus.Draft)
            throw new FinanceOperationException("Chỉ đề nghị Nháp mới được gửi kiểm tra.");
        if (target == PaymentRequestStatus.ReadyForApproval)
        {
            if (entity.Status != PaymentRequestStatus.UnderValidation)
                throw new FinanceOperationException("Chỉ đề nghị đang kiểm tra mới được xác nhận hợp lệ.");
            if (entity.AssignedAccountantUserId != userId)
                throw new FinanceOperationException("Chỉ kế toán được phân công mới được xác nhận hồ sơ.");
            if (entity.Attachments.Count == 0)
                throw new FinanceOperationException("Đề nghị phải có ít nhất một chứng từ trước khi xác nhận hợp lệ.");
            if (entity.ConstructionQsBatchId is int qsBatchId && !await ValidPaymentQsAsync(qsBatchId, entity.ContractId, ct))
                throw new FinanceOperationException("Đợt QS đầu vào đã liên kết không còn hiệu lực hoặc không thuộc hợp đồng.", "QS_BATCH_INACTIVE");
        }
        if (siteSubmission)
        {
            await EnsureSiteSubmissionAsync(entity, userId, ct);
            entity.IsSiteRequest = true;
        }
        EnsureQsOrReason(entity, request.Reason, target);
        if (target == PaymentRequestStatus.ReadyForApproval)
            await PaymentCeilings.EnsureAsync(db, entity, PaymentCeilings.CountedAtValidation, ct);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var now = DateTime.UtcNow;
        var from = entity.Status;
        entity.Status = target;
        if (target == PaymentRequestStatus.UnderValidation)
        {
            entity.SubmittedAt = now;
            entity.SubmittedByUserId = userId;
        }
        else
        {
            entity.ValidatedAt = now;
            await HseFineLedger.AllocateAsync(db, entity, request, userId, ct);
            entity.FineReductionReason = TrimOrNull(request.FineReductionReason);
            entity.ValidatedByUserId = userId;
        }
        entity.UpdatedAt = now;
        entity.Events.Add(NewPaymentEvent(from, target, userId, request.Reason, now));
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetPaymentAsync(id, ct);
    }

    private static void EnsureQsOrReason(PaymentRequest entity, string? reason, PaymentRequestStatus target)
    {
        if (!PaymentQsRules.Applies(entity.Contract) || entity.ConstructionQsBatchId is not null) return;
        if (PaymentQsRules.IsReason(reason)) return;
        // The accountant does not repeat a reason already given when the request was sent.
        if (target == PaymentRequestStatus.ReadyForApproval && PaymentQsRules.NoQsReason(entity) is not null) return;
        throw new FinanceOperationException(
            "Đề nghị không gắn đợt QS phải có lý do ít nhất 3 ký tự (tạm ứng, giải tỏa bảo lưu hoặc công việc không đo khối lượng).",
            "PAYMENT_QS_REASON_REQUIRED");
    }

    private async Task ValidatePaymentAsync(
        PaymentRequestUpsertRequest request, int? excludeId, int userId, CancellationToken ct, int? siteProjectId)
    {
        var accessibleProjectIds = (await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId, ct)).ToArray();
        var contract = await PaymentContracts(accessibleProjectIds)
            .SingleOrDefaultAsync(item => item.Id == request.ContractId, ct);
        if (contract is null || contract.VendorId != request.VendorId ||
            siteProjectId.HasValue && contract.OperationalProjectId != siteProjectId)
            throw new FinanceOperationException("Đề nghị thanh toán phải liên kết với hợp đồng đầu vào đang hiệu lực và đúng nhà cung cấp.");
        if (request.ContractPaymentMilestoneId.HasValue && !await db.ContractPaymentMilestones.AsNoTracking().AnyAsync(item =>
                item.Id == request.ContractPaymentMilestoneId && item.ContractId == request.ContractId, ct))
            throw new FinanceOperationException("Mốc thanh toán không thuộc hợp đồng đã chọn.");
        if (request.ConstructionQsBatchId is int qsBatchId && !await ValidPaymentQsAsync(qsBatchId, request.ContractId, ct))
        {
            var pendingApproval = await PaymentQsRules.ForContracts(db, [request.ContractId]).AnyAsync(item =>
                item.Id == qsBatchId && item.Status != ConstructionReviewStatus.CmApproved, ct);
            throw pendingApproval
                ? new FinanceOperationException("PM phải duyệt đợt QS trước khi dùng làm căn cứ thanh toán.", "QS_PM_APPROVAL_REQUIRED")
                : new FinanceOperationException("Chọn đợt QS đầu vào đã duyệt, còn hiệu lực và thuộc hợp đồng này.", "QS_BATCH_INACTIVE");
        }
        if (siteProjectId.HasValue)
        {
            if (PaymentQsRules.Applies(contract) && request.ConstructionQsBatchId is null)
                throw SiteQsRequired();
            if (request.AssignedAccountantUserId == userId ||
                !(await SiteAccountantsAsync(siteProjectId.Value, ct)).Contains(request.AssignedAccountantUserId))
                throw SiteAccountantInvalid();
        }
        else await ValidateAccountantAsync(request.AssignedAccountantUserId, ct);
        var invoice = request.SupplierInvoiceNumber.Trim();
        if (await db.PaymentRequests.AsNoTracking().AnyAsync(item => item.VendorId == request.VendorId &&
                item.SupplierInvoiceNumber == invoice && item.Status != PaymentRequestStatus.Reversed && item.Id != excludeId, ct))
            throw new FinanceOperationException("Số hóa đơn nhà cung cấp đã tồn tại.");
        if (request.ReceivedAt!.Value.ToUniversalTime() > DateTime.UtcNow.AddMinutes(5))
            throw new FinanceOperationException("Thời điểm nhận hóa đơn không được ở tương lai.");
        var receivedDate = DateOnly.FromDateTime(DisplaySettings.DateIn(
            request.ReceivedAt.Value.ToUniversalTime(), await DisplaySettings.ZoneAsync(db, ct)));
        if (request.InvoiceDate!.Value > receivedDate)
            throw new FinanceOperationException("Ngày hóa đơn không được sau thời điểm nhận.");
        foreach (var attachment in request.Attachments)
            ValidateAttachment(attachment);
        if (siteProjectId.HasValue && request.Attachments.Count != 0)
            throw InternalAttachment();
        if (request.Attachments.Select(item => item.FilePath).Distinct(StringComparer.OrdinalIgnoreCase).Count() != request.Attachments.Count)
            throw new FinanceOperationException("Đường dẫn chứng từ không được trùng lặp.");
    }

    private Task<bool> ValidPaymentQsAsync(int qsBatchId, int contractId, CancellationToken ct) =>
        IsPaymentQsValidAsync(db, qsBatchId, contractId, ct);

    /// <summary>Only final or legacy-approved downstream batches can be used for payment.</summary>
    public static Task<bool> IsPaymentQsValidAsync(AppDbContext db, int qsBatchId, int contractId, CancellationToken ct) =>
        PaymentQsRules.ForContracts(db, [contractId]).AnyAsync(item => item.Id == qsBatchId &&
            item.Status == ConstructionReviewStatus.CmApproved && item.IsActiveLineage, ct);

    private async Task ValidateCorrectionAsync(AccountingCorrectionUpsertRequest request, CancellationToken ct)
    {
        if (request.OriginalValue == request.CorrectedValue)
            throw new FinanceOperationException("Giá trị điều chỉnh phải khác giá trị ban đầu.");
        if (!CorrectionSourceTypes.Contains(request.SourceEntityType))
            throw new FinanceOperationException("Loại chứng từ nguồn không được hỗ trợ.");
        var period = await db.AccountingPeriods.AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.AccountingPeriodId, ct);
        if (period?.Status != AccountingPeriodStatus.Closed)
            throw new FinanceOperationException("Chỉ được lập điều chỉnh cho kỳ kế toán đã đóng.");
        if (!await db.OperationalProjects.AsNoTracking().AnyAsync(item => item.Id == request.OperationalProjectId, ct))
            throw new FinanceOperationException("Dự án không tồn tại.");
        await ValidateAccountantAsync(request.ResponsibleAccountantUserId, ct);
        var sourceExists = request.SourceEntityType switch
        {
            nameof(PaymentRequest) => await db.PaymentRequests.AsNoTracking().AnyAsync(item => item.Id == request.SourceEntityId &&
                item.Status == PaymentRequestStatus.Paid && item.Contract.OperationalProjectId == request.OperationalProjectId, ct),
            nameof(ContractPaymentMilestone) => await db.ContractPaymentMilestones.AsNoTracking().AnyAsync(item => item.Id == request.SourceEntityId &&
                item.Contract.OperationalProjectId == request.OperationalProjectId, ct),
            nameof(Contract) => await db.Contracts.AsNoTracking().AnyAsync(item => item.Id == request.SourceEntityId &&
                item.OperationalProjectId == request.OperationalProjectId, ct),
            _ => false,
        };
        if (!sourceExists) throw new FinanceOperationException("Chứng từ nguồn không tồn tại trong dự án đã chọn.");
    }

    private async Task ValidateAccountantAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, AccountantPermission, ct))
            throw new FinanceOperationException("Người được phân công phải là người dùng đang hoạt động có quyền làm kế toán phụ trách.");
    }

    private static void ValidateAttachment(PaymentAttachmentRequest attachment)
    {
        var path = attachment.FilePath.Trim();
        var decoded = Uri.UnescapeDataString(path).Replace('\\', '/');
        if (attachment.Id.HasValue || attachment.ProjectDocumentId.HasValue ||
            decoded.Contains(ProjectDocumentStorageService.ManagedPrefix, StringComparison.OrdinalIgnoreCase) ||
            decoded.Contains("/payment-requests/", StringComparison.OrdinalIgnoreCase) && decoded.Contains("/attachments/", StringComparison.OrdinalIgnoreCase) ||
            decoded.Contains("/documents/", StringComparison.OrdinalIgnoreCase) && decoded.Contains("/content", StringComparison.OrdinalIgnoreCase))
            throw InternalAttachment();
        if (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal) || path.Contains('\\') ||
            path.Contains("..", StringComparison.Ordinal) || path.Contains("://", StringComparison.Ordinal))
            throw new FinanceOperationException("Đường dẫn chứng từ phải là đường dẫn tương đối theo máy chủ.");
    }

    private static void ApplyPayment(PaymentRequest entity, PaymentRequestUpsertRequest request)
    {
        entity.ContractId = request.ContractId;
        entity.VendorId = request.VendorId;
        entity.ContractPaymentMilestoneId = request.ContractPaymentMilestoneId;
        entity.ConstructionQsBatchId = request.ConstructionQsBatchId;
        entity.SupplierInvoiceNumber = request.SupplierInvoiceNumber.Trim();
        entity.InvoiceDate = request.InvoiceDate!.Value;
        entity.InvoiceAmount = request.InvoiceAmount;
        entity.ReceivedAt = request.ReceivedAt!.Value.ToUniversalTime();
        entity.AssignedAccountantUserId = request.AssignedAccountantUserId;
        entity.Attachments.AddRange(request.Attachments.Select(item => new PaymentRequestAttachment
        {
            FileName = item.FileName.Trim(),
            FilePath = item.FilePath.Trim(),
        }));
    }

    private static void ApplyCorrection(AccountingCorrection entity, AccountingCorrectionUpsertRequest request)
    {
        entity.OperationalProjectId = request.OperationalProjectId;
        entity.AccountingPeriodId = request.AccountingPeriodId;
        entity.SourceEntityType = request.SourceEntityType.Trim();
        entity.SourceEntityId = request.SourceEntityId;
        entity.ReasonCode = request.ReasonCode.Trim().ToUpperInvariant();
        entity.OriginalValue = request.OriginalValue;
        entity.CorrectedValue = request.CorrectedValue;
        entity.Note = TrimOrNull(request.Note);
        entity.ResponsibleAccountantUserId = request.ResponsibleAccountantUserId;
    }

    private static (DateTime Start, DateTime End) MonthBoundaries(int year, int month, TimeZoneInfo zone)
    {
        var first = new DateOnly(year, month, 1);
        return (DisplaySettings.UtcStartOf(first, zone), DisplaySettings.UtcStartOf(first.AddMonths(1), zone));
    }

    private async Task<string> AllocatePaymentCodeAsync(CancellationToken ct)
    {
        // Reserve the sequence range before reading it. Concurrent Serializable
        // creators must not both hold shared ranges before inserting a request.
        var requests = db.Database.IsSqlServer()
            ? db.PaymentRequests.FromSqlRaw("SELECT * FROM [payment_requests] WITH (UPDLOCK)")
            : db.PaymentRequests;
        return $"PAY-{(await requests.MaxAsync(item => (int?)item.Id, ct) ?? 0) + 1:D6}";
    }

    private async Task<string> AllocateCorrectionCodeAsync(CancellationToken ct) =>
        $"AC-{(await db.AccountingCorrections.MaxAsync(item => (int?)item.Id, ct) ?? 0) + 1:D6}";

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginSerializableAsync(CancellationToken ct) =>
        db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;

    private IQueryable<PaymentRequest> PaymentQuery() => db.PaymentRequests.AsNoTracking()
        .Include(item => item.Contract).Include(item => item.Vendor).Include(item => item.AssignedAccountant)
        .Include(item => item.ConstructionQsBatch)
        .Include(item => item.Attachments)
        .Include(item => item.Events.OrderBy(entry => entry.ChangedAt)).ThenInclude(entry => entry.ChangedByUser);

    private IQueryable<AccountingCorrection> CorrectionQuery() => db.AccountingCorrections.AsNoTracking()
        .Include(item => item.OperationalProject).Include(item => item.AccountingPeriod).Include(item => item.ResponsibleAccountant);

    private async Task<PaymentRequestResponse?> GetPaymentAsync(int id, CancellationToken ct)
    {
        var entity = await PaymentQuery().SingleOrDefaultAsync(item => item.Id == id, ct);
        if (entity is null) return null;
        var response = MapPayment(entity);
        await AttachBatchesAsync([response], ct);
        await AttachPendingQsAsync([response], ct);
        return response;
    }

    private async Task AttachBatchesAsync(IReadOnlyCollection<PaymentRequestResponse> payments, CancellationToken ct)
    {
        var ids = payments.Select(x => x.Id).ToList();
        var blocked = await HseFineLedger.BlockedIdsAsync(db, payments
            .Where(x => x.Status is nameof(PaymentRequestStatus.Approved) or nameof(PaymentRequestStatus.ReadyForApproval))
            .Select(x => x.Id).ToArray(), ct);
        foreach (var payment in payments) payment.FineRecheckRequired = blocked.Contains(payment.Id);
        await HseFineLedger.AttachDueAsync(db, payments, ct);
        await HseFineLedger.AttachRefundsAsync(db, payments, ct);
        var lines = (await db.PaymentBatchItems.AsNoTracking().Where(x => ids.Contains(x.PaymentRequestId))
                .Select(x => new { x.PaymentRequestId, x.RevisionNumber, x.PaymentBatchId, x.PaymentBatch.Code, x.PaymentBatch.PayDate })
                .ToListAsync(ct))
            .ToDictionary(x => (x.PaymentRequestId, x.RevisionNumber));
        foreach (var payment in payments)
            if (lines.TryGetValue((payment.Id, payment.RevisionNumber), out var line))
            {
                payment.BatchId = line.PaymentBatchId;
                payment.BatchCode = line.Code;
                payment.BatchPayDate = line.PayDate;
            }
    }

    /// <summary>
    /// Opens a payment write: locks the projects of the request's contract and of a newly chosen one,
    /// then refuses a cancelled project the caller may write to (001 FR-101).
    /// </summary>
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginPaymentWriteAsync(
        int? requestId, int? contractId, int userId, CancellationToken ct)
    {
        var planned = await PaymentProjectsAsync(requestId, contractId, ct);
        var transaction = await BeginSerializableAsync(ct);
        try
        {
            await ProjectMutationLock.AcquireAsync(db, [planned.Source?.ProjectId, planned.DestinationId], ct);
            var current = await PaymentProjectsAsync(requestId, contractId, ct);
            if (current != planned)
                throw new CrmConcurrencyException("Hợp đồng của đề nghị thanh toán đã đổi dự án. Tải lại rồi thử lại.");

            var accessibleProjectIds = await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId, ct);
            var sourceId = current.Source?.ProjectId;
            if (requestId.HasValue && (sourceId is null || !accessibleProjectIds.Contains(sourceId.Value)))
                return transaction;
            if (sourceId is int source)
                await ProjectMutationLock.EnsureNotCancelledAsync(db, source, ct);
            if (current.DestinationId is int destination && destination != sourceId &&
                accessibleProjectIds.Contains(destination))
                await ProjectMutationLock.EnsureNotCancelledAsync(db, destination, ct);
            return transaction;
        }
        catch
        {
            if (transaction is not null) await transaction.DisposeAsync();
            throw;
        }
    }

    private sealed record PaymentProjectLink(int ContractId, int? ProjectId);

    private async Task<(PaymentProjectLink? Source, int? DestinationId)> PaymentProjectsAsync(
        int? requestId, int? contractId, CancellationToken ct)
    {
        var source = requestId is int id
            ? await db.PaymentRequests.AsNoTracking().Where(item => item.Id == id)
                .Select(item => new PaymentProjectLink(item.ContractId, item.Contract.OperationalProjectId))
                .SingleOrDefaultAsync(ct)
            : null;
        var destination = contractId is int target
            ? await db.Contracts.AsNoTracking().Where(item => item.Id == target)
                .Select(item => item.OperationalProjectId).SingleOrDefaultAsync(ct)
            : null;
        return (source, destination);
    }

    /// <summary>Only open requests that need a QS batch and have none are warned about pending ones.</summary>
    private async Task AttachPendingQsAsync(IReadOnlyCollection<PaymentRequestResponse> payments, CancellationToken ct)
    {
        var open = payments.Where(x => x.RequiresQs && x.ConstructionQsBatchId is null && x.Status is
            nameof(PaymentRequestStatus.Draft) or nameof(PaymentRequestStatus.UnderValidation) or
            nameof(PaymentRequestStatus.ReadyForApproval) or nameof(PaymentRequestStatus.Approved)).ToList();
        if (open.Count == 0) return;
        var pending = await PaymentQsRules.PendingCodesAsync(db, open.Select(x => x.ContractId).Distinct().ToList(), ct);
        foreach (var payment in open) payment.PendingQsCodes = pending[payment.ContractId].ToList();
    }

    private async Task<PaymentRequest?> ScopedPaymentRequestAsync(int id, int userId, CancellationToken ct)
    {
        var accessibleProjectIds = (await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId, ct)).ToArray();
        return await db.PaymentRequests.SingleOrDefaultAsync(item => item.Id == id &&
            item.Contract.OperationalProjectId.HasValue &&
            accessibleProjectIds.Contains(item.Contract.OperationalProjectId.Value), ct);
    }

    private async Task<AccountingCorrectionResponse?> GetCorrectionAsync(int id, CancellationToken ct)
    {
        var entity = await CorrectionQuery().SingleOrDefaultAsync(item => item.Id == id, ct);
        return entity is null ? null : MapCorrection(entity);
    }

    private static PaymentRequestResponse MapPayment(PaymentRequest item) => new()
    {
        Id = item.Id,
        Code = item.Code,
        CreatedByUserId = item.CreatedByUserId,
        IsSiteRequest = item.IsSiteRequest,
        ContractId = item.ContractId,
        ContractNumber = item.Contract.ContractNumber,
        VendorId = item.VendorId,
        VendorName = item.Vendor.CompanyName,
        ContractPaymentMilestoneId = item.ContractPaymentMilestoneId,
        ConstructionQsBatchId = item.ConstructionQsBatchId,
        ConstructionQsCode = item.ConstructionQsBatch?.Code,
        RequiresQs = PaymentQsRules.Applies(item.Contract),
        NoQsReason = PaymentQsRules.NoQsReason(item),
        SupplierInvoiceNumber = item.SupplierInvoiceNumber,
        InvoiceDate = item.InvoiceDate,
        InvoiceAmount = item.InvoiceAmount,
        FineDeduction = item.FineDeduction,
        FineReductionReason = item.FineReductionReason,
        Currency = item.Currency,
        Status = item.Status.ToString(),
        RevisionNumber = item.RevisionNumber,
        Revisions = JsonSerializer.Deserialize<List<PaymentRequestRevisionResponse>>(item.RevisionHistoryJson) ?? [],
        ReceivedAt = item.ReceivedAt,
        ValidatedAt = item.ValidatedAt,
        AssignedAccountantUserId = item.AssignedAccountantUserId,
        AssignedAccountantName = item.AssignedAccountant.FullName ?? item.AssignedAccountant.Email,
        SubmittedAt = item.SubmittedAt,
        SubmittedByUserId = item.SubmittedByUserId,
        ApprovedAt = item.ApprovedAt,
        ApprovedByUserId = item.ApprovedByUserId,
        PaidAt = item.PaidAt,
        ExchangeRateToVnd = item.ExchangeRateToVnd,
        ReversedOn = item.ReversedOn,
        ReversedAt = item.ReversedAt,
        ReversedByUserId = item.ReversedByUserId,
        ReversalReason = item.ReversalReason,
        PaidByUserId = item.PaidByUserId,
        RejectedAt = item.RejectedAt,
        CancelledAt = item.CancelledAt,
        DecisionReason = item.DecisionReason,
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
        Attachments = item.Attachments.Select(attachment => new PaymentAttachmentResponse
        {
            Id = attachment.Id,
            FileName = attachment.FileName,
            FilePath = attachment.FilePath,
            ProjectDocumentId = attachment.ProjectDocumentId,
        }).ToList(),
        Events = item.Events.Select(entry => new PaymentRequestEventResponse
        {
            Id = entry.Id,
            FromStatus = entry.FromStatus?.ToString(),
            ToStatus = entry.ToStatus.ToString(),
            Reason = entry.Reason,
            ChangedByUserId = entry.ChangedByUserId,
            ChangedByName = entry.ChangedByUser.FullName ?? entry.ChangedByUser.Email,
            ChangedAt = entry.ChangedAt,
        }).ToList(),
    };

    private static AccountingPeriodResponse MapPeriod(AccountingPeriod item) => new()
    {
        Id = item.Id,
        Year = item.Year,
        Month = item.Month,
        PeriodStartUtc = item.PeriodStartUtc,
        PeriodEndUtc = item.PeriodEndUtc,
        Status = item.Status.ToString(),
        ClosingAt = item.ClosingAt,
        ClosedAt = item.ClosedAt,
        CloseReason = item.CloseReason,
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
    };

    private static AccountingCorrectionResponse MapCorrection(AccountingCorrection item) => new()
    {
        Id = item.Id,
        Code = item.Code,
        OperationalProjectId = item.OperationalProjectId,
        ProjectName = item.OperationalProject.Name,
        AccountingPeriodId = item.AccountingPeriodId,
        PeriodLabel = $"{item.AccountingPeriod.Year:D4}-{item.AccountingPeriod.Month:D2}",
        SourceEntityType = item.SourceEntityType,
        SourceEntityId = item.SourceEntityId,
        ReasonCode = item.ReasonCode,
        OriginalValue = item.OriginalValue,
        CorrectedValue = item.CorrectedValue,
        Currency = item.Currency,
        Note = item.Note,
        ResponsibleAccountantUserId = item.ResponsibleAccountantUserId,
        ResponsibleAccountantName = item.ResponsibleAccountant.FullName ?? item.ResponsibleAccountant.Email,
        Status = item.Status.ToString(),
        RecordedByUserId = item.RecordedByUserId,
        SubmittedByUserId = item.SubmittedByUserId,
        SubmittedAt = item.SubmittedAt,
        ApprovedAt = item.ApprovedAt,
        RejectedAt = item.RejectedAt,
        DecisionReason = item.DecisionReason,
        ReversalOfCorrectionId = item.ReversalOfCorrectionId,
        ReversedAt = item.ReversedAt,
        RowVersion = CrmConcurrency.Encode(item.RowVersion),
    };

    private static string? TrimOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static PaymentRequestEvent NewPaymentEvent(
        PaymentRequestStatus? from,
        PaymentRequestStatus to,
        int userId,
        string? reason,
        DateTime? changedAt = null) => new()
        {
            FromStatus = from,
            ToStatus = to,
            ChangedByUserId = userId,
            Reason = TrimOrNull(reason),
            ChangedAt = changedAt ?? DateTime.UtcNow,
        };
}
