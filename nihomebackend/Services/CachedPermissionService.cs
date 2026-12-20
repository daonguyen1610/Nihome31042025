using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>
/// Keeps each user's resolved permission set in memory. Every <c>[RequirePermission]</c> request
/// resolves it, which costs 3 to 5 SQL queries uncached. <see cref="PermissionCacheStamp"/> evicts
/// every entry when a saved row can change the result.
/// </summary>
public sealed class CachedPermissionService(
    IPermissionService inner, IMemoryCache cache, Func<CancellationToken>? staleToken = null) : IPermissionService
{
    // Bounds the staleness when another process (an overlapping IIS recycle) changed the data.
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);

    public Task<IReadOnlySet<string>> GetForUserAsync(int userId, CancellationToken ct = default) =>
        userId <= 0 ? inner.GetForUserAsync(userId, ct) : GetCachedAsync(userId, ct);

    public async Task<bool> HasAsync(int userId, string permissionCode, CancellationToken ct = default)
    {
        if (userId <= 0 || string.IsNullOrWhiteSpace(permissionCode)) return false;
        return (await GetForUserAsync(userId, ct)).Contains(permissionCode.Trim());
    }

    public Task<IReadOnlySet<int>> FilterByRolePermissionAsync(IReadOnlyCollection<int> userIds,
        string permissionCode, CancellationToken ct = default) =>
        inner.FilterByRolePermissionAsync(userIds, permissionCode, ct);

    public Task<IReadOnlySet<int>> FilterByRolePermissionsAsync(IReadOnlyCollection<int> userIds,
        IReadOnlyCollection<string> permissionCodes, CancellationToken ct = default) =>
        inner.FilterByRolePermissionsAsync(userIds, permissionCodes, ct);

    public Task<IReadOnlySet<int>> FilterByApproverRuleAsync(IReadOnlyCollection<int> userIds, ApproverRule rule,
        IReadOnlyCollection<string> recordPermissions, CancellationToken ct = default) =>
        inner.FilterByApproverRuleAsync(userIds, rule, recordPermissions, ct);

    private async Task<IReadOnlySet<string>> GetCachedAsync(int userId, CancellationToken ct)
    {
        var key = (nameof(CachedPermissionService), userId);
        if (cache.TryGetValue(key, out IReadOnlySet<string>? hit) && hit is not null) return hit;

        // Read before loading: a change saved during the load then evicts the entry stored below.
        var stale = staleToken?.Invoke() ?? PermissionCacheStamp.Token;
        var granted = await inner.GetForUserAsync(userId, ct);

        using var entry = cache.CreateEntry(key);
        entry.Value = granted;
        entry.AbsoluteExpirationRelativeToNow = Ttl;
        entry.AddExpirationToken(new CancellationChangeToken(stale));
        return granted;
    }
}
