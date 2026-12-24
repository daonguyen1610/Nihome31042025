using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// Q-16 step 3: acceptance, as-built and handover records belong to the Project. A source design dossier is
/// optional, the Project team sees them, and deleting a dossier unlinks them while deleting the Project deletes them.
/// </summary>
public class AcceptanceHandoverProjectKeyTests : IntegrationTestBase
{
    public AcceptanceHandoverProjectKeyTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Create_ByProject_TakesAnOptionalSourceDossier_AndReadinessCountsEveryDossier()
    {
        var pmId = await UserIdOfAsync("PM");
        var qaqcId = await UserIdOfAsync("SITE_QAQC");
        var architectId = await UserIdOfAsync("ARCHITECT");
        var projectId = await CreateProjectAsync(pmId, constructionOnlyMemberId: qaqcId, memberId: architectId);
        var (dossierA, customerId) = await CreateDossierAsync(pmId, projectId);
        var (dossierB, _) = await CreateDossierAsync(pmId, projectId, customerId);
        var (otherDossier, _) = await CreateDossierAsync(pmId, await CreateProjectAsync(pmId), customerId);

        // The QA/QC engineer records an acceptance on the Project alone.
        await LoginAsync("SITE_QAQC");
        var acceptance = await Client.PostAsJsonAsync("/api/acceptance-records", Acceptance(projectId, null));
        acceptance.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await ReadJsonAsync(acceptance);
        created.GetProperty("acceptanceCode").GetString().Should().Be("A-001");
        created.GetProperty("designProjectId").ValueKind.Should().Be(JsonValueKind.Null);
        created.GetProperty("operationalProjectId").GetInt32().Should().Be(projectId);
        // Joined for construction only, the engineer cannot see the design dossiers.
        await AssertRefusedAsync("/api/acceptance-records", Acceptance(projectId, dossierA), "DESIGN_PROJECT_NOT_VIEWABLE");

        // The architect on the team files an as-built drawing from the second dossier.
        await LoginAsync("ARCHITECT");
        var category = await RequiredCategoryCodeAsync();
        var asBuilt = await Client.PostAsJsonAsync("/api/as-built-documents", new
        {
            operationalProjectId = projectId,
            designProjectId = dossierB,
            title = "Bản vẽ hoàn công kết cấu",
            category,
        });
        asBuilt.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ReadJsonAsync(asBuilt)).GetProperty("documentCode").GetString().Should().Be("AB-001");

        // One handover per Project, whichever dossier it starts from. The PM sees both Projects' dossiers.
        await LoginAsync("PM");
        await AssertRefusedAsync("/api/acceptance-records", Acceptance(projectId, otherDossier), "DESIGN_PROJECT_OTHER_PROJECT");
        var handover = await Client.PostAsJsonAsync("/api/handover-records", Handover(projectId, null, pmId));
        handover.StatusCode.Should().Be(HttpStatusCode.Created);
        var handoverId = (await ReadJsonAsync(handover)).GetProperty("id").GetInt32();
        (await Client.PostAsJsonAsync("/api/handover-records", Handover(null, dossierA, pmId)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.HandoverRecords.CountAsync(item => item.OperationalProjectId == projectId))).Should().Be(1);

        // Approved acceptances of both dossiers and of the Project alone all count towards the handover.
        await WithDbAsync(async db =>
        {
            foreach (var (code, dossier) in new[] { ("A-101", (int?)dossierA), ("A-102", dossierB), ("A-103", null) })
                db.AcceptanceRecords.Add(new AcceptanceRecord
                {
                    OperationalProjectId = projectId,
                    DesignProjectId = dossier,
                    AcceptanceCode = code,
                    Title = $"Nghiệm thu {code}",
                    AcceptanceDate = new DateOnly(2026, 12, 10),
                    Status = AcceptanceStatus.Approved,
                    ApprovedAt = DateTime.UtcNow,
                    CreatedByUserId = qaqcId,
                });
            return await db.SaveChangesAsync();
        });
        var readiness = (await ReadJsonAsync(await Client.GetAsync($"/api/handover-records/{handoverId}"))).GetProperty("readiness");
        readiness.GetProperty("approvedAcceptanceRecords").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task ProjectOutsider_SeesNoCompletionRecords_ButTheHeadOfConstructionReviewsThem()
    {
        var pmId = await UserIdOfAsync("PM");
        var qaqcId = await UserIdOfAsync("SITE_QAQC");
        var projectId = await CreateProjectAsync(pmId, constructionOnlyMemberId: qaqcId);
        var (acceptanceId, asBuiltId, handoverId) = await WithDbAsync(async db =>
        {
            var categoryId = await db.AsBuiltDocumentCategories.Where(item => item.IsActive).Select(item => item.Id).FirstAsync();
            var acceptance = new AcceptanceRecord
            {
                OperationalProjectId = projectId,
                AcceptanceCode = "A-001",
                Title = "Nghiệm thu cốt thép sàn tầng 2",
                AcceptanceDate = new DateOnly(2026, 12, 10),
                Status = AcceptanceStatus.Submitted,
                SubmittedAt = DateTime.UtcNow,
                SubmittedByUserId = qaqcId,
                CreatedByUserId = qaqcId,
            };
            var asBuilt = new AsBuiltDocument
            {
                OperationalProjectId = projectId,
                DocumentCode = "AB-001",
                Title = "Bản vẽ hoàn công cấp nước ngoài đội",
                CategoryId = categoryId,
                Status = AsBuiltStatus.Submitted,
                SubmittedAt = DateTime.UtcNow,
                SubmittedByUserId = qaqcId,
                CreatedByUserId = qaqcId,
            };
            var handover = new HandoverRecord
            {
                OperationalProjectId = projectId,
                HandoverCode = $"HO-{Guid.NewGuid():N}"[..12],
                Title = "Bàn giao nhà xưởng ngoài đội",
                PlannedHandoverDate = new DateOnly(2026, 12, 20),
                ResponsibleUserId = pmId,
                CreatedByUserId = pmId,
            };
            db.AddRange(acceptance, asBuilt, handover);
            await db.SaveChangesAsync();
            return (acceptance.Id, asBuilt.Id, handover.Id);
        });

        // Neither is on this Project's team: nothing is visible and nothing changes. The design
        // manager used to see every Project through construction.acceptance.** (owner decision 2026-12-08).
        foreach (var outsider in new[] { "ARCHITECT", "DESIGN_MANAGER" })
        {
            await LoginAsync(outsider);
            foreach (var (route, id) in new[] { ("acceptance-records", acceptanceId), ("as-built-documents", asBuiltId), ("handover-records", handoverId) })
            {
                (await Client.GetStringAsync($"/api/{route}?pageSize=200")).Should().NotContain($"\"id\":{id},", $"{outsider} {route}");
                (await Client.GetAsync($"/api/{route}/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound, $"{outsider} {route}");
                (await Client.PostAsJsonAsync($"/api/{route}/{id}/archive", new { reason = "Ngoài dự án" })).StatusCode
                    .Should().Be(HttpStatusCode.NotFound, $"{outsider} {route}");
            }
        }
        await LoginAsync("ARCHITECT");
        (await Client.PostAsJsonAsync($"/api/as-built-documents/{asBuiltId}/status", new { status = "Draft" }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetStringAsync("/api/as-built-documents/export")).Should().NotContain("Bản vẽ hoàn công cấp nước ngoài đội");
        (await Client.GetStringAsync("/api/handover-records/export")).Should().NotContain("Bàn giao nhà xưởng ngoài đội");
        (await WithDbAsync(db => db.AsBuiltDocuments.Where(item => item.Id == asBuiltId).Select(item => item.Status).SingleAsync()))
            .Should().Be(AsBuiltStatus.Submitted);
        (await WithDbAsync(db => db.HandoverRecords.CountAsync(item => item.Id == handoverId))).Should().Be(1);

        // The head of Thi công is not on the team either, but reviews every Project
        // (construction.acceptance.view.all) and sees every handover (construction.handover.view.all).
        await LoginAsync("DEPT_HEAD:CONSTRUCTION");
        (await Client.GetAsync($"/api/handover-records/{handoverId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.PostAsJsonAsync($"/api/acceptance-records/{acceptanceId}/approve", new { status = "Approved" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.PostAsJsonAsync($"/api/as-built-documents/{asBuiltId}/approve", new { status = "Approved" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeleteProject_DeletesCompletionRecords_WithOrWithoutADossier()
    {
        var pmId = await UserIdOfAsync("PM");
        var projectId = await CreateProjectAsync(pmId);
        var (dossierId, _) = await CreateDossierAsync(pmId, projectId);
        await WithDbAsync(async db =>
        {
            var categoryId = await db.AsBuiltDocumentCategories.Where(item => item.IsActive).Select(item => item.Id).FirstAsync();
            db.AcceptanceRecords.AddRange(
                new AcceptanceRecord { OperationalProjectId = projectId, DesignProjectId = dossierId, AcceptanceCode = "A-001", Title = "Nghiệm thu móng", AcceptanceDate = new DateOnly(2026, 12, 1) },
                new AcceptanceRecord { OperationalProjectId = projectId, AcceptanceCode = "A-002", Title = "Nghiệm thu chỉ theo Dự án", AcceptanceDate = new DateOnly(2026, 12, 2) });
            db.AsBuiltDocuments.Add(new AsBuiltDocument { OperationalProjectId = projectId, DesignProjectId = dossierId, DocumentCode = "AB-001", Title = "Hoàn công móng", CategoryId = categoryId });
            db.HandoverRecords.Add(new HandoverRecord { OperationalProjectId = projectId, HandoverCode = $"HO-{Guid.NewGuid():N}"[..12], Title = "Bàn giao", PlannedHandoverDate = new DateOnly(2026, 12, 20), ResponsibleUserId = pmId, CreatedByUserId = pmId });
            return await db.SaveChangesAsync();
        });
        await LoginAsync("SUPER_ADMIN");

        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
        foreach (var (key, count) in new[] { ("design.acceptanceRecords", 2), ("design.asBuiltDocuments", 1), ("design.handoverRecords", 1) })
            impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
                item.GetProperty("key").GetString() == key &&
                item.GetProperty("action").GetString() == "Delete" &&
                item.GetProperty("count").GetInt32() == count, key);
        var deleted = await ConfirmProjectDeleteAsync(projectId, impact);
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent, await deleted.Content.ReadAsStringAsync());

        (await WithDbAsync(db => db.AcceptanceRecords.AnyAsync(item => item.OperationalProjectId == projectId))).Should().BeFalse();
        (await WithDbAsync(db => db.AsBuiltDocuments.AnyAsync(item => item.OperationalProjectId == projectId))).Should().BeFalse();
        (await WithDbAsync(db => db.HandoverRecords.AnyAsync(item => item.OperationalProjectId == projectId))).Should().BeFalse();
    }

    [Fact]
    public async Task DeleteProject_DeletesACompletionRecordAndItsFileWithTheProject()
    {
        var projectId = await CreateProjectAsync(await UserIdOfAsync("PM"));
        await LoginAsync("SUPER_ADMIN");
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes("biên bản nghiệm thu"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "bien-ban.pdf");
        var upload = await Client.PostAsync("/api/business-documents/acceptance", form);
        upload.EnsureSuccessStatusCode();
        var path = (await ReadJsonAsync(upload)).GetProperty("path").GetString()!;
        var withFile = await Client.PostAsJsonAsync("/api/acceptance-records", new
        {
            operationalProjectId = projectId,
            title = "Nghiệm thu có biên bản",
            acceptanceDate = "2026-12-03",
            documents = JsonSerializer.Serialize(new[] { path }),
        });
        withFile.StatusCode.Should().Be(HttpStatusCode.Created);
        var acceptanceId = (await ReadJsonAsync(withFile)).GetProperty("id").GetInt32();
        (await WithDbAsync(db => db.ProjectDocuments.AnyAsync(item =>
            item.SourceEntityType == nameof(AcceptanceRecord) && item.SourceRecordId == acceptanceId))).Should().BeTrue();

        // The preview names the record and its file as deleted, so nobody is sent away to clear them first.
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "design.acceptanceRecords" && item.GetProperty("action").GetString() == "Delete");
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "hardDelete.managedExternalItems" && item.GetProperty("action").GetString() == "Delete");
        var deleted = await ConfirmProjectDeleteAsync(projectId, impact);
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent, await deleted.Content.ReadAsStringAsync());

        (await WithDbAsync(db => db.AcceptanceRecords.AnyAsync(item => item.Id == acceptanceId))).Should().BeFalse();
        (await WithDbAsync(db => db.ProjectDocuments.AnyAsync(item =>
            item.SourceEntityType == nameof(AcceptanceRecord) && item.SourceRecordId == acceptanceId))).Should().BeFalse();
    }

    [Fact]
    public async Task DeleteProject_WaitsForAPendingDesignApprovalEmail_ThenDeletesItWithTheProject()
    {
        var pmId = await UserIdOfAsync("PM");
        var projectId = await CreateProjectAsync(pmId);
        var (dossierId, _) = await CreateDossierAsync(pmId, projectId);
        var emailId = await WithDbAsync(async db =>
        {
            var release = new IfcRelease { DesignProjectId = dossierId, ReleaseNumber = "IFC-EM-001", Title = "Bản vẽ IFC móng" };
            db.IfcReleases.Add(release);
            await db.SaveChangesAsync();
            var email = new ApprovalEmail
            {
                TemplateCode = IfcReleaseEmails.Overdue,
                RefEntityType = IfcReleaseEmails.RefType,
                RefEntityId = release.Id,
                ToUserId = pmId,
                ToEmail = "pm@nicon.test",
                Subject = "s",
                Body = "b",
            };
            db.ApprovalEmails.Add(email);
            await db.SaveChangesAsync();
            return email.Id;
        });
        await LoginAsync("SUPER_ADMIN");

        var pending = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
        pending.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        pending.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "design.approvalEmailsPending" && item.GetProperty("action").GetString() == "Block");
        (await ConfirmProjectDeleteAsync(projectId, pending)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.ApprovalEmails.AnyAsync(item => item.Id == emailId))).Should().BeTrue();
        (await WithDbAsync(db => db.DesignProjects.AnyAsync(item => item.Id == dossierId))).Should().BeTrue();

        await WithDbAsync(async db =>
        {
            (await db.ApprovalEmails.SingleAsync(item => item.Id == emailId)).Status = ApprovalEmail.Sent;
            return await db.SaveChangesAsync();
        });
        // The email moved from the blocking group to the deleted one, so the old plan is stale.
        (await ConfirmProjectDeleteAsync(projectId, pending)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        var sent = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
        sent.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "design.approvalEmails" && item.GetProperty("action").GetString() == "Delete");
        var deleted = await ConfirmProjectDeleteAsync(projectId, sent);
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent, await deleted.Content.ReadAsStringAsync());

        (await WithDbAsync(db => db.ApprovalEmails.AnyAsync(item => item.Id == emailId))).Should().BeFalse();
    }

    [Fact]
    public async Task DeleteProject_WithDesignRecords_NeedsTheDesignDeleteRight_ShownInThePreviewAndRefusedAtOnce()
    {
        var pmId = await UserIdOfAsync("PM");
        var projectId = await CreateProjectAsync(pmId);
        var (dossierId, _) = await CreateDossierAsync(pmId, projectId);
        await WithDbAsync(async db =>
        {
            db.IfcReleases.Add(new IfcRelease { DesignProjectId = dossierId, ReleaseNumber = "IFC-GATE-001", Title = "Bản vẽ IFC móng" });
            return await db.SaveChangesAsync();
        });
        // The PM role is granted the project delete right here, but never the right to delete design records.
        var grantId = await WithDbAsync(async db =>
        {
            var grant = new NihomeBackend.Models.Rbac.RolePermission
            {
                RoleId = await db.Roles.Where(role => role.Code == "PM").Select(role => role.Id).SingleAsync(),
                PermissionId = await db.Permissions
                    .Where(permission => permission.Module == "operations.projects" && permission.Action == "delete")
                    .Select(permission => permission.Id).SingleAsync(),
            };
            db.RolePermissions.Add(grant);
            await db.SaveChangesAsync();
            return grant.Id;
        });
        try
        {
            await LoginAsync("PM");

            var impact = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}/deletion-impact"));
            impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
            impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
                item.GetProperty("key").GetString() == "operations.designRecordsRight" && item.GetProperty("action").GetString() == "Block");
            var refused = await ConfirmProjectDeleteAsync(projectId, impact);
            refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("DESIGN_RECORDS_DELETE_PERMISSION_REQUIRED");
            (await WithDbAsync(db => db.OperationalProjects.AnyAsync(item => item.Id == projectId))).Should().BeTrue();
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                db.RolePermissions.RemoveRange(db.RolePermissions.Where(item => item.Id == grantId));
                return await db.SaveChangesAsync();
            });
        }
    }

    private async Task<HttpResponseMessage> ConfirmProjectDeleteAsync(int projectId, JsonElement impact)
    {
        var project = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}"));
        using var delete = new HttpRequestMessage(HttpMethod.Delete, $"/api/operational-projects/{projectId}")
        {
            Content = JsonContent.Create(new
            {
                planToken = impact.GetProperty("planToken").GetString(),
                confirmation = impact.GetProperty("requiredConfirmation").GetString(),
                rowVersion = project.GetProperty("rowVersion").GetString(),
            }),
        };
        delete.Headers.IfMatch.ParseAdd($"\"{project.GetProperty("rowVersion").GetString()}\"");
        return await Client.SendAsync(delete);
    }

    private static object Acceptance(int? projectId, int? dossierId) => new
    {
        operationalProjectId = projectId,
        designProjectId = dossierId,
        title = "Nghiệm thu cốt thép sàn tầng 2",
        acceptanceDate = "2026-12-10",
    };

    private static object Handover(int? projectId, int? dossierId, int responsibleUserId) => new
    {
        operationalProjectId = projectId,
        designProjectId = dossierId,
        title = "Bàn giao nhà xưởng",
        plannedHandoverDate = "2026-12-20",
        responsibleUserId,
        checklistItems = Array.Empty<object>(),
        documents = Array.Empty<string>(),
        signatories = Array.Empty<string>(),
    };

    private async Task<string> RequiredCategoryCodeAsync() =>
        (await ReadJsonAsync(await Client.GetAsync("/api/asbuilt-categories"))).EnumerateArray()
            .First(item => item.GetProperty("isActive").GetBoolean()).GetProperty("code").GetString()!;

    private async Task AssertRefusedAsync(string url, object body, string code)
    {
        var response = await Client.PostAsJsonAsync(url, body);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, code);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be(code);
    }

    /// <summary>A Project run by the PM; one member may be scoped to construction only (no design dossiers).</summary>
    private Task<int> CreateProjectAsync(int projectManagerId, int? constructionOnlyMemberId = null, int? memberId = null) =>
        WithDbAsync(async db =>
        {
            var customer = await db.Customers.OrderBy(item => item.Id).FirstOrDefaultAsync();
            if (customer is null)
            {
                customer = new Customer
                {
                    Name = $"Khách hàng Q-16 {Guid.NewGuid():N}",
                    SourceCode = "referral",
                    RelationshipStatus = CustomerRelationshipStatus.InProgress,
                    Type = CustomerType.Company,
                };
                db.Customers.Add(customer);
                await db.SaveChangesAsync();
            }
            var project = new OperationalProject
            {
                Code = $"PJ-Q16-{Guid.NewGuid():N}"[..16],
                Name = "Nhà xưởng Q-16 bước 3",
                CustomerId = customer.Id,
                ProjectManagerUserId = projectManagerId,
            };
            db.OperationalProjects.Add(project);
            if (constructionOnlyMemberId is { } qaqc)
                db.OperationalProjectMembers.Add(new OperationalProjectMember
                {
                    OperationalProject = project,
                    UserId = qaqc,
                    Position = "Kỹ sư QA/QC",
                    StartedAt = DateTime.UtcNow.AddDays(-1),
                    Roles = { new OperationalProjectMemberRole { RoleCode = ProjectTeamRoleCode.SiteEngineer, Scope = ProjectRoleScope.Module, ScopeValue = "Construction", StartedAt = DateTime.UtcNow.AddDays(-1) } },
                });
            if (memberId is { } architect)
                db.OperationalProjectMembers.Add(new OperationalProjectMember
                {
                    OperationalProject = project,
                    UserId = architect,
                    Position = "Kiến trúc sư",
                    StartedAt = DateTime.UtcNow.AddDays(-1),
                    Roles = { new OperationalProjectMemberRole { RoleCode = ProjectTeamRoleCode.Architect, StartedAt = DateTime.UtcNow.AddDays(-1) } },
                });
            await db.SaveChangesAsync();
            return project.Id;
        });

    private Task<(int DossierId, int CustomerId)> CreateDossierAsync(int projectManagerId, int operationalProjectId, int? customerId = null) =>
        WithDbAsync(async db =>
        {
            var customer = customerId ?? await db.Customers.OrderBy(item => item.Id).Select(item => item.Id).FirstAsync();
            var suffix = Guid.NewGuid().ToString("N")[..10];
            var dossier = new DesignProject
            {
                ProjectCode = $"Q16-{suffix}",
                Name = $"Hồ sơ Q-16 {suffix}",
                CustomerId = customer,
                OperationalProjectId = operationalProjectId,
                ProjectManagerUserId = projectManagerId,
            };
            db.DesignProjects.Add(dossier);
            await db.SaveChangesAsync();
            return (dossier.Id, customer);
        });

    private Task LoginAsync(string roleCode) =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, roleCode));

    private Task<int> UserIdOfAsync(string roleCode)
    {
        var phone = TestDataSeeder.BusinessRolePhonesByCode[roleCode];
        return WithDbAsync(db => db.Users.Where(user => user.PhoneNumber == phone).Select(user => user.Id).SingleAsync());
    }
}
