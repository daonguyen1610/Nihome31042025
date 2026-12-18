namespace NihomeBackend.Models.Rbac;

/// <summary>
/// Who may approve a workflow step: roles and role groups ADMIN named on the step.
/// A role entry is <c>ROLE_CODE</c> (any department) or <c>ROLE_CODE:GROUP_CODE</c>, for a role
/// whose grants are kept per department (<see cref="Role.GrantsByDepartment"/>). A group entry is a
/// role group code. Codes never change after creation, so they are what a step stores.
/// </summary>
public sealed record ApproverRule(IReadOnlyList<string> Roles, IReadOnlyList<string> RoleGroups)
{
    public const char DepartmentSeparator = ':';

    public static readonly ApproverRule None = new([], []);

    public bool IsEmpty => Roles.Count == 0 && RoleGroups.Count == 0;

    /// <summary>The same people for the same key, whatever the order or case of the entries.</summary>
    public string Key => string.Join(KeyEntrySeparator, Roles.Select(Normalize).Order(StringComparer.Ordinal)) + KeyGroupSeparator +
                         string.Join(KeyEntrySeparator, RoleGroups.Select(Normalize).Order(StringComparer.Ordinal));

    private const char KeyGroupSeparator = '#';
    private const char KeyEntrySeparator = '|';

    /// <summary>
    /// The rule a stored step key stands for. A key without roles (empty, or a person tagged by
    /// name before steps named roles) gives null: only the permissions that open the record apply.
    /// </summary>
    public static ApproverRule? FromKey(string? key)
    {
        var at = key?.IndexOf(KeyGroupSeparator) ?? -1;
        return at < 0 ? null : new ApproverRule(Split(key![..at]), Split(key[(at + 1)..]));
    }

    private static string[] Split(string part) => part.Split(KeyEntrySeparator, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Splits a role entry into its role code and, when present, its department group code.</summary>
    public static (string RoleCode, string? GroupCode) SplitRole(string entry)
    {
        var at = entry.IndexOf(DepartmentSeparator);
        return at < 0 ? (entry.Trim(), null) : (entry[..at].Trim(), entry[(at + 1)..].Trim());
    }

    public static string RoleEntry(string roleCode, string? groupCode) =>
        string.IsNullOrWhiteSpace(groupCode) ? roleCode : roleCode + DepartmentSeparator + groupCode;

    private static string Normalize(string value) => value.Trim().ToUpperInvariant();
}
