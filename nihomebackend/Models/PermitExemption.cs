namespace NihomeBackend.Models;

public enum PermitExemptionStatus { Pending, Approved, Rejected, Revoked, Superseded }

public sealed class PermitExemption : IConcurrencyTracked
{
    public int Id { get; set; }
    public int PermitChecklistItemId { get; set; }
    public PermitChecklistItem PermitChecklistItem { get; set; } = null!;
    public PermitExemptionStatus Status { get; set; } = PermitExemptionStatus.Pending;
    public string Reason { get; set; } = string.Empty;
    public int RequestedByUserId { get; set; }
    public ApplicationUser RequestedByUser { get; set; } = null!;
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
    public int? DecidedByUserId { get; set; }
    public ApplicationUser? DecidedByUser { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public int? RevokedByUserId { get; set; }
    public ApplicationUser? RevokedByUser { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokeNote { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
