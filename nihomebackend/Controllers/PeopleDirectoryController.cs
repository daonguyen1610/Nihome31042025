using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>
/// Read-only staff directory behind every people picker (project manager, surveyors,
/// tender preparer, design team, permits, site work). It is a right of its own so the
/// people who assign work do not need the user-administration right <c>users.view</c>.
/// </summary>
[ApiController]
[Route("api/users/directory")]
[Route("api/v1/users/directory")]
[Authorize]
[RequirePermission("people.directory", "view")]
public class PeopleDirectoryController(UserService users) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<UserDirectoryResponse>> Get(
        [FromQuery] string? role,
        CancellationToken ct,
        [FromQuery] int skip = 0,
        [FromQuery] int take = 100) =>
        Ok(await users.GetDirectoryAsync(skip, take, role, ct));
}
