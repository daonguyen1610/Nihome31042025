using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IContractService
{
    Task<bool> CanUseReferencesAsync(UpsertContractRequest request, int? id, int userId, bool canSeeAll, CancellationToken ct);
    Task<bool> CanUseLinkedQuoteAsync(int quoteId, int userId, CancellationToken ct);
    Task<ContractListResponse> ListAsync(
        int callerUserId,
        bool canSeeAll,
        ContractStatus? status = null,
        ContractDirection? direction = null,
        ContractType? type = null,
        int? vendorId = null,
        int? ownerUserId = null,
        int? customerId = null,
        int? operationalProjectId = null,
        string? search = null,
        DateTime? signedFrom = null,
        DateTime? signedTo = null,
        DateTime? endFrom = null,
        DateTime? endTo = null,
        decimal? valueMin = null,
        decimal? valueMax = null,
        int page = 1,
        int pageSize = 20,
        string? sortBy = null,
        string? sortDirection = null,
        bool includeAll = false,
        CancellationToken ct = default,
        bool overdueOnly = false);

    Task<ContractFilterOptionsResponse> GetFilterOptionsAsync(
        int callerUserId,
        bool canSeeAll,
        ContractDirection? direction,
        CancellationToken ct = default);

    Task<ContractResponse?> GetAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default);

    /// <summary>
    /// Adds each contract's project site details (address, type of works, sector, area) for the
    /// projects the caller may open, the same rule as the contract page. Used by the export.
    /// </summary>
    Task IncludeProjectSitesAsync(ContractListResponse list, int callerUserId, CancellationToken ct = default);

    Task<IReadOnlyList<ContractSourceLeadResponse>?> GetSourceLeadsAsync(
        int id, int callerUserId, bool canSeeAllContracts, bool canSeeAllLeads, CancellationToken ct = default);

    Task<string> PreviewNextNumberAsync(CancellationToken ct = default);

    Task<ContractResponse> CreateAsync(
        UpsertContractRequest req, int callerUserId, bool canReassignOwner, CancellationToken ct = default);

    Task<ContractResponse?> UpdateAsync(
        int id, UpsertContractRequest req, int callerUserId, bool canSeeAll, bool canReassignOwner, CancellationToken ct = default);

    Task<bool> DeleteAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default, string? rowVersion = null);

    /// <summary>Transition the contract to <paramref name="newStatus"/>.
    /// Rejects illegal transitions and pre-conditions (e.g. missing signed
    /// scan when moving Signed → InProgress, unpaid milestones when
    /// closing to Completed).</summary>
    /// <summary>Attach an approved quote to an existing customer contract.
    /// Returns <c>null</c> when the contract is missing or out of scope.</summary>
    Task<ContractResponse?> LinkQuoteAsync(
        int id, int quoteId, int callerUserId, bool canSeeAll, string? rowVersion, CancellationToken ct = default);

    Task<ContractResponse?> TransitionStatusAsync(
        int id, ContractStatus newStatus, int callerUserId, bool canSeeAll, CancellationToken ct = default, string? rowVersion = null,
        string? reason = null);

    /// <summary>Cancel a signed sale or purchase contract with a reason; a won opportunity that rests only on it goes back to Negotiation.</summary>
    Task<ContractResponse?> CancelSignedAsync(
        int id, string reason, int callerUserId, string? rowVersion, CancellationToken ct = default);

    /// <summary>Quyết toán: InProgress → Settled with date, value and uploaded HD-04 minutes.</summary>
    Task<ContractResponse?> SettleAsync(
        int id, DateTime? settledDate, decimal? settlementValue, int callerUserId, bool canSeeAll,
        string? rowVersion, CancellationToken ct = default);

    /// <summary>Thanh lý: Settled → Liquidated with date, uploaded HD-05 minutes and every milestone paid.</summary>
    Task<ContractResponse?> LiquidateAsync(
        int id, DateTime? liquidatedDate, int callerUserId, bool canSeeAll, string? rowVersion, CancellationToken ct = default);

    /// <summary>Update a single milestone's status (Pending / Requested /
    /// Paid). Returns the refreshed contract response, or <c>null</c> if
    /// the contract or milestone is not found / not owned.</summary>
    Task<ContractResponse?> UpdateMilestoneStatusAsync(
        int contractId, int milestoneId, PaymentMilestoneStatus newStatus, DateTime? actualPaymentDate,
        int? responsibleAccountantUserId, string? note, int callerUserId, bool canSeeAll,
        CancellationToken ct = default, string? rowVersion = null);

    Task<ContractResponse?> UpdatePaymentScheduleAsync(
        int contractId, UpdateContractPaymentScheduleRequest request,
        int callerUserId, bool canSeeAll, CancellationToken ct = default);
}

/// <summary>Thrown when the caller submits a contract number that already
/// exists on a different row.</summary>
public class ContractDuplicateNumberException(string contractNumber)
    : InvalidOperationException($"Contract number '{contractNumber}' already exists.")
{
    public string ContractNumber { get; } = contractNumber;
}

public class ContractValidationException(string message, string? code = null, object? details = null)
    : InvalidOperationException(message)
{
    public string? Code { get; } = code;
    /// <summary>Values the localized message of the code needs.</summary>
    public object? Details { get; } = details;
}
