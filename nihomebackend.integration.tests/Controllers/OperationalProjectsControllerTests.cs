using NihomeBackend.IntegrationTests.Infrastructure;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

public class OperationalProjectsControllerTests : IntegrationTestBase
{
    public OperationalProjectsControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    private async Task<int> SeedApprovedQuoteAsync(int customerId, int projectId, int? opportunityId = null) =>
        await WithDbAsync(async db =>
        {
            var opportunity = opportunityId.HasValue
                ? await db.Opportunities.SingleAsync(item => item.Id == opportunityId.Value)
                : new Opportunity
                {
                    Name = $"Project contract opportunity {Guid.NewGuid():N}",
                    CustomerId = customerId,
                    OperationalProjectId = projectId,
                };
            // A contract can be drawn from the quote only once the opportunity has passed Cổng 1.
            opportunity.Stage = OpportunityStage.Proposal;
            var quote = new Quote
            {
                Code = $"QT-PROJECT-{Guid.NewGuid():N}",
                Opportunity = opportunity,
                Customer = opportunity.Customer,
                CustomerId = opportunity.CustomerId,
                OwnerUserId = UserIdOf(Client),
                OperationalProjectId = projectId,
                Status = QuoteStatus.Approved,
            };
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
            return quote.Id;
        });

    [Fact]
    public async Task List_WithoutAuthentication_IsUnauthorized()
    {
        var response = await Client.GetAsync("/api/operational-projects");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CodeSuggestion_WithoutAuthentication_IsUnauthorized()
    {
        var response = await Client.GetAsync("/api/operational-projects/code-suggestion");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task DeletionImpact_WithoutAuthentication_IsUnauthorized()
    {
        var response = await Client.GetAsync("/api/operational-projects/1/deletion-impact");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ProjectManager_CannotCreateSalesProject_ButCanStillListProjects()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PM"));
        var name = $"Dự án Kinh doanh {Guid.NewGuid():N}";
        var response = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name,
            customerId = await CreateCustomerAsync(),
        });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync("/api/operational-projects/code-suggestion")).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.OperationalProjects.AnyAsync(project => project.Name == name)))
            .Should().BeFalse();
        (await Client.GetAsync("/api/operational-projects")).StatusCode
            .Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SuperAdmin_CanCreateReadAndActivateProject()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();

        var create = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Operational {Guid.NewGuid():N}",
            customerId,
            startDate = "2026-08-01",
            endDate = "2026-12-31",
        });

        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await ReadJsonAsync(create);
        created.GetProperty("code").GetString().Should().StartWith("PJ-");
        created.GetProperty("status").GetString().Should().Be("Planning");

        var id = created.GetProperty("id").GetInt32();
        var update = await Client.PutAsJsonAsync($"/api/operational-projects/{id}", new
        {
            name = created.GetProperty("name").GetString(),
            customerId,
            projectManagerUserId = created.GetProperty("projectManagerUserId").GetInt32(),
            startDate = "2026-08-01",
            endDate = "2026-12-31",
            status = "Active",
            rowVersion = created.GetProperty("rowVersion").GetString(),
        });

        update.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(update)).GetProperty("status").GetString().Should().Be("Active");
    }

    [Fact]
    public async Task SiteDetails_AreSaved_AndAnAreaOfZeroIsRefused()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        object Body(decimal area) => new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Nhà xưởng Tân Uyên {Guid.NewGuid():N}",
            customerId,
            siteAddress = "Lô C5, KCN Tân Uyên, Bình Dương",
            constructionKind = "NewBuild",
            siteAreaM2 = area,
        };

        var refused = await Client.PostAsJsonAsync("/api/operational-projects", Body(0m));
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var created = await Client.PostAsJsonAsync("/api/operational-projects", Body(12500.5m));
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(created);
        body.GetProperty("siteAddress").GetString().Should().Be("Lô C5, KCN Tân Uyên, Bình Dương");
        body.GetProperty("constructionKind").GetString().Should().Be("NewBuild");
        body.GetProperty("siteAreaM2").GetDecimal().Should().Be(12500.5m);
    }

    [Fact]
    public async Task CustomerOfAProject_ChangesUntilCustomerRecordsHangOffIt()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var wrongCustomer = await CreateCustomerAsync();
        var rightCustomer = await CreateCustomerAsync();
        var created = await ReadJsonAsync(await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Kho lạnh Đức Hoà {Guid.NewGuid():N}",
            customerId = wrongCustomer,
        }));
        var id = created.GetProperty("id").GetInt32();
        object Body(int customerId, string? rowVersion) => new
        {
            name = created.GetProperty("name").GetString(),
            customerId,
            projectManagerUserId = created.GetProperty("projectManagerUserId").GetInt32(),
            status = "Planning",
            rowVersion,
        };

        // Entered with the wrong customer and already staffed: it moves to the right one.
        var moved = await Client.PutAsJsonAsync($"/api/operational-projects/{id}",
            Body(rightCustomer, created.GetProperty("rowVersion").GetString()));
        moved.StatusCode.Should().Be(HttpStatusCode.OK, await moved.Content.ReadAsStringAsync());
        var movedBody = await ReadJsonAsync(moved);
        movedBody.GetProperty("customerId").GetInt32().Should().Be(rightCustomer);

        // Once a contract of that customer hangs off it, the change is refused with what blocks it.
        await WithDbAsync(async db =>
        {
            db.Contracts.Add(new Contract
            {
                ContractNumber = $"HD-IT-{Guid.NewGuid():N}"[..20],
                CustomerId = rightCustomer,
                OperationalProjectId = id,
            });
            return await db.SaveChangesAsync();
        });
        var current = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{id}"));
        var refused = await Client.PutAsJsonAsync($"/api/operational-projects/{id}",
            Body(wrongCustomer, current.GetProperty("rowVersion").GetString()));
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = await ReadJsonAsync(refused);
        error.GetProperty("code").GetString().Should().Be("OPERATIONAL_PROJECT_CUSTOMER_IN_USE");
        error.GetProperty("params").GetProperty("contracts").GetInt32().Should().Be(1);
    }

    // NICON feedback row 35: a tender keeps the customer it was opened for, so a project that
    // already has one cannot silently move to another customer and strand it.
    [Fact]
    public async Task CustomerOfAProject_IsKept_WhenATenderOfThatCustomerHangsOffIt()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var tenderCustomer = await CreateCustomerAsync("Chủ đầu tư gói thầu");
        var otherCustomer = await CreateCustomerAsync("Khách hàng khác");
        var created = await ReadJsonAsync(await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Nhà xưởng dự thầu {Guid.NewGuid():N}",
            customerId = tenderCustomer,
        }));
        var id = created.GetProperty("id").GetInt32();
        var tender = await Client.PostAsJsonAsync("/api/tenders", new
        {
            preparerUserId = UserIdOf(Client),
            invitationReceivedByUserId = UserIdOf(Client),
            name = "Gói thầu xây dựng nhà xưởng",
            customerId = tenderCustomer,
            operationalProjectId = id,
            invitationReceivedAt = DateTime.UtcNow.AddDays(-1),
            invitationSource = "Cổng đấu thầu quốc gia",
            submissionDeadline = DateTime.UtcNow.AddDays(20),
        });
        tender.StatusCode.Should().Be(HttpStatusCode.Created, await tender.Content.ReadAsStringAsync());

        var refused = await Client.PutAsJsonAsync($"/api/operational-projects/{id}", new
        {
            name = created.GetProperty("name").GetString(),
            customerId = otherCustomer,
            projectManagerUserId = created.GetProperty("projectManagerUserId").GetInt32(),
            status = "Planning",
            rowVersion = created.GetProperty("rowVersion").GetString(),
        });

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest, await refused.Content.ReadAsStringAsync());
        var error = await ReadJsonAsync(refused);
        error.GetProperty("code").GetString().Should().Be("OPERATIONAL_PROJECT_CUSTOMER_IN_USE");
        error.GetProperty("params").GetProperty("tenders").GetInt32().Should().Be(1);
        error.GetProperty("message").GetString().Should().Contain("1 gói thầu");
        var current = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{id}"));
        current.GetProperty("customerId").GetInt32().Should().Be(tenderCustomer);
    }

    // A Sales Manager handed a project Sales created to someone else. Sales still edits it, but
    // without seeing every project they may only keep that manager, not pick a new one.
    [Fact]
    public async Task Creator_EditsAProjectHandedToSomeoneElse_KeepingItsManager()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));
        var customerId = await CreateCustomerAsync("Nhà máy bao bì Tân Uyên");
        var created = await ReadJsonAsync(await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Nhà xưởng bao bì {Guid.NewGuid():N}",
            customerId,
        }));
        var id = created.GetProperty("id").GetInt32();
        var (pm, accountant) = await WithDbAsync(async db =>
        {
            var pmId = (await db.Users.SingleAsync(u => u.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])).Id;
            var other = (await db.Users.SingleAsync(u => u.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["ACCOUNTANT"])).Id;
            var project = await db.OperationalProjects.SingleAsync(p => p.Id == id);
            project.ProjectManagerUserId = pmId;
            await db.SaveChangesAsync();
            return (pmId, other);
        });
        var current = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{id}"));
        object Body(int managerId, string? rowVersion) => new
        {
            name = current.GetProperty("name").GetString(),
            customerId,
            projectManagerUserId = managerId,
            status = "Planning",
            endDate = "2027-06-30",
            rowVersion,
        };

        var kept = await Client.PutAsJsonAsync($"/api/operational-projects/{id}", Body(pm, current.GetProperty("rowVersion").GetString()));

        kept.StatusCode.Should().Be(HttpStatusCode.OK, await kept.Content.ReadAsStringAsync());
        var saved = await ReadJsonAsync(kept);
        saved.GetProperty("projectManagerUserId").GetInt32().Should().Be(pm);
        var reassigned = await Client.PutAsJsonAsync($"/api/operational-projects/{id}",
            Body(accountant, saved.GetProperty("rowVersion").GetString()));
        reassigned.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await reassigned.Content.ReadAsStringAsync()).Should().Contain("không có quyền phân công");
    }

    [Fact]
    public async Task SuperAdmin_CanChooseCodeOnlyDuringCreation_AndDuplicateIsRejected()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var suggestionResponse = await Client.GetAsync("/api/operational-projects/code-suggestion");
        suggestionResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(suggestionResponse)).GetProperty("code").GetString()
            .Should().MatchRegex($"^PJ-{DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).Year}-\\d{{4}}$");

        var customerId = await CreateCustomerAsync("Custom project code");
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var requestedCode = $"db-2026-{suffix}";
        var create = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            code = $" {requestedCode} ",
            name = "Project with NICON code",
            customerId,
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await ReadJsonAsync(create);
        var projectId = created.GetProperty("id").GetInt32();
        var immutableCode = requestedCode.ToUpperInvariant();
        created.GetProperty("code").GetString().Should().Be(immutableCode);

        var duplicate = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            code = immutableCode.ToLowerInvariant(),
            name = "Duplicate project code",
            customerId,
        });
        duplicate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.OperationalProjects.CountAsync(project =>
            project.Code == immutableCode))).Should().Be(1);

        var tooLong = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            code = new string('A', 41),
            name = "Invalid project code",
            customerId,
        });
        tooLong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.OperationalProjects.CountAsync(project =>
            project.CustomerId == customerId))).Should().Be(1);

        var update = await Client.PutAsJsonAsync($"/api/operational-projects/{projectId}", new
        {
            code = $"CHANGED-{suffix}",
            name = "Updated project name",
            customerId,
            projectManagerUserId = created.GetProperty("projectManagerUserId").GetInt32(),
            status = "Planning",
            rowVersion = created.GetProperty("rowVersion").GetString(),
        });
        update.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await ReadJsonAsync(update);
        updated.GetProperty("code").GetString().Should().Be(immutableCode);
        updated.GetProperty("name").GetString().Should().Be("Updated project name");
    }

    [Fact]
    public async Task RenameCode_RequiresSpecialPermissionAndPersistsDriveWorkAndHistory()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync("Project code governance");
        var createResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            code = $"NICON-OLD-{Guid.NewGuid():N}"[..30],
            name = "Trụ sở điều hành NICON",
            customerId,
        });
        createResponse.EnsureSuccessStatusCode();
        var created = await ReadJsonAsync(createResponse);
        var projectId = created.GetProperty("id").GetInt32();
        var oldCode = created.GetProperty("code").GetString();
        await WithDbAsync(async db =>
        {
            db.ProjectDriveFolders.Add(new ProjectDriveFolder
            {
                OperationalProjectId = projectId,
                Category = ProjectDocumentCategory.DesignBasic,
                DriveFolderId = $"drive-project-{Guid.NewGuid():N}",
                DriveWebViewLink = "https://drive.test/project",
            });
            await db.SaveChangesAsync();
        });
        var newCode = $"nicon-new-{Guid.NewGuid():N}"[..30];

        var renameResponse = await Client.PatchAsJsonAsync(
            $"/api/operational-projects/{projectId}/code",
            new
            {
                newCode,
                reason = "Chuẩn hóa theo quy ước mã dự án đã phê duyệt",
                rowVersion = created.GetProperty("rowVersion").GetString(),
            });

        renameResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var renamed = await ReadJsonAsync(renameResponse);
        renamed.GetProperty("code").GetString().Should().Be(newCode.ToUpperInvariant());
        renamed.GetProperty("latestCodeChange").GetProperty("status").GetString()
            .Should().Be("Pending");
        var history = await WithDbAsync(db => db.OperationalProjectCodeChanges.AsNoTracking()
            .SingleAsync(item => item.OperationalProjectId == projectId));
        history.OldCode.Should().Be(oldCode);
        history.NewCode.Should().Be(newCode.ToUpperInvariant());
        history.Reason.Should().Be("Chuẩn hóa theo quy ước mã dự án đã phê duyệt");
        history.ChangedByUserId.Should().BeGreaterThan(0);
        var timelineResponse = await Client.GetAsync($"/api/operational-projects/{projectId}/team/history");
        timelineResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var timeline = await ReadJsonAsync(timelineResponse);
        var codeEntry = timeline.EnumerateArray().Single(item => item.GetProperty("entityType").GetString() == "ProjectCode");
        codeEntry.GetProperty("oldCode").GetString().Should().Be(oldCode);
        codeEntry.GetProperty("newCode").GetString().Should().Be(newCode.ToUpperInvariant());
        codeEntry.GetProperty("reason").GetString().Should().Be(history.Reason);
        codeEntry.GetProperty("changedByUserId").GetInt32().Should().Be(history.ChangedByUserId);
        codeEntry.GetProperty("changedByName").GetString().Should().NotBeNullOrWhiteSpace();
        codeEntry.GetProperty("changedAt").GetDateTime().Should().Be(history.ChangedAt);

        var oldCodeSearch = await Client.GetAsync(
            $"/api/operational-projects?search={Uri.EscapeDataString(oldCode!)}");
        oldCodeSearch.StatusCode.Should().Be(HttpStatusCode.OK);
        var searchBody = await ReadJsonAsync(oldCodeSearch);
        searchBody.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetInt32())
            .Should().Contain(projectId);

        var staleResponse = await Client.PatchAsJsonAsync(
            $"/api/operational-projects/{projectId}/code",
            new
            {
                newCode = $"NICON-STALE-{Guid.NewGuid():N}"[..30],
                reason = "Yêu cầu dùng phiên bản cũ phải bị từ chối",
                rowVersion = created.GetProperty("rowVersion").GetString(),
            });
        staleResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var rejectedTimeline = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}/team/history"));
        rejectedTimeline.EnumerateArray().Count(item => item.GetProperty("entityType").GetString() == "ProjectCode").Should().Be(1);
        (await WithDbAsync(db => db.OperationalProjectCodeChanges.CountAsync(item =>
            item.OperationalProjectId == projectId))).Should().Be(1);
    }

    // NICON (Góp ý lập trình v2, answer 2): no code change after the customer contract is signed.
    [Fact]
    public async Task RenameCode_AfterCustomerContractIsSigned_ReturnsCodedErrorWithoutMutation()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync("Signed contract code lock");
        var createResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            code = $"NICON-LOCK-{Guid.NewGuid():N}"[..30],
            name = "Kho lạnh Thái Bình",
            customerId,
        });
        createResponse.EnsureSuccessStatusCode();
        var created = await ReadJsonAsync(createResponse);
        var projectId = created.GetProperty("id").GetInt32();
        var contractNumber = $"HD-LOCK-{Guid.NewGuid():N}"[..24];
        await WithDbAsync(async db =>
        {
            db.Contracts.Add(new Contract
            {
                ContractNumber = contractNumber,
                CustomerId = customerId,
                OperationalProjectId = projectId,
                Direction = ContractDirection.Upstream,
                Status = ContractStatus.Signed,
                SignedDate = DateTime.UtcNow.Date,
            });
            await db.SaveChangesAsync();
        });

        var response = await Client.PatchAsJsonAsync($"/api/operational-projects/{projectId}/code", new
        {
            newCode = $"NICON-NEW-{Guid.NewGuid():N}"[..30],
            reason = "Sửa mã nhập nhầm",
            rowVersion = created.GetProperty("rowVersion").GetString(),
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("code").GetString().Should().Be("OPERATIONAL_PROJECT_CODE_LOCKED");
        body.GetProperty("params").GetProperty("contract").GetString().Should().Be(contractNumber);
        (await WithDbAsync(db => db.OperationalProjects.AsNoTracking().Where(item => item.Id == projectId)
            .Select(item => item.Code).SingleAsync())).Should().Be(created.GetProperty("code").GetString());
        (await WithDbAsync(db => db.OperationalProjectCodeChanges.CountAsync(item =>
            item.OperationalProjectId == projectId))).Should().Be(0);
    }

    [Fact]
    public async Task RenameCode_WithoutSpecialPermission_IsForbiddenWithoutMutation()
    {
        var seeded = await WithDbAsync(async db =>
        {
            var pmUserId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
                .Select(user => user.Id)
                .SingleAsync();
            var customer = new Customer
            {
                Name = "Restricted project code customer",
                Type = CustomerType.Company,
                SourceCode = "referral",
            };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-LOCKED-{Guid.NewGuid():N}"[..30],
                Name = "Dự án không được tự đổi mã",
                CustomerId = customer.Id,
                ProjectManagerUserId = pmUserId,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            return new { project.Id, project.Code, RowVersion = CrmConcurrency.Encode(project.RowVersion) };
        });
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));

        var response = await Client.PatchAsJsonAsync(
            $"/api/operational-projects/{seeded.Id}/code",
            new
            {
                newCode = $"PJ-DENIED-{Guid.NewGuid():N}"[..30],
                reason = "PM không có quyền chuyên biệt",
                rowVersion = seeded.RowVersion,
            });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.OperationalProjects
            .Where(item => item.Id == seeded.Id)
            .Select(item => item.Code)
            .SingleAsync())).Should().Be(seeded.Code);
        (await WithDbAsync(db => db.OperationalProjectCodeChanges.AnyAsync(item =>
            item.OperationalProjectId == seeded.Id))).Should().BeFalse();
    }

    [Fact]
    public async Task Complete_RequiresTerminalModules_AndReopenRequiresReasonWithAudit()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync("Lifecycle gate");
        var createdResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Lifecycle {Guid.NewGuid():N}",
            customerId,
        });
        createdResponse.EnsureSuccessStatusCode();
        var created = await ReadJsonAsync(createdResponse);
        var projectId = created.GetProperty("id").GetInt32();
        var activeResponse = await Client.PutAsJsonAsync($"/api/operational-projects/{projectId}", new
        {
            name = created.GetProperty("name").GetString(),
            customerId,
            projectManagerUserId = created.GetProperty("projectManagerUserId").GetInt32(),
            status = "Active",
            rowVersion = created.GetProperty("rowVersion").GetString(),
        });
        activeResponse.EnsureSuccessStatusCode();
        var active = await ReadJsonAsync(activeResponse);

        var invalid = await Client.PutAsJsonAsync($"/api/operational-projects/{projectId}", new
        {
            name = active.GetProperty("name").GetString(),
            customerId,
            projectManagerUserId = active.GetProperty("projectManagerUserId").GetInt32(),
            status = "Planning",
            rowVersion = active.GetProperty("rowVersion").GetString(),
        });
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var afterInvalid = await WithDbAsync(db => db.OperationalProjects.AsNoTracking()
            .SingleAsync(item => item.Id == projectId));
        afterInvalid.Status.Should().Be(OperationalProjectStatus.Active);
        var unchangedUpdatedAt = afterInvalid.UpdatedAt;
        var unchangedRowVersion = afterInvalid.RowVersion.ToArray();

        var blocked = await Client.PutAsJsonAsync($"/api/operational-projects/{projectId}", new
        {
            name = active.GetProperty("name").GetString(),
            customerId,
            projectManagerUserId = active.GetProperty("projectManagerUserId").GetInt32(),
            status = "Completed",
            rowVersion = active.GetProperty("rowVersion").GetString(),
        });
        blocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.OperationalProjects.SingleAsync(item => item.Id == projectId)))
            .Status.Should().Be(OperationalProjectStatus.Active);
        var afterBlocked = await WithDbAsync(db => db.OperationalProjects.AsNoTracking()
            .SingleAsync(item => item.Id == projectId));
        afterBlocked.UpdatedAt.Should().Be(unchangedUpdatedAt);
        afterBlocked.RowVersion.Should().Equal(unchangedRowVersion);

        await WithDbAsync(async db =>
        {
            db.Contracts.Add(new Contract
            {
                ContractNumber = $"HD-COMPLETE-{Guid.NewGuid():N}"[..35],
                CustomerId = customerId,
                OperationalProjectId = projectId,
                Direction = ContractDirection.Upstream,
                Type = ContractType.DesignAndBuild,
                Status = ContractStatus.Settled,
            });
            await db.SaveChangesAsync();
        });
        var viaForm = await Client.PutAsJsonAsync($"/api/operational-projects/{projectId}", new
        {
            name = active.GetProperty("name").GetString(),
            customerId,
            projectManagerUserId = active.GetProperty("projectManagerUserId").GetInt32(),
            status = "Completed",
            rowVersion = active.GetProperty("rowVersion").GetString(),
        });
        viaForm.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(viaForm)).GetProperty("code").GetString().Should().Be("PROJECT_COMPLETE_VIA_GATE_7");

        await WithDbAsync(async db =>
        {
            (await db.OperationalProjects.SingleAsync(item => item.Id == projectId)).Status =
                OperationalProjectStatus.Completed;
            await db.SaveChangesAsync();
        });
        var completed = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}"));

        // A closed project is view-only: any field is refused, not only the status.
        var editClosed = await Client.PutAsJsonAsync($"/api/operational-projects/{projectId}", new
        {
            name = "Tên mới sau khi đóng",
            customerId,
            projectManagerUserId = completed.GetProperty("projectManagerUserId").GetInt32(),
            status = "Completed",
            rowVersion = completed.GetProperty("rowVersion").GetString(),
        });
        editClosed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(editClosed)).GetProperty("code").GetString().Should().Be("PROJECT_CLOSED_READ_ONLY");
        (await WithDbAsync(db => db.OperationalProjects.SingleAsync(item => item.Id == projectId)))
            .Name.Should().Be(completed.GetProperty("name").GetString());

        (await Client.PostAsJsonAsync($"/api/operational-projects/{projectId}/reopen", new
        {
            reason = " ",
            rowVersion = completed.GetProperty("rowVersion").GetString(),
        })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var reopenedResponse = await Client.PostAsJsonAsync(
            $"/api/operational-projects/{projectId}/reopen",
            new
            {
                reason = "Customer approved additional execution scope",
                rowVersion = completed.GetProperty("rowVersion").GetString(),
            });
        reopenedResponse.EnsureSuccessStatusCode();
        (await ReadJsonAsync(reopenedResponse)).GetProperty("status").GetString().Should().Be("Active");
        var history = await WithDbAsync(db => db.OperationalProjectTeamHistory.AsNoTracking()
            .SingleAsync(item => item.OperationalProjectId == projectId && item.Action == "Reopened"));
        history.ChangedByUserId.Should().BeGreaterThan(0);
        history.SnapshotJson.Should().Contain("Customer approved additional execution scope");
    }

    [Fact]
    public async Task Reopen_WithoutApprovePermission_IsForbiddenWithoutMutation()
    {
        var seeded = await WithDbAsync(async db =>
        {
            var customer = new Customer
            {
                Name = "Reopen authorization customer",
                Type = CustomerType.Individual,
                SourceCode = "marketing",
            };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-REOPEN-{Guid.NewGuid():N}"[..30],
                Name = "Restricted completed project",
                CustomerId = customer.Id,
                Status = OperationalProjectStatus.Completed,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            return new { project.Id, RowVersion = CrmConcurrency.Encode(project.RowVersion) };
        });
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "WAREHOUSE"));

        var response = await Client.PostAsJsonAsync(
            $"/api/operational-projects/{seeded.Id}/reopen",
            new { reason = "Unauthorized reopen", rowVersion = seeded.RowVersion });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.OperationalProjects.SingleAsync(item => item.Id == seeded.Id)))
            .Status.Should().Be(OperationalProjectStatus.Completed);
        (await WithDbAsync(db => db.OperationalProjectTeamHistory.AnyAsync(item =>
            item.OperationalProjectId == seeded.Id && item.Action == "Reopened"))).Should().BeFalse();
    }

    [Fact]
    public async Task Opportunity_ProjectFromDifferentCustomer_IsRejected()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerIds = new[]
        {
            await CreateCustomerAsync("Project owner"),
            await CreateCustomerAsync("Different customer"),
        };
        var projectResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Cross customer {Guid.NewGuid():N}",
            customerId = customerIds[0],
        });
        projectResponse.EnsureSuccessStatusCode();
        var projectId = (await ReadJsonAsync(projectResponse)).GetProperty("id").GetInt32();

        var opportunityResponse = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = $"Wrong project {Guid.NewGuid():N}",
            customerId = customerIds[1],
            operationalProjectId = projectId,
            estimatedValue = 1000,
            winProbability = 10,
            stage = "Prospecting",
        });

        opportunityResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Contract_InheritsProjectFromOpportunity()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var projectResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Inheritance {Guid.NewGuid():N}",
            customerId,
        });
        projectResponse.EnsureSuccessStatusCode();
        var projectId = (await ReadJsonAsync(projectResponse)).GetProperty("id").GetInt32();

        var opportunityResponse = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = $"Inheritance opportunity {Guid.NewGuid():N}",
            customerId,
            operationalProjectId = projectId,
            estimatedValue = 1000,
            winProbability = 20,
            stage = "Prospecting",
        });
        opportunityResponse.EnsureSuccessStatusCode();
        var opportunityId = (await ReadJsonAsync(opportunityResponse)).GetProperty("id").GetInt32();
        var quoteId = await SeedApprovedQuoteAsync(customerId, projectId, opportunityId);

        var contractResponse = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            opportunityId,
            quoteId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = "Draft",
            value = 1000,
        });

        contractResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var contract = await ReadJsonAsync(contractResponse);
        contract.GetProperty("operationalProjectId").GetInt32().Should().Be(projectId);
        contract.GetProperty("type").GetString().Should().Be("DesignAndBuild");

        var project = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}"));
        var projectContract = project.GetProperty("contracts").EnumerateArray().Single();
        projectContract.GetProperty("direction").GetString().Should().Be("Upstream");
        projectContract.GetProperty("type").GetString().Should().Be("DesignAndBuild");
    }

    [Fact]
    public async Task Opportunity_UpdateWithoutProjectField_PreservesLink()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var projectResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Preserved link {Guid.NewGuid():N}",
            customerId,
        });
        projectResponse.EnsureSuccessStatusCode();
        var projectId = (await ReadJsonAsync(projectResponse)).GetProperty("id").GetInt32();
        var create = await Client.PostAsJsonAsync("/api/opportunities", new
        {
            ownerUserId = UserIdOf(Client),
            name = "Linked opportunity",
            customerId,
            operationalProjectId = projectId,
            estimatedValue = 1000,
            winProbability = 25,
            stage = "Prospecting",
        });
        create.EnsureSuccessStatusCode();
        var opportunity = await ReadJsonAsync(create);

        var update = await Client.PutAsJsonAsync(
            $"/api/opportunities/{opportunity.GetProperty("id").GetInt32()}",
            new
            {
                name = "Updated linked opportunity",
                customerId,
                estimatedValue = 2000,
                winProbability = 30,
                rowVersion = opportunity.GetProperty("rowVersion").GetString(),
            });

        update.EnsureSuccessStatusCode();
        (await ReadJsonAsync(update)).GetProperty("operationalProjectId")
            .GetInt32().Should().Be(projectId);
    }

    [Fact]
    public async Task DesignProject_InheritsProjectFromContract()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var projectManagerId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
            .Select(user => user.Id)
            .SingleAsync());
        var designLeadId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DEPT_HEAD:DESIGN"])
            .Select(user => user.Id)
            .SingleAsync());
        var projectResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Design inheritance {Guid.NewGuid():N}",
            customerId,
        });
        projectResponse.EnsureSuccessStatusCode();
        var projectId = (await ReadJsonAsync(projectResponse)).GetProperty("id").GetInt32();
        var quoteId = await SeedApprovedQuoteAsync(customerId, projectId);
        var contractResponse = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            operationalProjectId = projectId,
            quoteId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = "Draft",
            value = 1000,
        });
        contractResponse.EnsureSuccessStatusCode();
        var contractId = (await ReadJsonAsync(contractResponse)).GetProperty("id").GetInt32();

        var designResponse = await DesignProjectCreateFixture.PostAsync(Client, new
        {
            name = "Inherited design workflow",
            customerId,
            contractId,
            projectManagerUserId = projectManagerId,
            designLeadUserId = designLeadId,
        });

        designResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ReadJsonAsync(designResponse)).GetProperty("operationalProjectId")
            .GetInt32().Should().Be(projectId);
        var roles = await WithDbAsync(db => db.OperationalProjectMemberRoles
            .Where(role => role.Member.OperationalProjectId == projectId && role.EndedAt == null)
            .Select(role => new
            {
                role.Member.UserId,
                role.RoleCode,
                role.Scope,
                role.ScopeValue,
                role.Source,
            })
            .ToListAsync());
        roles.Should().Contain(role =>
            role.UserId == projectManagerId &&
            role.RoleCode == ProjectTeamRoleCode.ProjectManager &&
            role.Scope == ProjectRoleScope.Module &&
            role.ScopeValue == "Design" &&
            role.Source == LegacyProjectTeamSyncService.RuntimeSource);
        roles.Should().Contain(role =>
            role.UserId == designLeadId &&
            role.RoleCode == ProjectTeamRoleCode.DesignLead &&
            role.Scope == ProjectRoleScope.Module &&
            role.ScopeValue == "Design" &&
            role.Source == LegacyProjectTeamSyncService.RuntimeSource);
    }

    [Fact]
    public async Task Delete_ProjectWithIndependentContract_UnlinksContractAndDeletesProject()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var projectResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Protected {Guid.NewGuid():N}",
            customerId,
        });
        projectResponse.EnsureSuccessStatusCode();
        var project = await ReadJsonAsync(projectResponse);
        var projectId = project.GetProperty("id").GetInt32();
        var managedPath = $"/files/contracts/{Guid.NewGuid():N}.pdf";
        string fullPath;
        using (var scope = Factory.Services.CreateScope())
        {
            var environment = scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>();
            fullPath = Path.Combine(environment.ContentRootPath, "wwwroot",
                managedPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllTextAsync(fullPath, "independent contract file");
        var contractId = 0;
        var attachmentId = 0;
        await WithDbAsync(async db =>
        {
            var contract = new Contract
            {
                ContractNumber = $"HD-OP-{Guid.NewGuid():N}",
                CustomerId = customerId,
                OperationalProjectId = projectId,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            var attachment = new ContractAttachment
            {
                ContractId = contract.Id,
                FilePath = managedPath,
                OriginalFileName = "independent-contract.pdf",
            };
            db.ContractAttachments.Add(attachment);
            await db.SaveChangesAsync();
            db.ProjectDocuments.Add(new ProjectDocument
            {
                OperationalProjectId = projectId,
                SourceModule = ProjectDocumentSourceModule.Crm,
                SourceType = ProjectDocumentSourceType.ExistingManagedFile,
                SourceEntityType = nameof(ContractAttachment),
                SourceSlot = "file",
                SourceRecordId = attachment.Id,
                ContractId = contract.Id,
                LocalPath = managedPath,
                OriginalFileName = attachment.OriginalFileName,
                Sha256 = new string('a', 64),
                Origin = ProjectDocumentOrigin.Nicon,
                DesiredOperation = ProjectDocumentDesiredOperation.None,
                SyncStatus = ProjectDocumentSyncStatus.Deleted,
            });
            await db.SaveChangesAsync();
            contractId = contract.Id;
            attachmentId = attachment.Id;
        });
        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "operations.contracts" &&
            item.GetProperty("action").GetString() == "Unlink" &&
            item.GetProperty("count").GetInt32() == 1);
        var delete = await ConfirmDeleteAsync(projectId, project, impact);

        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        File.Exists(fullPath).Should().BeTrue();
        (await WithDbAsync(db => db.OperationalProjects.AnyAsync(item => item.Id == projectId)))
            .Should().BeFalse();
        (await WithDbAsync(db => db.Contracts.SingleAsync(item => item.Id == contractId)))
            .OperationalProjectId.Should().BeNull();
        (await WithDbAsync(db => db.ContractAttachments.AnyAsync(item => item.Id == attachmentId)))
            .Should().BeTrue();
        (await WithDbAsync(db => db.ProjectDocuments.AnyAsync(item =>
            item.SourceEntityType == nameof(ContractAttachment) && item.SourceRecordId == attachmentId)))
            .Should().BeFalse();
        File.Delete(fullPath);
    }

    // Q-16 step 2: the Project owns its construction work, with or without a source dossier.
    [Fact]
    public async Task Delete_ProjectWithConstructionWork_ListsAndDeletesIt_AndRefusalsChangeNothing()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var projectResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Construction work project {Guid.NewGuid():N}",
            customerId,
        });
        projectResponse.EnsureSuccessStatusCode();
        var project = await ReadJsonAsync(projectResponse);
        var projectId = project.GetProperty("id").GetInt32();
        await WithDbAsync(async db =>
        {
            var dossier = new DesignProject { ProjectCode = $"DP-{Guid.NewGuid():N}"[..20], Name = "Hồ sơ kết cấu", CustomerId = customerId, OperationalProjectId = projectId };
            db.DesignProjects.Add(dossier);
            await db.SaveChangesAsync();
            db.ConstructionTasks.AddRange(
                new ConstructionTask { OperationalProjectId = projectId, DesignProjectId = dossier.Id, TaskCode = "T-001", Name = "Đào móng", PlannedStart = new DateOnly(2026, 12, 1), PlannedEnd = new DateOnly(2026, 12, 3) },
                new ConstructionTask { OperationalProjectId = projectId, TaskCode = "T-002", Name = "Chỉ theo Dự án", PlannedStart = new DateOnly(2026, 12, 4), PlannedEnd = new DateOnly(2026, 12, 6) });
            db.SiteDiaries.Add(new SiteDiary { OperationalProjectId = projectId, DiaryDate = new DateOnly(2026, 12, 1), WeatherCode = "sunny", WorkPerformed = "Đào móng trục A" });
            db.PunchItems.Add(new PunchItem { OperationalProjectId = projectId, PunchCode = "P-001", Title = "Thiếu lan can tạm" });
            await db.SaveChangesAsync();
        });
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
        foreach (var (key, count) in new[] { ("design.constructionTasks", 2), ("design.siteDiaries", 1), ("design.punchItems", 1) })
            impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
                item.GetProperty("key").GetString() == key &&
                item.GetProperty("action").GetString() == "Delete" &&
                item.GetProperty("count").GetInt32() == count, key);

        // A PM outside the Project and a wrong confirmation both leave the work in place.
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        ((int)(await ConfirmDeleteAsync(projectId, project, impact)).StatusCode).Should().BeOneOf(403, 404);
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        using (var wrong = new HttpRequestMessage(HttpMethod.Delete, $"/api/operational-projects/{projectId}")
        {
            Content = JsonContent.Create(new
            {
                planToken = impact.GetProperty("planToken").GetString(),
                confirmation = "WRONG-CODE",
                rowVersion = project.GetProperty("rowVersion").GetString(),
            }),
        })
        {
            wrong.Headers.IfMatch.ParseAdd($"\"{project.GetProperty("rowVersion").GetString()}\"");
            ((int)(await Client.SendAsync(wrong)).StatusCode).Should().BeInRange(400, 499);
        }
        (await WithDbAsync(db => db.ConstructionTasks.CountAsync(item => item.OperationalProjectId == projectId))).Should().Be(2);

        (await ConfirmDeleteAsync(projectId, project, impact)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.ConstructionTasks.AnyAsync(item => item.OperationalProjectId == projectId))).Should().BeFalse();
        (await WithDbAsync(db => db.SiteDiaries.AnyAsync(item => item.OperationalProjectId == projectId))).Should().BeFalse();
        (await WithDbAsync(db => db.PunchItems.AnyAsync(item => item.OperationalProjectId == projectId))).Should().BeFalse();
    }

    [Fact]
    public async Task Delete_ProjectWithDepartmentWorkPackage_ReportsAndDeletesOwnedPackage()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var projectResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Work package project {Guid.NewGuid():N}",
            customerId,
        });
        projectResponse.EnsureSuccessStatusCode();
        var project = await ReadJsonAsync(projectResponse);
        var projectId = project.GetProperty("id").GetInt32();
        var workPackageId = await WithDbAsync(async db =>
        {
            var groupId = await db.RoleGroups.Where(item => item.Code == "DESIGN")
                .Select(item => item.Id).SingleAsync();
            var leadId = await db.Users.Where(item => item.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DEPT_HEAD:DESIGN"])
                .Select(item => item.Id).SingleAsync();
            var package = new DepartmentWorkPackage
            {
                Code = $"WP-DELETE-{Guid.NewGuid():N}"[..30],
                Kind = WorkPackageKind.Project,
                Name = "Hồ sơ thiết kế thuộc dự án",
                OperationalProjectId = projectId,
                DepartmentRoleGroupId = groupId,
                LeadUserId = leadId,
                CreatedByUserId = leadId,
                UpdatedByUserId = leadId,
            };
            db.DepartmentWorkPackages.Add(package);
            await db.SaveChangesAsync();
            return package.Id;
        });

        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "operations.workPackages" &&
            item.GetProperty("action").GetString() == "Delete" &&
            item.GetProperty("count").GetInt32() == 1);

        (await ConfirmDeleteAsync(projectId, project, impact)).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.DepartmentWorkPackages.AnyAsync(item => item.Id == workPackageId)))
            .Should().BeFalse();
    }

    [Fact]
    public async Task Delete_ProjectWithTeamHistoryOnly_DeletesOwnedHistory()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var seeded = await WithDbAsync(async db =>
        {
            var userId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.SuperAdminPhone)
                .Select(user => user.Id)
                .SingleAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-HIST-{Guid.NewGuid():N}"[..24],
                Name = "Team history only",
                CustomerId = customerId,
                ProjectManagerUserId = userId,
                CreatedByUserId = userId,
                UpdatedByUserId = userId,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            db.OperationalProjectTeamHistory.Add(new OperationalProjectTeamHistory
            {
                OperationalProjectId = project.Id,
                EntityType = "Project",
                EntityId = project.Id,
                Action = "Created",
                SnapshotJson = "{}",
                ChangedByUserId = userId,
            });
            await db.SaveChangesAsync();
            return new { project.Id, RowVersion = CrmConcurrency.Encode(project.RowVersion) };
        });
        var projectId = seeded.Id;
        var historyCount = await WithDbAsync(db => db.OperationalProjectTeamHistory
            .CountAsync(item => item.OperationalProjectId == projectId));
        (await WithDbAsync(db => db.OperationalProjectMembers
            .CountAsync(item => item.OperationalProjectId == projectId))).Should().Be(0);
        (await WithDbAsync(db => db.OperationalProjectAssignments
            .CountAsync(item => item.OperationalProjectId == projectId))).Should().Be(0);
        var project = JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            rowVersion = seeded.RowVersion,
        })).RootElement.Clone();
        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "operations.teamHistory" &&
            item.GetProperty("count").GetInt32() == historyCount);
        var delete = await ConfirmDeleteAsync(projectId, project, impact);

        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.OperationalProjects.AnyAsync(item => item.Id == projectId)))
            .Should().BeFalse();
        (await WithDbAsync(db => db.OperationalProjectTeamHistory
            .CountAsync(item => item.OperationalProjectId == projectId)))
            .Should().Be(0);
    }

    [Fact]
    public async Task Delete_ProjectWithDesignSchedule_DisclosesAndDeletesCompleteScheduleGraph()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync("Schedule deletion");
        var seeded = await WithDbAsync(async db =>
        {
            var userId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.SuperAdminPhone)
                .Select(user => user.Id)
                .SingleAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-SCHEDULE-DEL-{Guid.NewGuid():N}"[..30],
                Name = "Schedule deletion project",
                CustomerId = customerId,
                ProjectManagerUserId = userId,
                CreatedByUserId = userId,
                UpdatedByUserId = userId,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            var designProject = new DesignProject
            {
                OperationalProjectId = project.Id,
                ProjectCode = $"DP-SCHEDULE-DEL-{Guid.NewGuid():N}"[..30],
                Name = "Schedule deletion design",
                CustomerId = customerId,
                StartDate = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc),
                Deadline = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
                CreatedByUserId = userId,
                UpdatedByUserId = userId,
            };
            var member = new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = userId,
                Position = "Project manager",
                StartedAt = DateTime.UtcNow.AddDays(-1),
                CreatedByUserId = userId,
                UpdatedByUserId = userId,
            };
            db.AddRange(designProject, member);
            await db.SaveChangesAsync();
            var phase = new DesignSchedulePhase
            {
                OperationalProjectId = project.Id,
                DesignProjectId = designProject.Id,
                Code = DesignSchedulePhaseCode.Concept,
                PlannedStart = new DateOnly(2026, 9, 1),
                PlannedEnd = new DateOnly(2026, 10, 1),
                Status = DesignScheduleStatus.NotStarted,
                Weight = 100,
                CreatedByUserId = userId,
                UpdatedByUserId = userId,
            };
            db.DesignSchedulePhases.Add(phase);
            await db.SaveChangesAsync();
            var predecessor = new DesignScheduleTask
            {
                OperationalProjectId = project.Id,
                DesignProjectId = designProject.Id,
                PhaseId = phase.Id,
                Code = "DELETE-A",
                Name = "Schedule predecessor",
                DepartmentCode = "design",
                AssigneeMemberId = member.Id,
                PlannedStart = new DateOnly(2026, 9, 1),
                PlannedEnd = new DateOnly(2026, 9, 2),
                Status = DesignScheduleStatus.NotStarted,
                Weight = 50,
                CreatedByUserId = userId,
                UpdatedByUserId = userId,
            };
            var successor = new DesignScheduleTask
            {
                OperationalProjectId = project.Id,
                DesignProjectId = designProject.Id,
                PhaseId = phase.Id,
                Code = "DELETE-B",
                Name = "Schedule successor",
                DepartmentCode = "design",
                AssigneeMemberId = member.Id,
                PlannedStart = new DateOnly(2026, 9, 3),
                PlannedEnd = new DateOnly(2026, 9, 4),
                Status = DesignScheduleStatus.NotStarted,
                Weight = 50,
                CreatedByUserId = userId,
                UpdatedByUserId = userId,
            };
            db.AddRange(predecessor, successor);
            await db.SaveChangesAsync();
            db.DesignScheduleTaskDependencies.Add(new DesignScheduleTaskDependency
            {
                OperationalProjectId = project.Id,
                TaskId = successor.Id,
                PredecessorTaskId = predecessor.Id,
            });
            db.DesignScheduleHistory.Add(new DesignScheduleHistory
            {
                OperationalProjectId = project.Id,
                DesignProjectId = designProject.Id,
                EntityType = "Task",
                EntityId = successor.Id,
                Action = "Created",
                SnapshotJson = "{}",
                ChangedByUserId = userId,
            });
            await db.SaveChangesAsync();
            return new
            {
                project.Id,
                RowVersion = CrmConcurrency.Encode(project.RowVersion),
            };
        });
        var projectDetail = JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            rowVersion = seeded.RowVersion,
        })).RootElement.Clone();

        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{seeded.Id}/deletion-impact"));
        var impactCounts = impact.GetProperty("items").EnumerateArray().ToDictionary(
            item => item.GetProperty("key").GetString()!,
            item => item.GetProperty("count").GetInt32());

        impactCounts["design.schedulePhases"].Should().Be(1);
        impactCounts["design.scheduleTasks"].Should().Be(2);
        impactCounts["design.scheduleTaskDependencies"].Should().Be(1);
        impactCounts["design.scheduleHistory"].Should().Be(1);
        (await ConfirmDeleteAsync(seeded.Id, projectDetail, impact)).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.DesignSchedulePhases.CountAsync(item =>
            item.OperationalProjectId == seeded.Id))).Should().Be(0);
        (await WithDbAsync(db => db.DesignScheduleTasks.CountAsync(item =>
            item.OperationalProjectId == seeded.Id))).Should().Be(0);
        (await WithDbAsync(db => db.DesignScheduleTaskDependencies.CountAsync(item =>
            item.OperationalProjectId == seeded.Id))).Should().Be(0);
        (await WithDbAsync(db => db.DesignScheduleHistory.CountAsync(item =>
            item.OperationalProjectId == seeded.Id))).Should().Be(0);
        (await WithDbAsync(db => db.OperationalProjects.AnyAsync(item =>
            item.Id == seeded.Id))).Should().BeFalse();
    }

    [Fact]
    public async Task ActiveMember_CanReadPortfolioDetailAndTimeline_ButCannotMutate()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var projectResponse = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Member visible {Guid.NewGuid():N}",
            customerId,
        });
        projectResponse.EnsureSuccessStatusCode();
        var project = await ReadJsonAsync(projectResponse);
        var projectId = project.GetProperty("id").GetInt32();
        var memberUserId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
            .Select(user => user.Id)
            .SingleAsync());
        await WithDbAsync(async db =>
        {
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = projectId,
                UserId = memberUserId,
                Position = "Observer",
                StartedAt = DateTime.UtcNow.AddDays(-1),
                CreatedByUserId = memberUserId,
                UpdatedByUserId = memberUserId,
                Roles =
                [
                    new OperationalProjectMemberRole
                    {
                        RoleCode = ProjectTeamRoleCode.Observer,
                        Scope = ProjectRoleScope.Project,
                        StartedAt = DateTime.UtcNow.AddDays(-1),
                    },
                ],
            });
            await db.SaveChangesAsync();
        });

        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        var list = await ReadJsonAsync(await Client.GetAsync("/api/operational-projects"));
        var detail = await Client.GetAsync($"/api/operational-projects/{projectId}");
        var timeline = await Client.GetAsync($"/api/operational-projects/{projectId}/timeline");
        var update = await Client.PutAsJsonAsync($"/api/operational-projects/{projectId}", new
        {
            name = project.GetProperty("name").GetString(),
            customerId,
            projectManagerUserId = project.GetProperty("projectManagerUserId").GetInt32(),
            status = "Planning",
            rowVersion = project.GetProperty("rowVersion").GetString(),
        });
        var impact = await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact");
        using var deleteRequest = new HttpRequestMessage(
            HttpMethod.Delete,
            $"/api/operational-projects/{projectId}")
        {
            Content = JsonContent.Create(new
            {
                planToken = new string('a', 64),
                confirmation = project.GetProperty("code").GetString(),
                rowVersion = project.GetProperty("rowVersion").GetString(),
            }),
        };
        deleteRequest.Headers.IfMatch.ParseAdd($"\"{project.GetProperty("rowVersion").GetString()}\"");
        var delete = await Client.SendAsync(deleteRequest);

        list.GetProperty("items").EnumerateArray()
            .Should().Contain(item => item.GetProperty("id").GetInt32() == projectId);
        detail.StatusCode.Should().Be(HttpStatusCode.OK);
        timeline.StatusCode.Should().Be(HttpStatusCode.OK);
        update.StatusCode.Should().Be(HttpStatusCode.NotFound);
        // Deleting needs its own permission, so a member without it is refused before any record is looked up.
        impact.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        delete.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.OperationalProjects.AnyAsync(item => item.Id == projectId)))
            .Should().BeTrue();
    }

    [Fact]
    public async Task Delete_WhenImpactChanged_ReturnsConflictAndPreservesProject()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var create = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Stale plan {Guid.NewGuid():N}",
            customerId,
        });
        create.EnsureSuccessStatusCode();
        var project = await ReadJsonAsync(create);
        var projectId = project.GetProperty("id").GetInt32();
        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
        await WithDbAsync(async db =>
        {
            db.Contracts.Add(new Contract
            {
                ContractNumber = $"HD-STALE-{Guid.NewGuid():N}",
                CustomerId = customerId,
                OperationalProjectId = projectId,
            });
            await db.SaveChangesAsync();
        });

        var delete = await ConfirmDeleteAsync(projectId, project, impact);

        delete.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await WithDbAsync(db => db.OperationalProjects.AnyAsync(item => item.Id == projectId)))
            .Should().BeTrue();
    }

    [Fact]
    public async Task Delete_WithNestedDesignManagedFile_DeletesTheFileWithTheProject()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var create = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Nested design cleanup {Guid.NewGuid():N}",
            customerId,
        });
        create.EnsureSuccessStatusCode();
        var project = await ReadJsonAsync(create);
        var projectId = project.GetProperty("id").GetInt32();
        var managedPath = $"/files/business-documents/basic-design/{Guid.NewGuid():N}.pdf";
        string fullPath;
        using (var scope = Factory.Services.CreateScope())
        {
            var environment = scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>();
            fullPath = Path.Combine(environment.ContentRootPath, "wwwroot",
                managedPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllTextAsync(fullPath, "nested design file");
        var designProjectId = await WithDbAsync<int>(async db =>
        {
            var designProject = new DesignProject
            {
                ProjectCode = $"DP-{Guid.NewGuid():N}"[..20],
                Name = "Nested cleanup design",
                CustomerId = customerId,
                OperationalProjectId = projectId,
            };
            db.DesignProjects.Add(designProject);
            await db.SaveChangesAsync();
            db.BasicDesignDocs.Add(new BasicDesignDoc
            {
                DesignProjectId = designProject.Id,
                DocumentCode = $"BD-{Guid.NewGuid():N}"[..24],
                Title = "Nested managed file",
                DisciplineCode = "ARCH",
                FilePath = managedPath,
            });
            await db.SaveChangesAsync();
            return designProject.Id;
        });
        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));

        var delete = await ConfirmDeleteAsync(projectId, project, impact);

        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "hardDelete.managedExternalItems" &&
            item.GetProperty("action").GetString() == "Delete");
        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        File.Exists(fullPath).Should().BeFalse();
        (await WithDbAsync(db => db.DesignProjects.AnyAsync(item => item.Id == designProjectId)))
            .Should().BeFalse();
        (await WithDbAsync(db => db.OperationalProjects.AnyAsync(item => item.Id == projectId)))
            .Should().BeFalse();
    }

    [Fact]
    public async Task Delete_WhenPendingDocumentAppearsAfterPreview_ReturnsConflictAndPreservesProject()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var create = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Stale blocker {Guid.NewGuid():N}",
            customerId,
        });
        create.EnsureSuccessStatusCode();
        var project = await ReadJsonAsync(create);
        var projectId = project.GetProperty("id").GetInt32();
        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
        await WithDbAsync(async db =>
        {
            db.ProjectDocuments.Add(new ProjectDocument
            {
                OperationalProjectId = projectId,
                LocalPath = $"/files/project-documents/{Guid.NewGuid():N}.pdf",
                OriginalFileName = "new-blocker.pdf",
                Sha256 = new string('a', 64),
                SyncStatus = ProjectDocumentSyncStatus.Pending,
            });
            await db.SaveChangesAsync();
        });

        var delete = await ConfirmDeleteAsync(projectId, project, impact);

        delete.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await WithDbAsync(db => db.OperationalProjects.AnyAsync(item => item.Id == projectId)))
            .Should().BeTrue();
    }

    [Fact]
    public async Task DeletionImpact_WithPendingDocument_BlocksDelete()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var create = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"File blocker {Guid.NewGuid():N}",
            customerId,
        });
        create.EnsureSuccessStatusCode();
        var project = await ReadJsonAsync(create);
        var projectId = project.GetProperty("id").GetInt32();
        await WithDbAsync(async db =>
        {
            db.ProjectDocuments.Add(new ProjectDocument
            {
                OperationalProjectId = projectId,
                LocalPath = $"/files/{Guid.NewGuid():N}.pdf",
                OriginalFileName = "pending.pdf",
                ContentType = "application/pdf",
                Sha256 = new string('a', 64),
                SyncStatus = ProjectDocumentSyncStatus.Pending,
            });
            await db.SaveChangesAsync();
        });
        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));

        impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "operations.pendingDocuments" &&
            item.GetProperty("action").GetString() == "Block");
        (await ConfirmDeleteAsync(projectId, project, impact)).StatusCode
            .Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.OperationalProjects.AnyAsync(item => item.Id == projectId)))
            .Should().BeTrue();
    }

    [Fact]
    public async Task Delete_WithDriveDeletionDisabled_UnlinksFolderBindingAndPreservesDriveData()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var create = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Unverified Drive folder {Guid.NewGuid():N}",
            customerId,
        });
        create.EnsureSuccessStatusCode();
        var project = await ReadJsonAsync(create);
        var projectId = project.GetProperty("id").GetInt32();
        var externalFolderId = $"drive-folder-{Guid.NewGuid():N}";
        await WithDbAsync(async db =>
        {
            db.ProjectDriveFolders.Add(new ProjectDriveFolder
            {
                OperationalProjectId = projectId,
                Category = ProjectDocumentCategory.DesignConcept,
                DriveFolderId = externalFolderId,
            });
            await db.SaveChangesAsync();
        });

        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));

        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "operations.driveFolders" &&
            item.GetProperty("action").GetString() == "Unlink" &&
            item.GetProperty("count").GetInt32() == 1);
        var delete = await ConfirmDeleteAsync(projectId, project, impact);

        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.ProjectDriveFolders
            .AnyAsync(folder => folder.DriveFolderId == externalFolderId))).Should().BeFalse();
        (await WithDbAsync(db => db.OperationalProjects.AnyAsync(item => item.Id == projectId)))
            .Should().BeFalse();
    }

    [Fact]
    public async Task Delete_WithMaterialAlert_PreviewsAndDeletesAlertHistory()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var create = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Alert deletion {Guid.NewGuid():N}",
            customerId,
        });
        create.EnsureSuccessStatusCode();
        var project = await ReadJsonAsync(create);
        var projectId = project.GetProperty("id").GetInt32();
        var managerId = project.GetProperty("projectManagerUserId").GetInt32();
        var alertId = await WithDbAsync<int>(async db =>
        {
            var now = DateTime.UtcNow;
            var alert = new MaterialAlert
            {
                OperationalProjectId = projectId,
                Code = "MA-0001",
                Type = MaterialAlertType.Shortage,
                Status = MaterialAlertStatus.Resolved,
                Severity = MaterialAlertSeverity.Warning,
                ItemCode = "DELETE-MAT",
                Description = "Deletion dependency",
                Unit = "kg",
                RequiredQuantity = 10m,
                VarianceQuantity = 10m,
                SourceEntityType = "MaterialRequest",
                SourceEntityId = 999,
                AssignedToUserId = managerId,
                DetectedAt = now,
                ResolvedAt = now,
                LastEvaluatedAt = now,
                Events =
                [
                    new MaterialAlertEvent
                    {
                        Type = MaterialAlertEventType.AutoResolved,
                        ToStatus = MaterialAlertStatus.Resolved,
                        ChangedByUserId = managerId,
                        ChangedAt = now,
                    },
                ],
            };
            db.MaterialAlerts.Add(alert);
            await db.SaveChangesAsync();
            return alert.Id;
        });

        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));

        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "operations.materialAlerts" &&
            item.GetProperty("action").GetString() == "Delete" &&
            item.GetProperty("count").GetInt32() == 1);
        (await ConfirmDeleteAsync(projectId, project, impact)).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.MaterialAlerts.AnyAsync(item => item.Id == alertId)))
            .Should().BeFalse();
        (await WithDbAsync(db => db.MaterialAlertEvents.AnyAsync(item => item.MaterialAlertId == alertId)))
            .Should().BeFalse();
    }

    [Fact]
    public async Task Delete_WithStaleRowVersion_ReturnsConflictAndPreservesProject()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var create = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Stale row version {Guid.NewGuid():N}",
            customerId,
        });
        create.EnsureSuccessStatusCode();
        var project = await ReadJsonAsync(create);
        var projectId = project.GetProperty("id").GetInt32();
        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
        var update = await Client.PutAsJsonAsync($"/api/operational-projects/{projectId}", new
        {
            name = $"Updated stale row version {Guid.NewGuid():N}",
            customerId,
            projectManagerUserId = project.GetProperty("projectManagerUserId").GetInt32(),
            status = project.GetProperty("status").GetString(),
            rowVersion = project.GetProperty("rowVersion").GetString(),
        });
        update.EnsureSuccessStatusCode();

        var delete = await ConfirmDeleteAsync(projectId, project, impact);

        delete.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await WithDbAsync(db => db.OperationalProjects.AnyAsync(item => item.Id == projectId)))
            .Should().BeTrue();
    }

    [Fact]
    public async Task Delete_WithoutRowVersion_ReturnsBadRequestAndPreservesProject()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var create = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Missing row version {Guid.NewGuid():N}",
            customerId,
        });
        create.EnsureSuccessStatusCode();
        var project = await ReadJsonAsync(create);
        var projectId = project.GetProperty("id").GetInt32();
        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
        var delete = await Client.SendAsync(new HttpRequestMessage(
            HttpMethod.Delete,
            $"/api/operational-projects/{projectId}")
        {
            Content = JsonContent.Create(new
            {
                planToken = impact.GetProperty("planToken").GetString(),
                confirmation = impact.GetProperty("requiredConfirmation").GetString(),
            }),
        });

        delete.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.OperationalProjects.AnyAsync(item => item.Id == projectId)))
            .Should().BeTrue();
    }

    [Fact]
    public async Task Delete_SampleProject_WritesTombstone()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var project = await WithDbAsync<OperationalProject>(async db =>
        {
            var item = new OperationalProject
            {
                Code = $"PJ-SAMPLE-{Guid.NewGuid():N}"[..40],
                Name = "Sample operational deletion",
                CustomerId = customerId,
            };
            db.OperationalProjects.Add(item);
            await db.SaveChangesAsync();
            return item;
        });
        var response = await Client.GetAsync($"/api/operational-projects/{project.Id}");
        var detail = await ReadJsonAsync(response);
        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{project.Id}/deletion-impact"));

        (await ConfirmDeleteAsync(project.Id, detail, impact)).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.SeededRootDeletions.AnyAsync(item =>
            item.ResourceType == NihomeBackend.Constants.EntityTypes.OperationalProject &&
            item.ResourceKey == project.Code))).Should().BeTrue();
    }

    [Fact]
    public async Task Delete_WithSurveyChildren_PreviewsAndDeletesNestedRecords()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var create = await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Survey child deletion {Guid.NewGuid():N}",
            customerId,
        });
        create.EnsureSuccessStatusCode();
        var project = await ReadJsonAsync(create);
        var projectId = project.GetProperty("id").GetInt32();
        var surveyId = await WithDbAsync<int>(async db =>
        {
            var survey = new Survey
            {
                Code = $"SV-{Guid.NewGuid():N}"[..24],
                Location = "Nested deletion fixture",
                SurveyDate = DateTime.UtcNow,
                OperationalProjectId = projectId,
                DriveFolderId = $"survey-drive-{Guid.NewGuid():N}",
                DriveFolderLink = "https://drive.google.com/drive/folders/test",
            };
            db.Surveys.Add(survey);
            await db.SaveChangesAsync();
            db.SurveyChecklistResults.Add(new SurveyChecklistResult
            {
                SurveyId = survey.Id,
                TemplateCode = "access",
                TemplateTitle = "Site access",
            });
            db.SurveySiteConditions.Add(new SurveySiteCondition
            {
                SurveyId = survey.Id,
                Code = "right-of-way",
                Category = SurveySiteConditionCategory.RightOfWay,
                Status = SurveySiteConditionStatus.Available,
            });
            await db.SaveChangesAsync();
            return survey.Id;
        });
        // An active survey keeps its project; only an archived one goes with it (002-crm-sales FR-052).
        var blocked = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
        blocked.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        blocked.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "operations.activeSurveys" &&
            item.GetProperty("action").GetString() == "Block");
        (await Client.PostAsJsonAsync($"/api/surveys/{surveyId}/archive", new { reason = "Đóng dự án" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var impact = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));

        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "operations.surveyChecklistResults" &&
            item.GetProperty("count").GetInt32() == 1);
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "operations.surveySiteConditions" &&
            item.GetProperty("count").GetInt32() == 1);
        // Drive files are not deleted with the web record by default, so the survey folder stays on Drive.
        var folderItem = impact.GetProperty("items").EnumerateArray().Single(item =>
            item.GetProperty("key").GetString() == "operations.surveyDriveFolders");
        folderItem.GetProperty("action").GetString().Should().Be("Unlink");
        folderItem.GetProperty("count").GetInt32().Should().Be(1);
        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        (await ConfirmDeleteAsync(projectId, project, impact)).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.Surveys.AnyAsync(item => item.Id == surveyId))).Should().BeFalse();
        (await WithDbAsync(db => db.SurveyChecklistResults.AnyAsync(item => item.SurveyId == surveyId)))
            .Should().BeFalse();
        (await WithDbAsync(db => db.SurveySiteConditions.AnyAsync(item => item.SurveyId == surveyId)))
            .Should().BeFalse();
        var audited = await WithDbAsync(db => db.AuditLogs.AsNoTracking()
            .SingleAsync(item => item.Action == "survey.delete" && item.ResourceId == surveyId.ToString()));
        audited.OldValueJson.Should().Contain("ArchiveReason").And.Contain("ArchivedAt");
    }

    [Fact]
    public async Task Timeline_AggregatesContractsAndRepeatedReadIsStable()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var customerId = await CreateCustomerAsync();
        var projectId = await WithDbAsync(async db =>
        {
            var managerId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.SuperAdminPhone)
                .Select(user => user.Id)
                .SingleAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-TL-{Guid.NewGuid():N}"[..20],
                Name = "Timeline aggregation",
                CustomerId = customerId,
                ProjectManagerUserId = managerId,
                CreatedByUserId = managerId,
                UpdatedByUserId = managerId,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            var contracts = new[]
            {
                new Contract
                {
                    ContractNumber = $"HD-TL-A-{Guid.NewGuid():N}"[..24],
                    CustomerId = customerId,
                    OperationalProjectId = project.Id,
                    Direction = ContractDirection.Upstream,
                    Type = ContractType.Design,
                    Value = 10_000,
                },
                new Contract
                {
                    ContractNumber = $"HD-TL-B-{Guid.NewGuid():N}"[..24],
                    CustomerId = customerId,
                    OperationalProjectId = project.Id,
                    Direction = ContractDirection.Downstream,
                    Type = ContractType.Supply,
                    Value = 20_000,
                },
            };
            db.Contracts.AddRange(contracts);
            await db.SaveChangesAsync();
            var milestones = new[]
            {
                new ContractPaymentMilestone
                {
                    ContractId = contracts[0].Id,
                    Order = 1,
                    Name = "Advance",
                    PercentValue = 20,
                    DueDate = new DateTime(2026, 9, 1),
                },
                new ContractPaymentMilestone
                {
                    ContractId = contracts[1].Id,
                    Order = 1,
                    Name = new string('M', 200),
                    PercentValue = 50,
                    DueDate = new DateTime(2026, 8, 1),
                    Status = PaymentMilestoneStatus.Paid,
                    ActualPaymentDate = new DateTime(2026, 8, 30),
                    Note = new string('N', 500),
                },
            };
            db.ContractPaymentMilestones.AddRange(milestones);
            db.ContractAppendices.Add(new ContractAppendix
            {
                ContractId = contracts[0].Id,
                VoNumber = 1,
                Title = "Approved scope increase",
                Reason = "Additional work",
                ValueDelta = 1_000,
                Status = ContractAppendixStatus.Approved,
            });
            await db.SaveChangesAsync();
            return project.Id;
        });

        var projectResponse = await Client.GetAsync($"/api/operational-projects/{projectId}");
        var first = await Client.GetAsync($"/api/operational-projects/{projectId}/timeline");
        var second = await Client.GetAsync($"/api/operational-projects/{projectId}/timeline");

        projectResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var project = await ReadJsonAsync(projectResponse);
        var summary = project.GetProperty("contractSummary");
        summary.GetProperty("activeContractCount").GetInt32().Should().Be(2);
        summary.GetProperty("upstreamContractCount").GetInt32().Should().Be(1);
        summary.GetProperty("upstreamCurrentValue").GetDecimal().Should().Be(11_000);
        summary.GetProperty("downstreamContractCount").GetInt32().Should().Be(1);
        summary.GetProperty("downstreamCurrentValue").GetDecimal().Should().Be(20_000);
        summary.GetProperty("scheduledPaymentAmount").GetDecimal().Should().Be(12_000);
        summary.GetProperty("paidPaymentAmount").GetDecimal().Should().Be(10_000);
        summary.GetProperty("paymentProgressPercent").GetDecimal().Should().Be(83.33m);
        var projectContracts = project.GetProperty("contracts").EnumerateArray().ToList();
        projectContracts.Should().HaveCount(2);
        projectContracts.Single(item => item.GetProperty("direction").GetString() == "Upstream")
            .GetProperty("currentValue").GetDecimal().Should().Be(11_000);
        projectContracts.Single(item => item.GetProperty("direction").GetString() == "Downstream")
            .GetProperty("paymentProgressPercent").GetDecimal().Should().Be(50);

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        var items = (await ReadJsonAsync(first)).EnumerateArray().ToList();
        items.Should().HaveCount(2);
        items[0].GetProperty("status").GetString().Should().Be("Paid");
        items[0].GetProperty("contractNumber").GetString().Should().StartWith("HD-TL-B-");
        items[0].GetProperty("plannedDate").GetDateTime().Should().Be(new DateTime(2026, 8, 1));
        items[0].GetProperty("actualDate").GetDateTime().Should().Be(new DateTime(2026, 8, 30));
        items[1].GetProperty("actualDate").ValueKind.Should().Be(JsonValueKind.Null);
        items[0].GetProperty("source").GetString().Should().Be("ContractPaymentMilestone");
        items[0].GetProperty("name").GetString().Should().HaveLength(200);
        items[0].GetProperty("note").GetString().Should().HaveLength(500);
        (await second.Content.ReadAsStringAsync()).Should().Be(await first.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("BGD", true, true)]
    [InlineData("PROCUREMENT", false, true)]
    [InlineData("PM", false, false)]
    public async Task Detail_ChecksOpportunityAndQuoteAccessSeparately(string actor, bool opportunities, bool quotes)
    {
        var customerId = await CreateCustomerAsync();
        var projectId = await WithDbAsync(async db =>
        {
            var userId = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[actor])
                .Select(user => user.Id).SingleAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-{Guid.NewGuid():N}"[..15],
                Name = "Project with a quote",
                CustomerId = customerId,
                CreatedByUserId = userId,
            };
            db.Quotes.Add(new Quote
            {
                Code = $"QT-{Guid.NewGuid():N}"[..15],
                OperationalProject = project,
                GrandTotal = 2500m,
                CustomerId = customerId,
                Opportunity = new Opportunity
                {
                    Name = "Project opportunity",
                    CustomerId = customerId,
                    OperationalProject = project,
                    EstimatedValue = 3000m,
                },
            });
            await db.SaveChangesAsync();
            return project.Id;
        });

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, actor));
        var response = await Client.GetAsync($"/api/operational-projects/{projectId}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var detail = await ReadJsonAsync(response);
        detail.GetProperty("opportunityCount").GetInt32().Should().Be(1);
        detail.GetProperty("quoteCount").GetInt32().Should().Be(1);
        detail.GetProperty("opportunities").GetArrayLength().Should().Be(opportunities ? 1 : 0);
        detail.GetProperty("quotes").GetArrayLength().Should().Be(quotes ? 1 : 0);
        if (opportunities)
            detail.GetProperty("opportunities")[0].GetProperty("estimatedValue").GetDecimal().Should().Be(3000m);
        if (quotes) detail.GetProperty("quotes")[0].GetProperty("grandTotal").GetDecimal().Should().Be(2500m);
    }

    // 001 FR-102: opening a project does not open its contracts.
    [Fact]
    public async Task DetailAndTimeline_ShowContractsOnlyWithTheContractViewPermission()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        var pmId = UserIdOf(Client);
        var tag = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var customerId = await CreateCustomerAsync();
        var projectId = await WithDbAsync(async db =>
        {
            var architectId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["ARCHITECT"])
                .Select(user => user.Id)
                .SingleAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-{tag}",
                Name = "Nhà xưởng có hợp đồng hai chiều",
                CustomerId = customerId,
                ProjectManagerUserId = pmId,
                CreatedByUserId = pmId,
                UpdatedByUserId = pmId,
            };
            project.TeamMembers.Add(new OperationalProjectMember
            {
                UserId = architectId,
                Position = "Kiến trúc sư",
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = pmId,
                UpdatedByUserId = pmId,
            });
            var sale = new Contract
            {
                ContractNumber = $"HD-B-{tag}",
                CustomerId = customerId,
                OperationalProject = project,
                Direction = ContractDirection.Upstream,
                Status = ContractStatus.Signed,
                StartDate = new DateTime(2026, 9, 1),
                Value = 10_000,
            };
            db.Contracts.AddRange(sale, new Contract
            {
                ContractNumber = $"HD-M-{tag}",
                CustomerId = customerId,
                OperationalProject = project,
                Direction = ContractDirection.Downstream,
                Type = ContractType.Supply,
                Value = 4_000,
            });
            db.ContractPaymentMilestones.Add(new ContractPaymentMilestone
            {
                Contract = sale,
                Order = 1,
                Name = "Tạm ứng",
                PercentValue = 20,
            });
            await db.SaveChangesAsync();
            return project.Id;
        });
        var detailUrl = $"/api/operational-projects/{projectId}";

        var managed = await ReadJsonAsync(await Client.GetAsync(detailUrl));
        var ledger = await ReadJsonAsync(await Client.GetAsync($"/api/contracts?operationalProjectId={projectId}"));

        static IEnumerable<int> Ids(JsonElement rows) =>
            rows.EnumerateArray().Select(row => row.GetProperty("id").GetInt32());
        Ids(managed.GetProperty("contracts")).Should().HaveCount(2)
            .And.BeEquivalentTo(Ids(ledger.GetProperty("items")));
        (await ReadJsonAsync(await Client.GetAsync($"{detailUrl}/timeline"))).GetArrayLength().Should().Be(1);

        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ARCHITECT"));
        var response = await Client.GetAsync(detailUrl);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var detail = await ReadJsonAsync(response);
        detail.GetProperty("contracts").GetArrayLength().Should().Be(0);
        detail.GetProperty("contractCount").GetInt32().Should().Be(2);
        var summary = detail.GetProperty("contractSummary");
        summary.GetProperty("upstreamCurrentValue").GetDecimal().Should().Be(0);
        summary.GetProperty("downstreamCurrentValue").GetDecimal().Should().Be(0);
        summary.GetProperty("scheduledPaymentAmount").GetDecimal().Should().Be(0);
        // The project's own facts that come from the contracts stay correct.
        detail.GetProperty("codeLocked").GetBoolean().Should().BeTrue();
        detail.GetProperty("startFromContracts").GetBoolean().Should().BeTrue();
        (await ReadJsonAsync(await Client.GetAsync($"{detailUrl}/timeline"))).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Timeline_ProjectOutsideCallerScope_IsNotFound()
    {
        var customerId = await CreateCustomerAsync();
        var projectId = await WithDbAsync(async db =>
        {
            var ownerId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.SuperAdminPhone)
                .Select(user => user.Id)
                .SingleAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-SCOPE-{Guid.NewGuid():N}"[..24],
                Name = "Restricted timeline",
                CustomerId = customerId,
                ProjectManagerUserId = ownerId,
                CreatedByUserId = ownerId,
                UpdatedByUserId = ownerId,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            return project.Id;
        });
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));

        var response = await Client.GetAsync($"/api/operational-projects/{projectId}/timeline");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Timeline_UnknownProject_IsNotFound()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));

        var response = await Client.GetAsync("/api/operational-projects/2147483647/timeline");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // 001 FR-100: the refusal names the open records the caller may read and only counts the rest.
    [Theory]
    [InlineData(OperationalProjectStatus.Planning)]
    [InlineData(OperationalProjectStatus.Active)]
    [InlineData(OperationalProjectStatus.OnHold)]
    public async Task Cancel_WithOpenRecords_NamesWhatTheCallerMayReadAndCountsTheRest(OperationalProjectStatus status)
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        var records = await SeedOpenRecordsAsync(status, UserIdOf(Client));

        var response = await CancelAsync(records.ProjectId);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = await ReadJsonAsync(response);
        error.GetProperty("code").GetString().Should().Be("PROJECT_CANCEL_BLOCKED");
        var parameters = error.GetProperty("params");
        parameters.GetProperty("contracts").GetProperty("cancellable")[0].GetString().Should().Be(records.ContractNumber);
        parameters.GetProperty("materialRequests").GetProperty("visible")[0].GetString().Should().Be(records.RequestCode);
        parameters.GetProperty("variationOrders").GetProperty("visible")[0].GetString()
            .Should().Be(VariationOrderService.Code(1));
        // A project manager holds no payment view right: the payment is counted, never named.
        parameters.GetProperty("paymentRequests").GetProperty("hiddenCount").GetInt32().Should().Be(1);
        parameters.GetProperty("paymentRequests").GetProperty("toReject").GetArrayLength().Should().Be(0);
        error.GetProperty("message").GetString().Should().NotContain(records.PaymentCode);
        (await WithDbAsync(db => db.OperationalProjects.Where(x => x.Id == records.ProjectId)
            .Select(x => x.Status).SingleAsync())).Should().Be(status);
    }

    [Fact]
    public async Task Cancel_WithNothingOpen_SavesTheReasonInTheProjectHistory()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        var pmId = UserIdOf(Client);
        // The PM does not create projects, so the fixture is made by an administrator.
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var created = await ReadJsonAsync(await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = pmId,
            name = $"Nhà kho dừng đầu tư {Guid.NewGuid():N}",
            customerId = await CreateCustomerAsync(),
        }));
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        var id = created.GetProperty("id").GetInt32();

        var response = await CancelAsync(id);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var entry = await WithDbAsync(db => db.OperationalProjectTeamHistory.SingleAsync(x =>
            x.OperationalProjectId == id && x.Action == ProjectHistoryAction.Cancelled));
        entry.ChangedByUserId.Should().Be(pmId);
        entry.SnapshotJson.Should().Contain("Planning").And.Contain("Cancelled");
    }

    // 001 FR-101: a cancelled project takes no new record; an open one can still be ended.
    [Theory]
    [InlineData(OperationalProjectStatus.Cancelled, HttpStatusCode.OK)]
    [InlineData(OperationalProjectStatus.Completed, HttpStatusCode.BadRequest)]
    public async Task ClosedProject_RefusesNewMaterialRequests_AndOnlyCancelledAllowsCleanup(
        OperationalProjectStatus status, HttpStatusCode cleanupStatus)
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        var pmId = UserIdOf(Client);
        var records = await SeedOpenRecordsAsync(status, pmId);
        var requests = $"/api/operational-projects/{records.ProjectId}/procurement/material-requests";

        var created = await SendWithKeyAsync(requests, new
        {
            responsibleSiteUserId = pmId,
            assignedProcurementUserId = pmId,
            requiredAt = DateTime.UtcNow.AddDays(30),
            lines = new[] { new { projectBoqLineId = 1, requestedQuantity = 1 } },
        });
        var ended = await SendWithKeyAsync($"{requests}/{records.RequestId}/cancel",
            new { reason = "Dự án đã hủy", rowVersion = records.RequestRowVersion });

        created.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(created)).GetProperty("code").GetString().Should()
            .Be(status == OperationalProjectStatus.Cancelled ? "PROJECT_CANCELLED_RECORD_ACTION" : "PROCUREMENT_PROJECT_CLOSED");
        ended.StatusCode.Should().Be(cleanupStatus, await ended.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CancelledProject_TakesNoNewPaymentRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        var accountantId = UserIdOf(Client);
        var records = await SeedOpenRecordsAsync(OperationalProjectStatus.Cancelled, accountantId);
        var payment = await SendWithKeyAsync("/api/finance/payment-requests", new
        {
            contractId = records.ContractId,
            vendorId = 1,
            supplierInvoiceNumber = "HDVAT-0001",
            invoiceDate = "2026-12-01",
            invoiceAmount = 1_000_000,
            currency = "VND",
            receivedAt = DateTime.UtcNow,
            assignedAccountantUserId = accountantId,
        });

        payment.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(payment)).GetProperty("code").GetString().Should().Be("PROJECT_CANCELLED_RECORD_ACTION");
    }

    [Theory]
    [InlineData("explicit")]
    [InlineData("quote")]
    [InlineData("opportunity")]
    [InlineData("customer")]
    public async Task CancelledProject_TakesNoNewContract(string link)
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));
        var customerId = await CreateCustomerAsync("Cancelled project contract");
        var created = await ReadJsonAsync(await Client.PostAsJsonAsync("/api/operational-projects", new
        {
            projectManagerUserId = UserIdOf(Client),
            name = $"Nhà xưởng đã hủy {Guid.NewGuid():N}",
            customerId,
        }));
        var projectId = created.GetProperty("id").GetInt32();
        var quoteId = link is "quote" or "opportunity" ? await SeedApprovedQuoteAsync(customerId, projectId) : (int?)null;
        var opportunityId = link == "opportunity"
            ? await WithDbAsync(db => db.Quotes.Where(x => x.Id == quoteId).Select(x => (int?)x.OpportunityId).SingleAsync())
            : null;
        (await CancelAsync(projectId)).EnsureSuccessStatusCode();

        var response = await Client.PostAsJsonAsync("/api/contracts", new
        {
            ownerUserId = UserIdOf(Client),
            customerId,
            operationalProjectId = link == "explicit" ? projectId : (int?)null,
            quoteId = link == "quote" ? quoteId : null,
            opportunityId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = "Draft",
            value = 1000,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("PROJECT_CANCELLED_CONTRACT");
        (await WithDbAsync(db => db.Contracts.AnyAsync(x => x.OperationalProjectId == projectId))).Should().BeFalse();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ContractEdit_RefusesMovingToACancelledProject_AndAllowsKeepingTheLink(bool keep, bool viaQuote)
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));
        var sellerId = UserIdOf(Client);
        var customerId = await CreateCustomerAsync("Khách hàng của hợp đồng đang sửa");
        var (contractId, sourceId, targetId, version) = await WithDbAsync(async db =>
        {
            var tag = Guid.NewGuid().ToString("N")[..8];
            var target = new OperationalProject
            {
                Code = $"PJ-HUY-{tag}",
                Name = "Nhà kho đã hủy",
                CustomerId = customerId,
                ProjectManagerUserId = sellerId,
                Status = OperationalProjectStatus.Cancelled,
            };
            var source = new OperationalProject
            {
                Code = $"PJ-MOI-{tag}",
                Name = "Nhà kho đang thi công",
                CustomerId = customerId,
                ProjectManagerUserId = sellerId,
                Status = OperationalProjectStatus.Active,
            };
            var contract = new Contract
            {
                ContractNumber = $"HD-{tag}",
                CustomerId = customerId,
                OwnerUserId = sellerId,
                OperationalProject = keep ? target : source,
                Type = ContractType.DesignAndBuild,
                Value = 1000,
            };
            db.AddRange(source, target, contract);
            await db.SaveChangesAsync();
            return (contract.Id, source.Id, target.Id, CrmConcurrency.Encode(contract.RowVersion));
        });
        var quoteId = viaQuote ? await SeedApprovedQuoteAsync(customerId, targetId) : (int?)null;

        using var response = await Client.PutAsJsonAsync($"/api/contracts/{contractId}", new
        {
            customerId,
            operationalProjectId = viaQuote ? (int?)null : targetId,
            quoteId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = "Draft",
            value = 1000,
            note = "Cập nhật ghi chú",
            rowVersion = version,
        });

        response.StatusCode.Should().Be(keep ? HttpStatusCode.OK : HttpStatusCode.BadRequest,
            await response.Content.ReadAsStringAsync());
        if (!keep)
            (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("PROJECT_CANCELLED_CONTRACT");
        var saved = await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(x => x.Id == contractId));
        saved.OperationalProjectId.Should().Be(keep ? targetId : sourceId);
        saved.Note.Should().Be(keep ? "Cập nhật ghi chú" : null);
    }

    private sealed record OpenRecords(int ProjectId, int ContractId, string ContractNumber, int RequestId,
        string RequestCode, string RequestRowVersion, string PaymentCode);

    /// <summary>One contract, material request, payment request and variation order, all still being worked on.</summary>
    private Task<OpenRecords> SeedOpenRecordsAsync(OperationalProjectStatus status, int managerUserId) =>
        WithDbAsync(async db =>
        {
            var tag = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
            var customer = new Customer { Name = $"Chủ đầu tư {tag}", SourceCode = "referral" };
            var project = new OperationalProject
            {
                Code = $"PJ-{tag}",
                Name = "Nhà xưởng còn hồ sơ dở dang",
                Customer = customer,
                ProjectManagerUserId = managerUserId,
                Status = status,
            };
            var contract = new Contract
            {
                ContractNumber = $"HD-{tag}",
                Customer = customer,
                OperationalProject = project,
                Direction = ContractDirection.Downstream,
                Status = ContractStatus.Signed,
            };
            var request = new MaterialRequest
            {
                Code = $"MR-{tag}",
                OperationalProject = project,
                Status = MaterialRequestStatus.Submitted,
                SiteRequesterUserId = managerUserId,
                ResponsibleSiteUserId = managerUserId,
                AssignedProcurementUserId = managerUserId,
                RequiredAt = DateTime.UtcNow.AddDays(30),
            };
            var payment = new PaymentRequest
            {
                Code = $"TT-{tag}",
                Contract = contract,
                Status = PaymentRequestStatus.ReadyForApproval,
            };
            db.AddRange(request, payment, new VariationOrder
            {
                OperationalProject = project,
                Contract = contract,
                Number = 1,
                Title = "Đổi vật liệu mái",
                Reason = "Chủ đầu tư yêu cầu",
                Status = VariationOrderStatus.Submitted,
            });
            await db.SaveChangesAsync();
            return new OpenRecords(project.Id, contract.Id, contract.ContractNumber, request.Id, request.Code,
                Convert.ToBase64String(request.RowVersion), payment.Code);
        });

    private async Task<HttpResponseMessage> CancelAsync(int projectId)
    {
        var current = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}"));
        return await Client.PutAsJsonAsync($"/api/operational-projects/{projectId}", new
        {
            name = current.GetProperty("name").GetString(),
            customerId = current.GetProperty("customerId").GetInt32(),
            projectManagerUserId = current.GetProperty("projectManagerUserId").GetInt32(),
            status = "Cancelled",
            reason = "Chủ đầu tư dừng dự án",
            rowVersion = current.GetProperty("rowVersion").GetString(),
        });
    }

    private async Task<HttpResponseMessage> SendWithKeyAsync(string url, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private Task<int> CreateCustomerAsync(string name = "Operational project customer")
    {
        return WithDbAsync(async db =>
        {
            var customer = new Customer
            {
                Name = $"{name} {Guid.NewGuid():N}",
                Type = CustomerType.Company,
                SourceCode = "referral",
            };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            return customer.Id;
        });
    }

    private async Task<HttpResponseMessage> ConfirmDeleteAsync(
        int projectId,
        JsonElement project,
        JsonElement impact)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Delete,
            $"/api/operational-projects/{projectId}")
        {
            Content = JsonContent.Create(new
            {
                planToken = impact.GetProperty("planToken").GetString(),
                confirmation = impact.GetProperty("requiredConfirmation").GetString(),
                rowVersion = project.GetProperty("rowVersion").GetString(),
            }),
        };
        request.Headers.IfMatch.ParseAdd(
            $"\"{project.GetProperty("rowVersion").GetString()}\"");
        return await Client.SendAsync(request);
    }
}
