using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

[ApiController]
[Route("api/operational-projects/{projectId:int}/team")]
[Route("api/v1/operational-projects/{projectId:int}/team")]
[Authorize]
public sealed class OperationalProjectTeamController(
    IProjectTeamService service,
    ProjectAssignmentAttachmentService attachments,
    ProjectAssignmentCommentService comments,
    IProjectAccessService access,
    IPermissionService permissions,
    IAuditLogger audit) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<OperationalProjectTeamResponse>> Get(int projectId, CancellationToken ct, [FromQuery] int? designProjectId = null)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canViewOperations = await permissions.HasAsync(userId.Value, "operations.projects.view", ct);
        if (!canViewOperations && (!designProjectId.HasValue ||
            !await permissions.HasAsync(userId.Value, "design.projects.view", ct))) return Forbid();
        var includePhoneNumbers = canViewOperations && !designProjectId.HasValue &&
            await access.CanOpenProjectPageAsync(userId.Value, projectId, ct);
        var result = await service.GetAsync(projectId, userId.Value, ct, designProjectId, includePhoneNumbers);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("history")]
    public async Task<ActionResult<IReadOnlyList<OperationalProjectTeamHistoryResponse>>> GetHistory(
        int projectId,
        CancellationToken ct,
        [FromQuery] int? designProjectId = null)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanViewTeamAsync(userId.Value, designProjectId, ct)) return Forbid();
        var result = await service.GetHistoryAsync(projectId, userId.Value, ct, designProjectId);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("candidates")]
    public async Task<ActionResult<IReadOnlyList<ProjectMemberCandidateResponse>>> GetCandidates(
        int projectId,
        CancellationToken ct,
        [FromQuery] int? designProjectId = null)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanViewTeamAsync(userId.Value, designProjectId, ct)) return Forbid();
        var result = await service.GetCandidatesAsync(projectId, userId.Value, ct, designProjectId);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("members")]
    [Idempotency("operations.projects.team.members.create", requestGuardType: typeof(ProjectTeamIdempotencyGuard))]
    public async Task<ActionResult<OperationalProjectMemberResponse>> AddMember(
        int projectId,
        [FromBody] UpsertOperationalProjectMemberRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanViewTeamAsync(userId.Value, request.DesignProjectId, ct)) return Forbid();
        if (!await CanWriteTeamAsync(userId.Value, projectId, request.DesignProjectId, ct)) return NotFound();
        try
        {
            var result = await service.AddMemberAsync(projectId, request, userId.Value, ct);
            Audit("project-team.member.create", projectId, result.Id, result);
            CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
            return Created($"/api/operational-projects/{projectId}/team", result);
        }
        catch (ProjectTeamOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPut("members/{memberId:int}")]
    [Idempotency("operations.projects.team.members.update", requestGuardType: typeof(ProjectTeamIdempotencyGuard))]
    public async Task<ActionResult<OperationalProjectMemberResponse>> UpdateMember(
        int projectId,
        int memberId,
        [FromBody] UpsertOperationalProjectMemberRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanViewTeamAsync(userId.Value, request.DesignProjectId, ct)) return Forbid();
        if (!await CanWriteTeamAsync(userId.Value, projectId, request.DesignProjectId, ct)) return NotFound();
        request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
        try
        {
            var result = await service.UpdateMemberAsync(projectId, memberId, request, userId.Value, ct);
            if (result is null) return NotFound();
            Audit("project-team.member.update", projectId, memberId, result);
            CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
            return Ok(result);
        }
        catch (ProjectTeamOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPut("members/{memberId:int}/design-permissions")]
    public async Task<ActionResult<OperationalProjectMemberResponse>> UpdateMemberDesignPermissions(
        int projectId,
        int memberId,
        [FromBody] UpdateDesignProjectMemberPermissionsRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var result = await service.UpdateMemberPermissionsAsync(projectId, memberId, request, userId.Value, ct);
            if (result is null) return NotFound();
            Audit("project-team.member.permissions", projectId, memberId, result);
            return Ok(result);
        }
        catch (ProjectTeamOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("assignments")]
    [Idempotency("operations.projects.team.assignments.create", requestGuardType: typeof(ProjectTeamIdempotencyGuard))]
    public async Task<ActionResult<OperationalProjectAssignmentResponse>> AddAssignment(
        int projectId,
        [FromBody] UpsertOperationalProjectAssignmentRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanViewTeamAsync(userId.Value, request.DesignProjectId, ct)) return Forbid();
        if (!await CanWriteTeamAsync(userId.Value, projectId, request.DesignProjectId, ct)) return NotFound();
        try
        {
            var result = await service.AddAssignmentAsync(projectId, request, userId.Value, ct);
            Audit("project-team.assignment.create", projectId, result.Id, result);
            CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
            return Created($"/api/operational-projects/{projectId}/team", result);
        }
        catch (ProjectTeamOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPut("assignments/{assignmentId:int}")]
    [Idempotency("operations.projects.team.assignments.update", requestGuardType: typeof(ProjectTeamIdempotencyGuard))]
    public async Task<ActionResult<OperationalProjectAssignmentResponse>> UpdateAssignment(
        int projectId,
        int assignmentId,
        [FromBody] UpsertOperationalProjectAssignmentRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanViewTeamAsync(userId.Value, request.DesignProjectId, ct)) return Forbid();
        if (!await CanWriteTeamAsync(userId.Value, projectId, request.DesignProjectId, ct)) return NotFound();
        request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
        try
        {
            var result = await service.UpdateAssignmentAsync(projectId, assignmentId, request, userId.Value, ct);
            if (result is null) return NotFound();
            if (result.Id != assignmentId)
                Audit("project-team.assignment.reassign", projectId, assignmentId, new { previousAssignmentId = assignmentId, assignment = result });
            else
                Audit("project-team.assignment.update", projectId, assignmentId, result);
            CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
            return Ok(result);
        }
        catch (ProjectTeamOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("assignments/{assignmentId:int}/attachments")]
    public async Task<ActionResult<IReadOnlyList<OperationalProjectAssignmentAttachmentResponse>>> ListAssignmentAttachments(
        int projectId,
        int assignmentId,
        CancellationToken ct,
        [FromQuery] int? designProjectId = null)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanViewTeamAsync(userId.Value, designProjectId, ct)) return Forbid();
        if (!await CanViewTeamScopeAsync(userId.Value, projectId, designProjectId, ct)) return NotFound();
        var result = await attachments.ListAsync(projectId, assignmentId, designProjectId, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("assignments/{assignmentId:int}/attachments")]
    [Consumes("multipart/form-data")]
    [Idempotency("operations.projects.team.assignments.attachments.upload",
        requestGuardType: typeof(ProjectAssignmentAttachmentIdempotencyGuard), requireKey: true)]
    [RequestFormLimits(MultipartBodyLengthLimit = 21 * 1024 * 1024)]
    public async Task<ActionResult<OperationalProjectAssignmentAttachmentResponse>> UploadAssignmentAttachment(
        int projectId,
        int assignmentId,
        IFormFile? file,
        CancellationToken ct,
        [FromQuery] int? designProjectId = null)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (await IsClosedDossierAsync(designProjectId, ct)) return ClosedDossier();
        if (!await CanViewTeamAsync(userId.Value, designProjectId, ct)) return Forbid();
        if (!await CanWriteTeamAsync(userId.Value, projectId, designProjectId, ct)) return NotFound();
        try
        {
            var result = await attachments.UploadAsync(
                projectId, assignmentId, designProjectId, file, userId.Value, ct);
            if (result is null) return NotFound();
            Audit("project-team.assignment.attachment.upload", projectId, result.Id, result);
            return StatusCode(StatusCodes.Status201Created, result);
        }
        catch (ProjectTeamOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (BusinessDocumentStorageException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("assignments/{assignmentId:int}/attachments/{attachmentId:long}/content")]
    public async Task<IActionResult> DownloadAssignmentAttachment(
        int projectId,
        int assignmentId,
        long attachmentId,
        CancellationToken ct,
        [FromQuery] int? designProjectId = null)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanViewTeamAsync(userId.Value, designProjectId, ct)) return Forbid();
        if (!await CanViewTeamScopeAsync(userId.Value, projectId, designProjectId, ct)) return NotFound();
        var content = await attachments.DownloadAsync(
            projectId, assignmentId, attachmentId, designProjectId, ct);
        return content is null
            ? NotFound()
            : PhysicalFile(content.FullPath, content.ContentType, content.OriginalFileName,
                enableRangeProcessing: true);
    }

    [HttpDelete("assignments/{assignmentId:int}/attachments/{attachmentId:long}")]
    public async Task<IActionResult> DeleteAssignmentAttachment(
        int projectId,
        int assignmentId,
        long attachmentId,
        CancellationToken ct,
        [FromQuery] int? designProjectId = null)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (await IsClosedDossierAsync(designProjectId, ct)) return ClosedDossier();
        if (!await CanViewTeamAsync(userId.Value, designProjectId, ct)) return Forbid();
        if (!await CanWriteTeamAsync(userId.Value, projectId, designProjectId, ct)) return NotFound();
        try
        {
            if (!await attachments.DeleteAsync(
                    projectId, assignmentId, attachmentId, designProjectId, ct)) return NotFound();
            Audit("project-team.assignment.attachment.delete", projectId, attachmentId, new { attachmentId });
            return NoContent();
        }
        catch (ProjectTeamOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpGet("assignments/{assignmentId:int}/comments")]
    public async Task<ActionResult<IReadOnlyList<OperationalProjectAssignmentCommentResponse>>> ListAssignmentComments(
        int projectId,
        int assignmentId,
        CancellationToken ct,
        [FromQuery] int? designProjectId = null)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanViewTeamAsync(userId.Value, designProjectId, ct)) return Forbid();
        if (!await CanViewTeamScopeAsync(userId.Value, projectId, designProjectId, ct)) return NotFound();
        var result = await comments.ListAsync(projectId, assignmentId, designProjectId, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("assignments/{assignmentId:int}/comments")]
    public async Task<ActionResult<OperationalProjectAssignmentCommentResponse>> AddAssignmentComment(
        int projectId,
        int assignmentId,
        [FromBody] CreateOperationalProjectAssignmentCommentRequest request,
        CancellationToken ct,
        [FromQuery] int? designProjectId = null)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (await IsClosedDossierAsync(designProjectId, ct)) return ClosedDossier();
        if (!await CanViewTeamAsync(userId.Value, designProjectId, ct)) return Forbid();
        if (!await CanViewTeamScopeAsync(userId.Value, projectId, designProjectId, ct)) return NotFound();
        try
        {
            var result = await comments.AddAsync(
                projectId, assignmentId, designProjectId, request.Body, userId.Value, ct);
            if (result is null) return NotFound();
            Audit("project-team.assignment.comment.create", projectId, assignmentId, result);
            return StatusCode(StatusCodes.Status201Created, result);
        }
        catch (ProjectTeamOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpDelete("assignments/{assignmentId:int}/comments/{commentId:long}")]
    public async Task<IActionResult> DeleteAssignmentComment(
        int projectId,
        int assignmentId,
        long commentId,
        CancellationToken ct,
        [FromQuery] int? designProjectId = null)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (await IsClosedDossierAsync(designProjectId, ct)) return ClosedDossier();
        if (!await CanViewTeamAsync(userId.Value, designProjectId, ct)) return Forbid();
        if (!await CanViewTeamScopeAsync(userId.Value, projectId, designProjectId, ct)) return NotFound();
        var canManage = await CanWriteTeamAsync(userId.Value, projectId, designProjectId, ct);
        var deleted = await comments.DeleteAsync(
            projectId, assignmentId, designProjectId, commentId, userId.Value, canManage, ct);
        if (deleted != true) return NotFound();
        Audit("project-team.assignment.comment.delete", projectId, assignmentId, new { commentId });
        return NoContent();
    }

    private async Task<bool> CanWriteTeamAsync(int userId, int projectId, int? designProjectId, CancellationToken ct)
    {
        if (!designProjectId.HasValue)
            return await access.CanManageTeamAsync(userId, projectId, ct);
        if (await access.IsDesignDossierClosedAsync(designProjectId.Value, ct)) return false;
        return await access.CanManageDesignProjectTeamAsync(userId, designProjectId.Value, ct) ||
            await access.CanManageTeamAsync(userId, projectId, ct);
    }

    private async Task<bool> IsClosedDossierAsync(int? designProjectId, CancellationToken ct) =>
        designProjectId.HasValue && await access.IsDesignDossierClosedAsync(designProjectId.Value, ct);

    private BadRequestObjectResult ClosedDossier() =>
        BadRequest(new { message = "Hồ sơ thiết kế đã đóng, chỉ xem được." });

    private async Task<bool> CanViewTeamAsync(int userId, int? designProjectId, CancellationToken ct) =>
        await permissions.HasAsync(userId, "operations.projects.view", ct) ||
        designProjectId.HasValue && await permissions.HasAsync(userId, "design.projects.view", ct);

    /// <summary>
    /// Read-only team endpoints that do not go through the team service need the
    /// same project-scope check the service applies, otherwise any holder of the
    /// view permission could read another project's records.
    /// </summary>
    private async Task<bool> CanViewTeamScopeAsync(int userId, int projectId, int? designProjectId, CancellationToken ct) =>
        designProjectId.HasValue
            ? await access.CanViewDesignProjectAsync(userId, designProjectId.Value, ct)
            : await access.CanViewOperationalProjectAsync(userId, projectId, ct);

    private void Audit(string action, int projectId, long entityId, object value) => audit.Log(new AuditEvent
    {
        Action = action,
        ResourceType = EntityTypes.OperationalProjectTeam,
        ResourceId = $"{projectId}:{entityId}",
        Message = $"Operational project #{projectId} team record #{entityId} changed.",
        NewValue = value,
    });

    private int? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var id) ? id : null;
    }
}
