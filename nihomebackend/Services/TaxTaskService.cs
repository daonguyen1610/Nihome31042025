using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed record TaxTaskQuery(int? AssigneeUserId, string? Status, DateOnly? DueFrom, DateOnly? DueTo);

public interface ITaxTaskService
{
    Task<IReadOnlyList<TaxTaskRow>> ListAsync(TaxTaskQuery query, CancellationToken ct = default);
    Task<TaxTaskPeopleResponse> PeopleAsync(CancellationToken ct = default);
    Task<DepartmentWorkTaskResponse> CreateAsync(UpsertTaxTaskRequest request, int callerUserId, CancellationToken ct = default);
    Task<DepartmentWorkTaskResponse?> UpdateAsync(int taskId, UpsertTaxTaskRequest request, int callerUserId, CancellationToken ct = default);
    Task<bool> ArchiveAsync(int taskId, string? rowVersion, int callerUserId, CancellationToken ct = default);
}

/// <summary>
/// 007-finance FR-073, FR-074: tax work is ordinary internal work in one package. This service finds or adds that
/// package and fills the fields the tax form does not ask for; the work-package service keeps every task rule.
/// </summary>
public sealed class TaxTaskService(AppDbContext db, IDepartmentWorkPackageService packages,
    IPermissionService permissions) : ITaxTaskService
{
    public const string PackageName = "Công việc thuế";
    private const string CodePrefix = "TAX-";
    private const string ProgressPermission = "work.packages.progress";
    private const string VerifyPermission = "work.packages.verify";
    private const string ViewPermission = "work.packages.view";

    // shortcut: the whole list in one reply; add paging once the company keeps a few hundred tax tasks.
    public async Task<IReadOnlyList<TaxTaskRow>> ListAsync(TaxTaskQuery query, CancellationToken ct = default)
    {
        var tasks = TaxTasks().Where(task => task.Status != WorkTaskStatus.Disabled);
        if (query.AssigneeUserId is { } assigneeId)
            tasks = tasks.Where(task => task.AssigneeUserId == assigneeId);
        if (Enum.TryParse<WorkTaskStatus>(query.Status, true, out var status))
            tasks = tasks.Where(task => task.Status == status);
        if (query.DueFrom is { } from)
        {
            var start = Utc(from);
            tasks = tasks.Where(task => task.PlannedEnd >= start);
        }
        if (query.DueTo is { } to)
        {
            var end = Utc(to.AddDays(1));
            tasks = tasks.Where(task => task.PlannedEnd < end);
        }

        var rows = await tasks.Select(task => new
        {
            task.Id,
            task.WorkPackageId,
            task.WbsCode,
            task.Title,
            task.Description,
            task.AssigneeUserId,
            AssigneeName = task.AssigneeUser.FullName ?? task.AssigneeUser.Email,
            task.ApproverUserId,
            ApproverName = task.ApproverUser == null ? null : task.ApproverUser.FullName ?? task.ApproverUser.Email,
            task.PlannedEnd,
            task.Priority,
            task.Status,
            task.ProgressPercent,
            CcUserIds = task.CcUsers.Select(cc => cc.UserId).ToList(),
            task.RowVersion,
        }).ToListAsync(ct);
        var today = await DisplaySettings.TodayAsync(db, ct);
        var dueSoonDays = await SiteSettingsService.GetMyWorkDueSoonDaysAsync(db, ct);

        return rows.Select(row =>
            {
                var due = DateOnly.FromDateTime(row.PlannedEnd);
                var open = row.Status is WorkTaskStatus.Planned or WorkTaskStatus.InProgress;
                int? daysToDue = open ? due.DayNumber - today.DayNumber : null;
                return new TaxTaskRow(row.Id, row.WorkPackageId, row.WbsCode, row.Title, row.Description,
                    row.AssigneeUserId, row.AssigneeName, row.ApproverUserId, row.ApproverName, due,
                    row.Priority.ToString(), row.Status.ToString(), row.ProgressPercent,
                    daysToDue < 0, daysToDue >= 0 && daysToDue <= dueSoonDays, daysToDue,
                    row.CcUserIds, CrmConcurrency.Encode(row.RowVersion));
            })
            .OrderByDescending(row => row.IsOverdue).ThenBy(row => row.DueDate).ThenBy(row => row.Id)
            .ToList();
    }

    public async Task<TaxTaskPeopleResponse> PeopleAsync(CancellationToken ct = default)
    {
        var people = await db.Users.AsNoTracking().Where(user => user.IsActive)
            .Select(user => new TaxTaskPerson(user.Id, user.FullName ?? user.Email ?? string.Empty))
            .ToListAsync(ct);
        var viewers = await permissions.ActiveHoldersAsync(db, ViewPermission, ct);
        var assignees = await permissions.ActiveHoldersAsync(db, ProgressPermission, ct);
        var approvers = await permissions.ActiveHoldersAsync(db, VerifyPermission, ct);

        List<TaxTaskPerson> Holding(IReadOnlySet<int> holders) => people
            .Where(person => viewers.Contains(person.Id) && holders.Contains(person.Id))
            .OrderBy(person => person.Name, StringComparer.CurrentCulture).ToList();
        return new TaxTaskPeopleResponse(Holding(assignees), Holding(approvers), Holding(viewers));
    }

    public async Task<DepartmentWorkTaskResponse> CreateAsync(
        UpsertTaxTaskRequest request, int callerUserId, CancellationToken ct = default)
    {
        var groupId = await CheckPeopleAsync(request, ct);
        var packageId = await FindPackageIdAsync(ct) ?? await AddPackageAsync(groupId, callerUserId, ct);
        var due = Utc(request.DueDate!.Value);
        var today = Utc(await DisplaySettings.TodayAsync(db, ct));
        var codes = await db.DepartmentWorkTasks.AsNoTracking()
            .Where(task => task.WorkPackageId == packageId).Select(task => task.WbsCode).ToListAsync(ct);
        var upsert = ToWorkTask(request, groupId, NextCode(codes), due < today ? due : today, due);
        return await packages.AddTaskAsync(packageId, upsert, callerUserId, ct);
    }

    public async Task<DepartmentWorkTaskResponse?> UpdateAsync(
        int taskId, UpsertTaxTaskRequest request, int callerUserId, CancellationToken ct = default)
    {
        var existing = await TaxTasks().Where(task => task.Id == taskId)
            .Select(task => new { task.WorkPackageId, task.WbsCode, task.PlannedStart })
            .SingleOrDefaultAsync(ct);
        if (existing is null) return null;
        var groupId = await CheckPeopleAsync(request, ct);
        var due = Utc(request.DueDate!.Value);
        var start = existing.PlannedStart > due ? due : existing.PlannedStart;
        var upsert = ToWorkTask(request, groupId, existing.WbsCode, start, due);
        return await packages.UpdateTaskAsync(existing.WorkPackageId, taskId, upsert, callerUserId, ct);
    }

    public async Task<bool> ArchiveAsync(int taskId, string? rowVersion, int callerUserId, CancellationToken ct = default)
    {
        var packageId = await TaxTasks().Where(task => task.Id == taskId)
            .Select(task => (int?)task.WorkPackageId).SingleOrDefaultAsync(ct);
        return packageId is { } id && await packages.DisableTaskAsync(id, taskId, rowVersion, callerUserId, ct);
    }

    private IQueryable<DepartmentWorkTask> TaxTasks() =>
        db.DepartmentWorkTasks.AsNoTracking().Where(task => task.WorkPackage.Purpose == WorkPackagePurpose.Tax);

    /// <summary>Refuses people who could not open or act on a tax task, on every write path (007-finance FR-073).</summary>
    internal static async Task EnsurePeopleAsync(AppDbContext db, IPermissionService permissions,
        int assigneeUserId, int? approverUserId, IEnumerable<int> ccUserIds, CancellationToken ct)
    {
        var viewers = await permissions.ActiveHoldersAsync(db, ViewPermission, ct);
        if (!viewers.Contains(assigneeUserId) ||
            !(await permissions.ActiveHoldersAsync(db, ProgressPermission, ct)).Contains(assigneeUserId))
            throw new DepartmentWorkPackageOperationException(
                "Người làm chưa có quyền xem và cập nhật công việc. Hãy chọn người khác hoặc nhờ quản trị viên cấp quyền.",
                "TAX_ASSIGNEE_NO_ACCESS", "assigneeUserId");
        if (approverUserId is not { } approver || !viewers.Contains(approver) ||
            !(await permissions.ActiveHoldersAsync(db, VerifyPermission, ct)).Contains(approver))
            throw new DepartmentWorkPackageOperationException(
                "Người duyệt chưa có quyền xác nhận công việc. Hãy chọn người khác hoặc nhờ quản trị viên cấp quyền.",
                "TAX_APPROVER_NO_ACCESS", "approverUserId");
        if (ccUserIds.Any(id => !viewers.Contains(id)))
            throw new DepartmentWorkPackageOperationException(
                "Người nhận bản sao chưa có quyền xem công việc. Hãy chọn người khác hoặc nhờ quản trị viên cấp quyền.",
                "TAX_CC_NO_ACCESS", "ccUserIds");
    }

    /// <summary>Refuses people who could not act on the task; returns the department the task is stored under.</summary>
    private async Task<int> CheckPeopleAsync(UpsertTaxTaskRequest request, CancellationToken ct)
    {
        // Checked here too, so a refused request does not leave an empty tax package behind.
        await EnsurePeopleAsync(db, permissions, request.AssigneeUserId, request.ApproverUserId, request.CcUserIds, ct);
        return await packages.RoleGroupIdAsync(request.AssigneeUserId, ct)
            ?? throw new DepartmentWorkPackageOperationException(
                "Người làm chưa thuộc phòng ban nào. Hãy nhờ quản trị viên gán phòng ban cho người này.",
                "TAX_ASSIGNEE_NO_DEPARTMENT", "assigneeUserId");
    }

    private Task<int?> FindPackageIdAsync(CancellationToken ct) => db.DepartmentWorkPackages.AsNoTracking()
        .Where(package => package.Purpose == WorkPackagePurpose.Tax)
        .Select(package => (int?)package.Id).SingleOrDefaultAsync(ct);

    private async Task<int> AddPackageAsync(int groupId, int callerUserId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var package = new DepartmentWorkPackage
        {
            Code = await WorkPackageCode.NewAsync(db, ct),
            Kind = WorkPackageKind.Internal,
            Purpose = WorkPackagePurpose.Tax,
            Name = PackageName,
            DepartmentRoleGroupId = groupId,
            LeadUserId = callerUserId,
            // Progress and verification only work in an Active package.
            Status = WorkPackageStatus.Active,
            CreatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedAt = now,
            UpdatedByUserId = callerUserId,
        };
        db.DepartmentWorkPackages.Add(package);
        try
        {
            await db.SaveChangesAsync(ct);
            return package.Id;
        }
        catch (DbUpdateException)
        {
            // The unique index allows one tax package: another request added it first.
            db.ChangeTracker.Clear();
            if (await FindPackageIdAsync(ct) is { } existing) return existing;
            throw;
        }
    }

    private static UpsertDepartmentWorkTaskRequest ToWorkTask(
        UpsertTaxTaskRequest request, int groupId, string wbsCode, DateTime start, DateTime end) => new()
        {
            WbsCode = wbsCode,
            Title = request.Title,
            Description = request.Description,
            AssigneeUserId = request.AssigneeUserId,
            ApproverUserId = request.ApproverUserId,
            DepartmentRoleGroupId = groupId,
            PlannedStart = start,
            PlannedEnd = end,
            Priority = request.Priority,
            PriorityReason = request.PriorityReason,
            CcUserIds = request.CcUserIds,
            RowVersion = request.RowVersion,
        };

    private static string NextCode(IEnumerable<string> codes)
    {
        var last = codes
            .Select(code => code.StartsWith(CodePrefix, StringComparison.Ordinal) &&
                int.TryParse(code.AsSpan(CodePrefix.Length), out var number) ? number : 0)
            .DefaultIfEmpty(0).Max();
        return $"{CodePrefix}{last + 1}";
    }

    private static DateTime Utc(DateOnly date) => date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
}
