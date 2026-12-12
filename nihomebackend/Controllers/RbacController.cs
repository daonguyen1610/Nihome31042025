using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Constants;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

[ApiController]
[Route("api/admin/rbac")]
[Route("api/v1/admin/rbac")]
[Authorize]
public class RbacController(
    IRoleService roles,
    IPermissionService permissions,
    IRbacMatrixExporter matrixExporter) : ControllerBase
{
    private const string PermView = "rbac.roles.view";
    private const string PermManage = "rbac.roles.manage";

    /// <summary>NICON N-05: the role × permission matrix as Excel, DEPT_HEAD shown per department.</summary>
    [HttpGet("permission-matrix/export")]
    public async Task<IActionResult> ExportPermissionMatrix(CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermView, ct)) return Forbid();
        var (content, fileName) = await matrixExporter.ExportAsync(ct);
        return File(content, RbacMatrixExporter.ContentType, fileName);
    }

    [HttpGet("permissions")]
    public async Task<ActionResult<List<PermissionResponse>>> ListPermissions(CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermView, ct)) return Forbid();
        return Ok(await roles.ListPermissionsAsync(ct));
    }

    [HttpGet("roles")]
    public async Task<ActionResult<List<RoleResponse>>> ListRoles(CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermView, ct)) return Forbid();
        return Ok(await roles.ListRolesAsync(ct));
    }

    [HttpGet("role-groups")]
    public async Task<ActionResult<List<RoleGroupResponse>>> ListRoleGroups(CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermView, ct)) return Forbid();
        return Ok(await roles.ListRoleGroupsAsync(ct));
    }

    [HttpPost("role-groups")]
    public async Task<ActionResult<RoleGroupResponse>> CreateRoleGroup(
        [FromBody] CreateRoleGroupRequest req, CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermManage, ct)) return Forbid();
        if ((req.Names.En != null || req.Names.Zh != null || req.Names.Ja != null) &&
            !await RequirePermissionAsync(EntityTypes.ManagePermission, ct)) return Forbid();
        var actorId = GetCurrentUserId();
        if (actorId <= 0) return Unauthorized();
        var result = await roles.CreateRoleGroupAsync(req, actorId, ct);
        return result.Status == RoleWriteStatus.Success
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : MapGroupWrite(result);
    }

    [HttpPut("role-groups/{id:int}")]
    public async Task<ActionResult<RoleGroupResponse>> UpdateRoleGroup(
        int id, [FromBody] UpdateRoleGroupRequest req, CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermManage, ct)) return Forbid();
        if ((req.Names.En != null || req.Names.Zh != null || req.Names.Ja != null) &&
            !await RequirePermissionAsync(EntityTypes.ManagePermission, ct)) return Forbid();
        var actorId = GetCurrentUserId();
        if (actorId <= 0) return Unauthorized();
        return MapGroupWrite(await roles.UpdateRoleGroupAsync(id, req, actorId, ct));
    }

    [HttpGet("role-groups/{id:int}/deletion-impact")]
    public async Task<ActionResult<DeletionImpactResponse>> GetRoleGroupDeletionImpact(int id, CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermManage, ct)) return Forbid();
        var impact = await roles.GetRoleGroupDeletionImpactAsync(id, ct);
        return impact is null ? NotFound() : Ok(impact);
    }

    [HttpDelete("role-groups/{id:int}")]
    public async Task<ActionResult<RoleGroupResponse>> DeleteRoleGroup(
        int id, [FromBody] ConfirmDeletionRequest req, CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermManage, ct)) return Forbid();
        var actorId = GetCurrentUserId();
        if (actorId <= 0) return Unauthorized();
        return MapGroupWrite(await roles.DeleteRoleGroupAsync(id, req, actorId, ct));
    }

    [HttpGet("roles/{id:int}")]
    public async Task<ActionResult<RoleResponse>> GetRole(int id, CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermView, ct)) return Forbid();
        var role = await roles.GetRoleAsync(id, ct);
        return role == null ? NotFound() : Ok(role);
    }

    [HttpGet("roles/{id:int}/permissions")]
    public async Task<ActionResult<RolePermissionsResponse>> GetRolePermissions(
        int id, [FromQuery] int? roleGroupId, CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermView, ct)) return Forbid();
        var rp = await roles.GetRolePermissionsAsync(id, ct, roleGroupId);
        return rp == null ? NotFound() : Ok(rp);
    }

    [HttpPost("roles")]
    public async Task<ActionResult<RoleResponse>> CreateRole([FromBody] CreateRoleRequest req, CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermManage, ct)) return Forbid();
        var actorId = GetCurrentUserId();
        if (actorId <= 0) return Unauthorized();

        var result = await roles.CreateRoleAsync(req, actorId, ct);
        if (result.Status == RoleWriteStatus.Success)
            return CreatedAtAction(nameof(GetRole), new { id = result.Value!.Id }, result.Value);
        return MapWrite(result);
    }

    [HttpPut("roles/{id:int}")]
    public async Task<ActionResult<RoleResponse>> UpdateRole(int id, [FromBody] UpdateRoleRequest req, CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermManage, ct)) return Forbid();
        var actorId = GetCurrentUserId();
        if (actorId <= 0) return Unauthorized();

        var result = await roles.UpdateRoleAsync(id, req, actorId, ct);
        return MapWrite(result);
    }

    [HttpPut("roles/{id:int}/permissions")]
    public async Task<ActionResult<RolePermissionsResponse>> UpdateRolePermissions(
        int id, [FromBody] UpdateRolePermissionsRequest req, [FromQuery] int? roleGroupId, CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermManage, ct)) return Forbid();
        var actorId = GetCurrentUserId();
        if (actorId <= 0) return Unauthorized();

        var result = await roles.UpdateRolePermissionsAsync(id, req, actorId, ct, roleGroupId);
        return MapWrite(result);
    }

    [HttpPut("roles/{id:int}/group")]
    public async Task<ActionResult<RoleResponse>> SetRoleGroup(
        int id, [FromBody] SetRoleGroupRequest req, CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermManage, ct)) return Forbid();
        var actorId = GetCurrentUserId();
        if (actorId <= 0) return Unauthorized();

        return MapWrite(await roles.SetRoleGroupAsync(id, req, actorId, ct));
    }

    [HttpPut("role-groups/{id:int}/baseline")]
    public async Task<ActionResult<RoleGroupResponse>> UpdateRoleGroupBaseline(
        int id, [FromBody] UpdateRolePermissionsRequest req, CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermManage, ct)) return Forbid();
        var actorId = GetCurrentUserId();
        if (actorId <= 0) return Unauthorized();

        return MapWrite(await roles.UpdateRoleGroupBaselineAsync(id, req, actorId, ct));
    }

    [HttpDelete("roles/{id:int}")]
    public async Task<ActionResult<RoleResponse>> DeleteRole(int id, CancellationToken ct)
    {
        if (!await RequirePermissionAsync(PermManage, ct)) return Forbid();
        var actorId = GetCurrentUserId();
        if (actorId <= 0) return Unauthorized();

        var result = await roles.DeleteRoleAsync(id, actorId, ct);
        return MapWrite(result);
    }

    private ActionResult<T> MapWrite<T>(RoleWriteResult<T> result) where T : class => result.Status switch
    {
        RoleWriteStatus.Success => Ok(result.Value!),
        RoleWriteStatus.NotFound => NotFound(),
        RoleWriteStatus.ForbiddenSystemRole => StatusCode(StatusCodes.Status403Forbidden, new
        {
            error = "system_role_immutable",
            message = "System roles cannot be modified through the API.",
        }),
        RoleWriteStatus.ForbiddenEscalation => StatusCode(StatusCodes.Status403Forbidden, new
        {
            error = "privilege_escalation_blocked",
            message = "You cannot grant permissions you do not hold.",
            offending = result.OffendingCodes,
        }),
        RoleWriteStatus.InvalidPermissionCodes => BadRequest(new
        {
            error = "unknown_permission_codes",
            offending = result.OffendingCodes,
        }),
        RoleWriteStatus.InvalidRequest => BadRequest(new
        {
            error = "invalid_request",
            code = result.ErrorCode,
            message = result.Error,
        }),
        RoleWriteStatus.Conflict => Conflict(new
        {
            error = "role_code_conflict",
            message = result.Error,
        }),
        RoleWriteStatus.InUse => Conflict(new
        {
            error = "role_in_use",
            message = "Role is still assigned to users; reassign them before deleting.",
            userCount = result.UserCount,
        }),
        _ => StatusCode(StatusCodes.Status500InternalServerError),
    };

    private ActionResult<RoleGroupResponse> MapGroupWrite(RoleWriteResult<RoleGroupResponse> result) =>
        result.Status switch
        {
            RoleWriteStatus.Success => Ok(result.Value!),
            RoleWriteStatus.NotFound => NotFound(),
            RoleWriteStatus.InvalidRequest => BadRequest(new { error = "invalid_request", message = result.Error }),
            RoleWriteStatus.Conflict => Conflict(new { error = "role_group_conflict", message = result.Error }),
            _ => StatusCode(StatusCodes.Status500InternalServerError),
        };

    private async Task<bool> RequirePermissionAsync(string code, CancellationToken ct)
    {
        var uid = GetCurrentUserId();
        if (uid <= 0) return false;
        return await permissions.HasAsync(uid, code, ct);
    }

    private int GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("uid");
        return int.TryParse(raw, out var id) ? id : 0;
    }
}
