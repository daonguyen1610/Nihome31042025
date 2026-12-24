using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IVendorService
{
    Task<VendorListResponse> ListAsync(
        VendorType? vendorType = null,
        bool? isActive = null,
        bool? isApproved = null,
        string? search = null,
        string? sortBy = null,
        string? sortDirection = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default);

    Task<VendorResponse?> GetAsync(int id, int? callerUserId = null, CancellationToken ct = default);
    Task<VendorResponse> CreateAsync(CreateVendorRequest request, int callerUserId, CancellationToken ct = default);
    Task<VendorResponse?> UpdateAsync(int id, UpdateVendorRequest request, int callerUserId, CancellationToken ct = default);

    /// <summary>Put a supplier on the approved list or take it off, keeping who, when and why.</summary>
    Task<VendorResponse?> SetApprovalAsync(
        int id, bool approve, VendorApprovalRequest request, int callerUserId, CancellationToken ct = default);
}

public sealed class VendorDuplicateException(string message) : InvalidOperationException(message);
public sealed class VendorOperationException(string message) : InvalidOperationException(message);

/// <summary>A refused approve or revoke, with the code and HTTP status the client acts on.</summary>
public sealed class VendorApprovalException(int status, string code, string message) : InvalidOperationException(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}