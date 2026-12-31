using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

[ApiController]
[Route("api/operational-projects/{projectId:int}/procurement/cost-plan")]
[Route("api/v1/operational-projects/{projectId:int}/procurement/cost-plan")]
[Authorize]
public sealed class CostPlanController(
    ICostPlanService service,
    IProjectAccessService access,
    IAuditLogger audit) : ControllerBase
{
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private static readonly string[] Languages = ["vi", "en", "zh", "ja"];

    [HttpGet]
    [RequirePermission("proc.boq", "view")]
    public async Task<ActionResult<CostPlanReport>> Get(int projectId, CancellationToken ct)
    {
        if (GetUserId() is not { } userId) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, ct)) return NotFound();
        return await service.GetAsync(projectId, userId, ct) is { } plan ? Ok(plan) : NotFound();
    }

    [HttpGet("export")]
    [RequirePermission("proc.boq", "view")]
    public async Task<IActionResult> Export(int projectId, [FromQuery] string language = "vi",
        CancellationToken ct = default)
    {
        if (GetUserId() is not { } userId) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, ct)) return NotFound();
        if (!Languages.Contains(language)) language = Languages[0];
        if (await service.ExportAsync(projectId, userId, language, ct) is not { } file) return NotFound();
        audit.Log("proc.boq.export", EntityTypes.ProjectBoqRevision, projectId.ToString(),
            $"Exported the cost plan of project #{projectId}.");
        return File(file.Content, XlsxType, file.FileName);
    }

    private int? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var id) ? id : null;
    }
}
