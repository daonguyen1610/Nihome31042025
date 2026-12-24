using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>Thrown for expected business-rule violations in the acceptance workflow (converted to HTTP 400).</summary>
public class AcceptanceRecordOperationException(string message, string? code = null) : Exception(message)
{
    /// <summary>A stable code the UI maps to a translated message; null for older rules.</summary>
    public string? Code { get; } = code;
}

/// <summary>
/// NIH-143 M4 partial acceptance service. Owns the
/// <see cref="Models.AcceptanceRecord"/> lifecycle:
/// Draft → Submitted → Approved / Rejected → Draft (revision) → Cancelled.
///
/// Approval is a permission-gated action (see
/// <see cref="Controllers.AcceptanceRecordsController.Approve"/>) so
/// the service just enforces state transitions and records the caller.
/// </summary>
public interface IAcceptanceRecordService
{
    Task<AcceptanceRecordListResponse> ListAsync(AcceptanceRecordListParams parameters, int callerUserId, bool canSeeAll, CancellationToken ct = default);

    Task<AcceptanceRecordResponse?> GetAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default);

    Task<AcceptanceRecordResponse> CreateAsync(CreateAcceptanceRecordRequest request, int callerUserId, bool canSeeAll = true, CancellationToken ct = default);

    Task<AcceptanceRecordResponse?> UpdateAsync(int id, UpdateAcceptanceRecordRequest request, int callerUserId, bool canSeeAll = true, CancellationToken ct = default);

    /// <summary>Non-approving transitions: Submit / Reject / Revise / Cancel. Refuses Approve.</summary>
    Task<AcceptanceRecordResponse?> TransitionAsync(int id, TransitionAcceptanceStatusRequest request, int callerUserId, bool canSeeAll = true,
        bool canApprove = false, CancellationToken ct = default);

    /// <summary>Dedicated approve endpoint — separate permission gate.</summary>
    Task<AcceptanceRecordResponse?> ApproveAsync(int id, TransitionAcceptanceStatusRequest request, int callerUserId, bool canSeeAll = true, CancellationToken ct = default);

    Task<bool> ArchiveAsync(int id, string reason, int callerUserId, bool canSeeAll, bool canApprove, CancellationToken ct = default);

    Task<BulkArchiveRecordsResponse> BulkArchiveAsync(IReadOnlyList<int> ids, string reason, int callerUserId, bool canSeeAll, bool canApprove, CancellationToken ct = default);

    Task<AcceptanceRecordResponse?> RestoreAsync(int id, int callerUserId, bool canSeeAll, bool canApprove, CancellationToken ct = default);

    Task<DeletionImpactResponse?> GetDeletionImpactAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default);

    Task<bool> PurgeAsync(int id, ConfirmDeletionRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default);
}
