using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using static NihomeBackend.Services.ConstructionOperationsService;
using Change = NihomeBackend.Models.ConstructionPreparationChange;

namespace NihomeBackend.Services;

public interface IConstructionPreparationChangeService
{
    Task<object> ListAsync(int projectId, int actor, CancellationToken ct);
    Task<object> OptionsAsync(int projectId, int actor, CancellationToken ct);
    Task<object> SubmitAsync(int projectId, ConstructionPreparationChangeRequest request, int actor,
        bool preview, CancellationToken ct);
    Task<object> DecideAsync(int projectId, int id, CmScheduleDecisionRequest request, int actor,
        int caller, CancellationToken ct);
    Task<object> WithdrawAsync(int projectId, int id, string token, int actor, CancellationToken ct);
}

public sealed class ConstructionPreparationChangeService(AppDbContext db, IPermissionService permissions,
    ConstructionPreparationChangeNotifier mail) : IConstructionPreparationChangeService
{
    internal const string View = "construction.cm-preparation.view";
    private const string Prefix = "CM_PREPARATION_CHANGE_";

    internal static ConstructionOperationException Error(string suffix, string[]? fields = null) =>
        new(Prefix + suffix, Prefix + suffix, fields == null ? null :
            new Dictionary<string, object> { ["changedFields"] = fields });

    internal sealed record Difference(string Field, object? Before, object? After);

    internal static List<Difference> Diff(ConstructionPreparation x, UpsertConstructionPreparationRequest r,
        bool includeUnchanged = false)
    {
        var changes = new List<Difference>();
        void Compare(string field, object? before, object? after)
        {
            if (includeUnchanged || !Equals(before, after)) changes.Add(new(field, before, after));
        }

        Compare("wbsBaselineReference", x.WbsBaselineReference.Trim(), r.WbsBaselineReference.Trim());
        Compare("scheduleBaselineReference", x.ScheduleBaselineReference.Trim(), r.ScheduleBaselineReference.Trim());
        Compare("sCurveBaselineReference", x.SCurveBaselineReference.Trim(), r.SCurveBaselineReference.Trim());
        Compare("bchOrganizationReference", x.BchOrganizationReference.Trim(), r.BchOrganizationReference.Trim());
        Compare("resourcePlanReference", x.ResourcePlanReference.Trim(), r.ResourcePlanReference.Trim());
        Compare("budgetBaselineReference", x.BudgetBaselineReference.Trim(), r.BudgetBaselineReference.Trim());
        Compare("wbsBaselineDocumentId", x.WbsBaselineDocumentId, r.WbsBaselineDocumentId);
        Compare("scheduleBaselineDocumentId", x.ScheduleBaselineDocumentId, r.ScheduleBaselineDocumentId);
        Compare("sCurveBaselineDocumentId", x.SCurveBaselineDocumentId, r.SCurveBaselineDocumentId);
        Compare("bchOrganizationDocumentId", x.BchOrganizationDocumentId, r.BchOrganizationDocumentId);
        Compare("resourcePlanDocumentId", x.ResourcePlanDocumentId, r.ResourcePlanDocumentId);
        Compare("budgetBaselineDocumentId", x.BudgetBaselineDocumentId, r.BudgetBaselineDocumentId);
        Compare("siteHandoverDocumentId", x.SiteHandoverDocumentId, r.SiteHandoverDocumentId);
        Compare("qualityPlanDocumentId", x.QualityPlanDocumentId, r.QualityPlanDocumentId);
        Compare("methodStatementDocumentId", x.MethodStatementDocumentId, r.MethodStatementDocumentId);
        Compare("hsePlanDocumentId", x.HsePlanDocumentId, r.HsePlanDocumentId);
        Compare("siteHandoverRequired", x.SiteHandoverRequired, r.SiteHandoverRequired);
        Compare("methodStatementRequired", x.MethodStatementRequired, r.MethodStatementRequired);
        Compare("hsePlanRequired", x.HsePlanRequired, r.HsePlanRequired);
        return changes;
    }

    internal static string[] ValidateChange(ConstructionPreparation current, UpsertConstructionPreparationRequest r)
    {
        EnsureRequiredReferences(r);
        var changes = Diff(current, r);
        if (changes.Count == 0) throw Error("NO_CHANGE");
        if (changes.Any(x => x.After is false)) throw Error("REQUIREMENT_REMOVED");
        if (changes.Any(x => x.After is null) ||
            (!current.SiteHandoverRequired && r.SiteHandoverDocumentId == null) ||
            (r.MethodStatementRequired && r.MethodStatementDocumentId == null) ||
            (r.HsePlanRequired && r.HsePlanDocumentId == null))
            throw Error("DOCUMENT_EMPTIED");
        return changes.Select(x => x.Field).Where(field => field is "wbsBaselineReference" or
            "wbsBaselineDocumentId" or "budgetBaselineReference" or "budgetBaselineDocumentId").ToArray();
    }

    private async Task ValidateAsync(ConstructionPreparation current, UpsertConstructionPreparationRequest r,
        int? orderId, CancellationToken ct)
    {
        var projectId = current.OperationalProjectId;
        var fields = ValidateChange(current, r);
        await ValidatePreparationDocumentsAsync(db, projectId, r, ct);
        if (fields.Length > 0 && orderId == null) throw Error("VO_REQUIRED", fields);
        if (orderId is int id && !await BaselineVariationOrder.IsUsableAsync(db, projectId, id, ct))
            throw Error("VO_INVALID", fields);
    }

    private async Task<int?> ApproverAsync(int projectId, CancellationToken ct)
    {
        var pm = await db.OperationalProjects.Where(x => x.Id == projectId)
            .Select(x => x.ProjectManagerUserId).SingleAsync(ct);
        return pm is int id && await db.Users.AnyAsync(x => x.Id == id && x.IsActive, ct)
            && await permissions.HasAsync(id, View, ct) ? id : null;
    }

    public async Task<object> OptionsAsync(int projectId, int actor, CancellationToken ct)
    {
        var pm = await ApproverAsync(projectId, ct);
        return new
        {
            approver = pm is int id && id != actor ? await db.Users.Where(x => x.Id == id)
                .Select(x => x.FullName ?? x.Email).SingleAsync(ct) : null,
            variationOrders = await BaselineVariationOrder.OptionsAsync(db, projectId, ct)
        };
    }

    public async Task<object> ListAsync(int projectId, int actor, CancellationToken ct)
    {
        var rows = await db.ConstructionPreparationChanges.AsNoTracking().Include(x => x.BasePreparation)
            .Where(x => x.OperationalProjectId == projectId).OrderByDescending(x => x.Id).ToListAsync(ct);
        if (rows.Count == 0) return Array.Empty<object>();
        var pm = await ApproverAsync(projectId, ct);
        var ids = rows.SelectMany(x => new int?[] { x.ApproverUserId, x.SubmittedByUserId, x.DecidedByUserId })
            .OfType<int>().Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FullName ?? x.Email, ct);
        var orders = rows.Any(x => x.VariationOrderId != null)
            ? await BaselineVariationOrder.OptionsAsync(db, projectId, ct) : [];
        var comparisons = rows.ToDictionary(x => x.Id, x => Diff(x.BasePreparation, x.Proposal(), true));
        var documentIds = comparisons.Values.SelectMany(fields => fields)
            .SelectMany(field => new[] { field.Before, field.After }).OfType<long>().Distinct().ToList();
        // A delegate can review the evidence named here without access to the full document register.
        var files = await db.ProjectDocuments.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && documentIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.OriginalFileName, ct);
        object? Display(object? value) => value is long id ? files.GetValueOrDefault(id) : value;
        return rows.Select(x => new
        {
            x.Id,
            x.Status,
            x.Reason,
            x.SubmittedAt,
            x.DecisionNote,
            x.DecidedAt,
            baseVersion = x.BasePreparation.Version,
            submittedBy = names.GetValueOrDefault(x.SubmittedByUserId),
            approver = names.GetValueOrDefault(x.ApproverUserId),
            decidedBy = names.GetValueOrDefault(x.DecidedByUserId ?? 0),
            canDecide = x.Status == Change.Pending && ApprovalDecisionRules.CmBaselineApproverMayDecide(
                x.ApproverUserId, pm, x.SubmittedByUserId, actor),
            diff = comparisons[x.Id].Where(d => !Equals(d.Before, d.After))
                .Select(d => new Difference(d.Field, Display(d.Before), Display(d.After))),
            original = x.Status == Change.Approved
                ? comparisons[x.Id].ToDictionary(d => d.Field, d => Display(d.Before)) : null,
            x.VariationOrderId,
            variationOrder = orders.FirstOrDefault(o => o.Id == x.VariationOrderId),
            rowVersion = CrmConcurrency.Encode(x.RowVersion)
        }).ToList();
    }

    private async Task<ConstructionPreparation> CurrentAsync(int projectId, string? token, CancellationToken ct)
    {
        var current = await db.ConstructionPreparations.Where(x => x.OperationalProjectId == projectId)
            .OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        if (current?.Status != ConstructionPreparationStatus.InConstruction ||
            string.IsNullOrWhiteSpace(token) || CrmConcurrency.Encode(current.RowVersion) != token)
            throw Error("STALE");
        return current;
    }

    public async Task<object> SubmitAsync(int projectId, ConstructionPreparationChangeRequest request, int actor,
        bool preview, CancellationToken ct)
    {
        await using var tx = preview ? null : await RecordArchiving.BeginSerializableAsync(db, ct);
        if (await db.ConstructionPreparationChanges.AnyAsync(x =>
            x.OperationalProjectId == projectId && x.Status == Change.Pending, ct)) throw Error("EXISTS");
        var current = await CurrentAsync(projectId, request.Preparation.RowVersion, ct);
        var reason = request.Reason?.Trim();
        if (reason is not { Length: >= 3 and <= 500 }) throw Error("REASON_REQUIRED");
        var pm = await ApproverAsync(projectId, ct);
        if (pm == null || pm == actor) throw Error("APPROVER_MISSING");
        await ValidateAsync(current, request.Preparation, request.VariationOrderId, ct);
        var row = new Change
        {
            OperationalProjectId = projectId,
            BasePreparation = current,
            BasePreparationId = current.Id,
            Reason = reason,
            RequestJson = JsonSerializer.Serialize(request.Preparation),
            VariationOrderId = request.VariationOrderId,
            SubmittedByUserId = actor,
            ApproverUserId = pm.Value
        };
        var email = await mail.RenderAsync(row, ct);
        if (preview) return mail.Preview(row, email);
        mail.CheckPreview(row, email, request.PreviewToken);
        db.ConstructionPreparationChanges.Add(row);
        await db.SaveChangesAsync(ct);
        await mail.QueueRequestAsync(row, email, ct);
        await db.SaveChangesAsync(ct);
        if (tx != null) await tx.CommitAsync(ct);
        return Result(row);
    }

    private async Task<Change> PendingAsync(int projectId, int id, string token, CancellationToken ct)
    {
        var row = await db.ConstructionPreparationChanges.Include(x => x.BasePreparation)
            .SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        if (row?.Status != Change.Pending || CrmConcurrency.Encode(row.RowVersion) != token)
            throw Error("STALE");
        return row;
    }

    public async Task<object> DecideAsync(int projectId, int id, CmScheduleDecisionRequest request, int actor,
        int caller, CancellationToken ct)
    {
        await using var tx = await RecordArchiving.BeginSerializableAsync(db, ct);
        var row = await PendingAsync(projectId, id, request.RowVersion, ct);
        var pm = await ApproverAsync(projectId, ct);
        if (caller == row.SubmittedByUserId || !ApprovalDecisionRules.CmBaselineApproverMayDecide(
            row.ApproverUserId, pm, row.SubmittedByUserId, actor)) throw Error("INDEPENDENT_REVIEW");
        if (!request.Approve && string.IsNullOrWhiteSpace(request.Note)) throw Error("NOTE_REQUIRED");
        if (request.Approve)
        {
            var proposal = row.Proposal();
            var current = await CurrentAsync(projectId, proposal.RowVersion, ct);
            if (current.Id != row.BasePreparationId) throw Error("STALE");
            await ValidateAsync(current, proposal, row.VariationOrderId, ct);
            var next = new ConstructionPreparation
            {
                OperationalProjectId = projectId,
                Version = current.Version + 1,
                SupersedesPreparationId = current.Id,
                Status = ConstructionPreparationStatus.InConstruction,
                CreatedByUserId = row.SubmittedByUserId,
                StartedAt = current.StartedAt,
                StartedByUserId = current.StartedByUserId,
                PublishedAt = current.PublishedAt,
                PublishedByUserId = current.PublishedByUserId,
                ReadinessSnapshotJson = current.ReadinessSnapshotJson
            };
            Apply(next, proposal, caller);
            next.BudgetBaselineLocked = current.BudgetBaselineLocked;
            next.SiteHandoverComplete = current.SiteHandoverComplete;
            next.MethodStatementApproved = !next.MethodStatementRequired || next.MethodStatementDocumentId != null;
            next.HsePlanApproved = !next.HsePlanRequired || next.HsePlanDocumentId != null;
            current.Status = ConstructionPreparationStatus.Superseded;
            current.UpdatedAt = DateTime.UtcNow;
            current.UpdatedByUserId = caller;
            db.ConstructionPreparations.Add(next);
        }
        row.DecisionNote = request.Note?.Trim();
        row.Status = request.Approve ? Change.Approved : Change.Rejected;
        await FinishAsync(row, caller, ct);
        if (tx != null) await tx.CommitAsync(ct);
        return Result(row);
    }

    public async Task<object> WithdrawAsync(int projectId, int id, string token, int actor, CancellationToken ct)
    {
        var row = await PendingAsync(projectId, id, token, ct);
        row.Status = Change.Withdrawn;
        await FinishAsync(row, actor, ct);
        return Result(row);
    }

    private async Task FinishAsync(Change row, int caller, CancellationToken ct)
    {
        row.DecidedByUserId = caller;
        row.DecidedAt = DateTime.UtcNow;
        await mail.QueueResultAsync(row, caller, ct);
        await db.SaveChangesAsync(ct);
    }

    private static object Result(Change row) =>
        new { row.Id, row.Status, rowVersion = CrmConcurrency.Encode(row.RowVersion) };
}
