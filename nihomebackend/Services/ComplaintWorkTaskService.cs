using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
namespace NihomeBackend.Services;

/// <summary>What one complaint step hands to a person: who does it, who confirms it and by when.</summary>
public sealed record ComplaintTaskPlan(
    ProjectComplaint Complaint, ComplaintTaskStep Step, int AssigneeUserId, int? ApproverUserId, DateOnly DueOn,
    string Title, string? Description);

public interface IComplaintWorkTaskService
{
    /// <summary>
    /// Adds or updates the work task of a complaint step (CV-01, so it shows in My work). The caller saves it
    /// with the ticket change, so a failure leaves both unchanged.
    /// </summary>
    Task<DepartmentWorkTask> UpsertAsync(ComplaintTaskPlan plan, int callerUserId, CancellationToken ct);
    /// <summary>Marks the open task of a step as completed, when there is one.</summary>
    Task CompleteAsync(int complaintId, ComplaintTaskStep step, CancellationToken ct);
    /// <summary>Cancels the open task of a step, when there is one (the handler chose another way to resolve).</summary>
    Task CancelOpenAsync(int complaintId, ComplaintTaskStep step, CancellationToken ct);
    /// <summary>The person who gave the open task of a step: a new handler takes over that role.</summary>
    Task ChangeGiverAsync(int complaintId, ComplaintTaskStep step, int giverUserId, CancellationToken ct);
    /// <summary>True when the open task of a step is already held by this person.</summary>
    Task<bool> IsOpenWithAsync(int complaintId, ComplaintTaskStep step, int assigneeUserId, CancellationToken ct);
    /// <summary>Active project team members, and the handler, who may be given a task of this ticket.</summary>
    Task<IReadOnlyList<ComplaintHandlerOption>> PeopleAsync(int operationalProjectId, int handlerUserId, CancellationToken ct);
    Task<IReadOnlyDictionary<int, IReadOnlyList<ComplaintTaskResponse>>> ListAsync(
        IReadOnlyCollection<int> complaintIds, CancellationToken ct);
}

/// <summary>
/// QT-07 bước 2 and QT-12: the fix plan and the improvement of a complaint are work tasks (CV-01) of one
/// package per project, so the people who do them find them in My work. Nobody is bound by department: the
/// package takes the department group of the handler and each task that of its own assignee.
/// </summary>
public sealed class ComplaintWorkTaskService(AppDbContext db) : IComplaintWorkTaskService
{
    public const string PackageName = "Xử lý khiếu nại và bảo hành";
    private static readonly WorkTaskStatus[] FinishedStatuses =
        [WorkTaskStatus.Completed, WorkTaskStatus.Verified, WorkTaskStatus.Cancelled, WorkTaskStatus.Disabled];

    public async Task<DepartmentWorkTask> UpsertAsync(ComplaintTaskPlan plan, int callerUserId, CancellationToken ct)
    {
        var complaint = plan.Complaint;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var due = AsUtcDate(plan.DueOn);
        var start = plan.DueOn < today ? due : AsUtcDate(today);
        var now = DateTime.UtcNow;
        var assignee = await db.Users.AsNoTracking().Where(x => x.Id == plan.AssigneeUserId)
            .Select(x => new { x.DepartmentRoleGroupId }).SingleAsync(ct);

        // A fix plan may start a new round after a finished one; the improvement is one task for the ticket's life.
        var task = await db.DepartmentWorkTasks.FirstOrDefaultAsync(x => x.SourceComplaintId == complaint.Id
            && x.SourceComplaintStep == plan.Step
            && (plan.Step == ComplaintTaskStep.Improvement || !FinishedStatuses.Contains(x.Status)), ct);
        if (task is not null)
        {
            if (FinishedStatuses.Contains(task.Status)) return task;
            task.Title = plan.Title;
            task.Description = plan.Description;
            task.AssigneeUserId = plan.AssigneeUserId;
            task.DepartmentRoleGroupId = assignee.DepartmentRoleGroupId ?? task.DepartmentRoleGroupId;
            task.ApproverUserId = plan.ApproverUserId;
            task.PlannedStart = start < task.PlannedStart ? start : task.PlannedStart;
            task.PlannedEnd = due;
            if (task.PlannedStart > due) task.PlannedStart = due;
            task.UpdatedAt = now;
            task.UpdatedByUserId = callerUserId;
            return task;
        }

        var package = await FindOrAddPackageAsync(complaint, callerUserId, now, ct);
        var order = package.Id == 0 ? 0 : await NextOrderAsync(package.Id, ct);
        task = new DepartmentWorkTask
        {
            WorkPackage = package,
            WbsCode = $"K-{order:00}",
            Title = plan.Title,
            Description = plan.Description,
            DepartmentRoleGroupId = assignee.DepartmentRoleGroupId ?? package.DepartmentRoleGroupId,
            AssigneeUserId = plan.AssigneeUserId,
            ApproverUserId = plan.ApproverUserId,
            SourceComplaintId = complaint.Id,
            SourceComplaintStep = plan.Step,
            PlannedStart = start,
            PlannedEnd = due,
            CreatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedAt = now,
            UpdatedByUserId = callerUserId,
        };
        db.DepartmentWorkTasks.Add(task);
        return task;
    }

    public async Task CompleteAsync(int complaintId, ComplaintTaskStep step, CancellationToken ct)
    {
        var task = await FindOpenAsync(complaintId, step, ct);
        if (task is null) return;
        var now = DateTime.UtcNow;
        task.Status = WorkTaskStatus.Completed;
        task.ProgressPercent = 100;
        task.ActualStart ??= now;
        task.CompletedAt = now;
        task.UpdatedAt = now;
    }

    public async Task CancelOpenAsync(int complaintId, ComplaintTaskStep step, CancellationToken ct)
    {
        var task = await FindOpenAsync(complaintId, step, ct);
        if (task is null) return;
        task.Status = WorkTaskStatus.Cancelled;
        task.UpdatedAt = DateTime.UtcNow;
    }

    public async Task ChangeGiverAsync(int complaintId, ComplaintTaskStep step, int giverUserId, CancellationToken ct)
    {
        var task = await FindOpenAsync(complaintId, step, ct);
        if (task is null) return;
        task.ApproverUserId = task.AssigneeUserId == giverUserId ? null : giverUserId;
        task.UpdatedAt = DateTime.UtcNow;
    }

    public Task<bool> IsOpenWithAsync(int complaintId, ComplaintTaskStep step, int assigneeUserId, CancellationToken ct) =>
        db.DepartmentWorkTasks.AsNoTracking().AnyAsync(x => x.SourceComplaintId == complaintId
            && x.SourceComplaintStep == step && x.AssigneeUserId == assigneeUserId && !FinishedStatuses.Contains(x.Status), ct);

    public async Task<IReadOnlyList<ComplaintHandlerOption>> PeopleAsync(
        int operationalProjectId, int handlerUserId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var ids = await db.OperationalProjectMembers.AsNoTracking()
            .Where(x => x.OperationalProjectId == operationalProjectId && x.DesignProjectId == null && x.StartedAt <= now
                && (x.EndedAt == null || x.EndedAt > now))
            .Select(x => x.UserId).ToListAsync(ct);
        ids.Add(handlerUserId);
        return await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id) && x.IsActive)
            .OrderBy(x => x.FullName ?? x.PhoneNumber)
            .Select(x => new ComplaintHandlerOption(x.Id, x.FullName ?? x.PhoneNumber)).ToListAsync(ct);
    }

    public async Task<IReadOnlyDictionary<int, IReadOnlyList<ComplaintTaskResponse>>> ListAsync(
        IReadOnlyCollection<int> complaintIds, CancellationToken ct)
    {
        var rows = await db.DepartmentWorkTasks.AsNoTracking()
            .Where(x => x.SourceComplaintId != null && complaintIds.Contains(x.SourceComplaintId.Value))
            .OrderBy(x => x.Id)
            .Select(x => new
            {
                ComplaintId = x.SourceComplaintId!.Value,
                Task = new ComplaintTaskResponse(x.SourceComplaintStep!.Value.ToString(), x.Id, x.WorkPackageId, x.Title,
                    x.AssigneeUser.FullName ?? x.AssigneeUser.PhoneNumber, x.PlannedEnd, x.Status.ToString()),
            }).ToListAsync(ct);
        return rows.GroupBy(x => x.ComplaintId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<ComplaintTaskResponse>)g.Select(x => x.Task).ToList());
    }

    private Task<DepartmentWorkTask?> FindOpenAsync(int complaintId, ComplaintTaskStep step, CancellationToken ct) =>
        db.DepartmentWorkTasks.FirstOrDefaultAsync(x => x.SourceComplaintId == complaintId
            && x.SourceComplaintStep == step && !FinishedStatuses.Contains(x.Status), ct);

    /// <summary>The next K-number is one above the highest in the package, so a purged task never frees a code to reuse.</summary>
    private async Task<int> NextOrderAsync(int packageId, CancellationToken ct)
    {
        var codes = await db.DepartmentWorkTasks.AsNoTracking()
            .Where(x => x.WorkPackageId == packageId && x.WbsCode.StartsWith("K-")).Select(x => x.WbsCode).ToListAsync(ct);
        return codes.Select(code => int.TryParse(code.AsSpan(2), out var n) ? n : 0).DefaultIfEmpty().Max() + 1;
    }

    /// <summary>One active package per project; its lead is the handler who first handed out a task.</summary>
    private async Task<DepartmentWorkPackage> FindOrAddPackageAsync(
        ProjectComplaint complaint, int callerUserId, DateTime now, CancellationToken ct)
    {
        var package = await db.DepartmentWorkPackages.FirstOrDefaultAsync(x =>
            x.OperationalProjectId == complaint.OperationalProjectId && x.Kind == WorkPackageKind.Project &&
            x.Purpose == WorkPackagePurpose.General && x.Name == PackageName && x.Status == WorkPackageStatus.Active, ct);
        if (package is not null) return package;
        var leadId = complaint.AssigneeUserId ?? callerUserId;
        var groupId = await db.Users.AsNoTracking().Where(x => x.Id == leadId).Select(x => x.DepartmentRoleGroupId).SingleAsync(ct)
            ?? throw new ProjectComplaintException("COMPLAINT_TASK_NO_GROUP",
                "Người xử lý chưa thuộc nhóm phòng ban nào nên chưa lập được công việc. Nhờ quản trị viên gán nhóm phòng ban cho người này.");
        package = new DepartmentWorkPackage
        {
            Code = $"WP-{now:yyyy}-{Guid.NewGuid():N}"[..20].ToUpperInvariant(),
            Kind = WorkPackageKind.Project,
            Purpose = WorkPackagePurpose.General,
            Name = PackageName,
            OperationalProjectId = complaint.OperationalProjectId,
            DepartmentRoleGroupId = groupId,
            LeadUserId = leadId,
            // Progress and verification only work in an Active package.
            Status = WorkPackageStatus.Active,
            CreatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedAt = now,
            UpdatedByUserId = callerUserId,
        };
        db.DepartmentWorkPackages.Add(package);
        return package;
    }

    private static DateTime AsUtcDate(DateOnly date) => DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
}
