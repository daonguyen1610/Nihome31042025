using System.ComponentModel.DataAnnotations;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Models;

public class ApplicationUser
{
    public int Id { get; set; }

    [Required, MaxLength(20)]
    public string PhoneNumber { get; set; } = string.Empty;

    [MaxLength(150)]
    public string? FullName { get; set; }

    [Required, EmailAddress, MaxLength(150)]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string PasswordHash { get; set; } = string.Empty;

    // null follows the role permission; true or false is the choice of a user manager.
    public bool? TwoFactorRequiredByAdmin { get; set; }
    public string? TotpSecret { get; set; }
    public long? TotpLastStep { get; set; }
    public int TotpFailedCount { get; set; }
    public string? RecoveryCodeHashes { get; set; }

    [MaxLength(32)]
    public string? SecurityStamp { get; set; }

    [Required]
    public UserRole Role { get; set; } = UserRole.USER;

    // RBAC FK — when set, takes precedence over the legacy enum for permission
    // resolution. Nullable so existing seed/integration flows that only set the
    // enum continue to work; PermissionService falls back to the system role
    // whose Code matches the enum value.
    public int? RoleEntityId { get; set; }
    public Role? RoleEntity { get; set; }

    // The person's department. A role that belongs to a department sets it (AppDbContext keeps
    // them in step); roles without one, such as BGD or ADMIN, keep the department chosen here.
    public int? DepartmentRoleGroupId { get; set; }
    public RoleGroup? Department { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>The language the user last read the app in; null is Vietnamese.</summary>
    [MaxLength(5)]
    public string? Language { get; set; }

    [MaxLength(500)]
    public string? AvatarUrl { get; set; }

    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
    public ICollection<UserDocument> Documents { get; set; } = new List<UserDocument>();
}
