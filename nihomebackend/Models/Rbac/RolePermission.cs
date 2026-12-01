namespace NihomeBackend.Models.Rbac;

public class RolePermission
{
    public int Id { get; set; }
    public int RoleId { get; set; }
    public int PermissionId { get; set; }

    /// <summary>
    /// Null for an ordinary grant. Set on a role with <see cref="Role.GrantsByDepartment"/>: the grant
    /// applies only to users of this department.
    /// </summary>
    public int? RoleGroupId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Role Role { get; set; } = null!;
    public Permission Permission { get; set; } = null!;
    public RoleGroup? RoleGroup { get; set; }
}
