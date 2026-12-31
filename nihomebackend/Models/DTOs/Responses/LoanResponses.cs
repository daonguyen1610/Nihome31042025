namespace NihomeBackend.Models.DTOs.Responses;

public sealed record LoanRow(int Id, string Number, string Lender, DateOnly SignedOn, string Method,
    decimal Amount, string Currency, DateOnly ExpiresOn, string Status, string? FollowerName,
    decimal Received, decimal PrincipalPaid, decimal Outstanding, decimal Available, bool OverLimit,
    decimal Overdue, decimal DueSoon, DateOnly? NextDueOn, decimal NextDueAmount);

/// <summary>Company totals in VND at the rate ADMIN set (007 FR-077).</summary>
public sealed record LoanTotals(decimal OutstandingVnd, decimal DueSoonVnd, decimal OverdueVnd, decimal UsdVndRate);

public sealed record LoanListResponse(List<LoanRow> Items, decimal OutstandingVnd, decimal DueSoonVnd,
    decimal OverdueVnd, decimal UsdVndRate);

public sealed record LoanScheduleLineResponse(DateOnly DueOn, decimal Principal, decimal Interest);

public sealed record LoanRepaymentResponse(int Id, DateOnly PaidOn, decimal Principal, decimal Interest,
    string BankReference, DateOnly? ReversedOn, string? ReversalReason);

public sealed record LoanDrawdownResponse(int Id, string Number, DateOnly ReceivedOn, decimal Amount,
    DateOnly MaturesOn, string? RateText, decimal OpeningPrincipalPaid, string? OpeningNote, bool Cancelled,
    string? CancelReason, decimal PrincipalPaid, decimal InterestPaid, decimal Outstanding, decimal Unscheduled,
    decimal ScheduledInterest, decimal OverduePrincipal, decimal OverdueInterest, decimal DueSoon,
    LoanScheduleLineResponse? NextDue, List<LoanScheduleLineResponse> Schedule,
    List<LoanRepaymentResponse> Repayments);

public sealed record LoanFileResponse(int Id, int? DrawdownId, string FileName, long Size, DateTime CreatedAt);

public sealed record LoanDetail(LoanRow Loan, string Purpose, string? InterestTerms, string? Collateral,
    string? Note, int? FollowerUserId, DateOnly? SettledOn, string? CancelReason, string RowVersion,
    List<LoanDrawdownResponse> Drawdowns, List<LoanFileResponse> Files);

public sealed record LoanWriteResult(LoanDetail Loan, string? Warning);

public sealed record LoanHistoryRow(int Id, string Action, string? BeforeJson, string? AfterJson,
    string? Reason, string ActorName, DateTime At, string? BeforeFollowerName, string? AfterFollowerName);
