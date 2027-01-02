using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Constants;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// End-to-end coverage for <c>ContractsController</c> — CRUD, RBAC scoping
/// (Sales sees only own, Manager sees all), duplicate handling, validation.
/// NIH-102 scope: list + minimal CRUD. Payment milestones / VOs are follow-up.
/// </summary>
public class ContractsControllerTests : IntegrationTestBase
{
    public ContractsControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    private readonly Dictionary<int, int> _approvedQuoteIds = new();

    private async Task<int> CreateCustomerAsync(bool createOperationalProject = true)
    {
        var payload = new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Contract Test " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new
            {
                fullName = "Contact",
                email = $"contract-{Guid.NewGuid():N}@example.test",
                isPrimary = true,
            },
        };
        var res = await Client.PostAsJsonAsync("/api/customers", payload);
        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        var customerId = (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
        if (createOperationalProject)
        {
            await WithDbAsync(async db =>
            {
                db.OperationalProjects.Add(new OperationalProject
                {
                    Code = $"PJ-CT-{Guid.NewGuid():N}"[..20],
                    Name = $"Contract project {Guid.NewGuid():N}",
                    CustomerId = customerId,
                });
                await db.SaveChangesAsync();
            });
        }
        await SeedApprovedQuoteAsync(customerId);
        return customerId;
    }

    private async Task SeedApprovedQuoteAsync(int customerId)
    {
        _approvedQuoteIds[customerId] = await WithDbAsync(async db =>
        {
            var opportunity = new Opportunity
            {
                Name = $"Customer quotation for contract {Guid.NewGuid():N}",
                CustomerId = customerId,
                Stage = OpportunityStage.Proposal,
            };
            var quote = new Quote
            {
                Code = $"QT-CONTRACT-{Guid.NewGuid():N}",
                Opportunity = opportunity,
                Customer = opportunity.Customer,
                CustomerId = opportunity.CustomerId,
                // A contract can only take a quote its author may read.
                OwnerUserId = UserIdOf(Client),
                OperationalProjectId = await db.OperationalProjects
                    .Where(project => project.CustomerId == customerId)
                    .Select(project => (int?)project.Id).FirstOrDefaultAsync(),
                Status = QuoteStatus.Approved,
            };
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
            if (quote.OperationalProjectId.HasValue)
            {
                var financeGroupId = await db.RoleGroups.Where(group => group.Code == "FINANCE")
                    .Select(group => group.Id).SingleAsync();
                var accountantId = await db.Users.Where(user => user.RoleEntity != null &&
                    user.RoleEntity.Code == "ACCOUNTANT").Select(user => user.Id).SingleAsync();
                db.DepartmentWorkPackages.Add(new DepartmentWorkPackage
                {
                    Code = $"FIN-QUOTE-{Guid.NewGuid():N}",
                    Name = "Rà soát điều kiện hợp đồng",
                    Kind = WorkPackageKind.Internal,
                    Purpose = WorkPackagePurpose.FinanceCommercialReview,
                    OperationalProjectId = quote.OperationalProjectId,
                    SourceQuoteId = quote.Id,
                    DepartmentRoleGroupId = financeGroupId,
                    LeadUserId = accountantId,
                    CreatedByUserId = accountantId,
                    UpdatedByUserId = accountantId,
                    FinanceReview = new DepartmentFinanceReview
                    {
                        Status = FinanceReviewStatus.Approved,
                        ReviewedQuoteVersion = quote.Version,
                        ReviewedAt = DateTime.UtcNow,
                        CreatedByUserId = accountantId,
                        UpdatedByUserId = accountantId,
                    },
                });
                await db.SaveChangesAsync();
            }
            return quote.Id;
        });
    }

    private object ContractBody(int customerId, string status = "Draft", decimal value = 100_000_000)
        => new
        {
            customerId,
            ownerUserId = UserIdOf(Client),
            direction = "Upstream",
            type = "DesignAndBuild",
            quoteId = _approvedQuoteIds.GetValueOrDefault(customerId),
            status,
            value,
            signedDate = "2026-06-01T00:00:00Z",
        };

    [Fact]
    public async Task Detail_ReadsTheSiteDetailsOfItsProject()
    {
        // NICON feedback row 25: the contract shows the project's address, type of works,
        // sector and area without typing them again.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        await WithDbAsync(async db =>
        {
            var project = await db.Contracts.Where(c => c.Id == contractId).Select(c => c.OperationalProject!).SingleAsync();
            project.SiteAddress = "Lô C5, KCN Tân Uyên, Bình Dương";
            project.ConstructionKind = ProjectConstructionKind.Renovation;
            project.BusinessSectorCode = "food-beverage";
            project.SiteAreaM2 = 12500.5m;
            return await db.SaveChangesAsync();
        });

        var detail = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}"));

        var site = detail.GetProperty("projectSite");
        site.GetProperty("siteAddress").GetString().Should().Be("Lô C5, KCN Tân Uyên, Bình Dương");
        site.GetProperty("constructionKind").GetString().Should().Be("Renovation");
        site.GetProperty("businessSectorCode").GetString().Should().Be("food-beverage");
        site.GetProperty("siteAreaM2").GetDecimal().Should().Be(12500.5m);
    }

    [Fact]
    public async Task Export_CarriesTheSiteDetailsOfProjectsTheCallerMayOpen()
    {
        // NICON feedback row 25: "Khi xuất file excel: Truy xuất được tất cả các thông tin trên".
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        var projectId = await WithDbAsync(async db =>
        {
            var project = await db.Contracts.Where(c => c.Id == contractId).Select(c => c.OperationalProject!).SingleAsync();
            project.SiteAddress = "Lô C5, KCN Tân Uyên, Bình Dương";
            project.ConstructionKind = ProjectConstructionKind.NewBuild;
            project.BusinessSectorCode = "food-beverage";
            project.SiteAreaM2 = 12500m;
            await db.SaveChangesAsync();
            return project.Id;
        });

        var export = await ReadJsonAsync(await Client.GetAsync(
            $"/api/contracts/export-data?direction=Upstream&operationalProjectId={projectId}"));

        var site = export.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("id").GetInt32() == contractId).GetProperty("projectSite");
        site.GetProperty("siteAddress").GetString().Should().Be("Lô C5, KCN Tân Uyên, Bình Dương");
        site.GetProperty("constructionKind").GetString().Should().Be("NewBuild");
        site.GetProperty("businessSectorCode").GetString().Should().Be("food-beverage");
        site.GetProperty("siteAreaM2").GetDecimal().Should().Be(12500m);
    }

    [Fact]
    public async Task Export_LeavesOutSiteDetails_OfAProjectTheCallerCannotOpen()
    {
        // The contract's Sales owner reads the contract, but the project belongs to someone else.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        await WithDbAsync(async db =>
        {
            var sale = await db.Users.SingleAsync(u => u.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SALE"]);
            var contract = await db.Contracts.Include(c => c.OperationalProject).SingleAsync(c => c.Id == contractId);
            contract.OwnerUserId = sale.Id;
            contract.OperationalProject!.SiteAddress = "Khu đô thị Sunbay, Nha Trang";
            return await db.SaveChangesAsync();
        });
        using var saleClient = Factory.CreateClient();
        await AuthTestHelper.AuthenticateAsync(saleClient, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        var export = await ReadJsonAsync(await saleClient.GetAsync("/api/contracts/export-data?direction=Upstream"));

        var row = export.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetInt32() == contractId);
        row.GetProperty("projectSite").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Create_FromQuoteWithoutOpportunity_LinksQuoteOpportunity()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var quoteId = _approvedQuoteIds[customerId];
        var opportunityId = await WithDbAsync(db => db.Quotes.Where(q => q.Id == quoteId).Select(q => q.OpportunityId).SingleAsync());
        var response = await Client.PostAsJsonAsync("/api/contracts", ContractBody(customerId));
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var contract = await ReadJsonAsync(response);
        contract.GetProperty("opportunityId").ValueKind.Should().Be(JsonValueKind.Number);
        contract.GetProperty("opportunityId").GetInt32().Should().Be(opportunityId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Update_FromQuoteWithoutOpportunity_LinksQuoteOpportunity(bool legacyQuoteLink)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var quoteId = _approvedQuoteIds[customerId];
        var opportunityId = await WithDbAsync(db => db.Quotes.Where(q => q.Id == quoteId).Select(q => q.OpportunityId).SingleAsync());
        var created = await Client.PostAsJsonAsync("/api/contracts", new { ownerUserId = UserIdOf(Client), customerId, direction = "Upstream", type = "DesignAndBuild", status = "Draft", value = 100_000_000 });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var contract = await ReadJsonAsync(created);
        if (legacyQuoteLink)
        {
            await WithDbAsync(async db =>
            {
                var entity = await db.Contracts.SingleAsync(item => item.Id == contract.GetProperty("id").GetInt32());
                entity.QuoteId = quoteId;
                await db.SaveChangesAsync();
            });
            contract = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contract.GetProperty("id").GetInt32()}"));
        }
        var response = await Client.PutAsJsonAsync($"/api/contracts/{contract.GetProperty("id").GetInt32()}", new
        {
            customerId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = "Draft",
            value = 100_000_000,
            quoteId,
            rowVersion = contract.GetProperty("rowVersion").GetString(),
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await ReadJsonAsync(response)).GetProperty("opportunityId").GetInt32().Should().Be(opportunityId);
    }

    [Fact]
    public async Task Create_FromQuoteAndDifferentOpportunity_IsRejected()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var otherOpportunityId = await WithDbAsync(async db =>
        {
            var opportunity = new Opportunity { Name = "Cơ hội khác của khách hàng", CustomerId = customerId };
            db.Opportunities.Add(opportunity);
            await db.SaveChangesAsync();
            return opportunity.Id;
        });
        var response = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = "Draft",
            value = 100_000_000,
            quoteId = _approvedQuoteIds[customerId],
            opportunityId = otherOpportunityId,
        });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Contracts.CountAsync(item => item.CustomerId == customerId))).Should().Be(0);
    }

    [Fact]
    public async Task Sign_RequiresApprovedFinanceReviewOfSourceQuoteVersion()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var created = await Client.PostAsJsonAsync("/api/contracts", ContractBody(customerId));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var contract = await ReadJsonAsync(created);
        await WithDbAsync(async db =>
        {
            var review = await db.DepartmentFinanceReviews.SingleAsync(item =>
                item.WorkPackage.SourceQuoteId == _approvedQuoteIds[customerId]);
            review.ReviewedQuoteVersion = 0;
            await db.SaveChangesAsync();
        });
        var response = await Client.PostAsJsonAsync(
            $"/api/contracts/{contract.GetProperty("id").GetInt32()}/transition",
            new { newStatus = "Signed", rowVersion = contract.GetProperty("rowVersion").GetString() });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var unchanged = await ReadJsonAsync(await Client.GetAsync(
            $"/api/contracts/{contract.GetProperty("id").GetInt32()}"));
        unchanged.GetProperty("status").GetString().Should().Be("Draft");
    }

    [Fact]
    public async Task List_WithoutAuth_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/contracts")).StatusCode
            .Should().Be(HttpStatusCode.Unauthorized);
        (await Client.GetAsync("/api/contracts/export-data?direction=Upstream")).StatusCode
            .Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsSalesManager_ReturnsOkShape()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var res = await Client.GetAsync("/api/contracts");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);
        body.GetProperty("items").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Array);
        body.GetProperty("total").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Number);
    }

    [Fact]
    public async Task GetAndList_ContractCreatedFromWonTender_ReturnSourceTenderLink()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var seeded = await WithDbAsync(async db =>
        {
            var customer = new Customer
            {
                Type = CustomerType.Individual,
                Name = $"Tender contract customer {Guid.NewGuid():N}",
            };
            var olderTender = new Tender
            {
                Code = $"TD-{Guid.NewGuid():N}"[..18],
                Name = "Gói thầu cũ cùng cơ hội",
                Customer = customer,
                InvitationSource = "Direct",
                InvitationReceivedByUserId = 1,
                SubmissionDeadline = DateTime.UtcNow.AddDays(20),
                Status = TenderStatus.Won,
                ClosedAt = DateTime.UtcNow.AddDays(-1),
            };
            var sourceTender = new Tender
            {
                Code = $"TD-{Guid.NewGuid():N}"[..18],
                Name = "Gói thầu nhà máy nguồn",
                Customer = customer,
                InvitationSource = "Direct",
                InvitationReceivedByUserId = 1,
                SubmissionDeadline = DateTime.UtcNow.AddDays(30),
                Status = TenderStatus.Won,
                ClosedAt = DateTime.UtcNow,
            };
            var opportunity = new Opportunity
            {
                Name = "Cơ hội thương thảo sau trúng thầu",
                Customer = customer,
            };
            db.AddRange(olderTender, sourceTender, opportunity);
            await db.SaveChangesAsync();
            olderTender.WonOpportunityId = opportunity.Id;
            sourceTender.WonOpportunityId = opportunity.Id;
            var contract = new Contract
            {
                ContractNumber = $"HD-{Guid.NewGuid():N}"[..18],
                Customer = customer,
                Opportunity = opportunity,
                Direction = ContractDirection.Upstream,
                Type = ContractType.DesignAndBuild,
                Status = ContractStatus.Draft,
                Value = 100_000_000,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            return (contract.Id, contract.ContractNumber, sourceTender.Id, sourceTender.Code);
        });
        var (contractId, contractNumber, sourceTenderId, sourceTenderCode) = seeded;

        var response = await Client.GetAsync($"/api/contracts/{contractId}");

        response.EnsureSuccessStatusCode();
        var body = await ReadJsonAsync(response);
        body.GetProperty("sourceTenderId").GetInt32().Should().Be(sourceTenderId);
        body.GetProperty("sourceTenderCode").GetString().Should().Be(sourceTenderCode);
        body.GetProperty("sourceTenderName").GetString().Should().Be("Gói thầu nhà máy nguồn");

        var listResponse = await Client.GetAsync($"/api/contracts?search={contractNumber}");
        listResponse.EnsureSuccessStatusCode();
        var listedContract = (await ReadJsonAsync(listResponse))
            .GetProperty("items")
            .EnumerateArray()
            .Single(item => item.GetProperty("id").GetInt32() == contractId);
        listedContract.GetProperty("sourceTenderId").GetInt32().Should().Be(sourceTenderId);
        listedContract.GetProperty("sourceTenderCode").GetString().Should().Be(sourceTenderCode);
        listedContract.GetProperty("sourceTenderName").GetString().Should().Be("Gói thầu nhà máy nguồn");
    }

    [Fact]
    public async Task PhaseFilters_CountWithinOwnerAndDirection_AndKeepStatusAndExportFilters()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var otherOwnerId = UserIdOf(Client);
        var ownerId = await SeededUserIdAsync("SALE");
        await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(row => row.CustomerId == customerId);
            var vendor = new Vendor
            {
                VendorCode = $"PHASE-{Guid.NewGuid():N}"[..20],
                CompanyName = "Phase filter supplier",
                VendorType = VendorType.Supplier,
            };
            var inputs = new[]
            {
                (ContractStatus.Signed, ContractDirection.Upstream, ownerId),
                (ContractStatus.InProgress, ContractDirection.Upstream, ownerId),
                (ContractStatus.Draft, ContractDirection.Upstream, ownerId),
                (ContractStatus.Cancelled, ContractDirection.Upstream, ownerId),
                (ContractStatus.Settled, ContractDirection.Upstream, otherOwnerId),
                (ContractStatus.Liquidated, ContractDirection.Downstream, ownerId),
            };
            db.Contracts.AddRange(inputs.Select(item => new Contract
            {
                ContractNumber = $"HD-{Guid.NewGuid():N}",
                CustomerId = customerId,
                OperationalProject = project,
                OwnerUserId = item.Item3,
                Direction = item.Item2,
                Type = item.Item2 == ContractDirection.Upstream ? ContractType.Construction : ContractType.Supply,
                Vendor = item.Item2 == ContractDirection.Downstream ? vendor : null,
                Status = item.Item1,
            }));
            await db.SaveChangesAsync();
        });

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var scope = $"customerId={customerId}&direction=Upstream";
        var list = await ReadJsonAsync(await Client.GetAsync($"/api/contracts?{scope}&phase=Execution&pageSize=1"));
        list.GetProperty("total").GetInt32().Should().Be(2);
        list.GetProperty("items").GetArrayLength().Should().Be(1);
        var counts = list.GetProperty("phaseCounts");
        counts.EnumerateObject().Select(item => item.Name).Should().BeEquivalentTo("Execution", "Negotiation");
        counts.GetProperty("Execution").GetInt32().Should().Be(2);
        counts.GetProperty("Negotiation").GetInt32().Should().Be(1);
        list.GetProperty("statusCounts").GetProperty("Cancelled").GetInt32().Should().Be(1);

        var status = await ReadJsonAsync(await Client.GetAsync($"/api/contracts?{scope}&status=Cancelled"));
        status.GetProperty("items").EnumerateArray().Single().GetProperty("phase").ValueKind
            .Should().Be(JsonValueKind.Null);
        var export = await ReadJsonAsync(await Client.GetAsync(
            $"/api/contracts/export-data?{scope}&phase=Execution&status=Signed"));
        export.GetProperty("items").EnumerateArray().Single().GetProperty("status").GetString().Should().Be("Signed");
    }

    [Fact]
    public async Task Warranty_ReadsLatestApprovedGateSixDateAndRespectsExemptProjects()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var ownerId = UserIdOf(Client);
        var (contractId, projectId) = await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(row => row.CustomerId == customerId);
            var contract = new Contract
            {
                ContractNumber = $"HD-{Guid.NewGuid():N}",
                CustomerId = customerId,
                OperationalProject = project,
                OwnerUserId = ownerId,
                Type = ContractType.Construction,
                Status = ContractStatus.Settled,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            return (contract.Id, project.Id);
        });
        var route = $"/api/contracts/{contractId}";
        var date = new DateOnly(2027, 12, 15);

        Task AddGateAsync(ProjectClosureGateKind kind, ProjectClosureGateStatus status, DateOnly? warrantyEndsOn) =>
            WithDbAsync(async db =>
            {
                db.ProjectClosureGates.Add(new ProjectClosureGate
                {
                    OperationalProjectId = projectId,
                    Gate = kind,
                    Status = status,
                    SubmittedByUserId = ownerId,
                    ApproverUserId = ownerId,
                    DecidedByUserId = status == ProjectClosureGateStatus.Pending ? null : ownerId,
                    DecidedAt = status == ProjectClosureGateStatus.Pending ? null : DateTime.UtcNow,
                    WarrantyEndsOn = warrantyEndsOn,
                });
                await db.SaveChangesAsync();
            });

        await AddGateAsync(ProjectClosureGateKind.HandoverSettlement, ProjectClosureGateStatus.Rejected, date);
        await AddGateAsync(ProjectClosureGateKind.ProjectClose, ProjectClosureGateStatus.Approved, date);
        await AddGateAsync(ProjectClosureGateKind.HandoverSettlement, ProjectClosureGateStatus.Approved, null);
        var pending = await ReadJsonAsync(await Client.GetAsync(route));
        pending.GetProperty("warrantyEndsOn").ValueKind.Should().Be(JsonValueKind.Null);
        pending.GetProperty("gateSixNotApplicable").GetBoolean().Should().BeFalse();

        await WithDbAsync(async db =>
        {
            var contract = await db.Contracts.SingleAsync(row => row.Id == contractId);
            contract.Type = ContractType.Design;
            await db.SaveChangesAsync();
        });
        var exempt = await ReadJsonAsync(await Client.GetAsync(route));
        exempt.GetProperty("gateSixNotApplicable").GetBoolean().Should().BeTrue();

        await WithDbAsync(async db =>
        {
            var contract = await db.Contracts.SingleAsync(row => row.Id == contractId);
            contract.Type = ContractType.Construction;
            var gate = await db.ProjectClosureGates.SingleAsync(row =>
                row.OperationalProjectId == projectId && row.Gate == ProjectClosureGateKind.HandoverSettlement
                && row.Status == ProjectClosureGateStatus.Approved);
            gate.WarrantyEndsOn = date;
            await db.SaveChangesAsync();
        });
        var approved = await ReadJsonAsync(await Client.GetAsync(route));
        approved.GetProperty("warrantyEndsOn").GetString().Should().Be("2027-12-15");
        var list = await ReadJsonAsync(await Client.GetAsync($"/api/contracts?customerId={customerId}&phase=Completion"));
        list.GetProperty("items").EnumerateArray().Single().GetProperty("warrantyEndsOn")
            .GetString().Should().Be("2027-12-15");

        // A sale written after the gate, a design sale and an open sale never borrow that date.
        async Task<JsonElement> ReadAfterAsync(Action<Contract> change)
        {
            await WithDbAsync(async db =>
            {
                change(await db.Contracts.SingleAsync(row => row.Id == contractId));
                await db.SaveChangesAsync();
            });
            return await ReadJsonAsync(await Client.GetAsync(route));
        }

        foreach (var (change, notApplicable) in new (Action<Contract>, bool)[]
        {
            (row => row.CreatedAt = DateTime.UtcNow.AddDays(1), false),
            (row => { row.CreatedAt = DateTime.UtcNow.AddDays(-1); row.Status = ContractStatus.UnderReview; }, false),
            (row => { row.Status = ContractStatus.Settled; row.Type = ContractType.Design; }, true),
        })
        {
            var other = await ReadAfterAsync(change);
            other.GetProperty("warrantyEndsOn").ValueKind.Should().Be(JsonValueKind.Null);
            other.GetProperty("gateSixNotApplicable").GetBoolean().Should().Be(notApplicable);
        }
    }

    [Fact]
    public async Task List_AsAccountant_ReturnsContractsAcrossSalesOwners()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var projectId = await WithDbAsync(db => db.OperationalProjects
            .Where(project => project.CustomerId == customerId)
            .Select(project => project.Id)
            .SingleAsync());
        var create = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            operationalProjectId = projectId,
            direction = "Upstream",
            quoteId = _approvedQuoteIds[customerId],
            type = "DesignAndBuild",
            status = "Draft",
            value = 250_000_000,
            endDate = "2026-12-31T18:00:00Z",
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
        var contractId = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();

        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        var response = await Client.GetAsync(
            $"/api/contracts?direction=Upstream&operationalProjectId={projectId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(response);
        body.GetProperty("items").EnumerateArray()
            .Should().Contain(item => item.GetProperty("id").GetInt32() == contractId);

        var endDateFiltered = await Client.GetAsync(
            $"/api/contracts?direction=Upstream&endFrom=2026-12-31&endTo=2026-12-31&operationalProjectId={projectId}");
        endDateFiltered.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(endDateFiltered)).GetProperty("items").EnumerateArray()
            .Should().Contain(item => item.GetProperty("id").GetInt32() == contractId);

        var options = await Client.GetAsync("/api/contracts/filter-options?direction=Upstream");
        options.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(options)).GetProperty("projects").EnumerateArray()
            .Should().Contain(item => item.GetProperty("id").GetInt32() == projectId);

        var export = await Client.GetAsync(
            $"/api/contracts/export-data?direction=Upstream&operationalProjectId={projectId}");
        export.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(export)).GetProperty("items").EnumerateArray()
            .Should().Contain(item => item.GetProperty("id").GetInt32() == contractId);

        var detail = await Client.GetAsync($"/api/contracts/{contractId}?direction=Upstream");
        detail.StatusCode.Should().Be(HttpStatusCode.OK);

        var unscoped = await Client.GetAsync("/api/contracts");
        unscoped.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(unscoped)).GetProperty("items").EnumerateArray()
            .Should().NotContain(item => item.GetProperty("id").GetInt32() == contractId);
    }

    [Fact]
    public async Task List_AsProjectMember_ReadsTheRequestedProjectsContractsOnly()
    {
        // The procurement officer holds plain crm.contracts.view (own rows
        // only) but must read the signed upstream contract of the project they
        // work on when creating its execution BOQ.
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var memberCustomerId = await CreateCustomerAsync();
        var otherCustomerId = await CreateCustomerAsync();
        var memberProjectId = await WithDbAsync(db => db.OperationalProjects
            .Where(project => project.CustomerId == memberCustomerId)
            .Select(project => project.Id)
            .SingleAsync());
        var otherProjectId = await WithDbAsync(db => db.OperationalProjects
            .Where(project => project.CustomerId == otherCustomerId)
            .Select(project => project.Id)
            .SingleAsync());

        var memberContractId = await CreateProjectContractAsync(memberCustomerId, memberProjectId);
        var otherContractId = await CreateProjectContractAsync(otherCustomerId, otherProjectId);

        var memberPhone = await WithDbAsync(async db =>
        {
            var adminId = await db.Users
                .Where(item => item.RoleEntity != null && item.RoleEntity.Code == "SUPER_ADMIN")
                .Select(item => item.Id)
                .FirstAsync();
            var member = await db.Users
                .Where(item => item.RoleEntity != null && item.RoleEntity.Code == "PROCUREMENT" && item.IsActive)
                .Select(item => new { item.Id, item.PhoneNumber })
                .FirstAsync();
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = memberProjectId,
                UserId = member.Id,
                Position = "Procurement",
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = adminId,
                UpdatedByUserId = adminId,
            });
            await db.SaveChangesAsync();
            return member.PhoneNumber;
        });

        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsync(client, memberPhone, TestDataSeeder.DefaultPassword));

        var scoped = await Client.GetAsync($"/api/contracts?operationalProjectId={memberProjectId}");
        scoped.StatusCode.Should().Be(HttpStatusCode.OK);
        var scopedItems = (await ReadJsonAsync(scoped)).GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetInt32())
            .ToList();
        scopedItems.Should().Contain(memberContractId);
        scopedItems.Should().NotContain(otherContractId);

        // Membership only widens the read for the project the caller names.
        var otherScoped = await Client.GetAsync($"/api/contracts?operationalProjectId={otherProjectId}");
        otherScoped.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(otherScoped)).GetProperty("items").EnumerateArray()
            .Should().NotContain(item => item.GetProperty("id").GetInt32() == otherContractId);

        var unscoped = await Client.GetAsync("/api/contracts");
        unscoped.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(unscoped)).GetProperty("items").EnumerateArray()
            .Should().NotContain(item => item.GetProperty("id").GetInt32() == memberContractId);

        (await Client.GetAsync($"/api/contracts/{memberContractId}")).StatusCode
            .Should().Be(HttpStatusCode.OK);
        (await Client.GetAsync($"/api/contracts/{otherContractId}")).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
    }

    private async Task<int> CreateProjectContractAsync(int customerId, int operationalProjectId)
    {
        var create = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            operationalProjectId,
            direction = "Upstream",
            quoteId = _approvedQuoteIds[customerId],
            type = "DesignAndBuild",
            status = "Draft",
            value = 150_000_000,
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
        return (await ReadJsonAsync(create)).GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task DownstreamPortfolio_AsAccountant_IsScopedAndReadOnly()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var projectId = await WithDbAsync(db => db.OperationalProjects
            .Where(project => project.CustomerId == customerId)
            .Select(project => project.Id)
            .SingleAsync());
        var vendor = await WithDbAsync(async db =>
        {
            var userId = await db.Users.Select(user => user.Id).FirstAsync();
            var entity = new Vendor
            {
                ApprovedAt = DateTime.UtcNow,
                VendorCode = $"INPUT-{Guid.NewGuid():N}"[..20],
                CompanyName = "Portfolio supplier and subcontractor",
                VendorType = VendorType.Both,
                CreatedByUserId = userId,
            };
            db.Vendors.Add(entity);
            await db.SaveChangesAsync();
            return entity;
        });

        async Task<int> CreateAsync(string type, decimal value)
        {
            var response = await Client.PostAsJsonAsync("/api/contracts", new
            {
                ownerUserId = UserIdOf(Client),
                customerId,
                operationalProjectId = projectId,
                direction = "Downstream",
                type,
                vendorId = vendor.Id,
                status = "Draft",
                value,
                endDate = "2026-12-31T00:00:00Z",
            });
            response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
            return (await ReadJsonAsync(response)).GetProperty("id").GetInt32();
        }

        var supplyId = await CreateAsync("Supply", 125_000_000);
        var subcontractId = await CreateAsync("Subcontract", 275_000_000);

        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        var list = await Client.GetAsync(
            $"/api/contracts?direction=Downstream&operationalProjectId={projectId}&vendorId={vendor.Id}");
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var items = (await ReadJsonAsync(list)).GetProperty("items").EnumerateArray().ToList();
        items.Select(item => item.GetProperty("id").GetInt32())
            .Should().Contain([supplyId, subcontractId]);
        items.Should().OnlyContain(item =>
            item.GetProperty("direction").GetString() == "Downstream" &&
            item.GetProperty("operationalProjectId").GetInt32() == projectId);

        var options = await Client.GetAsync("/api/contracts/filter-options?direction=Downstream");
        options.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(options)).GetProperty("projects").EnumerateArray()
            .Should().Contain(item => item.GetProperty("id").GetInt32() == projectId);

        var export = await Client.GetAsync(
            $"/api/contracts/export-data?direction=Downstream&operationalProjectId={projectId}&vendorId={vendor.Id}");
        export.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(export)).GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetInt32())
            .Should().Contain([supplyId, subcontractId]);

        (await Client.GetAsync($"/api/contracts/{supplyId}?direction=Downstream"))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.GetAsync($"/api/contracts/{supplyId}?direction=Upstream"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        var unscoped = await Client.GetAsync("/api/contracts");
        unscoped.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(unscoped)).GetProperty("items").EnumerateArray()
            .Should().NotContain(item => item.GetProperty("id").GetInt32() == supplyId);

        var forbiddenCreate = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            operationalProjectId = projectId,
            direction = "Downstream",
            type = "Supply",
            vendorId = vendor.Id,
            status = "Draft",
            value = 10,
        });
        forbiddenCreate.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var forbiddenUpdate = await Client.PutAsJsonAsync($"/api/contracts/{supplyId}", new
        {
            customerId,
            operationalProjectId = projectId,
            direction = "Downstream",
            type = "Supply",
            vendorId = vendor.Id,
            status = "Draft",
            value = 130_000_000,
            rowVersion = items.Single(item => item.GetProperty("id").GetInt32() == supplyId)
                .GetProperty("rowVersion").GetString(),
        });
        forbiddenUpdate.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var accountantUserId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["ACCOUNTANT"])
            .Select(user => user.Id)
            .SingleAsync());
        var detail = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{supplyId}?direction=Downstream"));
        var scheduleUpdate = await Client.PutAsJsonAsync($"/api/contracts/{supplyId}/milestones", new
        {
            rowVersion = detail.GetProperty("rowVersion").GetString(),
            paymentMilestones = new[]
            {
                new
                {
                    order = 1,
                    name = "Supplier advance",
                    percentValue = 100m,
                    dueDate = "2026-11-15T00:00:00Z",
                    status = "Pending",
                    responsibleAccountantUserId = accountantUserId,
                },
            },
        });
        scheduleUpdate.StatusCode.Should().Be(HttpStatusCode.OK, await scheduleUpdate.Content.ReadAsStringAsync());
        var schedule = await ReadJsonAsync(scheduleUpdate);
        schedule.GetProperty("value").GetDecimal().Should().Be(125_000_000m);
        schedule.GetProperty("paymentMilestones").GetArrayLength().Should().Be(1);
        var milestoneId = schedule.GetProperty("paymentMilestones")[0].GetProperty("id").GetInt32();

        var requested = await Client.PatchAsJsonAsync(
            $"/api/contracts/{supplyId}/milestones/{milestoneId}/status",
            new
            {
                status = "Requested",
                responsibleAccountantUserId = accountantUserId,
                rowVersion = schedule.GetProperty("rowVersion").GetString(),
            });
        requested.StatusCode.Should().Be(HttpStatusCode.OK, await requested.Content.ReadAsStringAsync());
        var requestedBody = await ReadJsonAsync(requested);
        requestedBody.GetProperty("paymentMilestones")[0].GetProperty("status").GetString()
            .Should().Be("Requested");
        requestedBody.GetProperty("contractNumber").GetString()
            .Should().Be(detail.GetProperty("contractNumber").GetString());

        var invalidSchedule = await Client.PutAsJsonAsync($"/api/contracts/{supplyId}/milestones", new
        {
            rowVersion = requestedBody.GetProperty("rowVersion").GetString(),
            paymentMilestones = new[]
            {
                new
                {
                    id = milestoneId,
                    order = 1,
                    name = "Must not persist",
                    percentValue = 90m,
                    dueDate = "2026-12-01T00:00:00Z",
                    status = "Requested",
                    responsibleAccountantUserId = accountantUserId,
                },
            },
        });
        invalidSchedule.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var staleSchedule = await Client.PutAsJsonAsync($"/api/contracts/{supplyId}/milestones", new
        {
            rowVersion = detail.GetProperty("rowVersion").GetString(),
            paymentMilestones = new[]
            {
                new
                {
                    id = milestoneId,
                    order = 1,
                    name = "Stale schedule must not persist",
                    percentValue = 100m,
                    dueDate = "2026-12-15T00:00:00Z",
                    status = "Requested",
                    responsibleAccountantUserId = accountantUserId,
                    requestedAt = requestedBody.GetProperty("paymentMilestones")[0]
                        .GetProperty("requestedAt").GetDateTime(),
                },
            },
        });
        staleSchedule.StatusCode.Should().Be(
            HttpStatusCode.Conflict,
            await staleSchedule.Content.ReadAsStringAsync());

        var unchangedMilestone = await WithDbAsync(db => db.ContractPaymentMilestones.AsNoTracking()
            .SingleAsync(item => item.Id == milestoneId));
        unchangedMilestone.Name.Should().Be("Supplier advance");
        unchangedMilestone.PercentValue.Should().Be(100m);
        unchangedMilestone.Status.Should().Be(PaymentMilestoneStatus.Requested);
        unchangedMilestone.DueDate.Should().Be(new DateTime(2026, 11, 15));
    }

    [Fact]
    public async Task DownstreamPortfolioPermission_WithoutProjectPortfolioPermission_RemainsOwnerScoped()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var projectId = await WithDbAsync(db => db.OperationalProjects
            .Where(project => project.CustomerId == customerId)
            .Select(project => project.Id)
            .SingleAsync());
        var vendorId = await WithDbAsync(async db =>
        {
            var entity = new Vendor
            {
                ApprovedAt = DateTime.UtcNow,
                VendorCode = $"SCOPE-{Guid.NewGuid():N}"[..20],
                CompanyName = "Project permission boundary supplier",
                VendorType = VendorType.Supplier,
            };
            db.Vendors.Add(entity);
            await db.SaveChangesAsync();
            return entity.Id;
        });
        var create = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            operationalProjectId = projectId,
            direction = "Downstream",
            type = "Supply",
            vendorId,
            status = "Draft",
            value = 50_000_000,
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
        var contractId = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();

        var phone = $"08{Random.Shared.Next(10_000_000, 99_999_999)}";
        await WithDbAsync(async db =>
        {
            var role = new Role
            {
                Code = $"INPUT_SCOPE_{Guid.NewGuid():N}"[..30],
                Name = "Input contract scope boundary",
                IsActive = true,
                InitialPermissionsSeeded = true,
            };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
            var permissionIds = await db.Permissions
                .Where(permission => permission.Module == "crm.contracts" &&
                    (permission.Action == "view" || permission.Action == "view.downstream.all"))
                .Select(permission => permission.Id)
                .ToListAsync();
            db.RolePermissions.AddRange(permissionIds.Select(permissionId => new RolePermission
            {
                RoleId = role.Id,
                PermissionId = permissionId,
            }));
            var user = new ApplicationUser
            {
                PhoneNumber = phone,
                FullName = "Input contract scope boundary user",
                Email = $"input-scope-{Guid.NewGuid():N}@nihome.test",
                Role = UserRole.USER,
                RoleEntityId = role.Id,
                IsActive = true,
            };
            user.PasswordHash = new PasswordService().Hash(user, TestDataSeeder.DefaultPassword);
            db.Users.Add(user);
            await db.SaveChangesAsync();
        });

        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsync(client, phone, TestDataSeeder.DefaultPassword));
        var list = await Client.GetAsync($"/api/contracts?direction=Downstream&operationalProjectId={projectId}");
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(list)).GetProperty("items").EnumerateArray()
            .Should().NotContain(item => item.GetProperty("id").GetInt32() == contractId);
        (await Client.GetAsync($"/api/contracts/{contractId}?direction=Downstream"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Get_WithMismatchedDirectionScope_ReturnsNotFound()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var create = await Client.PostAsJsonAsync("/api/contracts", ContractBody(customerId));
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync());
        var contractId = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();

        var response = await Client.GetAsync($"/api/contracts/{contractId}?direction=Downstream");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ClassificationOptions_ExcludeLegacyValue_AndDefineAllowedTypes()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));

        var response = await Client.GetAsync("/api/contracts/classification-options");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(response);
        body.GetProperty("directions").EnumerateArray().Select(item => item.GetString())
            .Should().BeEquivalentTo("Upstream", "Downstream");
        body.GetProperty("types").EnumerateArray().Select(item => item.GetString())
            .Should().NotContain("Unclassified");
        body.GetProperty("allowedTypes").GetProperty("Upstream")
            .EnumerateArray().Select(item => item.GetString())
            // Ordered: the first type is the form default, so it stays Design.
            .Should().Equal(
                "Design", "Permit", "Construction", "DesignAndPermit",
                "DesignAndBuild", "PermitAndConstruction", "DesignPermitAndConstruction", "Consulting");
        // Consulting has no design, permit or construction scope to activate.
        body.GetProperty("legalActivationTypes").EnumerateArray().Select(item => item.GetString())
            .Should().BeEquivalentTo(
                "Design", "Permit", "Construction", "DesignAndPermit",
                "DesignAndBuild", "PermitAndConstruction", "DesignPermitAndConstruction");
        body.GetProperty("allowedTypes").GetProperty("Downstream")
            .EnumerateArray().Select(item => item.GetString())
            .Should().BeEquivalentTo("Supply", "Subcontract");

        var upstream = await Client.GetAsync("/api/contracts/classification-options?direction=Upstream");
        upstream.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(upstream)).GetProperty("vendors").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task ContractAttachment_RejectsUnsupportedFilesAndWritesOutsideContractScope()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        var route = $"/api/contracts/{contractId}/attachments";
        using var invalidForm = CreateFileForm("Unsupported extension", "notes.txt");
        (await Client.PostAsync(route, invalidForm)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        using var outOfScope = CreateFileForm("Other owner's meeting notes", "notes.pdf");
        (await Client.PostAsync(route, outOfScope)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ARCHITECT"));
        using var forbidden = CreateFileForm("Meeting notes", "notes.pdf");
        (await Client.PostAsync(route, forbidden)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ContractAttachment_AcceptsFileAboveFormerTwentyMegabyteLimit()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        using var form = new MultipartFormDataContent();
        using var file = new ByteArrayContent(new byte[21 * 1024 * 1024]);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "contract-appendix.pdf");
        form.Add(new StringContent("Supporting"), "kind");

        var response = await Client.PostAsync($"/api/contracts/{contractId}/attachments", form);

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        (await ReadJsonAsync(response)).GetProperty("fileSize").GetInt64()
            .Should().Be(21 * 1024 * 1024);

        await WithDbAsync(async db =>
        {
            var settings = await db.SiteSettings.SingleAsync();
            settings.ContractMaxFileSizeMb = 10;
            await db.SaveChangesAsync();
        });
        using var rejectedForm = new MultipartFormDataContent();
        using var rejectedFile = new ByteArrayContent(new byte[11 * 1024 * 1024]);
        rejectedFile.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        rejectedForm.Add(rejectedFile, "file", "over-limit.pdf");
        rejectedForm.Add(new StringContent("Supporting"), "kind");
        var rejected = await Client.PostAsync($"/api/contracts/{contractId}/attachments", rejectedForm);
        rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(rejected)).GetProperty("message").GetString()
            .Should().Contain("10 MB");
        await WithDbAsync(async db =>
        {
            var settings = await db.SiteSettings.SingleAsync();
            settings.ContractMaxFileSizeMb = SiteSettings.DefaultContractMaxFileSizeMb;
            await db.SaveChangesAsync();
        });
    }

    /// <summary>A purchase contract owned by Cung ứng, as the vendor flow leaves it before signing.</summary>
    private async Task<int> DraftPurchaseContractAsync(decimal value)
    {
        var procurementId = await SeededUserIdAsync("PROCUREMENT");
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        return await WithDbAsync(async db =>
        {
            var contract = new Contract
            {
                ContractNumber = $"HDMV-{Guid.NewGuid():N}"[..20],
                CustomerId = customerId,
                Direction = ContractDirection.Downstream,
                Type = ContractType.Supply,
                OwnerUserId = procurementId,
                Value = value,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            return contract.Id;
        });
    }

    private Task SetProcurementLimitAsync(decimal? limit) => WithDbAsync(async db =>
    {
        (await db.SiteSettings.SingleAsync()).ProcurementApprovalLimit = limit;
        await db.SaveChangesAsync();
    });

    [Theory]
    [InlineData(500_000_000, "PM", 1_000_000_000)]
    [InlineData(2_000_000_000, "BGD", 1_000_000_000)]
    [InlineData(500_000_000, "BGD", null)]
    public async Task PurchaseContract_IsApprovedByCungUngThenPmOrBoardByLimitA_BeforeItCanBeSigned(
        decimal value, string lastRole, int? limit)
    {
        var lastStepName = lastRole == "PM" ? "Quản lý dự án duyệt" : "Ban Giám đốc duyệt";
        await SetProcurementLimitAsync(limit);
        try
        {
            var contractId = await DraftPurchaseContractAsync(value);
            var tbpId = await SeededUserIdAsync("DEPT_HEAD:PROCUREMENT");
            var lastId = await SeededUserIdAsync(lastRole);
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PROCUREMENT"));
            await AddSignedScanAsync(contractId);

            // Signing from Draft is refused: the approval comes first.
            var direct = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new { newStatus = "Signed" });
            direct.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(direct)).GetProperty("code").GetString().Should().Be("CONTRACT_REVIEW_REQUIRED");

            var chain = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}/review-chain"));
            chain.GetProperty("steps").EnumerateArray().Select(step => step.GetProperty("name").GetString())
                .Should().Equal("Trưởng bộ phận Cung ứng kiểm tra", lastStepName);

            var otherId = await SeededUserIdAsync(lastRole == "PM" ? "BGD" : "PM");
            var wrong = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/submit",
                new { reviewerUserIds = Array.Empty<int>(), approverUserIds = new[] { tbpId, otherId } });
            (await ReadJsonAsync(wrong)).GetProperty("code").GetString().Should().Be("CONTRACT_REVIEW_STEP_UNCHOSEN");

            var submit = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/submit",
                new { reviewerUserIds = Array.Empty<int>(), approverUserIds = new[] { tbpId, lastId } });
            submit.StatusCode.Should().Be(HttpStatusCode.OK, await submit.Content.ReadAsStringAsync());
            // The steps were fixed when it was sent, so a change of A does not move them.
            await SetProcurementLimitAsync(lastRole == "PM" ? null : 10_000_000_000m);

            // The last approver cannot jump ahead of Trưởng bộ phận Cung ứng.
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, lastRole));
            (await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/approve", new { }))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);

            foreach (var role in new[] { "DEPT_HEAD:PROCUREMENT", lastRole })
            {
                await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
                var approved = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/approve", new { });
                approved.StatusCode.Should().Be(HttpStatusCode.OK, $"{role}: {await approved.Content.ReadAsStringAsync()}");
            }

            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PROCUREMENT"));
            var signed = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new
            {
                newStatus = "Signed",
                rowVersion = await WithDbAsync(async db =>
                    NihomeBackend.Services.CrmConcurrency.Encode((await db.Contracts.AsNoTracking().SingleAsync(c => c.Id == contractId)).RowVersion)),
            });
            signed.StatusCode.Should().Be(HttpStatusCode.OK, await signed.Content.ReadAsStringAsync());
        }
        finally
        {
            await SetProcurementLimitAsync(null);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProcurementDraft_CreateReplayRequiresCurrentContractAndSiteAccess(bool reassignContract)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var adminId = UserIdOf(Client);
        var buyerId = await SeededUserIdAsync("PROCUREMENT");
        var (projectId, vendorId) = await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(item => item.CustomerId == customerId);
            project.SiteAddress = "Supplier contract test site";
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = buyerId,
                StartedAt = DateTime.UtcNow.AddDays(-1),
                Position = "Buyer",
            });
            var vendor = new Vendor
            {
                VendorCode = $"BUY-{Guid.NewGuid():N}"[..20],
                CompanyName = "Approved supplier",
                VendorType = VendorType.Supplier,
                ApprovedAt = DateTime.UtcNow,
                CreatedByUserId = adminId,
            };
            db.Vendors.Add(vendor);
            await db.SaveChangesAsync();
            return (project.Id, vendor.Id);
        });
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PROCUREMENT"));
        var key = Guid.NewGuid().ToString();
        async Task<HttpResponseMessage> CreateAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/contracts");
            request.Headers.Add("Idempotency-Key", key);
            request.Content = JsonContent.Create(new
            {
                customerId,
                operationalProjectId = projectId,
                vendorId,
                direction = "Downstream",
                type = "Supply",
                status = "Draft",
                value = 12_000m,
            });
            return await Client.SendAsync(request);
        }

        using var created = await CreateAsync();
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(created);
        var id = body.GetProperty("id").GetInt32();
        body.GetProperty("projectSite").GetProperty("siteAddress").GetString().Should().Be("Supplier contract test site");
        using var sameOwner = await CreateAsync();
        sameOwner.StatusCode.Should().Be(HttpStatusCode.Created);
        sameOwner.Headers.GetValues("Idempotency-Replayed").Should().ContainSingle("true");
        await WithDbAsync(async db =>
        {
            if (reassignContract)
            {
                var contract = await db.Contracts.SingleAsync(item => item.Id == id);
                contract.OwnerUserId = adminId;
            }
            else
            {
                var member = await db.OperationalProjectMembers
                    .SingleAsync(item => item.OperationalProjectId == projectId && item.UserId == buyerId);
                member.EndedAt = DateTime.UtcNow;
            }
            await db.SaveChangesAsync();
        });

        using var refused = await CreateAsync();
        refused.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CreateReplay_ReturnsTheOriginalResultForTheCreatorOfAColleaguesContract()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();
        var quoteId = _approvedQuoteIds[customerId];
        var colleagueId = await SeededUserIdAsync("DEPT_HEAD:CRM");
        var opportunityId = await WithDbAsync(async db =>
        {
            var opportunity = await db.Quotes.Where(quote => quote.Id == quoteId)
                .Select(quote => quote.Opportunity!).SingleAsync();
            opportunity.OwnerUserId = colleagueId;
            await db.SaveChangesAsync();
            return opportunity.Id;
        });
        var key = Guid.NewGuid().ToString();
        async Task<HttpResponseMessage> CreateAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/contracts");
            request.Headers.Add("Idempotency-Key", key);
            request.Content = JsonContent.Create(new
            {
                customerId,
                quoteId,
                opportunityId,
                direction = "Upstream",
                type = "Construction",
                status = "Draft",
                value = 12_000m,
            });
            return await Client.SendAsync(request);
        }

        using var created = await CreateAsync();
        var original = await created.Content.ReadAsStringAsync();
        created.StatusCode.Should().Be(HttpStatusCode.Created, original);
        (await ReadJsonAsync(created)).GetProperty("ownerUserId").GetInt32().Should().Be(colleagueId);

        using var replay = await CreateAsync();
        replay.StatusCode.Should().Be(HttpStatusCode.Created);
        replay.Headers.GetValues("Idempotency-Replayed").Should().ContainSingle("true");
        (await ReadJsonAsync(replay)).GetProperty("id").GetInt32()
            .Should().Be((await ReadJsonAsync(created)).GetProperty("id").GetInt32());
        (await WithDbAsync(db => db.Contracts.CountAsync(contract => contract.OpportunityId == opportunityId))).Should().Be(1);
    }

    [Fact]
    public async Task ProcurementDraft_UsesProjectCustomerAndRejectsOtherDirectionsAndOwners()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var adminId = UserIdOf(Client);
        var buyerId = await SeededUserIdAsync("PROCUREMENT");
        var (projectId, vendorId, upstreamId) = await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(x => x.CustomerId == customerId);
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = buyerId,
                StartedAt = DateTime.UtcNow.AddDays(-1),
                Position = "Buyer",
            });
            var vendor = new Vendor
            {
                VendorCode = $"BUY-{Guid.NewGuid():N}"[..20],
                CompanyName = "Approved supplier",
                VendorType = VendorType.Supplier,
                ApprovedAt = DateTime.UtcNow,
                CreatedByUserId = adminId,
            };
            db.Vendors.Add(vendor);
            var upstream = new Contract
            {
                ContractNumber = $"SALE-{Guid.NewGuid():N}"[..20],
                CustomerId = customerId,
                OperationalProjectId = project.Id,
                Direction = ContractDirection.Upstream,
                Type = ContractType.Construction,
                OwnerUserId = buyerId,
            };
            db.Contracts.Add(upstream);
            await db.SaveChangesAsync();
            return (project.Id, vendor.Id, upstream.Id);
        });

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PROCUREMENT"));
        var draft = new
        {
            customerId,
            operationalProjectId = projectId,
            vendorId,
            ownerUserId = adminId,
            direction = "Downstream",
            type = "Supply",
            status = "Draft",
            value = 12_000m,
            fromPurchasing = true,
        };
        (await Client.GetAsync("/api/customers")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var upstreamDraft = new { customerId, operationalProjectId = projectId, direction = "Upstream", type = "Construction" };
        (await Client.PostAsJsonAsync("/api/contracts", upstreamDraft)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var created = await Client.PostAsJsonAsync("/api/contracts", draft);
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(created);
        var id = body.GetProperty("id").GetInt32();
        var path = $"/api/contracts/{id}";
        body.GetProperty("ownerUserId").GetInt32().Should().Be(buyerId);
        body.GetProperty("createdDirectlyWithoutRfq").GetBoolean().Should().BeTrue();

        var (restrictedProjectId, restrictedOpportunityId) = await WithDbAsync(async db =>
        {
            var restrictedProject = new OperationalProject
            {
                Code = $"PJ-LOCK-{Guid.NewGuid():N}"[..20],
                Name = "Project outside the buyer's scope",
                CustomerId = customerId,
            };
            var restrictedOpportunity = new Opportunity
            {
                Name = "Opportunity outside the buyer's scope",
                CustomerId = customerId,
                OwnerUserId = adminId,
                Stage = OpportunityStage.Proposal,
            };
            db.AddRange(restrictedProject, restrictedOpportunity);
            await db.SaveChangesAsync();
            return (restrictedProject.Id, restrictedOpportunity.Id);
        });
        using var refusedCreate = await Client.PostAsJsonAsync("/api/contracts",
            draft with { operationalProjectId = restrictedProjectId });
        refusedCreate.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadJsonAsync(refusedCreate)).GetProperty("code").GetString().Should().Be("CONTRACT_PROJECT_ACCESS_DENIED");
        using var refusedUpdate = await Client.PutAsJsonAsync(path, new
        {
            customerId,
            operationalProjectId = projectId,
            vendorId,
            opportunityId = restrictedOpportunityId,
            direction = "Downstream",
            type = "Supply",
            value = 12_000m,
            contractNumber = body.GetProperty("contractNumber").GetString(),
            rowVersion = body.GetProperty("rowVersion").GetString(),
        });
        refusedUpdate.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadJsonAsync(refusedUpdate)).GetProperty("code").GetString().Should().Be("CONTRACT_OPPORTUNITY_ACCESS_DENIED");

        using var supportingFile = CreateFileForm("%PDF-1.4\nSupplier draft", "supplier-draft.pdf");
        var attachment = await Client.PostAsync($"{path}/attachments", supportingFile);
        attachment.StatusCode.Should().Be(HttpStatusCode.Created, await attachment.Content.ReadAsStringAsync());
        var attachmentId = (await ReadJsonAsync(attachment)).GetProperty("id").GetInt32();
        (await Client.DeleteAsync($"{path}/attachments/{attachmentId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.PutAsJsonAsync($"/api/contracts/{upstreamId}", draft)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.PutAsJsonAsync(path, upstreamDraft)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.PostAsJsonAsync($"{path}/transition", new { newStatus = "InProgress" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.DeleteAsync(path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var update = await Client.PutAsJsonAsync(path, new
        {
            customerId,
            operationalProjectId = projectId,
            vendorId,
            ownerUserId = adminId,
            direction = "Downstream",
            type = "Supply",
            value = 15_000m,
            contractNumber = body.GetProperty("contractNumber").GetString(),
            rowVersion = body.GetProperty("rowVersion").GetString(),
        });
        update.StatusCode.Should().Be(HttpStatusCode.OK, await update.Content.ReadAsStringAsync());

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:PROCUREMENT"));
        (await Client.PutAsJsonAsync(path, draft)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync($"{path}/review-chain")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.PostAsJsonAsync($"{path}/review/submit", new { })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var otherFile = CreateFileForm("%PDF-1.4\nOther draft", "other-draft.pdf");
        (await Client.PostAsync($"{path}/attachments", otherFile)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var stored = await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(x => x.Id == id));
        stored.OwnerUserId.Should().Be(buyerId);
        stored.Direction.Should().Be(ContractDirection.Downstream);
        stored.Status.Should().Be(ContractStatus.Draft);
        stored.Value.Should().Be(15_000m);

        var headId = await SeededUserIdAsync("DEPT_HEAD:PROCUREMENT");
        var boardId = await SeededUserIdAsync("BGD");
        await SetProcurementLimitAsync(null);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PROCUREMENT"));
        var updated = await ReadJsonAsync(update);
        var submitted = await Client.PostAsJsonAsync($"{path}/review/submit", new
        {
            reviewerUserIds = Array.Empty<int>(),
            approverUserIds = new[] { headId, boardId },
            rowVersion = updated.GetProperty("rowVersion").GetString(),
        });
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        (await ReadJsonAsync(submitted)).GetProperty("status").GetString().Should().Be("UnderReview");
    }

    [Fact]
    public async Task PermitAndConstructionContract_RoundTripsAndRejectsDownstreamDirection()
    {
        await AuthTestHelper.AuthenticateAsync(Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var payload = new
        {
            customerId,
            direction = "Upstream",
            type = "PermitAndConstruction",
            quoteId = _approvedQuoteIds[customerId],
            status = "Draft",
            value = 100_000_000m,
        };
        var created = await Client.PostAsJsonAsync("/api/contracts", payload);
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(created);
        body.GetProperty("type").GetString().Should().Be("PermitAndConstruction");

        var invalid = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Downstream",
            type = "PermitAndConstruction",
            status = "Draft",
            value = 100_000_000m,
        });
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_AndUpdate_CannotBypassContractStateMachine()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();

        var invalidCreate = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = "Completed",
            signedDate = "2026-06-01T00:00:00Z",
            value = 100m,
        });
        invalidCreate.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var created = await Client.PostAsJsonAsync("/api/contracts", ContractBody(customerId));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var createdBody = await ReadJsonAsync(created);
        var contractId = createdBody.GetProperty("id").GetInt32();
        var invalidUpdate = await Client.PutAsJsonAsync($"/api/contracts/{contractId}", new
        {
            customerId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = "Completed",
            signedDate = "2026-06-01T00:00:00Z",
            value = 100m,
            rowVersion = createdBody.GetProperty("rowVersion").GetString(),
        });

        invalidUpdate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(item => item.Id == contractId)))
            .Status.Should().Be(ContractStatus.Draft);
    }

    [Fact]
    public async Task Create_UpstreamWithAgreedValue_WithoutQuote_Persists()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();

        var response = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = "Draft",
            value = 100_000_000,
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var contract = await ReadJsonAsync(response);
        contract.GetProperty("quoteId").ValueKind.Should().Be(JsonValueKind.Null);
        (await WithDbAsync(db => db.Contracts.CountAsync(contract => contract.CustomerId == customerId)))
            .Should().Be(1);
    }

    [Fact]
    public async Task Update_UpstreamCanRemoveSourceQuote()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var created = await Client.PostAsJsonAsync("/api/contracts", ContractBody(customerId));
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(created);
        var id = body.GetProperty("id").GetInt32();
        var rowVersion = body.GetProperty("rowVersion").GetString();

        var update = await Client.PutAsJsonAsync($"/api/contracts/{id}", new
        {
            customerId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = "Draft",
            quoteId = (int?)null,
            value = 100_000_000,
            rowVersion,
        });

        update.StatusCode.Should().Be(HttpStatusCode.OK, await update.Content.ReadAsStringAsync());
        var unchanged = await Client.GetAsync($"/api/contracts/{id}");
        var saved = await ReadJsonAsync(unchanged);
        saved.GetProperty("quoteId").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task OpportunityDetail_IdentifiesQuoteAlreadyUsedByContract()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var quoteId = _approvedQuoteIds[customerId];
        var opportunityId = await WithDbAsync(db => db.Quotes
            .Where(quote => quote.Id == quoteId)
            .Select(quote => quote.OpportunityId)
            .SingleAsync());

        var created = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            opportunityId,
            quoteId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = "Draft",
            value = 100_000_000,
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());

        var detail = await Client.GetAsync($"/api/opportunities/{opportunityId}");
        detail.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(detail)).GetProperty("contracts").EnumerateArray()
            .Should().ContainSingle(contract => contract.GetProperty("quoteId").GetInt32() == quoteId);
    }

    [Fact]
    public async Task List_ByOperationalProject_ReturnsMultipleContractTypesForOnlyThatProject()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();

        async Task<int> CreateProjectAsync(string name)
        {
            var response = await Client.PostAsJsonAsync("/api/operational-projects", new
            {
                projectManagerUserId = UserIdOf(Client),
                name,
                customerId,
            });
            response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
            return (await ReadJsonAsync(response)).GetProperty("id").GetInt32();
        }

        async Task<(int Id, string Type)> CreateContractAsync(int operationalProjectId, string type)
        {
            var response = await Client.PostAsJsonAsync("/api/contracts", new
            {
                ownerUserId = UserIdOf(Client),
                customerId,
                operationalProjectId,
                direction = "Upstream",
                type,
                status = "Draft",
                value = 100_000_000,
            });
            response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
            var body = await ReadJsonAsync(response);
            return (body.GetProperty("id").GetInt32(), body.GetProperty("type").GetString()!);
        }

        var selectedProjectId = await CreateProjectAsync($"Multi-contract {Guid.NewGuid():N}");
        var otherProjectId = await CreateProjectAsync($"Other project {Guid.NewGuid():N}");
        var design = await CreateContractAsync(selectedProjectId, "Design");
        var construction = await CreateContractAsync(selectedProjectId, "Construction");
        await CreateContractAsync(otherProjectId, "DesignAndBuild");

        var response = await Client.GetAsync($"/api/contracts?operationalProjectId={selectedProjectId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(response);
        body.GetProperty("total").GetInt32().Should().Be(2);
        var items = body.GetProperty("items").EnumerateArray().ToList();
        items.Select(item => item.GetProperty("id").GetInt32())
            .Should().BeEquivalentTo([design.Id, construction.Id]);
        items.Select(item => item.GetProperty("type").GetString())
            .Should().BeEquivalentTo("Design", "Construction");
        items.Should().OnlyContain(item =>
            item.GetProperty("operationalProjectId").GetInt32() == selectedProjectId);
        items.Should().OnlyContain(item =>
            !string.IsNullOrWhiteSpace(item.GetProperty("operationalProjectCode").GetString()) &&
            !string.IsNullOrWhiteSpace(item.GetProperty("operationalProjectName").GetString()));
    }

    [Fact]
    public async Task Create_WithoutOperationalProject_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync(createOperationalProject: false);

        var response = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = "Draft",
            value = 100_000_000,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Dự án");
    }

    [Fact]
    public async Task Create_WithoutOperationalProject_WhenCustomerHasMultipleProjects_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var secondProject = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Second project {Guid.NewGuid():N}",
            customerId,
        });
        secondProject.StatusCode.Should().Be(HttpStatusCode.Created);

        var response = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = "Draft",
            value = 100_000_000,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Dự án");
    }

    [Fact]
    public async Task Create_WithProjectOwnedByDifferentCustomer_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var contractCustomerId = await CreateCustomerAsync();
        var projectCustomerId = await CreateCustomerAsync();
        var projectResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Cross-customer {Guid.NewGuid():N}",
            customerId = projectCustomerId,
        });
        projectResponse.EnsureSuccessStatusCode();
        var projectId = (await ReadJsonAsync(projectResponse)).GetProperty("id").GetInt32();

        var response = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId = contractCustomerId,
            operationalProjectId = projectId,
            direction = "Upstream",
            type = "Design",
            status = "Draft",
            value = 100,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("cùng một Khách hàng");
    }

    [Fact]
    public async Task Create_WithoutManagePermission_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        var res = await Client.PostAsJsonAsync("/api/contracts", ContractBody(1));
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task PreviewNextNumber_WithManagePermission_ReturnsEditableSuggestion()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));

        var res = await Client.GetAsync("/api/contracts/next-number");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var contractNumber = (await ReadJsonAsync(res)).GetProperty("contractNumber").GetString();
        contractNumber.Should().MatchRegex($"^HD-{DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).Year}-[0-9]{{4,}}$");
    }

    [Fact]
    public async Task PreviewNextNumber_WithoutManagePermission_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));

        (await Client.GetAsync("/api/contracts/next-number")).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task FullRoundTrip_AsSalesManager_Create_Update_PreviewDelete()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();

        var created = await Client.PostAsJsonAsync("/api/contracts", ContractBody(customerId));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ReadJsonAsync(created);
        var id = body.GetProperty("id").GetInt32();
        body.GetProperty("contractNumber").GetString().Should().StartWith("HD-");
        body.GetProperty("customerId").GetInt32().Should().Be(customerId);
        body.GetProperty("direction").GetString().Should().Be("Upstream");
        body.GetProperty("type").GetString().Should().Be("DesignAndBuild");
        body.GetProperty("status").GetString().Should().Be("Draft");

        var update = await Client.PutAsJsonAsync($"/api/contracts/{id}", new
        {
            customerId,
            direction = "Upstream",
            quoteId = _approvedQuoteIds[customerId],
            type = "DesignAndBuild",
            status = "Draft",
            value = 500_000_000,
            signedDate = "2026-06-15T00:00:00Z",
            startDate = "2026-07-01T00:00:00Z",
            endDate = "2026-12-31T00:00:00Z",
        });
        update.StatusCode.Should().Be(HttpStatusCode.OK);
        await AddSignedScanAsync(id);
        var transition = await Client.PostAsJsonAsync(
            $"/api/contracts/{id}/transition",
            new { newStatus = "Signed", rowVersion = await ApproveContractReviewAsync(id) });
        transition.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(transition)).GetProperty("status").GetString().Should().Be("Signed");

        // Signing won the quote's opportunity; deleting its last valid contract is allowed and disclosed.
        var disclosed = await GetDeletionImpactAsync(id);
        disclosed.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        disclosed.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "contract.wonOpportunityLosesContract" &&
            item.GetProperty("action").GetString() == "Unlink");

        var impact = await GetDeletionImpactAsync(id);
        impact.GetProperty("resourceType").GetString().Should().Be("Contract");
        impact.GetProperty("requiredConfirmation").GetString()
            .Should().Be(body.GetProperty("contractNumber").GetString());
        // The Sales manager cannot cancel a signed contract, so cannot reopen the win by deleting it either.
        (await ConfirmDeleteAsync(id, impact)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        (await ConfirmDeleteAsync(id, impact)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await DeleteContractAsync(id, new string('a', 64), impact.GetProperty("requiredConfirmation").GetString()))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeletionImpact_EnforcesAuthorizationPermissionAndOwnerScope()
    {
        (await Client.GetAsync("/api/contracts/1/deletion-impact"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.GetAsync("/api/contracts/1/deletion-impact"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync($"/api/contracts/{contractId}/deletion-impact"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await DeleteContractAsync(contractId, new string('a', 64), "HIDDEN"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await WithDbAsync(db => db.Contracts.AnyAsync(item => item.Id == contractId))).Should().BeTrue();
    }

    [Fact]
    public async Task Delete_WithWorkPackage_UnlinksPackageAndPreservesProjectWork()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        var seeded = await WithDbAsync(async db =>
        {
            var groupId = await db.RoleGroups.Where(item => item.Code == "DESIGN").Select(item => item.Id).SingleAsync();
            var leadId = await db.Users.Where(item => item.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DEPT_HEAD:DESIGN"])
                .Select(item => item.Id).SingleAsync();
            var project = new OperationalProject
            {
                Code = UniqueSlug("PJ-CONTRACT-DELETE"),
                Name = "Dự án giữ lại khi xóa hợp đồng",
                CustomerId = customerId,
                ProjectManagerUserId = leadId,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            var contract = await db.Contracts.SingleAsync(item => item.Id == contractId);
            contract.OperationalProjectId = project.Id;
            var workPackage = new DepartmentWorkPackage
            {
                Code = UniqueSlug("WP-CONTRACT-DELETE"),
                Kind = WorkPackageKind.Project,
                Name = "Nhóm công việc giữ lại",
                OperationalProjectId = project.Id,
                ContractId = contractId,
                DepartmentRoleGroupId = groupId,
                LeadUserId = leadId,
                CreatedByUserId = leadId,
                UpdatedByUserId = leadId,
            };
            db.DepartmentWorkPackages.Add(workPackage);
            await db.SaveChangesAsync();
            return (ProjectId: project.Id, WorkPackageId: workPackage.Id);
        });
        var impact = await GetDeletionImpactAsync(contractId);
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "contract.workPackages" &&
            item.GetProperty("action").GetString() == "Unlink");

        (await ConfirmDeleteAsync(contractId, impact)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await WithDbAsync(async db =>
        {
            (await db.Contracts.AnyAsync(item => item.Id == contractId)).Should().BeFalse();
            (await db.OperationalProjects.AnyAsync(item => item.Id == seeded.ProjectId)).Should().BeTrue();
            (await db.DepartmentWorkPackages.FindAsync(seeded.WorkPackageId))!.ContractId.Should().BeNull();
        });
    }

    [Fact]
    public async Task Delete_RejectsMissingOrInvalidConfirmationAndStalePlanWithoutMutation()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        var impact = await GetDeletionImpactAsync(contractId);
        var token = impact.GetProperty("planToken").GetString()!;
        var confirmation = impact.GetProperty("requiredConfirmation").GetString()!;
        var rowVersion = await GetRowVersionAsync(contractId);

        (await DeleteContractAsync(contractId, token, null, rowVersion)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DeleteContractAsync(contractId, token, $"{confirmation} ", rowVersion)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DeleteContractAsync(contractId, new string('a', 64), confirmation, rowVersion)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await WithDbAsync(db => db.Contracts.AnyAsync(item => item.Id == contractId))).Should().BeTrue();
        (await WithDbAsync(db => db.HardDeleteOperations.AnyAsync(item =>
            item.ResourceType == "Contract" && item.ResourceId == contractId.ToString()))).Should().BeFalse();
    }

    [Fact]
    public async Task Delete_RequiresWellFormedCurrentRowVersionAndEmitsOneCompletionAudit()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        var impact = await GetDeletionImpactAsync(contractId);
        var planToken = impact.GetProperty("planToken").GetString();
        var confirmation = impact.GetProperty("requiredConfirmation").GetString();
        var staleBytes = Convert.FromBase64String(await GetRowVersionAsync(contractId));
        staleBytes[0] ^= 0xff;

        (await DeleteContractAsync(contractId, planToken, confirmation, null)).StatusCode
            .Should().Be(HttpStatusCode.BadRequest);
        (await DeleteContractAsync(contractId, planToken, confirmation, "malformed")).StatusCode
            .Should().Be(HttpStatusCode.BadRequest);
        (await DeleteContractAsync(contractId, planToken, confirmation, Convert.ToBase64String(staleBytes)))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await WithDbAsync(db => db.AuditLogs.CountAsync(item =>
            item.ResourceType == EntityTypes.Contract && item.ResourceId == contractId.ToString() &&
            item.Action == "contract.delete"))).Should().Be(0);

        (await ConfirmDeleteAsync(contractId, impact)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.AuditLogs.CountAsync(item =>
            item.ResourceType == EntityTypes.Contract && item.ResourceId == contractId.ToString() &&
            item.Action == "contract.delete"))).Should().Be(1);
    }

    [Fact]
    public async Task Create_DuplicateExplicitNumber_ReturnsConflict()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var number = "HD-INT-" + Guid.NewGuid().ToString("N")[..6];

        var first = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            contractNumber = number,
            direction = "Upstream",
            quoteId = _approvedQuoteIds[customerId],
            type = "DesignAndBuild",
            status = "Draft",
            value = 100,
        });
        first.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ReadJsonAsync(first)).GetProperty("contractNumber").GetString().Should().Be(number);

        await SeedApprovedQuoteAsync(customerId);

        var dup = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            contractNumber = number,
            direction = "Upstream",
            quoteId = _approvedQuoteIds[customerId],
            type = "DesignAndBuild",
            status = "Draft",
            value = 100,
        });
        dup.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Create_UnknownCustomer_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var res = await Client.PostAsJsonAsync("/api/contracts", ContractBody(9_999_999));
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithoutClassification_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();

        var response = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            status = "Draft",
            value = 100,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_DownstreamContract_RequiresCompatibleActiveVendor()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var vendor = await WithDbAsync(async db =>
        {
            var userId = await db.Users.Select(user => user.Id).FirstAsync();
            var entity = new Vendor
            {
                ApprovedAt = DateTime.UtcNow,
                VendorCode = $"SUB-{Guid.NewGuid():N}"[..20],
                CompanyName = "Approved subcontractor",
                VendorType = VendorType.SubContractor,
                CreatedByUserId = userId,
            };
            db.Vendors.Add(entity);
            await db.SaveChangesAsync();
            return entity;
        });

        var missingVendor = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Downstream",
            type = "Subcontract",
            status = "Draft",
            value = 100,
        });
        missingVendor.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var upstreamWithVendor = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Upstream",
            type = "DesignAndBuild",
            vendorId = vendor.Id,
            status = "Draft",
            value = 100,
        });
        upstreamWithVendor.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var incompatibleType = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Downstream",
            type = "Supply",
            vendorId = vendor.Id,
            status = "Draft",
            value = 100,
        });
        incompatibleType.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await WithDbAsync(async db =>
        {
            var persisted = await db.Vendors.SingleAsync(item => item.Id == vendor.Id);
            persisted.IsActive = false;
            await db.SaveChangesAsync();
        });
        var inactiveVendor = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Downstream",
            type = "Subcontract",
            vendorId = vendor.Id,
            status = "Draft",
            value = 100,
        });
        inactiveVendor.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await WithDbAsync(async db =>
        {
            var persisted = await db.Vendors.SingleAsync(item => item.Id == vendor.Id);
            persisted.IsActive = true;
            await db.SaveChangesAsync();
        });

        var downstreamWithCustomerQuote = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Downstream",
            type = "Subcontract",
            vendorId = vendor.Id,
            quoteId = _approvedQuoteIds[customerId],
            status = "Draft",
            value = 100,
        });
        downstreamWithCustomerQuote.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await downstreamWithCustomerQuote.Content.ReadAsStringAsync()).Should().Contain("Báo giá");

        var created = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Downstream",
            type = "Subcontract",
            vendorId = vendor.Id,
            status = "Draft",
            value = 100,
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ReadJsonAsync(created);
        body.GetProperty("direction").GetString().Should().Be("Downstream");
        body.GetProperty("type").GetString().Should().Be("Subcontract");
        body.GetProperty("vendorId").GetInt32().Should().Be(vendor.Id);
        body.GetProperty("vendorName").GetString().Should().Be(vendor.CompanyName);

        var filtered = await ReadJsonAsync(await Client.GetAsync(
            $"/api/contracts?direction=Downstream&type=Subcontract&vendorId={vendor.Id}"));
        filtered.GetProperty("items").EnumerateArray()
            .Should().Contain(item => item.GetProperty("id").GetInt32() == body.GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Create_WithQuoteOutsideReadScope_IsRefused()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();
        await WithDbAsync(async db =>
        {
            var quote = await db.Quotes.SingleAsync(item => item.Id == _approvedQuoteIds[customerId]);
            quote.OwnerUserId = null;
            await db.SaveChangesAsync();
        });

        var res = await Client.PostAsJsonAsync("/api/contracts", ContractBody(customerId, "Draft", 100));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(res)).GetProperty("code").GetString().Should().Be("CONTRACT_QUOTE_OUT_OF_SCOPE");
    }

    [Fact]
    public async Task Create_AsSales_IgnoresRequestedOwner_AndPinsToCaller()
    {
        // SALE has crm.contracts.manage but NOT crm.contracts.view.all —
        // the service must ignore the caller-supplied ownerUserId and pin
        // the row to the SALE user so they can still see it. If the row
        // ended up owned by a different user, GET /api/contracts (scoped to
        // owner) would return zero.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();

        var res = await Client.PostAsJsonAsync("/api/contracts", new
        {
            customerId,
            ownerUserId = 9_999_999,
            direction = "Upstream",
            quoteId = _approvedQuoteIds[customerId],
            type = "DesignAndBuild",
            status = "Draft",
            value = 100,
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);

        // The caller can list it back — proof that the owner stayed with
        // the SALE caller, not the caller-supplied id.
        var list = await Client.GetAsync($"/api/contracts?customerId={customerId}");
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(list);
        body.GetProperty("total").GetInt32().Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Create_WithMilestonesSumming100_PersistsSchedule()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();

        var res = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Upstream",
            quoteId = _approvedQuoteIds[customerId],
            type = "DesignAndBuild",
            status = "Draft",
            value = 1_000_000_000,
            signedDate = "2026-06-01T00:00:00Z",
            paymentMilestones = new object[]
            {
                new { order = 1, name = "Tạm ứng", percentValue = 30m, status = "Pending" },
                new { order = 2, name = "Nghiệm thu", percentValue = 60m, status = "Pending" },
                new { order = 3, name = "Quyết toán", percentValue = 10m, status = "Pending" },
            },
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ReadJsonAsync(res);
        var milestones = body.GetProperty("paymentMilestones");
        milestones.GetArrayLength().Should().Be(3);
        milestones[0].GetProperty("amount").GetDecimal().Should().Be(300_000_000m);
        milestones[1].GetProperty("amount").GetDecimal().Should().Be(600_000_000m);
        milestones[2].GetProperty("amount").GetDecimal().Should().Be(100_000_000m);
    }

    [Fact]
    public async Task Create_WithMilestonesNotSumming100_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();

        var res = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Upstream",
            quoteId = _approvedQuoteIds[customerId],
            type = "DesignAndBuild",
            status = "Draft",
            value = 100_000_000,
            paymentMilestones = new object[]
            {
                new { order = 1, name = "Only", percentValue = 40m, status = "Pending" },
            },
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ---------- NIH-104: state transitions, milestone status, VO workflow ----------

    private async Task<int> CreateContractAsync(int customerId, string status = "Draft", decimal value = 100_000_000m)
    {
        await SeedApprovedQuoteAsync(customerId);
        var res = await Client.PostAsJsonAsync("/api/contracts", ContractBody(customerId, "Draft", value));
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ReadJsonAsync(res);
        var id = body.GetProperty("id").GetInt32();
        if (status == "Signed")
        {
            await AddSignedScanAsync(id);
            var transition = await Client.PostAsJsonAsync($"/api/contracts/{id}/transition", new
            {
                newStatus = "Signed",
                rowVersion = await ApproveContractReviewAsync(id),
            });
            transition.StatusCode.Should().Be(HttpStatusCode.OK, await transition.Content.ReadAsStringAsync());
        }
        return id;
    }

    private Task AddSignedScanAsync(int contractId) => WithDbAsync(async db =>
    {
        db.ContractAttachments.Add(new ContractAttachment
        {
            ContractId = contractId,
            Kind = ContractAttachmentKind.SignedScan,
            FilePath = $"/files/contracts/signed-{Guid.NewGuid():N}.pdf",
            OriginalFileName = "NICON-hop-dong-da-ky.pdf",
            ContentType = "application/pdf",
            FileSize = 1,
        });
        await db.SaveChangesAsync();
    });

    [Fact]
    public async Task PrivateFiles_RequireAuthenticatedContentRoutesAndBlockStaticPaths()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);

        using var attachmentForm = CreateFileForm("contract attachment", "contract.pdf");
        attachmentForm.Add(new StringContent("Supporting"), "kind");
        attachmentForm.Add(new StringContent("Contract attachment"), "label");
        var attachmentUpload = await Client.PostAsync($"/api/contracts/{contractId}/attachments", attachmentForm);
        attachmentUpload.StatusCode.Should().Be(HttpStatusCode.Created);
        var attachment = await ReadJsonAsync(attachmentUpload);
        var attachmentId = attachment.GetProperty("id").GetInt32();
        var attachmentPath = attachment.GetProperty("filePath").GetString();

        (await Client.GetAsync(attachmentPath)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var attachmentContent = await Client.GetAsync($"/api/contracts/{contractId}/attachments/{attachmentId}/content");
        attachmentContent.StatusCode.Should().Be(HttpStatusCode.OK);
        (await attachmentContent.Content.ReadAsStringAsync()).Should().Be("contract attachment");

        using var appendixForm = CreateFileForm("contract appendix", "appendix.pdf");
        var appendixUpload = await Client.PostAsync($"/api/contracts/{contractId}/appendices/files", appendixForm);
        appendixUpload.StatusCode.Should().Be(HttpStatusCode.OK);
        var appendix = await ReadJsonAsync(appendixUpload);
        var appendixPath = appendix.GetProperty("filePath").GetString();
        var appendixFileName = Path.GetFileName(appendixPath);

        (await Client.GetAsync(appendixPath)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync($"/api/contracts/{contractId}/appendices/files/{appendixFileName}/content"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        var appendixCreate = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/appendices", new
        {
            title = "Private appendix",
            reason = "Content authorization regression",
            valueDelta = 1m,
            filePath = appendixPath,
            originalFileName = "appendix.pdf",
            fileSize = Encoding.UTF8.GetByteCount("contract appendix"),
            contentType = "application/pdf",
        });
        appendixCreate.StatusCode.Should().Be(HttpStatusCode.Created);

        var appendixContent = await Client.GetAsync($"/api/contracts/{contractId}/appendices/files/{appendixFileName}/content");
        appendixContent.StatusCode.Should().Be(HttpStatusCode.OK);
        (await appendixContent.Content.ReadAsStringAsync()).Should().Be("contract appendix");

        var otherContractId = await CreateContractAsync(customerId);
        (await Client.GetAsync($"/api/contracts/{otherContractId}/appendices/files/{appendixFileName}/content"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        using var anonymousClient = Factory.CreateClient();
        (await anonymousClient.GetAsync($"/api/contracts/{contractId}/attachments/{attachmentId}/content"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonymousClient.GetAsync($"/api/contracts/{contractId}/appendices/files/{appendixFileName}/content"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static MultipartFormDataContent CreateFileForm(string content, string fileName)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", fileName);
        return form;
    }

    [Fact]
    public async Task Transition_ApprovedToSigned_WithoutSignedScan_RejectsAndKeepsTheStatus()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        await ApproveContractReviewAsync(contractId);
        using var supportingFile = CreateFileForm("Meeting notes", "notes.pdf");
        var uploaded = await Client.PostAsync($"/api/contracts/{contractId}/attachments", supportingFile);
        uploaded.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ReadJsonAsync(uploaded)).GetProperty("kind").GetString().Should().Be("Supporting");
        var before = await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(c => c.Id == contractId));

        var response = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new
        {
            newStatus = "Signed",
            rowVersion = Convert.ToBase64String(before.RowVersion),
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = await ReadJsonAsync(response);
        error.GetProperty("code").GetString().Should().Be("CONTRACT_SIGNED_SCAN_REQUIRED");
        error.GetProperty("message").GetString().Should().Contain("scan");
        var after = await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(c => c.Id == contractId));
        after.Status.Should().Be(before.Status);
        after.SignedDate.Should().Be(before.SignedDate);
        after.UpdatedAt.Should().Be(before.UpdatedAt);
        after.UpdatedByUserId.Should().Be(before.UpdatedByUserId);
        after.RowVersion.Should().Equal(before.RowVersion);
    }

    [Fact]
    public async Task Sign_EnforcesAccessConcurrencyAndReplay()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        await AddSignedScanAsync(contractId);
        await ApproveContractReviewAsync(contractId);
        var before = await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(c => c.Id == contractId));
        using var anonymous = Factory.CreateClient();
        (await anonymous.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new { newStatus = "Signed" }))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new { newStatus = "Signed" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new { newStatus = "Signed" }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(c => c.Id == contractId)))
            .RowVersion.Should().Equal(before.RowVersion);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        await WithDbAsync(async db =>
        {
            var contract = await db.Contracts.SingleAsync(c => c.Id == contractId);
            contract.ScopeOfWork = "NICON – Phạm vi thiết kế đã cập nhật trước khi ký";
            await db.SaveChangesAsync();
        });
        var stale = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new
        {
            newStatus = "Signed",
            rowVersion = Convert.ToBase64String(before.RowVersion),
        });
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var current = await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(c => c.Id == contractId));
        current.Status.Should().Be(ContractStatus.Approved);
        var key = Guid.NewGuid().ToString();
        JsonElement? first = null;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/contracts/{contractId}/transition")
            {
                Content = JsonContent.Create(new { newStatus = "Signed", rowVersion = Convert.ToBase64String(current.RowVersion) }),
            };
            request.Headers.Add("Idempotency-Key", key);
            using var response = await Client.SendAsync(request);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            var signed = await ReadJsonAsync(response);
            signed.GetProperty("status").GetString().Should().Be("Signed");
            if (first.HasValue)
            {
                signed.GetProperty("rowVersion").GetString().Should().Be(first.Value.GetProperty("rowVersion").GetString());
                signed.GetProperty("signedDate").GetString().Should().Be(first.Value.GetProperty("signedDate").GetString());
            }
            first = signed;
        }
    }

    [Fact]
    public async Task LegacyDownstream_StartWithoutScan_ReturnsScanCodeAndPreservesState()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        var before = await WithDbAsync(async db =>
        {
            var vendor = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = $"NICON-SCAN-{Guid.NewGuid():N}", CompanyName = "NICON – Nhà cung cấp kết cấu", VendorType = VendorType.Supplier };
            var legacy = await db.Contracts.SingleAsync(c => c.Id == contractId);
            legacy.Direction = ContractDirection.Downstream;
            legacy.Type = ContractType.Supply;
            legacy.Vendor = vendor;
            legacy.QuoteId = null;
            legacy.Status = ContractStatus.Signed;
            await db.SaveChangesAsync();
            return legacy;
        });

        var response = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new { newStatus = "InProgress" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("CONTRACT_SIGNED_SCAN_REQUIRED");
        var after = await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(c => c.Id == contractId));
        after.Status.Should().Be(ContractStatus.Signed);
        after.SignedDate.Should().Be(before.SignedDate);
        after.RowVersion.Should().Equal(before.RowVersion);
    }

    [Fact]
    public async Task SaleContract_IsSignedOnlyAfterTheInternalReviewApproves()
    {
        // NICON approval matrix (PRD v2 section 4): a sale contract is checked and approved
        // before it is signed (sheet row 8). The administrator only configures the "Ký hợp đồng"
        // chain (Pháp chế → Trưởng phòng Kinh doanh → Ban Giám đốc, as the seeded default); the
        // salesperson drafts, sends and signs, and each reviewer decides their own step.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        (await Client.PostAsJsonAsync("/api/workflows", new
        {
            module = "contracts",
            action = "sign",
            name = "Ký hợp đồng",
            isActive = true,
            sortOrder = 20,
            steps = new object[]
            {
                new { order = 1, name = "Pháp chế soát xét", approverRoles = new[] { "LEGAL_OFFICER" }, approverRoleGroups = Array.Empty<string>(), slaHours = 24 },
                new { order = 2, name = "Trưởng phòng Kinh doanh xác nhận", approverRoles = new[] { "DEPT_HEAD:CRM" }, approverRoleGroups = Array.Empty<string>(), slaHours = 24 },
                new { order = 3, name = "Ban Giám đốc ký", approverRoles = new[] { "BGD" }, approverRoleGroups = Array.Empty<string>(), slaHours = 48 },
            },
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        using var form = CreateFileForm("NICON signed design contract", "NICON-hop-dong-da-ky.pdf");
        form.Add(new StringContent("SignedScan"), "kind");
        var uploaded = await Client.PostAsync($"/api/contracts/{contractId}/attachments", form);
        uploaded.StatusCode.Should().Be(HttpStatusCode.Created, await uploaded.Content.ReadAsStringAsync());

        var direct = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new { newStatus = "Signed" });
        direct.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(direct)).GetProperty("code").GetString().Should().Be("CONTRACT_REVIEW_REQUIRED");
        (await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(item => item.Id == contractId)))
            .Status.Should().Be(ContractStatus.Draft);

        var legalId = await SeededUserIdAsync("LEGAL_OFFICER");
        var salesHeadId = await SeededUserIdAsync("DEPT_HEAD:CRM");
        var boardId = await SeededUserIdAsync("BGD");
        var submitted = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/submit",
            new { reviewerUserIds = Array.Empty<int>(), approverUserIds = new[] { legalId, salesHeadId, boardId } });
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        (await ReadJsonAsync(submitted)).GetProperty("status").GetString().Should().Be("UnderReview");
        (await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new { newStatus = "Signed" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // A later step cannot decide before the current one.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "BGD"));
        (await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/approve", new { }))
            .IsSuccessStatusCode.Should().BeFalse();
        foreach (var role in new[] { "LEGAL_OFFICER", "DEPT_HEAD:CRM", "BGD" })
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
            var approved = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/approve", new { });
            approved.StatusCode.Should().Be(HttpStatusCode.OK, $"{role}: {await approved.Content.ReadAsStringAsync()}");
            (await ReadJsonAsync(approved)).GetProperty("status").GetString()
                .Should().Be(role == "BGD" ? "Approved" : "UnderReview");
        }

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var signed = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new { newStatus = "Signed" });
        signed.StatusCode.Should().Be(HttpStatusCode.OK, await signed.Content.ReadAsStringAsync());
        (await ReadJsonAsync(signed)).GetProperty("status").GetString().Should().Be("Signed");
    }

    [Fact]
    public async Task ContractSign_StepOneIsLegalOrAccountant_TheOnePersonPickedDecidesIt()
    {
        // Product owner decision 18/12/2026: a step lists roles, the sender picks one person, and that
        // person's approval finishes the step. Step one lists Pháp chế and Kế toán, so one of them is picked.
        await RemoveContractSignWorkflowAsync();
        try
        {
            await ContractSignWithLegalOrAccountantAsync();
        }
        finally
        {
            await RemoveContractSignWorkflowAsync();
        }
    }

    private Task RemoveContractSignWorkflowAsync() => WithDbAsync(async db =>
    {
        db.WorkflowConfigs.RemoveRange(db.WorkflowConfigs.Where(w => w.Module == "contracts" && w.Action == "sign"));
        await db.SaveChangesAsync();
    });

    private async Task ContractSignWithLegalOrAccountantAsync()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var created = await Client.PostAsJsonAsync("/api/workflows", new
        {
            module = "contracts",
            action = "sign",
            name = "Ký hợp đồng",
            isActive = true,
            sortOrder = 20,
            steps = new object[]
            {
                new { order = 1, name = "Pháp chế hoặc Kế toán soát xét", approverRoles = new[] { "LEGAL_OFFICER", "ACCOUNTANT" }, approverRoleGroups = Array.Empty<string>(), slaHours = 24 },
                new { order = 2, name = "Trưởng phòng Kinh doanh xác nhận", approverRoles = new[] { "DEPT_HEAD:CRM" }, approverRoleGroups = Array.Empty<string>(), slaHours = 24 },
                new { order = 3, name = "Ban Giám đốc ký", approverRoles = new[] { "BGD" }, approverRoleGroups = Array.Empty<string>(), slaHours = 48 },
            },
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var contractId = await CreateContractAsync(await CreateCustomerAsync());
        var chain = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}/review-chain"));
        var steps = chain.GetProperty("steps").EnumerateArray().ToList();
        steps.Select(step => step.GetProperty("name").GetString()).Should().Equal(
            "Pháp chế hoặc Kế toán soát xét", "Trưởng phòng Kinh doanh xác nhận", "Ban Giám đốc ký");
        var legalId = await SeededUserIdAsync("LEGAL_OFFICER");
        var accountantId = await SeededUserIdAsync("ACCOUNTANT");
        var salesHeadId = await SeededUserIdAsync("DEPT_HEAD:CRM");
        var boardId = await SeededUserIdAsync("BGD");
        steps[0].GetProperty("candidates").EnumerateArray().Select(c => c.GetProperty("id").GetInt32())
            .Should().Contain(new[] { legalId, accountantId });

        var submitted = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/submit",
            new { reviewerUserIds = Array.Empty<int>(), approverUserIds = new[] { accountantId, salesHeadId, boardId } });
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());

        // Only the picked person decides step one; the other role and the later steps wait.
        foreach (var role in new[] { "LEGAL_OFFICER", "DEPT_HEAD:CRM" })
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
            (await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/approve", new { }))
                .IsSuccessStatusCode.Should().BeFalse($"{role} is not the one picked for step one");
        }

        // A return needs a reason and sends the contract back to the salesperson.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ACCOUNTANT"));
        var noReason = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/reject", new { note = " " });
        noReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(noReason)).GetProperty("code").GetString().Should().Be("CONTRACT_REVIEW_REASON_REQUIRED");
        var returned = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/reject",
            new { note = "Điều khoản thanh toán chưa khớp báo giá" });
        returned.StatusCode.Should().Be(HttpStatusCode.OK, await returned.Content.ReadAsStringAsync());
        (await ReadJsonAsync(returned)).GetProperty("status").GetString().Should().Be("Draft");

        // Sent again, one approval per step carries it through.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/submit",
            new { reviewerUserIds = Array.Empty<int>(), approverUserIds = new[] { legalId, salesHeadId, boardId } }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        foreach (var role in new[] { "LEGAL_OFFICER", "DEPT_HEAD:CRM", "BGD" })
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
            var approved = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/approve", new { });
            approved.StatusCode.Should().Be(HttpStatusCode.OK, $"{role}: {await approved.Content.ReadAsStringAsync()}");
        }
        var contract = await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(item => item.Id == contractId));
        contract.Status.Should().Be(ContractStatus.Approved);
    }

    private async Task<(int ContractId, int LegalId, int SalesHeadId)> SalesContractWithTwoStepReviewAsync()
    {
        await RemoveContractSignWorkflowAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        (await Client.PostAsJsonAsync("/api/workflows", new
        {
            module = "contracts",
            action = "sign",
            name = "Ký hợp đồng",
            isActive = true,
            sortOrder = 20,
            steps = new object[]
            {
                new { order = 1, name = "Pháp chế soát xét", approverRoles = new[] { "LEGAL_OFFICER" }, approverRoleGroups = Array.Empty<string>(), slaHours = 24 },
                new { order = 2, name = "Trưởng phòng Kinh doanh xác nhận", approverRoles = new[] { "DEPT_HEAD:CRM" }, approverRoleGroups = Array.Empty<string>(), slaHours = 24 },
            },
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var contractId = await CreateContractAsync(await CreateCustomerAsync());
        return (contractId, await SeededUserIdAsync("LEGAL_OFFICER"), await SeededUserIdAsync("DEPT_HEAD:CRM"));
    }

    private Task<List<ApprovalEmail>> ApprovalEmailsOfAsync(int contractId) => WithDbAsync(db =>
        db.ApprovalEmails.AsNoTracking().Where(e => e.RefEntityType == "Contract" && e.RefEntityId == contractId)
            .OrderBy(e => e.Id).ToListAsync());

    [Fact]
    public async Task ContractReview_QueuesTheRequestAndResultEmails_ToTheRightPeople()
    {
        try
        {
            var (contractId, legalId, salesHeadId) = await SalesContractWithTwoStepReviewAsync();
            var saleId = await SeededUserIdAsync("SALE");
            (await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/submit",
                new { reviewerUserIds = Array.Empty<int>(), approverUserIds = new[] { legalId, salesHeadId } }))
                .StatusCode.Should().Be(HttpStatusCode.OK);

            var queued = await ApprovalEmailsOfAsync(contractId);
            queued.Should().ContainSingle();
            queued[0].ToUserId.Should().Be(legalId);
            queued[0].TemplateCode.Should().Be("contract.review-requested");
            queued[0].Status.Should().Be(ApprovalEmail.Pending);
            queued[0].Body.Should().Contain($"/admin/contracts/{contractId}");

            foreach (var role in new[] { "LEGAL_OFFICER", "DEPT_HEAD:CRM" })
            {
                await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
                (await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/approve", new { }))
                    .StatusCode.Should().Be(HttpStatusCode.OK);
            }
            var all = await ApprovalEmailsOfAsync(contractId);
            all.Select(e => (e.ToUserId, e.TemplateCode)).Should().Equal(
                (legalId, "contract.review-requested"),
                (salesHeadId, "contract.review-requested"),
                (saleId, "contract.review-approved"));
        }
        finally
        {
            await RemoveContractSignWorkflowAsync();
        }
    }

    [Fact]
    public async Task ContractReview_Submit_IsBlockedWhenAnApproverHasNoEmail()
    {
        var originalEmail = "";
        var legalUserId = 0;
        try
        {
            var (contractId, legalId, salesHeadId) = await SalesContractWithTwoStepReviewAsync();
            legalUserId = legalId;
            await WithDbAsync(async db =>
            {
                var legal = await db.Users.SingleAsync(u => u.Id == legalId);
                originalEmail = legal.Email;
                legal.Email = "";
                await db.SaveChangesAsync();
            });

            var blocked = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/submit",
                new { reviewerUserIds = Array.Empty<int>(), approverUserIds = new[] { legalId, salesHeadId } });

            blocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(blocked);
            body.GetProperty("code").GetString().Should().Be("APPROVAL_EMAIL_MISSING");
            body.GetProperty("people").EnumerateArray().Select(p => p.GetProperty("userId").GetInt32())
                .Should().Equal(legalId);
            (await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(c => c.Id == contractId)))
                .Status.Should().Be(ContractStatus.Draft);
            (await ApprovalEmailsOfAsync(contractId)).Should().BeEmpty();
        }
        finally
        {
            if (legalUserId != 0)
                await WithDbAsync(async db =>
                {
                    (await db.Users.SingleAsync(u => u.Id == legalUserId)).Email = originalEmail;
                    await db.SaveChangesAsync();
                });
            await RemoveContractSignWorkflowAsync();
        }
    }

    [Fact]
    public async Task ApprovalEmailTemplate_SwitchedOff_QueuesNothing_AndOnlyAdministratorsCanChangeIt()
    {
        const string code = "contract.review-requested";
        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
            (await Client.GetAsync("/api/approval-emails/templates")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
            var template = (await ReadJsonAsync(await Client.GetAsync("/api/approval-emails/templates")))
                .EnumerateArray().Single(t => t.GetProperty("code").GetString() == code);
            var saved = await Client.PutAsJsonAsync($"/api/approval-emails/templates/{code}", new
            {
                enabled = false,
                subject = template.GetProperty("subject").GetString(),
                body = template.GetProperty("body").GetString(),
                rowVersion = template.GetProperty("rowVersion").GetString(),
            });
            saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());

            var (contractId, legalId, salesHeadId) = await SalesContractWithTwoStepReviewAsync();
            (await Client.PostAsJsonAsync($"/api/contracts/{contractId}/review/submit",
                new { reviewerUserIds = Array.Empty<int>(), approverUserIds = new[] { legalId, salesHeadId } }))
                .StatusCode.Should().Be(HttpStatusCode.OK);
            (await ApprovalEmailsOfAsync(contractId)).Should().BeEmpty();

            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
            var invalid = await Client.PostAsJsonAsync($"/api/approval-emails/templates/{code}/preview",
                new { subject = "NICON {{unknown}}", body = template.GetProperty("body").GetString() });
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(invalid)).GetProperty("code").GetString().Should().Be("APPROVAL_EMAIL_TEMPLATE_INVALID");
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                (await db.ApprovalEmailTemplates.SingleAsync(t => t.Code == code)).Enabled = true;
                await db.SaveChangesAsync();
            });
            await RemoveContractSignWorkflowAsync();
        }
    }

    [Fact]
    public async Task DeletionImpact_BlocksWhileAnApprovalEmailIsPending_AndDeletesItOnceSent()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var contractId = await CreateContractAsync(await CreateCustomerAsync());
        var saleId = await SeededUserIdAsync("SALE");
        var emailId = await WithDbAsync(async db =>
        {
            var row = new ApprovalEmail
            {
                TemplateCode = "contract.review-requested",
                RefEntityType = "Contract",
                RefEntityId = contractId,
                ToUserId = saleId,
                ToEmail = "sale@nicon.test",
                Subject = "s",
                Body = "b",
            };
            db.ApprovalEmails.Add(row);
            await db.SaveChangesAsync();
            return row.Id;
        });
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));

        var pending = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}/deletion-impact"));
        pending.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        pending.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("key").GetString() == "contract.approvalEmailsPending")
            .GetProperty("action").GetString().Should().Be("Block");

        await WithDbAsync(async db =>
        {
            (await db.ApprovalEmails.SingleAsync(e => e.Id == emailId)).Status = ApprovalEmail.Sent;
            await db.SaveChangesAsync();
        });
        var sent = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}/deletion-impact"));
        sent.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        sent.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("key").GetString() == "contract.approvalEmails")
            .GetProperty("action").GetString().Should().Be("Delete");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not base64!")]
    public async Task ApprovalEmailTemplate_Save_NeedsAValidRowVersion(string? rowVersion)
    {
        const string code = "contract.review-requested";
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var template = (await ReadJsonAsync(await Client.GetAsync("/api/approval-emails/templates")))
            .EnumerateArray().Single(t => t.GetProperty("code").GetString() == code);

        var refused = await Client.PutAsJsonAsync($"/api/approval-emails/templates/{code}", new
        {
            enabled = false,
            subject = template.GetProperty("subject").GetString(),
            body = template.GetProperty("body").GetString(),
            rowVersion,
        });

        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("APPROVAL_EMAIL_TEMPLATE_STALE");
        (await WithDbAsync(db => db.ApprovalEmailTemplates.AsNoTracking().SingleAsync(t => t.Code == code)))
            .Enabled.Should().BeTrue();
    }

    [Fact]
    public async Task NotificationTemplate_OfAnApprovalEmail_CannotBeRoutedToEmail()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));

        var refused = await Client.PutAsJsonAsync("/api/notifications/templates/contract.review-requested",
            new { channel = "Email", isActive = true });

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("APPROVAL_EMAIL_CHANNEL_MANAGED");
    }

    private Task<int> SeededUserIdAsync(string roleCode) => WithDbAsync(db => db.Users.AsNoTracking()
        .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[roleCode])
        .Select(user => user.Id).SingleAsync());

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Transition_ApprovedToSigned_NonqualifyingAttachment_DoesNotPermitSigning(bool otherContract)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        var attachmentContractId = otherContract ? await CreateContractAsync(customerId) : contractId;
        using var form = CreateFileForm("NICON contract evidence", "NICON-ho-so.pdf");
        form.Add(new StringContent(otherContract ? "SignedScan" : "Supporting"), "kind");
        var uploaded = await Client.PostAsync($"/api/contracts/{attachmentContractId}/attachments", form);
        uploaded.StatusCode.Should().Be(HttpStatusCode.Created, await uploaded.Content.ReadAsStringAsync());
        await ApproveContractReviewAsync(contractId);

        var response = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new { newStatus = "Signed" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("CONTRACT_SIGNED_SCAN_REQUIRED");
        (await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(item => item.Id == contractId)))
            .Status.Should().Be(ContractStatus.Approved);
    }

    [Fact]
    public async Task Transition_CompanyContract_RequiresTaxIdAndLegalRepresentative()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var customerId = await WithDbAsync(async db =>
        {
            var customer = new Customer
            {
                Type = CustomerType.Company,
                Name = "Signing gate company",
                Address = "1 Nguyen Trai",
                RepresentativeName = "Legal Representative",
                SourceCode = "marketing",
                Contacts =
                [
                    new CustomerContact
                    {
                        FullName = "Legal Representative",
                        IsPrimary = true,
                        IsLegalRepresentative = true,
                        LegalRepresentativeSince = DateTime.UtcNow,
                    },
                ],
            };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            db.OperationalProjects.Add(new OperationalProject
            {
                Code = $"PJ-SIGN-{Guid.NewGuid():N}"[..20],
                Name = "Signing gate project",
                CustomerId = customer.Id,
            });
            await db.SaveChangesAsync();
            return customer.Id;
        });
        await SeedApprovedQuoteAsync(customerId);
        var contractId = await CreateContractAsync(customerId);
        await AddSignedScanAsync(contractId);
        await ApproveContractReviewAsync(contractId);

        var missingTax = await Client.PostAsJsonAsync(
            $"/api/contracts/{contractId}/transition",
            new { newStatus = "Signed" });
        missingTax.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        // The message names the customer, what is missing and where to add it.
        (await missingTax.Content.ReadAsStringAsync()).Should()
            .Contain("Signing gate company").And.Contain("thiếu mã số thuế").And.Contain("trang Khách hàng");
        var afterMissingTax = await WithDbAsync(db => db.Contracts.AsNoTracking()
            .SingleAsync(item => item.Id == contractId));
        afterMissingTax.Status.Should().Be(ContractStatus.Approved);
        var unchangedRowVersion = afterMissingTax.RowVersion.ToArray();
        var unchangedUpdatedAt = afterMissingTax.UpdatedAt;

        await WithDbAsync(async db =>
        {
            var customer = await db.Customers.SingleAsync(item => item.Id == customerId);
            customer.TaxId = "TAX-SIGNING";
            var representative = await db.CustomerContacts.SingleAsync(item => item.CustomerId == customerId);
            representative.IsLegalRepresentative = false;
            representative.LegalRepresentativeSince = null;
            await db.SaveChangesAsync();
        });
        var missingRepresentative = await Client.PostAsJsonAsync(
            $"/api/contracts/{contractId}/transition",
            new { newStatus = "Signed" });
        missingRepresentative.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await missingRepresentative.Content.ReadAsStringAsync()).Should()
            .Contain("thiếu người đại diện theo pháp luật").And.NotContain("mã số thuế");
        var afterMissingRepresentative = await WithDbAsync(db => db.Contracts.AsNoTracking()
            .SingleAsync(item => item.Id == contractId));
        afterMissingRepresentative.Status.Should().Be(ContractStatus.Approved);
        afterMissingRepresentative.RowVersion.Should().Equal(unchangedRowVersion);
        afterMissingRepresentative.UpdatedAt.Should().Be(unchangedUpdatedAt);

        await WithDbAsync(async db =>
        {
            var representative = await db.CustomerContacts.SingleAsync(item => item.CustomerId == customerId);
            representative.IsLegalRepresentative = true;
            representative.LegalRepresentativeSince = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });
        var signed = await Client.PostAsJsonAsync(
            $"/api/contracts/{contractId}/transition",
            new { newStatus = "Signed" });
        signed.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Transition_SignedToInProgress_WithoutScan_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        await WithDbAsync(async db =>
        {
            var legacy = await db.Contracts.SingleAsync(item => item.Id == contractId);
            legacy.Status = ContractStatus.Signed;
            await db.SaveChangesAsync();
        });
        var before = await WithDbAsync(db => db.Contracts.AsNoTracking()
            .SingleAsync(contract => contract.Id == contractId));
        var projectCountBefore = await WithDbAsync(db => db.DesignProjects
            .CountAsync(project => project.ContractId == contractId));

        var res = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new { newStatus = "InProgress" });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var after = await WithDbAsync(db => db.Contracts.AsNoTracking()
            .SingleAsync(contract => contract.Id == contractId));
        after.Status.Should().Be(before.Status);
        after.SignedDate.Should().Be(before.SignedDate);
        after.UpdatedAt.Should().Be(before.UpdatedAt);
        after.UpdatedByUserId.Should().Be(before.UpdatedByUserId);
        after.RowVersion.Should().Equal(before.RowVersion);
        (await WithDbAsync(db => db.DesignProjects.CountAsync(project => project.ContractId == contractId)))
            .Should().Be(projectCountBefore);
    }

    [Fact]
    public async Task Transition_SignedToInProgress_DoesNotRequireLegalActivation()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId, status: "Signed");
        await WithDbAsync(async db =>
        {
            db.ContractAttachments.Add(new ContractAttachment
            {
                ContractId = contractId,
                Kind = ContractAttachmentKind.SignedScan,
                FilePath = "/files/contracts/signed-test.pdf",
                OriginalFileName = "signed-test.pdf",
                ContentType = "application/pdf",
                FileSize = 1,
            });
            await db.SaveChangesAsync();
        });

        var response = await Client.PostAsJsonAsync(
            $"/api/contracts/{contractId}/transition", new { newStatus = "InProgress" });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await ReadJsonAsync(response)).GetProperty("status").GetString().Should().Be("InProgress");
    }

    [Fact]
    public async Task CreateDesignProject_FromContract_DesignLeadCannotInitiate()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:DESIGN"));
        var response = await Client.PostAsync($"/api/contracts/{contractId}/design-project", null);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.DesignProjects.CountAsync(project => project.ContractId == contractId)))
            .Should().Be(0);
    }

    [Fact]
    public async Task CreateDesignProject_FromPurchaseOrder_IsRejected()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        var contractNumber = await WithDbAsync(async db =>
        {
            var contract = await db.Contracts.SingleAsync(item => item.Id == contractId);
            contract.Direction = ContractDirection.Downstream;
            await db.SaveChangesAsync();
            return contract.ContractNumber;
        });

        var response = await Client.PostAsync($"/api/contracts/{contractId}/design-project", null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("message").GetString().Should().Contain(contractNumber);
        (await WithDbAsync(db => db.DesignProjects.CountAsync(project => project.ContractId == contractId)))
            .Should().Be(0);
    }

    [Fact]
    public async Task ContractWithADesign_CannotTurnIntoAPurchaseOrder()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var contractId = await CreateContractAsync(await CreateCustomerAsync());
        (await Client.PostAsync($"/api/contracts/{contractId}/design-project", null)).EnsureSuccessStatusCode();
        var before = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}"));
        var payload = JsonNode.Parse(before.GetRawText())!.AsObject();
        payload["direction"] = "Downstream";

        var response = await Client.PutAsJsonAsync($"/api/contracts/{contractId}", payload);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(response);
        body.GetProperty("code").GetString().Should().Be("CONTRACT_DESIGN_DIRECTION_LOCKED");
        body.GetProperty("message").GetString().Should().Contain(before.GetProperty("contractNumber").GetString()!);
        (await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}")))
            .GetProperty("direction").GetString().Should().Be("Upstream");
    }

    [Fact]
    public async Task CreateDesignProject_FromContract_ReusesPreContractProject()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        var operationalProjectId = await WithDbAsync(db => db.Contracts
            .Where(item => item.Id == contractId)
            .Select(item => item.OperationalProjectId!.Value)
            .SingleAsync());
        var designProjectId = await WithDbAsync(async db =>
        {
            var project = new DesignProject
            {
                ProjectCode = $"DP-{Guid.NewGuid():N}"[..20],
                Name = "Concept trước hợp đồng",
                CustomerId = customerId,
                OperationalProjectId = operationalProjectId,
                CurrentStage = DesignProjectStage.Concept,
                Status = DesignProjectStatus.Active,
            };
            db.DesignProjects.Add(project);
            await db.SaveChangesAsync();
            return project.Id;
        });

        var detail = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}"));
        detail.GetProperty("designProjectId").GetInt32().Should().Be(designProjectId);
        var first = await Client.PostAsync($"/api/contracts/{contractId}/design-project", null);
        var second = await Client.PostAsync($"/api/contracts/{contractId}/design-project", null);

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(first)).GetProperty("id").GetInt32().Should().Be(designProjectId);
        (await ReadJsonAsync(second)).GetProperty("id").GetInt32().Should().Be(designProjectId);
        (await WithDbAsync(db => db.DesignProjects.CountAsync(project =>
            project.OperationalProjectId == operationalProjectId))).Should().Be(1);
    }

    [Fact]
    public async Task Transition_IllegalPath_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);

        var res = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new { newStatus = "Completed" });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Transition_LegacyUnclassifiedContract_ReturnsBadRequestWithoutMutation()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await WithDbAsync(async db =>
        {
            var entity = new Contract
            {
                ContractNumber = $"HD-LEGACY-{Guid.NewGuid():N}"[..30],
                CustomerId = customerId,
                Direction = ContractDirection.Upstream,
                Type = ContractType.Unclassified,
                Status = ContractStatus.Draft,
            };
            db.Contracts.Add(entity);
            await db.SaveChangesAsync();
            return entity.Id;
        });

        var response = await Client.PostAsJsonAsync(
            $"/api/contracts/{contractId}/transition",
            new { newStatus = "Signed" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Contracts.SingleAsync(item => item.Id == contractId)))
            .Status.Should().Be(ContractStatus.Draft);
    }

    [Fact]
    public async Task Milestone_StatusUpdate_SaleContractCannotBeMarkedPaidByHand()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var accountantUserId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["ACCOUNTANT"])
            .Select(user => user.Id)
            .SingleAsync());

        var body = new
        {
            customerId,
            direction = "Upstream",
            quoteId = _approvedQuoteIds[customerId],
            type = "DesignAndBuild",
            status = "Draft",
            value = 100_000_000,
            paymentMilestones = new object[]
            {
                new { order = 1, name = "M1", percentValue = 100m, status = "Pending" },
            },
        };
        var created = await Client.PostAsJsonAsync("/api/contracts", body);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var createdJson = await ReadJsonAsync(created);
        var contractId = createdJson.GetProperty("id").GetInt32();
        var milestoneId = createdJson.GetProperty("paymentMilestones")[0].GetProperty("id").GetInt32();

        var paid = await Client.PatchAsJsonAsync(
            $"/api/contracts/{contractId}/milestones/{milestoneId}/status",
            new
            {
                status = "Paid",
                actualPaymentDate = "2026-08-30T15:45:00Z",
                responsibleAccountantUserId = accountantUserId,
            });

        paid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(paid)).GetProperty("code").GetString().Should().Be("MILESTONE_PAID_NEEDS_RECEIPT");
        var persisted = await WithDbAsync(db => db.ContractPaymentMilestones.AsNoTracking()
            .SingleAsync(item => item.Id == milestoneId));
        persisted.Status.Should().Be(PaymentMilestoneStatus.Pending);
    }

    [Fact]
    public async Task Milestone_StatusUpdate_WithoutManagePermission_IsForbiddenAndPreservesState()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var created = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            direction = "Upstream",
            quoteId = _approvedQuoteIds[customerId],
            type = "DesignAndBuild",
            status = "Draft",
            value = 100_000_000,
            paymentMilestones = new object[]
            {
                new { order = 1, name = "M1", percentValue = 100m, status = "Pending" },
            },
        });
        created.EnsureSuccessStatusCode();
        var createdJson = await ReadJsonAsync(created);
        var contractId = createdJson.GetProperty("id").GetInt32();
        var milestoneId = createdJson.GetProperty("paymentMilestones")[0].GetProperty("id").GetInt32();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PM"));
        var response = await Client.PatchAsJsonAsync(
            $"/api/contracts/{contractId}/milestones/{milestoneId}/status",
            new { status = "Paid", actualPaymentDate = "2026-08-30T00:00:00Z" });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var persisted = await WithDbAsync(db => db.ContractPaymentMilestones
            .AsNoTracking()
            .SingleAsync(milestone => milestone.Id == milestoneId));
        persisted.Status.Should().Be(NihomeBackend.Models.PaymentMilestoneStatus.Pending);
        persisted.ActualPaymentDate.Should().BeNull();
    }

    [Theory]
    [InlineData(50_000_000L)]
    [InlineData(-50_000_000L)]
    public async Task ApprovedAppendix_ArchiveRestoreAndRepeatedRestore_KeepTotalsCorrect(long delta)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId, status: "Signed", value: 500_000_000m);

        var create = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/appendices", new
        {
            title = "VO test",
            reason = "test reason",
            valueDelta = delta,
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var voId = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();

        var submit = await Client.PostAsync($"/api/contracts/{contractId}/appendices/{voId}/submit", null);
        submit.StatusCode.Should().Be(HttpStatusCode.OK);

        // The Trưởng phòng Kinh doanh sent the appendix, so BGĐ approves it.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "BGD"));
        var approve = await Client.PostAsJsonAsync(
            $"/api/contracts/{contractId}/appendices/{voId}/approve",
            new { note = "OK" });
        approve.StatusCode.Should().Be(HttpStatusCode.OK, await approve.Content.ReadAsStringAsync());
        (await ReadJsonAsync(approve)).GetProperty("status").GetString().Should().Be("Approved");
        var projectId = await WithDbAsync(db => db.Contracts.Where(x => x.Id == contractId)
            .Select(x => x.OperationalProjectId).SingleAsync());
        var url = $"/api/contracts/{contractId}/appendices/{voId}";

        async Task AssertTotalsAsync(decimal expectedDelta, int count)
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
            var detail = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}"));
            detail.GetProperty("approvedVoTotal").GetDecimal().Should().Be(expectedDelta);
            detail.GetProperty("currentValue").GetDecimal().Should().Be(500_000_000m + expectedDelta);
            detail.GetProperty("appendixCount").GetInt32().Should().Be(count);
            var list = await ReadJsonAsync(await Client.GetAsync($"/api/contracts?operationalProjectId={projectId}"));
            var item = list.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetInt32() == contractId);
            item.GetProperty("currentValue").GetDecimal().Should().Be(500_000_000m + expectedDelta);
            item.GetProperty("appendixCount").GetInt32().Should().Be(count);

            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "BGD"));
            var report = await ReadJsonAsync(await Client.GetAsync($"/api/reports/projects?projectId={projectId}"));
            var finance = report.GetProperty("projects")[0].GetProperty("contractualFinance");
            finance.GetProperty("approvedVariationOrderDelta").GetDecimal().Should().Be(expectedDelta);
            finance.GetProperty("contractCurrentValue").GetDecimal().Should().Be(500_000_000m + expectedDelta);
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        }

        await AssertTotalsAsync(delta, 1);
        (await Client.PostAsJsonAsync(url + "/archive", new { reason = "Review supporting documents" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        await AssertTotalsAsync(0m, 0);
        (await Client.PostAsync(url + "/restore", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        await AssertTotalsAsync(delta, 1);
        var repeated = await Client.PostAsync(url + "/restore", null);
        repeated.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(repeated)).GetProperty("code").GetString().Should().Be("CONTRACT_APPENDIX_NOT_ARCHIVED");
        await AssertTotalsAsync(delta, 1);
    }

    private async Task<(int ContractId, int VoId)> SubmittedAppendixDraftAsync()
    {
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId, status: "Signed", value: 500_000_000m);
        var create = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/appendices",
            new { title = "VO email", reason = "Khách đổi vật liệu", valueDelta = 10_000_000m });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        return (contractId, (await ReadJsonAsync(create)).GetProperty("id").GetInt32());
    }

    private Task<List<ApprovalEmail>> AppendixEmailsAsync(int voId) => WithDbAsync(db =>
        db.ApprovalEmails.AsNoTracking().Where(e => e.RefEntityType == "ContractAppendix" && e.RefEntityId == voId)
            .OrderBy(e => e.Id).ToListAsync());

    [Fact]
    public async Task ContractAppendix_QueuesOneRequestToTheApproversCopyingTheSender_AndTheResultToTheSender()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var senderId = await SeededUserIdAsync("DEPT_HEAD:CRM");
        var boardId = await SeededUserIdAsync("BGD");
        var (contractId, voId) = await SubmittedAppendixDraftAsync();

        (await Client.PostAsync($"/api/contracts/{contractId}/appendices/{voId}/submit", null))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var requests = await AppendixEmailsAsync(voId);
        requests.Should().OnlyContain(e => e.TemplateCode == "appendix.review-requested" && e.Status == ApprovalEmail.Pending);
        // One email to the approvers (the board among them), copying the sender.
        var request = requests.Should().ContainSingle().Subject;
        request.ToUserId.Should().NotBe(senderId);
        (await WithDbAsync(db => UsersReachedAsync(db, requests))).Should().Contain([boardId, senderId]);
        requests.Should().OnlyContain(e => e.Body.Contains($"/admin/contracts/{contractId}"));

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "BGD"));
        (await Client.PostAsJsonAsync($"/api/contracts/{contractId}/appendices/{voId}/approve", new { note = "OK" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var result = (await AppendixEmailsAsync(voId)).Single(e => e.TemplateCode == "appendix.review-approved");
        result.ToUserId.Should().Be(senderId);
    }

    [Fact]
    public async Task ContractAppendix_Submit_IsBlockedWhenAnApproverHasNoEmail()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var boardId = await SeededUserIdAsync("BGD");
        var originalEmail = "";
        try
        {
            var (contractId, voId) = await SubmittedAppendixDraftAsync();
            await WithDbAsync(async db =>
            {
                var board = await db.Users.SingleAsync(u => u.Id == boardId);
                originalEmail = board.Email;
                board.Email = "";
                await db.SaveChangesAsync();
            });

            var blocked = await Client.PostAsync($"/api/contracts/{contractId}/appendices/{voId}/submit", null);

            blocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(blocked);
            body.GetProperty("code").GetString().Should().Be("APPROVAL_EMAIL_MISSING");
            body.GetProperty("people").EnumerateArray().Select(p => p.GetProperty("userId").GetInt32()).Should().Contain(boardId);
            (await WithDbAsync(db => db.ContractAppendices.AsNoTracking().SingleAsync(v => v.Id == voId)))
                .Status.Should().Be(ContractAppendixStatus.Draft);
            (await AppendixEmailsAsync(voId)).Should().BeEmpty();
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                (await db.Users.SingleAsync(u => u.Id == boardId)).Email = originalEmail;
                await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task ArchiveAndRestoreApprovedAppendix_AsOwningSale_RequireApproverPermission()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId, status: "Signed", value: 500_000_000m);
        var create = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/appendices", new
        {
            title = "Owned approved VO",
            reason = "Revised contract price",
            valueDelta = 50_000_000m,
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var voId = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();
        (await Client.PostAsync($"/api/contracts/{contractId}/appendices/{voId}/submit", null))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        (await Client.PostAsJsonAsync(
            $"/api/contracts/{contractId}/appendices/{voId}/approve",
            new { note = "Approved" })).StatusCode.Should().Be(HttpStatusCode.OK);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var url = $"/api/contracts/{contractId}/appendices/{voId}";
        var archive = await Client.PostAsJsonAsync(url + "/archive", new { reason = "Need to review the price" });
        archive.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadJsonAsync(archive)).GetProperty("code").GetString().Should().Be("CONTRACT_APPENDIX_LOCKED_NEEDS_APPROVER");
        var refreshed = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}"));
        refreshed.GetProperty("currentValue").GetDecimal().Should().Be(550_000_000m);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        (await Client.PostAsJsonAsync(url + "/archive", new { reason = "Need to review the price" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Client.GetAsync(url + "/deletion-impact")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var restore = await Client.PostAsync(url + "/restore", null);
        restore.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadJsonAsync(restore)).GetProperty("code").GetString().Should().Be("CONTRACT_APPENDIX_LOCKED_NEEDS_APPROVER");
        (await WithDbAsync(db => db.ContractAppendices.SingleAsync(x => x.Id == voId))).Status
            .Should().Be(ContractAppendixStatus.Archived);
    }

    [Fact]
    public async Task CreateAppendix_SameIdempotencyKey_ReplaysWithoutDuplicate()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        var key = $"contract-vo-{Guid.NewGuid():N}";
        var payload = new { title = "VO idempotent", reason = "Retry", valueDelta = 1_000_000m };

        using var firstRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/contracts/{contractId}/appendices")
        {
            Content = JsonContent.Create(payload),
        };
        firstRequest.Headers.Add("Idempotency-Key", key);
        using var first = await Client.SendAsync(firstRequest);
        first.StatusCode.Should().Be(HttpStatusCode.Created);
        var firstBody = await ReadJsonAsync(first);

        using var replayRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/contracts/{contractId}/appendices")
        {
            Content = JsonContent.Create(payload),
        };
        replayRequest.Headers.Add("Idempotency-Key", key);
        using var replay = await Client.SendAsync(replayRequest);

        replay.StatusCode.Should().Be(HttpStatusCode.Created);
        replay.Headers.GetValues("Idempotency-Replayed").Should().ContainSingle("true");
        (await ReadJsonAsync(replay)).GetProperty("id").GetInt32()
            .Should().Be(firstBody.GetProperty("id").GetInt32());
        var list = await Client.GetAsync($"/api/contracts/{contractId}/appendices");
        (await ReadJsonAsync(list)).EnumerateArray()
            .Count(item => item.GetProperty("title").GetString() == "VO idempotent")
            .Should().Be(1);
    }

    [Fact]
    public async Task UpdateAppendix_ThroughDifferentContract_ReturnsNotFound()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var sourceContractId = await CreateContractAsync(customerId);
        var otherContractId = await CreateContractAsync(customerId);
        var create = await Client.PostAsJsonAsync($"/api/contracts/{sourceContractId}/appendices", new
        {
            title = "Source VO",
            reason = "Source contract only",
            valueDelta = 500_000m,
        });
        var voId = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();

        var response = await Client.PutAsJsonAsync($"/api/contracts/{otherContractId}/appendices/{voId}", new
        {
            title = "Cross contract",
            reason = "Must be rejected",
            valueDelta = 900_000m,
        });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var sourceRows = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{sourceContractId}/appendices"));
        sourceRows[0].GetProperty("title").GetString().Should().Be("Source VO");
    }

    [Fact]
    public async Task PurgeAppendix_MissingAppendix_ReturnsNotFound()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        (await PurgeAppendixAsync($"/api/contracts/{contractId}/appendices/9999999", new string('a', 64), "HD #1"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AppendixArchiveRestoreAndPurge_WithoutPermissions_ReturnForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        const string url = "/api/contracts/9999999/appendices/9999999";
        (await Client.PostAsJsonAsync(url + "/archive", new { reason = "Archive adjustment" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.PostAsync(url + "/restore", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync(url + "/deletion-impact")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PurgeAppendixAsync(url, new string('a', 64), "HD #1")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DraftAppendix_OwnerArchivesAndRestoresLegacyFile_OtherOwnerCannot()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var originalOwner = UserIdOf(Client);
        var contractId = await CreateContractAsync(await CreateCustomerAsync());
        var file = await UploadAppendixFileAsync(contractId, "legacy.pdf");
        var voId = await WithDbAsync(async db =>
        {
            var appendix = new ContractAppendix
            {
                ContractId = contractId,
                VoNumber = 1,
                Title = "Legacy appendix",
                Reason = "Legacy evidence",
                ValueDelta = 100m,
                FilePath = file,
                OriginalFileName = "legacy.pdf",
            };
            db.ContractAppendices.Add(appendix);
            await db.SaveChangesAsync();
            return appendix.Id;
        });
        var url = $"/api/contracts/{contractId}/appendices/{voId}";
        var reason = new { reason = "Keep as evidence" };

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.PostAsJsonAsync(url + "/archive", reason)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await WithDbAsync(async db =>
        {
            (await db.Contracts.SingleAsync(item => item.Id == contractId)).OwnerUserId = UserIdOf(Client);
            await db.SaveChangesAsync();
        });
        (await Client.PostAsJsonAsync(url + "/archive", reason)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var archived = (await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}/appendices")))[0];
        archived.GetProperty("archivedFromStatus").GetString().Should().Be("Draft");
        archived.GetProperty("archivedByName").GetString().Should().NotBeNullOrWhiteSpace();
        archived.GetProperty("restoreUntil").GetDateTime().Should().BeAfter(archived.GetProperty("archivedAt").GetDateTime());
        var restored = await Client.PostAsync(url + "/restore", null);
        restored.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(restored)).GetProperty("files")[0].GetProperty("filePath").GetString().Should().Be(file);
        File.Exists(AppendixDiskPath(file)).Should().BeTrue();

        (await Client.PostAsJsonAsync(url + "/archive", reason)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var saleId = UserIdOf(Client);
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        using var impact = await Client.GetAsync(url + "/deletion-impact");
        impact.StatusCode.Should().Be(HttpStatusCode.OK);
        var plan = await ReadJsonAsync(impact);
        var token = plan.GetProperty("planToken").GetString()!;
        var confirmation = plan.GetProperty("requiredConfirmation").GetString()!;
        var before = await WithDbAsync(db => db.ContractAppendices.AsNoTracking().SingleAsync(x => x.Id == voId));
        var purgeGrant = await WithDbAsync(async db =>
        {
            (await db.Contracts.SingleAsync(item => item.Id == contractId)).OwnerUserId = originalOwner;
            var roleId = await db.Users.Where(item => item.Id == saleId).Select(item => item.RoleEntityId).SingleAsync();
            var grant = new RolePermission
            {
                RoleId = roleId!.Value,
                PermissionId = await db.Permissions.Where(item => item.Module == "crm.contracts" && item.Action == "appendix-purge")
                    .Select(item => item.Id).SingleAsync(),
            };
            db.RolePermissions.Add(grant);
            await db.SaveChangesAsync();
            return grant;
        });

        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
            var permissions = await WithDbAsync(db => new PermissionService(db).GetForUserAsync(saleId));
            permissions.Should().Contain(["crm.contracts.appendix-restore", "crm.contracts.appendix-purge"]);
            permissions.Should().NotContain("crm.contracts.view.all");
            (await Client.PostAsync(url + "/restore", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await Client.GetAsync(url + "/deletion-impact")).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await PurgeAppendixAsync(url, token, confirmation)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await WithDbAsync(db => db.ContractAppendices.AsNoTracking().SingleAsync(x => x.Id == voId)))
                .Should().BeEquivalentTo(before);
            File.Exists(AppendixDiskPath(file)).Should().BeTrue();
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                db.RolePermissions.Remove(purgeGrant);
                await db.SaveChangesAsync();
            });
        }

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        (await PurgeAppendixAsync(url, token, confirmation)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task SubmittedAppendix_LeavesAndReentersApprovalQueue()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var (contractId, voId) = await SubmittedAppendixDraftAsync();
        var url = $"/api/contracts/{contractId}/appendices/{voId}";
        (await Client.PostAsync(url + "/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));

        async Task<bool> InQueueAsync()
        {
            var queue = await ReadJsonAsync(await Client.GetAsync("/api/my-work/approvals"));
            return queue.GetProperty("items").EnumerateArray().Any(item =>
                item.GetProperty("source").GetString() == "ContractAppendix" && item.GetProperty("id").GetInt32() == voId);
        }

        (await InQueueAsync()).Should().BeTrue();
        (await Client.PostAsJsonAsync(url + "/archive", new { reason = "Need more evidence" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await InQueueAsync()).Should().BeFalse();
        (await Client.PostAsync(url + "/restore", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await InQueueAsync()).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PermanentDeletion_CleansBothArchivedAppendixFiles(bool deleteContract)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var contractId = await CreateContractAsync(await CreateCustomerAsync());
        var first = await UploadAppendixFileAsync(contractId, "first.pdf");
        var second = await UploadAppendixFileAsync(contractId, "second.pdf");
        var created = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/appendices", new
        {
            title = "Appendix with multiple files",
            reason = "Revised quantities",
            valueDelta = 10m,
            files = new[] { new { filePath = first }, new { filePath = second } },
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var voId = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();
        var url = $"/api/contracts/{contractId}/appendices/{voId}";
        var archive = new { reason = "Superseded documents" };

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        (await Client.GetAsync(url + "/deletion-impact")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await PurgeAppendixAsync(url, new string('a', 64), "HD #1")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.PostAsJsonAsync(url + "/archive", archive)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        if (deleteContract)
        {
            var plan = await GetDeletionImpactAsync(contractId);
            plan.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("key").GetString() == "contract.localFiles")
                .GetProperty("count").GetInt32().Should().Be(2);
            (await ConfirmDeleteAsync(contractId, plan)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        }
        else
        {
            var originalPlan = await ReadJsonAsync(await Client.GetAsync(url + "/deletion-impact"));
            originalPlan.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("key").GetString() == "contract.localFiles")
                .GetProperty("count").GetInt32().Should().Be(2);
            var token = originalPlan.GetProperty("planToken").GetString()!;
            var confirmation = originalPlan.GetProperty("requiredConfirmation").GetString()!;
            // A purge without its confirmation body never reaches the action.
            (await Client.DeleteAsync(url)).StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
            var wrongCode = await PurgeAppendixAsync(url, token, confirmation + " ");
            wrongCode.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
            (await Client.PostAsync(url + "/restore", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            foreach (var path in new[] { first, second })
                (await Client.GetAsync($"/api/contracts/{contractId}/appendices/files/{Path.GetFileName(path)}/content"))
                    .StatusCode.Should().Be(HttpStatusCode.OK);
            (await Client.PostAsJsonAsync(url + "/archive", new { reason = "Archived again" }))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);
            await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
            var stale = await PurgeAppendixAsync(url, token, confirmation);
            stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await ReadJsonAsync(stale)).GetProperty("code").GetString().Should().Be("CONTRACT_APPENDIX_DELETION_PLAN_CHANGED");
            (await WithDbAsync(db => db.ContractAppendices.SingleAsync(x => x.Id == voId))).Status
                .Should().Be(ContractAppendixStatus.Archived);
            File.Exists(AppendixDiskPath(first)).Should().BeTrue();
            File.Exists(AppendixDiskPath(second)).Should().BeTrue();
            var current = await ReadJsonAsync(await Client.GetAsync(url + "/deletion-impact"));
            (await PurgeAppendixAsync(url, current.GetProperty("planToken").GetString()!, confirmation))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        (await WithDbAsync(db => db.ContractAppendices.AnyAsync(x => x.Id == voId))).Should().BeFalse();
        File.Exists(AppendixDiskPath(first)).Should().BeFalse();
        File.Exists(AppendixDiskPath(second)).Should().BeFalse();
    }

    private async Task<string> UploadAppendixFileAsync(int contractId, string name)
    {
        using var form = CreateFileForm("Contract appendix attachment", name);
        var response = await Client.PostAsync($"/api/contracts/{contractId}/appendices/files", form);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await ReadJsonAsync(response)).GetProperty("filePath").GetString()!;
    }

    private string AppendixDiskPath(string path) => Path.Combine(
        Factory.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath, "wwwroot", "files", "contracts", Path.GetFileName(path));

    private async Task<HttpResponseMessage> PurgeAppendixAsync(string url, string planToken, string confirmation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, url)
        {
            Content = JsonContent.Create(new { planToken, confirmation }),
        };
        return await Client.SendAsync(request);
    }

    [Fact]
    public async Task VoReject_WithoutNote_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId, status: "Signed");

        var create = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/appendices", new
        {
            title = "VO test",
            reason = "reason",
            valueDelta = 10_000_000m,
        });
        var voId = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();
        await Client.PostAsync($"/api/contracts/{contractId}/appendices/{voId}/submit", null);

        var rej = await Client.PostAsJsonAsync(
            $"/api/contracts/{contractId}/appendices/{voId}/reject",
            new { note = (string?)null });
        rej.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Approve_AsSaleWithoutViewAll_Returns403()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId, status: "Signed");
        var create = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/appendices", new
        {
            title = "VO",
            reason = "R",
            valueDelta = 1_000m,
        });
        var voId = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();
        await Client.PostAsync($"/api/contracts/{contractId}/appendices/{voId}/submit", null);

        var approve = await Client.PostAsJsonAsync(
            $"/api/contracts/{contractId}/appendices/{voId}/approve",
            new { note = "" });
        approve.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Get_ReturnsCurrentValueAndCounts()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);

        var res = await Client.GetAsync($"/api/contracts/{contractId}");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);
        body.GetProperty("approvedVoTotal").GetDecimal().Should().Be(0);
        body.GetProperty("currentValue").GetDecimal().Should().Be(100_000_000m);
        body.GetProperty("hasSignedScan").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Timeline_ReturnsAuditEvents()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();
        var contractId = await CreateContractAsync(customerId);
        await AddSignedScanAsync(contractId);
        // Trigger a couple of audited actions so the timeline has content.
        await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition", new { newStatus = "Signed" });

        var res = await Client.GetAsync($"/api/contracts/{contractId}/timeline");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(res)).ValueKind.Should().Be(System.Text.Json.JsonValueKind.Array);
    }

    [Fact]
    public async Task WonOpportunity_LastQualifyingContract_CannotBeCancelled_ButDeleteReopensOpportunity()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var ids = await WithDbAsync(async db =>
        {
            var customer = new Customer { Name = "Won customer", Type = CustomerType.Company, SourceCode = "marketing" };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            var opportunity = new Opportunity
            {
                Name = "Won deal",
                CustomerId = customer.Id,
                Stage = OpportunityStage.Won,
            };
            db.Opportunities.Add(opportunity);
            await db.SaveChangesAsync();
            var contract = new Contract
            {
                ContractNumber = "HD-WON-" + Guid.NewGuid().ToString("N")[..8],
                CustomerId = customer.Id,
                OpportunityId = opportunity.Id,
                Status = ContractStatus.Signed,
                SignedDate = DateTime.UtcNow,
                Value = 1_000_000m,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            return (ContractId: contract.Id, OpportunityId: opportunity.Id);
        });

        (await Client.PostAsJsonAsync($"/api/contracts/{ids.ContractId}/transition", new { newStatus = "Cancelled" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var impact = await GetDeletionImpactAsync(ids.ContractId);
        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "contract.wonOpportunityLosesContract" &&
            item.GetProperty("action").GetString() == "Unlink");

        // Deleting a signed contract reopens the win, so it needs the right to cancel a signed contract.
        using var refused = await ConfirmDeleteAsync(ids.ContractId, impact);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(refused)).GetProperty("message").GetString().Should().Contain("crm.contracts.cancel-signed");
        (await WithDbAsync(db => db.Contracts.AnyAsync(item => item.Id == ids.ContractId))).Should().BeTrue();

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        (await ConfirmDeleteAsync(ids.ContractId, impact)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var after = await WithDbAsync(async db => new
        {
            ContractExists = await db.Contracts.AnyAsync(item => item.Id == ids.ContractId),
            Opportunity = await db.Opportunities.AsNoTracking().SingleAsync(item => item.Id == ids.OpportunityId),
        });
        after.ContractExists.Should().BeFalse();
        after.Opportunity.Stage.Should().Be(OpportunityStage.Negotiation);
        after.Opportunity.WonQuoteId.Should().BeNull();
    }

    [Theory]
    [InlineData(false, false, false, QuoteStatus.Approved)]
    [InlineData(false, false, false, QuoteStatus.Approved, true)]
    [InlineData(false, true, false, QuoteStatus.Expired)]
    [InlineData(false, false, true, QuoteStatus.CustomerApproved)]
    [InlineData(true, false, false, QuoteStatus.Approved)]
    public async Task LosingLastSignedContractUpdatesStandaloneFileQuote(
        bool delete, bool expired, bool otherSigned, QuoteStatus expected, bool ordinaryCancel = false)
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var (contractId, quoteId) = await WithDbAsync(async db =>
        {
            var owner = UserIdOf(Client);
            var customer = new Customer { Name = "Standalone signed quote customer", OwnerUserId = owner };
            var quote = new Quote
            {
                Code = $"Q-REOPEN-{Guid.NewGuid():N}",
                Customer = customer,
                OwnerUserId = owner,
                Method = QuoteMethod.File,
                Status = QuoteStatus.CustomerApproved,
                ClosedAt = DateTime.UtcNow,
                ValidUntil = DateTime.UtcNow.AddDays(expired ? -10 : 10),
            };
            Contract Signed() => new()
            {
                ContractNumber = $"CT-REOPEN-{Guid.NewGuid():N}",
                Customer = customer,
                Quote = quote,
                Direction = ContractDirection.Upstream,
                Type = ContractType.DesignAndBuild,
                Status = ContractStatus.Signed,
                SignedDate = DateTime.UtcNow.Date,
                OwnerUserId = owner,
            };
            var contract = Signed();
            db.Contracts.Add(contract);
            if (otherSigned) db.Contracts.Add(Signed());
            await db.SaveChangesAsync();
            return (contract.Id, quote.Id);
        });
        if (delete)
        {
            var impact = await GetDeletionImpactAsync(contractId);
            impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
                item.GetProperty("key").GetString() == "contract.quoteReopens");
            var result = await ConfirmDeleteAsync(contractId, impact);
            result.IsSuccessStatusCode.Should().BeTrue(await result.Content.ReadAsStringAsync());
        }
        else if (ordinaryCancel)
        {
            var result = await Client.PostAsJsonAsync($"/api/contracts/{contractId}/transition",
                new { newStatus = "Cancelled" });
            result.IsSuccessStatusCode.Should().BeTrue(await result.Content.ReadAsStringAsync());
        }
        else
        {
            var result = await PostCancelSignedAsync(contractId, "Customer requested a replacement contract.");
            result.IsSuccessStatusCode.Should().BeTrue(await result.Content.ReadAsStringAsync());
        }

        var quote = await WithDbAsync(db => db.Quotes.AsNoTracking().Include(row => row.ApprovalLogs)
            .SingleAsync(row => row.Id == quoteId));
        quote.Status.Should().Be(expected);
        if (otherSigned)
            quote.ClosedAt.Should().NotBeNull();
        else
        {
            quote.ClosedAt.Should().BeNull();
            quote.ApprovalLogs.Should().ContainSingle(log => log.Action == QuoteWorkflowAction.Reopen);
        }
    }

    [Fact]
    public async Task CancelSigned_ByAdmin_CancelsContractAndReopensWonOpportunity()
    {
        var ids = await SeedSignedWonContractAsync();
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var response = await PostCancelSignedAsync(ids.ContractId, "Hợp đồng có sai sót, sẽ lập hợp đồng mới.");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await ReadJsonAsync(response)).GetProperty("status").GetString().Should().Be("Cancelled");
        var after = await WithDbAsync(async db => new
        {
            Contract = await db.Contracts.AsNoTracking().SingleAsync(item => item.Id == ids.ContractId),
            Opportunity = await db.Opportunities.AsNoTracking().SingleAsync(item => item.Id == ids.OpportunityId),
            Reopened = await db.OpportunityActivities.AnyAsync(item =>
                item.OpportunityId == ids.OpportunityId && item.Content.Contains("Won → Negotiation")),
        });
        after.Contract.Note.Should().Contain("Hợp đồng có sai sót");
        after.Opportunity.Stage.Should().Be(OpportunityStage.Negotiation);
        after.Opportunity.ClosedAt.Should().BeNull();
        after.Opportunity.WonQuoteId.Should().BeNull();
        after.Opportunity.WonTenderId.Should().BeNull();
        after.Opportunity.WinProbability.Should().Be(50);
        after.Reopened.Should().BeTrue();
    }

    [Fact]
    public async Task CancelSigned_WithoutPermission_IsForbiddenAndChangesNothing()
    {
        var ids = await SeedSignedWonContractAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));

        var response = await PostCancelSignedAsync(ids.ContractId, "Hợp đồng có sai sót, sẽ lập hợp đồng mới.");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.Contracts.Where(item => item.Id == ids.ContractId).Select(item => item.Status).SingleAsync()))
            .Should().Be(ContractStatus.Signed);
    }

    [Fact]
    public async Task CancelSigned_ShortReason_IsRejectedWithCode()
    {
        var ids = await SeedSignedWonContractAsync();
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var response = await PostCancelSignedAsync(ids.ContractId, "Sai sót");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("CONTRACT_CANCEL_REASON_INVALID");
        (await WithDbAsync(db => db.Opportunities.Where(item => item.Id == ids.OpportunityId).Select(item => item.Stage).SingleAsync()))
            .Should().Be(OpportunityStage.Won);
    }

    [Fact]
    public async Task CancelSigned_WhenNoteWouldOverflow_IsRejectedAndChangesNothing()
    {
        var ids = await SeedSignedWonContractAsync();
        await WithDbAsync(async db =>
        {
            var contract = await db.Contracts.SingleAsync(item => item.Id == ids.ContractId);
            contract.Note = new string('x', 3995);
            await db.SaveChangesAsync();
        });
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var response = await PostCancelSignedAsync(ids.ContractId, "Hợp đồng có sai sót, sẽ lập hợp đồng mới.");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("CONTRACT_NOTE_TOO_LONG");
        (await WithDbAsync(db => db.Contracts.Where(item => item.Id == ids.ContractId).Select(item => item.Status).SingleAsync()))
            .Should().Be(ContractStatus.Signed);
        (await WithDbAsync(db => db.Opportunities.Where(item => item.Id == ids.OpportunityId).Select(item => item.Stage).SingleAsync()))
            .Should().Be(OpportunityStage.Won);
    }

    [Fact]
    public async Task CancelSigned_WhenAnotherSignedContractRemains_KeepsOpportunityWon()
    {
        var ids = await SeedSignedWonContractAsync();
        await WithDbAsync(async db =>
        {
            var first = await db.Contracts.AsNoTracking().SingleAsync(item => item.Id == ids.ContractId);
            db.Contracts.Add(new Contract
            {
                ContractNumber = "HD-CXL2-" + Guid.NewGuid().ToString("N")[..8],
                CustomerId = first.CustomerId,
                OpportunityId = ids.OpportunityId,
                Status = ContractStatus.Signed,
                SignedDate = DateTime.UtcNow,
                Value = 500_000m,
            });
            await db.SaveChangesAsync();
        });
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var response = await PostCancelSignedAsync(ids.ContractId, "Hợp đồng có sai sót, sẽ lập hợp đồng mới.");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await WithDbAsync(db => db.Opportunities.Where(item => item.Id == ids.OpportunityId).Select(item => item.Stage).SingleAsync()))
            .Should().Be(OpportunityStage.Won);
    }

    [Fact]
    public async Task CancelSigned_OnDraftContract_IsRejectedWithCode()
    {
        var ids = await SeedSignedWonContractAsync();
        await WithDbAsync(async db =>
        {
            var contract = await db.Contracts.SingleAsync(item => item.Id == ids.ContractId);
            contract.Status = ContractStatus.Draft;
            contract.SignedDate = null;
            await db.SaveChangesAsync();
        });
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var response = await PostCancelSignedAsync(ids.ContractId, "Hợp đồng có sai sót, sẽ lập hợp đồng mới.");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("CONTRACT_NOT_SIGNED");
    }

    private Task<(int ContractId, int OpportunityId)> SeedSignedWonContractAsync() => WithDbAsync(async db =>
    {
        var customer = new Customer { Name = "Won customer", Type = CustomerType.Company, SourceCode = "marketing" };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        var opportunity = new Opportunity
        {
            Name = "Won deal",
            CustomerId = customer.Id,
            Stage = OpportunityStage.Won,
            ClosedAt = DateTime.UtcNow,
        };
        db.Opportunities.Add(opportunity);
        await db.SaveChangesAsync();
        var contract = new Contract
        {
            ContractNumber = "HD-CXL-" + Guid.NewGuid().ToString("N")[..8],
            CustomerId = customer.Id,
            OpportunityId = opportunity.Id,
            Status = ContractStatus.Signed,
            SignedDate = DateTime.UtcNow,
            Value = 1_000_000m,
        };
        db.Contracts.Add(contract);
        await db.SaveChangesAsync();
        return (contract.Id, opportunity.Id);
    });

    private async Task<HttpResponseMessage> PostCancelSignedAsync(int contractId, string reason)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/contracts/{contractId}/cancel-signed")
        {
            Content = JsonContent.Create(new { reason, rowVersion = await GetRowVersionAsync(contractId) }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private async Task<JsonElement> GetDeletionImpactAsync(int contractId)
    {
        var response = await Client.GetAsync($"/api/contracts/{contractId}/deletion-impact");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await ReadJsonAsync(response);
    }

    private async Task<HttpResponseMessage> ConfirmDeleteAsync(int contractId, JsonElement impact) =>
        await DeleteContractAsync(
            contractId,
            impact.GetProperty("planToken").GetString(),
            impact.GetProperty("requiredConfirmation").GetString(),
            await GetRowVersionAsync(contractId));

    private async Task<string> GetRowVersionAsync(int contractId) =>
        (await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}")))
            .GetProperty("rowVersion").GetString()!;

    private async Task<HttpResponseMessage> DeleteContractAsync(
        int contractId,
        string? planToken,
        string? confirmation,
        string? rowVersion = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/contracts/{contractId}")
        {
            Content = JsonContent.Create(new { planToken, confirmation, rowVersion }),
        };
        return await Client.SendAsync(request);
    }
}
