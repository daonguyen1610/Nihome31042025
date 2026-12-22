using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Services;

public sealed record SiteSubmittalRegisterExport(byte[] Content, string FileName, long DocumentId);

public interface ISiteSubmittalRegisterExportService
{
    Task<SiteSubmittalRegisterExport> ExportAsync(int projectId, int userId, CancellationToken ct);
}

/// <summary>
/// Exports the site register as form TC-M04 (PH-07, "Danh mục tiến độ trình duyệt shop drawings") and
/// files it in the project documents under the construction preparation folder.
/// </summary>
public sealed class SiteSubmittalRegisterExportService(AppDbContext db, IProjectDocumentService documents) : ISiteSubmittalRegisterExportService
{
    public const string FormCode = "TC-M04";
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    // The eight columns of TC-M04, then the three the register adds.
    private static readonly string[] Headers =
    [
        "Số", "Công tác", "Ngày khởi công theo tiến độ hợp đồng", "Ngày trình nộp theo kế hoạch",
        "Ngày trình nộp thực tế", "Ngày yêu cầu xét duyệt", "Ngày xét duyệt thực tế", "Ghi chú",
        "Nguồn", "Người phụ trách", "Trạng thái",
    ];

    private static readonly Dictionary<SiteSubmittalSource, string> Sources = new()
    {
        [SiteSubmittalSource.Nicon] = "NICON",
        [SiteSubmittalSource.Owner] = "Chủ đầu tư",
        [SiteSubmittalSource.Consultant] = "Tư vấn giám sát",
        [SiteSubmittalSource.Subcontractor] = "Thầu phụ",
    };

    private static readonly Dictionary<SiteSubmittalStatus, string> Statuses = new()
    {
        [SiteSubmittalStatus.Planned] = "Kế hoạch",
        [SiteSubmittalStatus.Submitted] = "Đã trình",
        [SiteSubmittalStatus.ChangesRequested] = "Yêu cầu sửa",
        [SiteSubmittalStatus.Approved] = "Đã duyệt",
        [SiteSubmittalStatus.Distributed] = "Đã phân phối",
        [SiteSubmittalStatus.Recalled] = "Đã thu hồi",
        [SiteSubmittalStatus.Cancelled] = "Đã hủy",
    };

    public async Task<SiteSubmittalRegisterExport> ExportAsync(int projectId, int userId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => new { x.Code, x.Name, x.Status }).SingleAsync(ct);
        // The export files a new project document, so a closed project stays read-only.
        if (project.Status is OperationalProjectStatus.Completed or OperationalProjectStatus.Cancelled)
            throw new SiteSubmittalException(SiteSubmittalCodes.ProjectClosed, "Dự án đã đóng, sổ shop drawing chỉ để xem.");
        var rows = await db.SiteSubmittals.AsNoTracking().Where(x => x.OperationalProjectId == projectId)
            .OrderBy(x => x.Number)
            .Select(x => new
            {
                x.Number,
                x.WorkItem,
                x.ContractStartDate,
                x.PlannedSubmitDate,
                x.ActualSubmitDate,
                x.ApprovalRequiredDate,
                x.ActualApprovalDate,
                x.Note,
                x.Source,
                x.Status,
                Responsible = x.ResponsibleUser.FullName ?? x.ResponsibleUser.PhoneNumber ?? "",
            })
            .ToListAsync(ct);
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var today = DisplaySettings.TodayIn(zone);

        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Shop drawings");
        sheet.Cell(1, 1).Value = "DANH MỤC TIẾN ĐỘ TRÌNH DUYỆT SHOP DRAWINGS";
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
            sheet.Cell(r, 1).Value = row.Number;
            sheet.Cell(r, 2).Value = row.WorkItem;
            SetDate(sheet, r, 3, row.ContractStartDate);
            SetDate(sheet, r, 4, row.PlannedSubmitDate);
            SetDate(sheet, r, 5, row.ActualSubmitDate);
            SetDate(sheet, r, 6, row.ApprovalRequiredDate);
            SetDate(sheet, r, 7, row.ActualApprovalDate);
            sheet.Cell(r, 8).Value = row.Note ?? "";
            sheet.Cell(r, 9).Value = Sources[row.Source];
            sheet.Cell(r, 10).Value = row.Responsible;
            sheet.Cell(r, 11).Value = Statuses[row.Status];
        }
        foreach (var column in new[] { 3, 4, 5, 6, 7 }) sheet.Column(column).Style.DateFormat.Format = "dd/MM/yyyy";
        var table = sheet.Range(headerRow, 1, Math.Max(r, headerRow), Headers.Length);
        table.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorder(XLBorderStyleValues.Thin);
        sheet.Columns(1, Headers.Length).AdjustToContents(headerRow, Math.Max(r, headerRow));

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        var content = stream.ToArray();
        var fileName = $"{FormCode}_ShopDrawings_{project.Code}_{DisplaySettings.UtcNowIn(zone):yyyyMMdd-HHmm}.xlsx";

        using var upload = new MemoryStream(content);
        var file = new FormFile(upload, 0, content.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = ContentType,
        };
        // The caller holds construction.shop-drawings.manage and can view the project (checked by the controller),
        // so the register is filed for them even though plain uploads are kept to the PM.
        var document = await documents.UploadAsync(projectId, new ProjectDocumentUploadRequest
        {
            File = file,
            Category = ProjectDocumentCategory.ConstructionPreparation,
        }, userId, canSeeAll: true, ct)
            ?? throw new ConstructionOperationException("Không lưu được sổ shop drawing vào tài liệu dự án.");
        return new SiteSubmittalRegisterExport(content, fileName, document.Id);
    }

    private static void SetDate(IXLWorksheet sheet, int row, int column, DateTime? value)
    {
        if (value is { } date) sheet.Cell(row, column).Value = date.Date;
    }
}
