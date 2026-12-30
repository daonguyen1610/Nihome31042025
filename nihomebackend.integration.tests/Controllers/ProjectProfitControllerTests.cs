using System.Net;
using System.Text.Json;
using ClosedXML.Excel;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.IntegrationTests.Infrastructure;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>Project profit and cost against the BOQ through the API, with the default role grants (#753).</summary>
public sealed class ProjectProfitControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Url = "/api/finance/project-profit";

    [Fact]
    public async Task Accountant_ReadsProfitAndCost_FromCertifiedWorkAndIssuedMaterial()
    {
        var projectId = await SeedAsync("PM");
        await LoginAsync("ACCOUNTANT");

        var response = await Client.GetAsync($"{Url}/{projectId}?year=2026");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var totals = (await ReadJsonAsync(response)).GetProperty("project").GetProperty("year");
        totals.GetProperty("revenue").GetDecimal().Should().Be(80_000_000m);
        totals.GetProperty("subcontractCost").GetDecimal().Should().Be(20_000_000m);
        totals.GetProperty("materialCost").GetDecimal().Should().Be(3_000_000m);
        totals.GetProperty("grossProfit").GetDecimal().Should().Be(57_000_000m);

        var cost = await Client.GetAsync($"{Url}/{projectId}/cost");
        cost.StatusCode.Should().Be(HttpStatusCode.OK, await cost.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(cost);
        body.GetProperty("hasApprovedBoq").GetBoolean().Should().BeTrue();
        var line = body.GetProperty("lines").EnumerateArray().Single();
        line.GetProperty("currentBudget").GetDecimal().Should().Be(60_000_000m);
        line.GetProperty("actual").GetDecimal().Should().Be(23_000_000m);
        line.GetProperty("basis").GetString().Should().Be("BoqEstimate");

        var future = await Client.GetAsync($"{Url}?year=9999");
        future.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(future)).GetProperty("code").GetString().Should().Be("CASH_YEAR_INVALID");
    }

    [Fact]
    public async Task ProjectManager_SeesOnlyManagedProjects_AndSalesSeesNone()
    {
        var managed = await SeedAsync("PM");
        var other = await SeedAsync("SALE");

        await LoginAsync("PM");
        var ids = (await ReadJsonAsync(await Client.GetAsync($"{Url}?year=2026"))).EnumerateArray()
            .Select(x => x.GetProperty("projectId").GetInt32()).ToList();
        ids.Should().Contain(managed).And.NotContain(other);
        (await Client.GetAsync($"{Url}/{other}?year=2026")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync($"{Url}/{other}/cost")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        await LoginAsync("SALE");
        (await Client.GetAsync($"{Url}/{other}?year=2026")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CostPlan_HidesMoneyAndContracts_FromThoseWithoutTheRight()
    {
        var projectId = await SeedAsync("PM");
        await WithDbAsync(async db =>
        {
            var warehouse = await db.Users
                .Where(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["WAREHOUSE"])
                .Select(x => x.Id).SingleAsync();
            db.Add(new OperationalProjectMember
            {
                OperationalProjectId = projectId,
                UserId = warehouse,
                Position = "Thủ kho",
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = warehouse,
                UpdatedByUserId = warehouse,
            });
            return await db.SaveChangesAsync();
        });
        var url = $"/api/operational-projects/{projectId}/procurement/cost-plan";

        await LoginAsync("PM");
        var full = await ReadJsonAsync(await Client.GetAsync(url));
        full.GetProperty("state").GetString().Should().Be("Ready");
        var line = full.GetProperty("lines").EnumerateArray().Single();
        // Subcontract: ten ordered. One more received without a contract.
        line.GetProperty("boughtQuantity").GetDecimal().Should().Be(11m);
        line.GetProperty("overPlan").GetBoolean().Should().BeTrue();
        line.GetProperty("currentAmount").GetDecimal().Should().Be(60_000_000m);
        line.GetProperty("contracts").GetArrayLength().Should().Be(1);
        // The same figure as the finance report.
        var finance = await ReadJsonAsync(await Client.GetAsync($"{Url}/{projectId}/cost"));
        full.GetProperty("projectedAmount").GetDecimal().Should()
            .Be(finance.GetProperty("totals").GetProperty("projected").GetDecimal());
        (await ExportColumnCountAsync(url)).Should().Be(14);

        await LoginAsync("WAREHOUSE");
        var limited = await ReadJsonAsync(await Client.GetAsync(url));
        limited.GetProperty("projectedAmount").ValueKind.Should().Be(JsonValueKind.Null);
        var hidden = limited.GetProperty("lines").EnumerateArray().Single();
        hidden.GetProperty("projectedAmount").ValueKind.Should().Be(JsonValueKind.Null);
        hidden.GetProperty("contracts").ValueKind.Should().Be(JsonValueKind.Null);
        (await ExportColumnCountAsync(url)).Should().Be(13);

        await LoginAsync("ACCOUNTANT");
        (await Client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync($"{url}/export")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("TENDER_QS");
        (await Client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // The audit entry is written in the background, so wait for it.
        var logged = false;
        for (var attempt = 0; !logged && attempt < 50; attempt++)
        {
            await Task.Delay(100);
            logged = await WithDbAsync(db => db.AuditLogs
                .AnyAsync(x => x.Action == "proc.boq.export" && x.ResourceId == projectId.ToString()));
        }
        logged.Should().BeTrue();
    }

    private async Task<int> ExportColumnCountAsync(string url)
    {
        var response = await Client.GetAsync($"{url}/export?language=vi");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        using var workbook = new XLWorkbook(await response.Content.ReadAsStreamAsync());
        return workbook.Worksheet(1).Row(1).CellsUsed().Count();
    }

    private Task LoginAsync(string role) =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));

    /// <summary>One BOQ item, billed to the owner, partly done by a subcontractor, partly built from stock.</summary>
    private Task<int> SeedAsync(string managerRole) => WithDbAsync(async db =>
    {
        var userId = await db.Users.Where(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[managerRole])
            .Select(x => x.Id).SingleAsync();
        var customer = new Customer { Name = UniqueSlug("Công ty Tân Phúc") };
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-PL").ToUpperInvariant(),
            Name = "Nhà xưởng Tân Phúc",
            Customer = customer,
            ProjectManagerUserId = userId,
            Status = OperationalProjectStatus.Active,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        var seed = new BoqComparisonControllerTests.SeedContext(db, project.Id, customer.Id, userId);
        var sale = await seed.ContractAsync("HD-BAN");
        var revision = await seed.BoqAsync(null, 10, BoqComparisonControllerTests.Line("CONCRETE", 10m, 6_000_000m));
        var item = revision.Lines.Single();
        await seed.BatchAsync(sale, ("CONCRETE", 8m, 0m, 80_000_000m), batch => batch.CertifiedAmount = 80_000_000m);

        var subcontract = new Contract
        {
            ContractNumber = UniqueSlug("HD-TP").ToUpperInvariant(),
            CustomerId = customer.Id,
            OperationalProjectId = project.Id,
            Vendor = new Vendor { VendorCode = UniqueSlug("V").ToUpperInvariant(), CompanyName = "Thầu phụ bê tông" },
            Direction = ContractDirection.Downstream,
            Type = ContractType.Subcontract,
            Status = ContractStatus.InProgress,
            Currency = "VND",
            Value = 54_000_000m,
        };
        db.ContractLines.Add(new ContractLine
        {
            Contract = subcontract,
            ProjectBoqLineId = item.Id,
            ProcurementOwnerUserId = userId,
            Quantity = 10m,
            NegotiatedUnitPrice = 5_000_000m,
        });
        await db.SaveChangesAsync();
        // The purchase QS price includes VAT; the report must use the contract line price instead.
        await seed.BatchAsync(subcontract, ("CONCRETE", 4m, 0m, 21_600_000m), batch =>
        {
            batch.Direction = ConstructionQsDirection.Downstream;
            batch.CertifiedAmount = 21_600_000m;
        });

        var postedAt = new DateTime(2026, 8, 3, 3, 0, 0, DateTimeKind.Utc);
        db.WarehouseReceipts.Add(new WarehouseReceipt
        {
            OperationalProjectId = project.Id,
            Code = "WR-01",
            Status = WarehouseLedgerStatus.Posted,
            ReceivedByUserId = userId,
            InspectedAt = postedAt,
            PostedAt = postedAt,
            Lines =
            [
                new WarehouseReceiptLine
                {
                    ReceivedQuantity = 1m,
                    MaterialRequestLine = new MaterialRequestLine
                    {
                        ProjectBoqLineId = item.Id,
                        RequestedQuantity = 1m,
                        MaterialRequest = new MaterialRequest
                        {
                            OperationalProjectId = project.Id,
                            Code = "MR-01",
                            Status = MaterialRequestStatus.Approved,
                            SiteRequesterUserId = userId,
                            ResponsibleSiteUserId = userId,
                            AssignedProcurementUserId = userId,
                            RequiredAt = postedAt,
                        },
                    },
                },
            ],
        });
        db.WarehouseIssues.Add(new WarehouseIssue
        {
            OperationalProjectId = project.Id,
            Code = "WI-01",
            Status = WarehouseLedgerStatus.Posted,
            ResponsibleSiteUserId = userId,
            IssuedByUserId = userId,
            IssuedAt = postedAt,
            PostedAt = postedAt.AddDays(1),
            Lines = [new WarehouseIssueLine { ProjectBoqLineId = item.Id, IssuedQuantity = 0.5m }],
        });
        await db.SaveChangesAsync();
        return project.Id;
    });
}
