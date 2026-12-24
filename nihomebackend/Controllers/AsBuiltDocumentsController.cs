using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

/// <summary>
/// M4 as-built dossier (Hồ sơ Hoàn công / NIH-145) endpoints. Guarded
/// by <c>construction.asbuilt.view</c> / <c>construction.asbuilt.manage</c>
/// for CRUD + non-approving transitions, and by
/// <c>construction.asbuilt.approve</c> for the dedicated <c>/approve</c>
/// action.
/// </summary>
[ApiController]
[Route("api/as-built-documents")]
[Route("api/v1/as-built-documents")]
[Authorize]
public class AsBuiltDocumentsController(
    IAsBuiltDocumentService svc,
    IBusinessDocumentStorageService documentStorage,
    IAuditLogger audit,
    INotificationService notifications,
    IPermissionService permissions,
    IProjectAccessService projectAccess) : ControllerBase
{
    [HttpGet]
    [RequirePermission("construction.asbuilt", "view")]
    public async Task<ActionResult<AsBuiltDocumentListResponse>> List(
        [FromQuery] AsBuiltDocumentListParams parameters, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        return Ok(await svc.ListAsync(parameters, ct, await ScopeUserIdAsync(userId.Value, ct)));
    }

    [HttpGet("{id:int}")]
    [RequirePermission("construction.asbuilt", "view")]
    public async Task<ActionResult<AsBuiltDocumentResponse>> Get(int id, CancellationToken ct)
    {
        if (await RefuseOutsiderAsync([id], ct) is { } refusal) return refusal;
        var found = await svc.GetAsync(id, ct);
        return found is null ? NotFound() : Ok(found);
    }

    [HttpGet("{id:int}/content")]
    [RequirePermission("construction.asbuilt", "view")]
    public async Task<IActionResult> GetContent(int id, CancellationToken ct)
    {
        if (await RefuseOutsiderAsync([id], ct) is { } refusal) return refusal;
        var document = await svc.GetAsync(id, ct);
        if (document?.FileUrl is null) return NotFound();
        var fileName = Path.GetFileName(document.FileUrl);
        if (!string.Equals(
            document.FileUrl,
            $"/files/business-documents/as-built/{fileName}",
            StringComparison.Ordinal)) return NotFound();
        var content = documentStorage.GetContent(BusinessDocumentArea.AsBuilt, fileName);
        return content is null
            ? NotFound()
            : PhysicalFile(content.FullPath, content.ContentType, content.OriginalFileName, enableRangeProcessing: true);
    }

    [HttpGet("export")]
    [RequirePermission("construction.asbuilt", "view")]
    public async Task<IActionResult> Export(
        [FromQuery] AsBuiltDocumentListParams parameters,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var rows = await svc.ExportAsync(parameters, ct, await ScopeUserIdAsync(userId.Value, ct));
        audit.Log(new AuditEvent
        {
            Action = "as-built-document.export",
            ResourceType = EntityTypes.AsBuiltDocument,
            Message = $"Exported {rows.Count} as-built documents.",
        });

        var csv = BuildCsv(rows);
        var content = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
        return File(content, "text/csv; charset=utf-8", $"as-built-documents-{DateTime.UtcNow:yyyy-MM-dd}.csv");
    }

    [HttpPost]
    [RequirePermission("construction.asbuilt", "manage")]
    public async Task<ActionResult<AsBuiltDocumentResponse>> Create(
        [FromBody] CreateAsBuiltDocumentRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (await this.RefuseConstructionCreateAsync(projectAccess, userId.Value, request.OperationalProjectId,
                request.DesignProjectId, ct, ConstructionProjectKey.AcceptanceViewAll) is { } refusal)
            return refusal;
        try
        {
            var response = await svc.CreateAsync(request, userId.Value, ct);
            audit.Log(new AuditEvent
            {
                Action = "as-built-document.create",
                ResourceType = EntityTypes.AsBuiltDocument,
                ResourceId = response.Id.ToString(),
                Message = $"As-built document #{response.Id} ({response.DocumentCode}) created on project {response.OperationalProjectId}.",
                NewValue = response,
            });
            await NotifyAdminsBestEffortAsync(
                $"Hồ sơ hoàn công mới: {response.DocumentCode}",
                response.Title);
            return CreatedAtAction(nameof(Get), new { id = response.Id }, response);
        }
        catch (ConstructionProjectKeyException exception)
        {
            return BadRequest(new { code = exception.Code, field = exception.Field, message = exception.Message });
        }
        catch (ConstructionCodeConflictException exception)
        {
            return Conflict(new { code = ConstructionCodeConflictException.ErrorCode, message = exception.Message });
        }
        catch (AsBuiltDocumentOperationException ex)
        {
            return BadRequest(new { message = ex.Message, code = ex.Code });
        }
    }

    [HttpPut("{id:int}")]
    [RequirePermission("construction.asbuilt", "manage")]
    public async Task<ActionResult<AsBuiltDocumentResponse>> Update(
        int id, [FromBody] UpdateAsBuiltDocumentRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (await RefuseOutsiderAsync([id], ct) is { } refusal) return refusal;
        try
        {
            var response = await svc.UpdateAsync(id, request, userId.Value, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "as-built-document.update",
                ResourceType = EntityTypes.AsBuiltDocument,
                ResourceId = id.ToString(),
                Message = $"As-built document #{id} updated.",
                NewValue = response,
            });
            if (response.CreatedByUserId.HasValue && response.CreatedByUserId.Value != userId.Value)
            {
                await NotifyUserBestEffortAsync(
                    response.CreatedByUserId.Value,
                    $"Hồ sơ hoàn công đã được cập nhật: {response.DocumentCode}",
                    response.Title);
            }
            return Ok(response);
        }
        catch (AsBuiltDocumentOperationException ex)
        {
            return BadRequest(new { message = ex.Message, code = ex.Code });
        }
    }

    [HttpPost("{id:int}/status")]
    [RequirePermission("construction.asbuilt", "manage")]
    public async Task<ActionResult<AsBuiltDocumentResponse>> Transition(
        int id, [FromBody] TransitionAsBuiltStatusRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (await RefuseOutsiderAsync([id], ct) is { } refusal) return refusal;
        try
        {
            var response = await svc.TransitionAsync(id, request, userId.Value, await CanApproveAsync(userId.Value, ct), ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = $"as-built-document.status.{response.Status.ToLowerInvariant()}",
                ResourceType = EntityTypes.AsBuiltDocument,
                ResourceId = id.ToString(),
                Message = $"As-built document #{id} -> {response.Status}.",
                NewValue = response,
            });
            if (response.Status == "Submitted")
            {
                await NotifyAdminsBestEffortAsync(
                    $"Hồ sơ hoàn công chờ duyệt: {response.DocumentCode}",
                    response.Title);
            }
            else if (response.CreatedByUserId.HasValue && response.CreatedByUserId.Value != userId.Value)
            {
                await NotifyUserBestEffortAsync(
                    response.CreatedByUserId.Value,
                    $"Hồ sơ hoàn công đã chuyển sang {response.Status}: {response.DocumentCode}",
                    response.Title);
            }
            return Ok(response);
        }
        catch (AsBuiltDocumentOperationException ex)
        {
            return BadRequest(new { message = ex.Message, code = ex.Code });
        }
    }

    [HttpPost("{id:int}/approve")]
    [RequirePermission("construction.asbuilt", "approve")]
    public async Task<ActionResult<AsBuiltDocumentResponse>> Approve(
        int id, [FromBody] TransitionAsBuiltStatusRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (await RefuseOutsiderAsync([id], ct) is { } refusal) return refusal;
        try
        {
            var response = await svc.ApproveAsync(id, request, userId.Value, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "as-built-document.approve",
                ResourceType = EntityTypes.AsBuiltDocument,
                ResourceId = id.ToString(),
                Message = $"As-built document #{id} approved.",
                NewValue = response,
            });
            var recipientId = response.SubmittedByUserId ?? response.CreatedByUserId;
            if (recipientId.HasValue && recipientId.Value != userId.Value)
            {
                await NotifyUserBestEffortAsync(
                    recipientId.Value,
                    $"Hồ sơ hoàn công đã được duyệt: {response.DocumentCode}",
                    response.Title);
            }
            return Ok(response);
        }
        catch (AsBuiltDocumentOperationException ex)
        {
            return BadRequest(new { message = ex.Message, code = ex.Code });
        }
    }

    [HttpPost("{id:int}/archive")]
    [RequirePermission("construction.asbuilt", "archive")]
    public async Task<IActionResult> Archive(int id, [FromBody] ArchiveRecordRequest request, CancellationToken ct)
    {
        if (await RefuseOutsiderAsync([id], ct) is { } refusal) return refusal;
        if (GetUserId() is not { } userId) return Unauthorized();
        try
        {
            if (!await svc.ArchiveAsync(id, request.Reason, userId, await CanApproveAsync(userId, ct), ct))
                return NotFound();
            await LogArchiveAsync(id);
            return NoContent();
        }
        catch (AsBuiltDocumentOperationException ex)
        {
            return BadRequest(new { message = ex.Message, code = ex.Code });
        }
    }

    [HttpPost("bulk-archive")]
    [RequirePermission("construction.asbuilt", "archive")]
    public async Task<ActionResult<BulkArchiveRecordsResponse>> BulkArchive(
        [FromBody] BulkArchiveRecordsRequest request, CancellationToken ct)
    {
        if (await RefuseOutsiderAsync(request.Ids ?? [], ct) is { } refusal) return refusal;
        if (GetUserId() is not { } userId) return Unauthorized();
        try
        {
            var result = await svc.BulkArchiveAsync(
                request.Ids ?? [], request.Reason, userId, await CanApproveAsync(userId, ct), ct);
            foreach (var id in result.ArchivedIds) await LogArchiveAsync(id);
            return Ok(result);
        }
        catch (AsBuiltDocumentOperationException ex)
        {
            return BadRequest(new { message = ex.Message, code = ex.Code });
        }
    }

    [HttpPost("{id:int}/restore")]
    [RequirePermission("construction.asbuilt", "restore")]
    public async Task<ActionResult<AsBuiltDocumentResponse>> Restore(int id, CancellationToken ct)
    {
        if (await RefuseOutsiderAsync([id], ct) is { } refusal) return refusal;
        if (GetUserId() is not { } userId) return Unauthorized();
        var archived = await svc.GetAsync(id, ct);
        var restored = await svc.RestoreAsync(id, userId, await CanApproveAsync(userId, ct), ct);
        if (restored is null) return NotFound();
        audit.Log(new AuditEvent
        {
            Action = "as-built-document.restore",
            ResourceType = EntityTypes.AsBuiltDocument,
            ResourceId = id.ToString(),
            Message = $"As-built document #{id} restored.",
            OldValue = archived,
        });
        return Ok(restored);
    }

    [HttpGet("{id:int}/deletion-impact")]
    [RequirePermission("construction.asbuilt", "purge")]
    public async Task<ActionResult<DeletionImpactResponse>> DeletionImpact(int id, CancellationToken ct)
    {
        if (await RefuseOutsiderAsync([id], ct) is { } refusal) return refusal;
        var impact = await svc.GetDeletionImpactAsync(id, ct);
        return impact is null ? NotFound() : Ok(impact);
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("construction.asbuilt", "purge")]
    public async Task<IActionResult> Purge(int id, [FromBody] ConfirmDeletionRequest request, CancellationToken ct)
    {
        if (await RefuseOutsiderAsync([id], ct) is { } refusal) return refusal;
        if (GetUserId() is not { } userId) return Unauthorized();
        var previous = await svc.GetAsync(id, ct);
        if (!await svc.PurgeAsync(id, request, userId, ct)) return NotFound();
        audit.Log(new AuditEvent
        {
            Action = "as-built-document.purge",
            ResourceType = EntityTypes.AsBuiltDocument,
            ResourceId = id.ToString(),
            Message = $"As-built document #{id} permanently deleted.",
            OldValue = previous,
        });
        return NoContent();
    }

    private Task<bool> CanApproveAsync(int userId, CancellationToken ct) =>
        permissions.HasAsync(userId, "construction.asbuilt.approve", ct);

    private async Task LogArchiveAsync(int id) => audit.Log(new AuditEvent
    {
        Action = "as-built-document.archive",
        ResourceType = EntityTypes.AsBuiltDocument,
        ResourceId = id.ToString(),
        Message = $"As-built document #{id} archived.",
        NewValue = await svc.GetAsync(id, CancellationToken.None),
    });

    // Q-16: as-built records are seen by the Project team, or by everyone with construction.acceptance.view.all.
    private async Task<int?> ScopeUserIdAsync(int userId, CancellationToken ct) =>
        await permissions.HasAsync(userId, ConstructionProjectKey.AcceptanceViewAll, ct) ? null : userId;

    /// <summary>404 for a caller outside the Project of any listed record, so they learn nothing about it.</summary>
    private async Task<ActionResult?> RefuseOutsiderAsync(IEnumerable<int> ids, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        return await projectAccess.CanAccessConstructionRecordsAsync(userId.Value, ConstructionRecordType.AsBuiltDocument, ids, ct)
            ? null
            : NotFound();
    }

    private int? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var id) ? id : null;
    }

    private async Task NotifyAdminsBestEffortAsync(string title, string body)
    {
        try
        {
            await notifications.CreateForAdminsAsync(
                "AsBuiltDocument", title, body, "/admin/construction/asbuilt");
        }
        catch
        {
        }
    }

    private async Task NotifyUserBestEffortAsync(int userId, string title, string body)
    {
        try
        {
            await notifications.CreateAsync(
                userId, "AsBuiltDocument", title, body, "/admin/construction/asbuilt");
        }
        catch
        {
        }
    }

    private static string BuildCsv(IEnumerable<AsBuiltDocumentResponse> rows)
    {
        var csv = new StringBuilder();
        csv.AppendLine("Code,Title,Category,Project,Design Dossier,Status,Submitted By,Submitted At,Approved By,Approved At,Updated At,File URL");
        foreach (var row in rows)
        {
            csv.AppendLine(string.Join(',', new[]
            {
                CsvCell(row.DocumentCode),
                CsvCell(row.Title),
                CsvCell(row.Category),
                CsvCell(row.OperationalProjectName),
                CsvCell(row.DesignProjectName),
                CsvCell(row.Status),
                CsvCell(row.SubmittedByName),
                CsvCell(row.SubmittedAt?.ToString("O")),
                CsvCell(row.ApprovedByName),
                CsvCell(row.ApprovedAt?.ToString("O")),
                CsvCell(row.UpdatedAt.ToString("O")),
                CsvCell(row.FileUrl),
            }));
        }
        return csv.ToString();
    }

    private static string CsvCell(string? value)
    {
        var safeValue = value ?? string.Empty;
        if (safeValue.Length > 0 && "=+-@".Contains(safeValue[0])) safeValue = $"'{safeValue}";
        return $"\"{safeValue.Replace("\"", "\"\"")}\"";
    }
}
