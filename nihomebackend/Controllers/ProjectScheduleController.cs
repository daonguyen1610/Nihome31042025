using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

[ApiController]
[Authorize]
[Route("api/operational-projects/{projectId:int}/master-schedule")]
[Route("api/v1/operational-projects/{projectId:int}/master-schedule")]
public sealed class ProjectScheduleController(IProjectScheduleService service,
    IProjectScheduleProgressService progress, TranslationService translations, IRequestLanguage requestLanguage,
    IApprovalDelegationService delegations) : ControllerBase
{
    private static readonly string[] SupportedLanguages = ["vi", "en", "zh", "ja"];

    [HttpGet("revisions/{revisionId:int}/email-preview")]
    public async Task<IActionResult> PreviewEmail(int projectId, int revisionId,
        [FromQuery] string action, [FromQuery] int? recipientUserId, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        try { return Ok(await service.PreviewEmailAsync(projectId, revisionId, action, recipientUserId, userId.Value, ct)); }
        catch (ProjectScheduleOperationException exception) { return StatusCode(exception.StatusCode, new { message = exception.Message }); }
        catch (ContractValidationException exception) when (ApprovalEmailErrors.BodyOf(exception) is { } body) { return BadRequest(body); }
    }

    [HttpGet]
    public async Task<ActionResult<ProjectScheduleResponse>> Get(int projectId, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        try
        {
            var result = await service.GetAsync(projectId, userId.Value, ct);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ProjectScheduleOperationException exception) { return StatusCode(exception.StatusCode, new { message = exception.Message }); }
    }

    /// <summary>Plan against actual for the published schedule; 404 when the caller cannot read it or none is published.</summary>
    [HttpGet("progress")]
    [RequirePermission("operations.projects", "view")]
    public async Task<ActionResult<ProjectScheduleProgressResponse>> GetProgress(int projectId, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        var result = await progress.GetAsync(projectId, userId.Value, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("progress/{version:int}/items/{nodeId:guid}/work")]
    [RequirePermission("operations.projects", "view")]
    public async Task<ActionResult<IReadOnlyList<ProjectScheduleLinkedWorkResponse>>> GetProgressWork(
        int projectId, int version, Guid nodeId, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        var result = await progress.GetLinkedWorkAsync(projectId, version, nodeId, userId.Value, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("revisions")]
    [RequirePermission("operations.projects", "manage")]
    [Idempotency("operations.projects.master-schedule.create", requireKey: true)]
    [ReplayGuard(typeof(ProjectScheduleReplayGuard))]
    public async Task<ActionResult<ProjectScheduleResponse>> CreateRevision(
        int projectId, [FromBody] SaveProjectScheduleRevisionRequest request, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        try { return Ok(await service.CreateRevisionAsync(projectId, request, userId.Value, ct)); }
        catch (ProjectScheduleOperationException exception) { return StatusCode(exception.StatusCode, new { message = exception.Message }); }
    }

    /// <summary>Maximum MS Project XML size read in one import.</summary>
    public const long ImportMaxBytes = 10 * 1024 * 1024;

    [HttpPost("import")]
    [RequirePermission("operations.projects", "manage")]
    [ReplayGuard(typeof(ProjectScheduleReplayGuard))]
    [RequestSizeLimit(ImportMaxBytes + 64 * 1024)]
    public async Task<ActionResult<ProjectScheduleImportResponse>> Import(
        int projectId, [FromForm] IFormFile file, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        if (file is null || file.Length == 0)
            return BadRequest(new { message = "Chọn tệp tiến độ MS Project dạng .xml hoặc mẫu Excel tiến độ (.xlsx)." });
        if (file.Length > ImportMaxBytes)
            return BadRequest(new { message = "Tệp tiến độ tối đa 10 MB." });
        try
        {
            await using var stream = file.OpenReadStream();
            // Excel import messages follow the user's language (the template is translated too).
            var lang = SupportedLanguages.Contains(requestLanguage.Lang) ? requestLanguage.Lang : "vi";
            var text = await translations.GetTranslationMapAsync(lang);
            return Ok(await service.PreviewImportAsync(projectId, stream, file.FileName, text, userId.Value, ct));
        }
        catch (ProjectScheduleOperationException exception) { return StatusCode(exception.StatusCode, new { message = exception.Message }); }
    }

    /// <summary>The Excel template for the master schedule (NICON answer 11), headers in the chosen language.</summary>
    [HttpGet("import-template")]
    [RequirePermission("operations.projects", "manage")]
    public async Task<IActionResult> ImportTemplate(int projectId, [FromQuery] string? language, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        var lang = (language ?? requestLanguage.Lang).Trim().ToLowerInvariant();
        if (!SupportedLanguages.Contains(lang))
            return BadRequest(new { message = "Ngôn ngữ không hợp lệ. Chỉ chấp nhận vi, en, zh hoặc ja." });
        try
        {
            var text = await translations.GetTranslationMapAsync(lang);
            var file = await service.CreateImportTemplateAsync(projectId, text, userId.Value, ct);
            return File(file, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"nicon-master-schedule-template-{lang}.xlsx");
        }
        catch (ProjectScheduleOperationException exception) { return StatusCode(exception.StatusCode, new { message = exception.Message }); }
    }

    [HttpPut("revisions/{revisionId:int}")]
    [RequirePermission("operations.projects", "manage")]
    [Idempotency("operations.projects.master-schedule.update", requireKey: true)]
    [ReplayGuard(typeof(ProjectScheduleReplayGuard))]
    public async Task<ActionResult<ProjectScheduleResponse>> UpdateRevision(
        int projectId, int revisionId, [FromBody] SaveProjectScheduleRevisionRequest request, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        try
        {
            var result = await service.UpdateRevisionAsync(projectId, revisionId, request, userId.Value, ct);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ProjectScheduleOperationException exception) { return StatusCode(exception.StatusCode, new { message = exception.Message }); }
    }

    [HttpPost("revisions/{revisionId:int}/submit")]
    [RequirePermission("operations.projects", "manage")]
    [Idempotency("operations.projects.master-schedule.submit", requireKey: true)]
    [ReplayGuard(typeof(ProjectScheduleReplayGuard))]
    public async Task<ActionResult<ProjectScheduleResponse>> Submit(
        int projectId, int revisionId, [FromBody] SubmitProjectScheduleRevisionRequest request, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        try
        {
            var result = await service.SubmitAsync(projectId, revisionId, request, userId.Value, ct);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ProjectScheduleOperationException exception) { return StatusCode(exception.StatusCode, new { message = exception.Message }); }
        catch (ContractValidationException exception) when (ApprovalEmailErrors.BodyOf(exception) is { } body) { return BadRequest(body); }
    }

    [HttpPost("revisions/{revisionId:int}/review")]
    [Idempotency("operations.projects.master-schedule.review", requireKey: true)]
    [DelegableDecision(PendingApprovalSources.ProjectSchedule)]
    [ReplayGuard(typeof(ProjectScheduleReplayGuard), Operation = "Review")]
    public async Task<ActionResult<ProjectScheduleResponse>> Review(
        int projectId, int revisionId, [FromBody] ReviewProjectScheduleRevisionRequest request, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        try
        {
            var result = await delegations.DecideAsync(userId.Value, PendingApprovalSources.ProjectSchedule, revisionId, ApprovalDelegationActions.Of(request.Decision),
                actor => service.ReviewAsync(projectId, revisionId, request, actor, ct, userId.Value), ct);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ProjectScheduleOperationException exception) { return StatusCode(exception.StatusCode, new { message = exception.Message }); }
    }

    private int? UserId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
