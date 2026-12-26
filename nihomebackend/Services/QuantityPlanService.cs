using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public interface IQuantityPlanService
{
    Task<QuantityPlanResponse?> GetAsync(int projectId, int? contractId, int? versionId, int userId, CancellationToken ct);
    Task<QuantityPlanVersionResponse?> SaveDraftAsync(int projectId, SaveQuantityPlanRequest request, int userId, CancellationToken ct);
    Task<ProjectScheduleEmailPreviewResponse?> PreviewEmailAsync(int projectId, int id, int userId, CancellationToken ct);
    Task<QuantityPlanVersionResponse?> SubmitAsync(int projectId, int id, string rowVersion, string? reason, string? previewToken,
        int userId, CancellationToken ct);
    Task<QuantityPlanVersionResponse?> WithdrawAsync(int projectId, int id, string rowVersion, int userId, CancellationToken ct);
    Task<QuantityPlanVersionResponse?> DiscardAsync(int projectId, int id, string rowVersion, int userId, CancellationToken ct);
    Task<QuantityPlanVersionResponse?> DecideAsync(int projectId, int id, QuantityPlanDecisionRequest request,
        int actorUserId, int callerUserId, CancellationToken ct);
}

public sealed class QuantityPlanService(AppDbContext db, IBoqComparisonService comparison, IPermissionService permissions,
    PendingApprovalService pending, QuantityPlanNotifier mail) : IQuantityPlanService
{
    private const string ApprovePermission = "construction.qs.plan.approve";

    internal static string Link(int projectId, int contractId) =>
        $"/admin/construction/cm/commercial?tab=qs&projectId={projectId}&view=plan" +
        (contractId == 0 ? "" : $"&boqContractId={contractId}");

    private async Task<DateOnly> CurrentMonthAsync(CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        return new DateOnly(today.Year, today.Month, 1);
    }

    private static ConstructionQuantityPlan? Open(IEnumerable<ConstructionQuantityPlan> plans) =>
        plans.Where(x => x.Status is QuantityPlanStatus.Draft or QuantityPlanStatus.PendingApproval)
            .OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Id).FirstOrDefault();

    private static List<ConstructionQuantityPlan> History(IEnumerable<ConstructionQuantityPlan> plans) =>
        plans.Where(x => x.Status == QuantityPlanStatus.Published)
            .OrderByDescending(x => x.PublishedAt).ThenByDescending(x => x.Id).ToList();

    private async Task<List<ConstructionQuantityPlan>> VersionsAsync(int projectId, BoqPlanScope scope, CancellationToken ct)
    {
        var versions = await db.ConstructionQuantityPlans.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId).ToListAsync(ct);
        return versions.Where(x => scope.Owns(x.ContractId)).ToList();
    }

    private Task<List<ConstructionQuantityPlanLine>> CellsAsync(int id, CancellationToken ct) =>
        db.ConstructionQuantityPlanLines.AsNoTracking().Where(x => x.ConstructionQuantityPlanId == id)
            .OrderBy(x => x.Month).ThenBy(x => x.ItemCode).ThenBy(x => x.Unit).ToListAsync(ct);

    public async Task<QuantityPlanResponse?> GetAsync(int projectId, int? contractId, int? versionId, int userId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == projectId, ct);
        if (project == null) return null;
        var scope = await comparison.PlanScopeAsync(projectId, contractId, false, ct);
        var versions = await VersionsAsync(projectId, scope, ct);
        var history = History(versions);
        var published = versionId == null ? history.FirstOrDefault() : history.Find(x => x.Id == versionId);
        if (versionId != null && published == null) return null;
        var manager = project.ProjectManagerUserId;
        var manage = await permissions.HasAsync(userId, "construction.qs.plan.manage", ct);
        var approve = await permissions.HasAsync(userId, ApprovePermission, ct);
        var open = manage || approve ? Open(versions) : null;
        var canDecide = false;
        if (approve && open?.Status == QuantityPlanStatus.PendingApproval)
        {
            canDecide = ApprovalDecisionRules.QuantityPlanApproverMayDecide(manager, QuantityPlanRules.Editors(open),
                open.SubmittedByUserId, userId) || (await pending.OnBehalfAsync(userId, [PendingApprovalSources.QuantityPlan], null, ct))
                    .Any(x => x.Entry.Key == open.Id);
        }
        var names = await NamesAsync(versions, manager, ct);
        var historyItems = history.Select(x => Version(x, scope, names, manager, false)).ToList();
        if (published != null) published.Lines = await CellsAsync(published.Id, ct);
        if (open != null) open.Lines = await CellsAsync(open.Id, ct);
        return new(scope.ContractId, manage && manager != userId, manager == userId,
            history.Count == 0 ? null : QuantityPlanRules.Month(await CurrentMonthAsync(ct)),
            names.GetValueOrDefault(manager ?? 0),
            published == null ? null : Version(published, scope, names, manager, false),
            open == null ? null : Version(open, scope, names, manager, canDecide), historyItems, IsClosed(project));
    }

    private Task<Dictionary<int, string>> NamesAsync(IEnumerable<ConstructionQuantityPlan> plans, int? manager, CancellationToken ct)
    {
        var ids = plans.SelectMany(x => new[] { x.SubmittedByUserId, x.DecidedByUserId }).Append(manager)
            .OfType<int>().Distinct().ToList();
        return db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.FullName ?? x.Email, ct);
    }

    private static QuantityPlanVersionResponse Version(ConstructionQuantityPlan plan, BoqPlanScope scope,
        IReadOnlyDictionary<int, string> names, int? manager, bool canDecide)
    {
        var approver = plan.Status == QuantityPlanStatus.Published ? plan.DecidedByUserId : manager;
        var unmatched = 0;
        if (plan.Lines.Count != 0)
        {
            var keys = scope.Lines.Select(x => BoqComparisonMath.Key(x.ItemCode, x.Unit)).ToHashSet();
            unmatched = plan.Lines.Count(x => !keys.Contains(BoqComparisonMath.Key(x.ItemCode, x.Unit)));
        }
        return new(plan.Id, plan.Version, plan.Status.ToString(), plan.Reason, plan.DecisionNote,
            names.GetValueOrDefault(plan.SubmittedByUserId ?? 0), names.GetValueOrDefault(approver ?? 0),
            plan.SubmittedAt, plan.PublishedAt, CrmConcurrency.Encode(plan.RowVersion), canDecide,
            unmatched, plan.Lines.Select(x => new QuantityPlanCell(x.ItemCode, x.Unit, QuantityPlanRules.Month(x.Month), x.Quantity)).ToList());
    }

    public Task<QuantityPlanVersionResponse?> SaveDraftAsync(int projectId, SaveQuantityPlanRequest request, int userId, CancellationToken ct) =>
        WriteAsync(projectId, null, request.ContractId, request.RowVersion, QuantityPlanStatus.Draft, userId, ct, async edit =>
        {
            RequireActive(edit);
            var current = await CurrentMonthAsync(ct);
            var before = RestoreLocked(edit, current);
            QuantityPlanRules.ApplyEntries(edit.Plan.Lines, edit.Scope.Lines, request.Entries, current, before);
            var editors = QuantityPlanRules.Editors(edit.Plan);
            editors.Add(userId);
            edit.Plan.EditorUserIds = string.Join(",", editors.Order());
        });

    public async Task<ProjectScheduleEmailPreviewResponse?> PreviewEmailAsync(int projectId, int id, int userId, CancellationToken ct)
    {
        var plan = await db.ConstructionQuantityPlans.AsNoTracking().Include(x => x.OperationalProject)
            .SingleOrDefaultAsync(x => x.Id == id && x.OperationalProjectId == projectId, ct);
        if (plan == null) return null;
        if (plan.Status != QuantityPlanStatus.Draft) throw InvalidState();
        var pm = await ApproverAsync(plan.OperationalProject, plan, userId, ct);
        return await mail.PreviewAsync(plan.OperationalProject, plan, pm, userId, ct);
    }

    private async Task<int> ApproverAsync(OperationalProject project, ConstructionQuantityPlan plan, int sender, CancellationToken ct)
    {
        if (project.ProjectManagerUserId is not int pm || !await MayApproveAsync(permissions, pm, ct)) throw ApproverRequired();
        if (pm == sender || !ApprovalDecisionRules.QuantityPlanApproverMayDecide(pm, QuantityPlanRules.Editors(plan),
                plan.SubmittedByUserId, pm)) throw SelfApproval();
        return pm;
    }

    public Task<QuantityPlanVersionResponse?> SubmitAsync(int projectId, int id, string rowVersion, string? reason, string? previewToken,
        int userId, CancellationToken ct) =>
        WriteAsync(projectId, id, null, rowVersion, QuantityPlanStatus.Draft, userId, ct, async edit =>
        {
            RequireActive(edit);
            var plan = edit.Plan;
            if (reason?.Trim() is not { Length: >= 3 and <= 500 } text)
                throw new ConstructionOperationException("Nhập lý do từ 3 đến 500 ký tự.", "QUANTITY_PLAN_REASON_REQUIRED");
            plan.LockedBeforeMonth = RestoreLocked(edit, await CurrentMonthAsync(ct));
            if (edit.Published == null && plan.Lines.Count == 0)
                throw new ConstructionOperationException("Nhập ít nhất một khối lượng lớn hơn 0.", "QUANTITY_PLAN_EMPTY");
            if (edit.Published != null && QuantityPlanRules.Same(edit.Published.Lines, plan.Lines))
                throw new ConstructionOperationException("Kế hoạch chưa thay đổi so với bản đã công bố.", "QUANTITY_PLAN_UNCHANGED");
            CheckBoq(edit);
            var pm = await ApproverAsync(edit.Project, plan, userId, ct);
            await mail.QueueAsync(edit.Project, plan, pm, userId, previewToken, ct);
            // Retain earlier submitters when another person resubmits the same draft.
            if (plan.SubmittedByUserId is int previous && previous != userId)
                plan.EditorUserIds = string.Join(",", QuantityPlanRules.Editors(plan).Append(previous).Distinct().Order());
            plan.Status = QuantityPlanStatus.PendingApproval;
            plan.Reason = text;
            plan.SubmittedByUserId = userId;
            plan.SubmittedAt = DateTime.UtcNow;
            plan.DecisionNote = null;
            plan.DecidedByUserId = null;
            Notify(edit, pm, "construction.qs.plan.notice.approval");
        });

    public Task<QuantityPlanVersionResponse?> WithdrawAsync(int projectId, int id, string rowVersion, int userId, CancellationToken ct) =>
        WriteAsync(projectId, id, null, rowVersion, QuantityPlanStatus.PendingApproval, userId, ct, async edit =>
        {
            await mail.QueueWithdrawnAsync(edit.Project, edit.Plan, userId, ct);
            edit.Plan.Status = QuantityPlanStatus.Draft;
        });

    public Task<QuantityPlanVersionResponse?> DiscardAsync(int projectId, int id, string rowVersion, int userId, CancellationToken ct) =>
        WriteAsync(projectId, id, null, rowVersion, QuantityPlanStatus.Draft, userId, ct, edit =>
        {
            edit.Plan.Status = QuantityPlanStatus.Discarded;
            return Task.CompletedTask;
        });

    public Task<QuantityPlanVersionResponse?> DecideAsync(int projectId, int id, QuantityPlanDecisionRequest request,
        int actorUserId, int callerUserId, CancellationToken ct) =>
        WriteAsync(projectId, id, null, request.RowVersion, QuantityPlanStatus.PendingApproval, null, ct, async edit =>
        {
            var plan = edit.Plan;
            var editors = QuantityPlanRules.Editors(plan);
            if (!ApprovalDecisionRules.QuantityPlanApproverMayDecide(edit.Project.ProjectManagerUserId, editors,
                    plan.SubmittedByUserId, actorUserId) || editors.Contains(callerUserId) || callerUserId == plan.SubmittedByUserId)
                throw SelfApproval();
            if (!await MayApproveAsync(permissions, actorUserId, ct)) throw ApproverRequired();
            var note = request.Note?.Trim();
            if (note?.Length > 500 || !request.Approve && note is not { Length: >= 3 })
                throw new ConstructionOperationException("Nhập ghi chú trả lại từ 3 đến 500 ký tự.", "QUANTITY_PLAN_NOTE_REQUIRED");
            if (request.Approve)
            {
                RequireActive(edit);
                if (QuantityPlanRules.LockedChanges(edit.Published?.Lines ?? [], plan.Lines, plan.LockedBeforeMonth) is { } month)
                    throw QuantityPlanRules.Locked(month);
                CheckBoq(edit);
                plan.Status = QuantityPlanStatus.Published;
                plan.PublishedAt = DateTime.UtcNow;
            }
            else plan.Status = QuantityPlanStatus.Draft;
            plan.DecisionNote = note;
            plan.DecidedByUserId = actorUserId;
            await mail.QueueResultAsync(edit.Project, plan, request.Approve, actorUserId, callerUserId, ct);
            if (plan.SubmittedByUserId is int recipient)
                Notify(edit, recipient, request.Approve ? "construction.qs.plan.notice.published" : "construction.qs.plan.notice.returned");
        });

    internal static async Task<bool> MayApproveAsync(IPermissionService permissions, int userId, CancellationToken ct) =>
        await permissions.HasAsync(userId, "construction.qs.view", ct) && await permissions.HasAsync(userId, ApprovePermission, ct);

    private static ConstructionOperationException InvalidState() =>
        new("Kế hoạch đã đổi trạng thái. Hãy tải lại.", "QUANTITY_PLAN_STATE_INVALID");

    private static ConstructionOperationException ApproverRequired() =>
        new("Dự án cần PM đang hoạt động có quyền xem QS và duyệt kế hoạch.", "QUANTITY_PLAN_APPROVER_REQUIRED");

    private static ConstructionOperationException SelfApproval() =>
        new("Chỉ PM của dự án hoặc người được ủy quyền chưa lập hay gửi bản này mới được duyệt.", "QUANTITY_PLAN_SELF_APPROVAL");

    private sealed record Edit(OperationalProject Project, BoqPlanScope Scope, ConstructionQuantityPlan Plan,
        ConstructionQuantityPlan? Published);

    private static bool IsClosed(OperationalProject project) =>
        project.Status is OperationalProjectStatus.Completed or OperationalProjectStatus.Cancelled;

    private static void RequireActive(Edit edit)
    {
        if (IsClosed(edit.Project))
            throw new ConstructionOperationException("Dự án đã hoàn thành hoặc đã hủy.", "QUANTITY_PLAN_PROJECT_CLOSED");
        if (edit.Scope.Lines.Count == 0)
            throw new ConstructionOperationException("Dự án chưa có BOQ hợp đồng.", "QUANTITY_PLAN_NO_BOQ");
    }

    private static DateOnly? RestoreLocked(Edit edit, DateOnly current)
    {
        if (edit.Published == null) return null;
        QuantityPlanRules.Restore(edit.Plan.Lines, edit.Published.Lines, current);
        return current;
    }

    private static void CheckBoq(Edit edit)
    {
        if (QuantityPlanRules.OverBoq(edit.Scope.Lines, edit.Plan.Lines, edit.Plan.LockedBeforeMonth) is { } excess)
            throw new ConstructionOperationException("Tổng kế hoạch vượt khối lượng BOQ hiện hành. Phần chưa làm ở tháng đã khóa " +
                "đã hiện là chậm, không lập lại vào tháng sau. Khối lượng phát sinh cần VO.", "QUANTITY_PLAN_OVER_BOQ",
                new Dictionary<string, object>
                {
                    ["itemCode"] = excess.Row.ItemCode,
                    ["unit"] = excess.Row.Unit,
                    ["total"] = excess.Total.ToString("#,##0.######", CultureInfo.InvariantCulture),
                    ["current"] = excess.Row.Current.ToString("#,##0.######", CultureInfo.InvariantCulture),
                });
    }

    private void Notify(Edit edit, int recipient, string title) => db.Notifications.Add(new Notification
    {
        UserId = recipient,
        Module = "construction.qs",
        Title = title,
        Body = $"{edit.Project.Code} · v{edit.Plan.Version}",
        LinkUrl = Link(edit.Project.Id, edit.Scope.ContractId),
        RefEntityType = nameof(OperationalProject),
        RefEntityId = edit.Project.Id,
    });

    private async Task<QuantityPlanVersionResponse?> WriteAsync(int projectId, int? id, int? contractId, string? token,
        QuantityPlanStatus expected, int? author, CancellationToken ct, Func<Edit, Task> change)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var project = await db.OperationalProjects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == projectId, ct);
        if (project == null) return null;
        if (id != null)
        {
            contractId = await db.ConstructionQuantityPlans.Where(x => x.OperationalProjectId == projectId && x.Id == id)
                .Select(x => (int?)x.ContractId).SingleOrDefaultAsync(ct);
            if (contractId == null) return null;
        }
        if (author != null && author == project.ProjectManagerUserId)
            throw new ConstructionOperationException("PM duyệt kế hoạch nên không được lập hoặc rút bản này.", "QUANTITY_PLAN_PM_CANNOT_AUTHOR");

        var scope = await comparison.PlanScopeAsync(projectId, contractId, id != null, ct);
        var versions = await VersionsAsync(projectId, scope, ct);
        var open = Open(versions);
        if ((id != null && open?.Id != id) || (open != null && open.Status != expected))
            throw InvalidState();
        if ((open == null) != string.IsNullOrWhiteSpace(token))
            throw new CrmConcurrencyException("Kế hoạch đã thay đổi. Hãy tải lại trước khi lưu.");

        var published = History(versions).FirstOrDefault();
        if (published != null) published.Lines = await CellsAsync(published.Id, ct);
        ConstructionQuantityPlan plan;
        if (open == null)
        {
            plan = new ConstructionQuantityPlan
            {
                OperationalProjectId = projectId,
                ContractId = scope.ContractId,
                Version = versions.Select(x => x.Version).DefaultIfEmpty().Max() + 1,
                CreatedByUserId = author!.Value,
            };
            if (published != null) QuantityPlanRules.Restore(plan.Lines, published.Lines, DateOnly.MaxValue);
        }
        else
        {
            plan = await db.ConstructionQuantityPlans.Include(x => x.Lines).SingleAsync(x => x.Id == open.Id, ct);
            CrmConcurrency.EnsureMatches(plan.RowVersion, token);
            CrmConcurrency.Apply(db, plan, token);
        }
        await change(new Edit(project, scope, plan, published));
        if (open == null) db.ConstructionQuantityPlans.Add(plan);
        plan.UpdatedAt = DateTime.UtcNow;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        var names = await NamesAsync([plan], project.ProjectManagerUserId, ct);
        if (transaction != null) await transaction.CommitAsync(ct);
        return Version(plan, scope, names, project.ProjectManagerUserId, false);
    }
}
