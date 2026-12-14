using System.Globalization;
using System.Text;
using ClosedXML.Excel;

namespace NihomeBackend.Services;

/// <summary>
/// The Excel form of the structured site conditions (#640, meeting 12/12/2026): Vietnamese headings
/// and pick-lists for staff, turned into the CSV that <see cref="SurveyConditionService"/> already
/// checks, so both forms share one set of rules. Columns are read by position, not by heading text.
/// </summary>
public static class SurveyConditionWorkbook
{
    public const string SheetName = "Điều kiện khảo sát";
    public const string Extension = ".xlsx";
    private const int ColumnCount = 8;
    private const int PickListRows = 200;

    private static readonly string[] Headings =
        ["Nhóm điều kiện", "Mã điều kiện", "Tình trạng", "Giá trị số", "Đơn vị", "Mã hạ tầng", "Mô tả", "Ghi chú"];

    private static readonly Dictionary<string, string> Categories = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Lối tiếp cận"] = "RightOfWay",
        ["Cao độ"] = "Elevation",
        ["Hạ tầng"] = "Infrastructure",
    };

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

    private static readonly (string Category, string Code, string? Unit, string? Reference)[] TemplateRows =
    [
        ("Lối tiếp cận", "access-width", "m", null),
        ("Cao độ", "site-elevation", "m", null),
        ("Hạ tầng", "electricity", null, "electricity"),
        ("Hạ tầng", "water-supply", null, "water-supply"),
        ("Hạ tầng", "drainage", null, "drainage"),
        ("Hạ tầng", "telecom", null, "telecom"),
        ("Hạ tầng", "road-access", null, "road-access"),
    ];

    public static byte[] CreateTemplate()
    {
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet(SheetName);
        for (var column = 0; column < ColumnCount; column++) sheet.Cell(1, column + 1).Value = Headings[column];
        sheet.Range(1, 1, 1, ColumnCount).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#D9EAF7"));
        for (var row = 0; row < TemplateRows.Length; row++)
        {
            var (category, code, unit, reference) = TemplateRows[row];
            sheet.Cell(row + 2, 1).Value = category;
            sheet.Cell(row + 2, 2).Value = code;
            sheet.Cell(row + 2, 3).Value = Statuses.First(item => item.Value == "Unknown").Key;
            if (unit is not null) sheet.Cell(row + 2, 5).Value = unit;
            if (reference is not null) sheet.Cell(row + 2, 6).Value = reference;
        }
        AddPickList(sheet, 1, Categories.Keys);
        AddPickList(sheet, 3, Statuses.Keys);
        AddPickList(sheet, 5, new[] { "m", "mm", "cm", "km", "m²", "m³", "%" });
        sheet.Columns(1, ColumnCount).AdjustToContents();

        var guide = book.AddWorksheet("Hướng dẫn");
        guide.Cell(1, 1).Value = "Cách điền";
        guide.Cell(1, 1).Style.Font.SetBold();
        string[] lines =
        [
            "Mỗi dòng là một điều kiện hiện trường. Giữ nguyên dòng tiêu đề và thứ tự cột của sheet 'Điều kiện khảo sát'.",
            "Nhóm điều kiện, Tình trạng và Đơn vị: chọn từ danh sách thả xuống.",
            "Hai dòng bắt buộc: Lối tiếp cận (access-width) và Cao độ (site-elevation), cả hai có Giá trị số và Đơn vị m.",
            "Tình trạng 'Không sẵn có' hoặc 'Cần khảo sát thêm' phải có Mô tả.",
            "Giá trị số viết dấu chấm cho phần thập phân, ví dụ 3.5. Có Giá trị số thì phải có Đơn vị.",
            "Mã hạ tầng chỉ dùng cho nhóm Hạ tầng; giữ mã đã điền sẵn (electricity, water-supply, ...).",
        ];
        for (var line = 0; line < lines.Length; line++) guide.Cell(line + 3, 1).Value = lines[line];
        guide.Column(1).Width = 110;

        using var output = new MemoryStream();
        book.SaveAs(output);
        return output.ToArray();
    }

    /// <summary>Reads the first sheet into the CSV the importer checks. A file that is not an Excel workbook gives an error.</summary>
    public static bool TryToCsv(Stream workbook, out byte[] csv, out string error)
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
            var text = new StringBuilder(string.Join(',', SurveyConditionService.CsvHeaders)).Append("\r\n");
            var last = sheet.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 1;
            for (var row = 2; row <= last; row++)
            {
                var fields = Enumerable.Range(1, ColumnCount).Select(column => FieldFor(sheet.Cell(row, column), column));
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

    private static string FieldFor(IXLCell cell, int column)
    {
        if (cell.Value.IsNumber)
            return Convert.ToDecimal(cell.Value.GetNumber()).ToString(CultureInfo.InvariantCulture);
        var value = cell.GetString().Trim();
        return column switch
        {
            1 => Translate(Categories, value),
            3 => Translate(Statuses, value),
            5 => Translate(Units, value),
            _ => value,
        };
    }

    private static string Translate(Dictionary<string, string> labels, string value) =>
        labels.TryGetValue(value, out var code) ? code : value;

    private static string Quote(string field) =>
        field.IndexOfAny([',', '"', '\r', '\n']) < 0 ? field : $"\"{field.Replace("\"", "\"\"")}\"";

    private static void AddPickList(IXLWorksheet sheet, int column, IEnumerable<string> values) =>
        sheet.Range(2, column, PickListRows, column).CreateDataValidation().List(string.Join(',', values), true);
}
