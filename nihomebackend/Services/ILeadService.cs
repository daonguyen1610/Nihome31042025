using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Services;

/// <summary>
/// Owns lifecycle of CRM Leads: creation with a picked owner,
/// nurture-status updates (with permission-gated status changes),
/// convert-to-customer/opportunity, and activity timeline entries.
///
/// Access scoping (own-only vs. all-leads) is decided per call using the
/// <c>crm.leads.view.all</c> permission; callers pass in the effective
/// caller id + whether they can see all leads. The service never trusts
/// role names.
/// </summary>
public interface ILeadService
{
    Task<LeadListResponse> ListAsync(
        int callerUserId,
        bool canSeeAll,
        LeadStatus? status = null,
        string? sourceCode = null,
        string? segmentCode = null,
        int? ownerUserId = null,
        string? search = null,
        int page = 1,
        int pageSize = 20,
        bool archived = false,
        CancellationToken ct = default);

    /// <summary>Who the caller may pick as a new lead's owner: every lead handler, or only themself.</summary>
    Task<IReadOnlyList<OpportunityOwnerOptionResponse>> ListOwnerOptionsAsync(
        int callerUserId, bool canSeeAll, CancellationToken ct = default);

    Task<LeadResponse?> GetAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default);

    Task<LeadResponse> CreateAsync(
        CreateLeadRequest request,
        int callerUserId,
        bool canManage,
        string languageCode = "vi",
        CancellationToken ct = default);

    Task<LeadResponse?> UpdateAsync(
        int id,
        UpdateLeadRequest request,
        int callerUserId,
        bool canManage,
        bool canSeeAll,
        string languageCode = "vi",
        CancellationToken ct = default);

    Task<DeletionImpactResponse?> GetDeletionImpactAsync(
        int id, int callerUserId, bool canManage, bool canSeeAll, CancellationToken ct = default);

    Task<HardDeleteOperationResult?> DeleteAsync(
        int id,
        ConfirmDeletionRequest request,
        int callerUserId,
        bool canManage,
        bool canSeeAll,
        CancellationToken ct = default);

    Task<LeadResponse?> ConvertAsync(
        int id,
        ConvertLeadRequest request,
        int callerUserId,
        bool canConvert,
        CancellationToken ct = default);

    /// <summary>
    /// Undoes a conversion. Three branches — see spec A2. Only rows the convert
    /// itself created are deleted, recognised by a CreatedAt matching the lead's
    /// ConvertedAt. Failing to recognise them degrades to unlinking, never to a
    /// wrong delete.
    /// </summary>
    Task<UnconvertLeadResponse?> UnconvertAsync(
        int id,
        int callerUserId,
        bool canConvert,
        CancellationToken ct = default,
        string? rowVersion = null);

    Task<LeadActivityResponse?> AddActivityAsync(
        int leadId,
        CreateLeadActivityRequest request,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default);

}

/// <summary>Thrown when a business rule is violated (e.g. converted lead is edited).</summary>
public sealed class LeadOperationException(string message) : InvalidOperationException(message);
