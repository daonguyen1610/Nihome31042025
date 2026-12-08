using System.IO.Compression;
using XDocument = System.Xml.Linq.XDocument;
using ClosedXML.Excel;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

// FR-004a: a file made from a template where the customer deleted sheets, columns or rows is still read; what is
// gone becomes a notice. Money columns, the item name and the quantity stay required.
public sealed class ProjectBoqTemplateDeletionTests
{
    private static readonly BoqTemplate PcccTemplate = ProjectBoqTemplateCatalog.Find("PCCC-CAN-HO")!;
    private static readonly BoqTemplate Me = ProjectBoqTemplateCatalog.Find("XAY-DUNG-ME")!;

    // The PCCC template with four priced items, changed as the customer would, then saved the way Excel does.
    private static byte[] Pccc(Action<IXLWorksheet>? change = null)
    {
        using var book = new XLWorkbook(new MemoryStream(ProjectBoqTemplateCatalog.ReadFile(PcccTemplate)));
        var sheet = book.Worksheet("ptct");
        sheet.Cell("E16").Value = 1;
        sheet.Cell("F16").Value = 8600000;
        sheet.Cell("E17").Value = 50;
        sheet.Cell("F17").Value = 420000;
        sheet.Cell("E29").Value = 1;
        sheet.Cell("F29").Value = 24000000;
        sheet.Cell("E95").Value = 2;
        sheet.Cell("F95").Value = 7500000;
        change?.Invoke(sheet);
        book.RecalculateAllFormulas();
        using var output = new MemoryStream();
        book.SaveAs(output, new SaveOptions { EvaluateFormulasBeforeSaving = true });
        return output.ToArray();
    }

    private static BoqWorkbookParseResult Parse(byte[] file, BoqTemplate? template = null) =>
        ProjectBoqWorkbookParser.Parse(file, template ?? PcccTemplate);

    // The workbook stops listing the sheet, as after a delete in Excel; ClosedXML would drop the stored formula
    // results of the other sheets on save. Named ranges go too, since they count sheets by position.
    private static byte[] WithoutSheet(byte[] file, string name)
    {
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("xl/workbook.xml")!;
            XDocument document;
            using (var read = entry.Open()) document = XDocument.Load(read);
            var ns = document.Root!.Name.Namespace;
            document.Descendants(ns + "sheet").Single(sheet => (string?)sheet.Attribute("name") == name).Remove();
            document.Root.Element(ns + "definedNames")?.Remove();
            entry.Delete();
            using var write = zip.CreateEntry("xl/workbook.xml").Open();
            document.Save(write);
        }
        return stream.ToArray();
    }

    private static string[] Codes(IEnumerable<BoqWorkbookIssue> issues) =>
        issues.Select(issue => $"{issue.Code}@{issue.Sheet}!{issue.Cell}").ToArray();

    [Fact]
    public void DeletedUnitColumn_ReadsTheSameItemsAndNamesTheColumn()
    {
        var untouched = Parse(Pccc());
        // The first section sits on the last title row; a customer's own first section must not hide the titles.
        var result = Parse(Pccc(sheet =>
        {
            sheet.Column("D").Delete();
            sheet.Cell("B15").Value = "HỆ THỐNG BÁO CHÁY KHU A";
        }));

        Assert.True(result.IsValid, string.Join(", ", Codes(result.Issues)));
        Assert.Equal(untouched.Lines.Select(line => (line.Description, line.Quantity, line.UnitPrice, line.Amount)),
            result.Lines.Select(line => (line.Description, line.Quantity, line.UnitPrice, line.Amount)));
        Assert.All(result.Lines, line => Assert.Equal("", line.Unit));
        Assert.Equal(untouched.Sheets.Single().Total, result.Sheets.Single().Total);
        var warning = Assert.Single(result.Warnings);
        Assert.Equal(("columnMissing", "ptct"), (warning.Code, warning.Sheet));
        Assert.Equal("ĐVT", warning.Limit);
    }

    [Fact]
    public void DeletedColumnThatIsNotRead_GivesNoNotice()
    {
        var result = Parse(Pccc(sheet => sheet.Column("C").Delete()));

        Assert.True(result.IsValid, string.Join(", ", Codes(result.Issues)));
        Assert.Equal(4, result.Lines.Count);
        Assert.True(result.Warnings.Count == 0, string.Join(", ", result.Warnings.Select(w => $"{w.Code}:{w.Limit}")));
    }

    [Fact]
    public void DeletedRowsAboveTheTitles_ReadTheSameItems()
    {
        var untouched = Parse(Pccc());
        var result = Parse(Pccc(sheet => sheet.Rows(1, 3).Delete()));

        Assert.True(result.IsValid, string.Join(", ", Codes(result.Issues)));
        Assert.Equal(untouched.Lines.Select(line => (line.Description, line.Amount, line.SourceRow - 3)),
            result.Lines.Select(line => (line.Description, line.Amount, line.SourceRow)));
    }

    [Fact]
    public void DeletedTotalRow_IsANotice()
    {
        var result = Parse(Pccc(sheet => sheet.Row(101).Delete()));

        Assert.True(result.IsValid, string.Join(", ", Codes(result.Issues)));
        Assert.Equal(4, result.Lines.Count);
        Assert.Equal(["totalRowMissing@ptct!"], Codes(result.Warnings));
    }

    [Theory]
    [InlineData("F")] // the price column
    [InlineData("G")] // the amount column
    public void DeletedMoneyColumn_LeavesTheSheetUnread(string column)
    {
        var result = Parse(Pccc(sheet => sheet.Column(column).Delete()));

        Assert.Equal(["sheetNotRead@ptct!"], Codes(result.Warnings));
        Assert.Equal(["sheetNotRead@ptct!"], Codes(result.Issues));
    }

    [Fact]
    public void RenamedQuantityTitle_CountsAsDeleted()
    {
        var result = Parse(Pccc(sheet => sheet.Cell("E15").Value = "SL"));

        Assert.True(Codes(result.Warnings).SequenceEqual(["sheetNotRead@ptct!"]), string.Join(", ", Codes(result.Warnings).Concat(Codes(result.Issues))));
        Assert.Equal(["sheetNotRead@ptct!"], Codes(result.Issues));
    }

    [Fact]
    public void AddedSheet_IsNotReadAndIsNamed()
    {
        var result = Parse(Pccc(sheet => sheet.Workbook.AddWorksheet("Ghi chú").Cell("A1").Value = "Ghi chú nội bộ"));

        Assert.True(result.IsValid, string.Join(", ", Codes(result.Issues)));
        Assert.Equal(4, result.Lines.Count);
        Assert.Equal(["unknownSheet@Ghi chú!"], Codes(result.Warnings));
    }

    [Fact]
    public void BadNumberInAShiftedColumn_IsNamedAtItsCell()
    {
        // With the unit column gone the quantity of row 16 sits in D16.
        var result = Parse(Pccc(sheet =>
        {
            sheet.Column("D").Delete();
            sheet.Cell("D16").Value = -1;
        }));

        Assert.Contains("rowSkipped@ptct!D16", Codes(result.Warnings));
    }

    [Fact]
    public void DeletedSheet_IsNamedAndTheOtherSheetsAreRead()
    {
        var untouched = ProjectBoqWorkbookParser.Parse(ProjectBoqTemplateCatalog.ReadFile(Me), Me);

        var result = ProjectBoqWorkbookParser.Parse(WithoutSheet(ProjectBoqTemplateCatalog.ReadFile(Me), "Bể XLNT"), Me);

        Assert.True(result.IsValid, string.Join(", ", Codes(result.Issues)));
        Assert.Equal(["sheetMissing@Bể XLNT!"], Codes(result.Warnings));
        Assert.Equal(untouched.Lines.Count(line => line.SheetName != "Bể XLNT"), result.Lines.Count);
    }

    // SC-006: every sheet of every template still reads, and names the unit column, when the customer deleted it.
    [Theory]
    [InlineData("PCCC-CAN-HO")]
    [InlineData("THIET-KE-XIN-PHEP")]
    [InlineData("NHA-XUONG")]
    [InlineData("XAY-DUNG-ME")]
    [InlineData("TRON-GOI")]
    [InlineData("CSA-WORK")]
    public void DeletedUnitColumn_InEveryTemplateSheet_IsANoticeOnly(string code)
    {
        var template = ProjectBoqTemplateCatalog.Find(code)!;
        using var book = new XLWorkbook(new MemoryStream(ProjectBoqTemplateCatalog.ReadFile(template)));
        foreach (var profile in template.Sheets)
            book.Worksheet(profile.Name).Column(profile.UnitColumn).Delete();
        using var output = new MemoryStream();
        book.SaveAs(output);

        var result = ProjectBoqWorkbookParser.Parse(output.ToArray(), template);

        Assert.Equal(template.Sheets.Select(profile => $"columnMissing@{profile.Name}!").OrderBy(text => text),
            // Excel recalculates formulas after a column is deleted; this library drops their results, which adds cell notices.
            Codes(result.Warnings.Where(warning => warning.Cell == null)).OrderBy(text => text));
    }

    // Rows deleted under the titles (the sheet total, the blank and summary rows above the first item) move the
    // items up: none of them may be lost, with or without the STT column.
    [Theory]
    [InlineData("1.Công Tác Tạm", 7, new[] { 6 }, false, true)]
    [InlineData("2.Nhà Xưởng & Văn Phòng", 30, new[] { 6 }, false, true)]
    [InlineData("2.Nhà Xưởng & Văn Phòng", 30, new[] { 27, 26, 13, 6 }, false, true)]
    [InlineData("2.Nhà Xưởng & Văn Phòng", 30, new[] { 27, 26, 13 }, false, false)]
    [InlineData("1.Công Tác Tạm", 7, new[] { 6 }, true, true)]
    public void DeletedRowsUnderTheTitles_KeepTheItems(string name, int row, int[] deleted, bool deleteStt, bool totalGone)
    {
        var template = ProjectBoqTemplateCatalog.Find("NHA-XUONG")!;
        byte[] Filled(bool delete)
        {
            using var book = new XLWorkbook(new MemoryStream(ProjectBoqTemplateCatalog.ReadFile(template)));
            var sheet = book.Worksheet(name);
            foreach (var item in new[] { row, row + 1 })
            {
                sheet.Cell($"E{item}").Value = 10;
                sheet.Cell($"F{item}").Value = 1000;
            }
            if (delete)
            {
                foreach (var gone in deleted) sheet.Row(gone).Delete();
                if (deleteStt) sheet.Column("A").Delete();
            }
            book.RecalculateAllFormulas();
            using var output = new MemoryStream();
            book.SaveAs(output, new SaveOptions { EvaluateFormulasBeforeSaving = true });
            return output.ToArray();
        }
        var untouched = ProjectBoqWorkbookParser.Parse(Filled(false), template);

        var result = ProjectBoqWorkbookParser.Parse(Filled(true), template);

        Assert.True(result.IsValid, string.Join(", ", Codes(result.Issues)));
        Assert.Equal(totalGone, Codes(result.Warnings).Contains($"totalRowMissing@{name}!"));
        Assert.Equal(2, result.Lines.Count);
        Assert.Equal(untouched.Lines.Select(line => (line.Description, line.Amount)), result.Lines.Select(line => (line.Description, line.Amount)));
    }

    // Excel keeps formula results when it saves; this library drops them for edited books, so keep them as values.
    private static XLWorkbook OpenAsValues(BoqTemplate template)
    {
        var book = new XLWorkbook(new MemoryStream(ProjectBoqTemplateCatalog.ReadFile(template)));
        foreach (var cell in book.Worksheets.SelectMany(sheet => sheet.CellsUsed(item => item.HasFormula)).ToList())
        {
            var value = cell.CachedValue;
            cell.Value = value;
        }
        return book;
    }

    [Theory]
    [InlineData("NHA-XUONG")]
    [InlineData("TRON-GOI")]
    [InlineData("CSA-WORK")]
    public void DeletedFixedTotalRow_IsNoticedOnEverySheet(string code)
    {
        var template = ProjectBoqTemplateCatalog.Find(code)!;
        var fixedTotals = template.Sheets.Where(sheet => sheet.TotalCell != null).ToList();
        using var book = OpenAsValues(template);
        foreach (var profile in fixedTotals)
            book.Worksheet(profile.Name).Row(int.Parse(new string(profile.TotalCell!.Where(char.IsDigit).ToArray()))).Delete();
        using var output = new MemoryStream();
        book.SaveAs(output);

        var untouched = ProjectBoqWorkbookParser.Parse(ProjectBoqTemplateCatalog.ReadFile(template), template);
        var result = ProjectBoqWorkbookParser.Parse(output.ToArray(), template);

        Assert.DoesNotContain(untouched.Warnings, warning => warning.Code == "totalRowMissing");
        // Trọn gói "10 THOÁT NƯỚC MƯA" repeats the total row's text on the next row, so it cannot be told apart.
        Assert.Equal(
            fixedTotals.Select(profile => profile.Name).Where(name => !name.StartsWith("10 THOÁT", StringComparison.Ordinal)).OrderBy(name => name),
            result.Warnings.Where(warning => warning.Code == "totalRowMissing").Select(warning => warning.Sheet!).OrderBy(name => name));
    }

    [Fact]
    public void LongSpecification_KeepsTheItemName()
    {
        var template = ProjectBoqTemplateCatalog.Find("TRON-GOI")!;
        var profile = template.Sheets.Single(sheet => sheet.SpecColumn != null);
        var row = ProjectBoqTemplateCatalog.Outline(template).Single(sheet => sheet.Name == profile.Name)
            .Rows.First(item => item.Kind == "item").Row;
        using var book = OpenAsValues(template);
        var sheet = book.Worksheet(profile.Name);
        sheet.Cell($"{profile.DescriptionColumn}{row}").Value = new string('a', 300);
        sheet.Cell($"{profile.SpecColumn}{row}").Value = new string('b', 300);
        sheet.Cell($"{profile.QuantityColumn}{row}").Value = 1;
        foreach (var column in profile.ExtraPriceColumns.Append(profile.UnitPriceColumn)) sheet.Cell($"{column}{row}").Value = 0;
        sheet.Cell($"{profile.UnitPriceColumn}{row}").Value = 1000;
        sheet.Cell($"{profile.AmountColumn}{row}").Value = 1000;
        using var output = new MemoryStream();
        book.SaveAs(output);

        var result = ProjectBoqWorkbookParser.Parse(output.ToArray(), template);

        var line = Assert.Single(result.Lines, item => item.SheetName == profile.Name && item.SourceRow == row);
        Assert.Equal(new string('a', 300), line.Description);
        Assert.Contains($"textBlanked@{profile.Name}!{profile.SpecColumn}{row}", Codes(result.Warnings));
    }

    // GNF items often carry no number, so the unit tells them from headings; without it the sections must not change.
    [Fact]
    public void DeletedUnitColumn_KeepsTheSectionOfEachLine()
    {
        var template = ProjectBoqTemplateCatalog.Find("NHA-XUONG")!;
        (string Sheet, int Row)[] items = [("2.Nhà Xưởng & Văn Phòng", 30), ("C4.Hệ Thống Điện & Điện Nhẹ ", 39)];
        byte[] Filled(bool deleteUnit)
        {
            using var book = new XLWorkbook(new MemoryStream(ProjectBoqTemplateCatalog.ReadFile(template)));
            foreach (var (name, row) in items)
            {
                var profile = template.Sheets.Single(sheet => sheet.Name == name);
                var sheet = book.Worksheet(name);
                sheet.Cell($"{profile.QuantityColumn}{row}").Value = 1;
                sheet.Cell($"{profile.UnitPriceColumn}{row}").Value = 1000;
                sheet.Cell($"{profile.AmountColumn}{row}").Value = 1000;
                if (deleteUnit) sheet.Column(profile.UnitColumn).Delete();
            }
            using var output = new MemoryStream();
            book.SaveAs(output);
            return output.ToArray();
        }
        var untouched = ProjectBoqWorkbookParser.Parse(Filled(false), template);

        var result = ProjectBoqWorkbookParser.Parse(Filled(true), template);

        Assert.Equal(items.Length, result.Lines.Count);
        Assert.Equal(untouched.Lines.Select(line => (line.SheetName, line.SourceRow, line.GroupName)),
            result.Lines.Select(line => (line.SheetName, line.SourceRow, line.GroupName)));
    }
}
