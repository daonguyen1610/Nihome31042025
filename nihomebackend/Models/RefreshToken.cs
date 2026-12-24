using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models;

public class RefreshToken
{
    public int Id { get; set; }

    public string Token { get; set; } = string.Empty;

    [MaxLength(32)]
    public string? SecurityStamp { get; set; }
    public bool SecondFactorPassed { get; set; }

    public DateTime ExpiresAt { get; set; }

    public bool IsRevoked { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int UserId { get; set; }

    public ApplicationUser User { get; set; } = null!;
}
