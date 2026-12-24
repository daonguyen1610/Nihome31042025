using NihomeBackend.Models;

namespace NihomeBackend.Services;

internal static class PermitStartGate
{
    public static bool GatesStart(bool isRequired, bool hasRequired) => isRequired || !hasRequired;

    public static bool DatePassed(DateTime? expiresAt, DateOnly today) =>
        expiresAt is { } expiry && DateOnly.FromDateTime(expiry) < today;

    public static bool IsValid(PermitChecklistItem permit, DateOnly today) =>
        permit.Status == PermitStatus.Issued && !DatePassed(permit.ExpiresAt, today);
}
