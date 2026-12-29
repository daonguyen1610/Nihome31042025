namespace NihomeBackend.Models.DTOs.Responses;

public sealed record ContractReceiptResponse(int Id, int ContractPaymentMilestoneId, decimal Amount, string Currency,
    decimal ExchangeRateToVnd, DateOnly ReceivedOn, string Reference, string? Note, bool IsUnverified,
    int? RecordedByUserId, DateTime RecordedAt, int? VerifiedByUserId, DateTime? VerifiedAt,
    DateOnly? ReversedOn, int? ReversedByUserId, DateTime? ReversedAt, string? ReversalReason, string RowVersion);

public sealed record CashOpeningResponse(DateOnly BalanceDate, decimal AmountVnd, string Note,
    int RecordedByUserId, DateTime RecordedAt, string RowVersion);

public sealed record CashFlowTotals(decimal? Opening, decimal In, decimal UnverifiedIn, decimal Out,
    decimal? Closing, bool HasTransactions);

public sealed record CashFlowProject(int ProjectId, string ProjectCode, string ProjectName, DateOnly? BalanceDate,
    CashFlowTotals Totals);

public sealed record CashFlowMonth(int Month, CashFlowTotals Totals);

public sealed record CashFlowTransaction(DateOnly Date, string Kind, decimal Amount, string Currency,
    decimal ExchangeRateToVnd, decimal AmountVnd, string Counterparty, int ContractId, string ContractNumber,
    int SourceId, string SourceCode, bool Unverified, bool CountedInBalance);

public sealed record AccountingColumn(string Name, string Field);

public sealed record AccountingLayout(List<AccountingColumn> Receipt, List<AccountingColumn> Payment);

public sealed record AccountingVoucher(bool IsReceipt, DateOnly Date, string VoucherNumber, string Kind,
    string Counterparty, string? TaxCode, string ContractNumber, string? InvoiceNumber, string ProjectCode,
    string ProjectName, string Description, decimal Amount, string Currency, decimal ExchangeRate, decimal AmountVnd);

public sealed record CashFlowReport(CashFlowProject Project, int Year, CashOpeningResponse? OpeningBalance,
    List<CashFlowMonth> Months, List<CashFlowTransaction> Transactions);
