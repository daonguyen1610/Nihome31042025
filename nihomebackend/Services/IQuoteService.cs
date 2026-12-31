using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Services;

public interface IQuoteService
{
    Task<QuoteListResponse> ListAsync(
        int callerUserId,
        bool canSeeAll,
        QuoteStatus? status = null,
        int? opportunityId = null,
        int? customerId = null,
        int? ownerUserId = null,
        DateTime? createdFrom = null,
        DateTime? createdTo = null,
        decimal? minValue = null,
        decimal? maxValue = null,
        string? search = null,
        int page = 1,
        int pageSize = 20,
        bool archived = false,
        CancellationToken ct = default);

    Task<QuoteResponse?> GetAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<QuoteCreationOptions> GetCreationOptionsAsync(
        int callerUserId, bool canSeeAll, bool canViewCustomers, bool canSeeAllCustomers,
        bool canManageOpportunities, int? customerId, int? projectId, int? opportunityId,
        Func<int, int?, Task<bool>> canOpenOpportunity, string? customerSearch, CancellationToken ct,
        QuoteMethod? method = null, IProjectAccessService? projectAccess = null,
        bool canViewOpportunities = false, bool canSeeAllOpportunities = false);
    /// <summary>A live Finance review package quotes this quote.</summary>
    Task<bool> HasFinanceReviewPackageAsync(int quoteId, CancellationToken ct = default);

    Task<QuoteProjectBoqLookupResponse?> GetProjectBoqAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default);

    Task<QuoteResponse> CreateAsync(
        CreateQuoteRequest request,
        int callerUserId,
        bool canManage,
        CancellationToken ct = default,
        bool canSeeAll = false,
        bool canOverrideRate = false);

    Task<QuoteResponse> CreateFileAsync(CreateFileQuoteRequest request, int callerUserId,
        bool canViewCustomers, bool canSeeAllCustomers, Func<int, int?, Task<bool>> canOpenOpportunity,
        IProjectAccessService projectAccess, IQuoteDocumentService documents, CancellationToken ct);

    Task<QuoteResponse?> LinkProjectAsync(int quoteId, LinkQuoteProjectRequest request, int callerUserId,
        bool canSeeAll, IProjectAccessService projectAccess, IQuoteDocumentService documents, CancellationToken ct);

    Task<QuoteResponse?> UpdateAsync(
        int id,
        UpdateQuoteRequest request,
        int callerUserId,
        bool canManage,
        bool canSeeAll,
        CancellationToken ct = default,
        bool canOverrideRate = false);

    Task<QuoteResponse?> SubmitAsync(int id, QuoteWorkflowRequest request, int callerUserId, bool canManage, bool canSeeAll, CancellationToken ct = default);
    Task<QuoteResponse?> ApproveAsync(int id, QuoteWorkflowRequest request, int callerUserId, bool canApprove, CancellationToken ct = default,
        int? actedByUserId = null);
    Task<QuoteResponse?> RejectInternalAsync(int id, QuoteWorkflowRequest request, int callerUserId, bool canApprove, CancellationToken ct = default,
        int? actedByUserId = null);

    /// <summary>Sales takes back a waiting quote whose current approver can no longer decide it.</summary>
    Task<QuoteResponse?> WithdrawApprovalAsync(int id, QuoteWorkflowRequest request, int callerUserId, bool canManage, bool canSeeAll, CancellationToken ct = default);
    Task<QuoteEmailPreviewResponse?> GetEmailPreviewAsync(int id, int callerUserId, bool canSeeAll, bool canEdit, CancellationToken ct = default);
    Task<QuoteResponse?> SendToCustomerAsync(int id, SendQuoteEmailRequest request, int callerUserId, bool canSend, bool canSeeAll, bool canEdit, CancellationToken ct = default);
    Task<QuoteResponse?> MarkCustomerRejectedAsync(int id, QuoteWorkflowRequest request, int callerUserId, bool canManage, bool canSeeAll, CancellationToken ct = default);
    Task<QuoteResponse?> CancelAsync(int id, QuoteWorkflowRequest request, int callerUserId, bool canManage, bool canSeeAll, CancellationToken ct = default);
    Task<QuoteResponse?> ExtendValidityAsync(int id, ExtendQuoteValidityRequest request, int callerUserId, bool canApprove, CancellationToken ct = default);

    Task<DeletionImpactResponse?> GetDeletionImpactAsync(
        int id, int callerUserId, bool canPurge, bool canSeeAll, CancellationToken ct = default);
    Task<HardDeleteOperationResult?> DeleteAsync(
        int id, ConfirmDeletionRequest request, int callerUserId,
        bool canPurge, bool canSeeAll, CancellationToken ct = default);

    Task<QuoteVersionsResponse?> GetVersionsAsync(int id, int callerUserId, bool canSeeAll, CancellationToken ct = default);
    Task<byte[]?> ExportSpreadsheetAsync(int id, int callerUserId, bool canSeeAll, string languageCode, CancellationToken ct = default);
}
