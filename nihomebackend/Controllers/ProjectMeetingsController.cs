using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>Biên bản họp BB-13 of a Project, the tasks made from its conclusions and the weekly summary (QT-08 step 5).</summary>
[ApiController, Authorize]
[Route("api/operational-projects/{projectId:int}/meetings")]
[Route("api/v1/operational-projects/{projectId:int}/meetings")]
public sealed class ProjectMeetingsController(IProjectMeetingService meetings, IWeeklySummaryService summaries) : ControllerBase
{
    private const string Module = ProjectMeetingService.Module;

    [HttpGet, RequirePermission(Module, "view")]
    public Task<IActionResult> List(int projectId, CancellationToken ct) =>
        Run(uid => meetings.ListAsync(projectId, uid, ct));

    [HttpGet("weekly-summary"), RequirePermission(Module, "view")]
    public Task<IActionResult> WeeklySummary(int projectId, CancellationToken ct) =>
        Run(uid => summaries.GetAsync(projectId, uid, ct));

    [HttpPost, RequirePermission(Module, "manage"), Idempotency("operations.meetings.create", requireKey: true)]
    public Task<IActionResult> Create(int projectId, ProjectMeetingRequest request, CancellationToken ct) =>
        Run(uid => meetings.CreateAsync(projectId, request, uid, ct));

    [HttpPut("{minuteId:int}"), RequirePermission(Module, "manage")]
    public Task<IActionResult> Update(int projectId, int minuteId, ProjectMeetingRequest request, CancellationToken ct) =>
        Run(uid =>
        {
            request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
            return meetings.UpdateAsync(projectId, minuteId, request, uid, ct);
        });

    // No idempotency key: the conclusion itself can hold one task only.
    [HttpPost("{minuteId:int}/conclusions/{conclusionId:int}/task"), RequirePermission(Module, "manage")]
    public Task<IActionResult> CreateTask(
        int projectId, int minuteId, int conclusionId, ProjectMeetingTaskRequest request, CancellationToken ct) =>
        Run(uid => meetings.CreateTaskAsync(projectId, minuteId, conclusionId, request, uid, ct));

    private static readonly Dictionary<string, int> StatusByCode = new()
    {
        ["MEETING_NOT_ON_TEAM"] = StatusCodes.Status403Forbidden,
        ["MEETING_PROJECT_CLOSED"] = StatusCodes.Status409Conflict,
        ["MEETING_CONCLUSION_LOCKED"] = StatusCodes.Status409Conflict,
        ["MEETING_CHANGED"] = StatusCodes.Status409Conflict,
    };

    private async Task<IActionResult> Run<T>(Func<int, Task<T>> action)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var userId))
            return Unauthorized();
        try
        {
            var value = await action(userId);
            return value is null ? NotFound() : Ok(value);
        }
        catch (ProjectMeetingException ex)
        {
            return StatusCode(StatusByCode.GetValueOrDefault(ex.Code, StatusCodes.Status400BadRequest),
                new { code = ex.Code, message = ex.Message });
        }
        catch (CrmConcurrencyException ex) { return Conflict(new { code = "MEETING_CHANGED", message = ex.Message }); }
        catch (CrmConcurrencyTokenException ex) { return BadRequest(new { code = "MEETING_CHANGED", message = ex.Message }); }
    }
}
