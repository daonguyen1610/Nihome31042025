using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class CreateApprovalDelegationRequest
{
    /// <summary>The person who is away. Empty means the caller; only an administrator names someone else.</summary>
    public int? DelegatorUserId { get; set; }

    [Range(1, int.MaxValue)]
    public int DelegateUserId { get; set; }

    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }

    /// <summary>Approval sources the delegate may decide. Empty means all of them.</summary>
    public List<string> Sources { get; set; } = new();

    [StringLength(500)]
    public string? Reason { get; set; }
}
