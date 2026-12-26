using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public class HandoverRecordOperationException(string message, string? code = null) : Exception(message)
{
    /// <summary>A stable code the UI maps to a translated message; null for older rules.</summary>
    public string? Code { get; } = code;
}

public class HandoverRecordConflictException(string message) : Exception(message)
{
}

public interface IHandoverRecordService
{
    /// <summary>As-built, punch and acceptance state of one project; gate 6 reads it again when it is sent and approved.</summary>
    Task<HandoverReadinessResponse> GetProjectReadinessAsync(int operationalProjectId, CancellationToken ct = default);
    Task<HandoverRecordListResponse> ListAsync(HandoverRecordListParams parameters, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<List<HandoverRecordResponse>> ExportAsync(HandoverRecordListParams parameters, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<HandoverRecordResponse?> GetAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<HandoverRecordResponse> CreateAsync(CreateHandoverRecordRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<HandoverRecordResponse?> UpdateAsync(int id, UpdateHandoverRecordRequest request, int callerUserId, bool canSeeAll,
        bool canChangeResponsible = false, CancellationToken ct = default);
    Task<HandoverRecordResponse?> TransitionAsync(int id, TransitionHandoverStatusRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<HandoverRecordResponse?> CompleteAsync(int id, TransitionHandoverStatusRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<bool> ArchiveAsync(int id, string reason, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<HandoverRecordResponse?> RestoreAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<DeletionImpactResponse?> GetDeletionImpactAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<bool> PurgeAsync(int id, ConfirmDeletionRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default);
}