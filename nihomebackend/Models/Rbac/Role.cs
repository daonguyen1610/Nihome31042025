using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.Rbac;

public class Role
{
    public const int MaxCodeLength = 50;

    public int Id { get; set; }

    [Required, MaxLength(MaxCodeLength)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(150)]
    public string? LabelKey { get; set; }

    [MaxLength(150)]
    public string? DescriptionKey { get; set; }

    public bool IsSystem { get; set; }

    public bool IsActive { get; set; } = true;

    public int? RoleGroupId { get; set; }
    public RoleGroup? RoleGroup { get; set; }

    /// <summary>
    /// Marks whether the role's initial NICON department group has been seeded.
    /// Once true, subsequent restarts preserve administrator reassignment or an
    /// intentional ungrouped state.
    /// </summary>
    public bool InitialGroupSeeded { get; set; }

    /// <summary>
    /// Marks whether RbacSeeder has already populated the initial permission
    /// set for this role. Once true, subsequent reboots will never re-seed —
    /// admin edits (including emptying the role) are preserved. SUPER_ADMIN
    /// is excluded from this rule and always force-synced.
    /// </summary>
    public bool InitialPermissionsSeeded { get; set; }

    /// <summary>
    /// The role carries one permission set per department (PRD v2 section 4: "Trưởng bộ phận" is one
    /// role tied to a department). Its grants have <see cref="RolePermission.RoleGroupId"/> set, and a
    /// user receives only the grants of their own department.
    /// </summary>
    public bool GrantsByDepartment { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
}
