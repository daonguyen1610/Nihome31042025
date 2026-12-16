using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IEquipmentAttachmentService
{
    Task<EquipmentDetailResponse?> UploadAsync(int equipmentId, IFormFile? file, int userId, CancellationToken ct);
    Task<ManagedDocumentContent?> DownloadAsync(int equipmentId, long attachmentId, CancellationToken ct);
    Task<EquipmentDetailResponse?> DeleteAsync(int equipmentId, long attachmentId, int userId, CancellationToken ct);
}
/// <summary>Papers on a machine's history card (M-12): a machine that stopped service keeps its papers and takes no new ones.</summary>
public sealed class EquipmentAttachmentService(
    AppDbContext db,
    IBusinessDocumentStorageService storage,
    IEquipmentService equipment,
    ILogger<EquipmentAttachmentService> logger) : IEquipmentAttachmentService
{
    private const BusinessDocumentArea Area = BusinessDocumentArea.Equipment;
    private const int MaxFileNameLength = 255;
    public async Task<EquipmentDetailResponse?> UploadAsync(int equipmentId, IFormFile? file, int userId, CancellationToken ct)
    {
        var machine = await db.Equipment.AsNoTracking().SingleOrDefaultAsync(x => x.Id == equipmentId, ct);
        if (machine is null) return null;
        EnsureNotRetired(machine);
        if (file is null || file.Length == 0 || Path.GetFileName(file.FileName).Length is < 1 or > MaxFileNameLength)
            throw EquipmentRules.Error("EQUIPMENT_ATTACHMENT_INVALID", "Tệp phải có tên từ 1 đến 255 ký tự và không được để trống.");
        BusinessDocumentUploadResponse stored;
        try
        {
            stored = await storage.StoreAsync(file, Area, ct);
        }
        catch (BusinessDocumentStorageException exception)
        {
            throw EquipmentRules.Error("EQUIPMENT_ATTACHMENT_INVALID", exception.Message);
        }
        try
        {
            db.EquipmentAttachments.Add(new EquipmentAttachment
            {
                EquipmentId = equipmentId,
                Path = stored.Path,
                OriginalFileName = stored.OriginalFileName,
                FileSize = stored.FileSize,
                ContentType = storage.GetContent(Area, Path.GetFileName(stored.Path))?.ContentType ?? "application/octet-stream",
                CreatedByUserId = userId,
            });
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            if (!storage.Delete(stored.Path, Area))
                logger.LogError("Could not clean up a failed equipment attachment upload {Path}", stored.Path);
            throw;
        }
        return await equipment.GetAsync(equipmentId, userId, ct);
    }
    public async Task<ManagedDocumentContent?> DownloadAsync(int equipmentId, long attachmentId, CancellationToken ct)
    {
        var attachment = await db.EquipmentAttachments.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == attachmentId && x.EquipmentId == equipmentId && x.DeletedAt == null, ct);
        var content = attachment is null ? null : storage.GetContent(Area, Path.GetFileName(attachment.Path));
        return content is null ? null : content with { OriginalFileName = attachment!.OriginalFileName };
    }
    public async Task<EquipmentDetailResponse?> DeleteAsync(int equipmentId, long attachmentId, int userId, CancellationToken ct)
    {
        var machine = await db.Equipment.AsNoTracking().SingleOrDefaultAsync(x => x.Id == equipmentId, ct);
        if (machine is null) return null;
        EnsureNotRetired(machine);
        var attachment = await db.EquipmentAttachments
            .SingleOrDefaultAsync(x => x.Id == attachmentId && x.EquipmentId == equipmentId && x.DeletedAt == null, ct);
        if (attachment is null) return null;
        // The file goes first: a failed clean-up keeps the paper on the card, so the delete can be tried again.
        if (!storage.Delete(attachment.Path, Area))
            throw EquipmentRules.Error("EQUIPMENT_ATTACHMENT_CLEANUP_FAILED", "Không dọn được tệp trên máy chủ. Hãy thử xóa lại.");
        attachment.DeletedAt = attachment.StorageDeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return await equipment.GetAsync(equipmentId, userId, ct);
    }
    private static void EnsureNotRetired(Equipment machine)
    {
        if (machine.Status == EquipmentStatus.Retired)
            throw EquipmentRules.Error("EQUIPMENT_RETIRED", "Máy đã ngừng dùng.");
    }
}
