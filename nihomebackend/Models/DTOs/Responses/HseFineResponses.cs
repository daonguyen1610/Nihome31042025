namespace NihomeBackend.Models.DTOs.Responses;

public sealed record HseFineContractResponse(int Id, string ContractNumber, string VendorName, string Currency);

public sealed record HseFineResponse(int Id, int HseViolationId, int ContractId, string ContractNumber,
    int VendorId, string Currency, string PenaltyClause, string DeductionClause, decimal MaximumAmount,
    decimal Amount, long EvidenceDocumentId, int ProposedByUserId, string Status, int? ApproverUserId,
    DateTime? ApprovedAt, DateOnly? NotifiedOn, DateOnly? ReplyDueOn, long? ConsentDocumentId,
    decimal? ResolvedAmount, decimal Received, decimal Outstanding, decimal Available, bool Eligible,
    bool HasLiveAllocation,
    string RowVersion,
    IReadOnlyList<HseFineEventResponse> Events)
{
    internal object? PreviousNotice { get; init; }
}

public sealed record HseFineEventResponse(
    int Id,
    string Action,
    bool Reversed,
    int UserId,
    string UserName,
    DateTime CreatedAt,
    string? Reason,
    long? DocumentId,
    decimal? Amount,
    int? PaymentRequestId,
    int? RevisionNumber,
    string? PaymentStatus,
    DateOnly? BookedOn,
    string? Reference,
    decimal? ExchangeRateToVnd);
