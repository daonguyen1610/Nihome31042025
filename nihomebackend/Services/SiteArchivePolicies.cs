using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using static NihomeBackend.Services.DeletionImpactPlanner;

namespace NihomeBackend.Services;

/// <summary>What differs between the six site record types when one is archived, restored or purged
/// (005-construction FR-077, FR-078, FR-080).</summary>
internal interface ISiteArchivePolicy
{
    Type RecordType { get; }
    (string Code, string Status) Identity(ISiteArchivableRecord row);

    /// <summary>The review permission also needed to archive or restore this row, or null.</summary>
    string? ApprovalPermission(ISiteArchivableRecord row);

    /// <summary>The row may not move while the project is handed over or a closure gate holds it.</summary>
    bool IsGateEvidence(ISiteArchivableRecord row);

    Task LockAsync(int projectId, CancellationToken ct);
    Task<List<string>> ArchiveBlockersAsync(ISiteArchivableRecord row, CancellationToken ct);
    Task EnsureRestorableAsync(ISiteArchivableRecord row, CancellationToken ct);
    Task AddImpactAsync(ISiteArchivableRecord row, List<PlanItem> items, CancellationToken ct);

    /// <summary>Cuts the links the database does not cascade, before the row is removed.</summary>
    Task UnlinkAsync(ISiteArchivableRecord row, CancellationToken ct);
}

internal abstract class SiteArchivePolicy<T> : ISiteArchivePolicy where T : class, ISiteArchivableRecord
{
    protected const string Blockers = "construction.siteArchive.blockers";

    public Type RecordType => typeof(T);
    (string Code, string Status) ISiteArchivePolicy.Identity(ISiteArchivableRecord row) => Identity((T)row);
    string? ISiteArchivePolicy.ApprovalPermission(ISiteArchivableRecord row) => ApprovalPermission((T)row);
    bool ISiteArchivePolicy.IsGateEvidence(ISiteArchivableRecord row) => IsGateEvidence((T)row);
    Task<List<string>> ISiteArchivePolicy.ArchiveBlockersAsync(ISiteArchivableRecord row, CancellationToken ct) =>
        ArchiveBlockersAsync((T)row, ct);
    Task ISiteArchivePolicy.EnsureRestorableAsync(ISiteArchivableRecord row, CancellationToken ct) =>
        EnsureRestorableAsync((T)row, ct);
    Task ISiteArchivePolicy.AddImpactAsync(ISiteArchivableRecord row, List<PlanItem> items, CancellationToken ct) =>
        AddImpactAsync((T)row, items, ct);
    Task ISiteArchivePolicy.UnlinkAsync(ISiteArchivableRecord row, CancellationToken ct) => UnlinkAsync((T)row, ct);

    protected abstract (string Code, string Status) Identity(T row);
    protected virtual string? ApprovalPermission(T row) => null;
    protected virtual bool IsGateEvidence(T row) => false;
    public virtual Task LockAsync(int projectId, CancellationToken ct) => Task.CompletedTask;
    protected virtual Task<List<string>> ArchiveBlockersAsync(T row, CancellationToken ct) => Task.FromResult(new List<string>());
    protected virtual Task EnsureRestorableAsync(T row, CancellationToken ct) => Task.CompletedTask;
    protected virtual Task AddImpactAsync(T row, List<PlanItem> items, CancellationToken ct) => Task.CompletedTask;
    protected virtual Task UnlinkAsync(T row, CancellationToken ct) => Task.CompletedTask;

    protected static void Block(List<PlanItem> items, string group, List<string> records) =>
        AddRaw(items, group, DeletionImpactActions.Block, records, records);
}

internal sealed class ConstructionTaskArchivePolicy(AppDbContext db) : SiteArchivePolicy<ConstructionTask>
{
    protected override (string Code, string Status) Identity(ConstructionTask row) => (row.TaskCode, row.Status.ToString());

    protected override bool IsGateEvidence(ConstructionTask row) =>
        row.Status is not (ConstructionTaskStatus.Completed or ConstructionTaskStatus.Cancelled);

    protected override async Task<List<string>> ArchiveBlockersAsync(ConstructionTask row, CancellationToken ct)
    {
        var weeks = await db.RollingPlanLines.Where(x => x.TaskId == row.Id)
            .Select(x => x.RollingPlan.WeekStart).Distinct().ToListAsync(ct);
        var extensions = await db.ScheduleExtensionRequests.Where(x => x.ConstructionTaskId == row.Id)
            .Select(x => x.Number).ToListAsync(ct);
        var successors = await db.ConstructionTaskDependencies
            .Where(x => x.PredecessorTaskId == row.Id && x.Task.ArchivedAt == null && x.Task.Status != ConstructionTaskStatus.Cancelled)
            .Select(x => x.Task.TaskCode).ToListAsync(ct);
        return [.. weeks.Select(week => week.ToString("yyyy-MM-dd")), .. extensions.Select(number => $"GH-{number:D2}"), .. successors];
    }

    protected override Task EnsureRestorableAsync(ConstructionTask row, CancellationToken ct) =>
        RecordArchiving.EnsurePredecessorsActiveAsync(db, row.Id, ct);

    protected override async Task AddImpactAsync(ConstructionTask row, List<PlanItem> items, CancellationToken ct)
    {
        Block(items, Blockers, await ArchiveBlockersAsync(row, ct));
        await AddAsync(items, "construction.siteArchive.acceptance", DeletionImpactActions.Unlink,
            db.AcceptanceRecords.Where(x => x.ConstructionTaskId == row.Id), x => x.Id, x => x.AcceptanceCode, ct);
        await AddAsync(items, "construction.siteArchive.drawings", DeletionImpactActions.Unlink,
            db.ConstructionTaskDrawings.Where(x => x.ConstructionTaskId == row.Id), x => x.Id, x => string.Empty, ct);
        await AddAsync(items, "construction.siteArchive.dependencies", DeletionImpactActions.Unlink,
            Edges(row.Id), x => x.Id, x => string.Empty, ct);
        await AddAsync(items, "construction.record.history", DeletionImpactActions.Delete,
            History(row.Id), x => x.Id, x => string.Empty, ct);
    }

    protected override async Task UnlinkAsync(ConstructionTask row, CancellationToken ct)
    {
        foreach (var acceptance in await db.AcceptanceRecords.Where(x => x.ConstructionTaskId == row.Id).ToListAsync(ct))
            acceptance.ConstructionTaskId = null;
        db.ConstructionTaskDrawings.RemoveRange(await db.ConstructionTaskDrawings.Where(x => x.ConstructionTaskId == row.Id).ToListAsync(ct));
        db.ConstructionTaskDependencies.RemoveRange(await Edges(row.Id).ToListAsync(ct));
        db.TaskPriorityChanges.RemoveRange(await History(row.Id).ToListAsync(ct));
    }

    private IQueryable<ConstructionTaskDependency> Edges(int id) =>
        db.ConstructionTaskDependencies.Where(x => x.TaskId == id || x.PredecessorTaskId == id);

    private IQueryable<TaskPriorityChange> History(int id) =>
        db.TaskPriorityChanges.Where(x => x.Source == TaskPrioritySources.ConstructionTask && x.TaskId == id);
}

internal sealed class PunchItemArchivePolicy(AppDbContext db) : SiteArchivePolicy<PunchItem>
{
    protected override (string Code, string Status) Identity(PunchItem row) => (row.PunchCode, row.Status.ToString());

    // Any archived defect leaves the handover check and BB-12, so hiding one takes the verifier.
    protected override string? ApprovalPermission(PunchItem row) => "construction.punch.verify";

    protected override bool IsGateEvidence(PunchItem row) => row.Status != PunchStatus.Cancelled;

    // Photos, videos and pins are kept for good, so they block a purge but not an archive (FR-072).
    protected override async Task AddImpactAsync(PunchItem row, List<PlanItem> items, CancellationToken ct)
    {
        await AddAsync(items, "construction.siteArchive.evidence", DeletionImpactActions.Block,
            db.PunchEvidence.Where(x => x.PunchItemId == row.Id), x => x.Id, x => x.ProjectDocument.OriginalFileName, ct);
        await AddAsync(items, "construction.siteArchive.pins", DeletionImpactActions.Block,
            db.PunchPins.Where(x => x.PunchItemId == row.Id), x => x.Id, x => string.Empty, ct);
    }
}

internal sealed class HseViolationArchivePolicy(AppDbContext db) : SiteArchivePolicy<HseViolation>
{
    protected override (string Code, string Status) Identity(HseViolation row) => (row.Code, row.Status.ToString());

    protected override string? ApprovalPermission(HseViolation row) =>
        row.ReportedAt.HasValue || row.Status != HseViolationStatus.Draft ? "construction.hse.confirm" : null;

    protected override async Task<List<string>> ArchiveBlockersAsync(HseViolation row, CancellationToken ct)
    {
        var fines = await HseFineLedger.WithHistory(db).AsNoTracking().Include(x => x.Contract)
            .Where(x => x.HseViolationId == row.Id).ToListAsync(ct);
        return fines.Where(HseFineLedger.Open).Select(x => x.Contract.ContractNumber).Distinct().Order().ToList();
    }

    protected override async Task AddImpactAsync(HseViolation row, List<PlanItem> items, CancellationToken ct)
    {
        AddRaw(items, "construction.hseEvidenceLinks", DeletionImpactActions.Unlink,
            JsonSerializer.Deserialize<List<string>>(row.EvidenceDocumentsJson) ?? [], []);
        await AddAsync(items, "construction.hseEvents", DeletionImpactActions.Delete,
            db.HseViolationEvents.Where(x => x.HseViolationId == row.Id), x => x.Id, x => string.Empty, ct);
        await AddAsync(items, "construction.hseDeclarations", DeletionImpactActions.Delete,
            db.HseIncidentDeclarations.Where(x => x.HseViolationId == row.Id), x => x.Id, x => string.Empty, ct);
        await AddAsync(items, "construction.hseFines", DeletionImpactActions.Block,
            db.HseFines.Where(x => x.HseViolationId == row.Id), x => x.Id, x => x.Contract.ContractNumber, ct);
        // Photos are the record of what was found and fixed, so a violation that has any is kept.
        await AddAsync(items, "construction.hseEvidence", DeletionImpactActions.Block,
            db.HseViolationEvidences.Where(x => x.HseViolationId == row.Id), x => x.Id, x => string.Empty, ct);
    }
}

internal sealed class QaQcDossierArchivePolicy(AppDbContext db) : SiteArchivePolicy<QaQcDossier>
{
    protected override (string Code, string Status) Identity(QaQcDossier row) => (row.Code, row.Status.ToString());

    protected override string? ApprovalPermission(QaQcDossier row) =>
        row.SubmittedAt.HasValue || row.Status != QaQcDossierStatus.Draft ? "construction.qa-qc.cm-review" : null;

    protected override bool IsGateEvidence(QaQcDossier row) => row.Status >= QaQcDossierStatus.InternallyAccepted;

    protected override async Task AddImpactAsync(QaQcDossier row, List<PlanItem> items, CancellationToken ct)
    {
        await AddAsync(items, "construction.qaQcReviewHistory", DeletionImpactActions.Delete,
            db.QaQcDossierReviews.Where(x => x.QaQcDossierId == row.Id), x => x.Id, x => string.Empty, ct);
        await AddAsync(items, "construction.qaQcEvidenceLinks", DeletionImpactActions.Unlink,
            db.QaQcDossierEvidence.Where(x => x.QaQcDossierId == row.Id), x => x.ProjectDocumentId,
            x => x.ProjectDocument.OriginalFileName, ct);
    }
}

internal sealed class ResourceRequestArchivePolicy(AppDbContext db, IProcurementService procurement)
    : SiteArchivePolicy<ConstructionResourceRequest>
{
    protected override (string Code, string Status) Identity(ConstructionResourceRequest row) => (row.Code, row.Status.ToString());

    // The older flow is decided with cm-review, the current one with approve (FR-012, FR-023a).
    protected override string? ApprovalPermission(ConstructionResourceRequest row) => row.Status switch
    {
        ConstructionReviewStatus.PendingCmReview or ConstructionReviewStatus.CmApproved =>
            "construction.resource-request.cm-review",
        _ when RecordArchiving.ReservesResourceBoq(row.Status) => "construction.resource-request.approve",
        _ => null,
    };

    public override Task LockAsync(int projectId, CancellationToken ct) => procurement.LockBoqReservationsAsync(projectId, ct);

    protected override async Task<List<string>> ArchiveBlockersAsync(ConstructionResourceRequest row, CancellationToken ct)
    {
        var references = new List<string>();
        // Equipment and labour requests hand off to themselves, so the type says whether a material request exists.
        if (row.HandoffEntityType == "MaterialRequest" && row.HandoffEntityId is long mr)
            references.Add(await db.MaterialRequests.Where(x => x.Id == mr).Select(x => x.Code).SingleOrDefaultAsync(ct) ?? $"MR-{mr}");
        if (row.ProcurementContractId is int contract)
            references.Add(await db.Contracts.Where(x => x.Id == contract).Select(x => x.ContractNumber).SingleAsync(ct));
        if (row.SupplyDocumentId is long document)
            references.Add(await db.ProjectDocuments.Where(x => x.Id == document).Select(x => x.OriginalFileName).SingleAsync(ct));
        return references;
    }

    protected override async Task EnsureRestorableAsync(ConstructionResourceRequest row, CancellationToken ct)
    {
        var currentRevision = await BoqLineage.CurrentApprovedRevisionIdAsync(db, row.OperationalProjectId, ct);
        var lines = await db.ConstructionResourceRequestLines.AsNoTracking()
            .Where(x => x.ConstructionResourceRequestId == row.Id).ToListAsync(ct);
        var reserve = RecordArchiving.ReservesResourceBoq(row.Status) ||
            (row.Type != ConstructionResourceType.Material &&
             row.Status is ConstructionReviewStatus.CmApproved or ConstructionReviewStatus.ResourceApproved);
        foreach (var child in lines)
        {
            if (child.ProjectBoqLineId is null && !reserve) continue;
            var siblings = child.ProjectBoqLineId is int id
                ? (await BoqLineage.SameItemLinesAsync(db, [id], ct)).Keys.ToList() : [];
            var line = await db.ProjectBoqLines.AsNoTracking().FirstOrDefaultAsync(x =>
                x.ProjectBoqRevisionId == currentRevision && siblings.Contains(x.Id), ct);
            if (line is null || row.Type != ConstructionResourceType.Material && line.IsMaterial == true ||
                !string.Equals(line.Unit.Trim(), child.Unit.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new RecordArchiveException("Dòng BOQ đã thay đổi.", "RECORD_RESTORE_BOQ_CHANGED",
                    StatusCodes.Status409Conflict);
            if (!reserve) continue;
            var committed = await ResourceBoqCommitments.ReadAsync(db, [line.Id], ct, excludeResourceRequestId: row.Id);
            if (committed.GetValueOrDefault(line.Id) + child.Quantity > line.ApprovedQuantity)
                throw new RecordArchiveException("Khối lượng còn lại của BOQ không đủ.", "RECORD_RESTORE_BOQ_EXCEEDED",
                    StatusCodes.Status409Conflict);
        }
    }

    protected override async Task AddImpactAsync(ConstructionResourceRequest row, List<PlanItem> items, CancellationToken ct)
    {
        Block(items, Blockers, await ArchiveBlockersAsync(row, ct));
        await AddAsync(items, "construction.resourceLines", DeletionImpactActions.Delete,
            db.ConstructionResourceRequestLines.Where(x => x.ConstructionResourceRequestId == row.Id),
            x => x.Id, x => string.Empty, ct);
        await AddAsync(items, "construction.resourceHandoffEvents", DeletionImpactActions.Delete,
            db.Set<ConstructionResourceHandoffEvent>().Where(x => x.ConstructionResourceRequestId == row.Id),
            x => x.Id, x => string.Empty, ct);
    }
}

internal sealed class QsBatchArchivePolicy(AppDbContext db, IConstructionOperationsService operations)
    : SiteArchivePolicy<ConstructionQsBatch>
{
    protected override (string Code, string Status) Identity(ConstructionQsBatch row) => (row.Code, row.Status.ToString());

    protected override string? ApprovalPermission(ConstructionQsBatch row) =>
        // A batch the PM approved needs the PM's right; old-flow approvals ended at the CM check.
        row.Status == ConstructionReviewStatus.CmApproved && row.ApprovalStepsJson is not null ? "construction.qs.approve" :
        RecordArchiving.ReservesQsBoq(row.Status) ? "construction.qs.cm-review" : null;

    protected override bool IsGateEvidence(ConstructionQsBatch row) => row.Status == ConstructionReviewStatus.CmApproved;

    protected override async Task<List<string>> ArchiveBlockersAsync(ConstructionQsBatch row, CancellationToken ct)
    {
        // The owner already holds this batch, so it stays on the books.
        if (ConstructionOperationsService.QsDispatched(row)) throw RecordArchiving.QsBatchDispatched(row.Code);
        return
        [
            // A rejected payment counts: it can only be revised, and that needs its batch.
            .. await Payments(row).Where(x => x.Status != PaymentRequestStatus.Cancelled &&
                x.Status != PaymentRequestStatus.Reversed)
                .Select(x => x.Code).ToListAsync(ct),
            .. await LineageAsync(row, purging: false, ct),
        ];
    }

    protected override Task EnsureRestorableAsync(ConstructionQsBatch row, CancellationToken ct) =>
        operations.EnsureQsRestorableAsync(row, ct);

    protected override async Task AddImpactAsync(ConstructionQsBatch row, List<PlanItem> items, CancellationToken ct)
    {
        Block(items, Blockers,
        [
            .. await Payments(row).Select(x => x.Code).ToListAsync(ct),
            .. await PastPaymentsAsync(row, ct),
            .. await LineageAsync(row, purging: true, ct),
        ]);
        // The first batch sent to Phòng CM freezes the billable BOQ, so a sent owner batch is never purged.
        if (row.Direction == ConstructionQsDirection.Upstream && row.SubmittedAt != null)
            Block(items, "construction.siteArchive.sentUpstream", [row.Code]);
        await AddAsync(items, "construction.qsOwnedRecords", DeletionImpactActions.Delete,
            db.ConstructionQsBatchLines.Where(x => x.ConstructionQsBatchId == row.Id), x => x.Id, x => x.ItemCode, ct);
        await AddAsync(items, "construction.siteArchive.documents", DeletionImpactActions.Unlink,
            db.ConstructionQsBatchEvidence.Where(x => x.ConstructionQsBatchId == row.Id), x => x.ProjectDocumentId,
            x => string.Empty, ct);
    }

    private IQueryable<PaymentRequest> Payments(ConstructionQsBatch row) =>
        db.PaymentRequests.Where(x => x.ConstructionQsBatchId == row.Id);

    // A payment revised onto another batch still names this one in its history, which is kept.
    private async Task<List<string>> PastPaymentsAsync(ConstructionQsBatch row, CancellationToken ct) =>
        (await db.PaymentRequests.AsNoTracking()
            .Where(x => x.ConstructionQsBatchId != row.Id && x.RevisionHistoryJson != "[]")
            .Select(x => new { x.Code, x.RevisionHistoryJson }).ToListAsync(ct))
        .Where(x => JsonSerializer.Deserialize<List<PaymentRequestRevisionResponse>>(x.RevisionHistoryJson)!
            .Any(revision => revision.ConstructionQsBatchId == row.Id))
        .Select(x => x.Code).ToList();

    // A pair is live once the correction is approved, and a correction still open keeps its original in use.
    // A rejected one holds only the purge, through its foreign key.
    private Task<List<string>> LineageAsync(ConstructionQsBatch row, bool purging, CancellationToken ct)
    {
        var originalId = row.Status == ConstructionReviewStatus.CmApproved
            ? row.SupersedesBatchId ?? row.ReversesBatchId : null;
        return db.ConstructionQsBatches.Where(x => x.Id == originalId ||
                ((x.SupersedesBatchId == row.Id || x.ReversesBatchId == row.Id) &&
                 (purging || x.Status != ConstructionReviewStatus.CmRejected)))
            .Select(x => x.Code).ToListAsync(ct);
    }
}
