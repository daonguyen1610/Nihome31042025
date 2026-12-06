using ClosedXML.Excel;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

// A BOQ that is not laid out like a template: columns moved or removed, or a customer's own workbook.
public sealed class ProjectBoqFlexibleWorkbookTests
{
    private static readonly BoqTemplate Template = ProjectBoqTemplateCatalog.Find("PCCC-CAN-HO")!;

    private static byte[] Save(XLWorkbook book, bool calculate = false)
    {
        // Excel stores formula results when it saves; ClosedXML does so only when asked.
        if (calculate) book.RecalculateAllFormulas();
        using var output = new MemoryStream();
        book.SaveAs(output, new SaveOptions { EvaluateFormulasBeforeSaving = calculate });
        return output.ToArray();
    }

    private static string[] Warnings(BoqWorkbookParseResult result) =>
        result.Warnings.Select(warning => $"{warning.Code}@{warning.Cell}").ToArray();

    // A customer's list: no item numbers, a price per unit, an amount column and a total row.
    private static byte[] CustomerList(Action<IXLWorksheet>? change = null, bool calculate = false)
    {
        using var book = new XLWorkbook();
        book.AddWorksheet("Cover").Cell("A1").Value = "NICON";
        var sheet = book.AddWorksheet("Bill 1");
        string[] titles = ["Description", "Unit", "Qty", "Unit Price", "Amount"];
        for (var column = 0; column < titles.Length; column++) sheet.Cell(2, column + 1).Value = titles[column];
        sheet.Cell("A3").Value = "Trung tâm báo cháy";
        sheet.Cell("B3").Value = "bộ";
        sheet.Cell("C3").Value = 1;
        sheet.Cell("D3").Value = 8_600_000;
        sheet.Cell("E3").Value = 8_600_000;
        sheet.Cell("A4").Value = "Cáp chống cháy";
        sheet.Cell("B4").Value = "m";
        sheet.Cell("C4").Value = 50;
        sheet.Cell("D4").Value = 420_000;
        sheet.Cell("E4").Value = 21_000_000;
        sheet.Cell("A5").Value = "Total";
        sheet.Cell("E5").Value = 29_600_000;
        change?.Invoke(sheet);
        return Save(book, calculate);
    }

    [Fact]
    public void Parse_TemplateWithAColumnInserted_ReadsEveryItemFromItsTitles()
    {
        using var book = new XLWorkbook(new MemoryStream(ProjectBoqTemplateCatalog.ReadFile(Template)));
        var sheet = book.Worksheet("ptct");
        sheet.Cell("E16").Value = 1;
        sheet.Cell("F16").Value = 8_600_000;
        sheet.Cell("E17").Value = 50;
        sheet.Cell("F17").Value = 420_000;
        book.RecalculateAllFormulas();
        // Excel keeps formulas in step when a column is inserted; the numbers are fixed here so the test needs no formulas.
        foreach (var cell in sheet.CellsUsed().Where(cell => cell.HasFormula).ToList())
        {
            var value = cell.Value;
            cell.Clear(XLClearOptions.Contents);
            cell.Value = value;
        }
        sheet.Column(1).InsertColumnsBefore(1);

        var result = ProjectBoqWorkbookParser.Parse(Save(book), Template);

        Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(issue => issue.Code)));
        Assert.Equal([("1", 8_600_000m), ("2", 21_000_000m)], result.Lines.Select(line => (line.Stt!, line.Amount)));
        Assert.Contains("headerMismatch@A14", Warnings(result));
    }

    [Fact]
    public void Parse_OtherTemplate_ReadsAWorkbookThatIsNotATemplate()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(), ProjectBoqTemplateCatalog.Other);

        Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(issue => issue.Code)));
        Assert.Equal([("Trung tâm báo cháy", "bộ", 1m, 8_600_000m, 8_600_000m), ("Cáp chống cháy", "m", 50m, 420_000m, 21_000_000m)],
            result.Lines.Select(line => (line.Description, line.Unit, line.Quantity, line.UnitPrice!.Value, line.Amount)));
        Assert.Equal(["S02-R0003", "S02-R0004"], result.Lines.Select(line => line.ItemCode));
        // The cover has no BOQ columns: it is left out and the person is told.
        Assert.Equal(["sheetSkipped@"], Warnings(result));
    }

    [Fact]
    public void Parse_OtherTemplate_NeedsOnlyANameAndAQuantity()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet =>
        {
            sheet.Column("B").Delete(); // Unit
            sheet.Column("C").Delete(); // Price (after the first delete)
            sheet.Column("C").Delete(); // Amount
        }), ProjectBoqTemplateCatalog.Other);

        Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(issue => issue.Code)));
        var sheetSummary = Assert.Single(result.Sheets);
        Assert.Equal(2, sheetSummary.ItemCount);
        Assert.Equal((2, 2), (sheetSummary.MissingPriceCount, sheetSummary.MissingUnitCount));
    }

    [Fact]
    public void Parse_OtherTemplate_AWrongAmountIsAWarningAndTheFilesFigureIsKept()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet => sheet.Cell("E4").Value = 20_000_000), ProjectBoqTemplateCatalog.Other);

        Assert.True(result.IsValid);
        Assert.Contains("amountMismatch@E4", Warnings(result));
        Assert.Equal(20_000_000m, result.Lines[1].Amount);
    }

    [Fact]
    public void Parse_OtherTemplate_HardDataErrorsStayErrors()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet => sheet.Cell("C4").Value = -5), ProjectBoqTemplateCatalog.Other);

        Assert.Equal(["negative@C4"], result.Issues.Select(issue => $"{issue.Code}@{issue.Cell}"));
    }

    [Fact]
    public void Parse_OtherTemplate_ReadsTheColumnsThePersonChose_AndKeepsTheChoiceInTheHash()
    {
        var bytes = CustomerList(sheet =>
        {
            foreach (var title in sheet.Row(2).CellsUsed()) title.Value = "?";
        });
        var chosen = new[] { new BoqSheetMapping("Bill 1", 2, null, "A", "B", "C", "D", "E") };

        Assert.Empty(ProjectBoqWorkbookParser.Parse(bytes, ProjectBoqTemplateCatalog.Other).Lines);
        var result = ProjectBoqWorkbookParser.Parse(bytes, ProjectBoqTemplateCatalog.Other, chosen);

        Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(issue => issue.Code)));
        Assert.Equal(2, result.Lines.Count);
        // The same file with other columns is another upload: the confirmation must name the choice too.
        Assert.NotEqual(
            result.Sha256,
            ProjectBoqWorkbookParser.Parse(bytes, ProjectBoqTemplateCatalog.Other, [chosen[0] with { Amount = null }]).Sha256);
    }

    [Theory]
    [InlineData("Bill 1", 2, "A", "A")] // The name and the quantity in one column.
    [InlineData("Bill 1", 2, "A", "1")] // Not a column letter.
    [InlineData("Bill 1", 2, "A", "XFE")] // Past the last Excel column.
    [InlineData("Bill 1", 0, "A", "C")] // No such row.
    [InlineData("Khong co", 2, "A", "C")] // No such sheet.
    public void Parse_OtherTemplate_RejectsColumnsThatAreNotReal(string sheet, int headerRow, string description, string quantity)
    {
        var error = Assert.Throws<BoqWorkbookException>(() => ProjectBoqWorkbookParser.Parse(
            CustomerList(), ProjectBoqTemplateCatalog.Other, [new BoqSheetMapping(sheet, headerRow, null, description, null, quantity, null, null)]));
        Assert.Equal("mapping", error.Code);
    }

    // Measurement rows, items without an STT and extra price columns cannot be told from the titles:
    // a sheet with those rules and a changed title stays an error instead of being read with wrong lines.
    [Fact]
    public void Parse_TemplateSheetWithRowRules_AndAChangedTitle_IsRejected()
    {
        var ruled = ProjectBoqTemplateCatalog.All
            .Where(template => template.Sheets.Any(sheet => sheet.MeasurementRows || sheet.ItemsWithoutStt || sheet.ExtraPriceColumns.Count > 0))
            .ToList();
        Assert.NotEmpty(ruled);
        foreach (var template in ruled)
        {
            using var book = new XLWorkbook(new MemoryStream(ProjectBoqTemplateCatalog.ReadFile(template)));
            var sheet = template.Sheets.First(item => item.MeasurementRows || item.ItemsWithoutStt || item.ExtraPriceColumns.Count > 0);
            book.Worksheet(sheet.Name).Cell(sheet.Headers.First().Key).Value = "?";

            var result = ProjectBoqWorkbookParser.Parse(Save(book), template);

            Assert.Contains($"headerMismatch@{sheet.Headers.First().Key}", result.Issues.Select(issue => $"{issue.Code}@{issue.Cell}"));
        }
    }

    [Fact]
    public void Parse_OtherTemplate_SheetWithAStrayCellFarBelow_IsRefusedNotScanned()
    {
        var error = Assert.Throws<BoqWorkbookException>(() => ProjectBoqWorkbookParser.Parse(
            CustomerList(sheet => sheet.Cell("A25000").Value = "x"), ProjectBoqTemplateCatalog.Other));

        Assert.Equal("tooManyRows", error.Code);
    }

    [Fact]
    public void Parse_OtherTemplate_AQuantityKeptAsText_IsReportedNotDropped()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet => sheet.Cell("C4").Value = "1.250"), ProjectBoqTemplateCatalog.Other);

        Assert.Contains("number@C4", result.Issues.Select(issue => $"{issue.Code}@{issue.Cell}"));
    }

    [Fact]
    public void Parse_OtherTemplate_TheRowOfColumnNumbers_AndSubRowsWithoutUnitOrPrice_AreNotItems()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet =>
        {
            sheet.Row(4).InsertRowsAbove(1);
            sheet.Cell("A4").Value = "Trục A-B";
            sheet.Cell("C4").Value = -2.5; // a deduction in a measurement sub-row
            sheet.Row(3).InsertRowsAbove(1);
            for (var column = 1; column <= 5; column++) sheet.Cell(3, column).Value = column; // "1 2 3 4 5" under the titles
        }), ProjectBoqTemplateCatalog.Other);

        Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(issue => $"{issue.Code}@{issue.Cell}")));
        Assert.Equal(["Trung tâm báo cháy", "Cáp chống cháy"], result.Lines.Select(line => line.Description));
        Assert.All(result.Lines, line => Assert.NotEqual("2", line.GroupName));
    }

    [Fact]
    public void Parse_OtherTemplate_AQuantityFormulaThatIsBroken_IsReportedNotDropped()
    {
        var broken = ProjectBoqWorkbookParser.Parse(CustomerList(sheet => sheet.Cell("C4").FormulaA1 = "1/0", calculate: true), ProjectBoqTemplateCatalog.Other);
        Assert.Contains("formulaError@C4", broken.Issues.Select(issue => $"{issue.Code}@{issue.Cell}"));
    }

    [Fact]
    public void Parse_OtherTemplate_AColumnNumberRowTypedAsText_IsNotAnError()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet =>
        {
            sheet.Row(3).InsertRowsAbove(1);
            for (var column = 1; column <= 5; column++) sheet.Cell(3, column).SetValue(column.ToString());
        }), ProjectBoqTemplateCatalog.Other);

        Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(issue => $"{issue.Code}@{issue.Cell}")));
        Assert.Equal(2, result.Lines.Count);
    }

    [Fact]
    public void Parse_OtherTemplate_PricedLinesWithoutAnAmountColumn_AreNotCountedAsMissingAPrice()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet => sheet.Column("E").Delete()), ProjectBoqTemplateCatalog.Other);

        Assert.Equal(0, Assert.Single(result.Sheets).MissingPriceCount);
    }

    [Fact]
    public void Layouts_WithSeveralQuantityColumns_TakesTheLastOne()
    {
        var found = ProjectBoqWorkbookParser.Layouts(CustomerList(sheet =>
        {
            sheet.Cell("B2").Value = "SL";
            sheet.Cell("C2").Value = "Dài";
            sheet.Cell("D2").Value = "KL";
            sheet.Cell("E2").Value = "KL TỔNG";
        }))[1].Detected!;

        Assert.Equal("E", found.Quantity);
    }

    [Fact]
    public void Parse_OtherTemplate_AnAmountColumnWithoutAPriceColumn_KeepsTheAmount()
    {
        var map = new BoqSheetMapping("Bill 1", 2, null, "A", "B", "C", null, "E");
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(), ProjectBoqTemplateCatalog.Other, [map]);

        Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(issue => $"{issue.Code}@{issue.Cell}")));
        Assert.Equal([8_600_000m, 21_000_000m], result.Lines.Select(line => line.Amount));
        Assert.Equal(29_600_000m, Assert.Single(result.Sheets).Total);
    }

    [Fact]
    public void Parse_OtherTemplate_ALongMultiLineDescription_KeepsItsFirstLineWithAWarning()
    {
        var result = ProjectBoqWorkbookParser.Parse(
            CustomerList(sheet => sheet.Cell("A4").Value = "Cáp chống cháy\n" + new string('x', 600)), ProjectBoqTemplateCatalog.Other);

        Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(issue => $"{issue.Code}@{issue.Cell}")));
        Assert.Equal("Cáp chống cháy", result.Lines[1].Description);
        Assert.Contains("descriptionShortened@A4", Warnings(result));
    }

    [Fact]
    public void Parse_OtherTemplate_WordsInTheAmountColumn_AreNotAnError()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet => sheet.Cell("E3").Value = "free"), ProjectBoqTemplateCatalog.Other);

        Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(issue => $"{issue.Code}@{issue.Cell}")));
        Assert.Equal(2, result.Lines.Count);
    }

    [Fact]
    public void Parse_OtherTemplate_ALineWithOnlyAQuantityAndAnAmount_IsStillALine()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet =>
        {
            sheet.Cell("B4").Clear();
            sheet.Cell("D4").Clear();
        }), ProjectBoqTemplateCatalog.Other);

        Assert.Equal(2, result.Lines.Count);
        Assert.Equal(1, Assert.Single(result.Sheets).MissingPriceCount);
    }

    [Fact]
    public void Parse_OtherTemplate_ALongHeading_IsCutToTheGroupNameLimit()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet =>
        {
            sheet.Row(3).InsertRowsAbove(1);
            sheet.Cell("A3").Value = new string('h', 600);
        }), ProjectBoqTemplateCatalog.Other);

        Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(issue => $"{issue.Code}@{issue.Cell}")));
        Assert.All(result.Lines, line => Assert.Equal(500, line.GroupName!.Length));
    }

    [Fact]
    public void Parse_OtherTemplate_ASectionTotalThenARepeatedTitleRow_GivesTheNextItemsTheNewHeading()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet =>
        {
            sheet.Row(5).InsertRowsAbove(3);
            sheet.Cell("A5").Value = "CỘNG A";
            sheet.Cell("E5").Value = 29_600_000;
            sheet.Cell("A6").Value = "HỆ THỐNG CHỮA CHÁY";
            sheet.Cell("C6").Value = "KL";
            sheet.Cell("A7").Value = "Bình chữa cháy";
            sheet.Cell("B7").Value = "bình";
            sheet.Cell("C7").Value = 2;
            sheet.Cell("D7").Value = 500_000;
            sheet.Cell("E7").Value = 1_000_000;
        }), ProjectBoqTemplateCatalog.Other);

        Assert.Equal(3, result.Lines.Count);
        Assert.Equal("HỆ THỐNG CHỮA CHÁY", result.Lines[2].GroupName);
    }

    [Fact]
    public void Parse_OtherTemplate_ATotalRowWithASummedQuantity_IsNotAnItem_ButAnItemCalledTotalIs()
    {
        var total = ProjectBoqWorkbookParser.Parse(CustomerList(sheet => sheet.Cell("C5").Value = 51), ProjectBoqTemplateCatalog.Other);
        Assert.Equal(2, total.Lines.Count);

        var item = ProjectBoqWorkbookParser.Parse(CustomerList(sheet =>
        {
            sheet.Cell("A5").Value = "Total flooding system";
            sheet.Cell("B5").Value = "bộ";
            sheet.Cell("C5").Value = 1;
            sheet.Cell("D5").Value = 5;
            sheet.Cell("E5").Value = 5;
        }), ProjectBoqTemplateCatalog.Other);
        Assert.Equal(3, item.Lines.Count);
    }

    [Fact]
    public void Parse_OtherTemplate_ARepeatedTitleRowInTheMiddle_KeepsTheSectionHeading()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet =>
        {
            sheet.Row(3).InsertRowsAbove(1);
            sheet.Cell("A3").Value = "HỆ THỐNG BÁO CHÁY";
            sheet.Row(5).InsertRowsAbove(1);
            string[] titles = ["Nội dung công việc", "ĐVT", "Khối lượng", "Đơn giá", "Thành tiền"];
            for (var column = 0; column < titles.Length; column++) sheet.Cell(5, column + 1).Value = titles[column];
        }), ProjectBoqTemplateCatalog.Other);

        Assert.Equal(2, result.Lines.Count);
        Assert.All(result.Lines, line => Assert.Equal("HỆ THỐNG BÁO CHÁY", line.GroupName));
    }

    [Fact]
    public void Parse_OtherTemplate_AHeadingThatStartsWithTotal_StillGroupsItsItems()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet =>
        {
            sheet.Row(4).InsertRowsAbove(1);
            sheet.Cell("A4").Value = "TOTAL STATION & SURVEY EQUIPMENT";
        }), ProjectBoqTemplateCatalog.Other);

        Assert.Equal("TOTAL STATION & SURVEY EQUIPMENT", result.Lines[1].GroupName);
    }

    [Fact]
    public void Parse_OtherTemplate_ATotalLabelTypedWithCombiningAccents_IsStillATotal()
    {
        var combined = "Tổng cộng".Normalize(System.Text.NormalizationForm.FormD);
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet =>
        {
            sheet.Cell("A5").Value = combined;
            sheet.Cell("C5").Value = 51;
        }), ProjectBoqTemplateCatalog.Other);

        Assert.Equal(2, result.Lines.Count);
    }

    [Theory]
    [InlineData("Subtotal (A)")]
    [InlineData("Grand total (VND)")]
    [InlineData("Total amount")]
    public void Parse_OtherTemplate_EnglishTotalRowsWithASummedQuantity_AreNotItems(string label)
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet =>
        {
            sheet.Cell("A5").Value = label;
            sheet.Cell("C5").Value = 51;
        }), ProjectBoqTemplateCatalog.Other);

        Assert.Equal(2, result.Lines.Count);
    }

    [Fact]
    public void Parse_AWorkbookWithALoneSurrogateInACell_IsRefusedAsAFile()
    {
        // Excel stores a lone surrogate as an escape in the shared strings; ClosedXML turns it back on reading.
        using var output = new MemoryStream();
        output.Write(CustomerList());
        using (var zip = new System.IO.Compression.ZipArchive(output, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("xl/sharedStrings.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open())) xml = reader.ReadToEnd();
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("xl/sharedStrings.xml").Open());
            writer.Write(xml.Replace("Cáp chống cháy", "Cáp _xD800_ chống cháy"));
        }
        var bytes = output.ToArray();

        Assert.Equal("file", Assert.Throws<BoqWorkbookException>(() => ProjectBoqWorkbookParser.Parse(bytes, ProjectBoqTemplateCatalog.Other)).Code);
        Assert.Equal("file", Assert.Throws<BoqWorkbookException>(() => ProjectBoqWorkbookParser.Layouts(bytes)).Code);
    }

    [Fact]
    public void Parse_AFileThatOnlyLooksLikeAWorkbook_IsRefusedAsAFile()
    {
        using var output = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(output, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open())) writer.Write("<w:document/>");

        var error = Assert.Throws<BoqWorkbookException>(() => ProjectBoqWorkbookParser.Parse(output.ToArray(), ProjectBoqTemplateCatalog.Other));
        Assert.Equal("file", error.Code);
    }

    [Fact]
    public void Parse_OtherTemplate_AUnitPriceTitleMergedOverSeveralColumns_IsWarned()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet => sheet.Range("D2:E2").Merge()), ProjectBoqTemplateCatalog.Other);

        Assert.Contains("splitPrice@D2", Warnings(result));
    }

    [Fact]
    public void Parse_OtherTemplate_ACodeColumnIsNotThePrice()
    {
        var result = ProjectBoqWorkbookParser.Parse(CustomerList(sheet =>
        {
            sheet.Column("D").InsertColumnsBefore(1);
            sheet.Cell("D2").Value = "Mã hiệu đơn giá";
            sheet.Cell("D3").Value = "AF.11213";
            sheet.Cell("D4").Value = "AF.22314";
        }), ProjectBoqTemplateCatalog.Other);

        Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(issue => $"{issue.Code}@{issue.Cell}")));
        Assert.Equal([8_600_000m, 420_000m], result.Lines.Select(line => line.UnitPrice!.Value));
    }

    [Fact]
    public void Layouts_ATitleNotKnownIsNotTakenFromTheRowAbove_WhenThatCellIsAnotherColumnsTitle()
    {
        var found = ProjectBoqWorkbookParser.Layouts(CustomerList(sheet =>
        {
            sheet.Cell("B2").Value = "Loại";
            sheet.Cell("E1").Value = "Đơn vị tính: đồng";
        }))[1].Detected!;

        Assert.Equal(("E", null), (found.Amount, found.Unit));
    }

    [Fact]
    public void Parse_OtherTemplate_AHiddenSheet_IsLeftOutUnlessChosen_AndTheLayoutSaysSo()
    {
        var bytes = CustomerList(sheet => sheet.Hide());

        var auto = ProjectBoqWorkbookParser.Parse(bytes, ProjectBoqTemplateCatalog.Other);
        Assert.Equal(["noRows@"], auto.Issues.Select(issue => $"{issue.Code}@{issue.Cell}"));
        Assert.Contains("sheetSkipped@", Warnings(auto));

        Assert.True(ProjectBoqWorkbookParser.Layouts(bytes)[1].Hidden);
        var chosen = ProjectBoqWorkbookParser.Parse(bytes, ProjectBoqTemplateCatalog.Other, [new BoqSheetMapping("Bill 1", 2, null, "A", "B", "C", "D", "E")]);
        Assert.Equal(2, chosen.Lines.Count);
    }

    [Fact]
    public void Layouts_ListsEverySheetWithItsColumns_AndSuggestsTheRowWhenNoTitleIsKnown()
    {
        var layouts = ProjectBoqWorkbookParser.Layouts(CustomerList(sheet => sheet.Row(2).Delete()));

        var cover = layouts[0];
        Assert.Equal("Cover", cover.Sheet);
        Assert.Null(cover.Detected);
        var bill = layouts[1];
        Assert.Null(bill.Detected);
        Assert.Equal(["A", "B", "C", "D", "E"], bill.Columns.Select(column => column.Letter));
        Assert.Equal(2, bill.SuggestedHeaderRow); // The first row of text left, after the titles were deleted.

        var found = ProjectBoqWorkbookParser.Layouts(CustomerList())[1].Detected!;
        Assert.Equal(("A", "C", "D", "E", 2), (found.Description, found.Quantity, found.UnitPrice, found.Amount, found.HeaderRow));
    }
}
