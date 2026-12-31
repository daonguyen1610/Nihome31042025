using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>Who sees which ring of the work overview, and what it counts (009-reports-kpi FR-025 to FR-030).</summary>
public sealed class WorkOverviewTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Theory]
    [InlineData("ARCHITECT", "projects?scope=company", HttpStatusCode.Forbidden)]
    [InlineData("ARCHITECT", "projects?scope=department", HttpStatusCode.OK)]
    [InlineData("ARCHITECT", "projects?scope=mine", HttpStatusCode.OK)]
    [InlineData("ARCHITECT", "progress?scope=mine", HttpStatusCode.OK)]
    [InlineData("ARCHITECT", "quantity?scope=mine", HttpStatusCode.Forbidden)]
    [InlineData("ARCHITECT", "cost?scope=mine", HttpStatusCode.Forbidden)]
    [InlineData("SITE_QS", "quantity?scope=mine", HttpStatusCode.OK)]
    [InlineData("SITE_QS", "cost?scope=mine", HttpStatusCode.Forbidden)]
    [InlineData("PM", "cost?scope=mine", HttpStatusCode.OK)]
    [InlineData("PM", "cost?scope=company", HttpStatusCode.Forbidden)]
    [InlineData("ACCOUNTANT", "cost?scope=company", HttpStatusCode.OK)]
    [InlineData("ACCOUNTANT", "cost?scope=department", HttpStatusCode.BadRequest)]
    [InlineData("HR", "projects?scope=mine", HttpStatusCode.Forbidden)]
    public async Task EachRing_ChecksItsOwnPermissions(string role, string query, HttpStatusCode expected)
    {
        await LoginAsync(role);

        using var response = await Client.GetAsync($"/api/work-overview/{query}");

        response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Rings_CountRunningProjects_AndOnlyTheCostRingCarriesMoney()
    {
        var (running, cancelled) = await SeedProjectsAsync();
        await LoginAsync("ACCOUNTANT");

        var projects = await RingAsync("projects?scope=company");
        Codes(projects).Should().Contain(running).And.NotContain(cancelled);

        var progress = await RingAsync("progress?scope=company");
        var row = progress.GetProperty("rows").EnumerateArray()
            .Single(item => item.GetProperty("projectCode").GetString() == running);
        row.GetProperty("percent").GetDecimal().Should().Be(40m);
        row.GetProperty("planPercent").GetDecimal().Should().Be(60m);
        row.GetProperty("isDelayed").GetBoolean().Should().BeTrue();
        row.GetProperty("actual").ValueKind.Should().Be(JsonValueKind.Null, "only the cost ring returns money");

        var cost = await RingAsync("cost?scope=company");
        cost.GetProperty("rows").EnumerateArray()
            .Single(item => item.GetProperty("projectCode").GetString() == running)
            .GetProperty("reason").GetString().Should().Be(WorkOverviewService.NoCostPlan);
    }

    [Fact]
    public async Task Mine_CostCountsOnlyTheProjectsTheCallerManages()
    {
        var (running, _) = await SeedProjectsAsync();

        await LoginAsync("PM");
        Codes(await RingAsync("cost?scope=mine")).Should().Contain(running);

        // Seeing every project does not make someone its project manager.
        await LoginAsync("ACCOUNTANT");
        Codes(await RingAsync("cost?scope=mine")).Should().NotContain(running);
    }

    [Fact]
    public async Task DepartmentGroup_HidesProjectsTheCallerCannotOpen()
    {
        var (running, _) = await SeedProjectsAsync();

        await LoginAsync("ARCHITECT");
        Codes(await RingAsync("progress?scope=department")).Should().NotContain(running);
        Codes(await RingAsync("projects?scope=department")).Should().NotContain(running);

        await LoginAsync("ACCOUNTANT");
        Codes(await RingAsync("projects?scope=department")).Should()
            .Contain(running, "a project without department tasks is listed with that reason");
    }

    private async Task<(string Running, string Cancelled)> SeedProjectsAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var (running, cancelled) = ($"OV-{suffix}", $"OVX-{suffix}");
        await WithDbAsync(async db =>
        {
            var pm = await PendingApprovalFixture.UserIdAsync(db, "PM");
            var customer = new Customer { Name = "Công ty Cổ phần Kho vận Miền Nam" };
            var project = new OperationalProject
            {
                Code = running,
                Name = "Nhà kho Long Hậu giai đoạn 2",
                Customer = customer,
                Status = OperationalProjectStatus.Active,
                ProjectManagerUserId = pm,
            };
            db.OperationalProjects.Add(project);
            db.OperationalProjects.Add(new OperationalProject
            {
                Code = cancelled,
                Name = "Nhà xưởng tạm dừng hẳn",
                Customer = customer,
                Status = OperationalProjectStatus.Cancelled,
            });
            await db.SaveChangesAsync();
            db.ProjectScheduleProgressSnapshots.Add(new ProjectScheduleProgressSnapshot
            {
                OperationalProjectId = project.Id,
                Revision = new ProjectScheduleRevision
                {
                    OperationalProjectId = project.Id,
                    Version = 1,
                    Status = ProjectScheduleRevisionStatus.Published,
                },
                AsOfDate = await DisplaySettings.TodayAsync(db, CancellationToken.None),
                PlanPercent = 60m,
                ActualPercent = 40m,
                DelayPercent = 20m,
                IsDelayed = true,
            });
            await db.SaveChangesAsync();
        });
        return (running, cancelled);
    }

    private async Task<JsonElement> RingAsync(string query)
    {
        using var response = await Client.GetAsync($"/api/work-overview/{query}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await ReadJsonAsync(response);
    }

    private static List<string?> Codes(JsonElement ring) =>
        ring.GetProperty("rows").EnumerateArray().Select(item => item.GetProperty("projectCode").GetString()).ToList();

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }
}
