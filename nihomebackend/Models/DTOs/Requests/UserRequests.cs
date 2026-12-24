using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class UpdateTwoFactorRequest
{
    public required bool Required { get; set; }
}

public class CreateUserRequest
{
    [Required, StringLength(20, MinimumLength = 8)]
    [RegularExpression(@"^[\d\+\-\s]+$", ErrorMessage = "Invalid phone number format")]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required, StringLength(150, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(150)]
    public string Email { get; set; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 6)]
    public string Password { get; set; } = string.Empty;

    [Required]
    public string Role { get; set; } = string.Empty;

    /// <summary>Required for a department role (Trưởng bộ phận): the department the person heads.</summary>
    public int? DepartmentId { get; set; }
}

public class UpdateUserRequest
{
    [StringLength(150, MinimumLength = 2)]
    public string? FullName { get; set; }

    [EmailAddress, StringLength(150, MinimumLength = 5)]
    public string? Email { get; set; }

    public string? Role { get; set; }

    /// <summary>For a department role (Trưởng bộ phận): the department the person heads.</summary>
    public int? DepartmentId { get; set; }

    public bool? IsActive { get; set; }
}
