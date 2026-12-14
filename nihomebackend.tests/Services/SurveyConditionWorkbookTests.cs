using System.Text;
using ClosedXML.Excel;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class SurveyConditionWorkbookTests
{
    private static string[] ToCsvLines(byte[] workbook)
    {
        Assert.True(SurveyConditionWorkbook.TryToCsv(new MemoryStream(workbook), out var csv, out var error), error);
        return Encoding.UTF8.GetString(csv).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    }

    [Fact]
    public void Template_ConvertsToTheSameRowsAsTheCsvTemplate()
    {
        var lines = ToCsvLines(SurveyConditionWorkbook.CreateTemplate());

        Assert.Equal(string.Join(',', SurveyConditionService.CsvHeaders), lines[0]);
        Assert.Equal("RightOfWay,access-width,Unknown,,m,,,", lines[1]);
        Assert.Equal("Infrastructure,electricity,Unknown,,,electricity,,", lines[3]);
        Assert.Equal(8, lines.Length);
    }

    [Fact]
    public void TryToCsv_VietnameseLabelsAndNumbers_BecomeTheImporterCodes()
    {
        using var book = new XLWorkbook(new MemoryStream(SurveyConditionWorkbook.CreateTemplate()));
        var sheet = book.Worksheet(SurveyConditionWorkbook.SheetName);
        sheet.Cell("A3").Value = "Cao độ";
        sheet.Cell("C3").Value = "Sẵn có";
        sheet.Cell("D3").Value = 3.5;
        sheet.Cell("E3").Value = "m²";
        sheet.Cell("G3").Value = "Có \"cổng\", rộng";
        using var saved = new MemoryStream();
        book.SaveAs(saved);

        var lines = ToCsvLines(saved.ToArray());

        Assert.Equal("Elevation,site-elevation,Available,3.5,m2,,\"Có \"\"cổng\"\", rộng\",", lines[2]);
    }

    [Fact]
    public void TryToCsv_NotAnExcelFile_ReturnsAPlainMessage()
    {
        var ok = SurveyConditionWorkbook.TryToCsv(new MemoryStream("Category,Code"u8.ToArray()), out _, out var error);

        Assert.False(ok);
        Assert.Contains("Không đọc được tệp Excel", error);
    }
}
