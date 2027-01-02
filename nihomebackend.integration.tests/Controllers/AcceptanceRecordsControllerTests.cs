using NihomeBackend.IntegrationTests.Infrastructure;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// End-to-end coverage for <c>AcceptanceRecordsController</c> (NIH-143):
/// RBAC gating, CRUD lifecycle, dual status / approve endpoints,
/// revision counter and archive, restore and purge rules.
/// </summary>
public class AcceptanceRecordsControllerTests : IntegrationTestBase
{
    public AcceptanceRecordsControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task List_WithoutAuth_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/acceptance-records")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsSale_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync("/api/acceptance-records")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task List_AsDesign_ReturnsOk()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ARCHITECT"));
        (await Client.GetAsync("/api/acceptance-records")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Create_HappyPath_AllocatesCode()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();

        var res = await Client.PostAsJsonAsync("/api/acceptance-records", new
        {
            designProjectId = projectId,
            title = "Nghiệm thu cột trục A " + Guid.NewGuid().ToString("N")[..6],
            acceptanceDate = "2026-06-15",
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ReadJsonAsync(res);
        body.GetProperty("status").GetString().Should().Be("Draft");
        body.GetProperty("acceptanceCode").GetString().Should().StartWith("A-");
        body.GetProperty("designProjectId").GetInt32().Should().Be(projectId);
    }

    [Fact]
    public async Task Create_AsSale_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var res = await Client.PostAsJsonAsync("/api/acceptance-records", new
        {
            designProjectId = 1,
            title = "x",
            acceptanceDate = "2026-06-15",
        });
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Status_Endpoint_RejectsApproved_PointsToVerify()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var (projectId, id) = await CreateSubmittedAsync();

        var res = await Client.PostAsJsonAsync($"/api/acceptance-records/{id}/status", new
        {
            status = "Approved",
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(res);
        body.GetProperty("message").GetString().Should().Contain("/approve");
        _ = projectId;
    }

    [Fact]
    public async Task Approve_AsDesign_IsForbidden()
    {
        // DESIGN gets manage but not approve.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var (_, id) = await CreateSubmittedAsync();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ARCHITECT"));
        var res = await Client.PostAsJsonAsync($"/api/acceptance-records/{id}/approve", new
        {
            status = "Approved",
        });
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Approve_AsPm_Succeeds()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var (_, id) = await CreateSubmittedAsync();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PM"));
        var res = await Client.PostAsJsonAsync($"/api/acceptance-records/{id}/approve", new
        {
            status = "Approved",
            resolutionNote = "Đạt yêu cầu.",
        });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);
        body.GetProperty("status").GetString().Should().Be("Approved");
        body.GetProperty("resolutionNote").GetString().Should().Be("Đạt yêu cầu.");
    }

    [Fact]
    public async Task Reject_Then_Revise_Increments_Counter()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var (_, id) = await CreateSubmittedAsync();

        // Rejecting is a review decision: the manage-only /status route refuses it.
        var viaStatus = await Client.PostAsJsonAsync($"/api/acceptance-records/{id}/status", new { status = "Rejected" });
        viaStatus.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(viaStatus)).GetProperty("code").GetString().Should().Be("ACCEPTANCE_REJECT_NEEDS_REVIEWER");
        // The author holds the approve right here but still cannot reject their own record.
        var ownReject = await Client.PostAsJsonAsync($"/api/acceptance-records/{id}/reject", new { status = "Rejected" });
        ownReject.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(ownReject)).GetProperty("code").GetString().Should().Be("ACCEPTANCE_SELF_REVIEW");
        // The head of Thi công sends it back.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CONSTRUCTION"));
        (await Client.PostAsJsonAsync($"/api/acceptance-records/{id}/reject", new
        {
            status = "Rejected",
            resolutionNote = "Fix rỗ",
        })).StatusCode.Should().Be(HttpStatusCode.OK);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));

        var revised = await Client.PostAsJsonAsync($"/api/acceptance-records/{id}/status", new
        {
            status = "Draft",
        });
        revised.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(revised);
        body.GetProperty("status").GetString().Should().Be("Draft");
        body.GetProperty("revisionCount").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task HeadOfConstruction_RejectsASubmittedRecord_WithOnlyTheApproveRight()
    {
        // The head of Thi công (Phòng CM) reviews acceptance records: they may approve or send
        // one back, but they do not write records (no manage right). The PM, who manages the
        // project, writes and submits it.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PM"));
        var (_, id) = await CreateSubmittedAsync(projectId);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CONSTRUCTION"));
        // The general status route needs the manage right, which the head does not hold.
        (await Client.PostAsJsonAsync($"/api/acceptance-records/{id}/status", new { status = "Rejected", resolutionNote = "Fix rỗ" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var rejected = await Client.PostAsJsonAsync($"/api/acceptance-records/{id}/reject", new { status = "Rejected", resolutionNote = "Fix rỗ" });
        rejected.StatusCode.Should().Be(HttpStatusCode.OK, await rejected.Content.ReadAsStringAsync());
        (await ReadJsonAsync(rejected)).GetProperty("status").GetString().Should().Be("Rejected");

        // Reject is only for a record waiting for review.
        (await Client.PostAsJsonAsync($"/api/acceptance-records/{id}/reject", new { status = "Rejected" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        // Nobody without the approve right can use it.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_QAQC"));
        (await Client.PostAsJsonAsync($"/api/acceptance-records/{id}/reject", new { status = "Rejected" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Update_LockedAfterApproved()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var (_, id) = await CreateSubmittedAsync();
        await ApproveAsHeadOfConstructionAsync(id);

        var res = await Client.PutAsJsonAsync($"/api/acceptance-records/{id}", new
        {
            title = "Should be locked",
            acceptanceDate = "2026-06-15",
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Archive_OfEvidence_NeedsApprove_AndOnlyAdminPurges()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PM"));
        var draftId = await CreateAsync(projectId);
        var (_, approvedId) = await CreateSubmittedAsync(projectId);
        await ApproveAsHeadOfConstructionAsync(approvedId);
        // The site commander files and archives acceptance records but cannot approve them.
        await AddTeamMemberAsync(projectId, "SITE_COMMANDER");
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_COMMANDER"));
        var reason = new { reason = "Lập nhầm đợt nghiệm thu" };

        // There is no plain delete any more: the DELETE route is the Admin purge.
        (await Client.DeleteAsync($"/api/acceptance-records/{draftId}")).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
        var refused = await Client.PostAsJsonAsync($"/api/acceptance-records/{approvedId}/archive", reason);
        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("RECORD_ARCHIVE_NEEDS_APPROVE");

        // Cancelling approved evidence needs the same right, or the archive rule is bypassed.
        var cancel = await Client.PostAsJsonAsync($"/api/acceptance-records/{approvedId}/status",
            new { status = "Cancelled" });
        cancel.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadJsonAsync(cancel)).GetProperty("code").GetString().Should().Be("RECORD_ARCHIVE_NEEDS_APPROVE");

        var bulk = await Client.PostAsJsonAsync("/api/acceptance-records/bulk-archive",
            new { ids = new[] { draftId, approvedId, 999_999 }, reason = "Lập trùng" });
        bulk.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await ReadJsonAsync(bulk);
        result.GetProperty("archivedIds").EnumerateArray().Select(x => x.GetInt32()).Should().Equal(draftId);
        result.GetProperty("failures").EnumerateArray().Select(x => x.GetProperty("id").GetInt32())
            .Should().Equal(approvedId, 999_999);

        (await Client.GetStringAsync("/api/acceptance-records?pageSize=200")).Should().NotContain($"\"id\":{draftId},");
        (await Client.GetStringAsync("/api/acceptance-records?pageSize=200&archived=true"))
            .Should().Contain($"\"id\":{draftId},");
        (await Client.GetAsync($"/api/acceptance-records/{draftId}/deletion-impact")).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
        var restored = await Client.PostAsync($"/api/acceptance-records/{draftId}/restore", null);
        restored.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(restored)).GetProperty("status").GetString().Should().Be("Draft");

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ADMIN"));
        (await Client.PostAsJsonAsync($"/api/acceptance-records/{approvedId}/archive", reason)).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        // The audit entry is written in the background, so wait for it.
        string? audit = null;
        for (var attempt = 0; audit is null && attempt < 50; attempt++)
        {
            await Task.Delay(100);
            audit = await WithDbAsync(db => db.AuditLogs
                .Where(x => x.Action == "acceptance-record.archive" && x.ResourceId == approvedId.ToString())
                .Select(x => x.NewValueJson)
                .FirstOrDefaultAsync());
        }
        audit.Should().Contain("\"ArchiveReason\":\"");
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/acceptance-records/{approvedId}/deletion-impact"));
        using var purge = new HttpRequestMessage(HttpMethod.Delete, $"/api/acceptance-records/{approvedId}")
        {
            Content = JsonContent.Create(new
            {
                planToken = impact.GetProperty("planToken").GetString(),
                confirmation = impact.GetProperty("requiredConfirmation").GetString(),
            }),
        };
        (await Client.SendAsync(purge)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Client.GetAsync($"/api/acceptance-records/{approvedId}")).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync($"/api/design-projects/{projectId}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Get_UnknownId_ReturnsNotFound()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        (await Client.GetAsync("/api/acceptance-records/999999")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Get_AsUnassignedDesignUser_ReturnsNotFound()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();
        var recordId = await CreateAsync(projectId);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ARCHITECT"));
        (await Client.GetAsync($"/api/acceptance-records/{recordId}"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_WithInvalidDocuments_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();

        var response = await Client.PostAsJsonAsync("/api/acceptance-records", new
        {
            designProjectId = projectId,
            title = "Invalid documents",
            acceptanceDate = "2026-06-15",
            documents = "not-json",
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Update_WithoutDocuments_PreservesExistingDocuments()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateProjectAsync();
        var create = await Client.PostAsJsonAsync("/api/acceptance-records", new
        {
            designProjectId = projectId,
            title = "Document preservation",
            acceptanceDate = "2026-06-15",
            documents = "[\"/files/acceptance/minutes.pdf\"]",
        });
        create.EnsureSuccessStatusCode();
        var id = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();

        var update = await Client.PutAsJsonAsync($"/api/acceptance-records/{id}", new
        {
            title = "Document preservation updated",
            acceptanceDate = "2026-06-16",
        });

        update.EnsureSuccessStatusCode();
        (await ReadJsonAsync(update)).GetProperty("documents").GetString()
            .Should().Be("[\"/files/acceptance/minutes.pdf\"]");
    }

    [Fact]
    public async Task DocumentContent_RequiresPersistedReferenceAndRecordScope()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        using var form = FileForm("acceptance evidence", "acceptance.pdf");
        var upload = await Client.PostAsync("/api/business-documents/acceptance", form);
        upload.EnsureSuccessStatusCode();
        var path = (await ReadJsonAsync(upload)).GetProperty("path").GetString()!;
        var fileName = Path.GetFileName(path);
        var projectId = await CreateProjectAsync();

        var create = await Client.PostAsJsonAsync("/api/acceptance-records", new
        {
            designProjectId = projectId,
            title = $"Scoped document {Guid.NewGuid():N}",
            acceptanceDate = "2026-06-15",
            documents = System.Text.Json.JsonSerializer.Serialize(new[] { path }),
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();

        var content = await Client.GetAsync($"/api/acceptance-records/{id}/documents/{fileName}/content");
        content.StatusCode.Should().Be(HttpStatusCode.OK);
        (await content.Content.ReadAsStringAsync()).Should().Be("acceptance evidence");

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ARCHITECT"));
        (await Client.GetAsync($"/api/acceptance-records/{id}/documents/{fileName}/content"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static MultipartFormDataContent FileForm(string content, string fileName)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(content));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", fileName);
        return form;
    }

    // -------- helpers --------

    // The author never approves their own record, so the head of Thi công approves it; the
    // client then acts as the fixture author (Super Admin) again.
    private async Task ApproveAsHeadOfConstructionAsync(int id)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CONSTRUCTION"));
        (await Client.PostAsJsonAsync($"/api/acceptance-records/{id}/approve", new { status = "Approved" }))
            .EnsureSuccessStatusCode();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
    }

    private async Task<(int projectId, int id)> CreateSubmittedAsync(int? projectId = null)
    {
        var pid = projectId ?? await CreateProjectAsync();
        var id = await CreateAsync(pid);
        var res = await Client.PostAsJsonAsync($"/api/acceptance-records/{id}/status", new
        {
            status = "Submitted",
        });
        res.EnsureSuccessStatusCode();
        return (pid, id);
    }

    private async Task<int> CreateAsync(int projectId)
    {
        var res = await Client.PostAsJsonAsync("/api/acceptance-records", new
        {
            designProjectId = projectId,
            title = $"Nghiệm thu {Guid.NewGuid():N}"[..12],
            acceptanceDate = "2026-06-15",
        });
        res.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
    }

    private async Task<int> CreateProjectAsync()
    {
        var customerId = await FirstCustomerIdAsync();
        var operationalProjectId = await CreateOperationalProjectAsync(customerId);
        var projectManagerUserId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
            .Select(user => user.Id)
            .SingleAsync());
        var res = await DesignProjectCreateFixture.PostAsync(Client, new
        {
            name = $"Acceptance fixture {Guid.NewGuid():N}",
            customerId,
            operationalProjectId,
            projectManagerUserId,
        });
        res.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
    }

    private Task AddTeamMemberAsync(int designProjectId, string roleCode) => WithDbAsync(async db =>
    {
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = (await db.DesignProjects.SingleAsync(x => x.Id == designProjectId))
                .OperationalProjectId!.Value,
            UserId = await db.Users.Where(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[roleCode])
                .Select(x => x.Id).SingleAsync(),
            Position = "Chỉ huy trưởng",
            StartedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
        return true;
    });

    private async Task<int> CreateOperationalProjectAsync(int customerId)
    {
        return await WithDbAsync<int>(async db =>
        {
            var project = new OperationalProject
            {
                Code = $"PJ-ACCEPT-{Guid.NewGuid():N}"[..40],
                Name = "Acceptance integration fixture",
                CustomerId = customerId,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            return project.Id;
        });
    }

    private async Task<int> FirstCustomerIdAsync()
    {
        return await WithDbAsync<int>(async db =>
        {
            var existing = await db.Customers.OrderBy(c => c.Id).FirstOrDefaultAsync();
            if (existing != null) return existing.Id;
            var customer = new Customer
            {
                Name = "Acc Test Customer " + Guid.NewGuid().ToString("N")[..6],
                SourceCode = "referral",
                RelationshipStatus = CustomerRelationshipStatus.InProgress,
                Type = CustomerType.Company,
            };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            return customer.Id;
        });
    }
}
