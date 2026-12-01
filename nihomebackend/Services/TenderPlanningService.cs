using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>
/// M-03 (NICON Góp ý lập trình v2) and QT-02: a new tender splits the bid preparation into
/// one "Kế hoạch đấu thầu" work package per responsible department, so nobody has to
/// remember to hand the work out.
/// </summary>
public interface ITenderPlanningService
{
    /// <summary>
    /// Creates the default tender-plan work packages of <paramref name="tenderId"/> as
    /// <paramref name="callerUserId"/> (the tender creator). A department without a single
    /// department head who may assign work, or that already has a package, is skipped and
    /// reported; the tender itself is never rolled back.
    /// </summary>
    Task<TenderAutoPlanResponse> CreateDefaultPlanAsync(int tenderId, int callerUserId, CancellationToken ct);
}

public sealed class TenderPlanningService(
    AppDbContext db,
    IDepartmentWorkPackageService workPackages,
    ILogger<TenderPlanningService> logger) : ITenderPlanningService
{
    /// <summary>QT-02 steps 1–4b: who prepares what for a bid.</summary>
    private static readonly (string GroupCode, string Name, string Description)[] DefaultPlan =
    [
        (RoleGroupCodes.Crm, "Hồ sơ năng lực, làm rõ HSMT và nộp thầu",
            "QT-02 bước 4b, 6: làm rõ hồ sơ mời thầu, hồ sơ năng lực và pháp lý dự thầu theo checklist, nộp thầu đúng hạn."),
        (RoleGroupCodes.Design, "Phương án thiết kế sơ bộ dự thầu",
            "QT-02 bước 2, 4b: phương án sơ bộ / concept và bản vẽ dự thầu."),
        (RoleGroupCodes.Construction, "BOQ dự thầu, dự toán, biện pháp và tiến độ",
            "QT-02 bước 4b: KS đấu thầu / QS văn phòng lập BOQ dự thầu, dự toán, biện pháp thi công và tiến độ."),
        (RoleGroupCodes.Procurement, "Hỏi giá NCC / thầu phụ hạng mục chính",
            "QT-02 bước 3 (PH-03): hỏi giá ít nhất 3 nhà cung cấp hoặc thầu phụ cho hạng mục chính."),
    ];

    public async Task<TenderAutoPlanResponse> CreateDefaultPlanAsync(int tenderId, int callerUserId, CancellationToken ct)
    {
        var tender = await db.Tenders.AsNoTracking()
            .Where(item => item.Id == tenderId)
            .Select(item => new
            {
                item.Id,
                item.Code,
                item.OperationalProjectId,
                item.SubmissionDeadline,
                item.Status,
                ProjectManagerUserId = item.OperationalProject != null ? item.OperationalProject.ProjectManagerUserId : null,
            })
            .SingleAsync(ct);
        if (tender.OperationalProjectId is null || tender.Status != TenderStatus.Preparing) return new([]);

        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var today = DisplaySettings.TodayIn(zone);
        // Same calendar day the work-package rule checks against the stored submission deadline.
        var deadlineDay = tender.SubmissionDeadline.Date;
        var start = DateTime.SpecifyKind(today, DateTimeKind.Utc);
        var end = DateTime.SpecifyKind(deadlineDay < today ? today : deadlineDay, DateTimeKind.Utc);

        var groupCodes = DefaultPlan.Select(item => item.GroupCode).ToList();
        var groups = await db.RoleGroups.AsNoTracking()
            .Where(group => group.IsActive && groupCodes.Contains(group.Code))
            .ToDictionaryAsync(group => group.Code, group => group.Id, ct);
        var existing = await db.DepartmentWorkPackages.AsNoTracking()
            .Where(item => item.SourceTenderId == tender.Id && item.Purpose == WorkPackagePurpose.TenderPlanning &&
                item.Status != WorkPackageStatus.Cancelled)
            .Select(item => item.DepartmentRoleGroupId).ToListAsync(ct);

        var results = new List<TenderAutoPlanDepartment>();
        foreach (var (groupCode, name, description) in DefaultPlan)
        {
            if (!groups.TryGetValue(groupCode, out var groupId))
            {
                results.Add(new(groupCode, null, "DepartmentInactive"));
                continue;
            }
            if (existing.Contains(groupId))
            {
                results.Add(new(groupCode, null, "AlreadyPlanned"));
                continue;
            }
            var leadUserId = await DepartmentHeadAsync(groupId, tender.ProjectManagerUserId, ct);
            if (leadUserId is null)
            {
                results.Add(new(groupCode, null, "NoDepartmentHead"));
                continue;
            }
            try
            {
                var created = await workPackages.CreateAsync(new CreateDepartmentWorkPackageRequest
                {
                    Kind = nameof(WorkPackageKind.Project),
                    Purpose = nameof(WorkPackagePurpose.TenderPlanning),
                    Name = $"{name} - {tender.Code}",
                    Description = description,
                    OperationalProjectId = tender.OperationalProjectId,
                    SourceTenderId = tender.Id,
                    DepartmentRoleGroupId = groupId,
                    LeadUserId = leadUserId.Value,
                    PlannedStart = start,
                    PlannedEnd = end,
                }, callerUserId, ct);
                results.Add(new(groupCode, created.Id, null));
            }
            catch (DepartmentWorkPackageOperationException exception)
            {
                logger.LogWarning("Tender {TenderId} auto plan skipped {Group}: {Reason}", tender.Id, groupCode, exception.Message);
                results.Add(new(groupCode, null, "Rejected"));
            }
        }
        logger.LogInformation("Tender {TenderId} auto plan created {Created} of {Total} department packages.",
            tender.Id, results.Count(item => item.WorkPackageId.HasValue), results.Count);
        return new(results);
    }

    /// <summary>
    /// The department head who hands out the work, among active members of the department who may
    /// assign work packages: the single department manager; else the project manager of the tender's project
    /// when they belong to the department (QT-02: bid BOQ and estimate are prepared under the PM);
    /// else the only such person. Never a guess between several.
    /// </summary>
    private async Task<int?> DepartmentHeadAsync(int groupId, int? projectManagerUserId, CancellationToken ct)
    {
        var candidates = await db.Users.AsNoTracking()
            .Where(user => user.IsActive && user.DepartmentRoleGroupId == groupId &&
                user.RoleEntity != null && user.RoleEntity.IsActive &&
                user.RoleEntity.RolePermissions.Any(rolePermission =>
                    (rolePermission.RoleGroupId == null || rolePermission.RoleGroupId == user.DepartmentRoleGroupId) && rolePermission.Permission.IsActive &&
                    rolePermission.Permission.Module == "work.packages" && rolePermission.Permission.Action == "assign"))
            .OrderBy(user => user.Id)
            .Select(user => new { user.Id, RoleCode = user.RoleEntity!.Code })
            .ToListAsync(ct);
        var managers = candidates.Where(user => user.RoleCode.EndsWith("_MANAGER", StringComparison.Ordinal)).ToList();
        if (managers.Count == 1) return managers[0].Id;
        if (managers.Count == 0 && candidates.Any(user => user.Id == projectManagerUserId)) return projectManagerUserId;
        return managers.Count == 0 && candidates.Count == 1 ? candidates[0].Id : null;
    }
}
