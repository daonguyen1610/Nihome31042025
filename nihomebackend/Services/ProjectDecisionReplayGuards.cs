using Microsoft.AspNetCore.Mvc;

namespace NihomeBackend.Services;

public sealed class ProjectScheduleReplayGuard(IProjectScheduleService schedule, IProjectAccessService access)
    : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        if (Id(context, "projectId") is not int projectId) return new NotFoundResult();
        if (Operation(context) == "Review")
            return Id(context, "revisionId") is int revisionId &&
                await schedule.CanReplayReviewAsync(projectId, revisionId, ct) ? null : new ForbidResult();

        if (!await access.CanViewOperationalProjectAsync(userId, projectId, ct)) return new NotFoundResult();
        return await schedule.CanAuthorScheduleAsync(userId, ct) ? null : new ForbidResult();
    }
}

public sealed class ProjectClosureReplayGuard(IProjectClosureService closure) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct) =>
        Id(context, "projectId") is int projectId && Id(context, "gateId") is int gateId &&
        await closure.CanReplayDecisionAsync(projectId, gateId, ct) ? null : new ForbidResult();
}
