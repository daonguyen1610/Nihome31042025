using ClosedXML.Excel;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>One project and year: the month totals and every document behind them (#753).</summary>
public static class CashFlowWorkbook
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private const string AmountFormat = "#,##0.##";
    private const string RateFormat = "#,##0.######";
    private const string DateFormat = "dd/MM/yyyy";

    private static readonly Dictionary<string, string> Kinds = new()
    {
        ["Receipt"] = "Thu",
        ["ReceiptReversal"] = "Đảo khoản thu",
        ["ReceiptFine"] = "Thu tiền phạt thầu phụ",
        ["ReceiptFineReversal"] = "Đảo thu tiền phạt thầu phụ",
        ["Payment"] = "Chi",
        ["PaymentReversal"] = "Đảo khoản chi",
    };

    public static byte[] Build(CashFlowReport report)
    {
        using var workbook = new XLWorkbook();

        var months = workbook.AddWorksheet("Dong tien");
        months.Cell(1, 1).Value = $"DÒNG TIỀN DỰ ÁN {report.Project.ProjectCode} - {report.Project.ProjectName}, NĂM {report.Year}";
        months.Cell(2, 1).Value = "Số VND, gồm VAT. Ngoại tệ quy đổi theo tỷ giá lưu trên từng chứng từ.";
        Header(months, 4, "Tháng", "Đầu kỳ", "Thu", "Trong đó chưa xác minh", "Chi", "Cuối kỳ");
        var row = 4;
        foreach (var month in report.Months)
        {
            row++;
            months.Cell(row, 1).Value = $"Tháng {month.Month}/{report.Year}";
            Amount(months, row, 2, month.Totals.Opening);
            Amount(months, row, 3, month.Totals.In);
            Amount(months, row, 4, month.Totals.UnverifiedIn);
            Amount(months, row, 5, month.Totals.Out);
            Amount(months, row, 6, month.Totals.Closing);
        }
        months.Columns().AdjustToContents();

        var documents = workbook.AddWorksheet("Chung tu");
        Header(documents, 1, "Ngày", "Loại", "Đối tác", "Hợp đồng", "Số chứng từ", "Số tiền", "Loại tiền",
            "Tỷ giá", "Quy đổi VND", "Ghi chú");
        row = 1;
        foreach (var line in report.Transactions)
        {
            row++;
            documents.Cell(row, 1).Value = line.Date.ToDateTime(TimeOnly.MinValue);
            documents.Cell(row, 1).Style.DateFormat.Format = DateFormat;
            documents.Cell(row, 2).Value = Kinds[line.Kind];
            documents.Cell(row, 3).Value = line.Counterparty;
            documents.Cell(row, 4).Value = line.ContractNumber;
            documents.Cell(row, 5).Value = line.SourceCode;
            Amount(documents, row, 6, line.Amount);
            documents.Cell(row, 7).Value = line.Currency;
            Amount(documents, row, 8, line.ExchangeRateToVnd, RateFormat);
            Amount(documents, row, 9, line.AmountVnd);
            documents.Cell(row, 10).Value = string.Join(". ", new[]
            {
                line.Unverified ? "Chưa xác minh" : null,
                line.CountedInBalance ? null : "Trước số dư đầu kỳ, không cộng",
            }.Where(note => note is not null));
        }
        documents.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void Header(IXLWorksheet sheet, int row, params string[] titles)
    {
        for (var i = 0; i < titles.Length; i++) sheet.Cell(row, i + 1).Value = titles[i];
        sheet.Range(row, 1, row, titles.Length).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.LightGray);
    }

    private static void Amount(
        IXLWorksheet sheet, int row, int column, decimal? value, string format = AmountFormat)
    {
        if (value is null) return;
        sheet.Cell(row, column).Value = value.Value;
        sheet.Cell(row, column).Style.NumberFormat.Format = format;
    }
}
