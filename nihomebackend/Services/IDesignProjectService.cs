using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Services;

/// <summary>
/// Thrown for expected business-rule violations in the DesignProject
/// workflow. Controller converts to HTTP 400.
/// </summary>
public class DesignProjectOperationException(
    string message, string code = "VALIDATION_FAILED", string? field = null, int status = 400) : Exception(message)
{
    public string Code { get; } = code;
    public string? Field { get; } = field;
    public int Status { get; } = status;
}

/// <summary>
/// M2 DesignProject (Dự án thiết kế) service — NIH-113 overview slice.
/// Owns CRUD and explicit Opportunity/Contract creation paths. Per-stage documents (Concept /
/// Basic / Shop Drawing / Revision / IFC) and the team roster ship in
/// NIH-114..118 and are layered on top of this interface.
/// </summary>
public interface IDesignProjectService
{
    Task<DesignProjectListResponse> ListAsync(DesignProjectListParams parameters, int callerUserId, CancellationToken ct = default);

    Task<DesignProjectResponse?> GetAsync(int id, CancellationToken ct = default);

    Task<DesignProjectResponse> CreateAsync(CreateDesignProjectRequest request, int callerUserId, CancellationToken ct = default);

    /// <summary>
    /// Starts Concept from an Opportunity's shared operational project. The
    /// operation reuses the oldest Design flow under the allocation lock;
    /// additional flows are created explicitly with independent teams/schedules.
    /// </summary>
    Task<EnsureDesignProjectResult> EnsureForOpportunityAsync(
        int opportunityId,
        int callerUserId,
        bool canSeeAll,
        StartOpportunityDesignRequest request,
        CancellationToken ct = default);

    Task<DesignProjectResponse?> UpdateAsync(int id, UpdateDesignProjectRequest request, int callerUserId, CancellationToken ct = default);

    /// <summary>Ends a dossier that will not continue. Data stays; the dossier becomes read-only.</summary>
    Task<DesignProjectResponse?> CloseAsync(int id, string reason, int callerUserId, CancellationToken ct = default);

    /// <summary>
    /// Idempotent explicit creation from a contract. Skips when a design
    /// project is already linked to the contract.
    /// Returns the linked project (existing or new) so the caller can log.
    /// </summary>
    Task<DesignProjectResponse> EnsureForContractAsync(Contract contract, int? callerUserId, CancellationToken ct = default);

    /// <summary>What a permanent delete of the dossier removes, unlinks or is blocked by.</summary>
    Task<DeletionImpactResponse?> GetDeletionImpactAsync(int id, CancellationToken ct = default);

    Task<HardDeleteOperationResult?> DeleteAsync(
        int id,
        ConfirmDeletionRequest request,
        int callerUserId,
        CancellationToken ct = default);
}
