namespace NihomeBackend.Models;

public enum PaymentDemandKind
{
    Notice = 0,
    Letter = 1,
}

/// <summary>Payment notice or official letter for one overdue milestone, kept as it was created.</summary>
public class PaymentDemandDocument
{
    public int Id { get; set; }
    public int ContractPaymentMilestoneId { get; set; }
    public ContractPaymentMilestone Milestone { get; set; } = null!;
    public PaymentDemandKind Kind { get; set; }
    public DateTime DueDate { get; set; }
    public string FileName { get; set; } = string.Empty;
    public byte[] Content { get; set; } = [];
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Day the accountant sent it to the customer; the system never sends it.</summary>
    public DateTime? SentDate { get; set; }
    public int? SentByUserId { get; set; }
}

/// <summary>A Word template ADMIN uploaded; without a row the NICON form shipped with the app is used.</summary>
public class PaymentDemandTemplate
{
    public PaymentDemandKind Kind { get; set; }
    public string FileName { get; set; } = string.Empty;
    public byte[] Content { get; set; } = [];
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? UpdatedByUserId { get; set; }
}
