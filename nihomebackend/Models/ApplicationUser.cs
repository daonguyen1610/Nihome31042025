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

    [MaxLength(500)]
    public string? AvatarUrl { get; set; }

    /// <summary>
    /// The language the person last read the app in (vi, en, zh or ja), saved from the language the client sends. Emails to
    /// this person are written in it; a person who never changed it reads Vietnamese (issue #680).
    /// </summary>
    [MaxLength(5)]
    public string EmailLanguage { get; set; } = "vi";

    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
    public ICollection<UserDocument> Documents { get; set; } = new List<UserDocument>();
}
