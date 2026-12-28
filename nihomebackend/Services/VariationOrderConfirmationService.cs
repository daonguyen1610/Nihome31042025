using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// The client's (chủ đầu tư) confirmation of an approved, price-changing VO: a date and the signed file (#743).
/// Only a confirmed increase opens quantity for upstream QS batches.
/// </summary>
public interface IVariationOrderConfirmationService
{
    Task<VariationOrderResponse?> RecordAsync(int projectId, int id, IFormFile? file, DateOnly? confirmedOn, string? rowVersion,
        int userId, CancellationToken ct);
    Task<VariationOrderResponse?> WithdrawAsync(int projectId, int id, string? rowVersion, string? reason, int userId, CancellationToken ct);
    Task<ProjectDocumentDownload?> DownloadAsync(int projectId, int id, int userId, CancellationToken ct);
}

public sealed class VariationOrderConfirmationService(
    AppDbContext db,
    IVariationOrderService variationOrders,
    IProjectDocumentService documents,
    IProjectDocumentStorageService storage,
    SiteSettingsService settings) : IVariationOrderConfirmationService
{
    private const int MinReasonLength = 3;

    public async Task<VariationOrderResponse?> RecordAsync(int projectId, int id, IFormFile? file, DateOnly? confirmedOn,
        string? rowVersion, int userId, CancellationToken ct)
    {
        await using var transaction = await ProjectMutationLock.BeginAsync(db, projectId, ct);
        var order = await FindAsync(projectId, id, ct);
        if (order is null) return null;
        await EnsureProjectOpenAsync(projectId, ct);
        CrmConcurrency.EnsureMatches(order.RowVersion, rowVersion);
        if (order.Status != VariationOrderStatus.Approved || !order.ChangesContractPrice)
            throw Error("VO_CONFIRMATION_NOT_ALLOWED",
                $"Chỉ ghi xác nhận của chủ đầu tư cho phát sinh đã duyệt và có đổi giá với chủ đầu tư; {VariationOrderService.Code(order.Number)} chưa đạt điều kiện này.",
                ("code", VariationOrderService.Code(order.Number)));
        var today = await DisplaySettings.TodayAsync(db, ct);
        if (confirmedOn is null || confirmedOn > today)
            throw Error("VO_CONFIRMATION_DATE_INVALID",
                $"Nhập ngày chủ đầu tư xác nhận, không sau hôm nay ({today:dd/MM/yyyy}).", ("today", $"{today:dd/MM/yyyy}"));
        var signed = await ValidateFileAsync(file, ct);

        var document = await documents.UploadAsync(projectId, new ProjectDocumentUploadRequest
        {
            File = signed,
            Category = ProjectDocumentCategory.FinanceContracts,
            SourceModule = ProjectDocumentSourceModule.Construction,
            SourceRecordId = order.Id,
            ContractId = order.ContractId,
        }, userId, canSeeAll: true, ct) ?? throw Error("VO_CONFIRMATION_NOT_ALLOWED", "Không lưu được tệp vào tài liệu dự án.");
        var storedPath = db.ProjectDocuments.Local.Single(x => x.Id == document.Id).LocalPath;
        try
        {
            var previous = Snapshot(order);
            var action = order.ClientConfirmedOn is null ? "recorded" : "rerecorded";
            order.ClientConfirmedOn = confirmedOn;
            order.ClientConfirmationDocumentId = document.Id;
            order.ClientConfirmedByUserId = userId;
            await SaveAsync(order, rowVersion, userId, action, previous, reason: null, ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch
        {
            // The document row rolls back with the transaction; the file must not stay behind.
            storage.DeleteOwned(projectId, storedPath);
            throw;
        }
        return await variationOrders.GetAsync(projectId, id, ct);
    }

    public async Task<VariationOrderResponse?> WithdrawAsync(int projectId, int id, string? rowVersion, string? reason,
        int userId, CancellationToken ct)
    {
        await using var transaction = await ProjectMutationLock.BeginAsync(db, projectId, ct);
        var order = await FindAsync(projectId, id, ct);
        if (order is null) return null;
        await EnsureProjectOpenAsync(projectId, ct);
        CrmConcurrency.EnsureMatches(order.RowVersion, rowVersion);
        if (order.ClientConfirmedOn is null)
            throw Error("VO_CONFIRMATION_NOT_ALLOWED", $"{VariationOrderService.Code(order.Number)} chưa ghi xác nhận của chủ đầu tư.",
                ("code", VariationOrderService.Code(order.Number)));
        var trimmed = reason?.Trim();
        if (trimmed is null || trimmed.Length < MinReasonLength)
            throw Error("VO_CONFIRMATION_REASON_REQUIRED", "Nhập lý do thu hồi, ít nhất 3 ký tự.");

        var previous = Snapshot(order);
        order.ClientConfirmedOn = null;
        order.ClientConfirmationDocumentId = null;
        order.ClientConfirmedByUserId = null;
        await SaveAsync(order, rowVersion, userId, "withdrawn", previous, trimmed, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await variationOrders.GetAsync(projectId, id, ct);
    }

    public async Task<ProjectDocumentDownload?> DownloadAsync(int projectId, int id, int userId, CancellationToken ct)
    {
        var documentId = await db.VariationOrders.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Id == id)
            .Select(x => x.ClientConfirmationDocumentId).SingleOrDefaultAsync(ct);
        return documentId is long value
            ? await documents.DownloadAsync(projectId, value, userId, canSeeAll: true, ct)
            : null;
    }

    private Task<VariationOrder?> FindAsync(int projectId, int id, CancellationToken ct) =>
        db.VariationOrders.SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);

    private async Task EnsureProjectOpenAsync(int projectId, CancellationToken ct)
    {
        await ProjectMutationLock.EnsureNotCancelledAsync(db, projectId, ct);
        var closed = await db.OperationalProjects.AsNoTracking().AnyAsync(x => x.Id == projectId &&
            x.Status == OperationalProjectStatus.Completed, ct);
        if (closed)
            throw Error("VO_CONFIRMATION_PROJECT_CLOSED", "Dự án đã đóng, không ghi hay thu hồi xác nhận của chủ đầu tư được.");
    }

    private async Task<IFormFile> ValidateFileAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            throw Error("VO_CONFIRMATION_FILE_REQUIRED", "Chọn tệp bản xác nhận chủ đầu tư đã ký.");
        var maxMb = await settings.GetUploadLimitMbAsync(UploadLimitKind.ProjectDocuments, ct);
        if (BusinessFileRules.SizeProblem(file, maxMb) is { } problem)
            throw Error("VO_CONFIRMATION_FILE_TOO_LARGE", problem, ("maxMb", $"{maxMb:#,##0}"));
        if (ProjectDocumentStorageService.IsBlocked(file.FileName))
            throw Error("VO_CONFIRMATION_FILE_TYPE", $"Tệp “{file.FileName}” có định dạng không được phép tải lên.",
                ("fileName", file.FileName));
        return file;
    }

    private static object Snapshot(VariationOrder order) =>
        new { order.ClientConfirmedOn, order.ClientConfirmationDocumentId, order.ClientConfirmedByUserId };

    /// <summary>One save keeps the change and its audit row together.</summary>
    private async Task SaveAsync(VariationOrder order, string? rowVersion, int userId, string action, object previous,
        string? reason, CancellationToken ct)
    {
        CrmConcurrency.Apply(db, order, rowVersion);
        order.UpdatedAt = DateTime.UtcNow;
        db.AuditLogs.Add(new AuditLog
        {
            AuditId = Guid.NewGuid().ToString("N"),
            CreatedAt = DateTime.UtcNow,
            ActorUserId = userId,
            Action = $"variation_order.client_confirmation.{action}",
            ResourceType = nameof(VariationOrder),
            ResourceId = order.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Message = $"Client confirmation of {VariationOrderService.Code(order.Number)} {action}.",
            OldValueJson = JsonSerializer.Serialize(previous),
            NewValueJson = JsonSerializer.Serialize(new { Value = Snapshot(order), Reason = reason }),
        });
        await CrmConcurrency.SaveChangesAsync(db, ct);
    }

    private static ConstructionOperationException Error(string code, string message, params (string Name, object Value)[] values) =>
        new(message, code, values.ToDictionary(x => x.Name, x => x.Value));
}
