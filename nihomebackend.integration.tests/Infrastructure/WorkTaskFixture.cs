using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>
/// A work task already in a given state, for tests whose subject is something other than
/// creating the task. The people are the seeded business actors: the Trưởng bộ phận Thiết kế
/// assigns, the KTS (ARCHITECT) does the work.
/// </summary>
public static class WorkTaskFixture
{
    public const string AssignerRole = "DEPT_HEAD:DESIGN";
    public const string AssigneeRole = "ARCHITECT";

    public static async Task<(int PackageId, int TaskId)> AddAsync(
        AppDbContext db, int startOffsetDays, int endOffsetDays, WorkTaskStatus status = WorkTaskStatus.Planned,
        string assignerRole = AssignerRole, string assigneeRole = AssigneeRole, string title = "Soát bản vẽ mặt bằng tầng 2")
    {
        var assigner = await UserAsync(db, assignerRole);
        var assignee = await UserAsync(db, assigneeRole);
        var today = await DisplaySettings.TodayAsync(db, CancellationToken.None);
        var package = new DepartmentWorkPackage
        {
            Code = $"WP-TEST-{Guid.NewGuid():N}"[..20],
            Kind = WorkPackageKind.Internal,
            Name = "Đào tạo nội bộ quy trình BIM",
            DepartmentRoleGroupId = assigner.DepartmentRoleGroupId!.Value,
            LeadUserId = assigner.Id,
            CreatedByUserId = assigner.Id,
            UpdatedByUserId = assigner.Id,
        };
        package.Tasks.Add(new DepartmentWorkTask
        {
            WbsCode = $"T-{Guid.NewGuid():N}"[..8],
            Title = title,
            DepartmentRoleGroupId = assigner.DepartmentRoleGroupId!.Value,
            AssigneeUserId = assignee.Id,
            Status = status,
            PlannedStart = today.AddDays(startOffsetDays).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            PlannedEnd = today.AddDays(endOffsetDays).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            CreatedByUserId = assigner.Id,
            UpdatedByUserId = assigner.Id,
        });
        db.DepartmentWorkPackages.Add(package);
        await db.SaveChangesAsync();
        return (package.Id, package.Tasks.Single().Id);
    }

    private static Task<ApplicationUser> UserAsync(AppDbContext db, string roleReference)
    {
        var phone = TestDataSeeder.BusinessRolePhonesByCode[roleReference];
        return db.Users.AsNoTracking().SingleAsync(user => user.PhoneNumber == phone);
    }
}
