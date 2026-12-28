using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

// Header-driven templates (BMA, 18 columns): row 1 of every sheet names the columns, so any sheet that has the
// required titles is read and the sheet name never matters (FR-039 to FR-043). The fixed templates keep their own
// reader in ProjectBoqWorkbookParser.cs.
public static partial class ProjectBoqWorkbookParser
{
    // Positions in BoqTemplate.HeaderColumns (templates.json lists the titles in this order).
    private const int ColIndex = 0, ColCustomerCode = 1, ColName = 2, ColUnit = 3, ColBrand = 4, ColQuantity = 5, ColUnitPrice = 6,
        ColMaterialUnitPrice = 7, ColLabourUnitPrice = 8, ColAmount = 9, ColMaterialAmount = 10, ColLabourAmount = 11,
        ColPlannedMaterial = 12, ColPlannedLabour = 13, ColPlannedMachine = 14, ColWorkCode = 15, ColNote = 16, ColIsMaterial = 17;
    private const int MaxCustomerCode = 80, MaxBrand = 200, MaxNote = 1000, MaxWorkCode = 80;
    private const decimal MaxAmount = 99999999999999m; // the largest value of the amount column, decimal(18,4)

    private static void ReadByHeaders(XLWorkbook book, BoqTemplate template, BoqWorkbookParseResult result)
    {
        // The unique index on revision and item code is case-insensitive, so duplicates are found the same way.
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in book.Worksheets)
        {
            var columns = FindColumns(sheet, template, result);
            if (columns != null) ReadHeaderSheet(sheet, template, columns, codes, result);
        }
        if (!result.IsValid) return;
        if (result.Sheets.Count == 0)
        {
            // Name the sheets that were not read: "enter quantities" alone is wrong advice for them.
            result.Warnings.Where(warning => warning.Code.StartsWith("headerSheet", StringComparison.Ordinal)).ToList().ForEach(result.Add);
            if (result.IsValid) result.Add(new("noRows"));
        }
        else if (result.Lines.Count == 0) result.Add(new("noRows"));
    }

    // The column of each template title in row 1 (index = position in HeaderColumns, 0 = the sheet has no such column),
    // or null when the sheet cannot be read: a required title is missing, repeated or out of order.
    private static int[]? FindColumns(IXLWorksheet sheet, BoqTemplate template, BoqWorkbookParseResult result)
    {
        var found = new Dictionary<string, List<int>>();
        var lastColumn = Math.Min(sheet.Row(1).LastCellUsed(XLCellsUsedOptions.Contents)?.Address.ColumnNumber ?? 0, MaxColumns);
        for (var column = 1; column <= lastColumn; column++)
        {
            var title = Fold(Text(sheet.Cell(1, column)));
            if (title.Length > 0) (found.TryGetValue(title, out var list) ? list : found[title] = []).Add(column);
        }
        var columns = new int[template.HeaderColumns.Count];
        for (var index = 0; index < columns.Length; index++)
            columns[index] = found.TryGetValue(Fold(template.HeaderColumns[index]), out var at) ? at[0] : 0;
        var previous = 0;
        foreach (var title in template.RequiredHeaders)
        {
            var index = template.HeaderColumns.IndexOf(title);
            var at = found.GetValueOrDefault(Fold(title));
            if (at == null) return Skip("headerSheetSkipped", title);
            if (at.Count > 1) return Skip("headerSheetRepeated", title);
            if (columns[index] < previous) return Skip("headerSheetOrder", title);
            previous = columns[index];
        }
        foreach (var index in Enumerable.Range(0, columns.Length).Where(index => columns[index] == 0))
            result.Warn(new("columnMissing", sheet.Name, Limit: template.HeaderColumns[index]));
        var known = template.HeaderColumns.Select(Fold).ToHashSet();
        foreach (var (title, at) in found)
            foreach (var column in at.Skip(known.Contains(title) ? 1 : 0))
                result.Warn(new("columnIgnored", sheet.Name, Limit: Text(sheet.Cell(1, column))));
        return columns;

        int[]? Skip(string code, string title)
        {
            result.Warn(new(code, sheet.Name, Limit: title));
            return null;
        }
    }

    private static void ReadHeaderSheet(IXLWorksheet sheet, BoqTemplate template, int[] columns, HashSet<string> codes, BoqWorkbookParseResult result)
    {
        string Address(int title, int row) => $"{XLHelper.GetColumnLetterFromNumber(columns[title])}{row}";
        IXLCell Cell(int title, int row) => sheet.Cell(Address(title, row));
        var last = sheet.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 1;
        string? group = null;
        int items = 0, skipped = 0, missingPrices = 0, missingUnits = 0, negatives = 0;
        decimal total = 0;
        for (var row = 2; row <= last; row++)
        {
            var name = Text(Cell(ColName, row));
            var unit = Text(Cell(ColUnit, row));
            var hasQuantity = HasData(Cell(ColQuantity, row));
            var hasPrice = HasData(Cell(ColUnitPrice, row));
            var hasAmount = HasData(Cell(ColAmount, row));
            if (unit.Length == 0)
            {
                if (!hasQuantity && !hasPrice && !hasAmount)
                {
                    if (name.Length > 0) group = name;
                    continue;
                }
                // Quantity and price without a unit is still an item; any other mix of numbers is not readable.
                if (!hasQuantity || !hasPrice)
                {
                    result.Warn(new("rowIncomplete", sheet.Name, Address(hasQuantity ? ColQuantity : hasPrice ? ColUnitPrice : ColAmount, row)));
                    skipped++;
                    continue;
                }
                result.Warn(new("unitMissing", sheet.Name, Address(ColUnit, row)));
            }
            // FR-039: the text Excel shows, so a number cell formatted as 1.10 stays 1.10 and never collides with 1.1.
            var stt = Cell(ColIndex, row).GetFormattedString().Trim();
            if (stt.Length == 0)
            {
                result.Warn(new("itemNumberMissing", sheet.Name, Address(ColIndex, row)));
                skipped++;
                continue;
            }
            stt = Truncate(stt, MaxStt);
            var quantityCell = Address(ColQuantity, row);
            var quantity = Number(sheet, quantityCell, out var badQuantity, allowNegative: true);
            if (badQuantity)
            {
                result.Warn(new("quantityUnreadable", sheet.Name, quantityCell));
                skipped++;
                continue;
            }
            if (quantity is null or 0) result.Warn(new("quantityZero", sheet.Name, quantityCell));
            else if (quantity < 0)
            {
                result.Warn(new("quantityNegative", sheet.Name, quantityCell));
                negatives++;
            }
            var (price, amount) = ReadMoney(sheet, columns, row, quantity ?? 0, template.AmountTolerance, result);
            if (price == null) missingPrices++;
            if (unit.Length == 0) missingUnits++;
            else if (unit.Length > MaxUnit)
            {
                result.Warn(new("textBlanked", sheet.Name, Address(ColUnit, row)));
                unit = "";
                missingUnits++;
            }
            if (name.Length == 0) result.Add(new("descriptionRequired", sheet.Name, Address(ColName, row)));
            else if (name.Length > MaxDescription)
            {
                result.Warn(new("textBlanked", sheet.Name, Address(ColName, row)));
                name = "";
            }
            var code = ItemCode(sheet.Name, stt, codes, result, Address(ColIndex, row));
            items++;
            total += amount;
            result.Lines.Add(new(code, sheet.Name, row, stt, group, name, unit, quantity ?? 0, price, amount,
                ReadDetail(sheet, columns, row, result)));
        }
        result.Sheets.Add(new(sheet.Name, items, skipped, missingPrices, missingUnits, total, negatives));
    }

    // FR-039: a blank or 0 unit price means "no price yet" (amount 0, counted in the sheet summary, no warning per line:
    // the upload preview and the line label already say so). With a price, the file's Thành tiền is kept even
    // when it differs from quantity × price (a warning), and quantity × price stands in when the file has none.
    private static (decimal? Price, decimal Amount) ReadMoney(
        IXLWorksheet sheet, int[] columns, int row, decimal quantity, decimal tolerance, BoqWorkbookParseResult result)
    {
        var priceCell = $"{XLHelper.GetColumnLetterFromNumber(columns[ColUnitPrice])}{row}";
        var amountCell = $"{XLHelper.GetColumnLetterFromNumber(columns[ColAmount])}{row}";
        // Only a quantity may be negative (a discount or VO reduction); a negative price is an unreadable cell.
        var unitPrice = Number(sheet, priceCell, out var badPrice, allowNegative: false);
        var price = decimal.Round(unitPrice ?? 0, 4, MidpointRounding.AwayFromZero);
        // quantity × price must fit the amount column (decimal 18,4), or the save would fail without a readable message.
        var expected = decimal.Round(quantity * price, 4, MidpointRounding.AwayFromZero);
        if (!badPrice && Math.Abs(expected) > MaxAmount) badPrice = true;
        if (badPrice) result.Warn(new("priceUnreadable", sheet.Name, priceCell));
        if (badPrice || unitPrice is null or 0) return (null, 0);
        var fileAmount = Number(sheet, amountCell, out var badAmount, allowNegative: quantity < 0);
        if (badAmount || fileAmount is null)
        {
            result.Warn(new("amountMismatch", sheet.Name, amountCell));
            return (price, expected);
        }
        // Compare with the cells' full values: rounding the quantity to the stored 6 decimals can move
        // quantity × price past the tolerance.
        if (Math.Abs(fileAmount.Value - Stored(sheet, $"{XLHelper.GetColumnLetterFromNumber(columns[ColQuantity])}{row}") * Stored(sheet, priceCell)) > tolerance)
            result.Warn(new("amountMismatch", sheet.Name, amountCell));
        return (price, decimal.Round(fileAmount.Value, 4, MidpointRounding.AwayFromZero));
    }

    // FR-043: sheet name, a dash and the Chỉ mục; a repeat gets "#2", "#3" in file order. A sheet name (31) plus a Chỉ mục
    // (30) and a suffix always fit the 80 characters of the column.
    private static string ItemCode(string sheetName, string stt, HashSet<string> codes, BoqWorkbookParseResult result, string cell)
    {
        var code = $"{sheetName}-{stt}";
        for (var number = 2; !codes.Add(code); number++)
        {
            code = $"{sheetName}-{stt}#{number}";
            if (number == 2) result.Warn(new("codeDuplicated", sheetName, cell));
        }
        return code;
    }

    // FR-044: the other columns, as in the file. Text too long or a number that cannot be read is left blank.
    private static BoqLineDetail ReadDetail(IXLWorksheet sheet, int[] columns, int row, BoqWorkbookParseResult result)
    {
        string? Optional(int title, int max)
        {
            if (columns[title] == 0) return null;
            var cell = sheet.Cell(row, columns[title]);
            var text = Text(cell);
            if (text.Length == 0) return null;
            if (text.Length <= max) return text;
            result.Warn(new("textBlanked", sheet.Name, cell.Address.ToStringRelative()));
            return null;
        }
        decimal? Money(int title)
        {
            if (columns[title] == 0) return null;
            var address = sheet.Cell(row, columns[title]).Address.ToStringRelative();
            var value = Number(sheet, address, out var bad, allowNegative: true);
            if (bad) result.Warn(new("textBlanked", sheet.Name, address));
            return value is { } number ? decimal.Round(number, 4, MidpointRounding.AwayFromZero) : null;
        }
        return new(Optional(ColCustomerCode, MaxCustomerCode), Optional(ColBrand, MaxBrand), Optional(ColNote, MaxNote),
            Optional(ColWorkCode, MaxWorkCode), columns[ColIsMaterial] != 0 && HasAnyValue(sheet.Cell(row, columns[ColIsMaterial])),
            Money(ColMaterialUnitPrice), Money(ColLabourUnitPrice), Money(ColMaterialAmount), Money(ColLabourAmount),
            Money(ColPlannedMaterial), Money(ColPlannedLabour), Money(ColPlannedMachine));
    }

    // Any value counts, a tick box (TRUE) included; blank and spaces do not.
    private static bool HasAnyValue(IXLCell cell)
    {
        var value = cell.HasFormula ? cell.CachedValue : cell.Value;
        return !(value.IsBlank || value.IsText && string.IsNullOrWhiteSpace(value.GetText()));
    }

    // A subtotal formula on a group row stores 0 or nothing: only a cell that shows a value counts as data.
    private static bool HasData(IXLCell cell) => Text(cell) is not ("" or "0");

    // Titles match without accents, case or spaces (FR-040).
    private static string Fold(string text)
    {
        var builder = new StringBuilder();
        foreach (var character in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark || char.IsWhiteSpace(character)) continue;
            builder.Append(character is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(character));
        }
        return builder.ToString();
    }
}
