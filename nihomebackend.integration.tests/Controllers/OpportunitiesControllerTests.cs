using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// End-to-end coverage for <c>OpportunitiesController</c> (NIH-83): RBAC
/// scoping, stage transition rules (Won requires a signed contract, Lost
/// requires reason + note, terminal stages cannot revert), and Kanban
/// pipeline aggregation.
/// </summary>
public class OpportunitiesControllerTests : IntegrationTestBase
{
    public OpportunitiesControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task List_WithoutAuth_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/opportunities")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsRoleWithoutPerm_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.GetAsync("/api/opportunities")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Create_AsSale_PersistsAndAssignsCallerAsOwner()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();

        var res = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "Test opportunity " + Guid.NewGuid().ToString("N")[..6],
            customerId,
            estimatedValue = 1_500_000_000m,
            winProbability = 30,
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await ReadJsonAsync(res);
        body.GetProperty("stage").GetString().Should().Be("Prospecting");
        body.GetProperty("ownerUserId").GetInt32().Should().NotBe(0);
    }

    [Fact]
    public async Task StartDesign_AsSale_CreatesConceptWithoutContract_AndIsIdempotent()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var (opportunityId, projectId) = await CreateOpportunityWithProjectAsync();

        var preview = await ReadJsonAsync(await Client.GetAsync($"/api/opportunities/{opportunityId}/design-project"));
        preview.GetProperty("state").GetString().Should().Be("create");
        preview.GetProperty("suggestedContract").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        var callerId = UserIdOf(Client);
        var contractId = await WithDbAsync(async db =>
        {
            var item = await db.Opportunities.FindAsync(opportunityId);
            var contract = new Contract
            {
                ContractNumber = UniqueSlug("HD"),
                CustomerId = item!.CustomerId,
                OpportunityId = opportunityId,
                OperationalProjectId = projectId,
                OwnerUserId = callerId,
                Direction = ContractDirection.Upstream,
                Status = ContractStatus.Signed,
                SignedDate = DateTime.UtcNow.AddDays(-1),
                Value = 1000,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            return contract.Id;
        });
        var suggested = await ReadJsonAsync(await Client.GetAsync($"/api/opportunities/{opportunityId}/design-project"));
        suggested.GetProperty("suggestedContract").GetProperty("id").GetInt32().Should().Be(contractId);
        (await Client.PostAsJsonAsync($"/api/opportunities/{opportunityId}/design-project", new
        {
            name = "Thiết kế hợp lệ",
            note = new string('n', 4001),
        })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.DesignProjects.AnyAsync(item => item.OperationalProjectId == projectId)))
            .Should().BeFalse();

        var first = await Client.PostAsJsonAsync($"/api/opportunities/{opportunityId}/design-project", new
        {
            name = "Thiết kế Nhà máy Minh Phúc",
            note = "Khởi động Concept để lập báo giá.",
        });
        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        var firstBody = await ReadJsonAsync(first);
        firstBody.GetProperty("created").GetBoolean().Should().BeTrue();
        var designProject = firstBody.GetProperty("designProject");
        designProject.GetProperty("operationalProjectId").GetInt32().Should().Be(projectId);
        designProject.GetProperty("contractId").ValueKind.Should().Be(JsonValueKind.Null);
        designProject.GetProperty("currentStage").GetString().Should().Be("Concept");
        var projectName = await WithDbAsync(db => db.OperationalProjects
            .Where(item => item.Id == projectId).Select(item => item.Name).SingleAsync());
        designProject.GetProperty("name").GetString().Should().Be(projectName);
        var designProjectId = designProject.GetProperty("id").GetInt32();
        var existing = await ReadJsonAsync(await Client.GetAsync($"/api/opportunities/{opportunityId}/design-project"));
        existing.GetProperty("state").GetString().Should().Be("existing");
        existing.GetProperty("designProject").GetProperty("id").GetInt32().Should().Be(designProjectId);

        var second = await Client.PostAsJsonAsync($"/api/opportunities/{opportunityId}/design-project", new
        {
            name = "Thiết kế Nhà máy Minh Phúc",
        });
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        var secondBody = await ReadJsonAsync(second);
        secondBody.GetProperty("created").GetBoolean().Should().BeFalse();
        secondBody.GetProperty("designProject").GetProperty("id").GetInt32()
            .Should().Be(designProjectId);

        (await WithDbAsync(db => db.DesignProjects.CountAsync(item =>
            item.OperationalProjectId == projectId))).Should().Be(1);

        // The head of Design holds design.projects.receive-new, so the new dossier reaches them once.
        var designHeadId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DEPT_HEAD:DESIGN"])
            .Select(user => user.Id).SingleAsync());
        (await WithDbAsync(db => db.Notifications.CountAsync(item => item.UserId == designHeadId &&
            item.TemplateCode == "design-project.created" && item.RefEntityId == designProjectId))).Should().Be(1);

        var detail = await ReadJsonAsync(await Client.GetAsync($"/api/opportunities/{opportunityId}"));
        detail.GetProperty("designProjectId").GetInt32().Should().Be(designProjectId);
    }

    [Fact]
    public async Task DesignPreview_HidesTheDossierAfterItsViewGrantIsRevoked()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var (opportunityId, projectId) = await CreateOpportunityWithProjectAsync();
        var userId = UserIdOf(Client);
        var route = $"/api/opportunities/{opportunityId}/design-project";
        var created = await ReadJsonAsync(await Client.PostAsJsonAsync(route, new { operationalProjectId = projectId }));
        var id = created.GetProperty("designProject").GetProperty("id").GetInt32();
        await WithDbAsync(async db =>
        {
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = projectId,
                DesignProjectId = id,
                UserId = userId,
                Position = "Sales",
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = userId,
                UpdatedByUserId = userId,
                DesignPermission = new DesignProjectMemberPermission
                {
                    CanView = false,
                    CreatedByUserId = userId,
                    UpdatedByUserId = userId,
                },
            });
            await db.SaveChangesAsync();
        });
        var hidden = await ReadJsonAsync(await Client.GetAsync(route));
        hidden.GetProperty("state").GetString().Should().Be("hidden");
        hidden.GetProperty("designProject").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        hidden.GetProperty("suggestedContract").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        var detail = await ReadJsonAsync(await Client.GetAsync($"/api/opportunities/{opportunityId}"));
        detail.GetProperty("designProjectId").ValueKind.Should().Be(JsonValueKind.Null);
        detail.GetProperty("designProjectCode").ValueKind.Should().Be(JsonValueKind.Null);
        (await Client.PostAsJsonAsync(route, new { operationalProjectId = projectId })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task OpportunityDesignLink_RequiresTheSamePermissionAsOpeningTheDossier()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var (opportunityId, projectId) = await CreateOpportunityWithProjectAsync();
        var route = $"/api/opportunities/{opportunityId}/design-project";
        var created = await ReadJsonAsync(await Client.PostAsJsonAsync(route, new { operationalProjectId = projectId }));
        var dossierId = created.GetProperty("designProject").GetProperty("id").GetInt32();
        var phone = await WithDbAsync(async db =>
        {
            var source = await db.Users.FindAsync(UserIdOf(Client));
            var role = new NihomeBackend.Models.Rbac.Role
            {
                Code = UniqueSlug("OPS-PORTFOLIO"),
                Name = "Operational portfolio viewer",
                IsActive = true,
            };
            var codes = new[]
            {
                "operations.projects.view.all", "operations.projects.manage",
                "crm.opportunities.view", "crm.opportunities.view.all", "crm.opportunities.manage",
            };
            var grants = await db.Permissions.Where(item => codes.Contains(item.Module + "." + item.Action))
                .Select(item => item.Id).ToListAsync();
            foreach (var grant in grants)
                role.RolePermissions.Add(new NihomeBackend.Models.Rbac.RolePermission { PermissionId = grant });
            var actor = new ApplicationUser
            {
                PhoneNumber = $"098{Random.Shared.Next(1000000, 9999999)}",
                FullName = "Operational portfolio viewer",
                Email = $"portfolio-{Guid.NewGuid():N}@example.test",
                PasswordHash = source!.PasswordHash,
                RoleEntity = role,
                Role = UserRole.USER,
                IsActive = true,
            };
            db.Add(actor);
            await db.SaveChangesAsync();
            return actor.PhoneNumber;
        });
        await AuthTestHelper.AuthenticateAsync(Client,
            c => AuthTestHelper.LoginAsync(c, phone, TestDataSeeder.DefaultPassword));

        (await Client.GetAsync($"/api/design-projects/{dossierId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var detail = await ReadJsonAsync(await Client.GetAsync($"/api/opportunities/{opportunityId}"));
        detail.GetProperty("designProjectId").ValueKind.Should().Be(JsonValueKind.Null);
        detail.GetProperty("designProjectCode").ValueKind.Should().Be(JsonValueKind.Null);
        var preview = await ReadJsonAsync(await Client.GetAsync(route));
        preview.GetProperty("state").GetString().Should().Be("hidden");
        preview.GetProperty("designProject").ValueKind.Should().Be(JsonValueKind.Null);
        (await Client.PostAsJsonAsync(route, new { operationalProjectId = projectId })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task StartDesign_CanReplaceAClosedDossier_AndDetailOpensTheReplacement()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var (opportunityId, projectId) = await CreateOpportunityWithProjectAsync();
        var route = $"/api/opportunities/{opportunityId}/design-project";
        var created = await ReadJsonAsync(await Client.PostAsJsonAsync(route, new { operationalProjectId = projectId }));
        var closedId = created.GetProperty("designProject").GetProperty("id").GetInt32();
        await WithDbAsync(async db =>
        {
            var closed = await db.DesignProjects.SingleAsync(item => item.Id == closedId);
            closed.Status = DesignProjectStatus.Cancelled;
            await db.SaveChangesAsync();
        });

        var detailRoute = $"/api/opportunities/{opportunityId}";
        var detail = await ReadJsonAsync(await Client.GetAsync(detailRoute));
        detail.GetProperty("designProjectId").ValueKind.Should().Be(JsonValueKind.Null);
        var preview = await ReadJsonAsync(await Client.GetAsync(route));
        preview.GetProperty("state").GetString().Should().Be("create");

        using var response = await Client.PostAsJsonAsync(route, new { operationalProjectId = projectId });
        response.EnsureSuccessStatusCode();
        var replacement = await ReadJsonAsync(response);
        var replacementId = replacement.GetProperty("designProject").GetProperty("id").GetInt32();
        replacementId.Should().NotBe(closedId);
        (await ReadJsonAsync(await Client.GetAsync(detailRoute))).GetProperty("designProjectId").GetInt32()
            .Should().Be(replacementId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartDesign_ArchivedCustomer_RejectsNewDossierOrProjectLink(bool hasDossier)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var (opportunityId, projectId) = await CreateOpportunityWithProjectAsync();
        var route = $"/api/opportunities/{opportunityId}/design-project";
        if (hasDossier)
            (await Client.PostAsJsonAsync(route, new { operationalProjectId = projectId })).EnsureSuccessStatusCode();

        var customerId = await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == opportunityId);
            var project = await db.OperationalProjects.SingleAsync(item => item.Id == projectId);
            var customer = await db.Customers.SingleAsync(item => item.Id == opportunity.CustomerId);
            var dossier = await db.DesignProjects.SingleOrDefaultAsync(item => item.OperationalProjectId == projectId);
            opportunity.Stage = OpportunityStage.Won;
            opportunity.OperationalProjectId = null;
            project.Status = OperationalProjectStatus.Completed;
            customer.ArchivedAt = DateTime.UtcNow;
            if (dossier is not null) dossier.Status = DesignProjectStatus.Completed;
            await db.SaveChangesAsync();
            return customer.Id;
        });

        var response = await Client.PostAsJsonAsync(route, new { operationalProjectId = projectId });
        response.StatusCode.Should().Be(HttpStatusCode.Conflict, await response.Content.ReadAsStringAsync());
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("CUSTOMER_ARCHIVE_PARENT");

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ADMIN"));
        var direct = await DesignProjectCreateFixture.PostAsync(Client, new { operationalProjectId = projectId, customerId });
        direct.StatusCode.Should().Be(HttpStatusCode.Conflict, await direct.Content.ReadAsStringAsync());
        (await ReadJsonAsync(direct)).GetProperty("code").GetString().Should().Be("CUSTOMER_ARCHIVE_PARENT");

        (await WithDbAsync(db => db.Opportunities.Where(item => item.Id == opportunityId)
            .Select(item => item.OperationalProjectId).SingleAsync())).Should().BeNull();
        (await WithDbAsync(db => db.DesignProjects.CountAsync(item => item.OperationalProjectId == projectId)))
            .Should().Be(hasDossier ? 1 : 0);
    }

    [Fact]
    public async Task StartDesign_BlocksAnUnlinkedContractOutsideTheSalesUsersScope()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var (opportunityId, projectId) = await CreateOpportunityWithProjectAsync();
        var actorId = UserIdOf(Client);
        var contractId = await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == opportunityId);
            var otherOwner = await db.Users.Where(item => item.Id != actorId && item.IsActive)
                .Select(item => item.Id).FirstAsync();
            var contract = new Contract
            {
                CustomerId = opportunity.CustomerId,
                OwnerUserId = otherOwner,
                ContractNumber = UniqueSlug("HD"),
                Direction = ContractDirection.Upstream,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            return contract.Id;
        });
        (await Client.GetAsync($"/api/contracts/{contractId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var route = $"/api/opportunities/{opportunityId}/design-project";
        using var blocked = await Client.PostAsJsonAsync(route, new { operationalProjectId = projectId, contractId });
        blocked.StatusCode.Should().Be(HttpStatusCode.NotFound, await blocked.Content.ReadAsStringAsync());
        (await WithDbAsync(db => db.DesignProjects.AnyAsync(item => item.OperationalProjectId == projectId)))
            .Should().BeFalse();

        using var created = await Client.PostAsJsonAsync(route, new { operationalProjectId = projectId });
        created.EnsureSuccessStatusCode();
        (await ReadJsonAsync(created)).GetProperty("designProject").GetProperty("contractId").ValueKind
            .Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task StartDesign_RejectsMissingProject_LostAndForeignOpportunity()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var missingProjectId = await CreateOpportunityAsync();
        (await Client.PostAsJsonAsync($"/api/opportunities/{missingProjectId}/design-project", new { name = "Thiết kế" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var (lostId, _) = await CreateOpportunityWithProjectAsync();
        await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == lostId);
            opportunity.Stage = OpportunityStage.Lost;
            opportunity.LostReasonCode = "price";
            opportunity.LostNote = "Không tiếp tục.";
            opportunity.ClosedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });
        (await Client.PostAsJsonAsync($"/api/opportunities/{lostId}/design-project", new { name = "Thiết kế" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var foreignId = await CreateOpportunityAsync();
        var (reassignedId, foreignProjectId) = await CreateOpportunityWithProjectAsync();
        var saleId = await UserIdAsync("SALE");
        await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == reassignedId);
            opportunity.OwnerUserId = saleId;
            await db.SaveChangesAsync();
        });
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.PostAsJsonAsync($"/api/opportunities/{foreignId}/design-project", new { name = "Thiết kế" }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.PostAsJsonAsync($"/api/opportunities/{reassignedId}/design-project", new { name = "Thiết kế" }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await WithDbAsync(db => db.DesignProjects.AnyAsync(item =>
            item.OperationalProjectId == foreignProjectId))).Should().BeFalse();
    }

    [Fact]
    public async Task StartDesign_WithoutOpportunityPermission_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:DESIGN"));
        (await Client.PostAsJsonAsync("/api/opportunities/1/design-project", new { name = "Thiết kế" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Update_CannotLinkProjectOutsideSalesScope_ButCanLinkOwnProject()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();
        var opportunityResponse = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "Design-first opportunity",
            customerId,
            estimatedValue = 1_000_000m,
            winProbability = 40,
        });
        opportunityResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var opportunityId = (await ReadJsonAsync(opportunityResponse)).GetProperty("id").GetInt32();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var foreignResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = "Other team's project",
            customerId,
        });
        foreignResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var foreignProjectId = (await ReadJsonAsync(foreignResponse)).GetProperty("id").GetInt32();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var opportunityCount = await WithDbAsync(db => db.Opportunities.CountAsync());
        (await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "Must not link another team's project",
            customerId,
            estimatedValue = 1_000_000m,
            winProbability = 40,
            operationalProjectId = foreignProjectId,
        })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Opportunities.CountAsync())).Should().Be(opportunityCount);

        var ownResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = "Own design-first project",
            customerId,
        });
        ownResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var ownProjectId = (await ReadJsonAsync(ownResponse)).GetProperty("id").GetInt32();
        var otherCustomerId = await CreateCustomerAsync();
        var otherCustomerProjectResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = "Different customer's project",
            customerId = otherCustomerId,
        });
        otherCustomerProjectResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var otherCustomerProjectId = (await ReadJsonAsync(otherCustomerProjectResponse)).GetProperty("id").GetInt32();

        var update = new
        {
            rowVersion = await GetRowVersionAsync(opportunityId),
            name = "Design-first opportunity",
            customerId,
            estimatedValue = 1_000_000m,
            winProbability = 40,
            operationalProjectId = foreignProjectId,
        };
        (await Client.PutAsJsonAsync($"/api/opportunities/{opportunityId}", update))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Opportunities.Where(item => item.Id == opportunityId)
            .Select(item => item.OperationalProjectId).SingleAsync())).Should().BeNull();

        (await Client.PutAsJsonAsync($"/api/opportunities/{opportunityId}", new
        {
            update.rowVersion,
            update.name,
            update.customerId,
            update.estimatedValue,
            update.winProbability,
            operationalProjectId = otherCustomerProjectId,
        })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Opportunities.Where(item => item.Id == opportunityId)
            .Select(item => item.OperationalProjectId).SingleAsync())).Should().BeNull();

        var ownUpdate = new
        {
            update.rowVersion,
            update.name,
            update.customerId,
            update.estimatedValue,
            update.winProbability,
            operationalProjectId = ownProjectId,
        };
        (await Client.PutAsJsonAsync($"/api/opportunities/{opportunityId}", ownUpdate))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await WithDbAsync(db => db.Opportunities.Where(item => item.Id == opportunityId)
            .Select(item => item.OperationalProjectId).SingleAsync())).Should().Be(ownProjectId);
    }

    [Fact]
    public async Task Create_AsSale_CannotAssignAnotherOwner()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var customerId = await CreateCustomerAsync();
        var foreignOwnerId = await WithDbAsync(db => db.Users.AsNoTracking()
            .Where(user => user.IsActive && user.PhoneNumber != TestDataSeeder.BusinessRolePhonesByCode["SALE"])
            .Select(user => user.Id)
            .FirstAsync());

        var response = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            name = "Foreign owner opportunity",
            customerId,
            ownerUserId = foreignOwnerId,
            estimatedValue = 100m,
            winProbability = 10,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Opportunities.AnyAsync(item => item.Name == "Foreign owner opportunity")))
            .Should().BeFalse();
    }

    [Fact]
    public async Task Create_AsSale_CannotUseAnotherOwnersCustomer()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var foreignCustomerId = await CreateCustomerAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        var response = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "Foreign customer opportunity",
            customerId = foreignCustomerId,
            estimatedValue = 100m,
            winProbability = 10,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Opportunities.AnyAsync(item => item.Name == "Foreign customer opportunity")))
            .Should().BeFalse();
    }

    [Fact]
    public async Task Create_WithUnknownCustomer_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));

        var res = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "Ghost deal",
            customerId = 999_999,
            estimatedValue = 100m,
            winProbability = 10,
        });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_StageAfterProspecting_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();

        var res = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "Skip-to-Won",
            customerId,
            estimatedValue = 100m,
            winProbability = 100,
            stage = "Won",
        });

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangeStage_ToLost_RequiresReasonAndNote()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opId = await CreateOpportunityAsync();

        var res = await Client.PatchAsJsonAsync($"/api/opportunities/{opId}/stage", new
        {
            targetStage = "Lost",
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangeStage_ToLost_WithReasonAndNote_Succeeds()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opId = await CreateOpportunityAsync();

        var res = await Client.PatchAsJsonAsync($"/api/opportunities/{opId}/stage", new
        {
            targetStage = "Lost",
            lostReasonCode = "price",
            lostNote = "Khách bảo giá cao",
        });
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await ReadJsonAsync(res);
        body.GetProperty("stage").GetString().Should().Be("Lost");
        body.GetProperty("lostReasonCode").GetString().Should().Be("price");
        body.GetProperty("winProbability").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task ChangeStage_ToWon_RequiresSignedContractAndSetsProbability100()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opId = await CreateOpportunityAsync();

        await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == opId);
            opportunity.Stage = OpportunityStage.Negotiation;
            db.Contracts.Add(new Contract
            {
                ContractNumber = UniqueSlug("HD-OP-UNLINKED"),
                CustomerId = opportunity.CustomerId,
                Status = ContractStatus.Signed,
                SignedDate = DateTime.UtcNow,
                Value = 1_000_000m,
            });
            await db.SaveChangesAsync();
        });

        var missingContract = await Client.PatchAsJsonAsync($"/api/opportunities/{opId}/stage", new
        {
            targetStage = "Won",
        });
        missingContract.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var missingBody = await ReadJsonAsync(missingContract);
        missingBody.GetProperty("code").GetString().Should().Be("OPPORTUNITY_SIGNED_CONTRACT_REQUIRED");

        await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == opId);
            db.Contracts.Add(new Contract
            {
                ContractNumber = UniqueSlug("HD-OP-SIGNED"),
                CustomerId = opportunity.CustomerId,
                OpportunityId = opportunity.Id,
                Status = ContractStatus.Signed,
                SignedDate = DateTime.UtcNow,
                Value = 1_000_000m,
            });
            await db.SaveChangesAsync();
        });

        var res = await Client.PatchAsJsonAsync($"/api/opportunities/{opId}/stage", new
        {
            targetStage = "Won",
        });
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await ReadJsonAsync(res);
        body.GetProperty("stage").GetString().Should().Be("Won");
        body.GetProperty("winProbability").GetInt32().Should().Be(100);
    }

    [Fact]
    public async Task ChangeStage_FromTerminal_IsRejected()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opId = await CreateOpportunityAsync();

        await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == opId);
            opportunity.Stage = OpportunityStage.Won;
            opportunity.ClosedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });

        // Try to move back
        var reject = await Client.PatchAsJsonAsync($"/api/opportunities/{opId}/stage",
            new { targetStage = "Negotiation" });
        reject.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangeStage_SkippingPipelineStage_IsBadRequestAndPreservesState()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opId = await CreateOpportunityAsync();

        var response = await Client.PatchAsJsonAsync($"/api/opportunities/{opId}/stage",
            new { targetStage = "Proposal" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await WithDbAsync(async db =>
            (await db.Opportunities.SingleAsync(item => item.Id == opId)).Stage
                .Should().Be(OpportunityStage.Prospecting));
    }

    [Fact]
    public async Task Gate1_BlocksQuoteProposalAndContract_UntilTheAssessmentIsApproved()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opId = await CreateOpportunityAsync();
        var customerId = await WithDbAsync(db => db.Opportunities.Where(item => item.Id == opId)
            .Select(item => item.CustomerId).SingleAsync());
        var qualified = await Client.PatchAsJsonAsync($"/api/opportunities/{opId}/stage", new { targetStage = "Qualification" });
        qualified.StatusCode.Should().Be(HttpStatusCode.OK, await qualified.Content.ReadAsStringAsync());

        async Task ShouldBeBlockedAsync(HttpResponseMessage response)
        {
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("OPPORTUNITY_GATE1_REQUIRED");
        }

        await ShouldBeBlockedAsync(await Client.PostAsJsonAsync("/api/quotes", new { opportunityId = opId, draftOnly = true }));
        await ShouldBeBlockedAsync(await Client.PostAsJsonAsync("/api/contracts", new
        {
            customerId,
            opportunityId = opId,
            direction = "Upstream",
            type = "DesignAndBuild",
            value = 1_000_000m,
        }));
        await ShouldBeBlockedAsync(await Client.PatchAsJsonAsync($"/api/opportunities/{opId}/stage", new { targetStage = "Proposal" }));
        (await ReadJsonAsync(await Client.GetAsync($"/api/opportunities/{opId}")))
            .GetProperty("gate1Passed").GetBoolean().Should().BeFalse();

        await PassGate1Async(opId);

        (await ReadJsonAsync(await Client.GetAsync($"/api/opportunities/{opId}")))
            .GetProperty("gate1Passed").GetBoolean().Should().BeTrue();
        var proposal = await Client.PatchAsJsonAsync($"/api/opportunities/{opId}/stage", new { targetStage = "Proposal" });
        proposal.StatusCode.Should().Be(HttpStatusCode.OK, await proposal.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ChangeStage_WithoutPermission_IsForbiddenAndPreservesState()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opId = await CreateOpportunityAsync();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        var response = await Client.PatchAsJsonAsync($"/api/opportunities/{opId}/stage",
            new { targetStage = "Qualification" });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await WithDbAsync(async db =>
            (await db.Opportunities.SingleAsync(item => item.Id == opId)).Stage
                .Should().Be(OpportunityStage.Prospecting));
    }

    [Fact]
    public async Task Pipeline_ReturnsSixColumnsWithTotals()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        await CreateOpportunityAsync(value: 100);
        await CreateOpportunityAsync(value: 200);

        var res = await Client.GetAsync("/api/opportunities/pipeline");
        res.EnsureSuccessStatusCode();

        var body = await ReadJsonAsync(res);
        var columns = body.GetProperty("columns");
        columns.GetArrayLength().Should().Be(6);
    }

    [Fact]
    public async Task DeletionImpact_EnforcesAuthorizationPermissionAndOwnerScope()
    {
        (await Client.GetAsync("/api/opportunities/1/deletion-impact"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.GetAsync("/api/opportunities/1/deletion-impact"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opId = await CreateOpportunityAsync();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync($"/api/opportunities/{opId}/deletion-impact"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await DeleteOpportunityAsync(opId, new string('a', 64), $"OPPORTUNITY-{opId}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        (await Client.GetAsync($"/api/opportunities/{opId}/deletion-impact"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var impact = await GetDeletionImpactAsync(opId);
        impact.GetProperty("resourceType").GetString().Should().Be("Opportunity");
        impact.GetProperty("requiredConfirmation").GetString().Should().Be($"OPPORTUNITY-{opId}");
        (await WithDbAsync(db => db.Opportunities.AnyAsync(item => item.Id == opId))).Should().BeTrue();
    }

    [Fact]
    public async Task Delete_WithIndependentLinks_ReturnsNoContentAndUnlinksRelatedRoots()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opportunityId = await CreateOpportunityAsync();
        var ids = await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(row => row.Id == opportunityId);
            var contract = new Contract
            {
                ContractNumber = UniqueSlug("HD-OP-DELETE"),
                CustomerId = opportunity.CustomerId,
                OpportunityId = opportunityId,
            };
            var survey = new Survey
            {
                Code = UniqueSlug("SV-OP-DELETE"),
                Location = "Preserved integration survey",
                SurveyDate = DateTime.UtcNow,
                LinkedOpportunityId = opportunityId,
            };
            var groupId = await db.RoleGroups.Where(item => item.Code == "DESIGN").Select(item => item.Id).SingleAsync();
            var leadId = await db.Users.Where(item => item.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DEPT_HEAD:DESIGN"])
                .Select(item => item.Id).SingleAsync();
            var project = new OperationalProject
            {
                Code = UniqueSlug("PJ-OP-DELETE"),
                Name = "Dự án giữ lại khi xóa cơ hội",
                CustomerId = opportunity.CustomerId,
                ProjectManagerUserId = leadId,
            };
            var workPackage = new DepartmentWorkPackage
            {
                Code = UniqueSlug("WP-OP-DELETE"),
                Kind = WorkPackageKind.Project,
                Name = "Nhóm công việc giữ lại",
                OperationalProject = project,
                SourceOpportunityId = opportunityId,
                DepartmentRoleGroupId = groupId,
                LeadUserId = leadId,
                CreatedByUserId = leadId,
                UpdatedByUserId = leadId,
            };
            db.AddRange(contract, survey, project, workPackage);
            await db.SaveChangesAsync();
            return (
                ContractId: contract.Id,
                SurveyId: survey.Id,
                CustomerId: opportunity.CustomerId,
                WorkPackageId: workPackage.Id);
        });
        var impact = await GetDeletionImpactAsync(opportunityId);
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "opportunity.workPackages" &&
            item.GetProperty("action").GetString() == "Unlink");

        (await ConfirmDeleteAsync(opportunityId, impact))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        await WithDbAsync(async db =>
        {
            (await db.Opportunities.AnyAsync(row => row.Id == opportunityId)).Should().BeFalse();
            (await db.Contracts.FindAsync(ids.ContractId))!.OpportunityId.Should().BeNull();
            (await db.Surveys.FindAsync(ids.SurveyId))!.LinkedOpportunityId.Should().BeNull();
            (await db.DepartmentWorkPackages.FindAsync(ids.WorkPackageId))!.SourceOpportunityId.Should().BeNull();
            (await db.Customers.AnyAsync(row => row.Id == ids.CustomerId)).Should().BeTrue();
        });
    }

    [Fact]
    public async Task DeletionImpact_WithQuoteReportsBlockerAndDeletePreservesState()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opportunityId = await CreateOpportunityAsync();
        var quoteId = await WithDbAsync(async db =>
        {
            var quote = new Quote
            {
                Code = UniqueSlug("QT-OP-BLOCK"),
                OpportunityId = opportunityId,
                CustomerId = await db.Opportunities.Where(item => item.Id == opportunityId).Select(item => item.CustomerId).SingleAsync(),
                AreaSqm = 1,
                UnitPricePerSqm = 1,
                Subtotal = 1,
                GrandTotal = 1,
            };
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
            return quote.Id;
        });

        var impact = await GetDeletionImpactAsync(opportunityId);
        impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "opportunity.quotes" &&
            item.GetProperty("action").GetString() == "Block");

        (await ConfirmDeleteAsync(opportunityId, impact)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Opportunities.AnyAsync(item => item.Id == opportunityId))).Should().BeTrue();
        (await WithDbAsync(db => db.Quotes.AnyAsync(item => item.Id == quoteId))).Should().BeTrue();
    }

    [Fact]
    public async Task Delete_RejectsMissingOrInvalidConfirmationAndStalePlanWithoutMutation()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opportunityId = await CreateOpportunityAsync();
        var impact = await GetDeletionImpactAsync(opportunityId);
        var token = impact.GetProperty("planToken").GetString()!;
        var confirmation = impact.GetProperty("requiredConfirmation").GetString()!;
        var rowVersion = await GetRowVersionAsync(opportunityId);

        (await DeleteOpportunityAsync(opportunityId, token, null, rowVersion)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DeleteOpportunityAsync(opportunityId, token, $"{confirmation} ", rowVersion)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DeleteOpportunityAsync(opportunityId, new string('a', 64), confirmation, rowVersion)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await WithDbAsync(db => db.Opportunities.AnyAsync(item => item.Id == opportunityId))).Should().BeTrue();
        (await WithDbAsync(db => db.HardDeleteOperations.AnyAsync(item =>
            item.ResourceType == "Opportunity" && item.ResourceId == opportunityId.ToString()))).Should().BeFalse();
    }

    [Fact]
    public async Task Delete_RequiresWellFormedCurrentRowVersionAndEmitsOneCompletionAudit()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opportunityId = await CreateOpportunityAsync();
        var impact = await GetDeletionImpactAsync(opportunityId);
        var planToken = impact.GetProperty("planToken").GetString();
        var confirmation = impact.GetProperty("requiredConfirmation").GetString();
        var staleBytes = Convert.FromBase64String(await GetRowVersionAsync(opportunityId));
        staleBytes[0] ^= 0xff;

        (await DeleteOpportunityAsync(opportunityId, planToken, confirmation, null)).StatusCode
            .Should().Be(HttpStatusCode.BadRequest);
        (await DeleteOpportunityAsync(opportunityId, planToken, confirmation, "malformed")).StatusCode
            .Should().Be(HttpStatusCode.BadRequest);
        (await DeleteOpportunityAsync(opportunityId, planToken, confirmation, Convert.ToBase64String(staleBytes)))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await WithDbAsync(db => db.AuditLogs.CountAsync(item =>
            item.ResourceType == EntityTypes.Opportunity && item.ResourceId == opportunityId.ToString() &&
            item.Action == "opportunity.delete"))).Should().Be(0);

        (await ConfirmDeleteAsync(opportunityId, impact)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.AuditLogs.CountAsync(item =>
            item.ResourceType == EntityTypes.Opportunity && item.ResourceId == opportunityId.ToString() &&
            item.Action == "opportunity.delete"))).Should().Be(1);
    }

    // ---------- regression coverage ----------

    [Fact]
    public async Task Get_UnknownId_Returns404()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        (await Client.GetAsync("/api/opportunities/999999")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Update_UnknownId_Returns404()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();

        var res = await Client.PutAsJsonAsync("/api/opportunities/999999", new
        {
            name = "ghost",
            customerId,
            estimatedValue = 1,
            winProbability = 1,
        });
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Update_TerminalOpportunity_IsBadRequestAndPreservesState()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opportunityId = await CreateOpportunityAsync();
        string originalName = null!;
        int customerId = 0;
        await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == opportunityId);
            originalName = opportunity.Name;
            customerId = opportunity.CustomerId;
            opportunity.Stage = OpportunityStage.Lost;
            opportunity.ClosedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });

        var response = await Client.PutAsJsonAsync($"/api/opportunities/{opportunityId}", new
        {
            name = "Changed after close",
            customerId,
            estimatedValue = 1m,
            winProbability = 0,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == opportunityId);
            opportunity.Name.Should().Be(originalName);
            opportunity.Stage.Should().Be(OpportunityStage.Lost);
        });
    }

    [Fact]
    public async Task Update_AsSale_RejectsForeignCustomerAndOmittedOwnerPreservesOwnership()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var ownCustomerId = await CreateCustomerAsync();
        var createResponse = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "Scoped opportunity",
            customerId = ownCustomerId,
            estimatedValue = 100m,
            winProbability = 10,
        });
        createResponse.EnsureSuccessStatusCode();
        var created = await ReadJsonAsync(createResponse);
        var opportunityId = created.GetProperty("id").GetInt32();
        var ownerUserId = created.GetProperty("ownerUserId").GetInt32();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var foreignCustomerId = await CreateCustomerAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));

        var rejected = await Client.PutAsJsonAsync($"/api/opportunities/{opportunityId}", new
        {
            name = "Cross-customer update",
            customerId = foreignCustomerId,
            estimatedValue = 200m,
            winProbability = 20,
        });
        rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var accepted = await Client.PutAsJsonAsync($"/api/opportunities/{opportunityId}", new
        {
            name = "Owner-preserving update",
            customerId = ownCustomerId,
            estimatedValue = 200m,
            winProbability = 20,
        });
        accepted.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await ReadJsonAsync(accepted);
        updated.GetProperty("ownerUserId").GetInt32().Should().Be(ownerUserId);

        await WithDbAsync(async db =>
        {
            var persisted = await db.Opportunities.AsNoTracking().SingleAsync(item => item.Id == opportunityId);
            persisted.CustomerId.Should().Be(ownCustomerId);
            persisted.OwnerUserId.Should().Be(ownerUserId);
            persisted.Name.Should().Be("Owner-preserving update");
        });
    }

    [Fact]
    public async Task Delete_UnknownId_Returns404()
    {
        await SignInAsAdminAsync();
        (await DeleteOpportunityAsync(999999, new string('a', 64), "OPPORTUNITY-999999"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task List_FiltersByStageAndMinValue()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();

        // Create three opportunities: one low-value Prospecting, one high-value Prospecting, one Qualification
        await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "low-value",
            customerId,
            estimatedValue = 100m,
            winProbability = 10,
            stage = "Prospecting",
        });
        var highId = await CreateOpportunityAsync(value: 10_000_000m);
        var qualifiedId = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "qualified",
            customerId,
            estimatedValue = 10_000_000m,
            winProbability = 25,
            stage = "Prospecting",
        }).ContinueWith(t =>
        {
            t.Result.EnsureSuccessStatusCode();
            var body = t.Result.Content.ReadFromJsonAsync<JsonElement>().Result;
            return body.GetProperty("id").GetInt32();
        });

        await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == qualifiedId);
            opportunity.Stage = OpportunityStage.Qualification;
            await db.SaveChangesAsync();
        });

        var filtered = await Client.GetAsync("/api/opportunities?stage=Prospecting&minValue=1000000");
        filtered.EnsureSuccessStatusCode();
        var body = await ReadJsonAsync(filtered);
        var items = body.GetProperty("items");
        items.EnumerateArray().Any(i => i.GetProperty("id").GetInt32() == highId).Should().BeTrue();
        items.EnumerateArray().Any(i => i.GetProperty("id").GetInt32() == qualifiedId).Should().BeFalse();
        items.EnumerateArray().All(i => i.GetProperty("stage").GetString() == "Prospecting").Should().BeTrue();
    }

    [Fact]
    public async Task List_QuoteEligibleOnly_ExcludesClosedOpportunities()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var eligibleId = await CreateOpportunityAsync();
        await PassGate1Async(eligibleId);
        var ungatedId = await CreateOpportunityAsync();
        var lostId = await CreateOpportunityAsync();
        var wonId = await CreateOpportunityAsync();

        await WithDbAsync(async db =>
        {
            int[] ids = [eligibleId, ungatedId, lostId, wonId];
            var opportunities = await db.Opportunities.Where(item => ids.Contains(item.Id)).ToListAsync();
            foreach (var item in opportunities)
                item.OperationalProject = new OperationalProject
                {
                    Code = UniqueSlug("PJ-ELIGIBLE").ToUpperInvariant(),
                    Name = "Quote project",
                    CustomerId = item.CustomerId,
                };
            opportunities.Single(item => item.Id == lostId).Stage = OpportunityStage.Lost;
            var won = opportunities.Single(item => item.Id == wonId);
            won.Stage = OpportunityStage.Won;
            var quote = new Quote
            {
                Code = "QT-PICKER-" + Guid.NewGuid().ToString("N")[..12],
                OpportunityId = wonId,
                CustomerId = won.CustomerId,
                ValidUntil = DateTime.UtcNow.AddDays(30),
            };
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
            won.WonQuoteId = quote.Id;
            await db.SaveChangesAsync();
        });

        var response = await Client.GetAsync("/api/opportunities?quoteEligibleOnly=true&pageSize=100");
        response.EnsureSuccessStatusCode();
        var items = (await ReadJsonAsync(response)).GetProperty("items").EnumerateArray().ToList();

        items.Any(item => item.GetProperty("id").GetInt32() == eligibleId).Should().BeTrue();
        items.Any(item => item.GetProperty("id").GetInt32() == ungatedId).Should().BeFalse();
        items.Any(item => item.GetProperty("id").GetInt32() == lostId).Should().BeFalse();
        items.Any(item => item.GetProperty("id").GetInt32() == wonId).Should().BeFalse();
    }

    [Fact]
    public async Task AddActivity_PersistsAndAppearsOnDetail()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opId = await CreateOpportunityAsync();

        var res = await Client.PostAsJsonAsync($"/api/opportunities/{opId}/activities", new
        {
            type = "Note",
            content = "Called customer, they'll revert next week.",
        });
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var detail = await Client.GetAsync($"/api/opportunities/{opId}");
        var body = await ReadJsonAsync(detail);
        var activities = body.GetProperty("activities");
        activities.EnumerateArray().Any(a =>
            a.GetProperty("type").GetString() == "Note" &&
            a.GetProperty("content").GetString()!.StartsWith("Called")).Should().BeTrue();
    }

    [Fact]
    public async Task GetDetail_ReturnsLinkedContractsForContractManagers()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opId = await CreateOpportunityAsync();

        await WithDbAsync(async db =>
        {
            var opportunity = await db.Opportunities.SingleAsync(item => item.Id == opId);
            db.Contracts.Add(new Contract
            {
                ContractNumber = UniqueSlug("HD-OP-LINK"),
                CustomerId = opportunity.CustomerId,
                OpportunityId = opportunity.Id,
                Status = ContractStatus.Signed,
                SignedDate = DateTime.UtcNow,
                Value = 1_000_000m,
            });
            await db.SaveChangesAsync();
        });

        var detail = await Client.GetAsync($"/api/opportunities/{opId}");
        detail.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await ReadJsonAsync(detail);
        body.GetProperty("contracts").EnumerateArray().Should().ContainSingle();
        body.GetProperty("contracts").EnumerateArray().Single()
            .GetProperty("contractNumber").GetString().Should().StartWith("HD-OP-LINK");
    }

    [Fact]
    public async Task ChangeStage_ForwardTransition_AutoAppendsStageChangeActivity()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opId = await CreateOpportunityAsync();

        (await Client.PatchAsJsonAsync($"/api/opportunities/{opId}/stage",
            new { targetStage = "Qualification" })).EnsureSuccessStatusCode();

        var detail = await Client.GetAsync($"/api/opportunities/{opId}");
        var body = await ReadJsonAsync(detail);
        var stageChanges = body.GetProperty("activities").EnumerateArray()
            .Count(a => a.GetProperty("type").GetString() == "StageChange");
        stageChanges.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task ChangeStage_ToLost_WithInvalidReasonCode_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var opId = await CreateOpportunityAsync();

        var res = await Client.PatchAsJsonAsync($"/api/opportunities/{opId}/stage", new
        {
            targetStage = "Lost",
            lostReasonCode = "no-such-reason",
            lostNote = "n/a",
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Pipeline_RespectsOwnerScoping_ForSaleUser()
    {
        // Manager creates an opportunity as SALES_MANAGER (won't be in SALE's scope)
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        await CreateOpportunityAsync(value: 5_000_000m);

        // SALE gets its own pipeline
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var res = await Client.GetAsync("/api/opportunities/pipeline");
        res.EnsureSuccessStatusCode();
        var body = await ReadJsonAsync(res);

        var columns = body.GetProperty("columns").EnumerateArray().ToList();
        columns.Should().HaveCount(6);
        // The SALES_MANAGER-owned row must NOT contribute to SALE's totals.
        var prospecting = columns.First(c => c.GetProperty("stage").GetString() == "Prospecting");
        prospecting.GetProperty("totalValue").GetDecimal().Should().NotBe(5_000_000m);
    }

    [Fact]
    public async Task Create_WithNegativeEstimatedValue_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();

        var res = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "invalid",
            customerId,
            estimatedValue = -10m,
            winProbability = 30,
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithWinProbabilityOutOfRange_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        var customerId = await CreateCustomerAsync();

        var res = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "invalid probability",
            customerId,
            estimatedValue = 100m,
            winProbability = 150,
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ---------- helpers ----------

    [Fact]
    public async Task OwnerOptions_ListsSalesWithoutDirectoryAccess()
    {
        // Sales Manager reassigns owners but deliberately lacks users.view.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        (await Client.GetAsync("/api/users?take=5")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var res = await Client.GetAsync("/api/opportunities/owner-options");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var options = (await ReadJsonAsync(res)).EnumerateArray().ToList();
        var ids = options.Select(option => option.GetProperty("id").GetInt32()).ToList();
        var saleId = await UserIdAsync("SALE");
        var designId = await UserIdAsync("ARCHITECT");
        ids.Should().Contain(saleId).And.NotContain(designId);
        options.Should().AllSatisfy(option =>
        {
            option.TryGetProperty("phoneNumber", out _).Should().BeFalse();
            option.TryGetProperty("email", out _).Should().BeFalse();
        });
    }

    [Fact]
    public async Task OwnerOptions_RequiresViewAll()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync("/api/opportunities/owner-options")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task History_ShowsTheOpportunityChangesWithinRecordScope()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        (await Client.GetAsync("/api/audit-logs?resourceType=Opportunity")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var opportunityId = await CreateOpportunityAsync();
        var otherId = await CreateOpportunityAsync();
        (await Client.PatchAsJsonAsync($"/api/opportunities/{opportunityId}/stage", new
        {
            targetStage = "Qualification",
            rowVersion = await GetRowVersionAsync(opportunityId),
        })).EnsureSuccessStatusCode();

        // Audit entries are written by a background queue; wait for both.
        var resourceId = opportunityId.ToString();
        for (var attempt = 0; attempt < 50 && await WithDbAsync(db => db.AuditLogs.CountAsync(entry =>
                 entry.ResourceType == EntityTypes.Opportunity && entry.ResourceId == resourceId)) < 2; attempt++)
        {
            await Task.Delay(100);
        }

        var res = await Client.GetAsync($"/api/opportunities/{opportunityId}/history");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var entries = (await ReadJsonAsync(res)).EnumerateArray().ToList();
        entries.Select(entry => entry.GetProperty("action").GetString())
            .Should().Contain("opportunity.create").And.Contain(action => action!.StartsWith("opportunity.stage"));
        entries.Should().AllSatisfy(entry =>
        {
            entry.GetProperty("actorName").GetString().Should().NotBeNullOrWhiteSpace();
            entry.TryGetProperty("ipAddress", out _).Should().BeFalse();
        });
        entries.Select(entry => entry.GetProperty("message").GetString())
            .Should().NotContain(message => message!.Contains($"#{otherId} "));

        // A salesperson who does not own the opportunity cannot read its history.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync($"/api/opportunities/{opportunityId}/history")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.GetAsync($"/api/opportunities/{opportunityId}/history")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private Task<int> UserIdAsync(string roleCode) => WithDbAsync(db => db.Users
        .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[roleCode])
        .Select(user => user.Id)
        .SingleAsync());

    private async Task<int> CreateCustomerAsync()
    {
        var res = await Client.PostAsJsonAsync("/api/customers", new
        {
            ownerUserId = UserIdOf(Client),
            type = "Individual",
            name = "Op-Customer " + Guid.NewGuid().ToString("N")[..6],
            sourceCode = "marketing",
            primaryContact = new
            {
                fullName = "Contact",
                phone = "0911" + Random.Shared.Next(100000, 999999),
                isPrimary = true,
            },
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(res);
        return body.GetProperty("id").GetInt32();
    }

    private async Task<int> CreateOpportunityAsync(decimal value = 1_000_000m)
    {
        var customerId = await CreateCustomerAsync();
        var res = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "Deal " + Guid.NewGuid().ToString("N")[..6],
            customerId,
            estimatedValue = value,
            winProbability = 40,
        });
        res.EnsureSuccessStatusCode();
        var body = await ReadJsonAsync(res);
        return body.GetProperty("id").GetInt32();
    }

    private async Task<(int OpportunityId, int ProjectId)> CreateOpportunityWithProjectAsync()
    {
        var customerId = await CreateCustomerAsync();
        var projectResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = "Design-first project " + Guid.NewGuid().ToString("N")[..6],
            customerId,
        });
        projectResponse.StatusCode.Should().Be(HttpStatusCode.Created, await projectResponse.Content.ReadAsStringAsync());
        var projectId = (await ReadJsonAsync(projectResponse)).GetProperty("id").GetInt32();

        var opportunityResponse = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "Design-first opportunity " + Guid.NewGuid().ToString("N")[..6],
            customerId,
            operationalProjectId = projectId,
            estimatedValue = 1_000_000m,
            winProbability = 40,
        });
        opportunityResponse.StatusCode.Should().Be(HttpStatusCode.Created, await opportunityResponse.Content.ReadAsStringAsync());
        var opportunityId = (await ReadJsonAsync(opportunityResponse)).GetProperty("id").GetInt32();
        return (opportunityId, projectId);
    }

    private async Task<JsonElement> GetDeletionImpactAsync(int opportunityId)
    {
        await PreparePurgeAsync<Opportunity>(opportunityId);
        var response = await Client.GetAsync($"/api/opportunities/{opportunityId}/deletion-impact");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await ReadJsonAsync(response);
    }

    private async Task<HttpResponseMessage> ConfirmDeleteAsync(int opportunityId, JsonElement impact) =>
        await DeleteOpportunityAsync(
            opportunityId,
            impact.GetProperty("planToken").GetString(),
            impact.GetProperty("requiredConfirmation").GetString(),
            await GetRowVersionAsync(opportunityId));

    private async Task<string> GetRowVersionAsync(int opportunityId) =>
        (await ReadJsonAsync(await Client.GetAsync($"/api/opportunities/{opportunityId}")))
            .GetProperty("rowVersion").GetString()!;

    private async Task<HttpResponseMessage> DeleteOpportunityAsync(
        int opportunityId,
        string? planToken,
        string? confirmation,
        string? rowVersion = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/opportunities/{opportunityId}")
        {
            Content = JsonContent.Create(new { planToken, confirmation, rowVersion }),
        };
        return await Client.SendAsync(request);
    }
}
