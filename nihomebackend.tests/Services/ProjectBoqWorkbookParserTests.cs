using System.IO.Compression;
using ClosedXML.Excel;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class ProjectBoqWorkbookParserTests
{
    private static readonly BoqTemplate Template = ProjectBoqTemplateCatalog.Find("PCCC-CAN-HO")!;

    private static byte[] Save(XLWorkbook book, bool calculate = true)
    {
        // Excel recalculates and stores formula results when it saves; ClosedXML does so only when asked.
        if (calculate) book.RecalculateAllFormulas();
        using var output = new MemoryStream();
        book.SaveAs(output, new SaveOptions { EvaluateFormulasBeforeSaving = calculate });
        return output.ToArray();
    }

    private static byte[] Filled(Action<IXLWorksheet>? change = null, bool calculate = true)
    {
        using var book = new XLWorkbook(new MemoryStream(ProjectBoqTemplateCatalog.ReadFile(Template)));
        var sheet = book.Worksheet("ptct");
        sheet.Cell("E16").Value = 1;
        sheet.Cell("F16").Value = 8600000;
        sheet.Cell("E17").Value = 50;
        sheet.Cell("F17").Value = 420000;
        sheet.Cell("E32").Value = 70;
        sheet.Cell("E29").Value = 1;
        sheet.Cell("F29").Value = 24000000;
        sheet.Cell("E95").Value = 2;
        sheet.Cell("F95").Value = 7500000;
        change?.Invoke(sheet);
        return Save(book, calculate);
    }

    private static string[] Issues(BoqWorkbookParseResult result) =>
        result.Issues.Select(issue => $"{issue.Code}@{issue.Cell}").ToArray();

    [Fact]
    public void Parse_FilledTemplate_ReadsItemsGroupsAndTotalsFromTheCustomerLayout()
    {
        var result = ProjectBoqWorkbookParser.Parse(Filled(), Template);

        Assert.True(result.IsValid, string.Join(", ", Issues(result)));
        Assert.Equal(["S01-R0016", "S01-R0017", "S01-R0029", "S01-R0032", "S01-R0095"], result.Lines.Select(line => line.ItemCode));
        var first = result.Lines[0];
        Assert.Equal(("ptct", 16, "1", "Trung tâm báo cháy 8 zone", "bộ", 1m, 8600000m), (first.SheetName, first.SourceRow, first.Stt, first.Description, first.Unit, first.Quantity, first.UnitPrice!.Value));
        Assert.Equal("HỆ THỐNG BÁO CHÁY TỰ ĐỘNG", first.GroupName);
        Assert.Equal("HỆ THỐNG CHỮA CHÁY TỰ ĐỘNG", result.Lines[3].GroupName);
        Assert.Equal("CỬA CHỐNG CHÁY", result.Lines[4].GroupName);
        Assert.Null(result.Lines[3].UnitPrice);
        var sheet = Assert.Single(result.Sheets);
        Assert.Equal(new BoqWorkbookSheetSummary("ptct", 5, 73, 1, 1, 8600000 + 21000000 + 24000000 + 15000000), sheet);
    }

    private static string[] Warnings(BoqWorkbookParseResult result) =>
        result.Warnings.Select(warning => $"{warning.Code}@{warning.Cell}").ToArray();

    // Cell errors never block (owner decision 2026-12-08).
    [Theory]
    [InlineData("1,5")]
    [InlineData(-1d)]
    [InlineData(1e30)]
    public void Parse_BadQuantity_DropsTheRowAndNamesTheCell(object value)
    {
        var result = ProjectBoqWorkbookParser.Parse(Filled(sheet =>
        {
            if (value is string text) sheet.Cell("E16").Value = text;
            else sheet.Cell("E16").Value = (double)value;
        }), Template);

        Assert.True(result.IsValid, string.Join(", ", Issues(result)));
        Assert.Contains("rowSkipped@E16", Warnings(result));
        Assert.Equal(["S01-R0017", "S01-R0029", "S01-R0032", "S01-R0095"], result.Lines.Select(line => line.ItemCode));
    }

    [Theory]
    [InlineData("F16", "liên hệ")]
    [InlineData("F16", -5d)]
    [InlineData("G16", "chưa rõ")]
    public void Parse_BadPriceOrAmount_KeepsTheLineUnpricedWithZeroAmount(string cell, object value)
    {
        var result = ProjectBoqWorkbookParser.Parse(Filled(sheet =>
        {
            if (value is string text) sheet.Cell(cell).Value = text;
            else sheet.Cell(cell).Value = (double)value;
        }), Template);

        Assert.True(result.IsValid, string.Join(", ", Issues(result)));
        Assert.Contains($"priceUnreadable@{cell}", Warnings(result));
        Assert.Equal((1m, (decimal?)null, 0m), (result.Lines[0].Quantity, result.Lines[0].UnitPrice, result.Lines[0].Amount));
    }

    [Fact]
    public void Parse_BrokenTextCells_AreLeftBlank()
    {
        var result = ProjectBoqWorkbookParser.Parse(Filled(sheet =>
        {
            sheet.Cell("A16").FormulaA1 = "1/0";
            sheet.Cell("B16").FormulaA1 = "1/0";
            sheet.Cell("D16").FormulaA1 = "1/0";
            sheet.Cell("B17").Value = new string('x', 3000);
        }), Template);

        Assert.True(result.IsValid, string.Join(", ", Issues(result)));
        Assert.Equal(["textBlanked@A16", "textBlanked@B16", "textBlanked@D16", "textBlanked@B17"], Warnings(result));
        Assert.Equal(("", "", "", 8600000m), (result.Lines[0].Stt, result.Lines[0].Description, result.Lines[0].Unit, result.Lines[0].Amount));
        Assert.Equal("", result.Lines[1].Description);
    }

    [Fact]
    public void Parse_OnlyUnreadableQuantities_NamesTheCell()
    {
        var result = ProjectBoqWorkbookParser.Parse(Filled(sheet =>
        {
            foreach (var cell in new[] { "E16", "E17", "E29", "E32", "E95" }) sheet.Cell(cell).Value = "x";
        }), Template);

        Assert.Equal(["rowSkipped@E16", "rowSkipped@E17", "rowSkipped@E29", "rowSkipped@E32", "rowSkipped@E95", "noRows@"],
            Issues(result).Where(issue => !issue.StartsWith("total", StringComparison.Ordinal)));
    }

    // Quotes grow in practice: an item the customer adds between the template's rows is read like any other (#641).
    [Fact]
    public void Parse_ItemRowAddedBetweenTemplateRows_IsReadAndCountedInTheTotal()
    {
        var result = ProjectBoqWorkbookParser.Parse(Filled(sheet =>
        {
            sheet.Row(18).InsertRowsAbove(1);
            sheet.Cell("A18").Value = 15;
            sheet.Cell("B18").Value = "Đầu báo khói bổ sung";
            sheet.Cell("D18").Value = "cái";
            sheet.Cell("E18").Value = 4;
            sheet.Cell("F18").Value = 300000;
            sheet.Cell("G18").FormulaA1 = "E18*F18";
            // Excel moves the SUM ranges when a row is inserted; ClosedXML does not, so the grand total is written out.
            sheet.Cell("G102").FormulaA1 = "G16+G17+G18+G30+G33+G96";
        }), Template);

        Assert.True(result.IsValid, string.Join(", ", Issues(result)));
        var added = Assert.Single(result.Lines, line => line.Description == "Đầu báo khói bổ sung");
        Assert.Equal((18, 4m, 300000m, 1200000m), (added.SourceRow, added.Quantity, added.UnitPrice!.Value, added.Amount));
        Assert.Equal(6, result.Lines.Count);
        Assert.Equal(8600000 + 21000000 + 1200000 + 24000000 + 15000000, Assert.Single(result.Sheets).Total);
    }

    [Fact]
    public void Parse_AddedRowNumberedWithADot_IsReadAsAnItem()
    {
        var result = ProjectBoqWorkbookParser.Parse(Filled(sheet =>
        {
            sheet.Row(18).InsertRowsAbove(1);
            sheet.Cell("A18").Value = "15.1";
            sheet.Cell("B18").Value = "Đầu báo khói bổ sung";
            sheet.Cell("D18").Value = "cái";
            sheet.Cell("E18").Value = 4;
            sheet.Cell("F18").Value = 300000;
            sheet.Cell("G18").FormulaA1 = "E18*F18";
            sheet.Cell("G102").FormulaA1 = "G16+G17+G18+G30+G33+G96";
        }), Template);

        Assert.True(result.IsValid, string.Join(", ", Issues(result)));
        var added = Assert.Single(result.Lines, line => line.Description == "Đầu báo khói bổ sung");
        Assert.Equal((18, 4m, 1200000m), (added.SourceRow, added.Quantity, added.Amount));
    }

    [Fact]
    public void Parse_AddedSectionAboveADottedRow_KeepsItsName()
    {
        var result = ProjectBoqWorkbookParser.Parse(Filled(sheet =>
        {
            sheet.Row(18).InsertRowsAbove(2);
            sheet.Cell("B18").Value = "PHẦN BỔ SUNG";
            sheet.Cell("A19").Value = "15.1";
            sheet.Cell("B19").Value = "Đầu báo khói bổ sung";
            sheet.Cell("D19").Value = "cái";
            sheet.Cell("E19").Value = 4;
            sheet.Cell("F19").Value = 300000;
            sheet.Cell("G19").FormulaA1 = "E19*F19";
            sheet.Cell("G103").FormulaA1 = "G16+G17+G19+G31+G34+G97";
        }), Template);

        Assert.True(result.IsValid, string.Join(", ", Issues(result)));
        var added = Assert.Single(result.Lines, line => line.Description == "Đầu báo khói bổ sung");
        Assert.Equal("PHẦN BỔ SUNG", added.GroupName);
    }

    [Fact]
    public void Parse_ColumnTheUserAdded_IsNamedAndNotRead()
    {
        Assert.DoesNotContain(ProjectBoqWorkbookParser.Parse(Filled(), Template).Warnings, w => w.Code == "columnIgnored");

        var result = ProjectBoqWorkbookParser.Parse(Filled(sheet =>
        {
            var header = Template.Sheets.Single(item => item.Name == "ptct").Headers.Keys.First();
            var row = int.Parse(new string(header.Where(char.IsDigit).ToArray()));
            sheet.Cell(row, sheet.LastColumnUsed()!.ColumnNumber() + 1).Value = "Ghi chú riêng";
        }), Template);

        Assert.True(result.IsValid, string.Join(", ", Issues(result)));
        Assert.Equal("Ghi chú riêng", Assert.Single(result.Warnings, w => w.Code == "columnIgnored").Limit);
    }

    [Fact]
    public void Parse_AmountOrTotalNotMatchingTheItems_IsRejected()
    {
        var amount = ProjectBoqWorkbookParser.Parse(Filled(sheet => sheet.Cell("G16").Value = 1), Template);
        Assert.Contains("amountMismatch@G16", Issues(amount));

        // A row added below the SUM range leaves the sheet total short of the item amounts.
        var total = ProjectBoqWorkbookParser.Parse(Filled(sheet => sheet.Cell("G30").FormulaA1 = "SUM(G16:G20)"), Template);
        Assert.Equal(["totalMismatch@G101"], Issues(total));
    }

    [Fact]
    public void Parse_FormulaWithoutStoredResultOrWithExcelError_IsANotice()
    {
        var notCalculated = ProjectBoqWorkbookParser.Parse(Filled(calculate: false), Template);
        Assert.True(notCalculated.IsValid, string.Join(", ", Issues(notCalculated)));
        Assert.Contains("priceUnreadable@G16", Warnings(notCalculated));
        Assert.Contains("totalNotChecked@G101", Warnings(notCalculated));
        Assert.All(notCalculated.Lines, line => Assert.Equal(0m, line.Amount));

        var excelError = ProjectBoqWorkbookParser.Parse(Filled(sheet => sheet.Cell("E18").FormulaA1 = "1/0"), Template);
        Assert.Contains("rowSkipped@E18", Warnings(excelError));
        Assert.Equal(5, excelError.Lines.Count);
    }

    [Fact]
    public void Parse_BadQuantityOnPricedRowWithoutStt_NamesTheCell()
    {
        var result = ProjectBoqWorkbookParser.Parse(Filled(sheet =>
        {
            sheet.Cell("E94").Value = -3;
            sheet.Cell("F94").Value = 1000;
        }), Template);

        Assert.True(result.IsValid, string.Join(", ", Issues(result)));
        Assert.Contains("rowSkipped@E94", Warnings(result));
        Assert.Equal(5, result.Lines.Count);
    }

    [Fact]
    public void Parse_QuantityOnRowWithoutStt_IsNotDroppedSilently()
    {
        var result = ProjectBoqWorkbookParser.Parse(Filled(sheet => sheet.Cell("E94").Value = 3), Template);
        Assert.Equal(["sttRequired@A94"], Issues(result));
    }

    [Fact]
    public void Parse_RenamedSheetOrTotalLabel_AreNotices()
    {
        // A renamed sheet is a template sheet gone plus a sheet added: nothing is read (FR-004a).
        var renamed = ProjectBoqWorkbookParser.Parse(Filled(sheet => sheet.Name = "Khac"), Template);
        Assert.Equal(["sheetMissing", "unknownSheet"], renamed.Warnings.Select(warning => warning.Code).OrderBy(code => code));
        Assert.Equal(["sheetMissing@"], Issues(renamed));
        var total = ProjectBoqWorkbookParser.Parse(Filled(sheet => sheet.Cell("B101").Value = "Tổng"), Template);
        Assert.Contains("totalRowMissing", total.Warnings.Select(warning => warning.Code));
    }

    [Fact]
    public void Parse_TemplateWithoutQuantities_HasNoRows()
    {
        var result = ProjectBoqWorkbookParser.Parse(ProjectBoqTemplateCatalog.ReadFile(Template), Template);
        Assert.Equal(["noRows@"], Issues(result));
    }

    [Theory]
    [InlineData("xl/externalLinks/externalLink1.xml")]
    [InlineData("xl/connections.xml")]
    [InlineData("xl/vbaProject.bin")]
    public void Parse_WorkbookWithActiveContent_IsRejectedBeforeReading(string part)
    {
        using var output = new MemoryStream();
        output.Write(Filled());
        using (var zip = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true)) zip.CreateEntry(part);

        var error = Assert.Throws<BoqWorkbookException>(() => ProjectBoqWorkbookParser.Parse(output.ToArray(), Template));
        Assert.Equal("unsafeFile", error.Code);
    }

    [Fact]
    public void Parse_NotAnExcelFile_IsRejected()
    {
        var error = Assert.Throws<BoqWorkbookException>(() => ProjectBoqWorkbookParser.Parse([1, 2, 3], Template));
        Assert.Equal("file", error.Code);
    }

    [Fact]
    public void Template_DownloadIsTheApprovedFileAndMatchesItsProfile()
    {
        var bytes = ProjectBoqTemplateCatalog.ReadFile(Template);
        using var book = new XLWorkbook(new MemoryStream(bytes));
        Assert.Equal(["ptct"], book.Worksheets.Select(sheet => sheet.Name));
        foreach (var header in Template.Sheets[0].Headers)
            Assert.Equal(header.Value, book.Worksheet("ptct").Cell(header.Key).GetString().Trim());
    }
}
