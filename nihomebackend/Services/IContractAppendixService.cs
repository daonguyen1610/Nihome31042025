using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>CRUD + approval workflow for a contract's Variation Orders
/// (<see cref="ContractAppendix"/>). Owning contract's <c>CurrentValue</c>
/// updates through <see cref="ContractService.GetAsync"/>; no separate
/// write is needed because the approved total is computed on read.</summary>
public interface IContractAppendixService
{
    Task<List<ContractAppendixResponse>?> ListAsync(int contractId, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<ContractAppendixResponse?> GetAsync(int contractId, int voId, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<ContractAppendixResponse?> CreateAsync(int contractId, UpsertContractAppendixRequest req, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<ContractAppendixResponse?> UpdateAsync(int contractId, int voId, UpsertContractAppendixRequest req, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<ContractAppendixResponse?> SubmitAsync(int contractId, int voId, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<ContractAppendixResponse?> ApproveAsync(int contractId, int voId, string? note, int callerUserId, bool canSeeAll, CancellationToken ct = default, int? actedByUserId = null);
    Task<ContractAppendixResponse?> RejectAsync(int contractId, int voId, string? note, int callerUserId, bool canSeeAll, CancellationToken ct = default, int? actedByUserId = null);
    Task<bool> ArchiveAsync(int contractId, int voId, string? reason, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<ContractAppendixResponse?> RestoreAsync(int contractId, int voId, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<DeletionImpactResponse?> GetDeletionImpactAsync(int contractId, int voId, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<bool> PurgeAsync(int contractId, int voId, ConfirmDeletionRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default);
}

public sealed class ContractAppendixOperationException(int status, string code, string message, object? parameters = null)
    : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public object? Parameters { get; } = parameters;
}
