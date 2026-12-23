using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed record MaterialSampleRegisterExport(byte[] Content, string FileName);

public interface IMaterialSampleRegisterExportService
{
    Task<MaterialSampleRegisterExport> ExportAsync(int projectId, CancellationToken ct);
}

/// <summary>
/// Exports the material sample slips of a project as form TC-M05 (PH-06, "Danh mục tiến độ trình duyệt vật liệu"),
/// one row per round. A download only: the form's storage folder is not agreed yet, so nothing is filed.
/// </summary>
public sealed class MaterialSampleRegisterExportService(AppDbContext db) : IMaterialSampleRegisterExportService
{
    public const string FormCode = "TC-M05";
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string DateFormat = "dd/MM/yyyy";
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

    public async Task<MaterialSampleRegisterExport> ExportAsync(int projectId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => new { x.Code, x.Name }).SingleAsync(ct);
        var slips = await db.MaterialSamples.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Status != MaterialSampleStatus.Cancelled)
            .OrderBy(x => x.Number)
            .Select(x => new
            {
                x.Number,
                x.Name,
                Rounds = x.Rounds.OrderBy(round => round.Round)
                    .Select(round => new { round.Round, round.Name, round.SubmittedDate, round.NeedByDate, round.Result, round.ResultDate, round.ResultComment })
                    .ToList(),
            })
            .ToListAsync(ct);
        var zone = await DisplaySettings.ZoneAsync(db, ct);

        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet(FormCode);
        WriteHeading(sheet, $"{project.Code} - {project.Name}", DisplaySettings.TodayIn(zone));
        var r = HeaderRow;
        foreach (var slip in slips)
        {
            // A slip not submitted yet is still a material of the list, with the progress dates empty.
            if (slip.Rounds.Count == 0)
            {
                WriteRow(sheet, ++r, slip.Number, slip.Name, "Nháp");
                continue;
            }
            foreach (var round in slip.Rounds)
            {
                WriteRow(sheet, ++r, slip.Number, round.Name,
                    round.Result is { } result ? Results[result] : "Đã trình chủ đầu tư");
                sheet.Cell(r, 5).Value = round.SubmittedDate.Date;
                sheet.Cell(r, 6).Value = round.NeedByDate.Date;
                if (round.ResultDate is { } resultDate) sheet.Cell(r, 7).Value = resultDate.Date;
                sheet.Cell(r, 8).Value = round.ResultComment ?? "";
                sheet.Cell(r, 9).Value = round.Round;
            }
        }
        // Commencement and plan day (columns 3 and 4) stay empty for the site to fill: a slip does not record them.
        for (var column = 3; column <= 7; column++) sheet.Column(column).Style.DateFormat.Format = DateFormat;
        var table = sheet.Range(GroupRow, 1, r, Columns.Length);
        table.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorder(XLBorderStyleValues.Thin)
            .Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        var fileName = $"{FormCode}_VatLieu_{project.Code}_{DisplaySettings.UtcNowIn(zone):yyyyMMdd-HHmm}.xlsx";
        return new MaterialSampleRegisterExport(stream.ToArray(), fileName);
    }

    /// <summary>The top of the paper form: title, project, date, number and the grouped column headers.</summary>
    private static void WriteHeading(IXLWorksheet sheet, string project, DateTime today)
    {
        sheet.Cell(1, 1).Value = "DANH MỤC TIẾN ĐỘ TRÌNH DUYỆT VẬT LIỆU / PROGRESS OF MATERIALS APPROVAL";
        sheet.Range(1, 1, 1, Columns.Length).Merge().Style.Font.SetBold().Font.SetFontSize(14)
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
        sheet.Cell(2, 1).Value = $"Biểu mẫu: {FormCode}";
        sheet.Cell(3, 1).Value = $"Công trình/Project: {project}";
        sheet.Cell(4, 1).Value = $"Ngày tháng/Date: {today.ToString(DateFormat, System.Globalization.CultureInfo.InvariantCulture)}";
        sheet.Cell(5, 1).Value = "Số/No:";

        foreach (var (first, last, title) in new[] { (1, 2, "Vật liệu/Materials"), (3, 4, "Kế hoạch trình nộp"), (5, 7, "Trình/duyệt/Submit/Approval") })
        {
            sheet.Cell(GroupRow, first).Value = title;
            sheet.Range(GroupRow, first, GroupRow, last).Merge();
        }
        for (var i = 0; i < Columns.Length; i++)
        {
            sheet.Cell(HeaderRow, i + 1).Value = Columns[i].Header;
            sheet.Column(i + 1).Width = Columns[i].Width;
        }
        sheet.Range(GroupRow, 1, HeaderRow, Columns.Length).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.LightGray)
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
    }

    private static void WriteRow(IXLWorksheet sheet, int row, int number, string name, string status)
    {
        sheet.Cell(row, 1).Value = MaterialSampleService.Code(number);
        sheet.Cell(row, 2).Value = name;
        sheet.Cell(row, 10).Value = status;
    }
}
