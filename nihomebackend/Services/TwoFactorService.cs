using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services.Audit;
using QRCoder;

namespace NihomeBackend.Services;

public enum TwoFactorOutcome { Success, Expired, Invalid, Throttled, Locked, DomainNotAllowed }

public sealed record TwoFactorResult(TwoFactorOutcome Outcome, ApplicationUser? User = null,
    IReadOnlyList<string>? RecoveryCodes = null, int? RecoveryCodesLeft = null);

public sealed class TwoFactorService(
    AppDbContext db,
    PasswordService passwords,
    IPermissionService permissions,
    CompanyEmailRule companyEmail,
    RefreshTokenService refreshTokens,
    LoginThrottle throttle,
    IDataProtectionProvider protection,
    IAuditLogger audit,
    ILogger<TwoFactorService> logger)
{
    private const int FailureLimit = 100;
    private const int RecoveryCodeLength = 10;
    private readonly IDataProtector _secrets = protection.CreateProtector("TwoFactor.Secret.v1");
    private readonly ITimeLimitedDataProtector _challenges =
        protection.CreateProtector("TwoFactor.Challenge.v1").ToTimeLimitedDataProtector();

    private sealed record Challenge(int UserId, string? Secret, string Account);

    private static string Account(ApplicationUser user) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(user.PasswordHash + user.SecurityStamp)));

    private async Task<bool> IsRequiredAsync(int userId, bool requiredByAdmin, CancellationToken ct) =>
        requiredByAdmin || await permissions.HasAsync(userId, TwoFactorPermissions.Required, ct);

    // A disabled account keeps its role's requirement when a manager edits it.
    internal static Task<IReadOnlySet<int>> LockedAccountsAsync(AppDbContext db, IReadOnlyCollection<int> ids,
        CancellationToken ct = default) =>
        PermissionService.FilterByAssignedRoleAsync(db, ids, [TwoFactorPermissions.Required], activeOnly: false, ct);

    public async Task<bool> AllowsSessionAsync(int userId, string email, bool requiredByAdmin, bool enrolled,
        bool secondFactorPassed, CancellationToken ct) =>
        await companyEmail.AllowsAsync(email, ct) &&
        ((enrolled && secondFactorPassed) || !await IsRequiredAsync(userId, requiredByAdmin, ct));

    public async Task<TwoFactorChallengeResponse?> StartAsync(ApplicationUser user, CancellationToken ct)
    {
        if (!await IsRequiredAsync(user.Id, user.TwoFactorRequiredByAdmin, ct)) return null;

        var key = user.TotpSecret != null ? null : RandomNumberGenerator.GetBytes(20);
        var payload = new Challenge(user.Id, key == null ? null : Convert.ToBase64String(key), Account(user));
        var challenge = _challenges.Protect(JsonSerializer.Serialize(payload), TimeSpan.FromMinutes(10));
        if (key == null) return new("verify", challenge);

        var secret = Totp.Base32(key);
        var uri = $"otpauth://totp/Nicon:{Uri.EscapeDataString(user.Email)}?secret={secret}&issuer=Nicon";
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(uri, QRCodeGenerator.ECCLevel.Q);
        using var png = new PngByteQRCode(data);
        return new("setup", challenge, secret, "data:image/png;base64," + Convert.ToBase64String(png.GetGraphic(5)));
    }

    public async Task<TwoFactorResult> CompleteAsync(string challenge, string code, IPAddress? address, CancellationToken ct)
    {
        Challenge? payload;
        try
        {
            payload = JsonSerializer.Deserialize<Challenge>(_challenges.Unprotect(challenge));
        }
        catch (CryptographicException)
        {
            return new(TwoFactorOutcome.Expired);
        }
        if (payload == null) return new(TwoFactorOutcome.Expired);

        using var turn = await throttle.WaitForTurnAsync(payload.UserId, LoginThrottle.WholeAccount, ct);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == payload.UserId, ct);
        if (user == null || !user.IsActive || payload.Account != Account(user))
            return new(TwoFactorOutcome.Expired);
        if (!await companyEmail.AllowsAsync(user.Email, ct))
            return new(TwoFactorOutcome.DomainNotAllowed);
        if ((payload.Secret == null) != (user.TotpSecret != null) ||
            !await IsRequiredAsync(user.Id, user.TwoFactorRequiredByAdmin, ct))
            return new(TwoFactorOutcome.Expired);

        if (throttle.IsBlocked(user.Id, address) || throttle.IsBlocked(user.Id, LoginThrottle.WholeAccount))
        {
            AuditFailure(user.Id, AuditStatus.Denied, "too_many_failures");
            return new(TwoFactorOutcome.Throttled);
        }

        code = code.Replace(" ", "").Replace("-", "").ToUpperInvariant();
        long? step = null;
        int? codesLeft = null;
        if (payload.Secret != null)
        {
            step = Totp.Match(Convert.FromBase64String(payload.Secret), code, DateTimeOffset.UtcNow, null);
        }
        else if (code.Length == 6 && code.All(char.IsAsciiDigit))
        {
            if (user.TotpFailedCount >= FailureLimit) return new(TwoFactorOutcome.Locked);
            step = MatchAuthenticator(user, code);
        }
        else if (code.Length == RecoveryCodeLength)
        {
            codesLeft = UseRecoveryCode(user, code);
        }

        if (step == null && codesLeft == null)
        {
            throttle.RecordFailure(user.Id, address);
            throttle.RecordFailure(user.Id, LoginThrottle.WholeAccount);
            user.TotpFailedCount++;
            await db.SaveChangesAsync(ct);
            AuditFailure(user.Id, AuditStatus.Failure, "invalid_code");
            return new(payload.Secret == null && user.TotpFailedCount >= FailureLimit
                ? TwoFactorOutcome.Locked : TwoFactorOutcome.Invalid);
        }

        if (step != null) user.TotpLastStep = step;
        if (payload.Secret != null)
        {
            user.TotpSecret = _secrets.Protect(payload.Secret);
            user.TotpFailedCount = 0;
            var codes = CreateRecoveryCodes(user);
            await RotateStampAsync(user, ct);
            audit.Log("auth.two-factor.enroll", "User", user.Id.ToString(), "Two-factor authentication enabled");
            return new(TwoFactorOutcome.Success, user, codes);
        }

        // A recovery code grants access but cannot reactivate a locked authenticator.
        if (user.TotpFailedCount < FailureLimit) user.TotpFailedCount = 0;
        await db.SaveChangesAsync(ct);
        return new(TwoFactorOutcome.Success, user, RecoveryCodesLeft: codesLeft);
    }

    private long? MatchAuthenticator(ApplicationUser user, string code)
    {
        if (user.TotpSecret == null) return null;
        try
        {
            var key = Convert.FromBase64String(_secrets.Unprotect(user.TotpSecret));
            return Totp.Match(key, code, DateTimeOffset.UtcNow, user.TotpLastStep);
        }
        catch (CryptographicException)
        {
            logger.LogError("Cannot decrypt the authenticator key for user {UserId}. Restore the Data Protection key ring or reset two-factor authentication.", user.Id);
            return null;
        }
    }

    private string[] CreateRecoveryCodes(ApplicationUser user)
    {
        var codes = new string[10];
        var hashes = new string[codes.Length];
        for (var i = 0; i < codes.Length; i++)
        {
            var code = RandomNumberGenerator.GetString(Totp.Base32Alphabet, RecoveryCodeLength);
            hashes[i] = passwords.Hash(user, code);
            codes[i] = code.Insert(5, "-");
        }
        user.RecoveryCodeHashes = JsonSerializer.Serialize(hashes);
        return codes;
    }

    private int? UseRecoveryCode(ApplicationUser user, string code)
    {
        if (user.RecoveryCodeHashes == null) return null;
        var hashes = JsonSerializer.Deserialize<List<string>>(user.RecoveryCodeHashes);
        if (hashes == null) return null;
        var index = hashes.FindIndex(hash => passwords.VerifyHash(user, hash, code));
        if (index < 0) return null;
        hashes.RemoveAt(index);
        user.RecoveryCodeHashes = JsonSerializer.Serialize(hashes);
        return hashes.Count;
    }

    private void AuditFailure(int userId, string status, string reason) =>
        audit.Log(new AuditEvent
        {
            Action = "auth.two-factor",
            ResourceType = "User",
            ResourceId = userId.ToString(),
            Message = "Two-factor authentication failed",
            Status = status,
            FailureReason = reason,
        });

    public async Task<bool> SetRequiredAsync(int userId, int actorId, bool required, CancellationToken ct)
    {
        if (userId == actorId)
            throw new UserServiceException(UserServiceError.SelfActionNotAllowed,
                "Ask another user manager to change your two-factor setting.");

        using var turn = await throttle.WaitForTurnAsync(userId, LoginThrottle.WholeAccount, ct);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user == null) return false;
        if (!required && (await LockedAccountsAsync(db, [userId], ct)).Contains(userId))
            throw new UserServiceException(UserServiceError.TwoFactorLockedOn,
                "This account's role requires two-factor authentication.");

        var previous = new { required = user.TwoFactorRequiredByAdmin, enrolled = user.TotpSecret != null };
        user.TwoFactorRequiredByAdmin = required;
        if (!required) ClearEnrolment(user);
        await db.SaveChangesAsync(ct);
        audit.Log(new AuditEvent
        {
            Action = "users.two-factor.setting",
            ResourceType = "User",
            ResourceId = userId.ToString(),
            Message = "Two-factor requirement updated",
            OldValue = previous,
            NewValue = new { required, enrolled = user.TotpSecret != null },
        });
        return true;
    }

    public async Task<bool> ResetAsync(int userId, int actorId, CancellationToken ct)
    {
        if (userId == actorId)
            throw new UserServiceException(UserServiceError.SelfActionNotAllowed,
                "You cannot reset your own two-factor. Ask another user manager.");

        using var turn = await throttle.WaitForTurnAsync(userId, LoginThrottle.WholeAccount, ct);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user == null) return false;

        ClearEnrolment(user);
        await RotateStampAsync(user, ct);
        audit.Log("users.two-factor.reset", "User", userId.ToString(), "Two-factor authentication reset");
        return true;
    }

    private static void ClearEnrolment(ApplicationUser user)
    {
        user.TotpSecret = null;
        user.TotpLastStep = null;
        user.TotpFailedCount = 0;
        user.RecoveryCodeHashes = null;
    }

    private async Task RotateStampAsync(ApplicationUser user, CancellationToken ct)
    {
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync(ct);
        await refreshTokens.RevokeAllForUserAsync(user.Id);
    }

    public static async Task ValidateSessionAsync(TokenValidatedContext context)
    {
        var principal = context.Principal;
        if (principal == null || !int.TryParse(principal.FindFirstValue("uid"), out var userId)) return;

        var services = context.HttpContext.RequestServices;
        var ct = context.HttpContext.RequestAborted;
        var user = await services.GetRequiredService<AppDbContext>().Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.SecurityStamp, u.Email, u.TwoFactorRequiredByAdmin, Enrolled = u.TotpSecret != null })
            .SingleOrDefaultAsync(ct);
        if (user == null) return;

        var passed = principal.HasClaim("amr", "mfa") ||
            (JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.TryGetValue("amr", out var mapped) &&
                principal.HasClaim(mapped, "mfa"));
        if (user.SecurityStamp != principal.FindFirstValue("stamp") ||
            !await services.GetRequiredService<TwoFactorService>().AllowsSessionAsync(
                userId, user.Email, user.TwoFactorRequiredByAdmin, user.Enrolled, passed, ct))
            context.Fail("The session is no longer valid.");
    }
}
