using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class ProposeHseFineRequest
{
    public int ContractId { get; set; }
    [MaxLength(2000)] public string? PenaltyClause { get; set; }
    [MaxLength(2000)] public string? DeductionClause { get; set; }
    public decimal MaximumAmount { get; set; }
    public decimal Amount { get; set; }
    public long EvidenceDocumentId { get; set; }
}

public sealed class HseFineActionRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }
    public int? CollectionId { get; set; }
    public int? ApproverUserId { get; set; }
    public bool? Approved { get; set; }
    [MaxLength(2000)] public string? Reason { get; set; }
    public DateOnly? NotifiedOn { get; set; }
    public DateOnly? ReplyDueOn { get; set; }
    public long? DocumentId { get; set; }
    public decimal? Amount { get; set; }
    public DateOnly? BookedOn { get; set; }
    [MaxLength(100)] public string? Reference { get; set; }
    public decimal? ExchangeRateToVnd { get; set; }
}
