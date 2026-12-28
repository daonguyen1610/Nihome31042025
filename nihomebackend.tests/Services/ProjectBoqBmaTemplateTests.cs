using ClosedXML.Excel;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

// The header-driven BMA template (18 columns, FR-039 to FR-044): sheets are found by their row 1 titles.
public sealed class ProjectBoqBmaTemplateTests
{
    private static readonly BoqTemplate Template = ProjectBoqTemplateCatalog.Find("BMA-18-COT")!;
    private static readonly string[] Titles = Template.HeaderColumns.ToArray();

    // Columns: A Chỉ mục, C Tên, D Đơn vị, E Thương hiệu, F Khối lượng, G Đơn giá, J Thành tiền, K/L vật liệu/nhân công.
    private static IXLWorksheet Sheet(XLWorkbook book, string name, string[]? titles = null)
    {
        var sheet = book.AddWorksheet(name);
        var row = titles ?? Titles;
        for (var column = 0; column < row.Length; column++) sheet.Cell(1, column + 1).Value = row[column];
        return sheet;
    }

    private static void Item(IXLWorksheet sheet, int row, object? stt, string name, string? unit, object? quantity, object? price, object? amount)
    {
        if (stt != null) sheet.Cell(row, 1).Value = XLCellValue.FromObject(stt);
        sheet.Cell(row, 3).Value = name;
        if (unit != null) sheet.Cell(row, 4).Value = unit;
        if (quantity != null) sheet.Cell(row, 6).Value = XLCellValue.FromObject(quantity);
        if (price != null) sheet.Cell(row, 7).Value = XLCellValue.FromObject(price);
        if (amount != null) sheet.Cell(row, 10).Value = XLCellValue.FromObject(amount);
    }

    private static byte[] Save(XLWorkbook book)
    {
        book.RecalculateAllFormulas();
        using var output = new MemoryStream();
        book.SaveAs(output, new SaveOptions { EvaluateFormulasBeforeSaving = true });
        return output.ToArray();
    }

    private static BoqWorkbookParseResult Parse(Action<XLWorkbook> build)
    {
        using var book = new XLWorkbook();
        build(book);
        return ProjectBoqWorkbookParser.Parse(Save(book), Template);
    }

    private static string[] Warnings(BoqWorkbookParseResult result) => result.Warnings.Select(warning => $"{warning.Code}@{warning.Sheet}!{warning.Cell}").ToArray();

    [Fact]
    public void Catalog_TitlesFollowTheColumnPositionsTheReaderUses()
    {
        Assert.Equal("Chỉ mục", Titles[0]);
        Assert.Equal("Tên hạng mục", Titles[2]);
        Assert.Equal("Khối lượng", Titles[5]);
        Assert.Equal("Thành tiền", Titles[9]);
        Assert.Equal("Hạng mục là vật liệu", Titles[17]);
        Assert.Equal(18, Titles.Length);
    }

    [Fact]
    public void Parse_AColumnTheUserAdded_AndASecondCopyOfAKnownColumn_AreNamed()
    {
        var titles = Titles.Append("Ghi chú riêng").Append("Thương hiệu").ToArray();

        var result = Parse(book => Item(Sheet(book, "A", titles), 2, 1, "Cọc D300", "m", 10, 100, 1000));

        Assert.Equal(["Ghi chú riêng", "Thương hiệu"],
            result.Warnings.Where(warning => warning.Code == "columnIgnored").Select(warning => warning.Limit).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Parse_ReadsAnySheetWithTheTitles_NotByName_AndIgnoresAccentsCaseAndSpaces()
    {
        var folded = Titles.Select(title => title switch
        {
            "Chỉ mục" => "CHI MUC",
            "Tên hạng mục" => " ten hang muc ",
            "Đơn vị" => "don vi",
            "Khối lượng" => "Khoi luong",
            "Đơn giá" => "DON GIA",
            "Thành tiền" => "thanh tien",
            _ => title,
        }).ToArray();
        var result = Parse(book =>
        {
            Item(Sheet(book, "Bất kỳ"), 2, 1, "Cọc D300", "m", 10, 100, 1000);
            Item(Sheet(book, "Sheet khác", folded), 2, 1, "Cọc D400", "m", 2, 50, 100);
        });

        Assert.True(result.IsValid);
        Assert.Equal(["Bất kỳ-1", "Sheet khác-1"], result.Lines.Select(line => line.ItemCode));
        Assert.Equal(2, result.Sheets.Count);
        Assert.Equal(1100m, result.Sheets.Sum(sheet => sheet.Total));
    }

    [Fact]
    public void Parse_SheetThatLacksARequiredTitle_IsSkippedAndNamed()
    {
        var withoutAmount = Titles.Where(title => title != "Thành tiền").ToArray();
        var result = Parse(book =>
        {
            Item(Sheet(book, "Tốt"), 2, 1, "A", "m", 1, 10, 10);
            Sheet(book, "Bìa", withoutAmount).Cell(2, 1).Value = "x";
        });

        Assert.True(result.IsValid);
        Assert.Single(result.Sheets);
        Assert.Contains(result.Warnings, warning => warning is { Code: "headerSheetSkipped", Sheet: "Bìa", Limit: "Thành tiền" });
    }

    [Fact]
    public void Parse_RepeatedRequiredTitle_SkipsTheSheet()
    {
        var repeated = Titles.Append("Đơn vị").ToArray();
        var result = Parse(book =>
        {
            Item(Sheet(book, "Tốt"), 2, 1, "A", "m", 1, 10, 10);
            Sheet(book, "Lặp", repeated);
        });

        Assert.Contains(result.Warnings, warning => warning is { Code: "headerSheetRepeated", Sheet: "Lặp", Limit: "Đơn vị" });
    }

    [Fact]
    public void Parse_RequiredTitlesInTheWrongOrder_SkipsTheSheet()
    {
        var swapped = Titles.ToArray();
        (swapped[5], swapped[9]) = (swapped[9], swapped[5]);
        var result = Parse(book =>
        {
            Item(Sheet(book, "Tốt"), 2, 1, "A", "m", 1, 10, 10);
            Sheet(book, "Sai thứ tự", swapped);
        });

        Assert.Contains(result.Warnings, warning => warning is { Code: "headerSheetOrder", Sheet: "Sai thứ tự" });
    }

    [Fact]
    public void Parse_WhenNoSheetQualifies_FailsAndNamesTheUnreadSheets()
    {
        var result = Parse(book => Sheet(book, "Bìa", ["Tên", "Giá"]));

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue is { Code: "headerSheetSkipped", Sheet: "Bìa" });
    }

    [Fact]
    public void Parse_DeletedOptionalColumn_IsWarnedAndReadAsBlank()
    {
        var result = Parse(book => Item(Sheet(book, "A", Titles.Where(title => title != "Thương hiệu").ToArray()), 2, 1, "A", "m", 1, 10, 10));

        Assert.True(result.IsValid);
        Assert.Contains(result.Warnings, warning => warning is { Code: "columnMissing", Limit: "Thương hiệu" });
        Assert.Null(result.Lines[0].Detail!.Brand);
    }

    [Fact]
    public void Parse_GroupRowsNameTheItemsBelow_AndRowsWithoutNumbersOrNameAreIgnored()
    {
        var result = Parse(book =>
        {
            var sheet = Sheet(book, "S");
            sheet.Cell(2, 3).Value = "PHẦN THÔ";
            Item(sheet, 3, 1, "Đổ bê tông", "m3", 2, 100, 200);
            sheet.Cell(4, 1).Value = "";
            sheet.Cell(5, 3).Value = "PHẦN HOÀN THIỆN";
            Item(sheet, 6, 2, "Sơn", "m2", 1, 10, 10);
        });

        Assert.Equal(["PHẦN THÔ", "PHẦN HOÀN THIỆN"], result.Lines.Select(line => line.GroupName));
    }

    [Fact]
    public void Parse_ItemWithoutUnitButWithQuantityAndPrice_IsKeptWithAWarning()
    {
        var result = Parse(book => Item(Sheet(book, "S"), 2, 1, "Máy", null, 1, 500, 500));

        Assert.Single(result.Lines);
        Assert.Contains("unitMissing@S!D2", Warnings(result));
        Assert.Equal(1, result.Sheets[0].MissingUnitCount);
    }

    [Fact]
    public void Parse_RowWithoutUnitAndOnlyAnAmount_IsNotReadAndNamed()
    {
        var result = Parse(book => Item(Sheet(book, "S"), 2, null, "Tổng", null, null, null, 900));

        Assert.Empty(result.Lines);
        Assert.Equal(1, result.Sheets[0].SkippedCount);
        Assert.Contains("rowIncomplete@S!J2", Warnings(result));
    }

    [Fact]
    public void Parse_ItemWithoutIndex_IsNotRead()
    {
        var result = Parse(book => Item(Sheet(book, "S"), 2, null, "Cọc", "m", 1, 10, 10));

        Assert.Empty(result.Lines);
        Assert.Contains("itemNumberMissing@S!A2", Warnings(result));
    }

    [Fact]
    public void Parse_ZeroAndBlankQuantity_AreKeptAsZeroWithAWarning()
    {
        var result = Parse(book =>
        {
            var sheet = Sheet(book, "S");
            Item(sheet, 2, 1, "A", "m", 0, 10, 0);
            Item(sheet, 3, 2, "B", "m", null, 10, 0);
        });

        Assert.Equal([0m, 0m], result.Lines.Select(line => line.Quantity));
        Assert.Equal(["quantityZero@S!F2", "quantityZero@S!F3"], Warnings(result).Where(item => item.StartsWith("quantityZero")));
    }

    [Fact]
    public void Parse_NegativeQuantityAndAmount_AreKeptCountedAndReduceTheTotal()
    {
        var result = Parse(book =>
        {
            var sheet = Sheet(book, "S");
            Item(sheet, 2, 1, "A", "m", 10, 100, 1000);
            Item(sheet, 3, 2, "Giảm giá", "gói", -1, 300, -300);
        });

        Assert.True(result.IsValid);
        Assert.Equal(-1m, result.Lines[1].Quantity);
        Assert.Equal(-300m, result.Lines[1].Amount);
        Assert.Equal(1, result.Sheets[0].NegativeQuantityCount);
        Assert.Equal(700m, result.Sheets[0].Total);
        Assert.Contains("quantityNegative@S!F3", Warnings(result));
    }

    [Fact]
    public void Parse_ZeroOrBlankPrice_IsMissingPriceWithAmountZero()
    {
        var result = Parse(book =>
        {
            var sheet = Sheet(book, "S");
            Item(sheet, 2, 1, "A", "m", 5, 0, 700);
            Item(sheet, 3, 2, "B", "m", 5, null, null);
        });

        Assert.All(result.Lines, line => Assert.Null(line.UnitPrice));
        Assert.All(result.Lines, line => Assert.Equal(0m, line.Amount));
        Assert.Equal(2, result.Sheets[0].MissingPriceCount);
        Assert.DoesNotContain(Warnings(result), item => item.StartsWith("priceMissing"));
    }

    [Fact]
    public void Parse_AmountThatDiffersFromQuantityTimesPrice_KeepsTheFileValueWithAWarning()
    {
        var result = Parse(book => Item(Sheet(book, "S"), 2, 1, "A", "m", 2, 100, 150));

        Assert.Equal(150m, result.Lines[0].Amount);
        Assert.Contains("amountMismatch@S!J2", Warnings(result));
    }

    [Fact]
    public void Parse_BlankAmountOnAPricedLine_UsesQuantityTimesPriceWithAWarning()
    {
        var result = Parse(book => Item(Sheet(book, "S"), 2, 1, "A", "m", 2, 100, null));

        Assert.Equal(200m, result.Lines[0].Amount);
        Assert.Contains("amountMismatch@S!J2", Warnings(result));
    }

    [Fact]
    public void Parse_AmountFormula_IsReadFromItsStoredResult()
    {
        var result = Parse(book =>
        {
            var sheet = Sheet(book, "S");
            Item(sheet, 2, 1, "A", "m", 3, 100, null);
            sheet.Cell("J2").FormulaA1 = "F2*G2";
        });

        Assert.Equal(300m, result.Lines[0].Amount);
        Assert.DoesNotContain(Warnings(result), item => item.StartsWith("amountMismatch"));
    }

    [Fact]
    public void Parse_ItemCode_IsSheetDashIndex_AsDisplayedText()
    {
        var result = Parse(book =>
        {
            var sheet = Sheet(book, "Cọc D300");
            Item(sheet, 2, "1.10", "A", "m", 1, 10, 10);
            Item(sheet, 3, 1.1, "B", "m", 1, 10, 10);
            Item(sheet, 4, 2, "C", "m", 1, 10, 10);
        });

        Assert.Equal(["Cọc D300-1.10", "Cọc D300-1.1", "Cọc D300-2"], result.Lines.Select(line => line.ItemCode));
        Assert.Equal("1.10", result.Lines[0].Stt);
    }

    [Fact]
    public void Parse_ItemCode_OfANumberCell_IsTheTextExcelShows()
    {
        var result = Parse(book =>
        {
            var sheet = Sheet(book, "S");
            Item(sheet, 2, 1.1, "A", "m", 1, 10, 10);
            sheet.Cell("A2").Style.NumberFormat.Format = "0.00";
            Item(sheet, 3, 1.1, "B", "m", 1, 10, 10);
        });

        Assert.Equal(["S-1.10", "S-1.1"], result.Lines.Select(line => line.ItemCode));
        Assert.DoesNotContain(Warnings(result), item => item.StartsWith("codeDuplicated"));
    }

    [Fact]
    public void Parse_OnlyAQuantityMayBeNegative_APriceOrAnAmountOnAPositiveQuantityMayNot()
    {
        var result = Parse(book =>
        {
            var sheet = Sheet(book, "S");
            Item(sheet, 2, 1, "Giá âm", "m", 1, -10, -10);
            Item(sheet, 3, 2, "Thành tiền âm", "m", 1, 10, -10);
            Item(sheet, 4, 3, "Giảm giá", "gói", -1, 10, -10);
        });

        Assert.Null(result.Lines[0].UnitPrice);
        Assert.Contains("priceUnreadable@S!G2", Warnings(result));
        Assert.Equal((10m, 10m), (result.Lines[1].UnitPrice, result.Lines[1].Amount));
        Assert.Contains("amountMismatch@S!J3", Warnings(result));
        Assert.Equal(-10m, result.Lines[2].Amount);
        Assert.DoesNotContain("amountMismatch@S!J4", Warnings(result));
    }

    [Fact]
    public void Parse_QuantityTimesPriceBeyondTheAmountColumn_IsAnUnreadablePrice()
    {
        var result = Parse(book => Item(Sheet(book, "S"), 2, 1, "A", "m", 1_000_000, 1_000_000_000, null));

        Assert.True(result.IsValid);
        Assert.Null(result.Lines[0].UnitPrice);
        Assert.Equal(0m, result.Lines[0].Amount);
        Assert.Contains("priceUnreadable@S!G2", Warnings(result));
    }

    [Fact]
    public void Parse_DuplicateCodeIgnoringCase_GetsASuffixInFileOrderAndAWarning()
    {
        var result = Parse(book =>
        {
            var sheet = Sheet(book, "S");
            Item(sheet, 2, "a", "A1", "m", 1, 10, 10);
            Item(sheet, 3, "A", "A2", "m", 1, 10, 10);
            Item(sheet, 4, "a ", "A3", "m", 1, 10, 10);
        });

        Assert.Equal(["S-a", "S-A#2", "S-a#3"], result.Lines.Select(line => line.ItemCode));
        Assert.Equal(["codeDuplicated@S!A3", "codeDuplicated@S!A4"], Warnings(result).Where(item => item.StartsWith("codeDuplicated")));
        Assert.All(result.Lines, line => Assert.True(line.ItemCode.Length <= 80));
    }

    [Fact]
    public void Parse_LongestSheetNameAndIndex_StaysWithinTheCodeColumn()
    {
        var result = Parse(book => Item(Sheet(book, new string('s', 31)), 2, new string('1', 30), "A", "m", 1, 10, 10));

        Assert.True(result.Lines[0].ItemCode.Length <= 80);
    }

    [Fact]
    public void Parse_OtherColumns_AreStoredAsInTheFile_AndMaterialAmountsNeverChangeTheTotal()
    {
        var result = Parse(book =>
        {
            var sheet = Sheet(book, "S");
            Item(sheet, 2, 1, "A", "m", 2, 100, 200);
            sheet.Cell("B2").Value = "DM-01";
            sheet.Cell("E2").Value = "TOTO";
            sheet.Cell("K2").Value = 1;
            sheet.Cell("L2").Value = 5;
            sheet.Cell("M2").Value = 7;
            sheet.Cell("P2").Value = "CT-9";
            sheet.Cell("Q2").Value = "Ghi chú";
            sheet.Cell("R2").Value = "x";
        });

        var detail = result.Lines[0].Detail!;
        Assert.Equal(("DM-01", "TOTO", "Ghi chú", "CT-9", true), (detail.CustomerCode, detail.Brand, detail.Note, detail.WorkCode, detail.IsMaterial));
        Assert.Equal((1m, 5m, 7m), (detail.MaterialAmount, detail.LabourAmount, detail.PlannedMaterial));
        Assert.Equal(200m, result.Sheets[0].Total);
        Assert.DoesNotContain(Warnings(result), item => item.StartsWith("amountMismatch"));
    }

    [Fact]
    public void Parse_AnItemWithoutAName_RejectsTheUpload_NamingTheCell()
    {
        var result = Parse(book => Item(Sheet(book, "S"), 2, 1, "", "m", 1, 10, 10));

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Code == "descriptionRequired" && issue.Cell == "C2");
    }

    [Fact]
    public void Parse_AnyValueInTheMaterialColumn_IsYes_EvenATickBox()
    {
        var result = Parse(book =>
        {
            var sheet = Sheet(book, "S");
            Item(sheet, 2, 1, "A", "m", 1, 10, 10);
            sheet.Cell("R2").Value = true;
            Item(sheet, 3, 2, "B", "m", 1, 10, 10);
            sheet.Cell("R3").Value = "  ";
        });

        Assert.True(result.Lines[0].Detail!.IsMaterial);
        Assert.False(result.Lines[1].Detail!.IsMaterial);
    }

    [Fact]
    public void Parse_EmptyMaterialFlag_IsFalse_AndTextInANumberColumnIsBlanked()
    {
        var result = Parse(book =>
        {
            var sheet = Sheet(book, "S");
            Item(sheet, 2, 1, "A", "m", 1, 10, 10);
            sheet.Cell("M2").Value = "nhiều";
        });

        Assert.False(result.Lines[0].Detail!.IsMaterial);
        Assert.Null(result.Lines[0].Detail!.PlannedMaterial);
        Assert.Contains("textBlanked@S!M2", Warnings(result));
    }

    [Fact]
    public void Parse_SameBytes_GiveTheSameHash_AndFixedTemplatesStillUseTheirOwnReader()
    {
        var fixedTemplate = ProjectBoqTemplateCatalog.Find("PCCC-CAN-HO")!;
        Assert.False(fixedTemplate.IsHeaderDriven);
        Assert.True(Template.IsHeaderDriven);
        Assert.Empty(Template.Sheets);
    }
}
