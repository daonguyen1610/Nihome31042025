using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>
/// Sends an IFC packet through its approval chain as the people who do it in production:
/// the design head sends, the Chủ nhiệm checks, the project's PM approves last.
/// The packet may be built by whoever is logged in; only the chain steps need the real actors.
/// </summary>
public static class IfcApprovalTestHelper
{
    public const string Preparer = "DEPT_HEAD:DESIGN";
    public const string ChuNhiem = "DESIGN_MANAGER";
    public const string ProjectManager = "PM";

    /// <summary>
    /// Makes the DESIGN_MANAGER the dossier's Chủ nhiệm and the PM role the project's primary PM, and loads the
    /// shipped IFC flow, because the test seeder does not load workflows.
    /// </summary>
    public static async Task AssignApproversAsync(AppDbContext db, int designProjectId)
    {
        if (!await db.WorkflowConfigs.AnyAsync(item =>
                item.Module == ApprovalDecisionRules.IfcModule && item.Action == ApprovalDecisionRules.IfcAction))
            db.WorkflowConfigs.Add(new WorkflowConfig
            {
                Module = ApprovalDecisionRules.IfcModule,
                Action = ApprovalDecisionRules.IfcAction,
                Name = "Phát hành bản vẽ thi công (IFC)",
                StepsJson = """
                    [{"order":1,"name":"Chủ nhiệm thiết kế kiểm tra","approverRoles":["DESIGN_MANAGER"],"approverRoleGroups":[],"slaHours":24},
                     {"order":2,"name":"PM xác nhận phát hành","approverRoles":["PM"],"approverRoleGroups":[],"slaHours":24}]
                    """,
            });
        var project = await db.DesignProjects.Include(p => p.OperationalProject).SingleAsync(p => p.Id == designProjectId);
        project.ProjectManagerUserId = await PendingApprovalFixture.UserIdAsync(db, ChuNhiem);
        project.OperationalProject!.ProjectManagerUserId = await PendingApprovalFixture.UserIdAsync(db, ProjectManager);
        await db.SaveChangesAsync();
    }

    /// <summary>The packet's current version token, read fresh so each step carries the latest one.</summary>
    public static async Task<string> RowVersionAsync(IServiceProvider services, int releaseId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return CrmConcurrency.Encode(await db.IfcReleases.AsNoTracking().Where(r => r.Id == releaseId)
            .Select(r => r.RowVersion).SingleAsync());
    }

    /// <summary>One step (submit, approve, return or withdraw) run as <paramref name="role"/> with the current version.</summary>
    public static async Task<HttpResponseMessage> StepAsync(HttpClient client, IServiceProvider services, string role,
        int releaseId, string action, string? reason = null)
    {
        var rowVersion = await RowVersionAsync(services, releaseId);
        await AuthTestHelper.AuthenticateAsync(client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
        var approverUserIds = action == "submit" ? await ApproverUserIdsAsync(services) : null;
        return await client.PostAsJsonAsync($"/api/ifc-releases/{releaseId}/{action}",
            new { rowVersion, reason, approverUserIds });
    }

    /// <summary>The sender picks the Chủ nhiệm for the check step and the PM for the approval step.</summary>
    public static async Task<int[]> ApproverUserIdsAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return [await PendingApprovalFixture.UserIdAsync(db, ChuNhiem), await PendingApprovalFixture.UserIdAsync(db, ProjectManager)];
    }

    /// <summary>
    /// Submit by the preparer, check by the Chủ nhiệm, approval by the PM; every step must succeed.
    /// The dossier's approvers must be assigned first (<see cref="AssignApproversAsync"/>).
    /// </summary>
    public static async Task ReleaseThroughApprovalAsync(HttpClient client, IServiceProvider services, int releaseId)
    {
        foreach (var (role, action) in new[] { (Preparer, "submit"), (ChuNhiem, "approve"), (ProjectManager, "approve") })
        {
            using var response = await StepAsync(client, services, role, releaseId, action);
            response.IsSuccessStatusCode.Should().BeTrue($"{role} {action}: {await response.Content.ReadAsStringAsync()}");
        }
    }
}
