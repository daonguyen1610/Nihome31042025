using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>The work overview of the home page (009-reports-kpi FR-025 to FR-030).</summary>
[ApiController]
[Route("api/work-overview")]
[Route("api/v1/work-overview")]
[Authorize]
[RequirePermission("operations.projects", "view")]
public sealed class WorkOverviewController(IWorkOverviewService overview) : ControllerBase
{
    [HttpGet("projects")]
    public Task<ActionResult<WorkOverviewResponse>> Projects(WorkOverviewScope scope, string? department, CancellationToken ct)
        => Result(overview.ProjectsAsync(scope, department, UserId(), ct));

    [HttpGet("progress")]
    public Task<ActionResult<WorkOverviewResponse>> Progress(WorkOverviewScope scope, string? department, CancellationToken ct)
        => Result(overview.ProgressAsync(scope, department, UserId(), ct));

    [HttpGet("quantity")]
    public async Task<ActionResult<WorkOverviewResponse>> Quantity(WorkOverviewScope scope, CancellationToken ct)
        => scope == WorkOverviewScope.Department
            ? NoDepartmentSource()
            : await Result(overview.QuantityAsync(scope, UserId(), ct));

    [HttpGet("cost")]
    public async Task<ActionResult<WorkOverviewResponse>> Cost(WorkOverviewScope scope, CancellationToken ct)
        => scope == WorkOverviewScope.Department
            ? NoDepartmentSource()
            : await Result(overview.CostAsync(scope, UserId(), ct));

    [HttpGet("departments")]
    public async Task<ActionResult<IReadOnlyList<OverviewDepartment>>> Departments(CancellationToken ct)
        => Ok(await overview.DepartmentsAsync(UserId(), ct));

    private async Task<ActionResult<WorkOverviewResponse>> Result(Task<WorkOverviewResponse?> load)
        => await load is { } response ? Ok(response) : Forbid();

    private BadRequestObjectResult NoDepartmentSource() => BadRequest(new
    {
        code = "WORK_OVERVIEW_NO_DEPARTMENT_SOURCE",
        message = "Khối lượng và chi phí được ghi theo dự án, chưa ghi theo phòng ban.",
    });

    // [Authorize] plus RequirePermission guarantee an authenticated numeric user id.
    private int UserId() => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);
}
