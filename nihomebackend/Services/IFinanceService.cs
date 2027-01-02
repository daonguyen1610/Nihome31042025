using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IFinanceService
{
    Task<IReadOnlyList<SitePaymentProjectOption>> ListSitePaymentProjectsAsync(int userId, CancellationToken ct);
    Task<PaymentReferencesResponse?> GetSitePaymentReferencesAsync(int projectId, int userId, CancellationToken ct);
    Task<IReadOnlyList<PaymentRequestResponse>?> ListSitePaymentsAsync(int projectId, int userId, CancellationToken ct);
    Task<PaymentRequestResponse?> GetSitePaymentAsync(int projectId, int id, int userId, CancellationToken ct);
    Task<PaymentRequestResponse?> CreateSitePaymentAsync(int projectId, PaymentRequestUpsertRequest request, int userId, CancellationToken ct);
    Task<PaymentRequestResponse?> UpdateSitePaymentAsync(int projectId, int id, PaymentRequestUpsertRequest request, int userId, CancellationToken ct);
    Task<PaymentRequestResponse?> SubmitSitePaymentAsync(int projectId, int id, FinanceTransitionRequest request, int userId, CancellationToken ct);
    Task<PaymentRequestResponse?> UploadSitePaymentAttachmentAsync(int projectId, int id, PaymentAttachmentUploadRequest request, int userId, CancellationToken ct);
    Task<PaymentRequestResponse?> RemoveSitePaymentAttachmentAsync(int projectId, int id, int attachmentId, string rowVersion, int userId, CancellationToken ct);
    Task<ProjectDocumentDownload?> DownloadPaymentAttachmentAsync(int id, int attachmentId, int? revisionNumber, int userId, CancellationToken ct);
    Task<PaymentReferencesResponse> GetPaymentReferencesAsync(int userId, CancellationToken ct = default);
    Task<IReadOnlyList<PaymentRequestResponse>> ListPaymentRequestsAsync(int userId, CancellationToken ct = default);
    Task<IReadOnlyList<AccountingPeriodResponse>> ListPeriodsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<AccountingCorrectionResponse>> ListCorrectionsAsync(CancellationToken ct = default);
    Task<PaymentRequestResponse> CreatePaymentRequestAsync(PaymentRequestUpsertRequest request, int userId, CancellationToken ct = default);
    Task<PaymentRequestResponse?> UpdatePaymentRequestAsync(int id, PaymentRequestUpsertRequest request, int userId, CancellationToken ct = default);
    Task<PaymentRequestResponse?> RevisePaymentRequestAsync(int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default);
    Task<PaymentRequestResponse?> SubmitPaymentRequestAsync(int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default);
    Task<PaymentRequestResponse?> ValidatePaymentRequestAsync(int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default);
    Task<PaymentRequestResponse?> DecidePaymentRequestAsync(int id, FinanceDecisionRequest request, int userId, CancellationToken ct = default);
    Task<PaymentRequestResponse?> ReversePaymentRequestAsync(int id, CashReversalRequest request, int userId, CancellationToken ct = default);
    Task<PaymentRequestResponse?> PayPaymentRequestAsync(int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default);
    Task<PaymentRequestResponse?> CancelPaymentRequestAsync(int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default);
    Task<AccountingPeriodResponse> CreatePeriodAsync(AccountingPeriodCreateRequest request, CancellationToken ct = default);
    Task<AccountingPeriodResponse?> StartClosingPeriodAsync(int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default);
    Task<AccountingPeriodResponse?> ClosePeriodAsync(int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default);
    Task<AccountingCorrectionResponse> CreateCorrectionAsync(AccountingCorrectionUpsertRequest request, int userId, CancellationToken ct = default);
    Task<AccountingCorrectionResponse?> UpdateCorrectionAsync(int id, AccountingCorrectionUpsertRequest request, CancellationToken ct = default);
    Task<AccountingCorrectionResponse?> SubmitCorrectionAsync(int id, FinanceTransitionRequest request, int userId, CancellationToken ct = default);
    Task<AccountingCorrectionResponse?> DecideCorrectionAsync(int id, FinanceDecisionRequest request, int userId, CancellationToken ct = default);
    Task<AccountingCorrectionResponse?> ReverseCorrectionAsync(int id, AccountingCorrectionReversalRequest request, int userId, CancellationToken ct = default);
}

/// <summary>A business-rule refusal; <see cref="Code"/> lets the client say it in the user's language.</summary>
public sealed class FinanceOperationException(string message, string? code = null, int status = 400,
    IReadOnlyDictionary<string, object>? values = null) : Exception(message)
{
    public string? Code { get; } = code;
    public int Status { get; } = status;
    /// <summary>Fills the translated text of <see cref="Code"/>.</summary>
    public IReadOnlyDictionary<string, object>? Values { get; } = values;
}
