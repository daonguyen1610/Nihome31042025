using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

// Procurement records: warehouse slips and equipment handovers are NICON form BB-09 (008-documents-drive FR-023),
// approved vendor ratings are BB-10 (FR-023b).
public sealed partial class LockedRecordPdfService
{
    private const string StockForm = "BB-09";
    private const string RatingForm = "BB-10";

    private async Task<LockedRecordPdfFile> RatingCopyAsync(VendorRating rating, int userId, CancellationToken ct)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var names = await NamesAsync(ct, rating.ProcurementOwnerUserId, rating.PreparedByUserId, rating.ApprovedByUserId);
        var vendor = await db.Vendors.AsNoTracking()
            .Where(item => item.Id == rating.VendorId).Select(item => item.CompanyName).SingleAsync(ct);
        var contract = await db.Contracts.AsNoTracking()
            .Where(item => item.Id == rating.ContractId).Select(item => item.ContractNumber).SingleAsync(ct);
        var approved = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(rating.ApprovedAt!.Value, DateTimeKind.Utc), zone);
        var code = $"DG-{approved.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{rating.Id}";
        var document = new LockedRecordPdfDocument("Đánh giá nhà cung cấp, thầu phụ",
        [
            new("Mã hồ sơ", code),
            new("Nhà cung cấp, thầu phụ", vendor),
            new("Hợp đồng", contract),
            new("Lần đánh giá", Number(rating.VersionNumber)),
            new("Chất lượng (thang 100)", Number(rating.QualityScore)),
            new("Tiến độ (thang 100)", Number(rating.ScheduleScore)),
            new("Chi phí (thang 100)", Number(rating.CostScore)),
            new("An toàn HSE (thang 100)", Number(rating.HseScore)),
            new("Điểm tổng (thang 100)", Number(rating.OverallScore)),
            new("Nhận xét", rating.Comments),
            new("Ghi chú khi duyệt", rating.DecisionReason),
            new("Người phụ trách cung ứng", Name(names, rating.ProcurementOwnerUserId)),
            new("Người lập", Name(names, rating.PreparedByUserId)),
            new("Thời điểm gửi", Time(rating.SubmittedAt, zone)),
            new("Người duyệt", Name(names, rating.ApprovedByUserId)),
            new("Thời điểm duyệt", Time(rating.ApprovedAt, zone)),
            new("Lưu ý", "Đánh giá do quản lý dự án duyệt, chưa qua hội đồng và chưa theo 5 nhóm tiêu chí của BB-10."),
        ], [], []);
        return await StoreAsync(
            ProcurementTarget(RatingForm, nameof(VendorRating), rating.Id, rating.OperationalProjectId, code),
            document, userId, ct);
    }

    private async Task<LockedRecordPdfFile> ReceiptCopyAsync(WarehouseReceipt receipt, int userId, CancellationToken ct)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var names = await NamesAsync(ct, receipt.ReceivedByUserId, receipt.PostedByUserId);
        var original = await db.WarehouseReceipts.AsNoTracking()
            .Where(item => item.Id == receipt.ReversalOfReceiptId).Select(item => item.Code).FirstOrDefaultAsync(ct);
        var contractLineIds = receipt.Lines.Select(line => line.ContractLineId).OfType<int>().Distinct().ToList();
        var contracts = await db.Set<ContractLine>().AsNoTracking()
            .Where(item => contractLineIds.Contains(item.Id))
            .Select(item => new { item.Id, item.Contract.ContractNumber, Vendor = item.Contract.Vendor!.CompanyName })
            .ToDictionaryAsync(item => item.Id, item => (Number: item.ContractNumber, item.Vendor), ct);
        var requestLineIds = receipt.Lines.Select(line => line.MaterialRequestLineId).ToList();
        var items = await db.Set<MaterialRequestLine>().AsNoTracking()
            .Where(item => requestLineIds.Contains(item.Id))
            .Select(item => new
            {
                item.Id,
                item.ProjectBoqLine.ItemCode,
                item.ProjectBoqLine.Description,
                item.ProjectBoqLine.Unit,
            })
            .ToDictionaryAsync(item => item.Id, item => (item.ItemCode, item.Description, item.Unit), ct);
        var document = new LockedRecordPdfDocument(original is null ? "Phiếu nhập kho" : "Phiếu đảo nhập kho",
        [
            new("Mã hồ sơ", receipt.Code),
            new("Phiếu gốc", original),
            new("Lý do đảo", receipt.ReversalReason),
            // Number and vendor stay paired: one receipt can cover several contracts.
            new("Hợp đồng, nhà cung cấp", string.Join("; ",
                contracts.Values.Select(item => Line(item.Number, item.Vendor)).Distinct().Order())),
            new("Người nhận", Name(names, receipt.ReceivedByUserId)),
            new("Thời điểm kiểm nhận", Time(receipt.InspectedAt, zone)),
            new("Người ghi sổ", Name(names, receipt.PostedByUserId)),
            new("Thời điểm ghi sổ", Time(receipt.PostedAt, zone)),
        ],
        // No price: the warehouse screens do not show one either.
        [.. receipt.Lines.Select(line => Line(
            StockLine(items[line.MaterialRequestLineId], line.ReceivedQuantity),
            line.ContractLineId is { } id && contracts.TryGetValue(id, out var contract) ? contract.Number : null))],
        []);
        return await StoreAsync(StockTarget(nameof(WarehouseReceipt), receipt.Id, receipt.OperationalProjectId,
            receipt.Code), document, userId, ct);
    }

    private async Task<LockedRecordPdfFile> IssueCopyAsync(WarehouseIssue issue, int userId, CancellationToken ct)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var names = await NamesAsync(ct, issue.IssuedByUserId, issue.ResponsibleSiteUserId, issue.PostedByUserId);
        var original = await db.WarehouseIssues.AsNoTracking()
            .Where(item => item.Id == issue.ReversalOfIssueId).Select(item => item.Code).FirstOrDefaultAsync(ct);
        var boqLineIds = issue.Lines.Select(line => line.ProjectBoqLineId).ToList();
        var items = await db.Set<ProjectBoqLine>().AsNoTracking()
            .Where(item => boqLineIds.Contains(item.Id))
            .Select(item => new { item.Id, item.ItemCode, item.Description, item.Unit })
            .ToDictionaryAsync(item => item.Id, item => (item.ItemCode, item.Description, item.Unit), ct);
        var document = new LockedRecordPdfDocument(original is null ? "Phiếu xuất kho" : "Phiếu đảo xuất kho",
        [
            new("Mã hồ sơ", issue.Code),
            new("Phiếu gốc", original),
            new("Lý do đảo", issue.ReversalReason),
            new("Hạng mục", issue.WorkItemCode),
            new("Người xuất", Name(names, issue.IssuedByUserId)),
            new("Thời điểm xuất", Time(issue.IssuedAt, zone)),
            new("Người chịu trách nhiệm tại công trường", Name(names, issue.ResponsibleSiteUserId)),
            new("Người ghi sổ", Name(names, issue.PostedByUserId)),
            new("Thời điểm ghi sổ", Time(issue.PostedAt, zone)),
        ],
        [.. issue.Lines.Select(line => StockLine(items[line.ProjectBoqLineId], line.IssuedQuantity))],
        []);
        return await StoreAsync(StockTarget(nameof(WarehouseIssue), issue.Id, issue.OperationalProjectId,
            issue.Code), document, userId, ct);
    }

    // One copy per project the machine leaves or reaches; the company warehouse has no folder.
    private async Task<LockedRecordPdfFile> TransferCopiesAsync(
        EquipmentTransfer transfer, int userId, int signedInUserId, CancellationToken ct)
    {
        var copies = new List<LockedRecordPdfFile>();
        var all = new LockedRecordPdfFile(() => copies.ForEach(copy => copy.Dispose()));
        var projectIds = new[] { transfer.FromProjectId, transfer.ToProjectId }.OfType<int>().Distinct().ToList();
        if (projectIds.Count == 0) return all;

        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var names = await NamesAsync(ct, transfer.CreatedByUserId, transfer.ConfirmerUserId, signedInUserId);
        var places = await db.OperationalProjects.AsNoTracking()
            .Where(item => projectIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => $"{item.Code} - {item.Name}", ct);
        var machine = transfer.Equipment;
        var confirmed = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(transfer.ConfirmedAt!.Value, DateTimeKind.Utc), zone);
        var code = $"DC-{confirmed.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{transfer.Id}";
        var document = new LockedRecordPdfDocument("Phiếu điều chuyển, bàn giao thiết bị",
        [
            new("Mã hồ sơ", code),
            new("Mã máy", machine.Code),
            new("Tên máy", machine.Name),
            new("Số máy", machine.SerialNumber),
            new("Nơi giao", Place(places, transfer.FromProjectId)),
            new("Nơi nhận", Place(places, transfer.ToProjectId)),
            new("Tình trạng khi nhận", transfer.ConditionOnReceipt),
            new("Ghi chú", transfer.Note),
            new("Người lập phiếu", Name(names, transfer.CreatedByUserId)),
            new("Người được chọn xác nhận", Name(names, transfer.ConfirmerUserId)),
            new("Người xác nhận thay", signedInUserId == transfer.ConfirmerUserId ? null : Name(names, signedInUserId)),
            new("Thời điểm xác nhận", Time(transfer.ConfirmedAt, zone)),
        ], [], []);
        try
        {
            foreach (var projectId in projectIds)
                copies.Add(await StoreAsync(
                    StockTarget(nameof(EquipmentTransfer), transfer.Id, projectId, code), document, userId, ct));
        }
        catch
        {
            all.Dispose();
            throw;
        }
        return all;
    }

    private static string StockLine((string Code, string Description, string Unit) item, decimal quantity) =>
        $"{item.Code} {item.Description}: {Number(quantity)} {item.Unit}";

    private static Target StockTarget(string entityType, int recordId, int projectId, string code) =>
        ProcurementTarget(StockForm, entityType, recordId, projectId, code);

    private static Target ProcurementTarget(string form, string entityType, int recordId, int projectId, string code) =>
        new(form, ProjectDocumentSourceModule.Construction, ProjectDocumentCategory.Procurement,
            entityType, recordId, projectId, code);

    private static string Place(IReadOnlyDictionary<int, string> places, int? projectId) =>
        projectId is { } id && places.TryGetValue(id, out var place) ? place : "Kho công ty";
}
