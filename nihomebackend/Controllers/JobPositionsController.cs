using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

[ApiController]
[Route("api/job-positions")]
[Route("api/v1/job-positions")]
public class JobPositionsController(JobPositionService svc, IPermissionService permissions) : ControllerBase
{
    private const string ViewApplications = "recruitment.applications.view";
    private const string ViewPositions = "recruitment.positions.view";

    /// <summary>Public: list active positions. Recruitment staff: optionally include inactive.</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] bool includeInactive = false, [FromQuery] string lang = "vi")
    {
        if (SentRejectedToken) return Unauthorized();
        var canSeeApplications = await HasAsync(ViewApplications);
        if (includeInactive && !(canSeeApplications || await HasAsync(ViewPositions)))
            includeInactive = false;
        var items = await svc.GetAllAsync(includeInactive, lang);
        if (!canSeeApplications)
            foreach (var item in items) item.ApplicationCount = null;
        return Ok(items);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, [FromQuery] string lang = "vi")
    {
        if (SentRejectedToken) return Unauthorized();
        var item = await svc.GetByIdAsync(id, lang);
        if (item == null) return NotFound();
        var canSeeApplications = await HasAsync(ViewApplications);
        if (!item.IsActive && !(canSeeApplications || await HasAsync(ViewPositions))) return NotFound();
        if (!canSeeApplications) item.ApplicationCount = null;
        return Ok(item);
    }

    [HttpPost]
    [Authorize]
    [RequirePermission("recruitment.positions", "manage")]
    public async Task<IActionResult> Create([FromBody] UpsertJobPositionRequest req)
    {
        var created = await svc.CreateAsync(req);
        await HideCountUnlessAllowedAsync(created);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize]
    [RequirePermission("recruitment.positions", "manage")]
    public async Task<IActionResult> Update(int id, [FromBody] UpsertJobPositionRequest req)
    {
        var updated = await svc.UpdateAsync(id, req);
        if (updated == null) return NotFound();
        await HideCountUnlessAllowedAsync(updated);
        return Ok(updated);
    }

    [HttpDelete("{id:int}")]
    [Authorize]
    [RequirePermission("recruitment.positions", "manage")]
    public async Task<IActionResult> Delete(int id)
        => await svc.DeleteAsync(id) ? NoContent() : NotFound();

    // An expired session must not look like a visitor: the client renews its token only on 401.
    private bool SentRejectedToken =>
        User.Identity?.IsAuthenticated != true && Request.Headers.Authorization.Count > 0;

    private async Task HideCountUnlessAllowedAsync(JobPositionResponse position)
    {
        if (!await HasAsync(ViewApplications)) position.ApplicationCount = null;
    }

    private async Task<bool> HasAsync(string permissionCode)
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var userId)
            && await permissions.HasAsync(userId, permissionCode, HttpContext.RequestAborted);
    }
}
