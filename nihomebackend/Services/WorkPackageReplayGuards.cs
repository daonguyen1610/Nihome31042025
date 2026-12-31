using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Services;

public sealed class WorkPackageReplayGuard(IDepartmentWorkPackageService packages) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        try
        {
            if (Id(context) is int id)
                return Visible(await packages.CanWritePackageAsync(id, userId, Operation(context), ct));
            var request = await BodyAsync<CreateDepartmentWorkPackageRequest>(context, ct);
            return Visible(request is not null && await packages.CanCreateAsync(request, userId, ct));
        }
        catch (DepartmentWorkPackageScopeException) { return new NotFoundResult(); }
        catch (DepartmentWorkPackageOperationException) { return new NotFoundResult(); }
    }
}

public sealed class WorkTaskReplayGuard(IDepartmentWorkPackageService packages) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        if (Id(context) is not int packageId || Id(context, "taskId") is not int taskId) return new NotFoundResult();
        try
        {
            return Visible(await packages.CanWriteTaskAsync(packageId, taskId, userId, Operation(context), ct));
        }
        catch (DepartmentWorkPackageScopeException) { return new NotFoundResult(); }
    }
}
