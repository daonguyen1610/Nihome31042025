using System.Text;
using ClosedXML.Excel;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
namespace nihomebackend.tests.Services;

public sealed class SurveyConditionWorkbookTests
{
    private static readonly InfrastructureType[] Infrastructure =
    [
        new("electricity", "Cấp điện"),
        new("water-supply", "Cấp nước"),
    ];
    private static byte[] Template() => SurveyConditionWorkbook.CreateTemplate(Infrastructure);
    private static string[] ToCsvLines(byte[] workbook)
    {
        Assert.True(SurveyConditionWorkbook.TryToCsv(new MemoryStream(workbook), Infrastructure, out var csv, out var error), error);
        return Encoding.UTF8.GetString(csv).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    }
    [Fact]
    public void Template_HasOnlyVietnameseColumnsAndNoCodes()
    {
        using var book = new XLWorkbook(new MemoryStream(Template()));
        var sheet = book.Worksheet(SurveyConditionWorkbook.SheetName);
        Assert.Equal(["Điều kiện", "Tình trạng", "Giá trị (số)", "Đơn vị", "Mô tả", "Ghi chú"],
            sheet.Row(1).Cells(1, 6).Select(cell => cell.GetString()));
        Assert.Equal(["Bề rộng lối vào", "Cao độ nền", "Hạ tầng: Cấp điện", "Hạ tầng: Cấp nước"],
            sheet.Range("A2:A5").Cells().Select(cell => cell.GetString()));
        Assert.DoesNotContain(sheet.CellsUsed(), cell => cell.GetString().Contains("access-width"));
        Assert.Equal(6, sheet.LastColumnUsed()!.ColumnNumber());
    }
    [Fact]
    public void Template_ConvertsToTheSameRowsAsTheCsvTemplate()
    {
        var lines = ToCsvLines(Template());
        Assert.Equal(string.Join(',', SurveyConditionService.CsvHeaders), lines[0]);
        Assert.Equal("RightOfWay,access-width,Unknown,,m,,,", lines[1]);
        Assert.Equal("Elevation,site-elevation,Unknown,,m,,,", lines[2]);
        Assert.Equal("Infrastructure,electricity,Unknown,,,electricity,,", lines[3]);
        Assert.Equal("Infrastructure,water-supply,Unknown,,,water-supply,,", lines[4]);
        Assert.Equal(5, lines.Length);
    }
    [Fact]
    public void TryToCsv_VietnameseLabelsAndNumbers_BecomeTheImporterCodes()
    {
        using var book = new XLWorkbook(new MemoryStream(Template()));
        var sheet = book.Worksheet(SurveyConditionWorkbook.SheetName);
        sheet.Cell("B3").Value = "Sẵn có";
        sheet.Cell("C3").Value = 3.5;
        sheet.Cell("D3").Value = "m²";
        sheet.Cell("E3").Value = "Có \"cổng\", rộng";
        using var saved = new MemoryStream();
        book.SaveAs(saved);
        var lines = ToCsvLines(saved.ToArray());
        Assert.Equal("Elevation,site-elevation,Available,3.5,m2,,\"Có \"\"cổng\"\", rộng\",", lines[2]);
    }
    [Fact]
    public void TryToCsv_BlankRowsAreSkipped_AndAnUnknownConditionNamesTheRow()
    {
        using var book = new XLWorkbook(new MemoryStream(Template()));
        var sheet = book.Worksheet(SurveyConditionWorkbook.SheetName);
        sheet.Row(3).Clear();
        sheet.Cell("A7").Value = "Hạ tầng: Khí nén";
        sheet.Cell("B7").Value = "Sẵn có";
        using var saved = new MemoryStream();
        book.SaveAs(saved);
        var ok = SurveyConditionWorkbook.TryToCsv(new MemoryStream(saved.ToArray()), Infrastructure, out _, out var error);
        Assert.False(ok);
        Assert.Equal("Dòng 7: điều kiện 'Hạ tầng: Khí nén' không có trong danh sách. Chọn từ danh sách thả xuống.", error);
        sheet.Row(7).Clear();
        using var fixedBook = new MemoryStream();
        book.SaveAs(fixedBook);
        Assert.Equal(4, ToCsvLines(fixedBook.ToArray()).Length);
    }
    [Fact]
    public void ToExcelError_UsesExcelWordsAndColumns()
    {
        var error = SurveyConditionWorkbook.ToExcelError(new CsvImportError
        {
            Row = 3,
            Column = 4,
            Message = "NumericValue ở dòng 3 phải là số. Thiếu dòng bắt buộc RightOfWay/access-width với UnitCode m. Description là bắt buộc khi trạng thái là Unavailable.",
        }, Infrastructure);
        Assert.Equal(3, error.Column);
        Assert.Equal(
            "Giá trị ở dòng 3 phải là số. Thiếu dòng bắt buộc Bề rộng lối vào với Đơn vị m. Mô tả là bắt buộc khi trạng thái là Không sẵn có.",
            error.Message);
    }
    [Fact]
    public void TryToCsv_NotAnExcelFile_ReturnsAPlainMessage()
    {
        var ok = SurveyConditionWorkbook.TryToCsv(new MemoryStream("Category,Code"u8.ToArray()), Infrastructure, out _, out var error);
        Assert.False(ok);
        Assert.Contains("Không đọc được tệp Excel", error);
    }
}
