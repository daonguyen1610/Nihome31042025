using System.Net;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>#643: a supply or subcontract contract is checked against the contract BOQ when it is sent for review.</summary>
public class ContractBoqCeilingTests : IntegrationTestBase
{
    private const string ModePath = "/api/site-settings/contract-boq-ceiling";

    public ContractBoqCeilingTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task CeilingMode_DefaultsToWarn_OnlyAdminCanChangeIt_AndRefusesUnknownValues()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        (await ReadJsonAsync(await Client.GetAsync(ModePath))).GetProperty("mode").GetString().Should().Be("Warn");

        var unknown = await Client.PutAsJsonAsync(ModePath, new { mode = "Stop" });
        unknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(unknown)).GetProperty("code").GetString().Should().Be("CONTRACT_BOQ_CEILING_MODE_INVALID");

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.PutAsJsonAsync(ModePath, new { mode = "Block" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Submit_InBlockMode_RefusesAContractOverTheBoqAndLeavesItInDraft()
    {
        await SetModeAsync("Block");
        try
        {
            var (first, second) = await TwoDraftContractsOnOneBoqLineAsync(boqQuantity: 10, quantityEach: 8);
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));

            var refused = await Client.PostAsJsonAsync($"/api/contracts/{second}/review/submit",
                new { reviewerUserIds = Array.Empty<int>(), approverUserIds = Array.Empty<int>() });

            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("CONTRACT_BOQ_CEILING_EXCEEDED");
            (await StatusOfAsync(second)).Should().Be(ContractStatus.Draft);
            (await StatusOfAsync(first)).Should().Be(ContractStatus.Draft);

            var notice = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{second}/boq-ceiling"));
            notice.GetProperty("applies").GetBoolean().Should().BeTrue();
            notice.GetProperty("recorded").GetBoolean().Should().BeFalse();
            var line = notice.GetProperty("violations").EnumerateArray().Should().ContainSingle().Subject;
            line.GetProperty("quantityExceeded").GetBoolean().Should().BeTrue();
            line.GetProperty("committedElsewhere").GetDecimal().Should().Be(8);
            line.GetProperty("boqQuantity").GetDecimal().Should().Be(10);
        }
        finally
        {
            await SetModeAsync("Warn");
        }
    }

    [Fact]
    public async Task Submit_InWarnMode_GoesThroughAndRecordsWhatTheApproversShouldSee()
    {
        var (_, second) = await TwoDraftContractsOnOneBoqLineAsync(boqQuantity: 10, quantityEach: 8, value: 500_000_000m);
        var tbpId = await SeededUserIdAsync("DEPT_HEAD:PROCUREMENT");
        var pmId = await SeededUserIdAsync("PM");
        await SetProcurementLimitAsync(1_000_000_000m);
        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
            var submit = await Client.PostAsJsonAsync($"/api/contracts/{second}/review/submit",
                new { reviewerUserIds = Array.Empty<int>(), approverUserIds = new[] { tbpId, pmId } });
            submit.StatusCode.Should().Be(HttpStatusCode.OK, await submit.Content.ReadAsStringAsync());

            // The first approver reads the result as it was when the contract was sent.
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:PROCUREMENT"));
            var notice = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{second}/boq-ceiling"));
            notice.GetProperty("recorded").GetBoolean().Should().BeTrue();
            notice.GetProperty("mode").GetString().Should().Be("Warn");
            notice.GetProperty("violations").GetArrayLength().Should().Be(1);
        }
        finally
        {
            await SetProcurementLimitAsync(null);
        }
    }

    [Fact]
    public async Task Notice_IsHiddenFromAUserWithoutContractAccess_AndForAContractTheCeilingDoesNotCover()
    {
        var (first, _) = await TwoDraftContractsOnOneBoqLineAsync(boqQuantity: 10, quantityEach: 4);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var within = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{first}/boq-ceiling"));
        within.GetProperty("applies").GetBoolean().Should().BeTrue();
        within.GetProperty("violations").GetArrayLength().Should().Be(0);

        await WithDbAsync(async db =>
        {
            (await db.Contracts.SingleAsync(c => c.Id == first)).Type = ContractType.Design;
            await db.SaveChangesAsync();
        });
        (await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{first}/boq-ceiling")))
            .GetProperty("applies").GetBoolean().Should().BeFalse();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync($"/api/contracts/{first}/boq-ceiling")).StatusCode
            .Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
    }

    private async Task SetModeAsync(string mode)
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        (await Client.PutAsJsonAsync(ModePath, new { mode })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private Task SetProcurementLimitAsync(decimal? limit) => WithDbAsync(async db =>
    {
        (await db.SiteSettings.SingleAsync()).ProcurementApprovalLimit = limit;
        await db.SaveChangesAsync();
    });

    private Task<int> SeededUserIdAsync(string roleCode) => WithDbAsync(db => db.Users.AsNoTracking()
        .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[roleCode])
        .Select(user => user.Id).SingleAsync());

    private Task<ContractStatus> StatusOfAsync(int contractId) => WithDbAsync(db => db.Contracts.AsNoTracking()
        .Where(c => c.Id == contractId).Select(c => c.Status).SingleAsync());

    /// <summary>A project with one approved BOQ line and two Draft supply contracts that each take part of it.</summary>
    private async Task<(int First, int Second)> TwoDraftContractsOnOneBoqLineAsync(
        decimal boqQuantity, decimal quantityEach, decimal value = 100_000_000m)
    {
        var procurementId = await SeededUserIdAsync("PROCUREMENT");
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var customer = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Ceiling " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new { fullName = "Contact", email = $"ceiling-{Guid.NewGuid():N}@example.test", isPrimary = true },
        });
        customer.StatusCode.Should().Be(HttpStatusCode.Created, await customer.Content.ReadAsStringAsync());
        var customerId = (await ReadJsonAsync(customer)).GetProperty("id").GetInt32();

        return await WithDbAsync(async db =>
        {
            var project = new OperationalProject
            {
                Code = $"PJ-CE-{Guid.NewGuid():N}"[..20],
                Name = "Nhà máy Minh Long",
                CustomerId = customerId,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            var revision = new ProjectBoqRevision
            {
                OperationalProjectId = project.Id,
                RevisionNumber = 1,
                Currency = "VND",
                Status = ProjectBoqRevisionStatus.Approved,
                ApprovedAt = DateTime.UtcNow,
                PreparedByUserId = procurementId,
                Lines = [new ProjectBoqLine
                {
                    ItemCode = "STEEL-01", Description = "Thép D16", Unit = "kg", ApprovedQuantity = boqQuantity,
                    BudgetUnitPrice = 100, SortOrder = 1,
                }],
            };
            db.ProjectBoqRevisions.Add(revision);
            await db.SaveChangesAsync();
            var ids = new List<int>();
            foreach (var _ in new[] { 1, 2 })
            {
                var contract = new Contract
                {
                    ContractNumber = $"HDMV-{Guid.NewGuid():N}"[..20],
                    CustomerId = customerId,
                    OperationalProjectId = project.Id,
                    Direction = ContractDirection.Downstream,
                    Type = ContractType.Supply,
                    OwnerUserId = procurementId,
                    Value = value,
                };
                db.Contracts.Add(contract);
                await db.SaveChangesAsync();
                db.ContractLines.Add(new ContractLine
                {
                    ContractId = contract.Id,
                    ProjectBoqLineId = revision.Lines[0].Id,
                    ProcurementOwnerUserId = procurementId,
                    Quantity = quantityEach,
                    NegotiatedUnitPrice = 100,
                });
                await db.SaveChangesAsync();
                ids.Add(contract.Id);
            }
            return (ids[0], ids[1]);
        });
    }
}
