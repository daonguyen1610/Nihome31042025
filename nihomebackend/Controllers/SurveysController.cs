using NihomeBackend.Models;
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
/// CRM survey endpoints, including private field media, checklist results,
/// durable Drive sync controls, and report export.
/// </summary>
[ApiController]
[Route("api/surveys")]
[Route("api/v1/surveys")]
[Authorize]
public class SurveysController(
    ISurveyService svc,
    IBusinessRootHardDeleteService hardDelete,
    ISurveyConditionService conditionSvc,
    ISurveyMediaService mediaSvc,
    IPermissionService permissions,
    IAuditLogger audit) : ControllerBase
{
    [HttpGet]
    [RequirePermission("crm.surveys", "view")]
    public async Task<ActionResult<SurveyListResponse>> List([FromQuery] SurveyListParams parameters, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var result = await svc.ListAsync(parameters, userId.Value, await CanViewAllAsync(userId.Value, ct), ct);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [RequirePermission("crm.surveys", "view")]
    public async Task<ActionResult<SurveyResponse>> Get(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var found = await svc.GetAsync(id, userId.Value, await CanViewAllAsync(userId.Value, ct), ct);
        return found is null ? NotFound() : Ok(found);
    }

    [HttpPost]
    [RequirePermission("crm.surveys", "manage")]
    public async Task<ActionResult<SurveyResponse>> Create([FromBody] CreateSurveyRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var response = await svc.CreateAsync(
                request, userId.Value, await CanManageAllAsync(userId.Value, ct), ct);
            audit.Log(new AuditEvent
            {
                Action = "survey.create",
                ResourceType = EntityTypes.Survey,
                ResourceId = response.Id.ToString(),
                Message = $"Survey #{response.Id} ({response.Code}) created.",
                NewValue = response,
            });
            return CreatedAtAction(nameof(Get), new { id = response.Id }, response);
        }
        catch (SurveyOperationException ex)
        {
            audit.Log(new AuditEvent
            {
                Action = "survey.create",
                ResourceType = EntityTypes.Survey,
                Message = ex.Message,
                Status = AuditStatus.Failure,
                FailureReason = ex.Message,
            });
            return SurveyBadRequest(ex);
        }
    }

    /// <summary>Records that the survey took place.</summary>
    [HttpPost("{id:int}/complete")]
    [RequirePermission("crm.surveys", "manage")]
    public Task<ActionResult<SurveyResponse>> Complete(int id, CancellationToken ct) =>
        SetCompletedAsync(id, completed: true, ct);

    /// <summary>Puts a survey recorded by mistake back to not yet surveyed.</summary>
    [HttpPost("{id:int}/reopen")]
    [RequirePermission("crm.surveys", "manage")]
    public Task<ActionResult<SurveyResponse>> Reopen(int id, CancellationToken ct) =>
        SetCompletedAsync(id, completed: false, ct);

    private async Task<ActionResult<SurveyResponse>> SetCompletedAsync(int id, bool completed, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var action = completed ? "survey.complete" : "survey.reopen";
        try
        {
            var response = await svc.SetCompletedAsync(
                id, completed, userId.Value, await CanManageAllAsync(userId.Value, ct), ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = action,
                ResourceType = EntityTypes.Survey,
                ResourceId = id.ToString(),
                Message = completed ? $"Survey #{id} marked as surveyed." : $"Survey #{id} reopened.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (SurveyOperationException ex)
        {
            audit.Log(new AuditEvent
            {
                Action = action,
                ResourceType = EntityTypes.Survey,
                ResourceId = id.ToString(),
                Message = ex.Message,
                Status = AuditStatus.Failure,
                FailureReason = ex.Message,
            });
            return SurveyBadRequest(ex);
        }
    }

    [HttpPut("{id:int}")]
    [RequirePermission("crm.surveys", "manage")]
    public async Task<ActionResult<SurveyResponse>> Update(int id, [FromBody] UpdateSurveyRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var response = await svc.UpdateAsync(
                id, request, userId.Value, await CanManageAllAsync(userId.Value, ct), ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "survey.update",
                ResourceType = EntityTypes.Survey,
                ResourceId = id.ToString(),
                Message = $"Survey #{id} updated.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (SurveyOperationException ex)
        {
            audit.Log(new AuditEvent
            {
                Action = "survey.update",
                ResourceType = EntityTypes.Survey,
                ResourceId = id.ToString(),
                Message = ex.Message,
                Status = AuditStatus.Failure,
                FailureReason = ex.Message,
            });
            return SurveyBadRequest(ex);
        }
    }

    [HttpPost("{id:int}/archive"), RequirePermission("crm.surveys", "archive"), RequirePermission("crm.surveys", "view")]
    public async Task<IActionResult> Archive(
        int id, ArchiveRecordRequest request, [FromServices] ISalesRecordArchiveService archive, CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        return await archive.ArchiveAsync<Survey>(id, userId, request.Reason, ct) ? NoContent() : NotFound();
    }

    [HttpPost("{id:int}/restore"), RequirePermission("crm.surveys", "restore"), RequirePermission("crm.surveys", "view")]
    public async Task<IActionResult> Restore(
        int id, [FromServices] ISalesRecordArchiveService archive, CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        return await archive.RestoreAsync<Survey>(id, userId, ct) ? NoContent() : NotFound();
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("crm.surveys", "purge")]
    [RequirePermission("crm.surveys", "view")]
    public async Task<IActionResult> Delete(
        int id,
        [FromBody] ConfirmDeletionRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var result = await hardDelete.DeleteSurveyAsync(
                id, request, userId.Value, await CanManageAllAsync(userId.Value, ct), ct);
            if (result is null) return NotFound();
            return result.IsComplete ? NoContent() : AcceptedOperation(result);
        }
        catch (BusinessRootDeleteException ex)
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

    [HttpGet("{id:int}/deletion-impact")]
    [RequirePermission("crm.surveys", "purge")]
    [RequirePermission("crm.surveys", "view")]
    public async Task<ActionResult<DeletionImpactResponse>> GetDeletionImpact(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var impact = await hardDelete.GetSurveyImpactAsync(
            id, userId.Value, await CanManageAllAsync(userId.Value, ct), ct);
        return impact is null ? NotFound() : Ok(impact);
    }

    [HttpGet("{id:int}/timeline")]
    [RequirePermission("crm.surveys", "view")]
    public async Task<ActionResult<List<SurveyTimelineEvent>>> Timeline(
        int id, [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var events = await svc.GetTimelineAsync(
            id, limit, userId.Value, await CanViewAllAsync(userId.Value, ct), ct);
        return events is null ? NotFound() : Ok(events);
    }

    [HttpGet("conditions/template.csv")]
    [RequirePermission("crm.surveys", "view")]
    public IActionResult DownloadConditionsTemplate() => File(
        SurveyConditionService.CreateTemplate(),
        "text/csv; charset=utf-8",
        "survey-site-conditions-template.csv");

    [HttpGet("conditions/options")]
    [RequirePermission("crm.surveys", "view")]
    public async Task<ActionResult<List<ConditionOption>>> GetConditionOptions(CancellationToken ct) =>
        SurveyConditionWorkbook.Conditions(await conditionSvc.GetInfrastructureTypesAsync(ct));

    [HttpGet("conditions/template.xlsx")]
    [RequirePermission("crm.surveys", "view")]
    public async Task<IActionResult> DownloadConditionsExcelTemplate(CancellationToken ct) => File(
        SurveyConditionWorkbook.CreateTemplate(await conditionSvc.GetInfrastructureTypesAsync(ct)),
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "mau-dieu-kien-khao-sat.xlsx");

    [HttpPut("{id:int}/conditions")]
    [RequirePermission("crm.surveys", "manage")]
    public async Task<ActionResult<List<SurveySiteConditionResponse>>> ReplaceConditions(
        int id, [FromBody] ReplaceSurveySiteConditionsRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanManageAsync(id, userId.Value, ct)) return NotFound();
        try
        {
            var conditions = await conditionSvc.ReplaceAsync(id, request.Conditions, userId.Value, ct);
            if (conditions is null) return NotFound();
            audit.Log("survey.conditions.replace", EntityTypes.Survey, id.ToString(),
                $"Replaced {conditions.Count} structured site conditions.");
            return Ok(conditions);
        }
        catch (SurveyOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("{id:int}/conditions/import")]
    [RequirePermission("crm.surveys", "manage")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    [ReplayGuard(typeof(SurveyReplayGuard))]
    public async Task<ActionResult<SurveySiteConditionImportResponse>> ImportConditions(
        int id, [FromForm] IFormFile? file, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanManageAsync(id, userId.Value, ct)) return NotFound();
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { message = "Vui lòng chọn tệp Excel (.xlsx) hoặc CSV UTF-8 chứa điều kiện khảo sát." });
        }
        if (file.Length > 2 * 1024 * 1024)
        {
            return BadRequest(new { message = "Tệp điều kiện khảo sát không được vượt quá 2 MB." });
        }

        try
        {
            await using var upload = file.OpenReadStream();
            Stream stream = upload;
            var isWorkbook = Path.GetExtension(file.FileName).Equals(SurveyConditionWorkbook.Extension, StringComparison.OrdinalIgnoreCase);
            var infrastructure = isWorkbook ? await conditionSvc.GetInfrastructureTypesAsync(ct) : [];
            if (isWorkbook)
            {
                if (!SurveyConditionWorkbook.TryToCsv(upload, infrastructure, out var csv, out var workbookError))
                    return BadRequest(new { message = workbookError });
                stream = new MemoryStream(csv);
            }
            var result = await conditionSvc.ImportAsync(id, stream, userId.Value, ct);
            if (result is null) return NotFound();
            if (result.Errors.Count > 0)
            {
                if (isWorkbook)
                    result.Errors = result.Errors.Select(error => SurveyConditionWorkbook.ToExcelError(error, infrastructure)).ToList();
                return BadRequest(result);
            }
            audit.Log("survey.conditions.import", EntityTypes.Survey, id.ToString(),
                $"Imported {result.Conditions.Count} structured site conditions.");
            return Ok(result);
        }
        catch (SurveyOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("{id:int}/media")]
    [RequirePermission("crm.surveys", "manage")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(106 * 1024 * 1024)]
    [ReplayGuard(typeof(SurveyReplayGuard))]
    public async Task<ActionResult<SurveyMediaResponse>> AddMedia(
        int id, [FromForm] SurveyMediaUploadRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanManageAsync(id, userId.Value, ct)) return NotFound();
        try
        {
            var media = await mediaSvc.AddAsync(id, request, userId.Value, ct);
            if (media is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "survey.media.add",
                ResourceType = EntityTypes.Survey,
                ResourceId = id.ToString(),
                Message = $"Media #{media.Id} added to survey #{id}.",
                NewValue = media,
            });
            return CreatedAtAction(nameof(GetMediaContent), new { id, mediaId = media.Id }, media);
        }
        catch (SurveyMediaValidationException exception)
        {
            AuditMediaFailure("survey.media.add", id, exception.Message);
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("{id:int}/media/{mediaId:long}/content")]
    [RequirePermission("crm.surveys", "view")]
    public async Task<IActionResult> GetMediaContent(int id, long mediaId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanViewAsync(id, userId.Value, ct)) return NotFound();
        var content = await mediaSvc.GetContentAsync(id, mediaId, ct);
        return content is null
            ? NotFound()
            : PhysicalFile(content.FullPath, content.ContentType, content.OriginalFileName, enableRangeProcessing: true);
    }

    [HttpDelete("{id:int}/media/{mediaId:long}")]
    [RequirePermission("crm.surveys", "manage")]
    public async Task<IActionResult> DeleteMedia(int id, long mediaId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanManageAsync(id, userId.Value, ct)) return NotFound();
        try
        {
            if (!await mediaSvc.DeleteAsync(id, mediaId, ct)) return NotFound();
            audit.Log("survey.media.remove", EntityTypes.Survey, id.ToString(),
                $"Media #{mediaId} removed from survey #{id}.");
            return NoContent();
        }
        catch (SurveyMediaConflictException exception)
        {
            AuditMediaFailure("survey.media.remove", id, exception.Message);
            return Conflict(new { message = exception.Message });
        }
        catch (SurveyMediaValidationException exception)
        {
            AuditMediaFailure("survey.media.remove", id, exception.Message);
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("{id:int}/media/{mediaId:long}/retry-sync")]
    [RequirePermission("crm.surveys", "manage")]
    public async Task<ActionResult<SurveyMediaResponse>> RetryMediaSync(
        int id, long mediaId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanManageAsync(id, userId.Value, ct)) return NotFound();
        try
        {
            var media = await mediaSvc.RetryAsync(id, mediaId, userId.Value, ct);
            if (media is null) return NotFound();
            audit.Log("survey.media.retry", EntityTypes.Survey, id.ToString(),
                $"Media #{mediaId} queued for another Drive sync attempt.");
            return Ok(media);
        }
        catch (SurveyMediaValidationException exception)
        {
            AuditMediaFailure("survey.media.retry", id, exception.Message);
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPut("{id:int}/checklist/{resultId:long}")]
    [RequirePermission("crm.surveys", "manage")]
    public async Task<ActionResult<SurveyChecklistResultResponse>> UpdateChecklist(
        int id, long resultId, [FromBody] UpdateSurveyChecklistResultRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanManageAsync(id, userId.Value, ct)) return NotFound();
        try
        {
            var result = await mediaSvc.UpdateChecklistAsync(id, resultId, request, userId.Value, ct);
            if (result is null) return NotFound();
            audit.Log("survey.checklist.update", EntityTypes.Survey, id.ToString(),
                $"Checklist result #{resultId} updated.");
            return Ok(result);
        }
        catch (SurveyMediaValidationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("{id:int}/sync-log")]
    [RequirePermission("crm.surveys", "view")]
    public async Task<ActionResult<List<SurveySyncLogResponse>>> SyncLog(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanViewAsync(id, userId.Value, ct)) return NotFound();
        var log = await mediaSvc.GetSyncLogAsync(id, ct);
        return log is null ? NotFound() : Ok(log);
    }

    [HttpGet("drive-connection")]
    [RequirePermission("crm.surveys", "view")]
    public async Task<ActionResult<SurveyDriveConnectionStatusResponse>> DriveConnection(CancellationToken ct)
    {
        return Ok(await mediaSvc.GetDriveConnectionStatusAsync(ct));
    }

    [HttpGet("{id:int}/export.pdf")]
    [RequirePermission("crm.surveys", "view")]
    public async Task<IActionResult> ExportPdf(
        int id, [FromQuery] string lang = "vi", CancellationToken ct = default)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanViewAsync(id, userId.Value, ct)) return NotFound();
        try
        {
            var pdf = await mediaSvc.ExportPdfAsync(id, lang, ct);
            return pdf is null ? NotFound() : File(pdf, "application/pdf", $"survey-{id}.pdf");
        }
        catch (SurveyMediaValidationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    private BadRequestObjectResult SurveyBadRequest(SurveyOperationException exception) =>
        exception.Code is null
            ? BadRequest(new { message = exception.Message })
            : BadRequest(new { message = exception.Message, code = exception.Code, @params = exception.Parameters });

    private int? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var id) ? id : null;
    }

    private Task<bool> CanViewAllAsync(int userId, CancellationToken ct) =>
        permissions.HasAsync(userId, "crm.surveys.view.all", ct);

    private Task<bool> CanManageAllAsync(int userId, CancellationToken ct) =>
        SurveyReplayGuard.CanManageAllAsync(permissions, userId, ct);

    private IActionResult AcceptedOperation(HardDeleteOperationResult result)
    {
        Response.Headers.Location = Url.Action(nameof(HardDeleteOperationsController.GetStatus),
            "HardDeleteOperations", new { operationId = result.OperationId })!;
        return StatusCode(StatusCodes.Status202Accepted, result);
    }

    private async Task<bool> CanViewAsync(int surveyId, int userId, CancellationToken ct) =>
        await svc.CanAccessAsync(surveyId, userId, await CanViewAllAsync(userId, ct), ct);

    private async Task<bool> CanManageAsync(int surveyId, int userId, CancellationToken ct) =>
        await svc.CanAccessAsync(surveyId, userId, await CanManageAllAsync(userId, ct), ct);

    private void AuditMediaFailure(string action, int surveyId, string message) => audit.Log(new AuditEvent
    {
        Action = action,
        ResourceType = EntityTypes.Survey,
        ResourceId = surveyId.ToString(),
        Message = message,
        Status = AuditStatus.Failure,
        FailureReason = message,
    });
}
