using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed record BoqWorkbookIssue(string Code, string? Sheet = null, string? Cell = null, string? Limit = null);

public sealed record BoqWorkbookLine(
    string ItemCode, string SheetName, int SourceRow, string? Stt, string? GroupName,
    string Description, string Unit, decimal Quantity, decimal? UnitPrice, decimal Amount, BoqLineDetail? Detail = null);

public sealed record BoqWorkbookSheetSummary(
    string Name, int ItemCount, int SkippedCount, int MissingPriceCount, int MissingUnitCount, decimal Total, int NegativeQuantityCount = 0);

public sealed class BoqWorkbookParseResult
{
    public const int MaxReportedIssues = 200;
    public List<BoqWorkbookIssue> Issues { get; } = [];
    public int IssueCount { get; private set; }
    public List<BoqWorkbookLine> Lines { get; } = [];
    public List<BoqWorkbookSheetSummary> Sheets { get; } = [];
    // Parts of the template the file does not have; the uploader confirms them before the import (FR-004a).
    public List<BoqWorkbookIssue> Warnings { get; } = [];
    public int WarningCount { get; private set; }
    public string Sha256 { get; set; } = string.Empty;
    public bool IsValid => IssueCount == 0;

    public void Add(BoqWorkbookIssue issue)
    {
        IssueCount++;
        if (Issues.Count < MaxReportedIssues) Issues.Add(issue);
    }

    public void Warn(BoqWorkbookIssue warning)
    {
        WarningCount++;
        // Cap only cell notices, so many bad cells never hide a missing sheet or column.
        if (warning.Cell == null || Warnings.Count(reported => reported.Cell != null) < MaxReportedIssues) Warnings.Add(warning);
    }
}

// A template sheet's column titles, and the "STT|description" of its rows (index = row number).
public sealed record BoqSheetShape(IReadOnlyList<BoqColumnTitle> Columns, IReadOnlyList<string> Rows);

// A column's title rows, normalized (a merged title counts in every column it covers), the row of the template's
// own title cell for that column (-1 when it has none), and the text to show.
public sealed record BoqColumnTitle(IReadOnlyList<string> Rows, int Own, string Label)
{
    public string Full { get; } = string.Join("|", Rows);
    public string Bottom { get; } = Rows.LastOrDefault(text => text.Length > 0) ?? "";
}

public sealed class BoqWorkbookException(string code, BoqWorkbookParseResult? result = null, string? limit = null) : Exception($"BOQ workbook: {code}")
{
    public string Code { get; } = code;
    public BoqWorkbookParseResult? Result { get; } = result;
    public string? Limit { get; } = limit;
}

public sealed record BoqOutlineRow(int Row, string? Stt, string Description, string? Unit, string Kind);

public sealed record BoqOutlineSheet(string Name, bool IsData, int ItemCount, IReadOnlyList<BoqOutlineRow> Rows);

public static partial class ProjectBoqWorkbookParser
{
    public const long MaxFileBytes = 20 * 1024 * 1024;
    private const int MaxZipEntries = 500, MaxDescription = 500, MaxUnit = 50, MaxStt = 30, MaxColumns = 60;
    // A template column the file does not have reads as blank: this is the last column of an Excel sheet.
    private const string Absent = "XFD";
    private const long MaxExpandedBytes = 200L * 1024 * 1024;
    private const decimal MaxNumber = 999999999999m;

    public static BoqWorkbookParseResult Parse(byte[] content, BoqTemplate template)
    {
        EnsureSafe(content);
        var result = new BoqWorkbookParseResult { Sha256 = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant() };
        XLWorkbook book;
        try { book = new XLWorkbook(new MemoryStream(content)); }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentException or FormatException or IOException or ObjectDisposedException)
        { throw new BoqWorkbookException("file"); }
        using (book)
        {
            if (template.IsHeaderDriven)
            {
                ReadByHeaders(book, template, result);
                return result;
            }
            var expected = template.Sheets.Select(sheet => sheet.Name).Concat(template.IgnoredSheets).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // Added sheets are not read (owner decision 2026-12-08).
            foreach (var extra in book.Worksheets.Where(sheet => !expected.Contains(sheet.Name)))
                result.Warn(new("unknownSheet", extra.Name));
            for (var index = 0; index < template.Sheets.Count; index++)
                ReadSheet(book, template, template.Sheets[index], index + 1, result);
        }
        if (result.IsValid && result.Lines.Count == 0)
        {
            // Name the sheets that were not read: "enter quantities" alone is wrong advice for them.
            var anyRead = result.Sheets.Count > 0;
            var unread = result.Warnings.Where(warning => warning.Code is "sheetNotRead" or "rowSkipped" || !anyRead && warning.Code == "sheetMissing").ToList();
            unread.ForEach(result.Add);
            if (anyRead || unread.Count == 0) result.Add(new("noRows"));
        }
        return result;
    }

    private static void ReadSheet(XLWorkbook book, BoqTemplate template, BoqTemplateSheet profile, int sheetNumber, BoqWorkbookParseResult result)
    {
        if (!book.TryGetWorksheet(profile.Name, out var sheet)) { result.Warn(new("sheetMissing", profile.Name)); return; }
        var tolerance = template.AmountTolerance;
        var shape = ProjectBoqTemplateCatalog.Shapes(template)[profile.Name];
        var original = profile;
        if (profile.Headers.Any(header => Normalize(Text(sheet.Cell(header.Key))) != Normalize(header.Value)))
        {
            var moved = Relocate(sheet, profile, shape.Columns, result);
            if (moved == null) { result.Warn(new("sheetNotRead", profile.Name)); return; }
            profile = moved;
        }
        WarnAddedColumns(sheet, original, profile, shape.Columns, result);
        var (firstRow, totalCell) = Anchor(sheet, original, profile, shape.Rows);

        var last = sheet.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 0;
        string? group = null;
        int items = 0, skipped = 0, missingPrices = 0, missingUnits = 0;
        // excluded: file amounts of rows left out or left unpriced for a bad cell; the file total may include them.
        decimal total = 0, excluded = 0;
        // Without the unit or measurement column an unused item or a measurement line looks like a heading.
        // Added rows are not supported, so a real heading is one the template has.
        var headings = profile.UnitColumn == Absent || profile.MeasurementColumn == Absent
            ? ProjectBoqTemplateCatalog.Outline(template).First(outline => outline.Name.Equals(profile.Name, StringComparison.OrdinalIgnoreCase))
                .Rows.Where(outline => outline.Kind == "group").Select(outline => Normalize(outline.Description)).ToHashSet()
            : null;
        for (var row = firstRow; row <= last; row++)
        {
            var stt = Text(sheet.Cell($"{profile.SttColumn}{row}"));
            var description = Description(sheet, profile, row);
            var normalized = Normalize(description);
            if (IsTotal(profile, normalized, stt))
            {
                totalCell = $"{profile.AmountColumn}{row}";
                break;
            }
            var unit = Text(sheet.Cell($"{profile.UnitColumn}{row}"));
            // A broken item number (=A15+1 after a deleted row) is left blank; the row stays an item.
            var brokenStt = !profile.ItemsWithoutStt && Broken(sheet.Cell($"{profile.SttColumn}{row}")) &&
                Filled(sheet.Cell($"{profile.QuantityColumn}{row}"));
            var isItem = brokenStt || IsItem(sheet, profile, row, stt, unit);
            // Measurement quantities can be negative (openings deducted from a wall), so they are not read.
            var templateHeading = headings?.Contains(normalized) == true && !Filled(sheet.Cell($"{profile.QuantityColumn}{row}"));
            if (!isItem && !templateHeading && IsMeasurement(sheet, profile, row, last))
            {
                if (HasPrice(sheet, profile, row)) result.Add(new("sttRequired", profile.Name, $"{profile.SttColumn}{row}"));
                continue;
            }
            // Section rows repeat the column labels, so text there is not a data error.
            var quantityCell = $"{profile.QuantityColumn}{row}";
            var quantity = Number(sheet, quantityCell, out var badQuantity, allowText: !isItem);
            if (!isItem)
            {
                // Without item numbers a heading may carry a count, such as 41 manholes; it has no price.
                if (badQuantity && (HasPrice(sheet, profile, row) || Filled(sheet.Cell($"{profile.AmountColumn}{row}"))))
                {
                    result.Warn(new("rowSkipped", profile.Name, quantityCell));
                    // A priced row is an item whose amount the file total holds; without a price it is a subtotal.
                    if (HasPrice(sheet, profile, row)) excluded += Stored(sheet, $"{profile.AmountColumn}{row}");
                }
                else if (quantity is > 0 && !profile.ItemsWithoutStt) result.Add(new("sttRequired", profile.Name, $"{profile.SttColumn}{row}"));
                else if (description.Length > 0 && !IsSubtotal(profile, normalized) && headings?.Contains(normalized) != false) group = description;
                continue;
            }
            var amountCell = $"{profile.AmountColumn}{row}";
            // Cell errors never block (owner decision 2026-12-08): a bad quantity drops the row, a bad price or
            // amount leaves it unpriced, bad text is left blank. Each is named for the uploader to confirm.
            if (badQuantity)
            {
                result.Warn(new("rowSkipped", profile.Name, quantityCell));
                excluded += Stored(sheet, amountCell);
                continue;
            }
            if (quantity is null or 0) { skipped++; continue; }
            var unitPrice = UnitPrice(sheet, profile, row, out var badMoney);
            var price = unitPrice.HasValue ? decimal.Round(unitPrice.Value, 4, MidpointRounding.AwayFromZero) : (decimal?)null;
            var before = result.IssueCount;
            if (brokenStt) result.Warn(new("textBlanked", profile.Name, $"{profile.SttColumn}{row}"));
            var descriptionCell = $"{profile.DescriptionColumn}{row}";
            var brokenName = Broken(sheet.Cell(descriptionCell));
            var specCell = profile.SpecColumn is { } spec ? $"{spec}{row}" : null;
            // An unreadable cell reads as empty already.
            if (brokenName) result.Warn(new("textBlanked", profile.Name, descriptionCell));
            else if (description.Length == 0) result.Add(new("descriptionRequired", profile.Name, descriptionCell));
            if (specCell != null && Broken(sheet.Cell(specCell))) result.Warn(new("textBlanked", profile.Name, specCell));
            if (description.Length > MaxDescription)
            {
                // The description joins name and specification: keep the name when only the specification is too long.
                var name = specCell == null ? description : Text(sheet.Cell(descriptionCell));
                var keepName = specCell != null && name.Length <= MaxDescription;
                result.Warn(new("textBlanked", profile.Name, keepName ? specCell : descriptionCell));
                description = keepName ? name : "";
            }
            if (Broken(sheet.Cell($"{profile.UnitColumn}{row}")) || unit.Length > MaxUnit)
            {
                result.Warn(new("textBlanked", profile.Name, $"{profile.UnitColumn}{row}"));
                unit = "";
            }
            var amount = decimal.Round(quantity.Value * (price ?? 0), 4, MidpointRounding.AwayFromZero);
            if (price.HasValue)
            {
                // Accounting layouts write "-" for a zero amount.
                var badAmount = false;
                var sourceAmount = Text(sheet.Cell(amountCell)) == "-" ? 0 : Number(sheet, amountCell, out badAmount);
                if (badAmount) badMoney = amountCell;
                else if (sourceAmount is null) result.Add(new("amountRequired", profile.Name, amountCell));
                // Compare with the cells' full values: rounding the quantity to the stored 6 decimals can
                // move quantity × price past the tolerance (126.40802308 t × 20,000,000 per t).
                else if (Math.Abs(sourceAmount.Value - Stored(sheet, quantityCell) * StoredPrice(sheet, profile, row)) > tolerance)
                    result.Add(new("amountMismatch", profile.Name, amountCell));
                // Keep the workbook's figure (GNF rounds each amount) so the lines add up to its total.
                if (sourceAmount.HasValue) amount = decimal.Round(sourceAmount.Value, 4, MidpointRounding.AwayFromZero);
            }
            if (badMoney != null)
            {
                result.Warn(new("priceUnreadable", profile.Name, badMoney));
                (price, amount) = (null, 0);
                excluded += Stored(sheet, amountCell);
            }
            if (price == null) missingPrices++;
            if (unit.Length == 0) missingUnits++;
            items++;
            total += amount;
            if (result.IssueCount != before) continue;
            result.Lines.Add(new($"S{sheetNumber:00}-R{row:0000}", profile.Name, row, Truncate(stt, MaxStt), group, description, unit, quantity.Value, price, amount));
        }
        if (totalCell == null) result.Warn(new("totalRowMissing", profile.Name));
        else
        {
            var sourceTotal = Number(sheet, totalCell, out var badTotal);
            var expected = profile.TotalDecimals is { } digits ? ExcelRound(total + excluded, digits) : total + excluded;
            if (badTotal) result.Warn(new("totalNotChecked", profile.Name, totalCell));
            else if (sourceTotal.HasValue && Math.Abs(sourceTotal.Value - expected) > tolerance)
                result.Add(new("totalMismatch", profile.Name, totalCell));
        }
        result.Sheets.Add(new(profile.Name, items, skipped, missingPrices, missingUnits, total));
    }

    // The title of each column of every template sheet, and the text of its fixed total row and the row below,
    // read from the template's own workbook.
    public static IReadOnlyDictionary<string, BoqSheetShape> Shapes(byte[] content, BoqTemplate template)
    {
        using var book = new XLWorkbook(new MemoryStream(content));
        return template.Sheets.ToDictionary(profile => profile.Name, profile =>
        {
            var sheet = book.Worksheet(profile.Name);
            var top = TitleRows(profile).Top;
            var columns = Enumerable.Range(1, LastColumn(sheet)).Select(column =>
            {
                var letter = XLHelper.GetColumnLetterFromNumber(column);
                var own = profile.Headers.Keys.FirstOrDefault(cell => Letters().Match(cell).Value == letter);
                return Title(sheet, profile, 0, column) with { Own = own == null ? -1 : RowOf(own) - top };
            }).ToList();
            return new BoqSheetShape(columns,
                Enumerable.Range(0, profile.FirstRow + AnchorRows).Select(row => row == 0 ? "|" : RowText(sheet, profile, row)).ToList());
        }, StringComparer.OrdinalIgnoreCase);
    }

    private static string RowText(IXLWorksheet sheet, BoqTemplateSheet profile, int row) =>
        $"{Normalize(Text(sheet.Cell($"{profile.SttColumn}{row}")))}|{Normalize(Text(sheet.Cell($"{profile.DescriptionColumn}{row}")))}";

    private const int AnchorRows = 60;

    // Where the items start and where the fixed total sits (GNF, Trọn gói, CSA) after the customer deleted rows
    // under the titles: both are found by the text of the template's own rows, never above the titles.
    private static (int FirstRow, string? TotalCell) Anchor(
        IXLWorksheet sheet, BoqTemplateSheet original, BoqTemplateSheet profile, IReadOnlyList<string> rows)
    {
        var shift = profile.FirstRow - original.FirstRow;
        var top = original.Headers.Keys.Max(RowOf) + 1;
        // Without the STT column only the item names can be compared.
        string Key(string text) => profile.SttColumn == Absent ? text[(text.IndexOf('|') + 1)..] : text == "|" ? "" : text;
        string FileKey(int row) => Key(RowText(sheet, profile, row));
        int? Find(string key, int from)
        {
            for (var row = from; row >= top + shift; row--)
                if (FileKey(row) == key) return row;
            return null;
        }

        var firstRow = profile.FirstRow;
        // The summary block repeats section names, so those cannot mark where the items start.
        var above = Enumerable.Range(top, Math.Max(original.FirstRow - top, 0)).Select(row => Key(rows[row])).ToHashSet();
        for (var row = original.FirstRow; row < rows.Count; row++)
        {
            var key = Key(rows[row]);
            if (key.Length == 0 || above.Contains(key) || Find(key, row + shift) is not { } found) continue;
            firstRow = Math.Min(firstRow, Math.Max(top + shift, found - (row - original.FirstRow)));
            break;
        }

        var totalCell = profile.TotalCell;
        if (totalCell == null) return (firstRow, null);
        var total = RowOf(original.TotalCell!);
        var label = Key(rows[total]);
        if (label.Length == 0) return (firstRow, totalCell);
        if (Find(label, total + shift) is { } moved) return (firstRow, $"{Letters().Match(totalCell).Value}{moved}");
        // The row is gone when a later template row moved up into its place; otherwise only its label changed.
        var here = FileKey(total + shift);
        var gone = here.Length > 0 && rows.Skip(total + 1).Any(text => Key(text) == here);
        return (firstRow, gone ? null : totalCell);
    }

    // The customer deleted columns, or rows above the titles: each template column is found in the file by its
    // title, in the template's order. A renamed title counts as deleted; a column without a template title is
    // not read (owner decisions 2026-12-08). Returns null when the item name, the quantity, a price or amount
    // column, or the STT that tells items apart is gone, or when repeated titles leave a read column unclear.
    private static BoqTemplateSheet? Relocate(
        IXLWorksheet sheet, BoqTemplateSheet profile, IReadOnlyList<BoqColumnTitle> titles, BoqWorkbookParseResult result)
    {
        var columns = LastColumn(sheet);
        (int Shift, int[] Map, int Score) best = (0, [], 0);
        // Rows deleted above the titles move them up; no shift wins a tie.
        for (var shift = 0; shift > -TitleRows(profile).Top; shift--)
        {
            var found = Enumerable.Range(1, columns).Select(column => Title(sheet, profile, shift, column)).ToList();
            var (map, score) = Align(titles, found);
            if (score > best.Score) best = (shift, map, score);
        }
        if (best.Score == 0) return null;
        var fileTitles = Enumerable.Range(1, columns).Select(column => Title(sheet, profile, best.Shift, column)).ToList();
        // Matching from the right as well shows where a repeated title ("Vật tư", "AMOUNT") could sit elsewhere.
        var fromRight = Align(titles.Reverse().ToList(), fileTitles.AsEnumerable().Reverse().ToList()).Map
            .Reverse().Select(column => column == 0 ? 0 : columns + 1 - column).ToArray();
        string? Find(string? letter)
        {
            if (letter == null) return null;
            var index = XLHelper.GetColumnNumberFromLetter(letter) - 1;
            return index < best.Map.Length && best.Map[index] > 0 ? XLHelper.GetColumnLetterFromNumber(best.Map[index]) : Absent;
        }
        var required = PriceColumns(profile).Append(profile.DescriptionColumn).Append(profile.QuantityColumn).Append(profile.AmountColumn)
            .Concat(profile.ItemsWithoutStt ? [] : [profile.SttColumn]).ToList();
        var read = required.Concat(new[] { profile.SttColumn, profile.SpecColumn, profile.UnitColumn, profile.MeasurementColumn }.OfType<string>()).Distinct().ToList();
        var unclear = read.Any(letter => XLHelper.GetColumnNumberFromLetter(letter) - 1 is var index &&
            index < best.Map.Length && best.Map[index] != fromRight[index]);
        if (unclear || required.Any(letter => Find(letter) == Absent)) return null;
        foreach (var letter in read.Where(letter => Find(letter) == Absent))
            result.Warn(new("columnMissing", profile.Name, Limit: titles[XLHelper.GetColumnNumberFromLetter(letter) - 1].Label));
        return new BoqTemplateSheet
        {
            Name = profile.Name,
            FirstRow = profile.FirstRow + best.Shift,
            SttColumn = Find(profile.SttColumn)!,
            DescriptionColumn = Find(profile.DescriptionColumn)!,
            DescriptionFirstLine = profile.DescriptionFirstLine,
            UnitColumn = Find(profile.UnitColumn)!,
            QuantityColumn = Find(profile.QuantityColumn)!,
            UnitPriceColumn = Find(profile.UnitPriceColumn)!,
            AmountColumn = Find(profile.AmountColumn)!,
            SubtotalPrefix = profile.SubtotalPrefix,
            TotalLabel = profile.TotalLabel,
            // The fixed total cell sits in the amount column (GNF J6, Trọn gói K8, CSA Q6).
            TotalCell = profile.TotalCell is { } total ? $"{Find(Letters().Match(total).Value)}{RowOf(total) + best.Shift}" : null,
            TotalDecimals = profile.TotalDecimals,
            ItemsWithoutStt = profile.ItemsWithoutStt,
            ExtraPriceColumns = profile.ExtraPriceColumns.Select(column => Find(column)!).ToList(),
            SpecColumn = Find(profile.SpecColumn),
            MeasurementRows = profile.MeasurementRows,
            MeasurementColumn = Find(profile.MeasurementColumn),
        };
    }

    // A titled column that is not read and is not one of the template's is the user's own: name it, it is not saved.
    private static void WarnAddedColumns(
        IXLWorksheet sheet, BoqTemplateSheet original, BoqTemplateSheet profile,
        IReadOnlyList<BoqColumnTitle> titles, BoqWorkbookParseResult result)
    {
        // A relocated profile has no header cells, so the title rows come from the original and its shift.
        var shift = profile.FirstRow - original.FirstRow;
        var read = PriceColumns(profile)
            .Concat(new[] { profile.SttColumn, profile.DescriptionColumn, profile.QuantityColumn, profile.AmountColumn,
                profile.UnitColumn, profile.SpecColumn, profile.MeasurementColumn }.OfType<string>())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Named when its lowest title is nowhere in the template, or when it repeats a template column once too often.
        var known = titles.SelectMany(title => title.Rows).ToHashSet();
        var expected = titles.GroupBy(title => title.Full).ToDictionary(group => group.Key, group => group.Count());
        var found = Enumerable.Range(1, LastColumn(sheet))
            .Select(column => (Letter: XLHelper.GetColumnLetterFromNumber(column), Title: Title(sheet, original, shift, column)))
            .ToList();
        var extra = found.GroupBy(column => column.Title.Full)
            .ToDictionary(group => group.Key, group => expected.TryGetValue(group.Key, out var count) ? group.Count() - count : 0);
        foreach (var (letter, title) in found.AsEnumerable().Reverse())
        {
            if (read.Contains(letter) || title.Bottom.Length == 0) continue;
            if (!known.Contains(title.Bottom) || extra[title.Full]-- > 0)
                result.Warn(new("columnIgnored", profile.Name, Limit: title.Label));
        }
    }

    // Longest run of template titles found in the file in the same order. A match on every title row scores 2;
    // a match on the column's own title cell (or, without one, its lowest title) scores 1. So "ĐƠN GIÁ / Vật tư"
    // is not taken for "THÀNH TIỀN / Vật tư", a merged title that lost its first column still matches, a column
    // whose last title row also holds the customer's first section (PCCC B15) still matches, and a renamed title
    // cell does not. Map[t] is the file column (1-based) or 0.
    private static (int[] Map, int Score) Align(IReadOnlyList<BoqColumnTitle> template, IReadOnlyList<BoqColumnTitle> file)
    {
        static int Weight(BoqColumnTitle wanted, BoqColumnTitle found) =>
            wanted.Bottom.Length == 0 ? 0 : wanted.Full == found.Full ? 2
            : (wanted.Own >= 0 ? wanted.Rows[wanted.Own] == found.Rows[wanted.Own] : wanted.Bottom == found.Bottom) ? 1 : 0;
        var best = new int[template.Count + 1, file.Count + 1];
        for (var t = template.Count - 1; t >= 0; t--)
            for (var f = file.Count - 1; f >= 0; f--)
            {
                var weight = Weight(template[t], file[f]);
                best[t, f] = Math.Max(Math.Max(best[t + 1, f], best[t, f + 1]), weight > 0 ? weight + best[t + 1, f + 1] : 0);
            }
        var map = new int[template.Count];
        for (int t = 0, f = 0; t < template.Count && f < file.Count;)
        {
            var weight = Weight(template[t], file[f]);
            if (weight > 0 && best[t, f] == weight + best[t + 1, f + 1]) map[t++] = ++f;
            else if (best[t + 1, f] >= best[t, f + 1]) t++;
            else f++;
        }
        return (map, best[0, 0]);
    }

    private static (int Top, int Bottom) TitleRows(BoqTemplateSheet profile)
    {
        var rows = profile.Headers.Keys.Select(RowOf).ToList();
        return (rows.Min(), rows.Max());
    }

    private static int RowOf(string cell) => int.Parse(Digits().Match(cell).Value, CultureInfo.InvariantCulture);

    private static int LastColumn(IXLWorksheet sheet) =>
        Math.Min(sheet.LastColumnUsed(XLCellsUsedOptions.Contents)?.ColumnNumber() ?? 0, MaxColumns);

    private static BoqColumnTitle Title(IXLWorksheet sheet, BoqTemplateSheet profile, int shift, int column)
    {
        var (top, bottom) = TitleRows(profile);
        var texts = Enumerable.Range(top + shift, bottom - top + 1).Select(row =>
        {
            var cell = sheet.Cell(row, column);
            return Text(cell.IsMerged() ? cell.MergedRange().FirstCell() : cell);
        }).ToList();
        return new(texts.Select(Normalize).ToList(), -1, (texts.LastOrDefault(text => text.Length > 0) ?? "").Replace("\n", " "));
    }

    // The structure of every sheet in a template, read with the same row rules as Parse:
    // item rule (whole-number STT, or the profile's unnumbered rule), subtotal prefix = subtotal,
    // other text = group, total label ends the sheet.
    // Sheets outside the profile (cover, summary) are listed without rows.
    public static IReadOnlyList<BoqOutlineSheet> Outline(byte[] content, BoqTemplate template)
    {
        using var book = new XLWorkbook(new MemoryStream(content));
        // A header-driven template is one blank sheet that holds the titles.
        if (template.IsHeaderDriven) return book.Worksheets.Select(sheet => new BoqOutlineSheet(sheet.Name, true, 0, [])).ToList();
        var profiles = template.Sheets.ToDictionary(sheet => sheet.Name, StringComparer.OrdinalIgnoreCase);
        return book.Worksheets.Select(sheet => profiles.TryGetValue(sheet.Name, out var profile)
            ? OutlineSheet(sheet, profile)
            : new BoqOutlineSheet(sheet.Name, false, 0, [])).ToList();
    }

    private static BoqOutlineSheet OutlineSheet(IXLWorksheet sheet, BoqTemplateSheet profile)
    {
        var rows = new List<BoqOutlineRow>();
        var headerStt = Normalize(profile.Headers.FirstOrDefault(header => header.Key.StartsWith(profile.SttColumn, StringComparison.OrdinalIgnoreCase)).Value ?? "");
        var last = sheet.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 0;
        for (var row = profile.FirstRow; row <= last; row++)
        {
            var stt = Text(sheet.Cell($"{profile.SttColumn}{row}"));
            var description = Description(sheet, profile, row);
            var normalized = Normalize(description);
            if (IsTotal(profile, normalized, stt))
            {
                rows.Add(new(row, null, description.Length > 0 ? description : stt, null, "total"));
                break;
            }
            // Repeated column headings between sections are layout, not content.
            if (description.Length == 0 || headerStt.Length > 0 && Normalize(stt) == headerStt) continue;
            var unit = Text(sheet.Cell($"{profile.UnitColumn}{row}"));
            var isItem = IsItem(sheet, profile, row, stt, unit);
            if (!isItem && IsMeasurement(sheet, profile, row, last)) continue;
            var kind = isItem ? "item" : IsSubtotal(profile, normalized) ? "subtotal" : "group";
            rows.Add(new(row, stt.Length == 0 ? null : stt, description, kind == "item" && unit.Length > 0 ? unit : null, kind));
        }
        return new BoqOutlineSheet(sheet.Name, true, rows.Count(row => row.Kind == "item"), rows);
    }

    // Reads a numeric cell through Excel's stored result; never recalculates the workbook. bad: a formula
    // error or missing result, a negative or too large number, or text where a number belongs.
    private static decimal? Number(IXLWorksheet sheet, string address, out bool bad, bool allowText = false, bool allowNegative = false)
    {
        var cell = sheet.Cell(address);
        var value = cell.HasFormula ? cell.CachedValue : cell.Value;
        bad = Broken(cell);
        if (bad || value.IsBlank) return null;
        if (value.IsText)
        {
            // A formula may return "" for a row that is not filled in yet.
            bad = !allowText && value.GetText().Trim().Length > 0;
            return null;
        }
        bad = !value.IsNumber || !allowNegative && value.GetNumber() < 0 || Math.Abs(value.GetNumber()) > (double)MaxNumber;
        return bad ? null : decimal.Round((decimal)value.GetNumber(), 6, MidpointRounding.AwayFromZero);
    }

    // A formula error or a formula without a stored result.
    private static bool Broken(IXLCell cell)
    {
        var value = cell.HasFormula ? cell.CachedValue : cell.Value;
        return value.IsError || cell.HasFormula && value.IsBlank;
    }

    private static bool IsItem(IXLWorksheet sheet, BoqTemplateSheet profile, int row, string stt, string unit) =>
        !profile.ItemsWithoutStt ? IsNumberedItem(stt, unit)
            : (HasPrice(sheet, profile, row) || Filled(sheet.Cell($"{profile.AmountColumn}{row}")))
              && (unit.Length > 0 || Filled(sheet.Cell($"{profile.QuantityColumn}{row}")));

    private static string Description(IXLWorksheet sheet, BoqTemplateSheet profile, int row)
    {
        var description = Text(sheet.Cell($"{profile.DescriptionColumn}{row}"));
        if (profile.DescriptionFirstLine) description = description.Split('\n')[0].Trim();
        var spec = profile.SpecColumn is { } column ? Text(sheet.Cell($"{column}{row}")) : "";
        return spec.Length == 0 ? description : $"{description} {spec}".Trim();
    }

    // Sum of the unit-price columns; blank when none is filled in or when one of them is unreadable.
    private static decimal? UnitPrice(IXLWorksheet sheet, BoqTemplateSheet profile, int row, out string? badCell)
    {
        badCell = null;
        decimal? total = null;
        foreach (var column in PriceColumns(profile))
        {
            var price = Number(sheet, $"{column}{row}", out var bad);
            if (bad) badCell ??= $"{column}{row}";
            else if (price.HasValue) total = (total ?? 0) + price.Value;
        }
        return badCell == null ? total : null;
    }

    private static IEnumerable<string> PriceColumns(BoqTemplateSheet profile) => profile.ExtraPriceColumns.Prepend(profile.UnitPriceColumn);

    private static decimal StoredPrice(IXLWorksheet sheet, BoqTemplateSheet profile, int row) =>
        PriceColumns(profile).Sum(column => Stored(sheet, $"{column}{row}"));

    // An unnumbered row with a measured value, or a label among such rows ("Bể XLNT", "Trừ ô cửa",
    // "Nhà Văn Phòng 02" above "Tầng 1", or a "Tầng 3" left without sizes at the end of a block).
    private static bool IsMeasurement(IXLWorksheet sheet, BoqTemplateSheet profile, int row, int last)
    {
        if (!profile.MeasurementRows) return false;
        var column = profile.MeasurementColumn ?? profile.QuantityColumn;
        bool Measured(int r) => Filled(sheet.Cell($"{column}{r}"));
        string Stt(int r) => Text(sheet.Cell($"{profile.SttColumn}{r}"));
        string Unit(int r) => Text(sheet.Cell($"{profile.UnitColumn}{r}"));
        bool Empty(int r) => !Measured(r) && Text(sheet.Cell($"{profile.DescriptionColumn}{r}")).Length == 0;
        bool Label(int r) => !Measured(r) && Stt(r).Length == 0 && Unit(r).Length == 0;
        if (Measured(row)) return true;
        if (Stt(row).Length == 0)
        {
            var previous = row - 1;
            while (previous >= profile.FirstRow && Empty(previous)) previous--;
            if (previous >= profile.FirstRow && Measured(previous) && !IsWholeNumber(Stt(previous)) && Unit(previous).Length == 0) return true;
        }
        for (var next = row + 1; next <= last; next++)
        {
            if (Empty(next) || Label(next)) continue;
            return Measured(next) && !(profile.ItemsWithoutStt ? IsWholeNumber(Stt(next)) : IsNumberedItem(Stt(next), Unit(next)));
        }
        return false;
    }

    private static bool HasPrice(IXLWorksheet sheet, BoqTemplateSheet profile, int row) =>
        PriceColumns(profile).Any(column => Filled(sheet.Cell($"{column}{row}")));

    private static bool Filled(IXLCell cell) => cell.HasFormula || !cell.Value.IsBlank;
    // Some sheets write the total label across the STT column (ME base "TỔNG GIÁ TRỊ TRƯỚC THUẾ").
    private static bool IsTotal(BoqTemplateSheet profile, string normalized, string stt) =>
        profile.TotalLabel.Length > 0 && (normalized == Normalize(profile.TotalLabel) || Normalize(stt) == Normalize(profile.TotalLabel));
    private static bool IsSubtotal(BoqTemplateSheet profile, string normalized) =>
        profile.SubtotalPrefix.Length > 0 && normalized.StartsWith(Normalize(profile.SubtotalPrefix), StringComparison.Ordinal);

    // Excel's ROUND, which also takes negative digits (-5 = nearest 100,000).
    private static decimal ExcelRound(decimal value, int digits)
    {
        if (digits >= 0) return decimal.Round(value, digits, MidpointRounding.AwayFromZero);
        var factor = (decimal)Math.Pow(10, -digits);
        return decimal.Round(value / factor, 0, MidpointRounding.AwayFromZero) * factor;
    }

    // The unrounded number in a cell already read by Number; a blank second price column counts as 0.
    private static decimal Stored(IXLWorksheet sheet, string address)
    {
        var cell = sheet.Cell(address);
        var value = cell.HasFormula ? cell.CachedValue : cell.Value;
        // A number past the ceiling is a bad cell (see Number) and could overflow decimal.
        return value.IsNumber && Math.Abs(value.GetNumber()) <= (double)MaxNumber ? (decimal)value.GetNumber() : 0;
    }

    private static bool IsWholeNumber(string text) => text.Length > 0 && text.All(char.IsDigit);

    // A row the customer adds may be numbered 1.1 (#867); it needs a unit, unlike a heading numbered so.
    private static bool IsNumberedItem(string stt, string unit) =>
        IsWholeNumber(stt) || (unit.Length > 0 && DottedNumber().IsMatch(stt));
    private static string Truncate(string text, int length) => text.Length <= length ? text : text[..length];

    private static string Text(IXLCell cell)
    {
        var value = cell.HasFormula ? cell.CachedValue : cell.Value;
        return value.IsNumber ? value.GetNumber().ToString(CultureInfo.InvariantCulture)
            : value.IsText ? value.GetText().Trim() : string.Empty;
    }

    private static string Normalize(string text) => Spaces().Replace(text, "").ToUpperInvariant();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^\d+(\.\d+)+$")]
    private static partial Regex DottedNumber();

    [GeneratedRegex("^[A-Z]+")]
    private static partial Regex Letters();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    // A file kept without being read: it must be a workbook within the limits and carry no macro. External links
    // and data connections stay, since nothing in the file is evaluated (owner decision 2026-12-09, #575).
    public static BoqWorkbookParseResult Keep(byte[] content)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(content));
            if (zip.Entries.Count > MaxZipEntries || zip.Entries.Sum(entry => entry.Length) > MaxExpandedBytes ||
                zip.GetEntry("xl/workbook.xml") == null)
                throw new BoqWorkbookException("file");
            if (zip.Entries.Any(entry => entry.FullName.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase)))
                throw new BoqWorkbookException("unsafeFile");
        }
        catch (InvalidDataException) { throw new BoqWorkbookException("file"); }
        return new BoqWorkbookParseResult { Sha256 = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant() };
    }

    private static void EnsureSafe(byte[] content)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(content));
            if (zip.Entries.Count > MaxZipEntries || zip.Entries.Sum(entry => entry.Length) > MaxExpandedBytes)
                throw new BoqWorkbookException("file");
            if (zip.Entries.Any(entry => entry.FullName.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase) ||
                    entry.FullName.Equals("xl/connections.xml", StringComparison.OrdinalIgnoreCase) ||
                    entry.FullName.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase)))
                throw new BoqWorkbookException("unsafeFile");
        }
        catch (InvalidDataException) { throw new BoqWorkbookException("file"); }
    }
}
