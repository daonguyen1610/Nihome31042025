using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

/// <summary>When payment notices and letters are created, and the Word forms they use.</summary>
[ApiController]
[Authorize]
[Route("api/site-settings/payment-demands")]
public class PaymentDemandSettingsController(
    SiteSettingsService settings,
    IPaymentDemandTemplateService templates,
    IAuditLogger audit) : ControllerBase
{
    private const string DocxContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    public sealed class PaymentDemandDaysRequest
    {
        public int NoticeDays { get; set; }
        public int LetterDays { get; set; }
    }

    [HttpGet, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var (noticeDays, letterDays) = await settings.GetPaymentDemandDaysAsync(ct);
        var files = new List<object>();
        foreach (var kind in Enum.GetValues<PaymentDemandKind>())
        {
            var file = await templates.GetAsync(kind, ct);
            files.Add(new { kind = kind.ToString(), file.FileName, file.UpdatedAt });
        }

        return Ok(new { noticeDays, letterDays, templates = files });
    }

    [HttpPut, RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> Update([FromBody] PaymentDemandDaysRequest request, CancellationToken ct)
    {
        try
        {
            await settings.UpdatePaymentDemandDaysAsync(request.NoticeDays, request.LetterDays, ct);
        }
        catch (SiteSettingsValidationException ex)
        {
            return BadRequest(ex.ToResponse());
        }

        Log("settings.payment_demand.days", $"Notice after {request.NoticeDays} days, letter after {request.LetterDays}.");
        return await Get(ct);
    }

    [HttpGet("templates/{kind}"), RequirePermission("system.settings", "view")]
    public async Task<IActionResult> Template(PaymentDemandKind kind, CancellationToken ct)
    {
        if (!Enum.IsDefined(kind)) return NotFound();
        var file = await templates.GetAsync(kind, ct);
        return File(file.Content, DocxContentType, file.FileName);
    }

    [HttpPut("templates/{kind}"), RequirePermission("system.settings", "manage")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(PaymentDemandTemplateService.MaxBytes * 2)]
    public async Task<IActionResult> Upload(PaymentDemandKind kind, IFormFile file, CancellationToken ct)
    {
        if (!Enum.IsDefined(kind)) return NotFound();
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        try
        {
            await templates.UploadAsync(kind, file.FileName, buffer.ToArray(), userId, ct);
        }
        catch (PaymentDemandException ex)
        {
            return BadRequest(ex.ToResponse());
        }

        Log("settings.payment_demand.template_upload", $"{kind} template replaced.");
        return await Get(ct);
    }

    [HttpDelete("templates/{kind}"), RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> Reset(PaymentDemandKind kind, CancellationToken ct)
    {
        if (!Enum.IsDefined(kind)) return NotFound();
        await templates.ResetAsync(kind, ct);
        Log("settings.payment_demand.template_reset", $"{kind} template reset to the default.");
        return await Get(ct);
    }

    private void Log(string action, string message) =>
        audit.Log(new AuditEvent { Action = action, ResourceType = "SiteSettings", Message = message });
}
