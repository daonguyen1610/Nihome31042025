using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.Audit;
using NihomeBackend.Services.GoogleDrive;
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Services;

public class ContractAppendixService(
    AppDbContext db,
    ILogger<ContractAppendixService> logger,
    IProjectDocumentStagingService projectDocuments,
    ContractAppendixEmails approvalEmails,
    IWebHostEnvironment? env = null,
    IAuditLogger? audit = null,
    IGoogleDriveSettingsStore? driveSettings = null,
    IHardDeleteFileService? deletionFiles = null,
    IHardDeleteOperationService? deletionOperations = null)
    : IContractAppendixService
{
    private readonly string _contentRoot = env?.ContentRootPath ?? Directory.GetCurrentDirectory();
    public async Task<List<ContractAppendixResponse>?> ListAsync(
        int contractId, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var contract = await FetchContractAsync(contractId, callerUserId, canSeeAll, ct);
        if (contract == null) return null;

        var rows = await db.ContractAppendices
            .AsNoTracking()
            .Where(v => v.ContractId == contractId)
            .OrderBy(v => v.VoNumber)
            .Select(v => new
            {
                Vo = v,
                SubmittedByName = v.SubmittedBy != null ? v.SubmittedBy.FullName : null,
                DecidedByName = v.DecidedBy != null ? v.DecidedBy.FullName : null,
                ArchivedByName = v.ArchivedBy != null ? v.ArchivedBy.FullName : null,
            })
            .ToListAsync(ct);

        return rows.Select(r => Map(r.Vo, r.SubmittedByName, r.DecidedByName, r.ArchivedByName)).ToList();
    }

    public async Task<ContractAppendixResponse?> GetAsync(
        int contractId, int voId, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var contract = await FetchContractAsync(contractId, callerUserId, canSeeAll, ct);
        if (contract == null) return null;

        var row = await db.ContractAppendices
            .AsNoTracking()
            .Where(v => v.Id == voId && v.ContractId == contractId)
            .Select(v => new
            {
                Vo = v,
                SubmittedByName = v.SubmittedBy != null ? v.SubmittedBy.FullName : null,
                DecidedByName = v.DecidedBy != null ? v.DecidedBy.FullName : null,
                ArchivedByName = v.ArchivedBy != null ? v.ArchivedBy.FullName : null,
            })
            .FirstOrDefaultAsync(ct);

        return row == null ? null : Map(row.Vo, row.SubmittedByName, row.DecidedByName, row.ArchivedByName);
    }

    public async Task<ContractAppendixResponse?> CreateAsync(
        int contractId, UpsertContractAppendixRequest req, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var contract = await FetchContractAsync(contractId, callerUserId, canSeeAll, ct);
        if (contract == null) return null;

        ValidatePayload(req);

        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        await AcquireNumberAllocationLockAsync(contractId, ct);

        var nextNumber = 1 + (await db.ContractAppendices
            .Where(v => v.ContractId == contractId)
            .Select(v => (int?)v.VoNumber)
            .MaxAsync(ct) ?? 0);

        var entity = new ContractAppendix
        {
            ContractId = contractId,
            VoNumber = nextNumber,
            Title = req.Title.Trim(),
            Reason = req.Reason.Trim(),
            ValueDelta = req.ValueDelta,
            Status = ContractAppendixStatus.Draft,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };
        var files = ResolveFiles(req);
        ApplyFiles(entity, files);
        // A posted path may already belong to another record; a failed create must not remove its file.
        var sharedPaths = await SharedFilePathsAsync(db.ContractAppendices, db.ContractAttachments,
            files.Select(file => file.FilePath).ToList(), ct);
        db.ContractAppendices.Add(entity);
        try
        {
            await db.SaveChangesAsync(ct);
            if (contract.OperationalProjectId.HasValue && files.Count > 0)
            {
                foreach (var file in files)
                {
                    await projectDocuments.StageExistingManagedFileAsync(
                        contract.OperationalProjectId.Value, ProjectDocumentCategory.FinanceContracts,
                        ProjectDocumentSourceModule.Crm, nameof(ContractAppendix), "file", entity.Id,
                        file.FilePath, file.OriginalFileName ?? Path.GetFileName(file.FilePath),
                        contract.CustomerId, contract.Id, callerUserId, ct);
                }
                await db.SaveChangesAsync(ct);
            }
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch
        {
            if (transaction is not null) await transaction.RollbackAsync(CancellationToken.None);
            else if (entity.Id > 0)
            {
                db.ContractAppendices.Remove(entity);
                await db.SaveChangesAsync(CancellationToken.None);
            }
            DeleteManagedFiles(files.Where(file => !sharedPaths.Contains(file.FilePath)));
            throw;
        }
        logger.LogInformation("Created VO {VoNumber} on contract {ContractId}", entity.VoNumber, contractId);

        return await GetAsync(contractId, entity.Id, callerUserId, canSeeAll: true, ct);
    }

    public async Task<ContractAppendixResponse?> UpdateAsync(
        int contractId, int voId, UpsertContractAppendixRequest req, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var contract = await FetchContractAsync(contractId, callerUserId, canSeeAll, ct);
        if (contract == null) return null;

        var vo = await db.ContractAppendices
            .FirstOrDefaultAsync(v => v.Id == voId && v.ContractId == contractId, ct);
        if (vo == null) return null;
        RequireActive(vo);

        // Only Draft and Rejected VOs are editable — once Submitted the row
        // is frozen until a reviewer acts on it.
        if (vo.Status != ContractAppendixStatus.Draft && vo.Status != ContractAppendixStatus.Rejected)
        {
            throw new ContractValidationException(
                "Chỉ có thể chỉnh sửa VO ở trạng thái Nháp hoặc Bị từ chối.");
        }

        ValidatePayload(req);

        var previousFiles = StoredFiles(vo);
        var files = ResolveFiles(req);
        vo.Title = req.Title.Trim();
        vo.Reason = req.Reason.Trim();
        vo.ValueDelta = req.ValueDelta;
        ApplyFiles(vo, files);
        vo.UpdatedAt = DateTime.UtcNow;
        vo.UpdatedByUserId = callerUserId;

        // Editing a rejected row wipes the previous decision so the next
        // Submit starts from a clean slate.
        if (vo.Status == ContractAppendixStatus.Rejected)
        {
            vo.Status = ContractAppendixStatus.Draft;
            vo.DecidedAt = null;
            vo.DecidedByUserId = null;
            vo.DecisionNote = null;
            vo.SubmittedAt = null;
            vo.SubmittedByUserId = null;
        }

        var previousPaths = previousFiles.Select(file => file.FilePath).ToHashSet(StringComparer.Ordinal);
        var currentPaths = files.Select(file => file.FilePath).ToHashSet(StringComparer.Ordinal);
        var removedFiles = previousFiles.Where(file => !currentPaths.Contains(file.FilePath)).ToList();
        var addedFiles = files.Where(file => !previousPaths.Contains(file.FilePath)).ToList();
        var sharedPaths = await SharedFilePathsAsync(
            db.ContractAppendices.Where(item => item.Id != vo.Id), db.ContractAttachments,
            removedFiles.Concat(addedFiles).Select(file => file.FilePath).ToList(), ct);
        try
        {
            if (contract.OperationalProjectId.HasValue)
            {
                foreach (var file in removedFiles)
                {
                    await projectDocuments.StageExistingManagedFileDeleteAsync(
                        contract.OperationalProjectId.Value, ProjectDocumentSourceModule.Crm,
                        nameof(ContractAppendix), "file", vo.Id, file.FilePath, callerUserId, ct);
                }
                foreach (var file in addedFiles)
                {
                    await projectDocuments.StageExistingManagedFileAsync(
                        contract.OperationalProjectId.Value, ProjectDocumentCategory.FinanceContracts,
                        ProjectDocumentSourceModule.Crm, nameof(ContractAppendix), "file", vo.Id,
                        file.FilePath, file.OriginalFileName ?? Path.GetFileName(file.FilePath),
                        contract.CustomerId, contract.Id, callerUserId, ct);
                }
            }
            await CrmConcurrency.SaveChangesAsync(db, ct);
        }
        catch
        {
            DeleteManagedFiles(addedFiles.Where(file => !sharedPaths.Contains(file.FilePath)));
            throw;
        }
        DeleteManagedFiles(removedFiles.Where(file => !sharedPaths.Contains(file.FilePath)));
        return await GetAsync(contractId, voId, callerUserId, canSeeAll: true, ct);
    }

    public async Task<ContractAppendixResponse?> SubmitAsync(
        int contractId, int voId, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var vo = await LoadForTransitionAsync(contractId, voId, callerUserId, canSeeAll, ct);
        if (vo == null) return null;
        RequireActive(vo);

        if (vo.Status != ContractAppendixStatus.Draft)
        {
            throw new ContractValidationException("Chỉ VO ở trạng thái Nháp mới có thể gửi duyệt.");
        }

        await approvalEmails.EnsureReachableAsync(callerUserId, ct);
        vo.Status = ContractAppendixStatus.Submitted;
        vo.SubmittedAt = DateTime.UtcNow;
        vo.SubmittedByUserId = callerUserId;
        vo.UpdatedAt = DateTime.UtcNow;
        vo.UpdatedByUserId = callerUserId;
        await approvalEmails.EnqueueRequestsAsync(vo, callerUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        logger.LogInformation("Submitted VO {Vo} on contract {Contract}", voId, contractId);

        return await GetAsync(contractId, voId, callerUserId, canSeeAll: true, ct);
    }

    private static void EnsureNotSubmitter(ContractAppendix vo, int callerUserId)
    {
        if (!ApprovalDecisionRules.ContractAppendixMayBeDecidedBy(vo.SubmittedByUserId, callerUserId))
            throw new ContractValidationException("Người gửi phụ lục không được tự phê duyệt hoặc từ chối phụ lục này.",
                "CONTRACT_APPENDIX_SUBMITTER_CANNOT_DECIDE");
    }

    public async Task<ContractAppendixResponse?> ApproveAsync(
        int contractId, int voId, string? note, int callerUserId, bool canSeeAll, CancellationToken ct = default,
        int? actedByUserId = null)
    {
        await using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var vo = await LoadForTransitionAsync(contractId, voId, callerUserId, canSeeAll, ct);
        if (vo == null) return null;
        RequireActive(vo);

        if (vo.Status != ContractAppendixStatus.Submitted)
        {
            throw new ContractValidationException("Chỉ VO đã gửi duyệt mới có thể được phê duyệt.");
        }
        EnsureNotSubmitter(vo, callerUserId);

        vo.Status = ContractAppendixStatus.Approved;
        vo.DecidedAt = DateTime.UtcNow;
        vo.DecidedByUserId = callerUserId;
        vo.DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        vo.UpdatedAt = DateTime.UtcNow;
        vo.UpdatedByUserId = callerUserId;
        await approvalEmails.EnqueueResultAsync(ContractAppendixEmails.Approved, vo, callerUserId, actedByUserId, null, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await RefreshCollectionAsync(contractId, callerUserId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        logger.LogInformation("Approved VO {Vo} on contract {Contract}", voId, contractId);

        return await GetAsync(contractId, voId, callerUserId, canSeeAll: true, ct);
    }

    public async Task<ContractAppendixResponse?> RejectAsync(
        int contractId, int voId, string? note, int callerUserId, bool canSeeAll, CancellationToken ct = default,
        int? actedByUserId = null)
    {
        var vo = await LoadForTransitionAsync(contractId, voId, callerUserId, canSeeAll, ct);
        if (vo == null) return null;
        RequireActive(vo);

        if (vo.Status != ContractAppendixStatus.Submitted)
        {
            throw new ContractValidationException("Chỉ VO đã gửi duyệt mới có thể bị từ chối.");
        }
        EnsureNotSubmitter(vo, callerUserId);

        if (string.IsNullOrWhiteSpace(note))
        {
            throw new ContractValidationException("Vui lòng nhập lý do từ chối.");
        }

        vo.Status = ContractAppendixStatus.Rejected;
        vo.DecidedAt = DateTime.UtcNow;
        vo.DecidedByUserId = callerUserId;
        vo.DecisionNote = note.Trim();
        vo.UpdatedAt = DateTime.UtcNow;
        vo.UpdatedByUserId = callerUserId;
        await approvalEmails.EnqueueResultAsync(ContractAppendixEmails.Rejected, vo, callerUserId, actedByUserId, note.Trim(), ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        logger.LogInformation("Rejected VO {Vo} on contract {Contract}", voId, contractId);

        return await GetAsync(contractId, voId, callerUserId, canSeeAll: true, ct);
    }

    public async Task<bool> ArchiveAsync(
        int contractId, int voId, string? reason, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        var vo = await LoadForTransitionAsync(contractId, voId, callerUserId, canSeeAll, ct);
        if (vo is null) return false;
        RequireActive(vo);
        RequireApprover(vo.Status, canSeeAll);

        var text = reason?.Trim();
        if (text is null || text.Length is < 3 or > 500)
            throw new ContractAppendixOperationException(400, "CONTRACT_APPENDIX_ARCHIVE_REASON_INVALID",
                "Nhập lý do lưu trữ từ 3 đến 500 ký tự.");

        var references = await DeletionImpactPlanner.ContractAppendixReferencesAsync(db, vo.Id, ct);
        if (references.Count > 0)
        {
            var records = string.Join(", ", references.SelectMany(item => item.Labels));
            throw new ContractAppendixOperationException(409, "CONTRACT_APPENDIX_IN_USE",
                $"Phụ lục đang được tham chiếu bởi {records}.", new { records });
        }

        var now = DateTime.UtcNow;
        vo.ArchivedFromStatus = vo.Status;
        vo.Status = ContractAppendixStatus.Archived;
        vo.ArchivedAt = now;
        vo.ArchivedByUserId = callerUserId;
        vo.ArchiveReason = text;
        vo.RestoreUntil = now.AddDays(await SiteSettingsService.GetArchiveRetentionDaysAsync(db, ct));
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (vo.ArchivedFromStatus == ContractAppendixStatus.Approved)
            await RefreshCollectionAsync(contractId, callerUserId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        LogArchiveOperation("archive", vo, ArchiveSnapshot(vo));
        return true;
    }

    public async Task<ContractAppendixResponse?> RestoreAsync(
        int contractId, int voId, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        var vo = await LoadForTransitionAsync(contractId, voId, callerUserId, canSeeAll, ct);
        if (vo is null) return null;
        var previousStatus = RequireArchived(vo);
        RequireApprover(previousStatus, canSeeAll);
        if (vo.RestoreUntil is null || vo.RestoreUntil <= DateTime.UtcNow)
            throw new ContractAppendixOperationException(409, "CONTRACT_APPENDIX_RESTORE_EXPIRED",
                "Phụ lục đã hết hạn khôi phục.");

        var snapshot = ArchiveSnapshot(vo);
        vo.Status = previousStatus;
        vo.ArchivedFromStatus = null;
        vo.ArchivedAt = null;
        vo.ArchivedByUserId = null;
        vo.ArchiveReason = null;
        vo.RestoreUntil = null;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (previousStatus == ContractAppendixStatus.Approved)
            await RefreshCollectionAsync(contractId, callerUserId, ct);
        var restored = await GetAsync(contractId, voId, callerUserId, canSeeAll, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        LogArchiveOperation("restore", vo, snapshot);
        return restored;
    }

    public async Task<DeletionImpactResponse?> GetDeletionImpactAsync(
        int contractId, int voId, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var vo = await LoadForTransitionAsync(contractId, voId, callerUserId, canSeeAll, ct);
        return vo is null ? null : (await PlanDeletionAsync(vo, ct)).Impact;
    }

    public async Task<bool> PurgeAsync(
        int contractId, int voId, ConfirmDeletionRequest request, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        await using var transaction = await BeginSerializableAsync(ct);
        var vo = await LoadForTransitionAsync(contractId, voId, callerUserId, canSeeAll, ct);
        if (vo is null) return false;
        var (impact, retainedDriveDocuments, keptFiles) = await PlanDeletionAsync(vo, ct);
        if (!string.Equals(request.PlanToken?.Trim(), impact.PlanToken, StringComparison.Ordinal))
            throw new ContractAppendixOperationException(409, "CONTRACT_APPENDIX_DELETION_PLAN_CHANGED",
                "Ảnh hưởng của thao tác đã thay đổi. Xem lại trước khi xóa.");
        if (!string.Equals(request.Confirmation, impact.RequiredConfirmation, StringComparison.Ordinal))
            throw new ContractAppendixOperationException(400, "CONTRACT_APPENDIX_CONFIRMATION_MISMATCH",
                $"Nhập đúng mã xác nhận {impact.RequiredConfirmation}.", new { confirmation = impact.RequiredConfirmation });
        if (!impact.CanDelete)
            throw new ContractAppendixOperationException(409, "CONTRACT_APPENDIX_DELETION_BLOCKED",
                "Xử lý các mục đang chặn trong phần xem ảnh hưởng trước khi xóa.");

        var snapshot = ArchiveSnapshot(vo);
        var files = StoredFiles(vo);
        if (vo.Contract.OperationalProjectId is int projectId)
        {
            foreach (var file in files)
            {
                await projectDocuments.StageExistingManagedFileDeleteAsync(
                    projectId, ProjectDocumentSourceModule.Crm,
                    nameof(ContractAppendix), "file", vo.Id, file.FilePath, callerUserId, ct);
            }
        }
        foreach (var document in db.ProjectDocuments.Local.Where(item => retainedDriveDocuments.Contains(item.Id)))
        {
            // The background worker must honor a preview that kept the Drive copy.
            document.DriveFileId = null;
            document.DriveWebViewLink = null;
        }
        db.ApprovalEmails.RemoveRange(await DeletionImpactPlanner.ContractAppendixApprovalEmails(db, vo.Id).ToListAsync(ct));
        if (vo.Contract.Note?.StartsWith(SampleCrmDataSeeder.SampleContractMarker, StringComparison.Ordinal) == true)
        {
            var key = SampleCrmDataSeeder.AppendixSeedKey(contractId, vo.VoNumber);
            if (!await db.SeededRootDeletions.AnyAsync(item => item.ResourceType == nameof(ContractAppendix) && item.ResourceKey == key, ct))
                db.SeededRootDeletions.Add(new SeededRootDeletion
                {
                    ResourceType = nameof(ContractAppendix),
                    ResourceKey = key,
                    DeletedByUserId = callerUserId,
                });
        }
        var cleanupId = HardDeleteOperationService.StageFileCleanup(db, impact, callerUserId,
            files.Select(file => file.FilePath).Where(path => !keptFiles.Contains(path)));
        db.ContractAppendices.Remove(vo);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        LogArchiveOperation("purge", vo, snapshot);
        if (cleanupId is Guid operationId && deletionOperations is not null)
        {
            try
            {
                await deletionOperations.ProcessAsync(operationId, ct);
            }
            catch (HardDeleteOperationConflictException)
            {
                // The retry worker has already claimed the cleanup.
            }
        }
        return true;
    }

    private async Task<(DeletionImpactResponse Impact, HashSet<long> RetainedDriveDocuments, HashSet<string> KeptFiles)> PlanDeletionAsync(
        ContractAppendix vo, CancellationToken ct)
    {
        RequireArchived(vo);
        return await DeletionImpactPlanner.ForContractAppendixAsync(db, vo, deletionFiles, driveSettings, ct);
    }

    /// <summary>An approved appendix moves what can be collected: instalments and unsent demands follow.</summary>
    private async Task RefreshCollectionAsync(int contractId, int userId, CancellationToken ct)
    {
        var contract = await db.Contracts.SingleAsync(x => x.Id == contractId, ct);
        var schedule = await ContractReceiptService.ScheduleAsync(db, contractId, ct);
        // Supplier instalments are marked by hand and have no receipts to recompute from.
        if (contract.Direction == ContractDirection.Upstream && schedule.Any(x => x.Receipts.Count > 0))
            await ContractReceiptService.RecomputeAsync(db, contract, schedule, userId, ct);
        else
            await ContractService.DiscardUnsentDemandsAsync(db, contractId, ct);
        await db.SaveChangesAsync(ct);
    }

    private async Task<IDbContextTransaction?> BeginSerializableAsync(CancellationToken ct) =>
        db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;

    private static void RequireActive(ContractAppendix vo)
    {
        if (vo.Status == ContractAppendixStatus.Archived)
            throw new ContractAppendixOperationException(409, "CONTRACT_APPENDIX_ALREADY_ARCHIVED",
                "Phụ lục đã được lưu trữ. Khôi phục trước khi thao tác tiếp.");
    }

    private static ContractAppendixStatus RequireArchived(ContractAppendix vo) =>
        vo.Status == ContractAppendixStatus.Archived && vo.ArchivedFromStatus is { } previousStatus
            ? previousStatus
            : throw new ContractAppendixOperationException(400, "CONTRACT_APPENDIX_NOT_ARCHIVED",
                "Thao tác này chỉ áp dụng cho phụ lục đã lưu trữ.");

    private static void RequireApprover(ContractAppendixStatus status, bool canSeeAll)
    {
        if (!canSeeAll && status is ContractAppendixStatus.Submitted or ContractAppendixStatus.Approved)
            throw new ContractAppendixOperationException(403, "CONTRACT_APPENDIX_LOCKED_NEEDS_APPROVER",
                "Phụ lục đã gửi duyệt hoặc đã duyệt cần người có quyền duyệt thực hiện thao tác này.");
    }

    private static object ArchiveSnapshot(ContractAppendix vo) => new
    {
        vo.Id,
        vo.VoNumber,
        vo.ArchivedFromStatus,
        vo.ArchivedAt,
        vo.ArchiveReason,
        vo.RestoreUntil,
    };

    private void LogArchiveOperation(string action, ContractAppendix vo, object snapshot) => audit?.Log(new AuditEvent
    {
        Action = $"contract.vo.{action}",
        ResourceType = EntityTypes.Contract,
        ResourceId = vo.ContractId.ToString(),
        Message = $"Contract #{vo.ContractId} appendix #{vo.VoNumber}: {action}.",
        OldValue = action == "archive" ? null : snapshot,
        NewValue = action == "archive" ? snapshot : null,
    });

    // -------- helpers --------

    private static List<ContractAppendixFileInfo> ResolveFiles(UpsertContractAppendixRequest req)
    {
        var files = (req.Files ?? new List<ContractAppendixFileInfo>())
            .Where(file => !string.IsNullOrWhiteSpace(file.FilePath))
            .Select(file => new ContractAppendixFileInfo
            {
                FilePath = file.FilePath.Trim(),
                OriginalFileName = string.IsNullOrWhiteSpace(file.OriginalFileName)
                    ? null : file.OriginalFileName.Trim(),
                FileSize = file.FileSize,
                ContentType = string.IsNullOrWhiteSpace(file.ContentType)
                    ? null : file.ContentType.Trim(),
            })
            .ToList();

        // Older clients still post the single-file columns.
        if (files.Count == 0 && !string.IsNullOrWhiteSpace(req.FilePath))
        {
            files.Add(new ContractAppendixFileInfo
            {
                FilePath = req.FilePath.Trim(),
                OriginalFileName = string.IsNullOrWhiteSpace(req.OriginalFileName)
                    ? null : req.OriginalFileName.Trim(),
                FileSize = req.FileSize,
                ContentType = string.IsNullOrWhiteSpace(req.ContentType)
                    ? null : req.ContentType.Trim(),
            });
        }

        return files
            .GroupBy(file => file.FilePath, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();
    }

    internal static List<ContractAppendixFileInfo> StoredFiles(ContractAppendix vo)
    {
        if (!string.IsNullOrWhiteSpace(vo.FilesJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<ContractAppendixFileInfo>>(vo.FilesJson);
                if (parsed is { Count: > 0 })
                {
                    return parsed
                        .Where(file => !string.IsNullOrWhiteSpace(file.FilePath))
                        .ToList();
                }
            }
            catch (JsonException)
            {
                // Fall back to the legacy single-file columns below.
            }
        }

        return string.IsNullOrWhiteSpace(vo.FilePath)
            ? new List<ContractAppendixFileInfo>()
            : new List<ContractAppendixFileInfo>
            {
                new()
                {
                    FilePath = vo.FilePath,
                    OriginalFileName = vo.OriginalFileName,
                    FileSize = vo.FileSize,
                    ContentType = vo.ContentType,
                },
            };
    }

    internal static async Task<HashSet<string>> SharedFilePathsAsync(
        IQueryable<ContractAppendix> appendices, IQueryable<ContractAttachment> attachments,
        List<string> paths, CancellationToken ct)
    {
        if (paths.Count == 0) return [];
        var attachmentPaths = await attachments.Where(item => paths.Contains(item.FilePath))
            .Select(item => item.FilePath).ToListAsync(ct);
        var appendixFiles = await appendices.Where(item => item.FilesJson != null ||
                item.FilePath != null && paths.Contains(item.FilePath))
            .Select(item => new ContractAppendix { FilesJson = item.FilesJson, FilePath = item.FilePath })
            .ToListAsync(ct);
        return attachmentPaths.Concat(appendixFiles.SelectMany(StoredFiles).Select(item => item.FilePath))
            .Intersect(paths, StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static void ApplyFiles(ContractAppendix vo, List<ContractAppendixFileInfo> files)
    {
        vo.FilesJson = files.Count == 0 ? null : JsonSerializer.Serialize(files);
        var primary = files.FirstOrDefault();
        vo.FilePath = primary?.FilePath;
        vo.OriginalFileName = primary?.OriginalFileName;
        vo.FileSize = primary?.FileSize;
        vo.ContentType = primary?.ContentType;
    }

    private void DeleteManagedFiles(IEnumerable<ContractAppendixFileInfo> files)
    {
        foreach (var file in files) DeleteManagedFile(file.FilePath);
    }

    private void DeleteManagedFile(string? filePath)
    {
        const string expectedPrefix = "/files/contracts/";
        if (string.IsNullOrWhiteSpace(filePath)
            || !filePath.StartsWith(expectedPrefix, StringComparison.Ordinal)) return;
        var fileName = Path.GetFileName(filePath);
        if (!string.Equals(filePath, $"{expectedPrefix}{fileName}", StringComparison.Ordinal)) return;
        var fullPath = Path.Combine(_contentRoot, "wwwroot", "files", "contracts", fileName);
        try
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
        }
        catch (IOException exception)
        {
            logger.LogWarning(exception, "Managed appendix file {FileName} could not be deleted", fileName);
        }
        catch (UnauthorizedAccessException exception)
        {
            logger.LogWarning(exception, "Managed appendix file {FileName} could not be deleted", fileName);
        }
    }

    private static void ValidatePayload(UpsertContractAppendixRequest req)
    {
        if (req.ValueDelta == 0m)
        {
            throw new ContractValidationException("Giá trị điều chỉnh (ValueDelta) phải khác 0.");
        }
    }

    private async Task AcquireNumberAllocationLockAsync(int contractId, CancellationToken ct)
    {
        if (!db.Database.IsSqlServer()) return;

        var resource = $"contracts:appendix-number:{contractId}";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock
                @Resource = {resource},
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = 10000;
            IF @result < 0
                THROW 51000, 'Unable to allocate a contract appendix number.', 1;
            """, ct);
    }

    private async Task<Contract?> FetchContractAsync(int contractId, int callerUserId, bool canSeeAll, CancellationToken ct)
    {
        var c = await db.Contracts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == contractId, ct);
        if (c == null) return null;
        if (!canSeeAll && c.OwnerUserId != callerUserId) return null;
        return c;
    }

    private async Task<ContractAppendix?> LoadForTransitionAsync(int contractId, int voId, int callerUserId, bool canSeeAll, CancellationToken ct)
    {
        var contract = await FetchContractAsync(contractId, callerUserId, canSeeAll, ct);
        if (contract == null) return null;
        return await db.ContractAppendices
            .Include(v => v.Contract)
            .FirstOrDefaultAsync(v => v.Id == voId && v.ContractId == contractId, ct);
    }

    private static ContractAppendixResponse Map(
        ContractAppendix vo, string? submittedByName, string? decidedByName, string? archivedByName) => new()
        {
            Id = vo.Id,
            ContractId = vo.ContractId,
            VoNumber = vo.VoNumber,
            Title = vo.Title,
            Reason = vo.Reason,
            ValueDelta = vo.ValueDelta,
            FilePath = vo.FilePath,
            OriginalFileName = vo.OriginalFileName,
            FileSize = vo.FileSize,
            ContentType = vo.ContentType,
            Files = StoredFiles(vo),
            Status = vo.Status,
            ArchivedFromStatus = vo.ArchivedFromStatus,
            ArchivedAt = vo.ArchivedAt,
            ArchivedByName = archivedByName,
            ArchiveReason = vo.ArchiveReason,
            RestoreUntil = vo.RestoreUntil,
            SubmittedAt = vo.SubmittedAt,
            SubmittedByUserId = vo.SubmittedByUserId,
            SubmittedByName = submittedByName,
            DecidedAt = vo.DecidedAt,
            DecidedByUserId = vo.DecidedByUserId,
            DecidedByName = decidedByName,
            DecisionNote = vo.DecisionNote,
            CreatedAt = vo.CreatedAt,
            UpdatedAt = vo.UpdatedAt,
        };
}
