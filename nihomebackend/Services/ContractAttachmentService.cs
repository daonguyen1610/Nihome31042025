using System.Data;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>Metadata store for contract attachments. Physical files are
/// written by the controller (multipart upload → wwwroot/files/contracts)
/// then registered here with the metadata.</summary>
public class ContractAttachmentService(
    AppDbContext db,
    IWebHostEnvironment env,
    ILogger<ContractAttachmentService> logger,
    IProjectDocumentStagingService projectDocuments)
    : IContractAttachmentService
{
    public async Task<List<ContractAttachmentResponse>?> ListAsync(
        int contractId, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        var contract = await FetchContractAsync(contractId, callerUserId, canSeeAll, ct);
        if (contract == null) return null;

        var rows = await db.ContractAttachments
            .AsNoTracking()
            .Where(a => a.ContractId == contractId)
            .OrderBy(a => a.Kind == ContractAttachmentKind.SignedScan ? 0 : 1)
            .ThenByDescending(a => a.CreatedAt)
            .Select(a => new
            {
                Att = a,
                UploaderName = a.UploadedBy != null ? a.UploadedBy.FullName : null,
            })
            .ToListAsync(ct);

        return rows.Select(r => Map(r.Att, r.UploaderName)).ToList();
    }

    public async Task<ContractAttachmentResponse?> CreateAsync(
        int contractId, CreateContractAttachmentRequest req, int callerUserId, bool canSeeAll, CancellationToken ct = default, bool downstreamOnly = false)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(downstreamOnly ? IsolationLevel.Serializable : IsolationLevel.ReadCommitted, ct)
            : null;
        var contract = await FetchContractAsync(contractId, callerUserId, canSeeAll, ct);
        if (contract is null || downstreamOnly && !ContractDraftAccess.CanManage(contract, callerUserId)) return null;

        var entity = new ContractAttachment
        {
            ContractId = contractId,
            Kind = req.Kind,
            FilePath = req.FilePath.Trim(),
            OriginalFileName = req.OriginalFileName.Trim(),
            FileSize = req.FileSize,
            ContentType = string.IsNullOrWhiteSpace(req.ContentType) ? "application/octet-stream" : req.ContentType.Trim(),
            Label = string.IsNullOrWhiteSpace(req.Label) ? null : req.Label.Trim(),
            UploadedByUserId = callerUserId,
        };
        var shared = await IsSharedAsync(entity.FilePath, exceptId: 0, ct);
        try
        {
            db.ContractAttachments.Add(entity);
            await db.SaveChangesAsync(ct);
            if (contract.OperationalProjectId.HasValue)
            {
                await projectDocuments.StageExistingManagedFileAsync(
                    contract.OperationalProjectId.Value, ProjectDocumentCategory.FinanceContracts,
                    ProjectDocumentSourceModule.Crm, nameof(ContractAttachment), "file", entity.Id,
                    entity.FilePath, entity.OriginalFileName, contract.CustomerId, contract.Id,
                    callerUserId, ct);
                await db.SaveChangesAsync(ct);
            }
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch
        {
            if (transaction is not null) await transaction.RollbackAsync(CancellationToken.None);
            else if (entity.Id > 0)
            {
                db.ContractAttachments.Remove(entity);
                await db.SaveChangesAsync(CancellationToken.None);
            }
            if (!shared) DeleteManagedFile(ToManagedFullPath(entity.FilePath));
            throw;
        }
        logger.LogInformation("Registered attachment {Id} ({Kind}) for contract {Contract}", entity.Id, entity.Kind, contractId);

        var uploader = await db.Users.AsNoTracking()
            .Where(u => u.Id == callerUserId).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        return Map(entity, uploader);
    }

    public async Task<ManagedDocumentContent?> GetContentAsync(
        int contractId,
        int attachmentId,
        int callerUserId,
        bool canSeeAll,
        CancellationToken ct = default)
    {
        var contract = await FetchContractAsync(contractId, callerUserId, canSeeAll, ct);
        if (contract is null) return null;

        var attachment = await db.ContractAttachments.AsNoTracking()
            .Where(item => item.Id == attachmentId && item.ContractId == contractId)
            .Select(item => new { item.FilePath, item.OriginalFileName, item.ContentType })
            .SingleOrDefaultAsync(ct);
        if (attachment is null) return null;

        var fullPath = ToManagedFullPath(attachment.FilePath);
        return fullPath is not null && File.Exists(fullPath)
            ? new ManagedDocumentContent(fullPath, attachment.OriginalFileName, attachment.ContentType)
            : null;
    }

    public async Task<bool> DeleteAsync(
        int contractId, int attachmentId, int callerUserId, bool canSeeAll, CancellationToken ct = default)
    {
        // Retain the evidence even if another delete or a closing decision runs concurrently.
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var contract = await FetchContractAsync(contractId, callerUserId, canSeeAll, ct);
        if (contract == null) return false;

        var entity = await db.ContractAttachments
            .FirstOrDefaultAsync(a => a.Id == attachmentId && a.ContractId == contractId, ct);
        if (entity == null) return false;

        // A settled/liquidated contract keeps the minutes that recorded it.
        IReadOnlyList<ContractStatus> requiredBy = entity.Kind switch
        {
            ContractAttachmentKind.SettlementMinutes => ContractStatuses.Closed,
            ContractAttachmentKind.LiquidationMinutes => [ContractStatus.Liquidated],
            _ => [],
        };
        if (requiredBy.Contains(contract.Status) &&
            !await db.ContractAttachments.AnyAsync(a => a.ContractId == contractId && a.Kind == entity.Kind && a.Id != entity.Id, ct))
        {
            throw new ContractValidationException(
                "Không xoá được biên bản cuối cùng của hợp đồng đã quyết toán hoặc thanh lý. Tải bản thay thế lên trước rồi xoá bản cũ.",
                "CONTRACT_CLOSING_MINUTES_REQUIRED");
        }

        var fullPath = ToManagedFullPath(entity.FilePath);
        if (contract.OperationalProjectId.HasValue)
        {
            await projectDocuments.StageExistingManagedFileDeleteAsync(
                contract.OperationalProjectId.Value, ProjectDocumentSourceModule.Crm,
                nameof(ContractAttachment), "file", entity.Id, entity.FilePath, callerUserId, ct);
        }
        var keepFile = await IsSharedAsync(entity.FilePath, entity.Id, ct);
        db.ContractAttachments.Remove(entity);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        if (!keepFile) DeleteManagedFile(fullPath);
        logger.LogInformation("Deleted attachment {Id} for contract {Contract}", attachmentId, contractId);
        return true;
    }

    // An appendix, archived ones included, or another attachment may still serve this file.
    private async Task<bool> IsSharedAsync(string filePath, int exceptId, CancellationToken ct) =>
        (await ContractAppendixService.SharedFilePathsAsync(db.ContractAppendices,
            db.ContractAttachments.Where(item => item.Id != exceptId), [filePath], ct)).Count > 0;

    private string? ToManagedFullPath(string filePath)
    {
        const string expectedPrefix = "/files/contracts/";
        if (!filePath.StartsWith(expectedPrefix, StringComparison.Ordinal)) return null;
        var fileName = Path.GetFileName(filePath);
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        return Path.Combine(env.ContentRootPath, "wwwroot", "files", "contracts", fileName);
    }

    private void DeleteManagedFile(string? fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath)) return;
        try
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not delete contract attachment file {Path}", fullPath);
        }
    }

    private async Task<Contract?> FetchContractAsync(int contractId, int callerUserId, bool canSeeAll, CancellationToken ct)
    {
        var c = await db.Contracts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == contractId, ct);
        if (c == null) return null;
        if (!canSeeAll && c.OwnerUserId != callerUserId) return null;
        return c;
    }

    private static ContractAttachmentResponse Map(ContractAttachment a, string? uploaderName) => new()
    {
        Id = a.Id,
        ContractId = a.ContractId,
        Kind = a.Kind,
        FilePath = a.FilePath,
        OriginalFileName = a.OriginalFileName,
        FileSize = a.FileSize,
        ContentType = a.ContentType,
        Label = a.Label,
        CreatedAt = a.CreatedAt,
        UploadedByUserId = a.UploadedByUserId,
        UploadedByName = uploaderName,
    };
}
