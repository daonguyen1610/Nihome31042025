using NihomeBackend.Services;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace nihomebackend.tests.Services;

public sealed class LockedRecordPdfRendererTests
{
    private const string Footer = "BB-07 · DA01 · v2";

    [Fact]
    public void Render_SkipsBlankFieldsAndPrintsSectionsInOrder()
    {
        var record = new LockedRecordPdfDocument(
            "Biên bản nghiệm thu",
            [new("Tên", "Móng A"), new("Mô tả", null), new("Vị trí", ""), new("Ghi chú", " \t")],
            ["Đã kiểm tra"],
            ["ảnh.jpg"]);

        using var pdf = PdfDocument.Open(LockedRecordPdfRenderer.Render(record, Footer));

        Assert.Equal(
            new[]
            {
                (790d, "Biên bản nghiệm thu"),
                (760d, "Tên: Móng A"),
                (745d, "Chi tiết"),
                (730d, "Đã kiểm tra"),
                (715d, "Tệp đính kèm"),
                (700d, "ảnh.jpg"),
                (40d, $"{Footer} · Trang 1/1"),
            },
            ReadLines(pdf.GetPage(1)));
    }

    [Fact]
    public void Render_OmitsEmptySections()
    {
        var record = new LockedRecordPdfDocument("Nhật ký công trường", [], [], []);

        using var pdf = PdfDocument.Open(LockedRecordPdfRenderer.Render(record, Footer));

        Assert.Equal(
            new[] { (790d, "Nhật ký công trường"), (40d, $"{Footer} · Trang 1/1") },
            ReadLines(pdf.GetPage(1)));
    }

    [Fact]
    public void Render_WrapsAtSpacesAndSplitsLongTokens()
    {
        var firstWord = new string('a', 78);
        var token = new string('b', 83);
        var record = new LockedRecordPdfDocument(
            "Biên bản nghiệm thu", [], [$"{firstWord} móng", $"{token}\r\nĐã kiểm tra"], []);

        using var pdf = PdfDocument.Open(LockedRecordPdfRenderer.Render(record, Footer));

        Assert.Equal(
            new[]
            {
                (790d, "Biên bản nghiệm thu"),
                (760d, "Chi tiết"),
                (745d, firstWord),
                (730d, "móng"),
                (715d, token[..82]),
                (700d, token[82..]),
                (685d, "Đã kiểm tra"),
                (40d, $"{Footer} · Trang 1/1"),
            },
            ReadLines(pdf.GetPage(1)));
    }

    [Fact]
    public void Render_CountsLatinAndCjkWidthsOnTheSameLine()
    {
        var firstLine = new string('工', 47) + "abcd";
        var record = new LockedRecordPdfDocument("Biên bản nghiệm thu", [], [firstLine + "e"], []);

        using var pdf = PdfDocument.Open(LockedRecordPdfRenderer.Render(record, Footer));

        var lines = ReadLines(pdf.GetPage(1));
        Assert.Contains((745d, firstLine), lines);
        Assert.Contains((730d, "e"), lines);
    }

    [Fact]
    public void Render_NumbersEachPageAndKeeps48BodyLinesPerPage()
    {
        var rows = Enumerable.Range(1, 46).Select(number => $"Dòng {number}").ToArray();
        var record = new LockedRecordPdfDocument("Biên bản nghiệm thu", [], rows, []);

        using var pdf = PdfDocument.Open(LockedRecordPdfRenderer.Render(record, Footer));

        Assert.Equal(2, pdf.NumberOfPages);
        var firstPage = ReadLines(pdf.GetPage(1));
        Assert.Contains((85d, "Dòng 45"), firstPage);
        Assert.Equal((40d, $"{Footer} · Trang 1/2"), firstPage[^1]);
        Assert.Equal(
            new[] { (790d, "Dòng 46"), (40d, $"{Footer} · Trang 2/2") },
            ReadLines(pdf.GetPage(2)));
    }

    [Fact]
    public void Create_WithoutFooterLeavesLongLineUnwrapped()
    {
        var line = new string('a', 83);

        using var pdf = PdfDocument.Open(SimplePdfWriter.Create([line], "vi"));

        Assert.Equal(new[] { (790d, line) }, ReadLines(pdf.GetPage(1)));
    }

    private static (double Y, string Text)[] ReadLines(Page page) =>
        page.Letters.GroupBy(letter => letter.StartBaseLine.Y)
            .OrderByDescending(line => line.Key)
            .Select(line => (line.Key, string.Concat(line.Select(letter => letter.Value))))
            .ToArray();
}
