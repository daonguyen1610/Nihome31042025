using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>006-procurement-boq FR-048..FR-051 (#741) through the API, with the default role grants.</summary>
public sealed class BoqComparisonControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Comparison_MeasuresCmApprovedOwnerWorkAgainstTheFrozenContractBoq_AndGatesMoney()
    {
        var fixture = await SeedAsync(async (db, context) =>
        {
            var contract = await context.ContractAsync("HD-A");
            var revision = await context.BoqAsync(null, 10,
                Line("CONCRETE", 10m, 1_000_000m), Line("STEEL", 100m, 20_000m, unit: "kg"));
            db.VariationOrders.Add(context.Variation(contract, revision, ("CONCRETE", 4m)));
            await context.BatchAsync(contract, ("CONCRETE", 8m, 2m, 8_000_000m));
            await context.BatchAsync(contract, ("CONCRETE", 1m, 0m, 1_000_000m),
                batch => batch.Status = ConstructionReviewStatus.PendingCmReview);
            await context.BatchAsync(contract, ("CONCRETE", 5m, 0m, 5_000_000m), batch =>
            {
                batch.RecordState = ConstructionQsRecordState.Superseded;
                batch.IsActiveLineage = false;
            });
            await context.BatchAsync(contract, ("CONCRETE", -3m, 0m, -3_000_000m),
                batch => batch.AdjustmentKind = ConstructionQsAdjustmentKind.Reversal);
            // Approved after the first batch was sent, so the frozen original ignores it.
            await context.BoqAsync(null, 0, Line("CONCRETE", 99m, 1_000_000m));
            return contract.Id;
        });
        var url = Url(fixture.ProjectId);

        await LoginAsync("SITE_QS");
        var body = await GetOkAsync(url);
        body.GetProperty("state").GetString().Should().Be("Ready");
        body.GetProperty("month").GetString().Should().Be("2026-08");
        // The BOQ is tagged to no contract, so the single table belongs to the Project.
        body.GetProperty("contractId").GetInt32().Should().Be(0);
        (await GetOkAsync($"{url}?contractId={fixture.ContractId}")).GetProperty("contractId").GetInt32().Should().Be(0);
        body.GetProperty("baselineFrozen").GetBoolean().Should().BeTrue();
        body.GetProperty("pendingCmBatchCount").GetInt32().Should().Be(1);
        Math.Round(body.GetProperty("percent").GetDecimal(), 2).Should().Be(66.67m);
        body.GetProperty("currentValue").GetDecimal().Should().Be(12_000_000m);
        body.GetProperty("certifiedValue").GetDecimal().Should().Be(8_000_000m);
        var concrete = body.GetProperty("lines")[0];
        concrete.GetProperty("original").GetDecimal().Should().Be(10m);
        concrete.GetProperty("current").GetDecimal().Should().Be(10m);
        concrete.GetProperty("uncountedVo").GetDecimal().Should().Be(4m);
        concrete.GetProperty("doneToDate").GetDecimal().Should().Be(8m);
        concrete.GetProperty("waitingVo").GetDecimal().Should().Be(2m);
        concrete.GetProperty("batches").GetArrayLength().Should().Be(1);

        var july = await GetOkAsync($"{url}?month=2026-07");
        july.GetProperty("state").GetString().Should().Be("NoData");
        july.GetProperty("percent").ValueKind.Should().Be(JsonValueKind.Null);
        july.GetProperty("lines").GetArrayLength().Should().Be(2);

        await ExpectCodeAsync($"{url}?month=2026-13", "BOQ_COMPARISON_MONTH_INVALID");
        await ExpectCodeAsync($"{url}?contractId=999999", "BOQ_COMPARISON_CONTRACT_INVALID");

        await LoginAsync("SITE_COMMANDER");
        var withoutMoney = await GetOkAsync(url);
        withoutMoney.GetProperty("showMoney").GetBoolean().Should().BeFalse();
        withoutMoney.GetProperty("currentValue").ValueKind.Should().Be(JsonValueKind.Null);
        withoutMoney.GetProperty("certifiedValue").ValueKind.Should().Be(JsonValueKind.Null);
        Math.Round(withoutMoney.GetProperty("percent").GetDecimal(), 2).Should().Be(66.67m);

        await LoginAsync("PROCUREMENT");
        using var denied = await Client.GetAsync(url);
        denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Comparison_KeepsOneTablePerOwnerContract_AndHidesProjectsOfOthers()
    {
        var otherContract = 0;
        var thirdContract = 0;
        var fixture = await SeedAsync(async (_, context) =>
        {
            var first = await context.ContractAsync("HD-A");
            var second = await context.ContractAsync("HD-B");
            var third = await context.ContractAsync("HD-C");
            (otherContract, thirdContract) = (second.Id, third.Id);
            await context.BoqAsync(first.Id, 10, Line("CONCRETE", 10m, 1_000_000m));
            await context.BoqAsync(second.Id, 10, Line("CONCRETE", 30m, 1_000_000m));
            await context.BatchAsync(first, ("CONCRETE", 5m, 0m, 5_000_000m));
            await context.BatchAsync(second, ("CONCRETE", 6m, 0m, 6_000_000m));
            await context.BatchAsync(third, ("CONCRETE", 7m, 0m, 7_000_000m));
            return first.Id;
        });
        var stranger = await SeedAsync((_, _) => Task.FromResult(0), withMembers: false);
        var url = Url(fixture.ProjectId);

        await LoginAsync("SITE_QS");
        var body = await GetOkAsync(url);
        body.GetProperty("groups").GetArrayLength().Should().Be(2);
        body.GetProperty("contractId").GetInt32().Should().Be(fixture.ContractId);
        body.GetProperty("percent").GetDecimal().Should().Be(50m);
        body.GetProperty("unassignedBatchCount").GetInt32().Should().Be(1);
        (await GetOkAsync($"{url}?contractId={otherContract}")).GetProperty("percent").GetDecimal().Should().Be(20m);
        await ExpectCodeAsync($"{url}?contractId={thirdContract}", "BOQ_COMPARISON_CONTRACT_INVALID");

        using var hidden = await Client.GetAsync(Url(stranger.ProjectId));
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // The Project figure weighs every line of every table: (10 x 50% + 30 x 20%) / 40.
        var rollup = await QuantityAsync(fixture.ProjectId);
        rollup.State.Should().Be("Ready");
        rollup.Percent.Should().Be(27.5m);
    }

    [Fact]
    public async Task Comparison_MeasuresAgainstTheBoqThatLimitsBilling()
    {
        // Contract A billed against the shared BOQ, which froze it, then got its own larger one.
        var split = await SeedAsync(async (_, context) => await SharedThenOwnBoqAsync(context, secondBills: false));
        var shared = await SeedAsync(async (_, context) => await SharedThenOwnBoqAsync(context, secondBills: true));
        await LoginAsync("SITE_QS");

        var body = await GetOkAsync(Url(split.ProjectId));
        body.GetProperty("groups").GetArrayLength().Should().Be(2);
        body.GetProperty("baselineFrozen").GetBoolean().Should().BeTrue();
        body.GetProperty("percent").GetDecimal().Should().Be(50m);

        // Both contracts are still billed against the shared BOQ, so there is one table.
        var one = await GetOkAsync(Url(shared.ProjectId));
        one.GetProperty("groups").GetArrayLength().Should().Be(1);
        one.GetProperty("percent").GetDecimal().Should().Be(60m);
    }

    [Fact]
    public async Task ProjectFigure_HasNoDataBeforeAnyApprovedBatch()
    {
        var fixture = await SeedAsync(async (_, context) =>
        {
            var contract = await context.ContractAsync("HD-NEW");
            await context.BoqAsync(contract.Id, 10, Line("CONCRETE", 10m, 1_000_000m));
            return contract.Id;
        });

        var quantity = await QuantityAsync(fixture.ProjectId);

        quantity.State.Should().Be("NoData");
        quantity.Percent.Should().BeNull();
        await LoginAsync("SITE_QS");
        (await GetOkAsync(Url(fixture.ProjectId))).GetProperty("certifiedValue").ValueKind
            .Should().Be(JsonValueKind.Null);
    }

    private Task<ProjectScheduleQuantityResponse> QuantityAsync(int projectId) =>
        WithDbAsync(db => new BoqComparisonService(db).QuantityAsync(projectId, CancellationToken.None));

    private static async Task<int> SharedThenOwnBoqAsync(SeedContext context, bool secondBills)
    {
        var first = await context.ContractAsync("HD-A");
        var second = await context.ContractAsync("HD-B");
        await context.BoqAsync(null, 10, Line("CONCRETE", 100m, 1_000_000m));
        await context.BatchAsync(first, ("CONCRETE", 50m, 0m, 50_000_000m));
        if (secondBills) await context.BatchAsync(second, ("CONCRETE", 10m, 0m, 10_000_000m));
        await context.BoqAsync(first.Id, 1, Line("CONCRETE", 200m, 1_000_000m));
        await context.BoqAsync(second.Id, 1, Line("CONCRETE", 40m, 1_000_000m));
        return first.Id;
    }

    [Fact]
    public async Task Comparison_ShowsForeignCurrencyMoneyInVnd()
    {
        var rate = 0m;
        var fixture = await SeedAsync(async (db, context) =>
        {
            rate = await db.SiteSettings.Select(x => x.UsdVndRate).FirstOrDefaultAsync();
            if (rate <= 0) rate = SiteSettings.DefaultUsdVndRate;
            var contract = await context.ContractAsync("HD-USD", "USD");
            await context.BoqAsync(contract.Id, 10, "USD", Line("CONCRETE", 100m, 10m));
            await context.BatchAsync(contract, ("CONCRETE", 20m, 0m, 200m));
            return contract.Id;
        });

        await LoginAsync("SITE_QS");
        var body = await GetOkAsync(Url(fixture.ProjectId));

        body.GetProperty("currentValue").GetDecimal().Should().Be(1_000m * rate);
        body.GetProperty("certifiedValue").GetDecimal().Should().Be(200m * rate);
        body.GetProperty("percent").GetDecimal().Should().Be(20m);
    }

    [Fact]
    public async Task Comparison_SaysWhenThereIsNoContractBoq()
    {
        var fixture = await SeedAsync(async (_, context) =>
        {
            var contract = await context.ContractAsync("HD-A");
            await context.BatchAsync(contract, ("CONCRETE", 5m, 0m, 5_000_000m));
            return contract.Id;
        });

        await LoginAsync("SITE_QS");
        var body = await GetOkAsync(Url(fixture.ProjectId));

        body.GetProperty("state").GetString().Should().Be("NoApprovedBoq");
        body.GetProperty("percent").ValueKind.Should().Be(JsonValueKind.Null);
        body.GetProperty("lines").GetArrayLength().Should().Be(0);
    }

    private static string Url(int projectId) =>
        $"/api/operational-projects/{projectId}/construction/boq-comparison";

    internal static ProjectBoqLine Line(string code, decimal quantity, decimal price, string unit = "m3") => new()
    {
        ItemCode = code,
        Description = code,
        Unit = unit,
        ApprovedQuantity = quantity,
        BudgetUnitPrice = price,
        Amount = quantity * price,
    };

    private async Task<JsonElement> GetOkAsync(string url)
    {
        using var response = await Client.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private async Task ExpectCodeAsync(string url, string code)
    {
        using var response = await Client.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, body);
        JsonDocument.Parse(body).RootElement.GetProperty("code").GetString().Should().Be(code);
    }

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private sealed record Fixture(int ProjectId, int ContractId);

    private Task<Fixture> SeedAsync(Func<AppDbContext, SeedContext, Task<int>> seed, bool withMembers = true) =>
        WithDbAsync(async db =>
        {
            var pm = await PendingApprovalFixture.UserIdAsync(db, "PM");
            var customer = new Customer { Type = CustomerType.Company, Name = "BOQ customer", SourceCode = "referral" };
            var project = new OperationalProject
            {
                Code = UniqueSlug("PJ-BOQ").ToUpperInvariant(),
                Name = "Nhà xưởng so sánh khối lượng",
                Customer = customer,
                ProjectManagerUserId = pm,
                Status = OperationalProjectStatus.Active,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            if (withMembers)
            {
                foreach (var role in new[] { "SITE_QS", "SITE_COMMANDER" })
                {
                    db.OperationalProjectMembers.Add(new OperationalProjectMember
                    {
                        OperationalProjectId = project.Id,
                        UserId = await PendingApprovalFixture.UserIdAsync(db, role),
                        Position = "Project team",
                        StartedAt = DateTime.UtcNow.AddMinutes(-1),
                        CreatedByUserId = pm,
                        UpdatedByUserId = pm,
                    });
                }
                await db.SaveChangesAsync();
            }
            var contractId = await seed(db, new SeedContext(db, project.Id, customer.Id, pm));
            await db.SaveChangesAsync();
            return new Fixture(project.Id, contractId);
        });

    internal sealed class SeedContext(AppDbContext db, int projectId, int customerId, int userId)
    {
        private int _revision;

        public async Task<Contract> ContractAsync(string prefix, string currency = "VND")
        {
            var contract = new Contract
            {
                ContractNumber = UniqueSlug(prefix).ToUpperInvariant(),
                CustomerId = customerId,
                OperationalProjectId = projectId,
                Direction = ContractDirection.Upstream,
                Type = ContractType.Construction,
                Status = ContractStatus.InProgress,
                Currency = currency,
                SignedDate = DateTime.UtcNow.AddDays(-20),
                Value = 900_000_000m,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            return contract;
        }

        public Task<ProjectBoqRevision> BoqAsync(int? contractId, int approvedDaysAgo, params ProjectBoqLine[] lines) =>
            BoqAsync(contractId, approvedDaysAgo, "VND", lines);

        public async Task<ProjectBoqRevision> BoqAsync(
            int? contractId, int approvedDaysAgo, string currency, params ProjectBoqLine[] lines)
        {
            var revision = new ProjectBoqRevision
            {
                OperationalProjectId = projectId,
                UpstreamContractId = contractId,
                RevisionNumber = ++_revision,
                Currency = currency,
                Status = ProjectBoqRevisionStatus.Approved,
                PreparedByUserId = userId,
                ApprovedByUserId = userId,
                ApprovedAt = DateTime.UtcNow.AddDays(-approvedDaysAgo),
                Lines = [.. lines],
            };
            db.ProjectBoqRevisions.Add(revision);
            await db.SaveChangesAsync();
            return revision;
        }

        public VariationOrder Variation(
            Contract contract, ProjectBoqRevision source, params (string Code, decimal Delta)[] lines) => new()
            {
                OperationalProjectId = projectId,
                ContractId = contract.Id,
                Number = 1,
                Title = "Mở rộng móng",
                Reason = "chủ đầu tư yêu cầu",
                Status = VariationOrderStatus.Approved,
                SourceBoqRevisionId = source.Id,
                PreparedByUserId = userId,
                ApprovedByUserId = userId,
                ApprovedAt = DateTime.UtcNow.AddDays(-5),
                Lines = [.. lines.Select(line => new VariationOrderLine
                {
                    ItemCode = line.Code, Description = line.Code, Unit = "m3", QuantityDelta = line.Delta,
                    UnitPrice = 1_000_000m, Amount = line.Delta * 1_000_000m,
                })],
            };

        public async Task BatchAsync(Contract contract,
            (string Code, decimal Quantity, decimal Waiting, decimal Amount) line,
            Action<ConstructionQsBatch>? change = null)
        {
            var batch = new ConstructionQsBatch
            {
                OperationalProjectId = projectId,
                Code = UniqueSlug("QS").ToUpperInvariant(),
                Direction = ConstructionQsDirection.Upstream,
                Status = ConstructionReviewStatus.CmApproved,
                ContractId = contract.Id,
                WbsCode = "WBS-01",
                PeriodFrom = new DateTime(2026, 8, 1),
                PeriodTo = new DateTime(2026, 8, 31),
                Description = "Đợt 1",
                CreatedByUserId = userId,
                LastEditedByUserId = userId,
                SubmittedAt = DateTime.UtcNow.AddDays(-3),
                IsActiveLineage = true,
            };
            change?.Invoke(batch);
            db.ConstructionQsBatches.Add(batch);
            await db.SaveChangesAsync();
            db.ConstructionQsBatchLines.Add(new ConstructionQsBatchLine
            {
                ConstructionQsBatchId = batch.Id,
                ItemCode = line.Code,
                Description = line.Code,
                Unit = "m3",
                Quantity = line.Quantity,
                PendingVoQuantity = line.Waiting,
                UnitPrice = line.Quantity == 0 ? 0 : line.Amount / line.Quantity,
                Amount = line.Amount,
            });
            await db.SaveChangesAsync();
        }
    }
}
