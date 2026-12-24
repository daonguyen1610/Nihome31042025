using System.Text;
using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

public class HandoverRecordsControllerTests : IntegrationTestBase
{
    public HandoverRecordsControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task List_WithoutAuth_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/handover-records"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsSale_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));

        (await Client.GetAsync("/api/handover-records"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateListAndDetail_AsDesign_EnforceProjectScope()
    {
        var designUserId = await UserIdForRoleAsync("ARCHITECT");
        var pmUserId = await UserIdForRoleAsync("PM");
        var assignedProjectId = await CreateProjectAsync(designLeadUserId: designUserId, teamMemberUserId: designUserId);
        var outOfScopeProjectId = await CreateProjectAsync(projectManagerUserId: pmUserId);
        var assignedTitle = $"Design handover {Guid.NewGuid():N}";

        await AuthenticateAsAsync("SUPER_ADMIN");
        var outOfScope = await CreateHandoverAsync(outOfScopeProjectId, pmUserId,
            $"Out of scope {Guid.NewGuid():N}");

        await AuthenticateAsAsync("ARCHITECT");
        var create = await Client.PostAsJsonAsync("/api/handover-records", new
        {
            designProjectId = assignedProjectId,
            title = assignedTitle,
            plannedHandoverDate = "2026-09-15",
            responsibleUserId = designUserId,
            checklistItems = new[] { new { name = "Site walk", isCompleted = false } },
            documents = Array.Empty<string>(),
            signatories = Array.Empty<string>(),
        });

        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await ReadJsonAsync(create);
        var createdId = created.GetProperty("id").GetInt32();
        created.GetProperty("handoverCode").GetString().Should().StartWith("HO-");
        created.GetProperty("designProjectId").GetInt32().Should().Be(assignedProjectId);
        created.GetProperty("status").GetString().Should().Be("Draft");

        var list = await Client.GetAsync("/api/handover-records?pageSize=200");
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var listBody = await ReadJsonAsync(list);
        var visibleIds = listBody.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetInt32()).ToList();
        visibleIds.Should().Contain(createdId).And.NotContain(outOfScope.GetProperty("id").GetInt32());

        var detail = await Client.GetAsync($"/api/handover-records/{createdId}");
        detail.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(detail)).GetProperty("title").GetString().Should().Be(assignedTitle);
        (await Client.GetAsync($"/api/handover-records/{outOfScope.GetProperty("id").GetInt32()}"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Complete_AsDesign_IsForbidden_ButAsPmSucceedsWhenReady()
    {
        var pmUserId = await UserIdForRoleAsync("PM");
        var projectId = await CreateProjectAsync(projectManagerUserId: pmUserId);

        await AuthenticateAsAsync("SUPER_ADMIN");
        var created = await CreateHandoverAsync(projectId, pmUserId,
            $"Ready handover {Guid.NewGuid():N}", commissioningCompleted: true,
            checklistCompleted: true, includeSignatory: true);
        var handoverId = created.GetProperty("id").GetInt32();
        await SeedCanonicalReadinessAsync(projectId, pmUserId);

        var ready = await Client.PostAsJsonAsync($"/api/handover-records/{handoverId}/status", new
        {
            status = "ReadyForHandover",
        });
        ready.EnsureSuccessStatusCode();

        await AuthenticateAsAsync("ARCHITECT");
        (await Client.PostAsJsonAsync($"/api/handover-records/{handoverId}/complete", new
        {
            status = "HandedOver",
        })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthenticateAsAsync("PM");
        var complete = await Client.PostAsJsonAsync($"/api/handover-records/{handoverId}/complete", new
        {
            status = "HandedOver",
            note = "Client accepted the handover.",
        });

        complete.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(complete);
        body.GetProperty("status").GetString().Should().Be("HandedOver");
        body.GetProperty("actualHandoverDate").GetString().Should().NotBeNullOrWhiteSpace();
        body.GetProperty("readiness").GetProperty("isReady").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Archive_HandedOver_IsLocked_AndAPurgedCancelledRecordTakesItsHistory()
    {
        var pmUserId = await UserIdForRoleAsync("PM");
        var projectId = await CreateProjectAsync(projectManagerUserId: pmUserId);
        await AuthenticateAsAsync("SUPER_ADMIN");
        var created = await CreateHandoverAsync(projectId, pmUserId,
            $"Delete handover {Guid.NewGuid():N}", commissioningCompleted: true,
            checklistCompleted: true, includeSignatory: true);
        var handoverId = created.GetProperty("id").GetInt32();
        await SeedCanonicalReadinessAsync(projectId, pmUserId);
        (await Client.PostAsJsonAsync($"/api/handover-records/{handoverId}/status", new
        {
            status = "ReadyForHandover",
        })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/handover-records/{handoverId}/complete", new
        {
            status = "HandedOver",
        })).EnsureSuccessStatusCode();

        // Owner decision 2026-12-08: a handed-over record is evidence and cannot be taken off the list.
        var locked = await Client.PostAsJsonAsync($"/api/handover-records/{handoverId}/archive", new { reason = "Lập nhầm" });
        locked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(locked)).GetProperty("code").GetString().Should().Be("CONSTRUCTION_RECORD_LOCKED");
        (await Client.PostAsJsonAsync($"/api/handover-records/{handoverId}/status", new
        {
            status = "Reopened",
            note = "Client found a defect.",
        })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/handover-records/{handoverId}/status", new
        {
            status = "Cancelled",
            note = "Handover replaced.",
        })).EnsureSuccessStatusCode();

        (await Client.PostAsJsonAsync($"/api/handover-records/{handoverId}/archive", new { reason = "Lập nhầm" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Client.GetStringAsync("/api/handover-records?pageSize=200&archived=true"))
            .Should().Contain($"\"id\":{handoverId},");
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/handover-records/{handoverId}/deletion-impact"));
        using var purge = new HttpRequestMessage(HttpMethod.Delete, $"/api/handover-records/{handoverId}")
        {
            Content = JsonContent.Create(new
            {
                planToken = impact.GetProperty("planToken").GetString(),
                confirmation = impact.GetProperty("requiredConfirmation").GetString(),
            }),
        };
        (await Client.SendAsync(purge)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Client.GetAsync($"/api/handover-records/{handoverId}"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await WithDbAsync(db => db.HandoverStatusHistory
            .AnyAsync(history => history.HandoverRecordId == handoverId))).Should().BeFalse();
        (await WithDbAsync(db => db.DesignProjects.AnyAsync(project => project.Id == projectId))).Should().BeTrue();
        (await WithDbAsync(db => db.Users.AnyAsync(user => user.Id == pmUserId))).Should().BeTrue();
    }

    [Fact]
    public async Task ReadyForHandover_WhenCommissioningMissing_ReturnsBadRequest()
    {
        var responsibleUserId = await UserIdForRoleAsync("PM");
        var projectId = await CreateProjectAsync(projectManagerUserId: responsibleUserId);
        await AuthenticateAsAsync("SUPER_ADMIN");
        var created = await CreateHandoverAsync(projectId, responsibleUserId,
            $"Incomplete handover {Guid.NewGuid():N}");

        var response = await Client.PostAsJsonAsync(
            $"/api/handover-records/{created.GetProperty("id").GetInt32()}/status", new
            {
                status = "ReadyForHandover",
            });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString()
            .Should().Be("HANDOVER_TRIAL_RUN_REQUIRED");
    }

    [Fact]
    public async Task Complete_AReadyRecordWithoutATrialRunNote_IsRefusedWithItsCode()
    {
        var pmUserId = await UserIdForRoleAsync("PM");
        var projectId = await CreateProjectAsync(projectManagerUserId: pmUserId);
        await AuthenticateAsAsync("SUPER_ADMIN");
        var created = await CreateHandoverAsync(projectId, pmUserId,
            $"No note handover {Guid.NewGuid():N}", commissioningCompleted: true,
            checklistCompleted: true, includeSignatory: true);
        var handoverId = created.GetProperty("id").GetInt32();
        await SeedCanonicalReadinessAsync(projectId, pmUserId);
        await AuthenticateAsAsync("PM");
        (await Client.PostAsJsonAsync($"/api/handover-records/{handoverId}/status", new { status = "ReadyForHandover" }))
            .EnsureSuccessStatusCode();
        // A record sent before the note became required (#742).
        await WithDbAsync(async db =>
        {
            (await db.HandoverRecords.SingleAsync(record => record.Id == handoverId)).CommissioningNotes = null;
            await db.SaveChangesAsync();
        });

        var response = await Client.PostAsJsonAsync($"/api/handover-records/{handoverId}/complete", new { status = "HandedOver" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString()
            .Should().Be("HANDOVER_TRIAL_RUN_NOTE_REQUIRED");
    }

    [Fact]
    public async Task Export_ReturnsUtf8CsvWithExpectedHeadersAndRecord()
    {
        var responsibleUserId = await UserIdForRoleAsync("PM");
        var projectId = await CreateProjectAsync(projectManagerUserId: responsibleUserId);
        var uniqueTerm = $"=1+1 Handover {Guid.NewGuid():N}";
        await AuthenticateAsAsync("SUPER_ADMIN");
        var created = await CreateHandoverAsync(projectId, responsibleUserId, uniqueTerm);

        var response = await Client.GetAsync(
            $"/api/handover-records/export?search={Uri.EscapeDataString(uniqueTerm)}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        response.Content.Headers.ContentType.CharSet.Should().Be("utf-8");
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
        response.Content.Headers.ContentDisposition.FileName.Should().Contain("handover-records-");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        bytes.Should().StartWith(Encoding.UTF8.GetPreamble());
        var csv = Encoding.UTF8.GetString(bytes[Encoding.UTF8.GetPreamble().Length..]);
        csv.Should().StartWith("Code,Project,Design dossier,Title,Planned date,Actual date,Responsible,Status,Ready,Open punch items");
        csv.Should().Contain(created.GetProperty("handoverCode").GetString());
        csv.Should().Contain($"'{uniqueTerm}");
    }

    [Fact]
    public async Task DocumentContent_RequiresPersistedReferenceAndProjectScope()
    {
        var pmUserId = await UserIdForRoleAsync("PM");
        var projectId = await CreateProjectAsync(projectManagerUserId: pmUserId);
        await AuthenticateAsAsync("SUPER_ADMIN");
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes("handover evidence"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "handover.pdf");
        var upload = await Client.PostAsync("/api/business-documents/handover", form);
        upload.EnsureSuccessStatusCode();
        var path = (await ReadJsonAsync(upload)).GetProperty("path").GetString()!;

        var created = await CreateHandoverAsync(
            projectId,
            pmUserId,
            $"Document handover {Guid.NewGuid():N}",
            documents: new[] { path });
        var id = created.GetProperty("id").GetInt32();
        var fileName = Path.GetFileName(path);
        var content = await Client.GetAsync($"/api/handover-records/{id}/documents/{fileName}/content");
        content.StatusCode.Should().Be(HttpStatusCode.OK);
        (await content.Content.ReadAsStringAsync()).Should().Be("handover evidence");

        await AuthenticateAsAsync("ARCHITECT");
        (await Client.GetAsync($"/api/handover-records/{id}/documents/{fileName}/content"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private Task AuthenticateAsAsync(string roleCode) =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, roleCode));

    private async Task<int> UserIdForRoleAsync(string roleCode)
    {
        var phone = roleCode switch
        {
            "SUPER_ADMIN" => TestDataSeeder.SuperAdminPhone,
            _ => TestDataSeeder.BusinessRolePhonesByCode[roleCode],
        };
        return await WithDbAsync(db => db.Users.Where(user => user.PhoneNumber == phone)
            .Select(user => user.Id).SingleAsync());
    }

    private async Task<int> CreateProjectAsync(int? projectManagerUserId = null, int? designLeadUserId = null,
        int? teamMemberUserId = null)
    {
        return await WithDbAsync(async db =>
        {
            var customer = await db.Customers.OrderBy(item => item.Id).FirstOrDefaultAsync();
            if (customer is null)
            {
                customer = new Customer
                {
                    Name = $"Handover customer {Guid.NewGuid():N}",
                    SourceCode = "referral",
                    RelationshipStatus = CustomerRelationshipStatus.InProgress,
                    Type = CustomerType.Company,
                };
                db.Customers.Add(customer);
                await db.SaveChangesAsync();
            }

            var suffix = Guid.NewGuid().ToString("N")[..10];
            var operationalProject = new OperationalProject
            {
                Code = $"HO-OP-{suffix}",
                Name = $"Handover Project {suffix}",
                CustomerId = customer.Id,
                ProjectManagerUserId = projectManagerUserId,
            };
            db.OperationalProjects.Add(operationalProject);
            await db.SaveChangesAsync();
            // Q-16: handover records follow the Project team, not the design dossier's leads.
            if (teamMemberUserId is { } memberId)
            {
                db.OperationalProjectMembers.Add(new OperationalProjectMember
                {
                    OperationalProjectId = operationalProject.Id,
                    UserId = memberId,
                    Position = "Kiến trúc sư",
                    StartedAt = DateTime.UtcNow.AddDays(-1),
                    Roles = { new OperationalProjectMemberRole { RoleCode = ProjectTeamRoleCode.Architect, StartedAt = DateTime.UtcNow.AddDays(-1) } },
                });
                await db.SaveChangesAsync();
            }
            var project = new DesignProject
            {
                OperationalProjectId = operationalProject.Id,
                ProjectCode = $"HO-IT-{suffix}",
                Name = $"Handover integration {suffix}",
                CustomerId = customer.Id,
                ProjectManagerUserId = projectManagerUserId,
                DesignLeadUserId = designLeadUserId,
            };
            db.DesignProjects.Add(project);
            await db.SaveChangesAsync();
            return project.Id;
        });
    }

    private async Task<System.Text.Json.JsonElement> CreateHandoverAsync(
        int projectId,
        int responsibleUserId,
        string title,
        bool commissioningCompleted = false,
        bool checklistCompleted = false,
        bool includeSignatory = false,
        string[]? documents = null)
    {
        var response = await Client.PostAsJsonAsync("/api/handover-records", new
        {
            designProjectId = projectId,
            title,
            plannedHandoverDate = "2026-09-15",
            responsibleUserId,
            commissioningCompleted,
            commissioningNotes = commissioningCompleted ? "Integrated trial run passed." : null,
            checklistItems = new[] { new { name = "Final inspection", isCompleted = checklistCompleted } },
            documents = documents ?? Array.Empty<string>(),
            signatories = includeSignatory ? new[] { "Client representative" } : Array.Empty<string>(),
        });
        response.EnsureSuccessStatusCode();
        return await ReadJsonAsync(response);
    }

    private async Task SeedCanonicalReadinessAsync(int projectId, int actorUserId)
    {
        await WithDbAsync(async db =>
        {
            var suffix = Guid.NewGuid().ToString("N")[..10];
            var operationalProjectId = await db.DesignProjects.Where(dossier => dossier.Id == projectId)
                .Select(dossier => dossier.OperationalProjectId!.Value).SingleAsync();
            db.AcceptanceRecords.Add(new AcceptanceRecord
            {
                OperationalProjectId = operationalProjectId,
                DesignProjectId = projectId,
                AcceptanceCode = $"A-{suffix}",
                Title = "Approved partial acceptance",
                AcceptanceDate = new DateOnly(2026, 9, 10),
                Status = AcceptanceStatus.Approved,
                ApprovedAt = DateTime.UtcNow,
                ApprovedByUserId = actorUserId,
                CreatedByUserId = actorUserId,
                UpdatedByUserId = actorUserId,
            });

            // Get required category IDs from the seeded categories
            var requiredCategoryIds = await db.AsBuiltDocumentCategories
                .Where(c => c.IsRequired && c.IsActive)
                .Select(c => c.Id)
                .ToListAsync();

            db.AsBuiltDocuments.AddRange(requiredCategoryIds.Select((categoryId, index) =>
                new AsBuiltDocument
                {
                    OperationalProjectId = operationalProjectId,
                    DesignProjectId = projectId,
                    DocumentCode = $"AB-{suffix}-{index}",
                    Title = $"Approved Category {categoryId}",
                    CategoryId = categoryId,
                    Status = AsBuiltStatus.Approved,
                    ApprovedAt = DateTime.UtcNow,
                    ApprovedByUserId = actorUserId,
                    CreatedByUserId = actorUserId,
                    UpdatedByUserId = actorUserId,
                }));
            await db.SaveChangesAsync();
        });
    }
}