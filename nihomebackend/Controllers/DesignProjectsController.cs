using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Controllers;

/// <summary>
/// M2 Design Project (Dự án thiết kế) endpoints — NIH-113 overview slice.
/// Per-stage documents (Concept / Basic / Shop Drawing / Revision / IFC)
/// are exposed by their own controllers in NIH-114..118.
/// </summary>
[ApiController]
[Route("api/design-projects")]
[Route("api/v1/design-projects")]
[Authorize]
public class DesignProjectsController(
    IDesignProjectService svc,
    IProjectAccessService projectAccess,
    IPermissionService permissions,
    IAuditLogger audit) : ControllerBase
{
    [HttpGet]
    [RequirePermission("design.projects", "view")]
    public async Task<ActionResult<DesignProjectListResponse>> List([FromQuery] DesignProjectListParams parameters, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var result = await svc.ListAsync(parameters, userId.Value, ct);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [RequirePermission("design.projects", "view")]
    public async Task<ActionResult<DesignProjectResponse>> Get(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await projectAccess.CanViewDesignProjectAsync(userId.Value, id, ct)) return NotFound();
        var found = await svc.GetAsync(id, ct);
        if (found is null) return NotFound();
        var permissions = await projectAccess.GetDesignProjectPermissionsAsync(userId.Value, id, ct);
        found.EffectivePermissions = new DesignProjectMemberPermissionsResponse
        {
            CanView = permissions.CanView,
            CanCreate = permissions.CanCreate,
            CanUpdate = permissions.CanUpdate,
            CanDelete = permissions.CanDelete,
        };
        found.CanSubmitReviews = await projectAccess.HasDesignTeamPermissionAsync(userId.Value, id, DesignProjectAction.Create, ct);
        found.SeesWholeDossier = await projectAccess.GetAccessibleDesignDisciplinesAsync(userId.Value, id, ct) is null;
        return Ok(found);
    }

    [HttpPost]
    [RequirePermission("design.projects", "manage")]
    [Idempotency("design.projects.create", typeof(DesignWriteIdempotencyGuard), requireKey: true, atomic: true, isolationLevel: System.Data.IsolationLevel.ReadCommitted)]
    public async Task<ActionResult<DesignProjectResponse>> Create([FromBody] CreateDesignProjectRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var operationalProjectId = await projectAccess.ResolveDesignCreateOperationalProjectIdAsync(
            request.OperationalProjectId, request.ContractId, ct);
        // A design flow may start before any contract (design first, contract
        // later), but it always belongs to an operational project.
        if (!operationalProjectId.HasValue)
        {
            return BadRequest(new
            {
                message = "Vui lòng chọn Dự án cho dự án thiết kế (ví dụ PJ-2026-0001), hoặc chọn Hợp đồng đã gắn dự án.",
            });
        }
        if (!await projectAccess.CanViewOperationalProjectAsync(userId.Value, operationalProjectId.Value, ct))
        {
            return NotFound();
        }
        if (!await permissions.HasAsync(userId.Value, "crm.opportunities.manage", ct))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "Dự án thiết kế phải được Kinh doanh khởi tạo từ Cơ hội. Phòng Thiết kế chỉ tiếp nhận sau khi được phân công.",
            });
        }
        if (!await projectAccess.CanManageTeamAsync(userId.Value, operationalProjectId.Value, ct))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "Dự án thiết kế phải được Kinh doanh khởi tạo từ Cơ hội. Phòng Thiết kế chỉ tiếp nhận sau khi được phân công.",
            });
        }
        try
        {
            var response = await svc.CreateAsync(request, userId.Value, ct);
            IdempotencyAttribute.AfterCommit(HttpContext, () => audit.Log(new AuditEvent
            {
                Action = "design-project.create",
                ResourceType = EntityTypes.DesignProject,
                ResourceId = response.Id.ToString(),
                Message = $"Design project #{response.Id} ({response.ProjectCode}) created.",
                NewValue = response,
            }));
            return CreatedAtAction(nameof(Get), new { id = response.Id }, response);
        }
        catch (DesignProjectOperationException ex)
        {
            audit.Log(new AuditEvent
            {
                Action = "design-project.create",
                ResourceType = EntityTypes.DesignProject,
                Message = ex.Message,
                Status = AuditStatus.Failure,
                FailureReason = ex.Message,
            });
            return StatusCode(ex.Status, new { code = ex.Code, message = ex.Message, field = ex.Field, details = (object?)null });
        }
    }

    [HttpGet("{id:int}/deletion-impact")]
    [RequirePermission("design.projects", "manage")]
    public async Task<ActionResult<DeletionImpactResponse>> GetDeletionImpact(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await projectAccess.CanHardDeleteDesignProjectAsync(userId.Value, id, ct)) return NotFound();
        var impact = await svc.GetDeletionImpactAsync(id, ct);
        return impact is null ? NotFound() : Ok(impact);
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("design.projects", "manage")]
    public async Task<IActionResult> Delete(int id, [FromBody] ConfirmDeletionRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await projectAccess.CanHardDeleteDesignProjectAsync(userId.Value, id, ct)) return NotFound();
        try
        {
            var result = await svc.DeleteAsync(id, request, userId.Value, ct);
            if (result is null) return NotFound();
            return result.IsComplete ? NoContent() : AcceptedOperation(result);
        }
        catch (DesignProjectOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (DeletionPlanChangedException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (HardDeleteOperationConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpPut("{id:int}")]
    [RequirePermission("design.projects", "view")]
    public async Task<ActionResult<DesignProjectResponse>> Update(int id, [FromBody] UpdateDesignProjectRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await projectAccess.HasDesignProjectPermissionAsync(userId.Value, id, DesignProjectAction.Update, ct)) return NotFound();
        // Attaching a dossier adds its team to the Project, so the user must already see that Project.
        if (request.OperationalProjectId is { } projectId &&
            !await projectAccess.CanViewOperationalProjectAsync(userId.Value, projectId, ct)) return NotFound();
        try
        {
            var response = await svc.UpdateAsync(id, request, userId.Value, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "design-project.update",
                ResourceType = EntityTypes.DesignProject,
                ResourceId = id.ToString(),
                Message = $"Design project #{id} updated.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (DesignProjectOperationException ex)
        {
            audit.Log(new AuditEvent
            {
                Action = "design-project.update",
                ResourceType = EntityTypes.DesignProject,
                ResourceId = id.ToString(),
                Message = ex.Message,
                Status = AuditStatus.Failure,
                FailureReason = ex.Message,
            });
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/close")]
    [RequirePermission("design.projects", "close")]
    public async Task<ActionResult<DesignProjectResponse>> Close(
        int id, [FromBody] CloseDesignProjectRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await projectAccess.CanViewDesignProjectAsync(userId.Value, id, ct)) return NotFound();
        try
        {
            var response = await svc.CloseAsync(id, request.Reason, userId.Value, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "design-project.close",
                ResourceType = EntityTypes.DesignProject,
                ResourceId = id.ToString(),
                Message = $"Design project #{id} closed.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (DesignProjectOperationException ex)
        {
            audit.Log(new AuditEvent
            {
                Action = "design-project.close",
                ResourceType = EntityTypes.DesignProject,
                ResourceId = id.ToString(),
                Message = ex.Message,
                Status = AuditStatus.Failure,
                FailureReason = ex.Message,
            });
            return BadRequest(new { message = ex.Message });
        }
    }

    private int? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var id) ? id : null;
    }

    private IActionResult AcceptedOperation(HardDeleteOperationResult result)
    {
        Response.Headers.Location = Url.Action(
            nameof(HardDeleteOperationsController.GetStatus),
            "HardDeleteOperations",
            new { operationId = result.OperationId })!;
        return StatusCode(StatusCodes.Status202Accepted, result);
    }
}
