using System.Text.Json;
using ClosedXML.Excel;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>Receipt and payment vouchers for the accounting software, in the columns ADMIN chose (FR-062).</summary>
public static class AccountingExport
{
    public const int MaxColumns = 40;
    public const int MaxNameLength = 100;

    /// <summary>What a column can hold. "Blank" keeps a column the software asks for and Nihome has no data for.</summary>
    private static readonly Dictionary<string, Func<AccountingVoucher, object?>> Values = new()
    {
        ["Date"] = x => x.Date,
        ["VoucherNumber"] = x => x.VoucherNumber,
        ["Kind"] = x => x.Kind,
        ["Counterparty"] = x => x.Counterparty,
        ["TaxCode"] = x => x.TaxCode,
        ["ContractNumber"] = x => x.ContractNumber,
        ["InvoiceNumber"] = x => x.InvoiceNumber,
        ["ProjectCode"] = x => x.ProjectCode,
        ["ProjectName"] = x => x.ProjectName,
        ["Description"] = x => x.Description,
        ["Amount"] = x => x.Amount,
        ["Currency"] = x => x.Currency,
        ["ExchangeRate"] = x => x.ExchangeRate,
        ["AmountVnd"] = x => x.AmountVnd,
        ["Blank"] = _ => null,
    };

    private static readonly List<AccountingColumn> DefaultColumns =
    [
        new("Ngày chứng từ", "Date"),
        new("Số chứng từ", "VoucherNumber"),
        new("Đối tượng", "Counterparty"),
        new("Mã số thuế", "TaxCode"),
        new("Diễn giải", "Description"),
        new("Số tiền", "Amount"),
        new("Loại tiền", "Currency"),
        new("Tỷ giá", "ExchangeRate"),
        new("Quy đổi VND", "AmountVnd"),
        new("Mã dự án", "ProjectCode"),
    ];

    public static AccountingLayout Read(string? json) =>
        (string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<AccountingLayout>(json))
        ?? new AccountingLayout(DefaultColumns, DefaultColumns);

    /// <summary>The trimmed layout, or a refusal that says which rule failed.</summary>
    public static AccountingLayout Validate(AccountingLayout? layout) =>
        new(Columns(layout?.Receipt), Columns(layout?.Payment));

    private static List<AccountingColumn> Columns(List<AccountingColumn>? columns)
    {
        var clean = (columns ?? []).Select(x => new AccountingColumn(x?.Name?.Trim() ?? "", x?.Field ?? "")).ToList();
        if (clean.Count is 0 or > MaxColumns || clean.Any(x => x.Name.Length is 0 or > MaxNameLength) ||
            clean.Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != clean.Count ||
            clean.Any(x => !Values.ContainsKey(x.Field)))
            throw new FinanceOperationException(
                $"Mỗi mẫu cần từ 1 đến {MaxColumns} cột; tên cột không để trống, không trùng và không quá {MaxNameLength} ký tự.",
                "ACCOUNTING_LAYOUT_INVALID");
        return clean;
    }

    public static byte[] Build(AccountingLayout layout, IReadOnlyList<AccountingVoucher> vouchers)
    {
        using var workbook = new XLWorkbook();
        Sheet(workbook, "Phieu thu", layout.Receipt, vouchers.Where(x => x.IsReceipt));
        Sheet(workbook, "Phieu chi", layout.Payment, vouchers.Where(x => !x.IsReceipt));
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void Sheet(XLWorkbook workbook, string name, List<AccountingColumn> columns,
        IEnumerable<AccountingVoucher> vouchers)
    {
        var sheet = workbook.AddWorksheet(name);
        for (var i = 0; i < columns.Count; i++) sheet.Cell(1, i + 1).Value = columns[i].Name;
        sheet.Row(1).Style.Font.SetBold();
        var row = 1;
        foreach (var voucher in vouchers)
        {
            row++;
            for (var i = 0; i < columns.Count; i++) Write(sheet.Cell(row, i + 1), Values[columns[i].Field](voucher));
        }
        sheet.Columns().AdjustToContents();
    }

    // Dates and numbers stay typed so the accounting software does not have to parse text.
    private static void Write(IXLCell cell, object? value)
    {
        switch (value)
        {
            case DateOnly date:
                cell.Value = date.ToDateTime(TimeOnly.MinValue);
                cell.Style.DateFormat.Format = "dd/MM/yyyy";
                break;
            case decimal number:
                cell.Value = number;
                break;
            case string text:
                cell.Value = text;
                break;
        }
    }
}
