using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

[ApiController]
[Route("api/users")]
[Route("api/v1/users")]
[Authorize]
[RequirePermission("users", "view")]
public class UsersController(UserService svc) : ControllerBase
{
    private const string CreateScope = "users.admin.create";
    private const string UpdateScope = "users.admin.update";

    [HttpGet]
    public async Task<ActionResult<UserListResponse>> GetAll(
        [FromQuery] int skip = 0,
        [FromQuery] int take = 20,
        [FromQuery] string? search = null,
        [FromQuery] string? role = null,
        [FromQuery] int? departmentId = null)
    {
        if (departmentId < 0)
            return BadRequest(new
            {
                code = "PEOPLE_DEPARTMENT_FILTER_INVALID",
                field = "departmentId",
                message = "Phòng ban/nhóm không hợp lệ. Chọn một nhóm trong danh sách hoặc xóa bộ lọc.",
            });
        return Ok(await svc.GetListAsync(skip, take, search, role, departmentId));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<UserDetailResponse>> GetById(int id)
    {
        var user = await svc.GetByIdAsync(id);
        return user == null ? NotFound() : Ok(user);
    }

    [HttpPost]
    [RequirePermission("users", "manage")]
    [Idempotency(CreateScope)]
    public async Task<ActionResult<UserDetailResponse>> Create(
        [FromBody] CreateUserRequest req)
    {
        var created = await svc.CreateAsync(req);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [RequirePermission("users", "manage")]
    [Idempotency(UpdateScope)]
    public async Task<ActionResult<UserDetailResponse>> Update(
        int id,
        [FromBody] UpdateUserRequest req)
    {
        var updated = await svc.UpdateAsync(id, req, GetCurrentUserId());
        if (updated == null) return NotFound();
        return Ok(updated);
    }

    [HttpPut("{id:int}/two-factor")]
    [RequirePermission("users", "manage")]
    public async Task<IActionResult> UpdateTwoFactor(int id, [FromBody] UpdateTwoFactorRequest request,
        [FromServices] TwoFactorService twoFactor, CancellationToken ct)
        => await twoFactor.SetRequiredAsync(id, GetCurrentUserId(), request.Required, ct) ? NoContent() : NotFound();

    [HttpPost("{id:int}/two-factor/reset")]
    [RequirePermission("users", "manage")]
    public async Task<IActionResult> ResetTwoFactor(int id, [FromServices] TwoFactorService twoFactor, CancellationToken ct)
        => await twoFactor.ResetAsync(id, GetCurrentUserId(), ct) ? NoContent() : NotFound();

    [HttpPatch("{id:int}/toggle-active")]
    [RequirePermission("users", "manage")]
    public async Task<ActionResult<UserDetailResponse>> ToggleActive(int id)
    {
        var updated = await svc.ToggleActiveAsync(id, GetCurrentUserId());
        return updated == null ? NotFound() : Ok(updated);
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("users", "manage")]
    public async Task<IActionResult> Delete(int id)
        => await svc.DeleteAsync(id, GetCurrentUserId()) ? NoContent() : NotFound();

    [HttpGet("{id:int}/deletion-impact")]
    [RequirePermission("users", "manage")]
    public async Task<ActionResult<DeletionImpactResponse>> GetDeletionImpact(int id, CancellationToken ct)
    {
        var impact = await svc.GetHardDeleteImpactAsync(id, GetCurrentUserId(), ct);
        return impact is null ? NotFound() : Ok(impact);
    }

    [HttpDelete("{id:int}/hard")]
    [RequirePermission("users", "manage")]
    public async Task<IActionResult> HardDelete(int id, [FromBody] ConfirmDeletionRequest request, CancellationToken ct)
        => await svc.HardDeleteAsync(id, GetCurrentUserId(), request, ct) ? NoContent() : NotFound();

    [HttpGet("roles")]
    public async Task<ActionResult<RoleCatalogResponse>> GetRoles()
        => Ok(await svc.GetRoleCatalogAsync());

    private int GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("uid");
        return int.TryParse(raw, out var id) ? id : 0;
    }
}
