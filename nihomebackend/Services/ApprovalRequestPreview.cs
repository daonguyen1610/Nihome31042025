using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

internal sealed class ApprovalRequestPreview(IDataProtector protector)
{
    // Keep the CM schedule claim names so previews issued before deployment remain valid.
    private sealed record Claim(int BaselineId, int Actor, string RowVersion, string Hash, DateTime ExpiresAt);

    private static string Hash(ApprovalEmail? row) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
            row is null ? null : new { row.ToUserId, row.ToEmail, row.CcEmailsJson, row.Subject, row.Body }))));

    public ProjectScheduleEmailPreviewResponse Create(int id, int actor, byte[] version, ApprovalEmail? row)
    {
        var claim = new Claim(id, actor, CrmConcurrency.Encode(version), Hash(row), DateTime.UtcNow.AddMinutes(15));
        List<ProjectScheduleEmailPreview> emails = row == null ? [] :
            [new(row.ToUserId, row.ToEmail, row.Subject, row.Body, JsonSerializer.Deserialize<List<string>>(row.CcEmailsJson))];
        return new(protector.Protect(JsonSerializer.Serialize(claim)), emails, row != null);
    }

    public bool Matches(string? token, int id, int actor, byte[] version, ApprovalEmail? row)
    {
        if (string.IsNullOrWhiteSpace(token)) return false;
        Claim? claim;
        try { claim = JsonSerializer.Deserialize<Claim>(protector.Unprotect(token)); }
        catch (Exception ex) when (ex is CryptographicException or JsonException or ArgumentException) { return false; }
        return claim != null && claim.BaselineId == id && claim.Actor == actor
            && claim.RowVersion == CrmConcurrency.Encode(version) && claim.Hash == Hash(row) && claim.ExpiresAt >= DateTime.UtcNow;
    }
}
