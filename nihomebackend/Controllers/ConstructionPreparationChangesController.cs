using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

[ApiController, Authorize]
[Route("api/operational-projects/{projectId:int}/construction/preparation-changes")]
[Route("api/v1/operational-projects/{projectId:int}/construction/preparation-changes")]
public sealed class ConstructionPreparationChangesController(IConstructionPreparationChangeService service,
    IProjectAccessService access, IApprovalDelegationService delegations, TranslationService translations)
    : ControllerBase
{
    private const string Module = "construction.cm-preparation";
    private const string Source = PendingApprovalSources.CmPreparationChange;

    [HttpGet, RequirePermission(Module, "view")]
    public Task<IActionResult> List(int projectId, CancellationToken ct) =>
        Run(projectId, actor => service.ListAsync(projectId, actor, ct));

    [HttpGet("options"), RequirePermission(Module, "manage")]
    public Task<IActionResult> Options(int projectId, CancellationToken ct) =>
        Run(projectId, actor => service.OptionsAsync(projectId, actor, ct));

    [HttpPost("email-preview"), RequirePermission(Module, "manage")]
    public Task<IActionResult> Preview(int projectId, ConstructionPreparationChangeRequest request,
        CancellationToken ct) => Run(projectId, actor => service.SubmitAsync(projectId, request, actor, true, ct));

    [HttpPost, RequirePermission(Module, "manage"), Idempotency("cm.preparation.submit", requireKey: true)]
    public Task<IActionResult> Submit(int projectId, ConstructionPreparationChangeRequest request,
        CancellationToken ct) => Run(projectId, actor => service.SubmitAsync(projectId, request, actor, false, ct));

    [HttpPost("{id:int}/decision"), RequirePermission(Module, "view"), DelegableDecision(Source)]
    [Idempotency("cm.preparation.decide", requireKey: true)]
    public Task<IActionResult> Decide(int projectId, int id, CmScheduleDecisionRequest request,
        CancellationToken ct) => Run(projectId, caller => delegations.DecideAsync(caller, Source, id,
            ApprovalDelegationActions.Of(request.Approve),
            actor => service.DecideAsync(projectId, id, request, actor, caller, ct), ct));

    [HttpPost("{id:int}/withdraw"), RequirePermission(Module, "manage")]
    [Idempotency("cm.preparation.withdraw", requireKey: true)]
    public Task<IActionResult> Withdraw(int projectId, int id, ProcurementTransitionRequest request,
        CancellationToken ct) => Run(projectId, actor => service.WithdrawAsync(projectId, id,
            CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion), actor, ct));

    private async Task<IActionResult> Run(int projectId, Func<int, Task<object>> action)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(actor, projectId, HttpContext.RequestAborted))
            return NotFound();
        try { return Ok(await action(actor)); }
        catch (ContractValidationException ex) when (ApprovalEmailErrors.BodyOf(ex) is { } body)
        {
            return BadRequest(body);
        }
        catch (ConstructionOperationException ex)
        {
            return await Failure(ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException
            { Number: 2601 or 2627 } && ex.Entries.Any(e => e.Entity is Models.ConstructionPreparationChange &&
                e.State == EntityState.Added))
        {
            return await Failure(ConstructionPreparationChangeService.Error("EXISTS"));
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException || SqlErrors.IsDeadlock(ex))
        {
            return await Failure(ConstructionPreparationChangeService.Error("STALE"));
        }
    }

    private async Task<IActionResult> Failure(ConstructionOperationException ex)
    {
        var map = await translations.GetTranslationMapAsync("vi");
        var message = map.GetValueOrDefault("error." + ex.Code, ex.Message);
        var body = new { code = ex.Code, message, values = ex.Values };
        return ex.Code is "CM_PREPARATION_CHANGE_EXISTS" or "CM_PREPARATION_CHANGE_STALE"
            ? Conflict(body) : BadRequest(body);
    }
}
