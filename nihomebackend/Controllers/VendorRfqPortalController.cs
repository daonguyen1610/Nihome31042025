using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/vendor-rfqs")]
[Route("api/v1/vendor-rfqs")]
public sealed class VendorRfqPortalController(RfqService service, IAuditLogger audit) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var token = Request.Headers["X-RFQ-Portal-Token"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(token)) return NotFound();
        Response.Headers.CacheControl = "no-store";
        var result = await service.GetPortalAsync(token, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("bids")]
    [Idempotency("proc.rfqs.portal-bid", requireKey: true)]
    [ReplayGuard(typeof(VendorRfqReplayGuard))]
    public async Task<IActionResult> Submit(VendorPortalBidRequest request, CancellationToken ct)
    {
        var token = Request.Headers["X-RFQ-Portal-Token"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(token)) return NotFound();
        Response.Headers.CacheControl = "no-store";
        try
        {
            var result = await service.SubmitPortalBidAsync(token, request, ct);
            if (result is null) return NotFound();
            audit.Log("proc.rfqs.portal-bid-submitted", "Rfq", result.Code,
                "A vendor submitted a quotation through an expiring portal invitation.");
            return Ok(result);
        }
        catch (ProcurementOperationException error)
        {
            return BadRequest(new { message = error.Message });
        }
        catch (CrmConcurrencyException)
        {
            return Conflict(new { message = "The RFQ changed. Reload the secure link and submit again." });
        }
    }

    [HttpGet("documents/{documentId:long}/download")]
    public async Task<IActionResult> Download(long documentId, CancellationToken ct)
    {
        var token = Request.Headers["X-RFQ-Portal-Token"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(token)) return NotFound();
        Response.Headers.CacheControl = "no-store";
        (ProjectDocumentDownload File, int InvitationId)? download;
        try
        {
            download = await service.DownloadPortalDocumentAsync(token, documentId, ct);
        }
        catch (ProjectDocumentFileMissingException)
        {
            // Suppliers are outside the company: say what they can do, nothing about internal storage.
            return Conflict(new { message = "Tệp hiện không tải được. Vui lòng liên hệ người gửi yêu cầu báo giá." });
        }
        if (download is not { } verified) return NotFound();
        var file = verified.File;
        Response.ContentType = file.ContentType;
        Response.Headers.ContentDisposition = new System.Net.Http.Headers.ContentDispositionHeaderValue("attachment")
        { FileNameStar = file.OriginalFileName }.ToString();
        await file.WriteToAsync(Response.Body, ct);
        ct.ThrowIfCancellationRequested();
        audit.Log(new AuditEvent
        {
            Action = "proc.rfqs.portal.download",
            ResourceType = "ProjectDocument",
            ResourceId = documentId.ToString(),
            Message = "Downloaded RFQ document via invitation.",
            SuppressUserIdentity = true,
            Metadata = new { verified.InvitationId },
        });
        return new EmptyResult();
    }
}