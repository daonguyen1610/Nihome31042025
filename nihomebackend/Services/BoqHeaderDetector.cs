using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace NihomeBackend.Services;

// Where a sheet keeps its BOQ columns: found from the column titles, or chosen by the person who uploads.
// HeaderRow is the last title row; items start on the next row. A null column is not in the sheet.
public sealed record BoqSheetMapping(
    string Sheet, int HeaderRow, string? Stt, string Description, string? Unit, string Quantity, string? UnitPrice, string? Amount);

public sealed record BoqColumn(string Letter, string Header);

// A sheet as the upload screen shows it: the columns to choose from and what was found.
public sealed record BoqSheetLayout(string Sheet, BoqSheetMapping? Detected, int SuggestedHeaderRow, IReadOnlyList<BoqColumn> Columns, bool Hidden);

public static partial class BoqHeaderDetector
{
    // A column that is not in the sheet reads as blank: this is the last column of an Excel sheet.
    public const string Absent = "XFD";
    private const int MaxHeaderRow = 60, MaxMappedRow = 1000, MaxColumns = 60, MaxHeaderText = 40;

    // Checked in this order, so "Unit price" is a price and not a unit.
    private static readonly (string Role, Func<string, bool> Matches)[] Roles =
    [
        ("Amount", text => Has(text, "thanhtien", "amount")),
        ("UnitPrice", text => Has(text, "dongia", "dgia", "unitrate", "price") && !IsCode(text)),
        ("Quantity", text => Has(text, "khoiluong", "soluong", "qty", "quantity") || text == "kl" || text == "sl" || text.StartsWith("kl", StringComparison.Ordinal)),
        ("Unit", text => Has(text, "dvt", "donvi", "dvi", "unit")),
        ("Description", text => Has(text, "diengiai", "noidung", "congviec", "hangmuc", "danhmuc", "mota", "tenvattu", "tenhang", "vattu", "thietbi", "description", "workscope", "interpretation") && !IsCode(text)),
        ("Stt", text => text is "no" or "tt" || text.Contains("stt", StringComparison.Ordinal)),
    ];

    // A repeated title row inside a sheet ("KL", "Số lượng") is a heading, not a quantity.
    public static bool IsQuantityTitle(string text) => Key(text) is { Length: > 0 } key && Roles.First(role => role.Role == "Quantity").Matches(key);

    // A page-break row that repeats the column titles: three or more of its cells are titles.
    public static bool IsTitleRow(IXLWorksheet sheet, int row) => RolesIn(sheet, row, MaxColumns).Count >= 3;

    // "Mã hiệu đơn giá" or "Mã công việc" is a code column, not the price or the name.
    private static bool IsCode(string text) => new[] { "mahieu", "macongviec", "mahang", "madinhmuc", "mavattu", "masocv" }.Any(prefix => text.StartsWith(prefix, StringComparison.Ordinal));

    // shortcut: only the first price column is found, so a sheet with material and labour price columns
    // under one "Đơn giá" heading reads the first and warns when the amount differs; upgrade by choosing columns.
    public static BoqSheetMapping? Detect(IXLWorksheet sheet)
    {
        var columns = ColumnCount(sheet);
        var (row, found) = BestHeaderRow(sheet, columns);
        if (found.Count == 0) return null;
        var headerRow = row;
        foreach (var role in Roles.Select(item => item.Role).Where(role => !found.ContainsKey(role)))
            foreach (var near in new[] { row - 1, row + 1, row + 2 }.Where(near => near >= 1))
            {
                // A title row only: a row of items is not searched, and a column already taken keeps its role.
                if (found.TryGetValue("Quantity", out var quantity) && sheet.Cell(near, XLHelper.GetColumnNumberFromLetter(quantity)).Value.IsNumber) continue;
                var nearby = RolesIn(sheet, near, columns);
                if (!nearby.TryGetValue(role, out var letter) || found.ContainsValue(letter)) continue;
                found[role] = letter;
                headerRow = Math.Max(headerRow, near);
                break;
            }
        return found.ContainsKey("Description") && found.ContainsKey("Quantity")
            ? new(sheet.Name, headerRow, found.GetValueOrDefault("Stt"), found["Description"], found.GetValueOrDefault("Unit"),
                found["Quantity"], found.GetValueOrDefault("UnitPrice"), found.GetValueOrDefault("Amount"))
            : null;
    }

    public static IReadOnlyList<BoqSheetLayout> Layouts(XLWorkbook book) => book.Worksheets.Select(sheet =>
    {
        var detected = Detect(sheet);
        var count = ColumnCount(sheet);
        var row = detected?.HeaderRow ?? BestHeaderRow(sheet, count).Row;
        var columns = Enumerable.Range(1, count)
            .Select(number => new BoqColumn(XLHelper.GetColumnLetterFromNumber(number), HeaderText(sheet, row, number)))
            .ToList();
        return new BoqSheetLayout(sheet.Name, detected, row, columns, sheet.Visibility != XLWorksheetVisibility.Visible);
    }).ToList();

    // A row of the template's own profile can differ from the real sheet; this reads the sheet as it is.
    public static BoqTemplateSheet Profile(BoqSheetMapping map, BoqTemplateSheet? template = null) => new()
    {
        Name = map.Sheet,
        FirstRow = map.HeaderRow + 1,
        SttColumn = map.Stt ?? Absent,
        DescriptionColumn = map.Description,
        UnitColumn = map.Unit ?? Absent,
        QuantityColumn = map.Quantity,
        UnitPriceColumn = map.UnitPrice ?? Absent,
        AmountColumn = map.Amount ?? Absent,
        ItemsByQuantity = true,
        TotalLabel = template?.TotalLabel ?? string.Empty,
        SubtotalPrefix = template?.SubtotalPrefix ?? string.Empty,
        DescriptionFirstLine = template?.DescriptionFirstLine ?? false,
    };

    // The chosen columns are checked on the server: a sheet that exists, real columns, no column used twice,
    // and the two columns every item needs.
    public static void Validate(XLWorkbook book, IReadOnlyList<BoqSheetMapping> mapping)
    {
        var sheets = book.Worksheets.Select(sheet => sheet.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var map in mapping)
        {
            var columns = new[] { map.Stt, map.Description, map.Unit, map.Quantity, map.UnitPrice, map.Amount }
                .Where(column => column != null).Select(column => column!.ToUpperInvariant()).ToList();
            if (!sheets.Contains(map.Sheet) || map.HeaderRow is < 1 or > MaxMappedRow ||
                string.IsNullOrEmpty(map.Description) || string.IsNullOrEmpty(map.Quantity) ||
                columns.Any(column => !ColumnName().IsMatch(column) || column.Length == 3 && string.CompareOrdinal(column, Absent) > 0) ||
                columns.Distinct().Count() != columns.Count)
                throw new BoqWorkbookException("mapping");
        }
        if (mapping.Select(map => map.Sheet).Distinct(StringComparer.OrdinalIgnoreCase).Count() != mapping.Count)
            throw new BoqWorkbookException("mapping");
    }

    private static int ColumnCount(IXLWorksheet sheet) =>
        Math.Min(sheet.LastColumnUsed(XLCellsUsedOptions.Contents)?.ColumnNumber() ?? 0, MaxColumns);

    private static (int Row, Dictionary<string, string> Found) BestHeaderRow(IXLWorksheet sheet, int columns)
    {
        var last = Math.Min(sheet.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 0, MaxHeaderRow);
        var best = (Row: 1, Found: new Dictionary<string, string>());
        for (var row = 1; row <= last; row++)
        {
            var found = RolesIn(sheet, row, columns);
            if (found.Count > best.Found.Count) best = (row, found);
        }
        // No titles found: suggest the row with the most text, so the person can start from there.
        if (best.Found.Count == 0 && last > 0)
            best.Row = Enumerable.Range(1, last).MaxBy(row => Enumerable.Range(1, columns)
                .Count(column => HeaderText(sheet, row, column).Length > 0));
        return best;
    }

    // The first (leftmost) column of each role in one row. Quantity takes the last: "SL" and "Dài" columns
    // that multiply into a "KL tổng" column come before the total the item is counted by.
    private static Dictionary<string, string> RolesIn(IXLWorksheet sheet, int row, int columns)
    {
        var found = new Dictionary<string, string>();
        for (var column = 1; column <= columns; column++)
        {
            var text = Key(HeaderText(sheet, row, column));
            if (text.Length == 0) continue;
            var role = Roles.FirstOrDefault(item => item.Matches(text)).Role;
            if (role == "Quantity") found[role] = XLHelper.GetColumnLetterFromNumber(column);
            else if (role != null) found.TryAdd(role, XLHelper.GetColumnLetterFromNumber(column));
        }
        return found;
    }

    private static string HeaderText(IXLWorksheet sheet, int row, int column)
    {
        var cell = sheet.Cell(row, column);
        var value = cell.HasFormula ? cell.CachedValue : cell.Value;
        var text = value.IsText ? value.GetText().Trim() : value.IsNumber ? value.GetNumber().ToString(CultureInfo.InvariantCulture) : "";
        return text.Length <= MaxHeaderText ? text : text[..MaxHeaderText];
    }

    private static bool Has(string text, params string[] keys) => keys.Any(key => text.Contains(key, StringComparison.Ordinal));

    // Lower case, no accents or marks: "Đơn Giá / Unit Price" becomes "dongiaunitprice".
    private static string Key(string text)
    {
        var plain = new StringBuilder();
        foreach (var letter in text.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD))
            if (char.IsLetterOrDigit(letter)) plain.Append(char.ToLowerInvariant(letter));
        return plain.ToString();
    }

    [GeneratedRegex("^[A-Z]{1,3}$")]
    private static partial Regex ColumnName();
}
