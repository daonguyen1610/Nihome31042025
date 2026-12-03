using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using static NihomeBackend.IntegrationTests.Infrastructure.KpiTestRequests;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>Correcting a KPI month before it is locked: approved exclusions and complaints (PRD v2, QT-11).</summary>
public class KpiAppealsTests : IntegrationTestBase
{
    public KpiAppealsTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Exclusion_ApprovedByAnotherPersonRemovesTheRecordFromTheScore()
    {
        var commanderId = await WithDbAsync(db => UserIdAsync(db, "SITE_COMMANDER"));
        var (onTimeId, lateTaskId) = await WithDbAsync(async db =>
        {
            var customer = new Customer { Type = CustomerType.Company, Name = "Công ty Hòa Bình", SourceCode = "referral" };
            var design = new DesignProject
            {
                OperationalProject = new OperationalProject { Code = $"PJ-{Guid.NewGuid():N}"[..20], Name = "Nhà xưởng Hòa Bình", Customer = customer },
                ProjectCode = $"DA-{Guid.NewGuid():N}"[..20],
                Name = "Nhà xưởng Hòa Bình",
                Customer = customer,
            };
            var onTime = Task("Đổ bê tông móng", new DateOnly(2025, 9, 10), new DateOnly(2025, 9, 10));
            var late = Task("Lắp kèo thép", new DateOnly(2025, 9, 15), new DateOnly(2025, 9, 25));
            db.AddRange(onTime, late);
            (await db.KpiDefinitions.SingleAsync(item => item.Code == "CHT_WBS_ON_TIME")).TargetValue = 100m;
            await db.SaveChangesAsync();
            return (onTime.Id, late.Id);

            ConstructionTask Task(string name, DateOnly due, DateOnly done) => new()
            {
                DesignProject = design,
                TaskCode = name,
                Name = name,
                PlannedStart = new DateOnly(2025, 9, 1),
                PlannedEnd = due,
                ActualEnd = done,
                OwnerUserId = commanderId,
                Status = ConstructionTaskStatus.Completed,
            };
        });
        await LoginAsync("SITE_COMMANDER");
        var before = await ReadJsonAsync(await CalculateAsync(Client, 2025, 9, commanderId));
        Score(before, "CHT_WBS_ON_TIME").GetProperty("rawValue").GetDecimal().Should().Be(50m);

        var refused = await RequestAsync(commanderId, lateTaskId, "not-a-reason");
        (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("KPI_EXCLUSION_REASON_UNKNOWN");
        var requested = await RequestAsync(commanderId, lateTaskId, "owner-delay");
        requested.IsSuccessStatusCode.Should().BeTrue(await requested.Content.ReadAsStringAsync());
        var exclusion = (await ReadJsonAsync(requested)).GetProperty("exclusions").EnumerateArray().Single();
        exclusion.GetProperty("recordName").GetString().Should().Be("Lắp kèo thép");
        var exclusionId = exclusion.GetProperty("id").GetInt32();

        // The requester cannot decide, even with the right to approve.
        (await Client.PostAsJsonAsync($"/api/kpi/exclusions/{exclusionId}/decide", new { approve = true, note = "Đồng ý" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await LoginAsync("BGD");
        var own = await RequestAsync(commanderId, onTimeId, "force-majeure");
        var ownId = (await ReadJsonAsync(own)).GetProperty("exclusions").EnumerateArray()
            .Single(item => item.GetProperty("reasonCode").GetString() == "force-majeure").GetProperty("id").GetInt32();
        (await ReadJsonAsync(await RequestAsync(commanderId, lateTaskId, "scope-change")))
            .GetProperty("code").GetString().Should().Be("KPI_EXCLUSION_DUPLICATE");
        var self = await Client.PostAsJsonAsync($"/api/kpi/exclusions/{ownId}/decide", new { approve = true, note = "Đồng ý" });
        (await ReadJsonAsync(self)).GetProperty("code").GetString().Should().Be("KPI_EXCLUSION_SELF_DECISION");

        await LoginAsync("PM");
        var decided = await Client.PostAsJsonAsync($"/api/kpi/exclusions/{exclusionId}/decide",
            new { approve = true, note = "Chủ đầu tư giao kèo thép trễ 10 ngày" });
        decided.IsSuccessStatusCode.Should().BeTrue(await decided.Content.ReadAsStringAsync());
        var after = await ReadJsonAsync(decided);
        Score(after, "CHT_WBS_ON_TIME").GetProperty("rawValue").GetDecimal().Should().Be(100m);
        after.GetProperty("exclusions").EnumerateArray().Single(item => item.GetProperty("id").GetInt32() == exclusionId)
            .GetProperty("status").GetString().Should().Be("Approved");
        (await WithDbAsync(db => db.KpiExclusions.Where(item => item.Id == exclusionId).Select(item => item.DecidedByUserId).SingleAsync()))
            .Should().Be(await WithDbAsync(db => UserIdAsync(db, "PM")));
    }

    [Fact]
    public async Task Complaint_BlocksThePersonsLockUntilResolvedAndOnlyWithinTheWindow()
    {
        var saleId = await WithDbAsync(db => UserIdAsync(db, "SALE"));
        var running = DateTime.UtcNow.AddHours(7);
        await LoginAsync("SALE");
        (await CalculateAsync(Client, running.Year, running.Month, saleId)).EnsureSuccessStatusCode();
        await CalculateAsync(Client, 2025, 1, saleId);

        var late = await Client.PostAsJsonAsync("/api/kpi/periods/2025/1/complaints", new { content = "Thiếu hợp đồng ký ngày 30" });
        (await ReadJsonAsync(late)).GetProperty("code").GetString().Should().Be("KPI_COMPLAINT_WINDOW_CLOSED");
        var filed = await Client.PostAsJsonAsync($"/api/kpi/periods/{running.Year}/{running.Month}/complaints",
            new { content = "Hợp đồng nhà xưởng Tân Phát ký ngày 28 chưa được tính" });
        filed.IsSuccessStatusCode.Should().BeTrue(await filed.Content.ReadAsStringAsync());
        var dashboard = await ReadJsonAsync(filed);
        dashboard.GetProperty("lockBlockers").EnumerateArray().Select(item => item.GetString()).Should().Contain("KPI_LOCK_COMPLAINT_OPEN");
        var complaintId = dashboard.GetProperty("complaints").EnumerateArray().Single().GetProperty("id").GetInt32();
        var reviewerId = await WithDbAsync(db => UserIdAsync(db, "DEPT_HEAD:CRM"));
        (await WithDbAsync(db => db.Notifications.AnyAsync(item => item.UserId == reviewerId && item.RefEntityType == "KpiPeriod")))
            .Should().BeTrue();

        // The person who complained does not close it.
        (await Client.PostAsJsonAsync($"/api/kpi/complaints/{complaintId}/resolve", new { resolution = "Tự đóng" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await LoginAsync("HR");
        var resolved = await Client.PostAsJsonAsync($"/api/kpi/complaints/{complaintId}/resolve",
            new { resolution = "Đã bổ sung hợp đồng, tính lại kỳ" });
        resolved.IsSuccessStatusCode.Should().BeTrue(await resolved.Content.ReadAsStringAsync());
        (await ReadJsonAsync(resolved)).GetProperty("lockBlockers").EnumerateArray().Select(item => item.GetString())
            .Should().NotContain("KPI_LOCK_COMPLAINT_OPEN");
    }

    [Fact]
    public async Task Reviewer_SeesOnTimeAndOverdueTasksOfThePerson()
    {
        var saleId = await WithDbAsync(db => UserIdAsync(db, "SALE"));
        await WithDbAsync(async db =>
        {
            var group = await db.RoleGroups.Where(item => item.Code == "CRM").Select(item => item.Id).SingleAsync();
            var package = new DepartmentWorkPackage
            {
                Code = $"WP-{Guid.NewGuid():N}"[..20].ToUpperInvariant(),
                Kind = WorkPackageKind.Internal,
                Name = "Chăm sóc khách hàng tháng 10",
                DepartmentRoleGroupId = group,
                LeadUserId = saleId,
                CreatedByUserId = saleId,
                UpdatedByUserId = saleId,
            };
            package.Tasks.AddRange([
                Work("Gọi lại khách Tân Phát", new DateTime(2025, 10, 10), new DateTime(2025, 10, 9)),
                Work("Gửi báo giá Minh Long", new DateTime(2025, 10, 12), new DateTime(2025, 10, 14)),
                Work("Khảo sát Hòa Bình", new DateTime(2025, 10, 20), null),
            ]);
            db.DepartmentWorkPackages.Add(package);
            await db.SaveChangesAsync();
            return true;

            DepartmentWorkTask Work(string title, DateTime due, DateTime? done) => new()
            {
                WbsCode = title[..4],
                Title = title,
                DepartmentRoleGroupId = group,
                AssigneeUserId = saleId,
                Status = done is null ? WorkTaskStatus.InProgress : WorkTaskStatus.Completed,
                PlannedStart = new DateTime(2025, 10, 1),
                PlannedEnd = due,
                CompletedAt = done,
                CreatedByUserId = saleId,
                UpdatedByUserId = saleId,
            };
        });
        await LoginAsync("SALE");
        await CalculateAsync(Client, 2025, 10, saleId);
        await LoginAsync("DEPT_HEAD:CRM");

        var tasks = (await ReadJsonAsync(await Client.GetAsync($"/api/kpi/dashboard?year=2025&month=10&userId={saleId}")))
            .GetProperty("workTasks");

        (tasks.GetProperty("onTime").GetInt32(), tasks.GetProperty("overdue").GetInt32()).Should().Be((1, 2));
    }

    private Task<HttpResponseMessage> RequestAsync(int userId, int taskId, string reason) =>
        Client.PostAsJsonAsync("/api/kpi/periods/2025/9/exclusions", new
        {
            userId,
            indicatorCode = "CHT_WBS_ON_TIME",
            recordType = nameof(ConstructionTask),
            recordId = taskId,
            reasonCode = reason,
            note = "Chủ đầu tư giao kèo thép trễ",
        });

    private Task LoginAsync(string role) =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));

    private static Task<int> UserIdAsync(AppDbContext db, string role) => db.Users
        .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[role]).Select(user => user.Id).SingleAsync();
}
