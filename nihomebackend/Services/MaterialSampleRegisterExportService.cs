using System.Globalization;
using System.Xml;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed record MaterialSampleRegisterExport(byte[] Content, string FileName, string ContentType);

public enum MaterialSampleRegisterFormat
{
    Xlsx,
    Docx,
}

/// <summary>What form TC-M05 or TC-M06 prints. A cell is a string, an int, a date or empty.</summary>
public sealed record MaterialSampleRegisterForm(
    string Title,
    string[] Lines,
    (int Span, string Title)[] Groups,
    (string Header, double Width)[] Columns,
    IReadOnlyList<object?[]> Rows,
    string[] ClosingNotes,
    string ProjectCode,
    string FooterTitle,
    string FormCode,
    bool Portrait = false);

public interface IMaterialSampleRegisterExportService
{
    Task<MaterialSampleRegisterExport> ExportAsync(
        int projectId, CancellationToken ct, MaterialSampleRegisterFormat format = MaterialSampleRegisterFormat.Xlsx);

    /// <summary>
    /// Form TC-M06 of one round, or without a round the lines that would be sent next, for signing before they are.
    /// Null when the slip or the round is not in the project. Closed projects can still print.
    /// </summary>
    Task<MaterialSampleRegisterExport?> ExportSlipAsync(int projectId, int sampleId, int? roundId, CancellationToken ct);
}

/// <summary>
/// Exports the material sample slips of a project as form TC-M05 (PH-06, "Danh mục tiến độ trình duyệt vật liệu"),
/// one row per material in each round, and one slip as form TC-M06. Downloads only: the signed evidence is what is filed.
/// </summary>
public sealed partial class MaterialSampleRegisterExportService(AppDbContext db) : IMaterialSampleRegisterExportService
{
    public const string FormCode = "TC-M05";
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string WordContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    internal const string DateFormat = "dd/MM/yyyy";
    private const string ClosingNoteVi = "Ghi chú/Note: Điền vào biểu mẫu này tương tự như hướng dẫn trong biểu mẫu F002.";
    private const string ClosingNoteEn = "Filling this form as same as the F002 form";
    private const int GroupRow = 7, HeaderRow = 8;

    // The eight columns of TC-M05 with the form's own two-language labels, then round and status.
    private static readonly (string Header, double Width)[] Columns =
    [
        ("Số/No", 10),
        ("Công tác/Content", 40),
        ("Ngày khởi công theo tiến độ hợp đồng/Commencement day", 18),
        ("Ngày trình nộp theo kế hoạch/Plan day", 18),
        ("Ngày trình nộp thực tế/Practical submitted day", 18),
        ("Ngày yêu cầu xét duyệt/Approval requirement day", 18),
        ("Ngày xét duyệt thực tế/Practical approval day", 18),
        ("Ghi chú/Note", 40),
        ("Lần trình", 10),
        ("Trạng thái", 22),
    ];

    private static readonly Dictionary<MaterialSampleResult, string> Results = new()
    {
        [MaterialSampleResult.Passed] = "Đạt",
        [MaterialSampleResult.PassedWithComments] = "Đạt có ý kiến",
        [MaterialSampleResult.Failed] = "Không đạt",
    };

    public async Task<MaterialSampleRegisterExport> ExportAsync(
        int projectId, CancellationToken ct, MaterialSampleRegisterFormat format = MaterialSampleRegisterFormat.Xlsx)
    {
        var project = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => new { x.Code, x.Name }).SingleAsync(ct);
        var slips = await db.MaterialSamples.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status != MaterialSampleStatus.Cancelled)
            .OrderBy(x => x.Number)
            .Include(x => x.Lines)
            .Include(x => x.Rounds).ThenInclude(x => x.Lines)
            .AsSplitQuery().ToListAsync(ct);
        var zone = await DisplaySettings.ZoneAsync(db, ct);

        var rows = new List<object?[]>();
        foreach (var slip in slips)
        {
            if (slip.Status == MaterialSampleStatus.Draft)
            {
                foreach (var line in slip.Lines.OrderBy(x => x.LineNumber))
                    rows.Add(Row(slip.Number, line, "Nháp"));
                continue;
            }
            foreach (var round in slip.Rounds.OrderBy(x => x.Round))
            {
                foreach (var line in round.Lines.OrderBy(x => x.LineNumber))
                {
                    var row = Row(slip.Number, line, line.Result is { } result ? Results[result] : "Đã trình chủ đầu tư");
                    row[4] = round.SubmittedDate.Date;
                    row[5] = round.NeedByDate.Date;
                    row[6] = round.ResultDate?.Date;
                    row[7] = Printable(line.ResultComment);
                    row[8] = round.Round;
                    rows.Add(row);
                }
            }
        }

        var today = DisplaySettings.TodayIn(zone);
        var form = new MaterialSampleRegisterForm(
            Title: "DANH MỤC TIẾN ĐỘ TRÌNH DUYỆT VẬT LIỆU / PROGRESS OF MATERIALS APPROVAL",
            Lines:
            [
                $"Biểu mẫu: {FormCode}",
                $"Công trình/Project: {project.Code} - {Printable(project.Name)}",
                $"Ngày tháng/Date: {today.ToString(DateFormat, CultureInfo.InvariantCulture)}",
                $"Số/No: {project.Code}/{FormCode}",
            ],
            Groups: [(2, "Vật liệu/Materials"), (2, "Kế hoạch trình nộp"), (3, "Trình/duyệt/Submit/Approval")],
            Columns: Columns,
            Rows: rows,
            ClosingNotes: [ClosingNoteVi, ClosingNoteEn],
            ProjectCode: project.Code,
            FooterTitle: $"{FormCode} Danh mục tiến độ trình duyệt vật liệu",
            FormCode: FormCode);

        var word = format == MaterialSampleRegisterFormat.Docx;
        var fileName = $"{FormCode}_VatLieu_{project.Code}_{DisplaySettings.UtcNowIn(zone):yyyyMMdd-HHmm}.{(word ? "docx" : "xlsx")}";
        return word
            ? new MaterialSampleRegisterExport(MaterialSampleRegisterWord.Render(form), fileName, WordContentType)
            : new MaterialSampleRegisterExport(RenderExcel(form), fileName, ContentType);
    }

    private static byte[] RenderExcel(MaterialSampleRegisterForm form)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet(FormCode);
        WriteHeading(sheet, form);
        var r = HeaderRow;
        foreach (var row in form.Rows)
        {
            r++;
            for (var i = 0; i < row.Length; i++)
            {
                XLCellValue value = row[i] switch
                {
                    DateTime date => date,
                    int number => number,
                    string text => text,
                    _ => Blank.Value,
                };
                sheet.Cell(r, i + 1).Value = value;
            }
        }
        for (var column = 3; column <= 7; column++) sheet.Column(column).Style.DateFormat.Format = DateFormat;
        var table = sheet.Range(GroupRow, 1, r, Columns.Length);
        table.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorder(XLBorderStyleValues.Thin)
            .Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top);

        for (var i = 0; i < form.ClosingNotes.Length; i++)
        {
            sheet.Cell(r + 2 + i, 1).Value = form.ClosingNotes[i];
            sheet.Range(r + 2 + i, 1, r + 2 + i, Columns.Length).Merge();
        }

        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.PaperSize = XLPaperSize.A4Paper;
        sheet.PageSetup.FitToPages(1, 0);
        sheet.PageSetup.SetRowsToRepeatAtTop(GroupRow, HeaderRow);
        sheet.PageSetup.Margins.SetBottom(0.7);
        var footer = sheet.PageSetup.Footer;
        footer.Left.AddText(form.ProjectCode.Replace("&", "&&"), XLHFOccurrence.AllPages);
        footer.Center.AddText(XLHFPredefinedText.PageNumber, XLHFOccurrence.AllPages);
        footer.Center.AddText(" / ", XLHFOccurrence.AllPages);
        footer.Center.AddText(XLHFPredefinedText.NumberOfPages, XLHFOccurrence.AllPages);
        footer.Right.AddText(form.FooterTitle, XLHFOccurrence.AllPages);

        // HD 01: the unit's logo top left, the form code top right in bold Times New Roman 11.
        sheet.Row(1).Height = 40;
        using var logo = new MemoryStream(Logo());
        sheet.AddPicture(logo).MoveTo(sheet.Cell(1, 1), 4, 4).ScaleHeight(0.75).ScaleWidth(0.75);
        sheet.PageSetup.Header.Right.AddText(FormCode, XLHFOccurrence.AllPages)
            .SetBold().SetFontName("Times New Roman").SetFontSize(11);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    /// <summary>The top of the paper form: title, project, date, number and the grouped column headers.</summary>
    private static void WriteHeading(IXLWorksheet sheet, MaterialSampleRegisterForm form)
    {
        sheet.Cell(1, 1).Value = form.Title;
        sheet.Range(1, 1, 1, Columns.Length).Merge().Style.Font.SetBold().Font.SetFontSize(14)
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
        for (var i = 0; i < form.Lines.Length; i++) sheet.Cell(2 + i, 1).Value = form.Lines[i];

        var first = 1;
        foreach (var (span, title) in form.Groups)
        {
            sheet.Cell(GroupRow, first).Value = title;
            sheet.Range(GroupRow, first, GroupRow, first + span - 1).Merge();
            first += span;
        }
        for (var i = 0; i < Columns.Length; i++)
        {
            sheet.Cell(HeaderRow, i + 1).Value = Columns[i].Header;
            sheet.Column(i + 1).Width = Columns[i].Width;
        }
        sheet.Range(GroupRow, 1, HeaderRow, Columns.Length).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.LightGray)
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
    }

    /// <summary>Text pasted from Office can carry control characters that no XML file may hold.</summary>
    private static string? Printable(string? text) => text is null
        ? null
        : string.Concat(text.Replace('\v', '\n').Where(c => XmlConvert.IsXmlChar(c) || char.IsSurrogate(c)));

    internal static byte[] Logo()
    {
        using var resource = typeof(MaterialSampleRegisterExportService).Assembly.GetManifestResourceStream("nicon-logo.png")!;
        using var copy = new MemoryStream();
        resource.CopyTo(copy);
        return copy.ToArray();
    }

    private static object?[] Row(int number, MaterialSampleLineDetails line, string status)
    {
        var row = new object?[Columns.Length];
        var code = Printable(line.MaterialCode);
        var name = Printable(line.Name);
        row[0] = $"{MaterialSampleService.Code(number)}/{line.LineNumber:00}";
        row[1] = string.IsNullOrEmpty(code) ? name : $"{code} – {name}";
        row[2] = line.ContractStartDate?.Date;
        row[3] = line.PlannedSubmitDate?.Date;
        row[9] = status;
        return row;
    }
}
