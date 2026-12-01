namespace NihomeBackend.Models.Rbac;

/// <summary>
/// A role named in an approval step or an approver list. A department role (Trưởng bộ phận) needs
/// the department too, written <c>DEPT_HEAD:PROCUREMENT</c>; any other role is its plain code, so
/// stored steps such as <c>BGD</c> keep their meaning.
/// </summary>
public readonly record struct RoleReference(string RoleCode, string? DepartmentCode)
{
    public const char Separator = ':';

    public static RoleReference Parse(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        var at = text.IndexOf(Separator);
        return at < 0
            ? new RoleReference(text, null)
            : new RoleReference(text[..at].Trim(), text[(at + 1)..].Trim() is { Length: > 0 } group ? group : null);
    }

    public static string Format(string roleCode, string? departmentCode) =>
        string.IsNullOrWhiteSpace(departmentCode) ? roleCode : $"{roleCode}{Separator}{departmentCode}";

    /// <summary>A user with this role and, for a department role, of this department.</summary>
    public bool Matches(string? roleCode, string? departmentCode) =>
        string.Equals(roleCode, RoleCode, StringComparison.OrdinalIgnoreCase) &&
        (DepartmentCode is null || string.Equals(departmentCode, DepartmentCode, StringComparison.OrdinalIgnoreCase));

    public override string ToString() => Format(RoleCode, DepartmentCode);
}
