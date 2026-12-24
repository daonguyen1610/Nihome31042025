namespace NihomeBackend.Models;

public sealed class ContractReceipt : IConcurrencyTracked
{
    public int Id { get; set; }
    public int ContractPaymentMilestoneId { get; set; }
    public ContractPaymentMilestone Milestone { get; set; } = null!;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public decimal ExchangeRateToVnd { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string? Note { get; set; }
    public bool IsUnverified { get; set; }
    public int? RecordedByUserId { get; set; }
    public DateTime RecordedAt { get; set; }
    public int? VerifiedByUserId { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public DateOnly? ReversedOn { get; set; }
    public int? ReversedByUserId { get; set; }
    public DateTime? ReversedAt { get; set; }
    public string? ReversalReason { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class ProjectCashOpening : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public DateOnly BalanceDate { get; set; }
    public decimal AmountVnd { get; set; }
    public string Note { get; set; } = string.Empty;
    public int RecordedByUserId { get; set; }
    public DateTime RecordedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
