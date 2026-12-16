using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Authorization;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

public sealed record SiteEmailTranslationRequest(Dictionary<string, ApprovalEmailTranslationRequest> Translations);

/// <summary>ADMIN-written English, Chinese and Japanese texts of the site emails: OTP, quote and contract reminders (issue #680, phase 2).</summary>
[ApiController, Authorize, Route("api/email-template-translations")]
public sealed class EmailTemplateTranslationsController(AppDbContext db) : ControllerBase
{
    /// <summary>Every site email code with the languages written so far.</summary>
    [HttpGet, RequirePermission("system.settings", "view")]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var rows = await db.ApprovalEmailTemplateTranslations.AsNoTracking()
            .Where(t => SiteEmailTemplateCodes.All.Contains(t.TemplateCode)).ToListAsync(ct);
        return Ok(SiteEmailTemplateCodes.All.ToDictionary(code => code, code => rows.Where(t => t.TemplateCode == code)
            .ToDictionary(t => t.LanguageCode, t => new { subject = t.Subject, body = t.Body })));
    }

    /// <summary>
    /// Saves the languages in the request: a language with both texts empty is removed, one left out is untouched.
    /// Each text gets the checks of the Vietnamese one.
    /// </summary>
    [HttpPut("{code}"), RequirePermission("system.settings", "manage")]
    public async Task<IActionResult> Save(string code, SiteEmailTranslationRequest request, CancellationToken ct)
    {
        if (!SiteEmailTemplateCodes.All.Contains(code))
            return NotFound(new { code = "EMAIL_TEMPLATE_UNKNOWN", message = "Không có mẫu email với mã này." });
        var existing = await db.ApprovalEmailTemplateTranslations.Where(t => t.TemplateCode == code).ToListAsync(ct);
        foreach (var (language, text) in request.Translations ?? [])
        {
            if (!EmailLanguages.Translated.Contains(language)) return Invalid($"translations.{language}", "Ngôn ngữ dịch chỉ là en, zh hoặc ja.");
            var (subject, body) = (text.Subject?.Trim() ?? "", text.Body?.Trim() ?? "");
            var row = existing.FirstOrDefault(x => x.LanguageCode == language);
            if (subject.Length == 0 && body.Length == 0)
            {
                if (row is not null) db.ApprovalEmailTemplateTranslations.Remove(row);
                continue;
            }
            try { subject = SiteEmailTemplateRules.Validate(code, subject, body: false); }
            catch (ArgumentException error) { return Invalid($"translations.{language}.subject", error.Message); }
            try { body = SiteEmailTemplateRules.Validate(code, body, body: true); }
            catch (ArgumentException error) { return Invalid($"translations.{language}.body", error.Message); }
            if (row is null)
                db.ApprovalEmailTemplateTranslations.Add(new ApprovalEmailTemplateTranslation
                    { TemplateCode = code, LanguageCode = language, Subject = subject, Body = body });
            else
                (row.Subject, row.Body) = (subject, body);
        }
        await db.SaveChangesAsync(ct);
        return await List(ct);
    }

    private BadRequestObjectResult Invalid(string field, string message) =>
        BadRequest(new { code = "EMAIL_TEMPLATE_INVALID", field, message });
}
