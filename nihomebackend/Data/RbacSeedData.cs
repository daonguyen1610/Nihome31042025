using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Data;

/// <summary>
/// Loads the RBAC defaults bundle (base catalog, business roles, role ×
/// permission patterns) from <c>Data/Rbac/rbac-defaults.json</c>. The file is
/// shipped as an embedded resource so the runtime image is self-contained.
/// Result is cached per-assembly load.
/// </summary>
public static class RbacSeedData
{
    private static readonly Lazy<Bundle> _default = new(() => LoadFromAssembly(typeof(RbacSeedData).Assembly));

    public static Bundle Default => _default.Value;

    /// <summary>Test hook: load a bundle from an arbitrary assembly.</summary>
    public static Bundle LoadFromAssembly(Assembly assembly)
    {
        var resource = assembly.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith(".rbac-defaults.json", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(
                "rbac-defaults.json embedded resource not found in assembly " + assembly.FullName);

        using var stream = assembly.GetManifestResourceStream(resource)!;
        var raw = JsonSerializer.Deserialize<Raw>(stream, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        }) ?? throw new InvalidOperationException("rbac-defaults.json is empty");

        var baseCatalog = (raw.BaseCatalog ?? [])
            .Select(e => new PermissionCatalog.Entry(
                e.Module,
                e.Action,
                $"rbac.perm.{e.Module}.{e.Action}"))
            .ToList();

        var businessRoles = (raw.BusinessRoles ?? [])
            .Select(r => new PermissionCatalog.BusinessRole(
                r.Code,
                r.Name,
                $"rbac.role.{r.Code}.label",
                $"rbac.role.{r.Code}.description",
                r.GroupCode,
                r.GrantsByDepartment))
            .ToList();

        var rolePermissions = (raw.RolePermissions ?? new())
            .ToDictionary(
                kv => kv.Key,
                kv => new RolePermissionDefaults(
                    kv.Value?.Patterns ?? [],
                    kv.Value?.Deny ?? [],
                    (kv.Value?.Departments ?? new()).ToDictionary(
                        d => d.Key,
                        d => new RolePermissionDefaults(d.Value?.Patterns ?? [], d.Value?.Deny ?? []),
                        StringComparer.OrdinalIgnoreCase)),
                StringComparer.OrdinalIgnoreCase);

        var roleGroups = (raw.RoleGroups ?? [])
            .Select(group => new RoleGroupDefaults(
                group.Code,
                group.LabelKey,
                group.SortOrder,
                group.Patterns ?? []))
            .ToList();

        return new Bundle(baseCatalog, businessRoles, rolePermissions, roleGroups);
    }

    public sealed record Bundle(
        IReadOnlyList<PermissionCatalog.Entry> BaseCatalog,
        IReadOnlyList<PermissionCatalog.BusinessRole> BusinessRoles,
        IReadOnlyDictionary<string, RolePermissionDefaults> RolePermissions,
        IReadOnlyList<RoleGroupDefaults> RoleGroups);

    /// <param name="Departments">For a role with GrantsByDepartment: the set for each department
    /// (role group code). <see cref="Patterns"/> is then unused.</param>
    public sealed record RolePermissionDefaults(
        IReadOnlyList<string> Patterns,
        IReadOnlyList<string> Deny,
        IReadOnlyDictionary<string, RolePermissionDefaults>? Departments = null);
    public sealed record RoleGroupDefaults(
        string Code,
        string LabelKey,
        int SortOrder,
        IReadOnlyList<string> Patterns);

    private sealed class Raw
    {
        [JsonPropertyName("baseCatalog")] public List<RawEntry>? BaseCatalog { get; set; }
        [JsonPropertyName("businessRoles")] public List<RawRole>? BusinessRoles { get; set; }
        [JsonPropertyName("rolePermissions")] public Dictionary<string, RawRolePerms>? RolePermissions { get; set; }
        [JsonPropertyName("roleGroups")] public List<RawRoleGroup>? RoleGroups { get; set; }
    }

    private sealed class RawEntry
    {
        public string Module { get; set; } = "";
        public string Action { get; set; } = "";
    }

    private sealed class RawRole
    {
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string? GroupCode { get; set; }
        public bool GrantsByDepartment { get; set; }
    }

    private sealed class RawRolePerms
    {
        public List<string>? Patterns { get; set; }
        public List<string>? Deny { get; set; }
        public Dictionary<string, RawRolePerms>? Departments { get; set; }
    }

    private sealed class RawRoleGroup
    {
        public string Code { get; set; } = "";
        public string LabelKey { get; set; } = "";
        public int SortOrder { get; set; }
        public List<string>? Patterns { get; set; }
    }
}
