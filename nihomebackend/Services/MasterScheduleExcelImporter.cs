using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// The Excel template for the master schedule and its reader, the alternative to MS Project XML
/// that NICON asked for (answer 11, 19/11/2026). One row per item: WBS code, name, parent WBS,
/// start, finish, milestone, predecessors ("1.1 FS+2; 1.2 SS") and baseline dates. Rows are typed
/// by people, so every mistake is reported with its row and nothing is read until all are right;
/// the result is the same draft the XML import gives, saved only when the user saves it.
/// </summary>
public static partial class MasterScheduleExcelImporter
{
    public const int HeaderRow = 2;
    public const int FirstDataRow = 3;
    private const int ColumnCount = 9;
    private const int TitleLimit = 300;
    private const int WbsLimit = 80;
    private const int MaxErrorsShown = 10;
    private const int MinYear = 2000;
    private const int MaxYear = 2100;
    private static readonly string[] DateFormats = ["dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd-MM-yyyy", "d-M-yyyy"];
    private static readonly HashSet<string> Yes = new(StringComparer.OrdinalIgnoreCase) { "x", "có", "co", "yes", "y", "1", "true", "✓" };

    private static readonly (string Key, string Fallback, string GuideKey, string GuideFallback)[] Columns =
    [
        ("scheduleUx.excel.column.wbs", "Mã WBS *", "scheduleUx.excel.guide.wbs",
            "Bắt buộc, duy nhất, tối đa 80 ký tự. Ví dụ: 1, 1.1, 1.2.3."),
        ("scheduleUx.excel.column.title", "Hạng mục / công việc *", "scheduleUx.excel.guide.title",
            "Bắt buộc, tối đa 300 ký tự."),
        ("scheduleUx.excel.column.parent", "WBS cha", "scheduleUx.excel.guide.parent",
            "Để trống thì hệ thống lấy theo mã WBS (1.2 thuộc 1). Ghi mã khi hạng mục cha khác."),
        ("scheduleUx.excel.column.start", "Bắt đầu *", "scheduleUx.excel.guide.start",
            "Bắt buộc, dạng dd/mm/yyyy. Ví dụ: 01/12/2026."),
        ("scheduleUx.excel.column.end", "Kết thúc *", "scheduleUx.excel.guide.end",
            "Bắt buộc, dd/mm/yyyy, không trước ngày bắt đầu. Hạng mục cha tự kéo dài để bao các công việc con."),
        ("scheduleUx.excel.column.milestone", "Mốc", "scheduleUx.excel.guide.milestone",
            "Ghi x nếu là mốc; để trống nếu không."),
        ("scheduleUx.excel.column.predecessors", "Công việc trước", "scheduleUx.excel.guide.predecessors",
            "Mã WBS, kiểu liên kết FS, SS, FF hoặc SF (mặc định FS) và số ngày lệch; nhiều công việc cách nhau dấu ;. Ví dụ: 1.1 FS+2; 1.2 SS."),
        ("scheduleUx.excel.column.baselineStart", "Baseline bắt đầu", "scheduleUx.excel.guide.baselineStart",
            "Ngày kế hoạch gốc, dd/mm/yyyy. Điền cả hai ngày baseline hoặc để trống cả hai."),
        ("scheduleUx.excel.column.baselineEnd", "Baseline kết thúc", "scheduleUx.excel.guide.baselineEnd",
            "Ngày kết thúc kế hoạch gốc, không trước baseline bắt đầu."),
    ];

    public static byte[] CreateTemplate(IReadOnlyDictionary<string, string> text)
    {
        string T(string key, string fallback) => text.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : fallback;
        using var workbook = new XLWorkbook();

        var sheet = workbook.AddWorksheet(SheetName(T("scheduleUx.excel.sheet.schedule", "Tiến độ")));
        sheet.Cell(1, 1).Value = T("scheduleUx.excel.title",
            "TIẾN ĐỘ TỔNG THỂ — điền từ dòng 3, mỗi dòng một hạng mục hoặc công việc. Cột có dấu * là bắt buộc.");
        sheet.Range(1, 1, 1, ColumnCount).Merge().Style.Font.SetBold().Font.SetFontColor(XLColor.White)
            .Fill.SetBackgroundColor(XLColor.FromHtml("#2F75B5"));
        for (var column = 0; column < ColumnCount; column++)
            sheet.Cell(HeaderRow, column + 1).Value = T(Columns[column].Key, Columns[column].Fallback);
        sheet.Range(HeaderRow, 1, HeaderRow, ColumnCount).Style.Font.SetBold()
            .Fill.SetBackgroundColor(XLColor.FromHtml("#D9EAF7"))
            .Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorder(XLBorderStyleValues.Thin);
        foreach (var dateColumn in new[] { 4, 5, 8, 9 })
            sheet.Column(dateColumn).Style.NumberFormat.Format = "dd/mm/yyyy";
        foreach (var textColumn in new[] { 1, 3, 7 })
            sheet.Column(textColumn).Style.NumberFormat.Format = "@";
        sheet.Column(1).Width = 12;
        sheet.Column(2).Width = 45;
        sheet.Column(3).Width = 12;
        sheet.Columns(4, 5).Width = 14;
        sheet.Column(6).Width = 8;
        sheet.Column(7).Width = 24;
        sheet.Columns(8, 9).Width = 16;
        sheet.SheetView.FreezeRows(HeaderRow);

        var guide = workbook.AddWorksheet(SheetName(T("scheduleUx.excel.sheet.guide", "Hướng dẫn")));
        guide.Cell(1, 1).Value = T("scheduleUx.excel.guide.intro",
            "Điền sheet Tiến độ rồi nhập tệp này ở mục Chỉnh sửa tiến độ của dự án. Lỗi ở dòng nào sẽ được báo theo số dòng; chưa sửa hết thì không dòng nào được nhập. Tài nguyên và chi phí không nhập ở đây.");
        guide.Cell(1, 1).Style.Font.SetBold();
        for (var column = 0; column < ColumnCount; column++)
        {
            guide.Cell(column + 3, 1).Value = T(Columns[column].Key, Columns[column].Fallback);
            guide.Cell(column + 3, 2).Value = T(Columns[column].GuideKey, Columns[column].GuideFallback);
        }
        guide.Range(3, 1, ColumnCount + 2, 1).Style.Font.SetBold();
        var exampleRow = ColumnCount + 4;
        guide.Cell(exampleRow, 1).Value = T("scheduleUx.excel.guide.example", "Ví dụ (không nhập từ sheet này):");
        guide.Cell(exampleRow, 1).Style.Font.SetItalic();
        object?[][] examples =
        [
            ["1", "Thiết kế", "", "01/12/2026", "31/01/2027", "", "", "", ""],
            ["1.1", "Thiết kế cơ sở", "", "01/12/2026", "31/12/2026", "", "", "01/12/2026", "25/12/2026"],
            ["1.2", "Thiết kế chi tiết", "", "02/01/2027", "31/01/2027", "", "1.1 FS+1", "", ""],
            ["2", "Bàn giao hồ sơ thiết kế", "", "31/01/2027", "31/01/2027", "x", "1.2 FF", "", ""],
        ];
        for (var column = 0; column < ColumnCount; column++)
            guide.Cell(exampleRow + 1, column + 1).Value = T(Columns[column].Key, Columns[column].Fallback);
        for (var row = 0; row < examples.Length; row++)
            for (var column = 0; column < ColumnCount; column++)
                guide.Cell(exampleRow + 2 + row, column + 1).Value = examples[row][column]?.ToString() ?? string.Empty;
        guide.Range(exampleRow + 1, 1, exampleRow + 1, ColumnCount).Style.Font.SetBold();
        guide.Column(1).Width = 24;
        guide.Column(2).Width = 90;
        guide.Column(2).Style.Alignment.SetWrapText();

        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    /// <summary>
    /// Reads a filled-in template. <paramref name="text"/> is the user's translation map; every
    /// message falls back to Vietnamese, so the importer also works without one.
    /// </summary>
    public static MsProjectImport Parse(Stream xlsx, IReadOnlyDictionary<string, string>? text = null)
    {
        var m = new Messages(text);
        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(xlsx);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            throw new MsProjectImportException(m.Get("notExcel",
                "Không đọc được tệp Excel. Hãy dùng mẫu tiến độ .xlsx tải từ hệ thống, điền rồi lưu lại dạng .xlsx."));
        }

        using (workbook)
        {
            var sheet = workbook.Worksheet(1);
            var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;
            var rows = new List<Row>();
            var errors = new List<string>();
            for (var number = FirstDataRow; number <= lastRow; number++)
            {
                var cells = Enumerable.Range(1, ColumnCount).Select(column => sheet.Cell(number, column)).ToArray();
                if (cells.All(cell => string.IsNullOrWhiteSpace(cell.GetFormattedString()))) continue;
                rows.Add(ReadRow(number, cells, errors, m));
            }
            if (rows.Count == 0)
                throw new MsProjectImportException(m.Get("empty",
                    "Tệp chưa có dòng tiến độ nào. Điền từ dòng {row} của sheet đầu tiên (mỗi dòng một hạng mục) rồi tải lên lại.",
                    ("row", FirstDataRow)));
            if (rows.Count > MsProjectXmlImporter.MaxItems)
                throw new MsProjectImportException(m.Get("tooMany",
                    "Tệp có {count} dòng; mỗi phiên bản tiến độ tối đa {max}. Hãy gộp bớt các công việc chi tiết.",
                    ("count", rows.Count), ("max", MsProjectXmlImporter.MaxItems)));

            var byWbs = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows.Where(row => row.Wbs.Length > 0))
            {
                if (!byWbs.TryAdd(row.Wbs, row))
                    errors.Add(m.Row(row.Number, m.Get("duplicate", "mã WBS {wbs} trùng với dòng {other}.",
                        ("wbs", row.Wbs), ("other", byWbs[row.Wbs].Number))));
            }
            foreach (var row in rows.Where(row => row.Wbs.Length > 0))
                ResolveLinks(row, byWbs, errors, m);
            foreach (var row in rows.Where(row => row.Parent is not null && HasCycle(row, byWbs)))
                errors.Add(m.Row(row.Number, m.Get("cycle",
                    "WBS cha {wbs} tạo vòng lặp (một hạng mục nằm trong chính nó).", ("wbs", row.Parent!.Wbs))));
            if (errors.Count > 0)
                throw new MsProjectImportException(
                    m.Get("failed", "Tệp chưa nhập được, chưa có gì thay đổi. Sửa các dòng sau trong Excel rồi tải lên lại:") +
                    " " + string.Join(" ", errors.Take(MaxErrorsShown)) +
                    (errors.Count > MaxErrorsShown
                        ? " " + m.Get("more", "(còn {count} lỗi khác)", ("count", errors.Count - MaxErrorsShown))
                        : string.Empty));

            var items = new List<SaveProjectScheduleItemRequest>();
            void Add(Row row)
            {
                row.Item.SortOrder = items.Count;
                row.Item.ParentNodeId = row.Parent?.Item.NodeId;
                items.Add(row.Item);
                foreach (var child in rows.Where(child => child.Parent == row)) Add(child);
            }
            foreach (var root in rows.Where(row => row.Parent is null)) Add(root);

            var warnings = new List<MsProjectImportWarning>();
            MsProjectXmlImporter.WidenParents(items, warnings);
            return new MsProjectImport(items, warnings);
        }
    }

    /// <summary>Import messages from the user's translation map (keys scheduleUx.excel.error.*).</summary>
    private sealed class Messages(IReadOnlyDictionary<string, string>? text)
    {
        public string Get(string key, string fallback, params (string Name, object Value)[] args)
        {
            var template = text is not null && text.TryGetValue("scheduleUx.excel.error." + key, out var value) &&
                !string.IsNullOrWhiteSpace(value) ? value : fallback;
            foreach (var (name, argument) in args)
                template = template.Replace("{" + name + "}", Convert.ToString(argument, CultureInfo.InvariantCulture));
            return template;
        }

        /// <summary>A column header as the user sees it, without the required-field star.</summary>
        public string Column(int column)
        {
            var (key, fallback, _, _) = Columns[column - 1];
            var label = text is not null && text.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : fallback;
            return label.TrimEnd(' ', '*');
        }

        public string Row(int row, string message) =>
            Get("row", "Dòng {row}: {message}", ("row", row), ("message", message));
    }

    private sealed class Row(int number)
    {
        public int Number { get; } = number;
        public string Wbs { get; set; } = string.Empty;
        public string ParentWbs { get; set; } = string.Empty;
        public string PredecessorText { get; set; } = string.Empty;
        public Row? Parent { get; set; }
        public SaveProjectScheduleItemRequest Item { get; } = new() { NodeId = Guid.NewGuid() };
    }

    private static Row ReadRow(int number, IXLCell[] cells, List<string> errors, Messages m)
    {
        var row = new Row(number);
        string Text(int column) => cells[column - 1].GetFormattedString().Trim();
        void Error(string message) => errors.Add(m.Row(number, message));

        row.Wbs = Text(1);
        if (row.Wbs.Length == 0) Error(m.Get("missingWbs", "thiếu Mã WBS."));
        else if (row.Wbs.Length > WbsLimit) Error(m.Get("wbsTooLong", "Mã WBS dài hơn {max} ký tự.", ("max", WbsLimit)));
        var title = Text(2);
        if (title.Length == 0) Error(m.Get("missingTitle", "thiếu tên hạng mục / công việc."));
        else if (title.Length > TitleLimit) Error(m.Get("titleTooLong", "tên dài hơn {max} ký tự.", ("max", TitleLimit)));
        row.ParentWbs = Text(3);
        row.PredecessorText = Text(7);

        var start = Date(cells[3], 4, m.Get("missingStart", "thiếu ngày bắt đầu."));
        var end = Date(cells[4], 5, m.Get("missingEnd", "thiếu ngày kết thúc."));
        if (start is not null && end is not null && end < start)
            Error(m.Get("endBeforeStart", "ngày kết thúc trước ngày bắt đầu."));
        var baselineStart = Date(cells[7], 8, null);
        var baselineEnd = Date(cells[8], 9, null);
        if ((baselineStart is null) != (baselineEnd is null))
            Error(m.Get("baselineBoth", "điền cả hai ngày baseline hoặc để trống cả hai."));
        else if (baselineStart is not null && baselineEnd < baselineStart)
            Error(m.Get("baselineOrder", "baseline kết thúc trước baseline bắt đầu."));

        row.Item.WbsCode = row.Wbs;
        row.Item.Title = title;
        row.Item.PlannedStart = start;
        row.Item.PlannedEnd = end;
        row.Item.IsMilestone = Yes.Contains(Text(6));
        row.Item.BaselineStart = baselineStart;
        row.Item.BaselineEnd = baselineEnd;
        return row;

        // A date is a date cell or dd/mm/yyyy text. A plain number (2026, 15) is not a date even
        // though Excel can show it as one, and dates outside 2000–2100 are typing mistakes.
        DateOnly? Date(IXLCell cell, int column, string? missingMessage)
        {
            var shown = cell.GetFormattedString().Trim();
            DateOnly? value = null;
            if (cell.DataType == XLDataType.DateTime) value = DateOnly.FromDateTime(cell.GetDateTime());
            else if (cell.DataType != XLDataType.Number && shown.Length > 0 &&
                DateTime.TryParseExact(shown, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                value = DateOnly.FromDateTime(parsed);
            if (value is { Year: >= MinYear and <= MaxYear }) return value;
            if (value is null && shown.Length == 0 && cell.DataType != XLDataType.Number)
            {
                if (missingMessage is not null) Error(missingMessage);
                return null;
            }
            var raw = cell.DataType == XLDataType.Number
                ? cell.GetDouble().ToString(CultureInfo.InvariantCulture)
                : shown;
            Error(m.Get("badDate", "{column} \"{value}\" không đúng dạng dd/mm/yyyy, ví dụ 01/12/2026.",
                ("column", m.Column(column)), ("value", raw)));
            return null;
        }
    }

    private static void ResolveLinks(Row row, Dictionary<string, Row> byWbs, List<string> errors, Messages m)
    {
        void Error(string message) => errors.Add(m.Row(row.Number, message));
        if (row.ParentWbs.Length > 0)
        {
            if (!byWbs.TryGetValue(row.ParentWbs, out var parent))
                Error(m.Get("parentMissing", "WBS cha {wbs} không có trong tệp.", ("wbs", row.ParentWbs)));
            else if (parent == row)
                Error(m.Get("parentSelf", "WBS cha không được là chính dòng này."));
            else row.Parent = parent;
        }
        else
        {
            // 1.2.3 belongs to 1.2 when the file has it, otherwise to 1, otherwise to nothing.
            for (var code = row.Wbs; code.Contains('.');)
            {
                code = code[..code.LastIndexOf('.')];
                if (byWbs.TryGetValue(code, out var parent) && parent != row) { row.Parent = parent; break; }
            }
        }

        if (row.PredecessorText.Length == 0) return;
        foreach (var token in row.PredecessorText.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = token.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var match = LinkPattern().Match(parts.Length > 1 ? parts[1].Replace(" ", string.Empty) : string.Empty);
            var type = match.Groups["type"].Success ? match.Groups["type"].Value.ToUpperInvariant() : "FS";
            if (!match.Success || type is not ("FS" or "SS" or "FF" or "SF"))
            {
                Error(m.Get("linkFormat",
                    "\"{value}\" chưa đúng. Ghi mã WBS, kiểu FS, SS, FF hoặc SF và số ngày lệch, ví dụ 1.1 FS+2.", ("value", token)));
                continue;
            }
            if (!byWbs.TryGetValue(parts[0], out var predecessor))
            {
                Error(m.Get("predecessorMissing", "công việc trước {wbs} không có trong tệp.", ("wbs", parts[0])));
                continue;
            }
            if (predecessor == row)
            {
                Error(m.Get("predecessorSelf", "công việc không thể đứng trước chính nó."));
                continue;
            }
            var lag = match.Groups["lag"].Success ? int.Parse(match.Groups["lag"].Value, CultureInfo.InvariantCulture) : 0;
            if (Math.Abs(lag) > MsProjectXmlImporter.MaxLagDays)
            {
                Error(m.Get("lagMax", "số ngày lệch tối đa {max}.", ("max", MsProjectXmlImporter.MaxLagDays)));
                continue;
            }
            if (row.Item.Predecessors.Any(link => link.PredecessorNodeId == predecessor.Item.NodeId)) continue;
            if (row.Item.Predecessors.Count == MsProjectXmlImporter.MaxLinksPerItem)
            {
                Error(m.Get("linksMax", "tối đa {max} công việc trước.", ("max", MsProjectXmlImporter.MaxLinksPerItem)));
                break;
            }
            row.Item.Predecessors.Add(new SaveProjectScheduleLinkRequest
            {
                PredecessorNodeId = predecessor.Item.NodeId!.Value,
                Type = type,
                LagDays = lag,
            });
        }
    }

    private static bool HasCycle(Row row, Dictionary<string, Row> byWbs)
    {
        var seen = new HashSet<Row> { row };
        for (var current = row.Parent; current is not null; current = current.Parent)
            if (!seen.Add(current)) return true;
        return false;
    }

    // Excel forbids : \ / ? * [ ] in sheet names and caps them at 31 characters.
    private static string SheetName(string name)
    {
        var clean = Regex.Replace(name, @"[:\\/?*\[\]]", " ").Trim();
        return clean.Length == 0 ? "Sheet" : clean[..Math.Min(clean.Length, 31)];
    }

    [GeneratedRegex(@"^(?<type>[A-Za-z]{2})?(?<lag>[+-]\d{1,5})?$")]
    private static partial Regex LinkPattern();
}
