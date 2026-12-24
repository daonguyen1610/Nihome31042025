using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services;

public sealed record CompanyEmailDomainSetting(string Domain, bool Restrict);
public sealed record BlockedAccount(int Id, string? FullName, string Email);

public sealed class CompanyEmailRule(AppDbContext db, IPermissionService permissions, IAuditLogger audit)
{
    public const string NotAllowed = "EMAIL_DOMAIN_NOT_ALLOWED";
    public const string NotAllowedMessage = "Use a company email address. Ask a user manager to update the account.";

    public static bool Matches(string? email, string domain)
    {
        if (string.IsNullOrEmpty(email)) return false;
        var at = email.LastIndexOf('@');
        return at >= 0 && email[(at + 1)..].Equals(domain, StringComparison.OrdinalIgnoreCase);
    }

    public async Task<CompanyEmailDomainSetting> GetAsync(CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking()
            .Select(s => new CompanyEmailDomainSetting(s.CompanyEmailDomain, s.RestrictToCompanyEmailDomain))
            .FirstOrDefaultAsync(ct) ?? new(SiteSettings.DefaultCompanyEmailDomain, false);

    public async Task<bool> AllowsAsync(string? email, CancellationToken ct = default)
    {
        var setting = await GetAsync(ct);
        return !setting.Restrict || Matches(email, setting.Domain);
    }

    public async Task EnsureAllowedAsync(string email, CancellationToken ct = default)
    {
        if (!await AllowsAsync(email, ct))
            throw new UserServiceException(UserServiceError.EmailDomainNotAllowed, NotAllowedMessage);
    }

    public async Task<List<BlockedAccount>> BlockedAccountsAsync(string? domain, CancellationToken ct)
    {
        var normalized = NormalizeDomain(domain);
        var active = await db.Users.AsNoTracking().Where(u => u.IsActive)
            .OrderBy(u => u.Id).Select(u => new BlockedAccount(u.Id, u.FullName, u.Email)).ToListAsync(ct);
        return active.Where(u => !Matches(u.Email, normalized)).ToList();
    }

    public async Task<CompanyEmailDomainSetting> UpdateAsync(string? domain, bool restrict, int actorId, CancellationToken ct)
    {
        var next = new CompanyEmailDomainSetting(NormalizeDomain(domain), restrict);
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct)
            : null;
        if (restrict)
        {
            var active = await db.Users.AsNoTracking().Where(u => u.IsActive)
                .Select(u => new { u.Id, u.Email }).ToListAsync(ct);
            var allowed = active.Where(u => Matches(u.Email, next.Domain)).Select(u => u.Id).ToList();
            if (!allowed.Contains(actorId) ||
                (await permissions.FilterByRolePermissionAsync(allowed, "users.manage", ct)).Count == 0)
                throw new SiteSettingsValidationException("EMAIL_DOMAIN_WOULD_LOCK_OUT", "domain",
                    "Your email and at least one active user manager's email must match this domain.");
        }

        var settings = await db.SiteSettings.FirstOrDefaultAsync(ct);
        if (settings == null)
        {
            settings = new SiteSettings { CreatedAt = DateTime.UtcNow };
            db.SiteSettings.Add(settings);
        }
        var previous = new CompanyEmailDomainSetting(settings.CompanyEmailDomain, settings.RestrictToCompanyEmailDomain);
        settings.CompanyEmailDomain = next.Domain;
        settings.RestrictToCompanyEmailDomain = next.Restrict;
        settings.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        if (transaction != null) await transaction.CommitAsync(ct);
        audit.Log(new AuditEvent
        {
            Action = "settings.company-email-domain",
            ResourceType = "SiteSettings",
            ResourceId = settings.Id.ToString(),
            Message = "Company email domain setting updated",
            OldValue = previous,
            NewValue = next,
        });
        return next;
    }

    private static string NormalizeDomain(string? value)
    {
        var domain = value?.Trim().ToLowerInvariant() ?? string.Empty;
        if (domain.Length > SiteSettings.MaxCompanyEmailDomainLength || !domain.Contains('.') ||
            Uri.CheckHostName(domain) != UriHostNameType.Dns ||
            domain.Split('.').Any(label => label.Length is 0 or > 63 || label[0] == '-' || label[^1] == '-' ||
                label.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')))
            throw new SiteSettingsValidationException("EMAIL_DOMAIN_INVALID", "domain",
                "Enter a domain such as nicon.vn without the @ sign.");
        return domain;
    }
}
