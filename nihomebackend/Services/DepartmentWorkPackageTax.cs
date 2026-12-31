using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// The company tax tasks live in one internal package that opens by tax permission, not by department, creator
/// or lead (007-finance FR-073).
/// </summary>
public sealed partial class DepartmentWorkPackageService
{
    public const string TaxViewPermission = "finance.tax.view";
    public const string TaxManagePermission = "finance.tax.manage";

    private static bool IsTax(DepartmentWorkPackage package) => package.Purpose == WorkPackagePurpose.Tax;

    private async Task<bool> SeesAllTaxAsync(int userId, CancellationToken ct) =>
        await permissions.HasAsync(userId, TaxViewPermission, ct) ||
        await permissions.HasAsync(userId, TaxManagePermission, ct);

    private Task<bool> CanRemoveTaskAsync(DepartmentWorkTask task, int callerUserId, CancellationToken ct) =>
        IsTax(task.WorkPackage)
            ? permissions.HasAsync(callerUserId, TaxManagePermission, ct)
            : CanOperateOrAdministerAsync(task, callerUserId, ct);

    private async Task<bool> CanOperateOrAdministerAsync(
        DepartmentWorkTask task, int callerUserId, CancellationToken ct) =>
        await CanOperateTaskAsync(task, callerUserId, await IsAdministratorAsync(callerUserId, ct), ct);

    /// <summary>The tasks a person without the tax permission may see: their own, or one they confirm for someone.</summary>
    private async Task<List<DepartmentWorkTask>> OwnTaxTasksAsync(
        IEnumerable<DepartmentWorkTask> tasks, int userId, CancellationToken ct)
    {
        var own = new List<DepartmentWorkTask>();
        foreach (var task in tasks)
        {
            if (task.AssigneeUserId == userId || task.ApproverUserId == userId ||
                task.CcUsers.Any(cc => cc.UserId == userId) ||
                await projectAccess.ReachesDelegatedRecordAsync(userId, entry =>
                    entry.Item.Source == PendingApprovalSources.TaskConfirmation && entry.Key == task.Id, ct))
                own.Add(task);
        }
        return own;
    }

    /// <summary>Drops the tasks the caller may not see from a tax package loaded without tracking.</summary>
    private async Task TrimTaxTasksAsync(
        IReadOnlyCollection<DepartmentWorkPackage> packages, int userId, CancellationToken ct)
    {
        var taxPackages = packages.Where(IsTax).ToList();
        if (taxPackages.Count == 0 || await SeesAllTaxAsync(userId, ct)) return;
        foreach (var package in taxPackages)
            package.Tasks = await OwnTaxTasksAsync(package.Tasks, userId, ct);
    }
}
