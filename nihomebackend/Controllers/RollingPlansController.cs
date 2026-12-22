using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>The two-week look-ahead plans of an operational project's site team (spec 005, User Story 10).</summary>
[ApiController, Authorize]
[Route("api/operational-projects/{projectId:int}/construction/rolling-plans")]
[Route("api/v1/operational-projects/{projectId:int}/construction/rolling-plans")]
public sealed class RollingPlansController(IRollingPlanService service, IProjectAccessService access) : ControllerBase
{
    private const string Module = "construction.rolling-plans";
    private static readonly HashSet<string> ConflictCodes = [RollingPlanCodes.Exists, RollingPlanCodes.Closed, RollingPlanCodes.CauseNotAllowed];

    [HttpGet, RequirePermission(Module, "view")]
    public Task<IActionResult> List(int projectId, CancellationToken ct, [FromQuery] int? page = null, [FromQuery] int? recordId = null) =>
        Run(projectId, async _ =>
        {
            var pagination = page.HasValue || recordId.HasValue
                ? new ConstructionProjectPage { Number = page ?? 1, Id = recordId } : null;
            var items = await service.ListAsync(projectId, ct, pagination);
            if (pagination is not null)
                Response.Headers["X-Total-Count"] = pagination.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return items;
        });

    [HttpGet("prefill"), RequirePermission(Module, "manage")]
    public Task<IActionResult> Prefill(int projectId, [FromQuery] DateOnly? weekStart, CancellationToken ct) =>
        Run(projectId, _ => service.PrefillAsync(projectId, weekStart, ct));

    [HttpGet("{id:int}"), RequirePermission(Module, "view")]
    public Task<IActionResult> Get(int projectId, int id, CancellationToken ct) => Run(projectId, _ => service.GetAsync(projectId, id, ct));

    [HttpPost, RequirePermission(Module, "manage"), Idempotency("construction.rolling-plans.create", requireKey: true)]
    public Task<IActionResult> Create(int projectId, RollingPlanCreateRequest request, CancellationToken ct) =>
        Run(projectId, uid => service.CreateAsync(projectId, request, uid, ct), created: true);

    [HttpPut("{id:int}"), RequirePermission(Module, "manage"), Idempotency("construction.rolling-plans.update", requireKey: true)]
    public Task<IActionResult> Update(int projectId, int id, RollingPlanUpdateRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.UpdateAsync(projectId, id, request, uid, ct));
    }

    [HttpPatch("{id:int}/lines/{lineId:int}/late-cause"), RequirePermission(Module, "manage"), Idempotency("construction.rolling-plans.late-cause", requireKey: true)]
    public Task<IActionResult> SetLateCause(int projectId, int id, int lineId, RollingPlanLateCauseRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.SetLateCauseAsync(projectId, id, lineId, request, uid, ct));
    }

    private async Task<IActionResult> Run<T>(int projectId, Func<int, Task<T>> action, bool created = false)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var userId)) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, HttpContext.RequestAborted)) return NotFound();
        try
        {
            var value = await action(userId);
            if (value is null) return NotFound();
            return created ? StatusCode(StatusCodes.Status201Created, value) : Ok(value);
        }
        catch (RollingPlanException ex)
        {
            var body = new { code = ex.Code, field = ex.Field, message = ex.Message, @params = ex.Parameters };
            return ConflictCodes.Contains(ex.Code) ? Conflict(body) : BadRequest(body);
        }
        catch (ConstructionProjectKeyException ex)
        {
            return BadRequest(new { code = ex.Code, field = ex.Field, message = ex.Message });
        }
        catch (CmScheduleException ex)
        {
            return BadRequest(new { code = "CM_SCHEDULE_" + ex.Code, message = "Chưa cấu hình ngưỡng chậm của tiến độ CM. Nhờ quản trị viên đặt ngưỡng rồi thử lại." });
        }
    }
}
