namespace NihomeBackend.Models.DTOs.Responses;

public class PermissionResponse
{
    public int Id { get; set; }
    public string Module { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? DescriptionKey { get; set; }
}

public class RoleResponse
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? LabelKey { get; set; }
    public string? DescriptionKey { get; set; }
    public bool IsSystem { get; set; }
    public bool IsActive { get; set; }
    public int UserCount { get; set; }
    public int PermissionCount { get; set; }
    public int? RoleGroupId { get; set; }
    public string? RoleGroupCode { get; set; }
    public string? RoleGroupLabelKey { get; set; }
    /// <summary>The role keeps one permission set per department (DEPT_HEAD).</summary>
    public bool GrantsByDepartment { get; set; }
    /// <summary>For a role with GrantsByDepartment: users per department (role group id).</summary>
    public Dictionary<int, int> DepartmentUserCounts { get; set; } = [];
}

public class RoleGroupOptionResponse
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string LabelKey { get; set; } = string.Empty;
}

public class RoleGroupResponse
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string LabelKey { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public int RoleCount { get; set; }
    public Dictionary<string, string> Names { get; set; } = [];
    public List<string> BaselinePermissions { get; set; } = [];
}

public class RolePermissionsResponse
{
    public RoleResponse Role { get; set; } = new();
    public List<string> Permissions { get; set; } = [];
    /// <summary>The department these permissions apply to, for a role with GrantsByDepartment.</summary>
    public int? RoleGroupId { get; set; }
}

public class MePermissionsResponse
{
    public string Role { get; set; } = string.Empty;
    public int? RoleId { get; set; }
    public List<string> Permissions { get; set; } = [];
}
