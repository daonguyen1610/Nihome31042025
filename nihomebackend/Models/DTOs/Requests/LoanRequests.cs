namespace NihomeBackend.Models.DTOs.Requests;

public sealed record UpsertLoanRequest(string? Number, string? Lender, DateOnly? SignedOn, string? Method,
    decimal? Amount, string? Currency, string? Purpose, DateOnly? ExpiresOn, string? InterestTerms,
    string? Collateral, string? Note, int? FollowerUserId, string? Reason, string? RowVersion);

public sealed record LoanActionRequest(string? Reason, DateOnly? SettledOn, string? RowVersion);

public sealed record UpsertLoanDrawdownRequest(string? Number, DateOnly? ReceivedOn, decimal? Amount,
    DateOnly? MaturesOn, string? RateText, decimal? OpeningPrincipalPaid, string? OpeningNote,
    string? Reason, string? RowVersion);

public sealed record LoanScheduleLineRequest(DateOnly DueOn, decimal Principal, decimal Interest);

public sealed record LoanScheduleRequest(List<LoanScheduleLineRequest>? Lines, string? Reason, string? RowVersion);

public sealed record LoanRepaymentRequest(DateOnly? PaidOn, decimal Principal, decimal Interest,
    string? BankReference, string? RowVersion);
