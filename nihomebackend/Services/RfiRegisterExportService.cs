using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Services;

public sealed record RfiRegisterExport(byte[] Content, string FileName, long DocumentId);

public interface IRfiRegisterExportService
{
    Task<RfiRegisterExport> ExportAsync(int projectId, int userId, CancellationToken ct);
}

/// <summary>
/// Exports the RFI register as form TC-CB-M16 (PH-08, "Biểu mẫu ISO là đầu ra") and files it in the
/// project documents. The TC-CB forms live in 05_ThiCong/01_ChuanBi, so Drive sync puts it there.
/// </summary>
public sealed class RfiRegisterExportService(AppDbContext db, IProjectDocumentService documents) : IRfiRegisterExportService
{
    public const string FormCode = "TC-CB-M16";
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly string[] Headers =
    [
        "Số TT NICON", "Đơn vị phát hành", "Số TT của đơn vị", "Ngày phát hành",
        "Hạng mục", "Thực hiện", "Ngày yêu cầu", "Ngày CCTT",
    ];

    public async Task<RfiRegisterExport> ExportAsync(int projectId, int userId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => new { x.Code, x.Name }).SingleAsync(ct);
        var rows = await db.Rfis.AsNoTracking().Where(x => x.OperationalProjectId == projectId)
            .OrderBy(x => x.Number)
            .Select(x => new
            {
                x.Number,
                x.IssuingUnit,
                x.IssuerReference,
                x.CreatedAt,
                x.WorkItem,
                Assignee = x.AssignedTo.FullName ?? x.AssignedTo.PhoneNumber ?? "",
                x.AwaitingAssignment,
                x.RequiredBy,
                x.AnsweredAt,
            })
            .ToListAsync(ct);
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone).Date;
        var today = DisplaySettings.TodayIn(zone);

        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("RFI");
        sheet.Cell(1, 1).Value = "DANH MỤC YÊU CẦU CUNG CẤP THÔNG TIN";
        sheet.Range(1, 1, 1, Headers.Length).Merge().Style.Font.SetBold().Font.SetFontSize(14)
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
        sheet.Cell(2, 1).Value = $"Biểu mẫu: {FormCode}";
        sheet.Cell(3, 1).Value = $"Dự án: {project.Code} - {project.Name}";
        sheet.Cell(4, 1).Value = $"Ngày xuất: {today:dd/MM/yyyy}";
        const int headerRow = 6;
        for (var i = 0; i < Headers.Length; i++) sheet.Cell(headerRow, i + 1).Value = Headers[i];
        var header = sheet.Range(headerRow, 1, headerRow, Headers.Length);
        header.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.LightGray)
            .Alignment.SetWrapText().Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
        var r = headerRow;
        foreach (var row in rows)
        {
            r++;
            sheet.Cell(r, 1).Value = $"RFI-{row.Number:00}";
            sheet.Cell(r, 2).Value = row.IssuingUnit;
            sheet.Cell(r, 3).Value = row.IssuerReference ?? "";
            sheet.Cell(r, 4).Value = Local(row.CreatedAt);
            sheet.Cell(r, 5).Value = row.WorkItem;
            // A queued RFI is held by the design head until they name the person who answers.
            sheet.Cell(r, 6).Value = row.AwaitingAssignment ? $"Phòng Thiết kế (chờ TBP {row.Assignee} phân người)" : row.Assignee;
            sheet.Cell(r, 7).Value = row.RequiredBy.Date;
            if (row.AnsweredAt is { } answered) sheet.Cell(r, 8).Value = Local(answered);
        }
        foreach (var column in new[] { 4, 7, 8 }) sheet.Column(column).Style.DateFormat.Format = "dd/MM/yyyy";
        var table = sheet.Range(headerRow, 1, Math.Max(r, headerRow), Headers.Length);
        table.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorder(XLBorderStyleValues.Thin);
        sheet.Columns(1, Headers.Length).AdjustToContents(headerRow, Math.Max(r, headerRow));

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        var content = stream.ToArray();
        var fileName = $"{FormCode}_RFI_{project.Code}_{DisplaySettings.UtcNowIn(zone):yyyyMMdd-HHmm}.xlsx";

        using var upload = new MemoryStream(content);
        var file = new FormFile(upload, 0, content.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = ContentType,
        };
        // The caller holds construction.rfis.create and can view the project (checked by the controller),
        // so the register is filed for them even though plain uploads are kept to the PM.
        var document = await documents.UploadAsync(projectId, new ProjectDocumentUploadRequest
        {
            File = file,
            Category = ProjectDocumentCategory.ConstructionPreparation,
        }, userId, canSeeAll: true, ct)
            ?? throw new ConstructionOperationException("Không lưu được sổ RFI vào tài liệu dự án.");
        return new RfiRegisterExport(content, fileName, document.Id);
    }
}
