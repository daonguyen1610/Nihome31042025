using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed partial class ConstructionOperationsService
{
    public async Task<MaterialSampleRegisterExport?> ExportMaterialResourceAsync(int projectId, int id, CancellationToken ct)
    {
        var request = await db.ConstructionResourceRequests.AsNoTracking()
            .Include(x => x.Lines).ThenInclude(x => x.ProjectBoqLine)
            .SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId &&
                x.Type == ConstructionResourceType.Material, ct);
        if (request is null) return null;

        var project = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => new { x.Code, x.Name }).SingleAsync(ct);
        var materialRequest = request.HandoffEntityId is long handoffId
            ? await db.MaterialRequests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == handoffId &&
                x.OperationalProjectId == projectId, ct)
            : null;
        var capturedAt = DateTime.UtcNow;
        var itemCodes = request.Lines.Where(x => x.ProjectBoqLine != null)
            .Select(x => x.ProjectBoqLine!.ItemCode).Distinct().ToList();
        var revision = await BoqLineage.CurrentApprovedRevisionIdAsync(db, projectId, ct);
        var currentLines = await db.ProjectBoqLines.AsNoTracking()
            .Where(x => x.ProjectBoqRevisionId == revision && itemCodes.Contains(x.ItemCode))
            .OrderBy(x => x.SortOrder).ToListAsync(ct);
        var currentBoq = currentLines.ToLookup(x => x.ItemCode, StringComparer.OrdinalIgnoreCase);
        ProjectBoqLine? BudgetLine(ConstructionResourceRequestLine line) => line.ProjectBoqLine is { } source
            ? currentBoq[source.ItemCode].FirstOrDefault(x => x.Unit == source.Unit)
            : null;
        var issued = await ResourceIssuedQuantitiesAsync(ResourceBoqIds(request), ct);
        var history = ResourceApprovalChain.History(materialRequest?.ApprovalHistoryJson ?? request.ApprovalHistoryJson)
            .Where(x => x.State is "MaterialRequestSubmitted" or "ResourceApproved" or "CmApproved" or "Approved")
            .OrderBy(x => x.At).ToList();
        var ids = history.Select(x => x.UserId).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FullName ?? x.Email, ct);

        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("MH-M01");
        sheet.Range("A1:I1").Merge().FirstCell().Value = "PHIẾU YÊU CẦU VẬT TƯ";
        sheet.Row(1).Style.Font.SetBold().Font.SetFontSize(16);
        sheet.Cell("A2").Value = "Công trình";
        sheet.Range("B2:I2").Merge().FirstCell().Value = $"{project.Code} - {project.Name}";
        sheet.Cell("A3").Value = "Số phiếu";
        sheet.Cell("B3").Value = request.Code;
        sheet.Cell("D3").Value = "Ngày lập";
        sheet.Cell("E3").Value = request.CreatedAt.Date;
        sheet.Cell("E3").Style.DateFormat.Format = MaterialSampleRegisterExportService.DateFormat;
        sheet.Cell("A4").Value = "Trạng thái";
        sheet.Range("B4:I4").Merge().FirstCell().Value = SlipStatus(materialRequest?.Status.ToString() ?? request.Status.ToString());
        sheet.Cell("A5").Value = "Dự toán và Đã cấp tính lúc (UTC)";
        sheet.Range("D5:I5").Merge().FirstCell().Value = capturedAt;
        sheet.Cell("D5").Style.DateFormat.Format = "dd/MM/yyyy HH:mm:ss";

        var headers = new[] { "STT", "Tên vật tư", "Đơn vị", "Dự toán", "Đã cấp", "Yêu cầu", "Ngày cấp", "Vị trí", "Ghi chú" };
        var widths = new[] { 12, 38, 12, 14, 14, 14, 16, 23, 27 };
        for (var i = 0; i < headers.Length; i++)
        {
            sheet.Cell(7, i + 1).Value = headers[i];
            sheet.Column(i + 1).Width = widths[i];
        }
        sheet.Row(7).Style.Font.Bold = true;
        var row = 7;
        var number = 0;
        foreach (var group in request.Lines.OrderBy(x => x.SortOrder).GroupBy(x => BudgetLine(x)?.GroupName ?? x.ProjectBoqLine?.GroupName))
        {
            sheet.Range(++row, 1, row, 9).Merge().FirstCell().Value = group.Key ?? "Chưa phân nhóm BOQ";
            sheet.Row(row).Style.Font.Bold = true;
            foreach (var line in group)
            {
                row++;
                sheet.Cell(row, 1).Value = ++number;
                sheet.Cell(row, 2).Value = line.ProjectBoqLine?.Description ?? request.WbsCode ?? string.Empty;
                sheet.Cell(row, 3).Value = line.Unit;
                if (line.ProjectBoqLine is { } boq)
                {
                    if (BudgetLine(line) is { } budget) sheet.Cell(row, 4).Value = budget.ApprovedQuantity;
                    sheet.Cell(row, 5).Value = issued.GetValueOrDefault(boq.Id);
                }
                sheet.Cell(row, 6).Value = line.Quantity;
                sheet.Cell(row, 7).Value = request.NeedByDate.Date;
                sheet.Cell(row, 7).Style.DateFormat.Format = MaterialSampleRegisterExportService.DateFormat;
                sheet.Cell(row, 8).Value = line.Location ?? string.Empty;
                sheet.Cell(row, 9).Value = line.Note ?? string.Empty;
            }
        }

        sheet.Range(7, 1, row, 9).Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin)
            .Border.SetInsideBorder(XLBorderStyleValues.Thin).Alignment.SetWrapText();
        row += 2;
        sheet.Range(row, 1, row, 9).Merge().FirstCell().Value =
            "Hồ sơ kèm theo: CO, CQ, hồ sơ kiểm tra và hợp quy.";
        row += 2;
        var signatures = new[] { "Người đề nghị", "Chỉ huy trưởng", "Kế toán trưởng", "Tổng Giám đốc" };
        for (var i = 0; i < signatures.Length; i++)
        {
            var column = 2 * i + 1;
            sheet.Range(row, column, row, column + 1).Merge().FirstCell().Value = signatures[i];
            sheet.Range(row + 1, column, row + 1, column + 1).Merge().Style.Border
                .SetOutsideBorder(XLBorderStyleValues.Thin);
        }
        sheet.Row(row + 1).Height = 48;
        row += 3;
        sheet.Cell(row, 2).Value = "Lịch sử trên hệ thống";
        sheet.Cell(row, 4).Value = "Người thực hiện";
        sheet.Cell(row, 7).Value = "Thời điểm (UTC)";
        sheet.Row(row).Style.Font.Bold = true;
        foreach (var decision in history)
        {
            row++;
            sheet.Cell(row, 2).Value = decision.State == "MaterialRequestSubmitted" ? "Đã kiểm tra" : "Đã duyệt";
            sheet.Cell(row, 4).Value = users.GetValueOrDefault(decision.UserId) ?? decision.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            sheet.Cell(row, 7).Value = decision.At;
            sheet.Cell(row, 7).Style.DateFormat.Format = "dd/MM/yyyy HH:mm";
        }

        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.PaperSize = XLPaperSize.A4Paper;
        sheet.PageSetup.FitToPages(1, 0);
        sheet.PageSetup.SetRowsToRepeatAtTop(7, 7);
        using var logo = new MemoryStream(MaterialSampleRegisterExportService.Logo());
        sheet.AddPicture(logo).MoveTo(sheet.Cell(1, 1), 4, 4).ScaleHeight(0.55).ScaleWidth(0.55);
        sheet.Row(1).Height = 38;
        sheet.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new MaterialSampleRegisterExport(stream.ToArray(), $"{request.Code}.xlsx",
            MaterialSampleRegisterExportService.ContentType);
    }

    private static string SlipStatus(string status) => status switch
    {
        "Draft" => "Nháp",
        "WaitingForVariation" => "Chờ phát sinh",
        "PendingResourceSiteCheck" or "PendingSiteCheck" => "Chờ kiểm tra",
        "PendingResourceApproval" or "PendingCmReview" or "MaterialRequestSubmitted" or "Submitted" => "Chờ duyệt",
        "ResourceReturned" or "ReturnedForRevision" or "Rejected" or "CmRejected" => "Đã trả lại",
        "CmApproved" or "ResourceApproved" or "Approved" => "Đã duyệt",
        "PartiallyFulfilled" => "Đã cấp một phần",
        "Fulfilled" => "Đã cấp đủ",
        "Cancelled" => "Đã hủy",
        _ => status,
    };
}
