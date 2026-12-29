using ClosedXML.Excel;
using FluentAssertions;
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
        receipts.Cell(1, 1).GetString().Should().Be("Số CT");
        receipts.Cell(2, 1).GetString().Should().Be("PT-01");
        receipts.Cell(2, 2).HasFormula.Should().BeFalse();
        receipts.Cell(2, 2).GetString().Should().Be("=Công ty A");
        receipts.LastRowUsed()!.RowNumber().Should().Be(2);
        var payments = workbook.Worksheet("Phieu chi");
        payments.Cell(2, 1).GetValue<decimal>().Should().Be(-20m);
        payments.Cell(2, 2).IsEmpty().Should().BeTrue();
        payments.Cell(2, 3).GetDateTime().Should().Be(new DateTime(2026, 8, 5));
    }

    [Theory]
    [InlineData("", "Date")]
    [InlineData("Ngày", "Password")]
    public void Validate_RefusesANamelessOrUnknownColumn(string name, string field)
    {
        var good = new List<AccountingColumn> { new("Ngày", "Date") };

        var act = () => AccountingExport.Validate(new AccountingLayout(good, [new(name, field)]));

        act.Should().Throw<FinanceOperationException>().Which.Code.Should().Be("ACCOUNTING_LAYOUT_INVALID");
    }

    [Fact]
    public void Validate_RefusesNoColumnsAndRepeatedNames_AndTrims()
    {
        var good = new List<AccountingColumn> { new(" Ngày ", "Date") };
        AccountingExport.Validate(new AccountingLayout(good, good)).Receipt.Single().Name.Should().Be("Ngày");
        FluentActions.Invoking(() => AccountingExport.Validate(new AccountingLayout([], good)))
            .Should().Throw<FinanceOperationException>();
        FluentActions.Invoking(() => AccountingExport.Validate(new AccountingLayout(
                [new("Ngày", "Date"), new("ngày", "Amount")], good)))
            .Should().Throw<FinanceOperationException>();
    }
}
