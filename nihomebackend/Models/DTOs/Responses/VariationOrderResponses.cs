namespace NihomeBackend.Models.DTOs.Responses;

public sealed record VariationOrderLineResponse(int Id, int? ProjectBoqLineId, string ItemCode, string Description,
    string Unit, decimal? CurrentQuantity, decimal QuantityDelta, decimal UnitPrice, decimal Amount, decimal BoqAmount);

public sealed record VariationOrderResponse(int Id, int OperationalProjectId, string Code, int ContractId, string ContractNumber,
    string Title, string Reason, string Status, decimal TotalAmount, decimal GrossAbsoluteAmount, int SourceBoqRevisionId,
    int SourceBoqRevisionNumber,
    int PreparedByUserId, string PreparedByName, DateTime? SubmittedAt, int? CheckedByUserId, string? CheckedByName,
    DateTime? CheckedAt, bool RequiresBoardApproval, decimal? ApprovalLimit, int? ApprovedByUserId, string? ApprovedByName,
    DateTime? ApprovedAt, DateTime? ReturnedAt, string? ReturnReason, int? ContractAppendixId, int? ResultBoqRevisionId,
    int? ResultBoqRevisionNumber, DateTime UpdatedAt, string RowVersion, IReadOnlyList<VariationOrderLineResponse> Lines,
    bool ChangesContractPrice = true, string? ContractAppendixStatus = null,
    DateOnly? ClientConfirmedOn = null, string? ClientConfirmationFileName = null, string? ClientConfirmedByName = null);

public sealed record VariationOrderContractOption(int Id, string ContractNumber, string CustomerName);

public sealed record VariationOrderBoqLineOption(int Id, string ItemCode, string Description, string Unit,
    decimal ApprovedQuantity, decimal BudgetUnitPrice, decimal CommittedQuantity);

/// <summary>What a VO is prepared against: signed customer contracts, the current BOQ and limit B.</summary>
public sealed record VariationOrderReferencesResponse(IReadOnlyList<VariationOrderContractOption> Contracts,
    int? BoqRevisionId, int? BoqRevisionNumber, IReadOnlyList<VariationOrderBoqLineOption> BoqLines, decimal? ApprovalLimit,
    int? ProjectManagerUserId = null);
