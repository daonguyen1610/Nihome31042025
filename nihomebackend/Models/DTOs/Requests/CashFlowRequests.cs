namespace NihomeBackend.Models.DTOs.Requests;

public sealed record RecordReceiptRequest(int ContractPaymentMilestoneId, decimal Amount, DateOnly ReceivedOn,
    string? Reference, decimal? ExchangeRateToVnd = null, string? Note = null);

public sealed record VerifyReceiptRequest(string? Reference, string? RowVersion);

public sealed record CashReversalRequest(DateOnly ReversedOn, string? Reason, string? RowVersion);

public sealed record CashOpeningRequest(DateOnly BalanceDate, decimal? AmountVnd, string? Note, string? RowVersion = null);
