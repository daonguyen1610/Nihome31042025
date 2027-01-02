using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

[ApiController, Authorize]
[Route("api/operational-projects/{projectId:int}/procurement/ifc")]
[Route("api/v1/operational-projects/{projectId:int}/procurement/ifc")]
public sealed class ProcurementIfcController(ProcurementIfcService service, IShopDrawingService drawings,
    IAuditLogger audit, ILogger<ProcurementIfcController> logger) : ControllerBase
{
    private int UserId => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    [HttpGet, RequirePermission("proc.ifc", "view")]
    public async Task<IActionResult> List(int projectId, [FromQuery, Range(1, int.MaxValue / 20)] int page = 1, CancellationToken ct = default, [FromQuery, RegularExpression("^(pending|received)$")] string? status = null) =>
        !await service.IsMemberAsync(projectId, UserId, ct) ? NotFound() : Ok(await service.ListAsync(projectId, UserId, page, ct, status));

    [HttpPost("{recipientId:int}/acknowledge"), RequirePermission("proc.ifc", "acknowledge"), RequirePermission("proc.ifc", "view")]
    public async Task<IActionResult> Acknowledge(int projectId, int recipientId,
        AcknowledgeIfcReleaseRecipientRequest request, CancellationToken ct)
    {
        if (!await service.IsMemberAsync(projectId, UserId, ct)) return NotFound();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        var result = await service.AcknowledgeAsync(projectId, recipientId, UserId, request, ct);
        if (result is null) return NotFound();
        if (result.Recorded) audit.Log(new AuditEvent
        {
            Action = "ifc.procurement.received",
            ResourceType = "IfcReleaseRecipient",
            ResourceId = recipientId.ToString(),
            Message = $"IFC recipient {recipientId} received by assigned user {UserId}."
        });
        return Ok(result.Packet);
    }

    [HttpGet("{recipientId:int}/items/{itemId:int}/content"), RequirePermission("proc.ifc", "view")]
    public async Task<IActionResult> Content(int projectId, int recipientId, int itemId, CancellationToken ct)
    {
        if (!await service.IsMemberAsync(projectId, UserId, ct)) return NotFound();
        var item = await service.ItemAsync(projectId, recipientId, itemId, UserId, ct);
        if (item is null) return NotFound();
        var content = await drawings.GetContentAsync(item.ShopDrawingId, ct);
        if (content is null) return NotFound();
        var stream = await ReleasedIfcFile.OpenVerifiedAsync(content.FullPath, item.ReleasedFileSha256, ct);
        if (stream is null)
        {
            logger.LogWarning("IFC download blocked for project {ProjectId}, item {ItemId}: released checksum mismatch. Contact Design to restore released evidence.", projectId, itemId);
            return Conflict(new { code = ReleasedIfcFile.ChangedCode, message = ReleasedIfcFile.ChangedMessage });
        }
        return File(stream, content.ContentType, content.OriginalFileName, enableRangeProcessing: true);
    }
}
