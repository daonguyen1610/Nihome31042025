using ClosedXML.Excel;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Tests.Services;

public sealed class AccountingExportTests
{
    private static AccountingVoucher Voucher(bool receipt, string number, decimal amount) => new(receipt,
        new DateOnly(2026, 8, 5), number, receipt ? "Thu" : "Chi", "=Công ty A", "0312345678", "HD-01", null,
        "DA-01", "Nhà xưởng", "Diễn giải", amount, "VND", 1m, amount);

    [Fact]
    public void Build_PutsEachKindOnItsSheet_InTheChosenColumns()
    {
        var layout = new AccountingLayout([new("Số CT", "VoucherNumber"), new("Đối tượng", "Counterparty")],
            [new("Tiền", "AmountVnd"), new("TK nợ", "Blank"), new("Ngày", "Date")]);

        var file = AccountingExport.Build(layout, [Voucher(true, "PT-01", 10m), Voucher(false, "PC-01", -20m)]);

        using var workbook = new XLWorkbook(new MemoryStream(file));
        var receipts = workbook.Worksheet("Phieu thu");
        Assert.Equal("Số CT", receipts.Cell(1, 1).GetString());
        Assert.Equal("PT-01", receipts.Cell(2, 1).GetString());
        Assert.False(receipts.Cell(2, 2).HasFormula);
        Assert.Equal("=Công ty A", receipts.Cell(2, 2).GetString());
        Assert.Equal(2, receipts.LastRowUsed()!.RowNumber());
        var payments = workbook.Worksheet("Phieu chi");
        Assert.Equal(-20m, payments.Cell(2, 1).GetValue<decimal>());
        Assert.True(payments.Cell(2, 2).IsEmpty());
        Assert.Equal(new DateTime(2026, 8, 5), payments.Cell(2, 3).GetDateTime());
    }

    [Theory]
    [InlineData("", "Date")]
    [InlineData("Ngày", "Password")]
    public void Validate_RefusesANamelessOrUnknownColumn(string name, string field)
    {
        var good = new List<AccountingColumn> { new("Ngày", "Date") };

        var error = Assert.Throws<FinanceOperationException>(
            () => AccountingExport.Validate(new AccountingLayout(good, [new(name, field)])));

        Assert.Equal("ACCOUNTING_LAYOUT_INVALID", error.Code);
    }

    [Fact]
    public void Validate_RefusesNoColumnsAndRepeatedNames_AndTrims()
    {
        var good = new List<AccountingColumn> { new(" Ngày ", "Date") };
        Assert.Equal("Ngày", AccountingExport.Validate(new AccountingLayout(good, good)).Receipt.Single().Name);
        Assert.Throws<FinanceOperationException>(() => AccountingExport.Validate(new AccountingLayout([], good)));
        Assert.Throws<FinanceOperationException>(() => AccountingExport.Validate(
            new AccountingLayout([new("Ngày", "Date"), new("ngày", "Amount")], good)));
    }
}
