using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using NihomeBackend.Models.DTOs.Responses;
namespace NihomeBackend.Services;

/// <summary>An active infrastructure type from master data (ADMIN keeps this list).</summary>
public sealed record InfrastructureType(string Code, string Name);

/// <summary>One condition staff can pick by name; the group, code and infrastructure reference follow from it.</summary>
public sealed record ConditionOption(string Label, string Category, string Code, string? Reference, string? Unit);

/// <summary>
/// The Excel form of the structured site conditions (#640, meeting 12/12/2026): six Vietnamese columns
/// and pick-lists for staff, turned into the CSV that <see cref="SurveyConditionService"/> already checks,
/// so both forms share one set of rules. Staff pick one condition by name; the group, the code and the
/// infrastructure reference come from that pick. Columns are read by position, not by heading text.
/// </summary>
public static class SurveyConditionWorkbook
{
    public const string SheetName = "Điều kiện khảo sát";
    public const string Extension = ".xlsx";
    private const string GuideSheetName = "Hướng dẫn";
    private const string ListSheetName = "Danh sách";
    private const int ColumnCount = 6;
    private const int PickListRows = 200;
    private static readonly string[] Headings = ["Điều kiện", "Tình trạng", "Giá trị (số)", "Đơn vị", "Mô tả", "Ghi chú"];
    private static readonly Dictionary<string, string> Statuses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Chưa xác định"] = "Unknown",
        ["Sẵn có"] = "Available",
        ["Không sẵn có"] = "Unavailable",
        ["Cần khảo sát thêm"] = "NeedsInvestigation",
    };
    private static readonly Dictionary<string, string> Units = new(StringComparer.OrdinalIgnoreCase)
    {
        ["m²"] = "m2",
        ["m³"] = "m3",
        ["%"] = "percent",
    };
    // CSV column (1-based) to the Excel column staff see; the group, code and reference all come from column 1.
    private static readonly int[] ExcelColumnOfCsvColumn = [1, 1, 2, 3, 4, 1, 5, 6];
    // Words the shared importer uses in its messages, in the words of the Excel headings.
    private static readonly (string Technical, string Vietnamese)[] MessageWords =
    [
        ("NumericValue", "Giá trị"),
        ("UnitCode", "Đơn vị"),
        ("Description", "Mô tả"),
        ("Note", "Ghi chú"),
        ("NeedsInvestigation", "Cần khảo sát thêm"),
        ("Unavailable", "Không sẵn có"),
    ];

    /// <summary>The two required measurements, then one row per active infrastructure type. Both the Excel file and the screen use it.</summary>
    public static List<ConditionOption> Conditions(IEnumerable<InfrastructureType> infrastructure) =>
    [
        new("Bề rộng lối vào", "RightOfWay", "access-width", null, "m"),
        new("Cao độ nền", "Elevation", "site-elevation", null, "m"),
        .. infrastructure.Select(item => new ConditionOption($"Hạ tầng: {item.Name}", "Infrastructure", item.Code, item.Code, null)),
    ];

    public static byte[] CreateTemplate(IEnumerable<InfrastructureType> infrastructure)
    {
        var conditions = Conditions(infrastructure);
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet(SheetName);
        for (var column = 0; column < ColumnCount; column++) sheet.Cell(1, column + 1).Value = Headings[column];
        sheet.Range(1, 1, 1, ColumnCount).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#D9EAF7"));
        sheet.SheetView.FreezeRows(1);
        var unknown = Statuses.First(item => item.Value == "Unknown").Key;
        for (var row = 0; row < conditions.Count; row++)
        {
            sheet.Cell(row + 2, 1).Value = conditions[row].Label;
            sheet.Cell(row + 2, 2).Value = unknown;
            if (conditions[row].Unit is { } unit) sheet.Cell(row + 2, 4).Value = unit;
        }
        var guide = book.AddWorksheet(GuideSheetName);
        var lists = book.AddWorksheet(ListSheetName);
        for (var row = 0; row < conditions.Count; row++) lists.Cell(row + 1, 1).Value = conditions[row].Label;
        lists.Hide();
        AddPickList(sheet, 1, lists.Range(1, 1, conditions.Count, 1));
        AddPickList(sheet, 2, string.Join(',', Statuses.Keys));
        AddPickList(sheet, 4, "m,mm,cm,km,m²,m³,%");
        sheet.Column(1).Width = 34;
        sheet.Column(2).Width = 20;
        sheet.Column(3).Width = 14;
        sheet.Column(4).Width = 10;
        sheet.Column(5).Width = 42;
        sheet.Column(6).Width = 30;
        guide.Cell(1, 1).Value = "Cách điền";
        guide.Cell(1, 1).Style.Font.SetBold();
        string[] lines =
        [
            "Mỗi dòng là một điều kiện hiện trường. Chọn Điều kiện, Tình trạng và Đơn vị từ danh sách thả xuống.",
            "Bề rộng lối vào và Cao độ nền phải có Giá trị, đơn vị m.",
            "Tình trạng Không sẵn có hoặc Cần khảo sát thêm: ghi lý do ở Mô tả.",
            "Giá trị là số, dùng dấu chấm cho phần lẻ (ví dụ 3.5). Có Giá trị thì chọn Đơn vị.",
            "Nhập tệp này sẽ thay toàn bộ điều kiện đang có của khảo sát. Nếu có lỗi, dữ liệu cũ giữ nguyên.",
        ];
        for (var line = 0; line < lines.Length; line++) guide.Cell(line + 3, 1).Value = lines[line];
        guide.Column(1).Width = 100;
        using var output = new MemoryStream();
        book.SaveAs(output);
        return output.ToArray();
    }

    /// <summary>Reads the first sheet into the CSV the importer checks. A file that is not the template gives an error.</summary>
    public static bool TryToCsv(Stream workbook, IEnumerable<InfrastructureType> infrastructure, out byte[] csv, out string error)
    {
        csv = [];
        error = string.Empty;
        try
        {
            using var book = new XLWorkbook(workbook);
            var sheet = book.Worksheets.FirstOrDefault();
            if (sheet is null)
            {
                error = "Tệp Excel không có sheet nào. Hãy dùng tệp tải từ nút Tải mẫu Excel.";
                return false;
            }
            var conditions = Conditions(infrastructure).ToDictionary(item => item.Label, StringComparer.OrdinalIgnoreCase);
            var text = new StringBuilder(string.Join(',', SurveyConditionService.CsvHeaders)).Append("\r\n");
            var last = sheet.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 1;
            for (var row = 2; row <= last; row++)
            {
                if (Enumerable.Range(1, ColumnCount).All(column => sheet.Cell(row, column).IsEmpty())) continue;
                var label = sheet.Cell(row, 1).GetString().Trim();
                if (!conditions.TryGetValue(label, out var condition))
                {
                    error = label.Length == 0
                        ? $"Dòng {row}: chưa chọn Điều kiện. Chọn từ danh sách thả xuống."
                        : $"Dòng {row}: điều kiện '{label}' không có trong danh sách. Chọn từ danh sách thả xuống.";
                    return false;
                }
                string[] fields =
                [
                    condition.Category,
                    condition.Code,
                    FieldFor(sheet.Cell(row, 2), Statuses),
                    FieldFor(sheet.Cell(row, 3), null),
                    FieldFor(sheet.Cell(row, 4), Units),
                    condition.Reference ?? string.Empty,
                    FieldFor(sheet.Cell(row, 5), null),
                    FieldFor(sheet.Cell(row, 6), null),
                ];
                text.Append(string.Join(',', fields.Select(Quote))).Append("\r\n");
            }
            csv = Encoding.UTF8.GetBytes(text.ToString());
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            error = "Không đọc được tệp Excel. Hãy dùng tệp .xlsx tải từ nút Tải mẫu Excel.";
            return false;
        }
    }

    /// <summary>Puts an importer error in the words and column numbers of the Excel sheet.</summary>
    public static CsvImportError ToExcelError(CsvImportError error, IEnumerable<InfrastructureType> infrastructure)
    {
        var message = error.Message;
        foreach (var condition in Conditions(infrastructure))
            message = message.Replace($"{condition.Category}/{condition.Code}", condition.Label);
        foreach (var (technical, vietnamese) in MessageWords) message = message.Replace(technical, vietnamese);
        return new CsvImportError
        {
            Row = error.Row,
            Column = error.Column is >= 1 and <= 8 ? ExcelColumnOfCsvColumn[error.Column.Value - 1] : error.Column,
            Message = message,
        };
    }

    private static string FieldFor(IXLCell cell, Dictionary<string, string>? labels)
    {
        if (cell.Value.IsNumber)
            return Convert.ToDecimal(cell.Value.GetNumber()).ToString(CultureInfo.InvariantCulture);
        var value = cell.GetString().Trim();
        return labels is not null && labels.TryGetValue(value, out var code) ? code : value;
    }

    private static string Quote(string field) =>
        field.IndexOfAny([',', '"', '\r', '\n']) < 0 ? field : $"\"{field.Replace("\"", "\"\"")}\"";

    private static void AddPickList(IXLWorksheet sheet, int column, string inlineValues) =>
        WithVietnameseError(sheet.Range(2, column, PickListRows, column).CreateDataValidation()).List(inlineValues, true);

    private static void AddPickList(IXLWorksheet sheet, int column, IXLRange source) =>
        WithVietnameseError(sheet.Range(2, column, PickListRows, column).CreateDataValidation()).List(source, true);

    private static IXLDataValidation WithVietnameseError(IXLDataValidation validation)
    {
        validation.ErrorTitle = "Chưa đúng danh sách";
        validation.ErrorMessage = "Chọn một giá trị trong danh sách thả xuống.";
        return validation;
    }
}
