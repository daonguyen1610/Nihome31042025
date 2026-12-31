using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed class DepartmentWorkPackageOperationException(string message, string? code = null, string? field = null) : Exception(message)
{
    public string? Code { get; } = code;
    public string? Field { get; } = field;
}
public sealed class DepartmentWorkPackageScopeException(string message) : Exception(message);

public interface IDepartmentWorkPackageService
{
    Task<IReadOnlyList<WorkPackageApproverOption>> ListInputPriceApproversAsync(
        int packageId, int callerUserId, CancellationToken ct = default);
    /// <summary>Active NICON users with an email, suggested while typing CC addresses.</summary>
    Task<IReadOnlyList<WorkPackageApproverOption>> ListEmailContactsAsync(
        int packageId, int callerUserId, CancellationToken ct = default);
    Task<WorkPackageApprovalPreview> PreviewApprovalEmailAsync(int packageId, int? offerId, int callerUserId, CancellationToken ct = default, WorkPackageApprovalRecipientsRequest? recipients = null);
    Task<DeletionImpactResponse?> GetDeletionImpactAsync(int id, int callerUserId, CancellationToken ct = default);
    Task<bool> DeleteAsync(int id, ConfirmDeletionRequest request, int callerUserId, CancellationToken ct = default);
    Task<DeletionImpactResponse?> GetTaskDeletionImpactAsync(int packageId, int taskId, int callerUserId, CancellationToken ct = default);
    Task<bool> DisableTaskAsync(int packageId, int taskId, string? rowVersion, int callerUserId, CancellationToken ct = default);
    Task<bool> RestoreTaskAsync(int packageId, int taskId, string? rowVersion, int callerUserId, CancellationToken ct = default);
    Task<bool> PermanentlyDeleteTaskAsync(int packageId, int taskId, ConfirmDeletionRequest request, int callerUserId, CancellationToken ct = default);
    Task<int> PurgeExpiredDisabledTasksAsync(DateTime utcNow, CancellationToken ct = default);
    Task<List<DepartmentOptionResponse>> DepartmentsAsync(CancellationToken ct = default);
    Task<ContractWorkProgress> GetContractProgressAsync(int contractId, int callerUserId, bool canViewAll, CancellationToken ct = default);
    Task<DepartmentWorkPackageListResponse> ListAsync(DepartmentWorkPackageQuery query, int callerUserId, bool canViewAll, CancellationToken ct = default);
    Task<DepartmentWorkPackageResponse?> GetAsync(int id, int callerUserId, bool canViewAll, CancellationToken ct = default);
    Task<List<int>> VisiblePackageIdsAsync(IReadOnlyCollection<int> packageIds, int callerUserId, CancellationToken ct);
    /// <summary>
    /// Writes the history of a task another service added, and of its package when that is new too, the same way
    /// <see cref="CreateAsync"/> and <see cref="AddTaskAsync"/> do. Runs in the caller's transaction.
    /// </summary>
    Task RecordCreationAsync(int packageId, bool newPackage, int taskId, int callerUserId, CancellationToken ct);
    /// <summary>Writes the history of a task another service edited. Runs in the caller's transaction.</summary>
    Task RecordTaskUpdateAsync(int packageId, int taskId, int callerUserId, CancellationToken ct);
    /// <summary>The role group a user's work packages belong to: the department, else the group of the role.</summary>
    Task<int?> RoleGroupIdAsync(int userId, CancellationToken ct);
    Task<DepartmentWorkPackageOptionsResponse> OptionsAsync(int callerUserId, CancellationToken ct = default);
    Task<IReadOnlyList<DepartmentWorkPackageHistoryResponse>?> HistoryAsync(int id, int callerUserId, bool canViewAll, CancellationToken ct = default);
    Task<DepartmentWorkPackageResponse> CreateAsync(CreateDepartmentWorkPackageRequest request, int callerUserId, CancellationToken ct = default);
    Task<DepartmentWorkPackageResponse?> UpdateAsync(int id, UpdateDepartmentWorkPackageRequest request, int callerUserId, CancellationToken ct = default);
    Task<DepartmentWorkTaskResponse> AddTaskAsync(int packageId, UpsertDepartmentWorkTaskRequest request, int callerUserId, CancellationToken ct = default);
    Task<DepartmentWorkTaskResponse?> UpdateTaskAsync(int packageId, int taskId, UpsertDepartmentWorkTaskRequest request, int callerUserId, CancellationToken ct = default);
    Task<IReadOnlyList<TaskPriorityChangeResponse>?> GetTaskPriorityHistoryAsync(int packageId, int taskId, int callerUserId, bool canViewAll, CancellationToken ct = default);
    Task<IReadOnlyList<ScheduleOverrunResponse>?> GetTaskScheduleOverrunsAsync(int packageId, int taskId, int callerUserId, bool canViewAll, CancellationToken ct = default);
    Task<DepartmentWorkTaskResponse?> SetTaskPriorityAsync(int packageId, int taskId, SetTaskPriorityRequest request, int callerUserId, CancellationToken ct = default);
    Task<DepartmentWorkTaskResponse?> UpdateProgressAsync(int packageId, int taskId, UpdateDepartmentWorkTaskProgressRequest request, int callerUserId, CancellationToken ct = default);
    Task<DepartmentWorkTaskResponse?> VerifyTaskAsync(int packageId, int taskId, VerifyDepartmentWorkTaskRequest request, int callerUserId, CancellationToken ct = default, int? actedByUserId = null);
    Task<InputPriceOfferResponse> AddInputPriceOfferAsync(int packageId, UpsertInputPriceOfferRequest request, int callerUserId, CancellationToken ct = default);
    Task<InputPriceOfferResponse?> UpdateInputPriceOfferAsync(int packageId, int offerId, UpsertInputPriceOfferRequest request, int callerUserId, CancellationToken ct = default);
    Task<InputPriceOfferResponse?> SubmitInputPriceOfferAsync(int packageId, int offerId, SubmitBusinessRecordRequest request, int callerUserId, CancellationToken ct = default);
    Task<InputPriceOfferResponse?> DecideInputPriceOfferAsync(int packageId, int offerId, DecideBusinessRecordRequest request, int callerUserId, CancellationToken ct = default, int? actedByUserId = null);
    Task<FinanceReviewResponse> SaveFinanceReviewAsync(int packageId, UpsertFinanceReviewRequest request, int callerUserId, CancellationToken ct = default);
    Task<FinanceReviewResponse?> SubmitFinanceReviewAsync(int packageId, SubmitBusinessRecordRequest request, int callerUserId, CancellationToken ct = default);
    Task<FinanceReviewResponse?> DecideFinanceReviewAsync(int packageId, DecideBusinessRecordRequest request, int callerUserId, CancellationToken ct = default, int? actedByUserId = null);
    Task<bool> CanCreateAsync(CreateDepartmentWorkPackageRequest request, int userId, CancellationToken ct);
    Task<bool> CanWritePackageAsync(int id, int userId, string? operation, CancellationToken ct);
    Task<bool> CanWriteTaskAsync(int packageId, int taskId, int userId, string? operation, CancellationToken ct);
    Task<int> RequireBoqUploadProjectAsync(int packageId, int callerUserId, CancellationToken ct = default);
    Task<WorkPackageBoqWorkbookResponse> RecordBoqUploadAsync(int packageId, int revisionId, int callerUserId, CancellationToken ct = default);
    Task<int?> FindVisibleBoqProjectAsync(int packageId, int revisionId, int callerUserId, bool canViewAll, CancellationToken ct = default);
    Task<WorkPackageApprovalPreview> PreviewBoqApprovalEmailAsync(int packageId, int revisionId, int callerUserId, CancellationToken ct = default, WorkPackageApprovalRecipientsRequest? recipients = null);
    Task<WorkPackageBoqWorkbookResponse?> SubmitBoqWorkbookAsync(int packageId, int revisionId, SubmitBusinessRecordRequest request, int callerUserId, CancellationToken ct = default);
    Task<WorkPackageBoqWorkbookResponse?> DecideBoqWorkbookAsync(int packageId, int revisionId, DecideBusinessRecordRequest request, int callerUserId, CancellationToken ct = default, int? actedByUserId = null);
}
