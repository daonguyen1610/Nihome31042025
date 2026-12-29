using System.Text.Json;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.GoogleDrive;

namespace NihomeBackend.Services.HardDelete;

public sealed class HardDeleteOperationService(
    AppDbContext db,
    IHardDeleteFileService files,
    IGoogleDriveAdapter drive,
    IHardDeleteResourceHandlerRegistry handlers,
    ILogger<HardDeleteOperationService> logger) : IHardDeleteOperationService
{
    private const int MaxAttempts = 8;
    private static readonly TimeSpan ProcessingLease = TimeSpan.FromMinutes(15);

    internal static Guid? StageFileCleanup(
        AppDbContext db, DeletionImpactResponse impact, int actorId, IEnumerable<string> paths)
    {
        var items = paths.Distinct(StringComparer.Ordinal).Select((path, index) => new HardDeleteItem
        {
            Kind = HardDeleteItemKind.LocalFile,
            Status = HardDeleteItemStatus.Pending,
            ActionIdentifier = path,
            Sequence = index + 1,
        }).ToList();
        if (items.Count == 0) return null;

        var id = Guid.NewGuid();
        var now = DateTime.UtcNow;
        items.Add(new HardDeleteItem
        {
            Kind = HardDeleteItemKind.DatabaseAggregate,
            Status = HardDeleteItemStatus.Completed,
            ActionIdentifier = impact.ResourceId.ToString(),
            CompletedAt = now,
        });
        db.HardDeleteOperations.Add(new HardDeleteOperation
        {
            Id = id,
            ResourceType = impact.ResourceType,
            ResourceId = impact.ResourceId.ToString(),
            ResourceLabel = impact.RequiredConfirmation,
            PlanToken = impact.PlanToken,
            Confirmation = impact.RequiredConfirmation,
            RequestedBy = actorId.ToString(),
            Status = HardDeleteOperationStatus.Ready,
            HasIrreversibleStep = true,
            CreatedAt = now,
            UpdatedAt = now,
            Items = items,
        });
        return id;
    }

    public async Task<HardDeleteOperationResult> CreateAsync(
        CreateHardDeleteOperationRequest request, CancellationToken ct = default)
    {
        Validate(request);
        var now = DateTime.UtcNow;
        var operation = new HardDeleteOperation
        {
            Id = Guid.NewGuid(),
            ResourceType = request.ResourceType.Trim(),
            ResourceId = request.ResourceId.Trim(),
            ResourceLabel = request.ResourceLabel.Trim(),
            PlanToken = request.PlanToken.Trim(),
            Confirmation = request.Confirmation.Trim(),
            RequestedBy = request.RequestedBy.Trim(),
            Status = HardDeleteOperationStatus.Preparing,
            CreatedAt = now,
            UpdatedAt = now,
            Items = request.Items.Select(item => new HardDeleteItem
            {
                Kind = item.Kind,
                Status = HardDeleteItemStatus.Pending,
                ActionIdentifier = item.ActionIdentifier.Trim(),
                Sequence = item.Sequence,
                ExpectedParentId = item.ExpectedParentId,
                ExpectedAppPropertiesJson = item.ExpectedAppProperties is null
                    ? null
                    : JsonSerializer.Serialize(item.ExpectedAppProperties),
            }).ToList(),
        };
        HardDeleteStateMachine.Transition(operation, HardDeleteOperationStatus.Ready, now);
        await SupersedeDeadAttemptsAsync(operation.ResourceType, operation.ResourceId, ct);
        db.HardDeleteOperations.Add(operation);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception)
        {
            logger.LogInformation(exception, "A hard-delete operation already exists for {ResourceType}/{ResourceId}",
                operation.ResourceType, operation.ResourceId);
            throw new HardDeleteOperationConflictException(
                "Đã có một tác vụ xóa đang hoạt động cho tài nguyên này.");
        }
        return ToResult(operation);
    }

    public async Task<HardDeleteOperationResult> ProcessAsync(
        Guid operationId, CancellationToken ct = default, string? requestedBy = null)
    {
        var operation = await db.HardDeleteOperations.Include(item => item.Items)
            .SingleOrDefaultAsync(item => item.Id == operationId &&
                (requestedBy == null || item.RequestedBy == requestedBy), ct)
            ?? throw new HardDeleteOperationException("operation_not_found", "Không tìm thấy tác vụ xóa.");
        if (operation.Status is HardDeleteOperationStatus.Completed or HardDeleteOperationStatus.Cancelled)
            return ToResult(operation);
        var now = DateTime.UtcNow;
        if (operation.Status == HardDeleteOperationStatus.Processing &&
            operation.LastAttemptAt > now.Subtract(ProcessingLease))
            throw new HardDeleteOperationConflictException("Tác vụ xóa đang được xử lý.");

        var databaseFinalized = operation.Items.Any(item =>
            item.Kind == HardDeleteItemKind.DatabaseAggregate &&
            item.Status == HardDeleteItemStatus.Completed);
        var handler = handlers.Find(operation.ResourceType);
        if (!databaseFinalized && handler is null)
        {
            return await MarkManualAsync(operation, "resource_handler_missing",
                "Chưa đăng ký bộ xử lý xóa cơ sở dữ liệu cho loại tài nguyên này.", ct);
        }

        if (operation.Status != HardDeleteOperationStatus.Processing)
            HardDeleteStateMachine.Transition(operation, HardDeleteOperationStatus.Processing, now);
        else
            operation.UpdatedAt = now;
        operation.AttemptCount++;
        operation.LastAttemptAt = now;
        operation.NextAttemptAt = null;
        operation.LastErrorCode = null;
        operation.LastErrorMessage = null;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new HardDeleteOperationConflictException("Tác vụ xóa đã được một tiến trình khác nhận xử lý.");
        }

        try
        {
            // A purge removes archived records and what hangs from them.
            using var archived = db.AllowArchivedChanges();
            if (!databaseFinalized)
            {
                await handler!.AuthorizeAsync(new HardDeleteResourceContext(
                    operation.Id, operation.ResourceType, operation.ResourceId,
                    operation.PlanToken, operation.RequestedBy, string.Empty,
                    operation.HasIrreversibleStep), ct);
            }
            await QuarantineLocalFilesAsync(operation, ct);
            await PermanentlyDeleteDriveItemsAsync(operation, ct);
            if (!databaseFinalized) await FinalizeDatabaseAsync(operation, handler!, ct);
            await PurgeLocalFilesAsync(operation, ct);
            try
            {
                AddCompletionAuditIfMissing(operation);
                HardDeleteStateMachine.Transition(operation, HardDeleteOperationStatus.Completed, DateTime.UtcNow);
                await db.SaveChangesAsync(ct);
            }
            catch
            {
                ResetFailedCompletionSave(operation);
                throw;
            }
            return ToResult(operation);
        }
        catch (DrivePermanentDeleteRejectedException exception)
        {
            if (!operation.HasIrreversibleStep) await RestoreLocalFilesAsync(operation, ct);
            return await MarkManualAsync(operation, exception.Code, exception.Message, ct);
        }
        catch (HardDeleteAuthorizationException exception)
        {
            if (!operation.HasIrreversibleStep) await RestoreLocalFilesAsync(operation, ct);
            return await MarkManualAsync(operation, exception.Code, exception.Message, ct);
        }
        // The plan token is fixed and a referencing row stays, so retrying either of these can
        // never pass. With nothing deleted yet, end the operation so the user can delete again.
        catch (DeletionPlanChangedException exception)
        {
            if (!HasDeletedAnything(operation))
                return await CancelAsync(operation, "deletion_plan_changed", exception.Message, ct);
            operation.HasIrreversibleStep = true;
            return await MarkManualAsync(operation, "deletion_plan_changed", exception.Message, ct);
        }
        catch (Exception exception) when (IsReferenceViolation(exception) && !HasDeletedAnything(operation))
        {
            var blockedBy = BlockedByCode(exception);
            logger.LogWarning(exception,
                "Hard-delete operation {OperationId} cancelled: {ErrorCode}, data still references the root",
                operation.Id, blockedBy);
            return await CancelAsync(operation, blockedBy,
                "Còn dữ liệu khác đang tham chiếu. Chưa có gì bị xoá.", ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (!operation.HasIrreversibleStep) await RestoreLocalFilesAsync(operation, ct);
            // The raw message can name tables and constraints and reaches the client, so only a fixed text is stored.
            var error = "Thao tác xoá chưa hoàn tất. Hệ thống sẽ tự thử lại; mã thao tác dùng để tra nhật ký.";
            operation.LastErrorCode = "hard_delete_processing_failed";
            operation.LastErrorMessage = error;
            operation.NextAttemptAt = operation.AttemptCount >= MaxAttempts
                ? null
                : DateTime.UtcNow.Add(RetryDelay(operation.AttemptCount));
            HardDeleteStateMachine.Transition(operation,
                operation.AttemptCount >= MaxAttempts
                    ? HardDeleteOperationStatus.ManualActionRequired
                    : HardDeleteOperationStatus.Failed,
                DateTime.UtcNow);
            await db.SaveChangesAsync(ct);
            logger.LogWarning(exception, "Hard-delete operation {OperationId} failed on attempt {AttemptCount}",
                operation.Id, operation.AttemptCount);
            return ToResult(operation);
        }
    }

    public async Task<HardDeleteOperationResult?> GetAsync(
        Guid operationId, CancellationToken ct = default, string? requestedBy = null)
    {
        var operation = await db.HardDeleteOperations.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == operationId &&
                (requestedBy == null || item.RequestedBy == requestedBy), ct);
        return operation is null ? null : ToResult(operation);
    }

    // HasIrreversibleStep is set before the database finalizer runs, and the finalizer rolls
    // back when it throws, so the completed items are what tell whether anything is gone.
    private static bool HasDeletedAnything(HardDeleteOperation operation) => operation.Items.Any(item =>
        item.Kind is HardDeleteItemKind.DriveFile or HardDeleteItemKind.DriveFolder
            or HardDeleteItemKind.DatabaseAggregate &&
        item.Status == HardDeleteItemStatus.Completed);

    private async Task<HardDeleteOperationResult> CancelAsync(
        HardDeleteOperation operation, string code, string message, CancellationToken ct)
    {
        operation.HasIrreversibleStep = false;
        await RestoreLocalFilesAsync(operation, ct);
        operation.LastErrorCode = code;
        operation.LastErrorMessage = Sanitize(message);
        operation.NextAttemptAt = null;
        HardDeleteStateMachine.Transition(operation, HardDeleteOperationStatus.Cancelled, DateTime.UtcNow);
        await db.SaveChangesAsync(ct);
        return ToResult(operation);
    }

    /// <summary>
    /// "hard_delete_blocked_by.{group}" names the kind of record that still points at the root, read from the table in
    /// the database error. Only the group reaches the client; the table stays in the log.
    /// </summary>
    private string BlockedByCode(Exception exception)
    {
        var cause = exception is DbUpdateException ? exception.InnerException : exception;
        // 547 also covers INSERT, UPDATE and CHECK conflicts, whose table is the parent, not a record that blocks.
        var table = cause?.Message.Contains("DELETE statement", StringComparison.Ordinal) == true
            ? ReferencingTable(cause.Message)
            : null;
        var entity = table is null
            ? null
            : db.Model.GetEntityTypes().FirstOrDefault(item => item.GetTableName() == table)?.ClrType.Name;
        return entity is null
            ? "hard_delete_blocked_by_dependency"
            : $"hard_delete_blocked_by.{DeletionImpactPlanner.UserRecordGroup(entity)}";
    }

    internal static string? ReferencingTable(string? message)
    {
        var match = System.Text.RegularExpressions.Regex.Match(message ?? string.Empty, "table \"[^\"]*?\\.?([^\".]+)\"");
        return match.Success ? match.Groups[1].Value : null;
    }

    // Set-based deletes throw the database error itself; SaveChanges wraps it.
    // 547 is SQL Server's constraint conflict; the message covers SQLite in tests.
    private static bool IsReferenceViolation(Exception exception)
    {
        var cause = exception is DbUpdateException ? exception.InnerException : exception;
        return cause is SqlException { Number: 547 } ||
            cause is DbException && cause.Message.Contains("FOREIGN KEY constraint", StringComparison.OrdinalIgnoreCase);
    }

    // The dialog forgets a failed operation once closed, so a confirmed new delete replaces
    // every attempt that stopped without deleting anything; otherwise the record stays locked.
    private async Task SupersedeDeadAttemptsAsync(string resourceType, string resourceId, CancellationToken ct)
    {
        var stopped = await db.HardDeleteOperations.Include(item => item.Items)
            .Where(item => item.ResourceType == resourceType && item.ResourceId == resourceId &&
                (item.Status == HardDeleteOperationStatus.Failed ||
                 item.Status == HardDeleteOperationStatus.ManualActionRequired))
            .ToListAsync(ct);
        foreach (var attempt in stopped.Where(item => !HasDeletedAnything(item)))
            await CancelAsync(attempt, "superseded", "Đã được thay bằng một yêu cầu xoá mới.", ct);
    }

    private async Task QuarantineLocalFilesAsync(HardDeleteOperation operation, CancellationToken ct)
    {
        foreach (var item in operation.Items.Where(item =>
            item.Kind == HardDeleteItemKind.LocalFile && item.Status == HardDeleteItemStatus.Pending)
            .OrderBy(item => item.Sequence))
        {
            Touch(item);
            var result = await files.QuarantineAsync(operation.Id, item.ActionIdentifier, ct);
            item.QuarantinePath = result.QuarantinePath;
            item.Status = result.WasMissing ? HardDeleteItemStatus.Completed : HardDeleteItemStatus.Quarantined;
            item.CompletedAt = result.WasMissing ? DateTime.UtcNow : null;
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task PermanentlyDeleteDriveItemsAsync(HardDeleteOperation operation, CancellationToken ct)
    {
        var lockedReplicas = await LockedPdfReplicasAsync(operation, ct);
        foreach (var item in operation.Items.Where(item =>
            item.Kind is HardDeleteItemKind.DriveFile or HardDeleteItemKind.DriveFolder &&
            item.Status != HardDeleteItemStatus.Completed).OrderBy(item => item.Sequence))
        {
            Touch(item);
            var properties = string.IsNullOrWhiteSpace(item.ExpectedAppPropertiesJson)
                ? new Dictionary<string, string>()
                : JsonSerializer.Deserialize<Dictionary<string, string>>(item.ExpectedAppPropertiesJson) ?? [];
            var found = await drive.PermanentDeleteOwnedAsync(new DrivePermanentDeleteRequest(
                item.ActionIdentifier, properties, item.ExpectedParentId,
                RequireTrashed: operation.ResourceType == EntityTypes.OperationalProject &&
                    item.Kind == HardDeleteItemKind.DriveFile &&
                    !lockedReplicas.Contains(properties.GetValueOrDefault("niconReplicaKey") ?? string.Empty)), ct);
            operation.HasIrreversibleStep = true;
            item.LastErrorCode = found ? null : HardDeleteItem.DriveNotFoundCode;
            item.Status = HardDeleteItemStatus.Completed;
            item.CompletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
    }

    // Locked-record PDFs are the only live files a Project delete may remove: nothing else can delete them.
    private async Task<IReadOnlySet<string>> LockedPdfReplicasAsync(HardDeleteOperation operation, CancellationToken ct)
    {
        if (operation.ResourceType != EntityTypes.OperationalProject) return new HashSet<string>();
        var projectId = int.Parse(operation.ResourceId, System.Globalization.CultureInfo.InvariantCulture);
        var ids = await db.ProjectDocuments.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId && item.SourceSlot == LockedRecordPdfs.Slot)
            .Select(item => item.Id).ToListAsync(ct);
        return ids.Select(GoogleDrive.ProjectDriveSyncProcessor.ReplicaKey).ToHashSet();
    }

    private async Task FinalizeDatabaseAsync(
        HardDeleteOperation operation, IHardDeleteResourceHandler handler, CancellationToken ct)
    {
        var databaseItems = operation.Items.Where(item =>
            item.Kind == HardDeleteItemKind.DatabaseAggregate).ToList();
        if (databaseItems.Count != 1)
            throw new HardDeleteOperationException("invalid_database_item_count",
                "Tác vụ xóa phải có đúng một bước kết thúc dữ liệu.");

        var item = databaseItems[0];
        if (item.Status == HardDeleteItemStatus.Completed) return;
        await using var tx = handler.FinalizesInOperationTransaction
            ? await RecordArchiving.BeginSerializableAsync(db, ct)
            : null;
        try
        {
            // Kept on the operation: the row is gone by the time a retried run writes the audit.
            operation.AuditSnapshotJson ??= await RecordArchiving.PurgeSnapshotAsync(
                db, operation.ResourceType, operation.ResourceId, operation.RequestedBy, ct);
            if (!handler.FinalizesInOperationTransaction)
            {
                operation.HasIrreversibleStep = true;
                await db.SaveChangesAsync(ct);
            }
            Touch(item);
            await handler.FinalizeAsync(new HardDeleteResourceContext(
                operation.Id, operation.ResourceType, operation.ResourceId,
                operation.PlanToken, operation.RequestedBy, item.ActionIdentifier,
                operation.HasIrreversibleStep), ct);
            operation.HasIrreversibleStep = true;
            item.Status = HardDeleteItemStatus.Completed;
            item.CompletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
        }
        catch when (tx is not null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            DesignProjectHardDeleteHandler.DetachRolledBackDomainEntries(db);
            await db.Entry(operation).ReloadAsync(CancellationToken.None);
            await db.Entry(item).ReloadAsync(CancellationToken.None);
            throw;
        }
    }

    private async Task PurgeLocalFilesAsync(HardDeleteOperation operation, CancellationToken ct)
    {
        foreach (var item in operation.Items.Where(item =>
            item.Kind == HardDeleteItemKind.LocalFile && item.Status == HardDeleteItemStatus.Quarantined))
        {
            await files.PurgeAsync(item.QuarantinePath, ct);
            item.Status = HardDeleteItemStatus.Completed;
            item.CompletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task RestoreLocalFilesAsync(HardDeleteOperation operation, CancellationToken ct)
    {
        foreach (var item in operation.Items.Where(item =>
            item.Kind == HardDeleteItemKind.LocalFile
            && (item.Status == HardDeleteItemStatus.Quarantined || item.Status == HardDeleteItemStatus.Pending)))
        {
            var path = item.QuarantinePath ?? files.FindQuarantine(operation.Id, item.ActionIdentifier);
            if (path is null) continue;
            try
            {
                await files.RestoreAsync(item.ActionIdentifier, path, ct);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Hard-delete operation {OperationId} could not restore a quarantined file",
                    operation.Id);
                throw;
            }
            item.QuarantinePath = null;
            item.Status = HardDeleteItemStatus.Pending;
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task<HardDeleteOperationResult> MarkManualAsync(
        HardDeleteOperation operation, string code, string message, CancellationToken ct)
    {
        operation.LastErrorCode = code;
        operation.LastErrorMessage = Sanitize(message);
        operation.NextAttemptAt = null;
        if (operation.Status != HardDeleteOperationStatus.ManualActionRequired)
            HardDeleteStateMachine.Transition(operation, HardDeleteOperationStatus.ManualActionRequired, DateTime.UtcNow);
        await db.SaveChangesAsync(ct);
        return ToResult(operation);
    }

    private void AddCompletionAuditIfMissing(HardDeleteOperation operation)
    {
        var auditId = operation.Id.ToString("N");
        if (db.AuditLogs.Local.Any(item => item.AuditId == auditId) ||
            db.AuditLogs.Any(item => item.AuditId == auditId)) return;
        _ = int.TryParse(operation.RequestedBy, out var requestedBy);
        db.AuditLogs.Add(new AuditLog
        {
            AuditId = auditId,
            CreatedAt = DateTime.UtcNow,
            ActorUserId = requestedBy == 0 ? null : requestedBy,
            ActorType = requestedBy == 0 ? "service" : "user",
            Action = CompletionAuditAction(operation.ResourceType),
            ResourceType = operation.ResourceType,
            ResourceId = operation.ResourceId,
            Message = $"{operation.ResourceType} {operation.ResourceLabel} durable deletion completed.",
            Channel = "job",
            Status = "success",
            CorrelationId = operation.Id.ToString(),
            OldValueJson = operation.AuditSnapshotJson,
        });
    }

    private void ResetFailedCompletionSave(HardDeleteOperation operation)
    {
        foreach (var entry in db.ChangeTracker.Entries<AuditLog>()
                     .Where(entry => entry.State == EntityState.Added &&
                         entry.Entity.AuditId == operation.Id.ToString("N"))
                     .ToList())
            entry.State = EntityState.Detached;
        operation.Status = HardDeleteOperationStatus.Processing;
        operation.CompletedAt = null;
    }

    private static string CompletionAuditAction(string resourceType) => resourceType switch
    {
        EntityTypes.CapabilityDocument => "capability-doc.delete",
        EntityTypes.DesignProject => "design-project.delete",
        EntityTypes.OperationalProject => "operational-project.delete",
        _ => $"{resourceType.ToLowerInvariant()}.delete",
    };

    private static void Validate(CreateHardDeleteOperationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ResourceType) || string.IsNullOrWhiteSpace(request.ResourceId) ||
            string.IsNullOrWhiteSpace(request.ResourceLabel) || string.IsNullOrWhiteSpace(request.PlanToken) ||
            string.IsNullOrWhiteSpace(request.Confirmation) || string.IsNullOrWhiteSpace(request.RequestedBy) ||
            request.Items.Count == 0 || request.Items.Any(item => string.IsNullOrWhiteSpace(item.ActionIdentifier)) ||
            request.Items.Select(item => item.Sequence).Distinct().Count() != request.Items.Count ||
            request.Items.Count(item => item.Kind == HardDeleteItemKind.DatabaseAggregate) != 1)
        {
            throw new HardDeleteOperationException("invalid_operation_plan", "Kế hoạch tác vụ xóa không hợp lệ.");
        }
    }

    private static void Touch(HardDeleteItem item)
    {
        item.AttemptCount++;
        item.LastAttemptAt = DateTime.UtcNow;
        item.LastErrorCode = null;
        item.LastErrorMessage = null;
    }

    private static TimeSpan RetryDelay(int attempt) =>
        TimeSpan.FromMinutes(Math.Min(60, Math.Pow(2, Math.Clamp(attempt - 1, 0, 6))));

    private static string Sanitize(string message)
    {
        var sanitized = string.Join(' ', message.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return sanitized.Length <= 1000 ? sanitized : sanitized[..1000];
    }

    private static HardDeleteOperationResult ToResult(HardDeleteOperation operation) => new(
        operation.Id,
        operation.Status,
        operation.Status == HardDeleteOperationStatus.Completed,
        operation.Status == HardDeleteOperationStatus.ManualActionRequired,
        operation.LastErrorCode,
        operation.LastErrorMessage);
}
