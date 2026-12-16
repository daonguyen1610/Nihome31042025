using ClosedXML.Excel;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>The run's summary sheet (HD-03): every line, the total of each project and the total of the run.</summary>
public static class PaymentBatchWorkbook
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly string[] Headers =
    [
        "STT", "Mã đề nghị", "Nhà cung cấp", "Dự án", "Hợp đồng", "Số hóa đơn", "Số tiền", "Loại tiền",
        "Kết quả duyệt", "Lý do trả lại",
    ];

    private const int AmountColumn = 7;
    private const string AmountFormat = "#,##0.##";

    private static readonly Dictionary<string, string> Decisions = new()
    {
        ["Pending"] = "Chờ duyệt",
        ["Approved"] = "Đã duyệt",
        ["Returned"] = "Trả lại",
        ["Withdrawn"] = "Rút để lập lại",
    };

    public static byte[] Build(PaymentBatchResponse batch)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Dot chi");
        sheet.Cell(1, 1).Value = "BẢNG TỔNG HỢP ĐỢT CHI";
        sheet.Range(1, 1, 1, Headers.Length).Merge().Style.Font.SetBold().Font.SetFontSize(14)
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
        sheet.Cell(2, 1).Value = $"Đợt: {batch.Code}. Chốt ngày {batch.CutoffDate:dd/MM/yyyy}, chi từ ngày {batch.PayDate:dd/MM/yyyy}.";
        sheet.Cell(3, 1).Value = $"Người trình: {batch.SubmittedByName}. Người duyệt: {batch.ApproverName}.";

        var row = 5;
        for (var i = 0; i < Headers.Length; i++) sheet.Cell(row, i + 1).Value = Headers[i];
        sheet.Range(row, 1, row, Headers.Length).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.LightGray);

        var number = 0;
        foreach (var item in batch.Items)
        {
            row++;
            sheet.Cell(row, 1).Value = ++number;
            sheet.Cell(row, 2).Value = item.Code;
            sheet.Cell(row, 3).Value = item.VendorName;
            sheet.Cell(row, 4).Value = $"{item.ProjectCode} - {item.ProjectName}";
            sheet.Cell(row, 5).Value = item.ContractNumber;
            sheet.Cell(row, 6).Value = item.SupplierInvoiceNumber;
            WriteAmount(sheet, row, AmountColumn, item.Amount);
            sheet.Cell(row, 8).Value = item.Currency;
            sheet.Cell(row, 9).Value = Decisions[item.Decision];
            sheet.Cell(row, 10).Value = item.DecisionReason ?? "";
        }

        row += 2;
        WriteTotalHeader(sheet, row, "Tổng theo dự án");
        foreach (var total in batch.ProjectTotals)
            WriteTotal(sheet, ++row, $"{total.ProjectCode} - {total.ProjectName}", total.Currency, total.Amount, total.ApprovedAmount);
        row += 2;
        WriteTotalHeader(sheet, row, "Tổng đợt");
        foreach (var total in batch.Totals)
            WriteTotal(sheet, ++row, "Cả đợt", total.Currency, total.Amount, total.ApprovedAmount);

        sheet.Columns().AdjustToContents(5, row);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteTotalHeader(IXLWorksheet sheet, int row, string title)
    {
        sheet.Cell(row, 4).Value = title;
        sheet.Cell(row, 5).Value = "Loại tiền";
        sheet.Cell(row, 6).Value = "Đã duyệt";
        sheet.Cell(row, AmountColumn).Value = "Trình duyệt";
        sheet.Range(row, 4, row, AmountColumn).Style.Font.SetBold();
    }

    private static void WriteTotal(IXLWorksheet sheet, int row, string label, string currency, decimal amount, decimal approved)
    {
        sheet.Cell(row, 4).Value = label;
        sheet.Cell(row, 5).Value = currency;
        WriteAmount(sheet, row, 6, approved);
        WriteAmount(sheet, row, AmountColumn, amount);
    }

    private static void WriteAmount(IXLWorksheet sheet, int row, int column, decimal value)
    {
        sheet.Cell(row, column).Value = value;
        sheet.Cell(row, column).Style.NumberFormat.Format = AmountFormat;
    }
}
