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

    /// <summary>Sources the delegate may act on. Empty means every approval; complaint handling must be named.</summary>
    public List<string> Sources { get; set; } = new();

    [StringLength(500)]
    public string? Reason { get; set; }
}
