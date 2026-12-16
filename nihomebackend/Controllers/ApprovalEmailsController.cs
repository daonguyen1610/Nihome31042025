using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Authorization;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

public sealed record ApprovalEmailTranslationRequest(string? Subject, string? Body);
/// <summary><paramref name="Translations"/> holds the languages being saved (en, zh, ja); a language with both texts empty is removed, and one left out is untouched.</summary>
public sealed record ApprovalEmailTemplateRequest(bool Enabled, string Subject, string Body, string? RowVersion,
    Dictionary<string, ApprovalEmailTranslationRequest>? Translations = null);
public sealed record ApprovalEmailPreviewRequest(string Subject, string Body);

/// <summary>ADMIN screen of the shared approval email queue: the template of each event, and the queue with Resend.</summary>
[ApiController, Authorize, Route("api/approval-emails")]
public sealed class ApprovalEmailsController(AppDbContext db, ApprovalEmailService emails) : ControllerBase
{
    private const int MaxPage = 100;
    private static readonly string[] TranslationLanguages = ["en", "zh", "ja"];

    private static object Map(ApprovalEmailTemplate t, ApprovalEmailDefinition d,
        IEnumerable<ApprovalEmailTemplateTranslation> translations) => new
        {
            code = t.Code,
            nameKey = d.NameKey,
            kind = d.Kind,
            enabled = t.Enabled,
            subject = t.SubjectVi,
            body = t.BodyVi,
            translations = translations.ToDictionary(x => x.LanguageCode, x => new { subject = x.Subject, body = x.Body }),
            tokens = d.Tokens,
            subjectTokens = d.Tokens.Where(x => x != "reason"),
            updatedAt = t.UpdatedAt,
            rowVersion = Convert.ToBase64String(t.RowVersion),
        };

    /// <summary>
    /// The approval emails ADMIN left on. A picker hides people without an email only when the flow's request email
    /// is sent (decision 11/12/2026); any signed-in user may read it, it carries no template text.
    /// </summary>
    [HttpGet("enabled")]
    public async Task<IActionResult> Enabled(CancellationToken ct) =>
        Ok(await db.ApprovalEmailTemplates.AsNoTracking().Where(t => t.Enabled).Select(t => t.Code).OrderBy(c => c).ToListAsync(ct));

    [HttpGet("templates"), RequirePermission("system.settings", "view")]
    public async Task<IActionResult> Templates(CancellationToken ct)
    {
        var rows = await db.ApprovalEmailTemplates.AsNoTracking().OrderBy(t => t.Code).ToListAsync(ct);
        var translations = (await db.ApprovalEmailTemplateTranslations.AsNoTracking().ToListAsync(ct)).ToLookup(x => x.TemplateCode);
        return Ok(rows.Select(t => ApprovalEmailCatalog.Find(t.Code) is { } d ? Map(t, d, translations[t.Code]) : null).Where(x => x is not null));
    }

    [HttpPut("templates/{code}"), RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> SaveTemplate(string code, ApprovalEmailTemplateRequest request, CancellationToken ct)
    {
        if (ApprovalEmailCatalog.Find(code) is not { } definition) return Unknown();
        var template = await db.ApprovalEmailTemplates.FirstOrDefaultAsync(t => t.Code == code, ct);
        if (template is null) return Unknown();
        string subject, body;
        try
        {
            subject = ApprovalEmailTemplates.Validate(definition, request.Subject, body: false);
        }
        catch (ArgumentException error) { return Invalid("subject", error.Message); }
        try
        {
            body = ApprovalEmailTemplates.Validate(definition, request.Body, body: true);
        }
        catch (ArgumentException error) { return Invalid("body", error.Message); }
        if (!TryRowVersion(request.RowVersion, out var rowVersion)) return Stale();
        var existing = await db.ApprovalEmailTemplateTranslations.Where(t => t.TemplateCode == code).ToListAsync(ct);
        foreach (var (language, text) in request.Translations ?? [])
        {
            if (!TranslationLanguages.Contains(language)) return Invalid($"translations.{language}", "Ngôn ngữ dịch chỉ là en, zh hoặc ja.");
            var (subjectText, bodyText) = (text.Subject?.Trim() ?? "", text.Body?.Trim() ?? "");
            var row = existing.FirstOrDefault(x => x.LanguageCode == language);
            if (subjectText.Length == 0 && bodyText.Length == 0)
            {
                if (row is not null) db.ApprovalEmailTemplateTranslations.Remove(row);
                continue;
            }
            try { subjectText = ApprovalEmailTemplates.Validate(definition, subjectText, body: false); }
            catch (ArgumentException error) { return Invalid($"translations.{language}.subject", error.Message); }
            try { bodyText = ApprovalEmailTemplates.Validate(definition, bodyText, body: true); }
            catch (ArgumentException error) { return Invalid($"translations.{language}.body", error.Message); }
            if (row is null)
                db.ApprovalEmailTemplateTranslations.Add(new ApprovalEmailTemplateTranslation
                { TemplateCode = code, LanguageCode = language, Subject = subjectText, Body = bodyText });
            else
                (row.Subject, row.Body) = (subjectText, bodyText);
        }
        db.Entry(template).Property(t => t.RowVersion).OriginalValue = rowVersion;
        template.Enabled = request.Enabled;
        template.SubjectVi = subject;
        template.BodyVi = body;
        template.UpdatedAt = DateTime.UtcNow;
        template.UpdatedByUserId = GetUserId();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }
        return Ok(Map(template, definition, await db.ApprovalEmailTemplateTranslations.AsNoTracking()
            .Where(t => t.TemplateCode == code).ToListAsync(ct)));
    }

    [HttpPost("templates/{code}/preview"), RequirePermission("system.settings", "manage")]
    public IActionResult Preview(string code, ApprovalEmailPreviewRequest request)
    {
        if (ApprovalEmailCatalog.Find(code) is not { } definition) return Unknown();
        string subject, body;
        try { subject = ApprovalEmailTemplates.Validate(definition, request.Subject, body: false); }
        catch (ArgumentException error) { return Invalid("subject", error.Message); }
        try { body = ApprovalEmailTemplates.Validate(definition, request.Body, body: true); }
        catch (ArgumentException error) { return Invalid("body", error.Message); }
        var message = ApprovalEmailTemplates.Render(new(subject, body), definition.Sample);
        return Ok(new { subject = message.Subject, body = message.Body });
    }

    [HttpGet, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> Queue(string? status, string? code, string? refType, int? refId,
        int skip = 0, int take = 50, CancellationToken ct = default)
    {
        var query = db.ApprovalEmails.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(e => e.Status == status);
        if (!string.IsNullOrWhiteSpace(code)) query = query.Where(e => e.TemplateCode == code);
        if (!string.IsNullOrWhiteSpace(refType)) query = query.Where(e => e.RefEntityType == refType);
        if (refId is int id) query = query.Where(e => e.RefEntityId == id);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(e => e.Id).Skip(Math.Max(0, skip)).Take(Math.Clamp(take, 1, MaxPage))
            .Select(e => new
            {
                id = e.Id,
                templateCode = e.TemplateCode,
                kind = e.Kind,
                status = e.Status,
                recipientName = db.Users.Where(u => u.Id == e.ToUserId).Select(u => u.FullName ?? u.Email).FirstOrDefault(),
                toEmail = e.ToEmail,
                attemptCount = e.AttemptCount,
                nextAttemptAt = e.NextAttemptAt,
                lastErrorCode = e.LastErrorCode,
                skippedCcJson = e.SkippedCcJson,
                refEntityType = e.RefEntityType,
                refEntityId = e.RefEntityId,
                createdAt = e.CreatedAt,
                sentAt = e.SentAt,
            }).ToListAsync(ct);
        return Ok(new { total, items = rows });
    }

    [HttpGet("{id:long}"), RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> Detail(long id, CancellationToken ct)
    {
        var row = await db.ApprovalEmails.AsNoTracking().Where(e => e.Id == id)
            .Select(e => new
            {
                id = e.Id,
                templateCode = e.TemplateCode,
                status = e.Status,
                toEmail = e.ToEmail,
                ccEmailsJson = e.CcEmailsJson,
                subject = e.Subject,
                body = e.Body,
                lastErrorCode = e.LastErrorCode,
            })
            .FirstOrDefaultAsync(ct);
        return row is null ? NotFound(new { code = "APPROVAL_EMAIL_NOT_FOUND", message = "Không tìm thấy email này." }) : Ok(row);
    }

    [HttpPost("{id:long}/resend"), RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> Resend(long id, CancellationToken ct)
    {
        try
        {
            await emails.ResendAsync(id, ct);
            return NoContent();
        }
        catch (ApprovalEmailException error)
        {
            return StatusCode(error.Status, new { code = error.Code, message = error.Message });
        }
    }

    private static bool TryRowVersion(string? text, out byte[] value)
    {
        value = [];
        if (text is null) return false;
        try { value = Convert.FromBase64String(text); return true; }
        catch (FormatException) { return false; }
    }

    private ConflictObjectResult Stale() =>
        Conflict(new { code = "APPROVAL_EMAIL_TEMPLATE_STALE", message = "Mẫu này vừa được người khác sửa. Tải lại trang rồi sửa tiếp." });

    private int? GetUserId() =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("uid"), out var id) ? id : null;

    private NotFoundObjectResult Unknown() =>
        NotFound(new { code = "APPROVAL_EMAIL_TEMPLATE_UNKNOWN", message = "Không có mẫu email với mã này." });

    private BadRequestObjectResult Invalid(string field, string message) =>
        BadRequest(new { code = "APPROVAL_EMAIL_TEMPLATE_INVALID", field, message });
}
