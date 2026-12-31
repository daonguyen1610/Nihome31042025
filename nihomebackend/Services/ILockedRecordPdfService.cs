using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>Where the PDF copies of locked records live among the project documents (008-documents-drive FR-017).</summary>
public static class LockedRecordPdfs
{
    public const string Slot = "locked-pdf";

    /// <summary>The permission that reads the PDF of each record type; no other permission does (FR-022).</summary>
    public static readonly IReadOnlyDictionary<string, string> ViewPermissions = new Dictionary<string, string>
    {
        [nameof(SiteDiary)] = "construction.diary.view",
        [nameof(AcceptanceRecord)] = "construction.acceptance.view",
        [nameof(QaQcDossier)] = "construction.qa-qc.view",
        [nameof(HseViolation)] = "construction.hse.view",
        [nameof(ConstructionQsBatch)] = "construction.qs.view",
        [nameof(HandoverRecord)] = "construction.handover.view",
        [nameof(WarehouseReceipt)] = "proc.warehouse.view",
        [nameof(WarehouseIssue)] = "proc.warehouse.view",
        [nameof(EquipmentTransfer)] = "proc.equipment.view",
        [nameof(VendorRating)] = "proc.vendor-ratings.view",
        // Uploaded evidence of a material sample slip, locked the same way as a PDF copy (FR-023c).
        [nameof(MaterialSampleFile)] = "construction.material-samples.view",
        [nameof(MaterialSampleRound)] = "construction.material-samples.view",
    };

    /// <summary>Server files of a record's PDF copies, for the deletion preview.</summary>
    public static Task<List<string>> PathsAsync(AppDbContext db, string entityType, int recordId, CancellationToken ct) =>
        db.ProjectDocuments.AsNoTracking()
            .Where(item => item.SourceEntityType == entityType && item.SourceRecordId == recordId &&
                item.SourceSlot == Slot && item.SyncStatus != ProjectDocumentSyncStatus.Deleted)
            .OrderBy(item => item.Id).Select(item => item.LocalPath).ToListAsync(ct);
}

/// <summary>
/// Adds the PDF copy of a record to the project documents. The caller's own save commits it together with the
/// lock, then calls <see cref="LockedRecordPdfFile.Keep"/>; disposing without that removes the stored file.
/// </summary>
public interface ILockedRecordPdfService
{
    Task<LockedRecordPdfFile> StageAsync(SiteDiary diary, int userId, CancellationToken ct);
    Task<LockedRecordPdfFile> StageAsync(AcceptanceRecord record, int userId, CancellationToken ct);
    Task<LockedRecordPdfFile> StageAsync(HandoverRecord record, int userId, CancellationToken ct);
    Task<LockedRecordPdfFile> StageAsync(QaQcDossier dossier, int userId, CancellationToken ct);
    Task<LockedRecordPdfFile> StageAsync(HseViolation violation, int userId, CancellationToken ct);
    Task<LockedRecordPdfFile> StageAsync(ConstructionQsBatch batch, int userId, CancellationToken ct);

    Task<LockedRecordPdfFile> StageAsync(WarehouseReceipt receipt, int userId, CancellationToken ct);
    Task<LockedRecordPdfFile> StageAsync(WarehouseIssue issue, int userId, CancellationToken ct);
    Task<LockedRecordPdfFile> StageAsync(VendorRating rating, int userId, CancellationToken ct);

    /// <summary>One PDF per project the machine leaves or reaches, none for the company warehouse.</summary>
    /// <param name="signedInUserId">Differs from <paramref name="userId"/> when a delegate confirms.</param>
    Task<LockedRecordPdfFile> StageAsync(EquipmentTransfer transfer, int userId, int signedInUserId, CancellationToken ct);

    /// <summary>
    /// For the permanent deletion of the record: stages its PDF copies for removal and returns the action that
    /// deletes their server files after the commit.
    /// </summary>
    Task<Action> StageDeleteAsync(string entityType, int recordId, int userId, CancellationToken ct);
}

public sealed class LockedRecordPdfFile(Action discard) : IDisposable
{
    private bool _keep;

    public void Keep() => _keep = true;

    public void Dispose()
    {
        if (!_keep) discard();
    }
}

public sealed class LockedRecordPdfException(Exception inner) : Exception(
    "Chưa tạo được bản PDF nên hồ sơ chưa được khóa. Vui lòng thử lại; nếu vẫn lỗi, báo quản trị viên.", inner)
{
    public const string Code = "LOCKED_PDF_FAILED";
}
