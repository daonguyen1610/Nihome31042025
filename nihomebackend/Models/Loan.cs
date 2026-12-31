namespace NihomeBackend.Models;

public enum LoanMethod
{
    PerDrawdown,
    CreditLine,
}

public enum LoanStatus
{
    Active,
    Settled,
    Cancelled,
}

/// <summary>007-finance FR-075: a loan contract of the company. Nothing here is ever deleted.</summary>
public class LoanContract : IConcurrencyTracked
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    public string NormalizedNumber { get; set; } = "";
    public string Lender { get; set; } = "";
    public string NormalizedLender { get; set; } = "";
    public DateOnly SignedOn { get; set; }
    public LoanMethod Method { get; set; }
    /// <summary>The amount lent (per drawdown) or the credit limit (credit line).</summary>
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "VND";
    public string Purpose { get; set; } = "";
    public DateOnly ExpiresOn { get; set; }
    public string? InterestTerms { get; set; }
    public string? Collateral { get; set; }
    public string? Note { get; set; }
    public int? FollowerUserId { get; set; }
    public LoanStatus Status { get; set; } = LoanStatus.Active;
    public DateOnly? SettledOn { get; set; }
    public string? CancelReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int UpdatedByUserId { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<LoanDrawdown> Drawdowns { get; set; } = [];
    public List<LoanFile> Files { get; set; } = [];
    public List<LoanHistory> History { get; set; } = [];
}

/// <summary>FR-076: one receipt of money under a loan contract.</summary>
public class LoanDrawdown
{
    public int Id { get; set; }
    public int LoanContractId { get; set; }
    public string Number { get; set; } = "";
    public string NormalizedNumber { get; set; } = "";
    public DateOnly ReceivedOn { get; set; }
    public decimal Amount { get; set; }
    public DateOnly MaturesOn { get; set; }
    public string? RateText { get; set; }
    /// <summary>Principal repaid before Nihome tracked the drawdown.</summary>
    public decimal OpeningPrincipalPaid { get; set; }
    public string? OpeningNote { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
    public List<LoanScheduleLine> Schedule { get; set; } = [];
    public List<LoanRepayment> Repayments { get; set; } = [];
}

/// <summary>FR-077: one due date of the schedule the bank announced.</summary>
public class LoanScheduleLine
{
    public int Id { get; set; }
    public int LoanDrawdownId { get; set; }
    public DateOnly DueOn { get; set; }
    public decimal Principal { get; set; }
    public decimal Interest { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
}

/// <summary>FR-078: a repayment. It is reversed, never edited.</summary>
public class LoanRepayment
{
    public int Id { get; set; }
    public int LoanDrawdownId { get; set; }
    public DateOnly PaidOn { get; set; }
    public decimal Principal { get; set; }
    public decimal Interest { get; set; }
    public string BankReference { get; set; } = "";
    public DateOnly? ReversedOn { get; set; }
    public string? ReversalReason { get; set; }
    public int? ReversedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
}

public class LoanFile
{
    public int Id { get; set; }
    public int LoanContractId { get; set; }
    public int? LoanDrawdownId { get; set; }
    public string FileName { get; set; } = "";
    public string Path { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long Size { get; set; }
    public DateTime? RemovedAt { get; set; }
    public int? RemovedByUserId { get; set; }
    public string? RemoveReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
}

public class LoanHistory
{
    public int Id { get; set; }
    public int LoanContractId { get; set; }
    public string Action { get; set; } = "";
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
    public string? Reason { get; set; }
    public int ActorUserId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}
