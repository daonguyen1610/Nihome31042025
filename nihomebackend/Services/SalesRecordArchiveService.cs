using System.Globalization;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services;

public interface ISalesRecordArchiveService
{
    /// <summary>False when the record does not exist or is outside the caller's data scope.</summary>
    Task<bool> ArchiveAsync<T>(int id, int userId, string reason, CancellationToken ct)
        where T : class, IReadOnlyWhenArchived;

    Task<bool> RestoreAsync<T>(int id, int userId, CancellationToken ct) where T : class, IReadOnlyWhenArchived;
}

/// <summary>Archive and restore of sales records (002-crm-sales FR-046 to FR-051).</summary>
internal sealed class SalesRecordArchiveService(
    AppDbContext db, IPermissionService permissions, IAuditLogger audit,
    IEnumerable<ISalesArchivePolicy> policies) : ISalesRecordArchiveService
{
    public const string BlockedCode = "RECORD_ARCHIVE_BLOCKED";
    public const string InApprovalCode = "RECORD_ARCHIVE_IN_APPROVAL";
    public const string ParentArchivedCode = "RECORD_PARENT_ARCHIVED";
    public const string PurgeInProgressCode = "RECORD_PURGE_IN_PROGRESS";
    public const string EmailPendingCode = "RECORD_ARCHIVE_EMAIL_PENDING";
    public const string SendingCode = "RECORD_ARCHIVE_SENDING";
    public const string FileSyncingCode = "RECORD_ARCHIVE_FILE_SYNCING";

    public Task<bool> ArchiveAsync<T>(int id, int userId, string reason, CancellationToken ct)
        where T : class, IReadOnlyWhenArchived =>
        MoveAsync<T>(id, userId, RecordArchiving.RequireReason(reason), ct);

    public Task<bool> RestoreAsync<T>(int id, int userId, CancellationToken ct) where T : class, IReadOnlyWhenArchived =>
        MoveAsync<T>(id, userId, null, ct);

    private async Task<bool> MoveAsync<T>(int id, int userId, string? reason, CancellationToken ct)
        where T : class, IReadOnlyWhenArchived
    {
        var policy = policies.OfType<SalesArchivePolicy<T>>().Single();
        var action = reason is null ? "restore" : "archive";
        using var lease = reason is null ? null : policy.Enter(id);
        void QueueAudit(T row, object before, object after) => audit.Log(new AuditEvent
        {
            Action = $"crm.record.{action}",
            ResourceType = typeof(T).Name,
            ResourceId = row.Id.ToString(CultureInfo.InvariantCulture),
            Message = $"{typeof(T).Name} {row.Id}: {action}.",
            OldValue = before,
            NewValue = after,
        });

        void SaveAudit(T row, object before, object after) => db.AuditLogs.Add(new AuditLog
        {
            AuditId = Guid.NewGuid().ToString(),
            CreatedAt = DateTime.UtcNow,
            ActorUserId = userId,
            Action = $"crm.record.{action}",
            ResourceType = typeof(T).Name,
            ResourceId = row.Id.ToString(CultureInfo.InvariantCulture),
            Message = $"{typeof(T).Name} {row.Id}: {action}.",
            OldValueJson = SensitiveDataMasker.Serialize(before),
            NewValueJson = SensitiveDataMasker.Serialize(after),
        });

        var isCustomer = typeof(T) == typeof(Customer);
        try
        {
            return await RecordArchiving.MoveAsync(db, permissions, async () =>
            {
                var row = await policy.Rows().SingleOrDefaultAsync(x => x.Id == id, ct);
                if (row is null) return null;
                return await policy.InScopeAsync(row, userId, permissions, ct) ? row : null;
            }, policy, userId, reason, isCustomer ? null : QueueAudit, ct, isCustomer ? SaveAudit : null);
        }
        catch (DbUpdateConcurrencyException) when (isCustomer)
        {
            throw new RecordArchiveException(SqlErrors.RetryMessage, SqlErrors.RetryCode, StatusCodes.Status409Conflict);
        }
    }
}

internal interface ISalesArchivePolicy;

internal abstract class SalesArchivePolicy<T>(AppDbContext db) : ISalesArchivePolicy, RecordArchiving.IArchiveRules<T>
    where T : class, IReadOnlyWhenArchived
{
    protected AppDbContext Db { get; } = db;
    public virtual IQueryable<T> Rows() => Db.Set<T>();

    /// <summary>The same people who could delete the record before it was archived (FR-046).</summary>
    public virtual Task<bool> InScopeAsync(T row, int userId, IPermissionService permissions, CancellationToken ct) =>
        Task.FromResult(true);
    public string StatusOf(T row) => row.ArchiveStatus;
    public virtual string? ApprovalPermission(T row) => null;
    /// <summary>Held while the record is archived; null when nothing else needs to wait.</summary>
    public virtual IDisposable? Enter(int id) => null;
    public virtual Task EnsureMovableAsync(T row, CancellationToken ct) => Task.CompletedTask;
    public virtual Task EnsureArchivableAsync(T row, int userId, CancellationToken ct) => Task.CompletedTask;

    /// <summary>A purge that is running, has removed a Drive file or still holds the files cannot be taken back.</summary>
    public virtual async Task EnsureRestorableAsync(T row, CancellationToken ct)
    {
        var id = row.Id.ToString(CultureInfo.InvariantCulture);
        await EnsureNotPurgingAsync(typeof(T).Name, id, ct);
    }

    protected async Task EnsureNotPurgingAsync(string resourceType, string id, CancellationToken ct)
    {
        var purging = await Db.HardDeleteOperations.AnyAsync(x => x.ResourceType == resourceType && x.ResourceId == id
            && (x.Status == HardDeleteOperationStatus.Processing || x.Items.Any(item =>
                item.Status == HardDeleteItemStatus.Completed
                && (item.Kind == HardDeleteItemKind.DriveFile || item.Kind == HardDeleteItemKind.DriveFolder)
                || item.Status == HardDeleteItemStatus.Quarantined && item.Kind == HardDeleteItemKind.LocalFile)), ct);
        if (purging)
            throw new RecordArchiveException(
                "Hồ sơ đang được xóa vĩnh viễn nên không khôi phục được. Đợi tác vụ xóa xong hoặc xử lý tác vụ đó trước.",
                SalesRecordArchiveService.PurgeInProgressCode, StatusCodes.Status409Conflict);
    }

    protected async Task EnsureOpportunityActiveAsync(int? opportunityId, CancellationToken ct)
    {
        var opportunity = await Db.Opportunities.Where(x => x.Id == opportunityId && x.ArchivedAt != null)
            .Select(x => x.Name).FirstOrDefaultAsync(ct);
        if (opportunity is not null)
            throw new RecordArchiveException($"Cơ hội {opportunity} đang lưu trữ. Khôi phục cơ hội đó trước.",
                SalesRecordArchiveService.ParentArchivedCode, StatusCodes.Status409Conflict, new { records = opportunity });
    }

    protected static void EnsureNothingDepends(IReadOnlyCollection<string> records)
    {
        if (records.Count == 0) return;
        var names = string.Join(", ", records);
        throw new RecordArchiveException($"Chưa lưu trữ được vì còn hồ sơ liên quan: {names}. Xử lý các hồ sơ này trước.",
            SalesRecordArchiveService.BlockedCode, StatusCodes.Status409Conflict, new { records = names });
    }

    /// <summary>A decision or its email still in flight would act on a record nobody can change.</summary>
    protected static async Task EnsureNotInApprovalAsync(
        AppDbContext db, bool awaitingDecision, string refType, int id, CancellationToken ct)
    {
        if (awaitingDecision)
            throw new RecordArchiveException(
                "Hồ sơ đang chờ duyệt. Báo giá thì rút duyệt được; hồ sơ khác chờ người duyệt duyệt hoặc trả lại.",
                SalesRecordArchiveService.InApprovalCode, StatusCodes.Status409Conflict);
        if (await db.ApprovalEmails.AnyAsync(x => x.RefEntityType == refType && x.RefEntityId == id
                && (x.Status == ApprovalEmail.Pending || x.Status == ApprovalEmail.Sending), ct))
            throw new RecordArchiveException("Email duyệt của hồ sơ chưa gửi xong. Đợi email gửi xong rồi lưu trữ lại.",
                SalesRecordArchiveService.EmailPendingCode, StatusCodes.Status409Conflict);
    }
}

/// <summary>Records with an owner: the owner or a view-all holder reaches them.</summary>
internal abstract class OwnedArchivePolicy<T>(AppDbContext db) : SalesArchivePolicy<T>(db)
    where T : class, IReadOnlyWhenArchived
{
    protected abstract string ViewAllPermission { get; }
    protected abstract int? OwnerOf(T row);

    public override async Task<bool> InScopeAsync(T row, int userId, IPermissionService permissions, CancellationToken ct) =>
        OwnerOf(row) == userId || await permissions.HasAsync(userId, ViewAllPermission, ct);
}

internal sealed class LeadArchivePolicy(AppDbContext db) : OwnedArchivePolicy<Lead>(db)
{
    protected override string ViewAllPermission => "crm.leads.view.all";
    protected override int? OwnerOf(Lead row) => row.OwnerUserId;
}

internal sealed class OpportunityArchivePolicy(AppDbContext db) : OwnedArchivePolicy<Opportunity>(db)
{
    protected override string ViewAllPermission => "crm.opportunities.view.all";
    protected override int? OwnerOf(Opportunity row) => row.OwnerUserId;

    public override async Task EnsureRestorableAsync(Opportunity row, CancellationToken ct)
    {
        await base.EnsureRestorableAsync(row, ct);
        await CustomerArchivePolicy.EnsureCustomerActiveAsync(Db, row.CustomerId, ct);
    }

    public override async Task EnsureArchivableAsync(Opportunity row, int userId, CancellationToken ct)
    {
        List<string> records =
        [
            .. await Db.Quotes.Where(x => x.OpportunityId == row.Id && x.ArchivedAt == null).OrderBy(x => x.Id)
                .Select(x => x.Code).ToListAsync(ct),
            .. await Db.Surveys.Where(x => x.LinkedOpportunityId == row.Id && x.ArchivedAt == null).OrderBy(x => x.Id)
                .Select(x => x.Code).ToListAsync(ct),
            .. await Db.Tenders.Where(x => x.WonOpportunityId == row.Id && x.ArchivedAt == null).OrderBy(x => x.Id)
                .Select(x => x.Code).ToListAsync(ct),
            .. await Db.Contracts.Where(x => x.OpportunityId == row.Id).OrderBy(x => x.Id)
                .Select(x => x.ContractNumber).ToListAsync(ct),
            .. await Db.DepartmentWorkPackages.Where(x => x.SourceOpportunityId == row.Id
                    && (x.Status == WorkPackageStatus.Planned || x.Status == WorkPackageStatus.Active))
                .OrderBy(x => x.Id).Select(x => x.Code).ToListAsync(ct),
        ];
        EnsureNothingDepends(records);
        var pending = await Db.OpportunityAssessments.AnyAsync(x => x.OpportunityId == row.Id
            && x.Status == OpportunityAssessmentStatus.PendingApproval, ct);
        await EnsureNotInApprovalAsync(Db, pending, "Opportunity", row.Id, ct);
    }
}

internal sealed class QuoteArchivePolicy(AppDbContext db, QuoteSendGate sendGate) : OwnedArchivePolicy<Quote>(db)
{
    public override IDisposable Enter(int id) => sendGate.TryEnter(id) ?? throw new RecordArchiveException(
        "Báo giá đang được gửi cho khách hàng. Đợi gửi xong rồi lưu trữ lại.",
        SalesRecordArchiveService.SendingCode, StatusCodes.Status409Conflict);

    protected override string ViewAllPermission => "crm.quotes.view.all";
    protected override int? OwnerOf(Quote row) => row.OwnerUserId;

    /// <summary>A quote that passed approval or left the company needs the approver's permission (FR-050).</summary>
    public override string? ApprovalPermission(Quote row) =>
        row.Status is QuoteStatus.Draft or QuoteStatus.PendingApproval or QuoteStatus.Cancelled
            ? null
            : "crm.quotes.approve";

    public override async Task EnsureArchivableAsync(Quote row, int userId, CancellationToken ct)
    {
        List<string> records =
        [
            .. await Db.Contracts.Where(x => x.QuoteId == row.Id).OrderBy(x => x.Id)
                .Select(x => x.ContractNumber).ToListAsync(ct),
            // Open department work, a Finance review included, would be left acting on a read-only quote.
            .. await Db.DepartmentWorkPackages.Where(x => x.SourceQuoteId == row.Id
                    && (x.Status == WorkPackageStatus.Planned || x.Status == WorkPackageStatus.Active))
                .OrderBy(x => x.Id).Select(x => x.Code).ToListAsync(ct),
        ];
        EnsureNothingDepends(records);
        await EnsureNotInApprovalAsync(Db, row.Status == QuoteStatus.PendingApproval,
            QuoteApprovalEmailService.RefType, row.Id, ct);
    }

    public override async Task EnsureRestorableAsync(Quote row, CancellationToken ct)
    {
        await base.EnsureRestorableAsync(row, ct);
        await EnsureOpportunityActiveAsync(row.OpportunityId, ct);
        await CustomerArchivePolicy.EnsureOpportunityCustomerActiveAsync(Db, row.OpportunityId, ct);
    }
}

internal sealed class SurveyArchivePolicy(AppDbContext db) : SalesArchivePolicy<Survey>(db)
{
    internal const string ManageAllPermission = "crm.surveys.manage.all";

    internal static Expression<Func<Survey, bool>> Scope(int userId) =>
        row => row.SurveyorUserId == userId || row.CreatedByUserId == userId ||
            (row.OperationalProject != null && (row.OperationalProject.ProjectManagerUserId == userId ||
                row.OperationalProject.CreatedByUserId == userId));

    public override async Task<bool> InScopeAsync(Survey row, int userId, IPermissionService permissions, CancellationToken ct) =>
        await permissions.HasAsync(userId, ManageAllPermission, ct) ||
        await Db.Surveys.AsNoTracking().Where(Scope(userId)).AnyAsync(item => item.Id == row.Id, ct);

    public override async Task EnsureArchivableAsync(Survey row, int userId, CancellationToken ct)
    {
        var pending = await Db.OpportunityAssessments.AnyAsync(x => x.OpportunityId == row.LinkedOpportunityId
            && x.Status == OpportunityAssessmentStatus.PendingApproval, ct);
        await EnsureNotInApprovalAsync(Db, pending, "Survey", row.Id, ct);

        var media = Db.SurveyMedia.Where(x => x.SurveyId == row.Id);
        var uploading = await media.AnyAsync(x => x.SyncStatus == SurveyMediaSyncStatus.Processing, ct)
            || await Db.ProjectDocuments.AnyAsync(x => x.SourceModule == ProjectDocumentSourceModule.Survey
                && x.SyncStatus == ProjectDocumentSyncStatus.Processing
                && media.Any(file => file.Id == x.SourceRecordId), ct);
        if (uploading)
            throw new RecordArchiveException("Tệp của phiếu khảo sát đang được đồng bộ lên Drive. Đợi đồng bộ xong rồi lưu trữ lại.",
                SalesRecordArchiveService.FileSyncingCode, StatusCodes.Status409Conflict);
    }

    public override async Task EnsureRestorableAsync(Survey row, CancellationToken ct)
    {
        await base.EnsureRestorableAsync(row, ct);
        await EnsureNotPurgingAsync(EntityTypes.OperationalProject,
            row.OperationalProjectId.ToString(CultureInfo.InvariantCulture), ct);
        await EnsureOpportunityActiveAsync(row.LinkedOpportunityId, ct);
        if (row.LinkedOpportunityId is int opportunityId)
            await CustomerArchivePolicy.EnsureOpportunityCustomerActiveAsync(Db, opportunityId, ct);
        await CustomerArchivePolicy.EnsureProjectCustomerActiveAsync(Db, row.OperationalProjectId, ct);
    }
}

internal sealed class TenderArchivePolicy(AppDbContext db) : SalesArchivePolicy<Tender>(db)
{
    /// <summary>A tender that left preparation needs the permission that records its result (FR-050).</summary>
    public override string? ApprovalPermission(Tender row) =>
        row.Status == TenderStatus.Preparing ? null : "crm.tenders.mark-result";

    public override async Task EnsureRestorableAsync(Tender row, CancellationToken ct)
    {
        await base.EnsureRestorableAsync(row, ct);
        await CustomerArchivePolicy.EnsureCustomerActiveAsync(Db, row.CustomerId, ct);
    }

    public override async Task EnsureArchivableAsync(Tender row, int userId, CancellationToken ct)
    {
        EnsureNothingDepends(await Db.DepartmentWorkPackages.Where(x => x.SourceTenderId == row.Id
                && (x.Status == WorkPackageStatus.Planned || x.Status == WorkPackageStatus.Active))
            .OrderBy(x => x.Id).Select(x => x.Code).ToListAsync(ct));
        await EnsureNotInApprovalAsync(Db, row.StageApproverUserId is not null, EntityTypes.Tender, row.Id, ct);
    }
}

internal sealed class CapabilityArchivePolicy(AppDbContext db) : SalesArchivePolicy<CapabilityDocument>(db)
{
    public override async Task EnsureArchivableAsync(CapabilityDocument row, int userId, CancellationToken ct) =>
        EnsureNothingDepends(await Db.TenderChecklistItems
            .Where(x => x.CapabilityDocumentId == row.Id && x.Tender.ArchivedAt == null
                && x.Tender.Status == TenderStatus.Preparing)
            .Select(x => x.Tender.Code).Distinct().OrderBy(code => code).ToListAsync(ct));
}
