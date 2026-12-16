using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>Gate 6 of a project (#529) through the API, with the default role grants.</summary>
public sealed class ProjectClosureControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task PmSubmitsAndPicksTheDirector_DirectorApproves_WarrantyDeadlineIsSet()
    {
        var (projectId, bgdUserId) = await SeedAsync(handedOver: true);
        var path = $"/api/operational-projects/{projectId}/closure";

        // A role without the submit right cannot send the gate.
        await LoginAsync("SALE");
        using (var denied = await PostAsync($"{path}/submit", new { approverUserId = bgdUserId })) denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("PM");
        var state = await ReadJsonAsync(await Client.GetAsync(path));
        state.GetProperty("missing").GetArrayLength().Should().Be(0);
        state.GetProperty("canSubmit").GetBoolean().Should().BeTrue();
        var approvers = await ReadJsonAsync(await Client.GetAsync($"{path}/approvers"));
        approvers.EnumerateArray().Select(x => x.GetProperty("userId").GetInt32()).Should().Contain(bgdUserId);

        var submitted = await ReadJsonAsync(await PostAsync($"{path}/submit", new { approverUserId = bgdUserId, note = "Đã bàn giao đủ." }));
        var gate = submitted.GetProperty("pending");
        gate.GetProperty("approverUserId").GetInt32().Should().Be(bgdUserId);
        using (var twice = await PostAsync($"{path}/submit", new { approverUserId = bgdUserId }))
        {
            twice.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await twice.Content.ReadAsStringAsync()).Should().Contain("CLOSURE_GATE_ALREADY_OPEN");
        }

        // The submitter does not decide their own request.
        var id = gate.GetProperty("id").GetInt32();
        using (var self = await PostAsync($"{path}/{id}/decision", new { approve = true, rowVersion = Version(gate) }))
            self.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.BadRequest);

        await LoginAsync("BGD");
        var approved = await ReadJsonAsync(await PostAsync($"{path}/{id}/decision", new { approve = true, rowVersion = Version(gate) }));
        approved.GetProperty("pending").ValueKind.Should().Be(JsonValueKind.Null);
        var expected = DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(12);
        DateOnly.Parse(approved.GetProperty("warrantyEndsOn").GetString()!).Should().BeOnOrAfter(expected.AddDays(-1)).And.BeOnOrBefore(expected.AddDays(1));
    }

    [Fact]
    public async Task SubmitWithMissingHandover_IsRefusedAndNamesNothingPending()
    {
        var (projectId, bgdUserId) = await SeedAsync(handedOver: false);
        var path = $"/api/operational-projects/{projectId}/closure";

        await LoginAsync("PM");
        var state = await ReadJsonAsync(await Client.GetAsync(path));
        state.GetProperty("missing").EnumerateArray().Select(x => x.GetProperty("code").GetString()).Should().Contain("handoverMissing");
        using var refused = await PostAsync($"{path}/submit", new { approverUserId = bgdUserId });
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("CLOSURE_CONDITIONS_NOT_MET");
        (await WithDbAsync(db => db.ProjectClosureGates.CountAsync(x => x.OperationalProjectId == projectId))).Should().Be(0);
    }

    [Fact]
    public async Task WarrantyMonthsOutsideTheRange_AreRejectedByTheContractApi()
    {
        await LoginAsync("SALE");
        using var response = await Client.PostAsJsonAsync("/api/contracts", new { warrantyMonths = 130 });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("từ 0 đến 120");
    }

    private async Task<HttpResponseMessage> PostAsync(string url, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private static string Version(JsonElement json) => json.GetProperty("rowVersion").GetString()!;

    private Task<(int ProjectId, int BgdUserId)> SeedAsync(bool handedOver) => WithDbAsync(async db =>
    {
        var pmPhone = TestDataSeeder.BusinessRolePhonesByCode["PM"];
        var bgdPhone = TestDataSeeder.BusinessRolePhonesByCode["BGD"];
        var pm = await db.Users.SingleAsync(x => x.PhoneNumber == pmPhone);
        var bgd = await db.Users.SingleAsync(x => x.PhoneNumber == bgdPhone);
        var customer = new Customer
        {
            Name = "Closure customer",
            Type = CustomerType.Company,
            SourceCode = "referral",
            Contacts = [new() { FullName = "Closure contact", Phone = "0912345678", IsPrimary = true }],
        };
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-BG").ToUpperInvariant(),
            Name = "Nhà xưởng bàn giao",
            Customer = customer,
            ProjectManagerUserId = pm.Id,
            Status = OperationalProjectStatus.Active,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        db.Contracts.Add(new Contract
        {
            ContractNumber = UniqueSlug("HD-BG").ToUpperInvariant(),
            CustomerId = customer.Id,
            OperationalProjectId = project.Id,
            Direction = ContractDirection.Upstream,
            Type = ContractType.Construction,
            Status = ContractStatus.Settled,
            WarrantyMonths = 12,
        });
        if (handedOver)
            db.HandoverRecords.Add(new HandoverRecord
            {
                OperationalProjectId = project.Id,
                HandoverCode = UniqueSlug("BG").ToUpperInvariant(),
                Status = HandoverStatus.HandedOver,
            });
        await db.SaveChangesAsync();
        return (project.Id, bgd.Id);
    });
}
