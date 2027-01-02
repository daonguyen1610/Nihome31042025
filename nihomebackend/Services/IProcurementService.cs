using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IProcurementService
{
    Task<ProcurementWorkspaceResponse> GetWorkspaceAsync(int projectId, int userId, CancellationToken ct = default);
    /// <summary>Takes the per-project BOQ reservation lock. Call first inside the transaction that reads and reserves.</summary>
    Task LockBoqReservationsAsync(int projectId, CancellationToken ct = default);
    /// <summary>Active members of the project who hold the buyer permission, for the assigned-buyer picker.</summary>
    Task<IReadOnlyList<ProcurementBuyerResponse>> ListBuyersAsync(int projectId, CancellationToken ct = default);
    Task<MaterialRequestListResponse> ListMaterialRequestsAsync(int projectId, MaterialRequestListParams parameters, CancellationToken ct = default, bool canReadSource = false);
    Task<MaterialRequestDetailResponse?> GetMaterialRequestAsync(int projectId, int id, int userId, CancellationToken ct = default);
    Task<ProjectBoqRevisionListResponse> ListBoqRevisionsAsync(int projectId, ProjectBoqRevisionListQuery query, int userId, CancellationToken ct = default);
    Task<IReadOnlyList<ProjectBoqRevisionListItemResponse>> ExportBoqRevisionsAsync(int projectId, ProjectBoqRevisionListQuery query, CancellationToken ct = default);
    Task<IReadOnlyList<BoqForecastEntryResponse>> ListBoqForecastsAsync(int projectId, string itemCode, CancellationToken ct = default);
    Task<BoqLineForecastResponse> RecordBoqForecastAsync(int projectId, BoqForecastRequest request, int userId, CancellationToken ct = default);
    Task<ProjectBoqRevisionResponse?> GetBoqRevisionAsync(int projectId, int id, int userId, CancellationToken ct = default);
    Task<BoqLinesResponse?> GetBoqLinesAsync(int projectId, int id, CancellationToken ct = default);
    /// <summary>
    /// The decide rule for a material request or project BOQ: the project's PM or BGĐ, never its author or sender.
    /// With <paramref name="boardOnly"/> (a material request above limit A, or sent while A was blank) only BGĐ decides.
    /// </summary>
    Task<bool> MayDecideProjectRecordAsync(int projectId, int authorUserId, int? submittedByUserId, bool boardOnly, int userId,
        CancellationToken ct = default);
    Task<ProjectBoqRevisionResponse> CreateBoqRevisionAsync(int projectId, ProjectBoqRevisionRequest request, int userId, CancellationToken ct = default);
    Task EnsureBoqUploadAllowedAsync(int projectId, int? upstreamContractId, CancellationToken ct = default);
    Task<ProjectBoqRevisionResponse?> FindDraftWorkbookRevisionAsync(int projectId, string templateCode, string sha256, int? upstreamContractId, int userId, CancellationToken ct = default, int? sourceWorkPackageId = null, decimal? costTotal = null);
    Task<ProjectBoqRevisionResponse> CreateBoqRevisionFromWorkbookAsync(int projectId, ProjectBoqWorkbookImport import, int userId, CancellationToken ct = default);
    Task<string?> GetBoqWorkbookPathAsync(int projectId, int id, CancellationToken ct = default);
    Task<ProjectBoqRevisionResponse?> UpdateBoqRevisionAsync(int projectId, int id, ProjectBoqRevisionRequest request, int userId, CancellationToken ct = default);
    Task<ProjectBoqRevisionResponse?> SubmitBoqRevisionAsync(int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct = default);
    Task<ProjectBoqRevisionResponse?> DecideBoqRevisionAsync(int projectId, int id, ProcurementDecisionRequest request, int userId, CancellationToken ct = default, int? actedByUserId = null);
    Task<ProjectBoqRevisionResponse?> ConvertTenderBoqToContractAsync(int projectId, int id, ProjectBoqContractRequest request, int userId, CancellationToken ct = default);
    /// <summary>Whether a sent request with a stored chain waits for this person, who still qualifies for its step.</summary>
    Task<bool> MayDecideStoredMaterialRequestAsync(int projectId, int id, int userId, CancellationToken ct);
    Task<MaterialRequestResponse> CreateMaterialRequestAsync(int projectId, MaterialRequestUpsertRequest request, int userId, CancellationToken ct = default);
    Task<MaterialRequestResponse> CreateHandoffMaterialRequestAsync(int projectId, MaterialRequestUpsertRequest request, int userId, CancellationToken ct = default);
    Task<MaterialRequestResponse?> UpdateMaterialRequestAsync(int projectId, int id, MaterialRequestUpsertRequest request, int userId, CancellationToken ct = default);
    /// <summary>The lines of the submitter's own draft that exceed the remaining BOQ quantity (#740).</summary>
    Task<IReadOnlyList<BoqExcessRow>?> GetMaterialRequestBoqExcessAsync(int projectId, int id, int userId, CancellationToken ct = default);
    Task<IReadOnlyList<QuoteApprovalChainStepResponse>?> GetMaterialRequestApprovalCandidatesAsync(int projectId, int id, int userId, CancellationToken ct = default);
    Task<MaterialRequestResponse?> TransferCheckedConstructionMaterialRequestAsync(ConstructionResourceRequest source, int materialRequestId, CancellationToken ct);
    Task<MaterialRequestResponse?> SubmitLegacyConstructionMaterialRequestAsync(int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct = default);
    Task<MaterialRequestResponse?> CheckMaterialRequestAtSiteAsync(int projectId, int id, ProcurementDecisionRequest request, int userId, CancellationToken ct);
    Task<(bool Check, bool Return)> MaterialSiteCheckAccessAsync(int projectId, int id, int userId, CancellationToken ct);
    Task<MaterialRequestResponse?> SubmitMaterialRequestAsync(int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct = default);
    Task<MaterialRequestResponse?> DecideMaterialRequestAsync(int projectId, int id, ProcurementDecisionRequest request, int userId, CancellationToken ct = default, int? actedByUserId = null);
    Task<MaterialRequestResponse?> CancelMaterialRequestAsync(int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct = default);
    Task<ContractLineResponse> CreateContractLineAsync(int projectId, ContractLineUpsertRequest request, CancellationToken ct = default);
    Task<ContractLineResponse?> UpdateContractLineAsync(int projectId, int id, ContractLineUpsertRequest request, CancellationToken ct = default);
    Task<WarehouseTransactionListResponse> ListWarehouseTransactionsAsync(int projectId, WarehouseTransactionListParams parameters, CancellationToken ct = default);
    Task<WarehouseReceiptDetailResponse?> GetWarehouseReceiptAsync(int projectId, int id, int userId, CancellationToken ct = default);
    Task<WarehouseReceiptResponse> CreateReceiptAsync(int projectId, WarehouseReceiptCreateRequest request, int userId, CancellationToken ct = default);
    Task<WarehouseReceiptResponse?> UpdateReceiptAsync(int projectId, int id, WarehouseReceiptCreateRequest request, int userId, CancellationToken ct = default);
    Task<WarehouseReceiptResponse?> PostReceiptAsync(int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct = default);
    Task<WarehouseReceiptResponse?> ReverseReceiptAsync(int projectId, int id, WarehouseReversalRequest request, int userId, CancellationToken ct = default);
    Task<WarehouseIssueDetailResponse?> GetWarehouseIssueAsync(int projectId, int id, int userId, CancellationToken ct = default);
    Task<WarehouseIssueResponse> CreateIssueAsync(int projectId, WarehouseIssueCreateRequest request, int userId, CancellationToken ct = default);
    Task<WarehouseIssueResponse?> UpdateIssueAsync(int projectId, int id, WarehouseIssueCreateRequest request, int userId, CancellationToken ct = default);
    Task<WarehouseIssueResponse?> PostIssueAsync(int projectId, int id, ProcurementTransitionRequest request, int userId, CancellationToken ct = default);
    Task<WarehouseIssueResponse?> ReverseIssueAsync(int projectId, int id, WarehouseReversalRequest request, int userId, CancellationToken ct = default);
    Task<VendorRatingResponse> CreateVendorRatingAsync(int projectId, VendorRatingUpsertRequest request, int userId, CancellationToken ct = default);
    Task<VendorRatingResponse?> UpdateVendorRatingAsync(int projectId, int id, VendorRatingUpsertRequest request, CancellationToken ct = default);
    Task<VendorRatingResponse?> SubmitVendorRatingAsync(int projectId, int id, ProcurementTransitionRequest request, CancellationToken ct = default);
    Task<VendorRatingResponse?> DecideVendorRatingAsync(int projectId, int id, ProcurementDecisionRequest request, int userId, CancellationToken ct = default);
}

public sealed class ProcurementOperationException(string message, string? code = null, object? values = null) : Exception(message)
{
    /// <summary>Values the translated message for <see cref="Code"/> needs, sent as <c>params</c>.</summary>
    public object? Values { get; } = values;

    /// <summary>Stable error code the admin UI translates; null for errors that only carry a message.</summary>
    public string? Code { get; } = code;
}

public sealed record ProjectBoqWorkbookImport(
    BoqTemplate Template, string FileName, string WorkbookPath, int? UpstreamContractId, BoqWorkbookParseResult Parsed,
    int? SourceWorkPackageId = null, decimal? ManualTotal = null);