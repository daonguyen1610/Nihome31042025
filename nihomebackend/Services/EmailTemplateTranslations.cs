using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;

namespace NihomeBackend.Services;

/// <summary>Codes of the ADMIN-edited site emails whose English, Chinese and Japanese texts live next to the approval ones (issue #680, phase 2).</summary>
public static class SiteEmailTemplateCodes
{
    public const string Otp = "site.otp";
    public const string Quote = "site.quote";
    public const string ContractRenewal = "site.contract-renewal";
    public const string ContractEnd = "site.contract-end";

    public static readonly string[] All = [Otp, Quote, ContractRenewal, ContractEnd];
}

/// <summary>The languages an email can be written in; Vietnamese is the source text and the fallback.</summary>
public static class EmailLanguages
{
    public const string Default = "vi";
    public static readonly string[] Translated = ["en", "zh", "ja"];

    /// <summary>A supported language, or Vietnamese for anything else.</summary>
    public static string Normalize(string? language) =>
        Translated.Contains(language) ? language! : Default;
}

public static class EmailTemplateTranslations
{
    /// <summary>
    /// The subject and body in <paramref name="language"/>. A language ADMIN has not written, or Vietnamese itself, gives the
    /// Vietnamese text that was passed in.
    /// </summary>
    public static async Task<(string Subject, string Body)> PickAsync(
        AppDbContext db, string code, string? language, string subject, string body, CancellationToken ct = default)
    {
        var chosen = EmailLanguages.Normalize(language);
        if (chosen == EmailLanguages.Default) return (subject, body);
        var translation = await db.ApprovalEmailTemplateTranslations.AsNoTracking()
            .FirstOrDefaultAsync(item => item.TemplateCode == code && item.LanguageCode == chosen, ct);
        return translation is null ? (subject, body) : (translation.Subject, translation.Body);
    }
}
