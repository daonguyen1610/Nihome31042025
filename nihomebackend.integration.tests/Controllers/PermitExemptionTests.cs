using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class PermitExemptionTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Reason = "Công trình thuộc diện miễn giấy phép.";

    private sealed record Fixture(int ProjectId, int PermitId, string RowVersion)
    {
        public string Permit => $"/api/permits/{PermitId}";
        public string Construction => $"/api/operational-projects/{ProjectId}/construction";
    }

    private Task LoginAsync(string role) =>
        AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));

    private async Task<JsonElement> PostAsync(string url, object body, HttpStatusCode status = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(status, await response.Content.ReadAsStringAsync());
        return await ReadJsonAsync(response);
    }

    private async Task<int> RequestAsync(Fixture fixture)
    {
        await LoginAsync("LEGAL_OFFICER");
        var pending = await PostAsync($"{fixture.Permit}/exemptions", new { reason = Reason });
        pending.GetProperty("canApprove").GetBoolean().Should().BeFalse();
        pending.GetProperty("exemption").GetProperty("status").GetString().Should().Be("Pending");
        return pending.GetProperty("exemption").GetProperty("id").GetInt32();
    }

    private Task<List<ApprovalEmail>> EmailsAsync(int id) => WithDbAsync(db => db.ApprovalEmails.AsNoTracking()
        .Where(x => x.RefEntityType == PermitExemptionEmails.RefType && x.RefEntityId == id)
        .OrderBy(x => x.Id).ToListAsync());

    private async Task<string> EvaluateAsync(Fixture fixture)
    {
        await LoginAsync("PM");
        var ready = await PostAsync($"{fixture.Construction}/readiness/evaluate", new { rowVersion = fixture.RowVersion });
        ready.GetProperty("status").GetString().Should().Be("ReadyToStart");
        return ready.GetProperty("rowVersion").GetString()!;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_second_person_approves_before_the_pm_can_start(bool required)
    {
        var fixture = await SeedAsync(required);
        var id = await RequestAsync(fixture);
        var decision = $"{fixture.Permit}/exemptions/{id}/decision";
        var duplicate = await PostAsync($"{fixture.Permit}/exemptions", new { reason = Reason }, HttpStatusCode.Conflict);
        duplicate.GetProperty("code").GetString().Should().Be("PERMIT_EXEMPTION_ALREADY_OPEN");
        var forbidden = await PostAsync(decision, new { approve = true }, HttpStatusCode.Forbidden);
        forbidden.GetProperty("code").GetString().Should().Be("PERMIT_EXEMPTION_FORBIDDEN");

        await LoginAsync("PM");
        var blocked = await Client.GetFromJsonAsync<JsonElement>($"{fixture.Construction}/preparation");
        blocked.GetProperty("blockingPermits")[0].GetProperty("exemptionPending").GetBoolean().Should().BeTrue();

        await LoginAsync("BGD");
        var board = UserIdOf(Client);
        var inbox = await Client.GetFromJsonAsync<PendingApprovalsResponse>("/api/my-work/approvals");
        var item = inbox!.Items.Single(x => x.Source == "PermitExemption" && x.Id == id);
        item.LinkUrl.Should().Be($"/admin/permits?permitId={fixture.PermitId}");
        item.Code.Should().BeEmpty();
        item.Title.Should().Be("Giấy phép xây dựng (GPXD)");
        var request = (await EmailsAsync(id)).Single();
        request.TemplateCode.Should().Be(PermitExemptionEmails.Requested);
        request.Body.Should().Contain(item.LinkUrl);
        (await WithDbAsync(db => UsersReachedAsync(db, [request]))).Should().Contain(board);
        var details = await Client.GetFromJsonAsync<JsonElement>($"{fixture.Permit}/exemption");
        details.GetProperty("canApprove").GetBoolean().Should().BeTrue();
        var approved = await PostAsync(decision, new { approve = true });
        approved.GetProperty("exemption").GetProperty("status").GetString().Should().Be("Approved");
        var result = (await EmailsAsync(id)).Single(x => x.Kind == ApprovalEmail.KindResult);
        result.TemplateCode.Should().Be(PermitExemptionEmails.Approved);
        result.ToEmail.Should().Be(TestDataSeeder.BusinessRoleEmail("LEGAL_OFFICER"));
        var after = await Client.GetFromJsonAsync<PendingApprovalsResponse>("/api/my-work/approvals");
        after!.Items.Should().NotContain(x => x.Source == "PermitExemption" && x.Id == id);

        var rowVersion = await EvaluateAsync(fixture);
        var started = await PostAsync($"{fixture.Construction}/readiness/start", new { rowVersion });
        started.GetProperty("status").GetString().Should().Be("InConstruction");
        using var snapshot = JsonDocument.Parse(started.GetProperty("readinessSnapshotJson").GetString()!);
        snapshot.RootElement.GetProperty("exemptions")[0].GetProperty("DecidedByUserId").GetInt32().Should().Be(board);

        await LoginAsync("BGD");
        var frozen = await PostAsync($"{fixture.Permit}/exemptions/{id}/revoke", new { note = Reason }, HttpStatusCode.Conflict);
        frozen.GetProperty("code").GetString().Should().Be("PERMIT_EXEMPTION_STARTED");
    }

    [Fact]
    public async Task Start_rechecks_revocation_and_succeeds_after_legal_supplies_the_permit()
    {
        var fixture = await SeedAsync();
        var id = await RequestAsync(fixture);
        var url = $"{fixture.Permit}/exemptions/{id}";
        await LoginAsync("BGD");
        await PostAsync($"{url}/decision", new { approve = true });
        var rowVersion = await EvaluateAsync(fixture);

        await LoginAsync("BGD");
        await PostAsync($"{url}/revoke", new { note = "Thay đổi phạm vi công trình" });
        var closed = (await EmailsAsync(id)).Single(x => x.TemplateCode == PermitExemptionEmails.Closed);
        closed.ToEmail.Should().Be(TestDataSeeder.BusinessRoleEmail("LEGAL_OFFICER"));
        WebUtility.HtmlDecode(closed.Body).Should().Contain("thu hồi miễn").And.Contain("Thay đổi phạm vi công trình");
        await LoginAsync("PM");
        var start = $"{fixture.Construction}/readiness/start";
        var blocked = await PostAsync(start, new { rowVersion }, HttpStatusCode.BadRequest);
        blocked.GetProperty("code").GetString().Should().Be("CONSTRUCTION_START_BLOCKED");

        await LoginAsync("LEGAL_OFFICER");
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent("%PDF-1.4\nPermit\n%%EOF"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "issued.pdf");
        using var upload = await Client.PostAsync($"{fixture.Permit}/documents/IssuedPermit", form);
        upload.EnsureSuccessStatusCode();
        using var issued = await Client.PatchAsJsonAsync(fixture.Permit, new { status = "Issued", issuedAt = DateTime.UtcNow });
        issued.EnsureSuccessStatusCode();

        await LoginAsync("PM");
        var stale = await PostAsync(start, new { rowVersion }, HttpStatusCode.Conflict);
        stale.GetProperty("code").GetString().Should().Be("crm_concurrency_conflict");
        var current = await Client.GetFromJsonAsync<JsonElement>($"{fixture.Construction}/preparation");
        var started = await PostAsync(start, new { rowVersion = current.GetProperty("rowVersion").GetString() });
        started.GetProperty("status").GetString().Should().Be("InConstruction");
        using var snapshot = JsonDocument.Parse(started.GetProperty("readinessSnapshotJson").GetString()!);
        snapshot.RootElement.GetProperty("exemptions").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task No_decider_returns_the_missing_role_and_saves_nothing()
    {
        var fixture = await SeedAsync();
        await LoginAsync("LEGAL_OFFICER");
        Task SetApprovalAsync(bool active) => WithDbAsync(async db =>
        {
            var permission = await db.Permissions.SingleAsync(p => p.Module == "permit.exemptions" && p.Action == "approve");
            permission.IsActive = active;
            await db.SaveChangesAsync();
        });

        await SetApprovalAsync(false);
        try
        {
            var error = await PostAsync($"{fixture.Permit}/exemptions", new { reason = Reason }, HttpStatusCode.BadRequest);
            error.GetProperty("code").GetString().Should().Be("APPROVAL_NO_DECIDER");
            error.GetProperty("params").GetProperty("roleLabelKey").GetString().Should().Be("approvalEmail.noDecider.permitExemption");
            (await WithDbAsync(db => db.PermitExemptions.AnyAsync(x => x.PermitChecklistItemId == fixture.PermitId))).Should().BeFalse();
        }
        finally
        {
            await SetApprovalAsync(true);
        }
    }

    [Fact]
    public async Task Rejection_sends_the_reason_to_legal_and_allows_a_new_request()
    {
        var fixture = await SeedAsync();
        var id = await RequestAsync(fixture);
        var legal = UserIdOf(Client);
        await LoginAsync("BGD");
        var decision = $"{fixture.Permit}/exemptions/{id}/decision";
        var invalid = await PostAsync(decision, new { approve = false, note = new string('x', 1001) }, HttpStatusCode.BadRequest);
        invalid.GetProperty("code").GetString().Should().Be("PERMIT_EXEMPTION_REASON_REQUIRED");
        await PostAsync(decision, new { approve = false, note = "Thiếu căn cứ" });
        var rejected = (await EmailsAsync(id)).Single(x => x.TemplateCode == PermitExemptionEmails.Rejected);
        rejected.ToUserId.Should().Be(legal);
        WebUtility.HtmlDecode(rejected.Body).Should().Contain("Thiếu căn cứ");
        (await RequestAsync(fixture)).Should().NotBe(id);
    }

    [Fact]
    public async Task An_approver_cannot_decide_their_own_request()
    {
        var fixture = await SeedAsync();
        await LoginAsync("BGD");
        var board = UserIdOf(Client);
        // The seeded approver has no manage grant. Seed a request made before a change of permissions.
        var id = await WithDbAsync(async db =>
        {
            var row = new PermitExemption { PermitChecklistItemId = fixture.PermitId, RequestedByUserId = board, Reason = Reason };
            db.PermitExemptions.Add(row);
            await db.SaveChangesAsync();
            return row.Id;
        });
        var details = await Client.GetFromJsonAsync<JsonElement>($"{fixture.Permit}/exemption");
        details.GetProperty("canApprove").GetBoolean().Should().BeFalse();
        var result = await PostAsync($"{fixture.Permit}/exemptions/{id}/decision", new { approve = true }, HttpStatusCode.Forbidden);
        result.GetProperty("code").GetString().Should().Be("PERMIT_EXEMPTION_SELF_APPROVAL");
        (await WithDbAsync(db => db.PermitExemptions.Where(x => x.Id == id).Select(x => x.Status).SingleAsync()))
            .Should().Be(PermitExemptionStatus.Pending);
    }

    [Fact]
    public async Task A_project_outside_the_team_is_hidden_and_validation_returns_stable_codes()
    {
        await LoginAsync("LEGAL_OFFICER");
        var outside = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db);
            var permit = new PermitChecklistItem { OperationalProjectId = project.Id, PermitTypeCode = "pccc" };
            db.PermitChecklistItems.Add(permit);
            await db.SaveChangesAsync();
            return $"/api/permits/{permit.Id}";
        });
        (await Client.GetAsync($"{outside}/exemption")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.PostAsJsonAsync($"{outside}/exemptions", new { reason = Reason })).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var fixture = await SeedAsync();
        foreach (var reason in new[] { "   ", new string('x', 1001) })
        {
            var result = await PostAsync($"{fixture.Permit}/exemptions", new { reason }, HttpStatusCode.BadRequest);
            result.GetProperty("code").GetString().Should().Be("PERMIT_EXEMPTION_REASON_REQUIRED");
        }
        var pending = await PostAsync($"{fixture.Permit}/exemptions", new { reason = Reason });
        var id = pending.GetProperty("exemption").GetProperty("id").GetInt32();
        var revoke = $"{fixture.Permit}/exemptions/{id}/revoke";
        var invalid = await PostAsync(revoke, new { note = new string('x', 1001) }, HttpStatusCode.BadRequest);
        invalid.GetProperty("code").GetString().Should().Be("PERMIT_EXEMPTION_REASON_REQUIRED");
        var withdrawn = await PostAsync(revoke, new { });
        withdrawn.GetProperty("exemption").GetProperty("status").GetString().Should().Be("Revoked");
        var closed = (await EmailsAsync(id)).Single(x => x.TemplateCode == PermitExemptionEmails.Closed);
        closed.ToUserId.Should().Be(UserIdOf(Client));
        WebUtility.HtmlDecode(closed.Body).Should().Contain("rút yêu cầu miễn").And.NotContain("{{");
    }

    private Task<Fixture> SeedAsync(bool required = true) => WithDbAsync(async db =>
    {
        var project = await PendingApprovalFixture.ProjectAsync(db);
        var pm = project.ProjectManagerUserId!.Value;
        var legal = await PendingApprovalFixture.UserIdAsync(db, "LEGAL_OFFICER");
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = legal,
            Position = "Pháp lý",
            StartedAt = DateTime.UtcNow.AddDays(-1),
            CreatedByUserId = pm,
            UpdatedByUserId = pm,
        });
        var permit = new PermitChecklistItem
        {
            OperationalProjectId = project.Id,
            PermitTypeCode = "gpxd",
            IsRequired = required,
            Status = PermitStatus.Submitted,
            SubmittedAt = DateTime.UtcNow.AddDays(-1),
            SubmittedFilePath = "/files/business-documents/permits/submitted.pdf",
            WorkTask = new DepartmentWorkTask
            {
                AssigneeUserId = legal,
                Title = "Giấy phép xây dựng",
                WorkPackage = new DepartmentWorkPackage { OperationalProjectId = project.Id, LeadUserId = legal, Name = "Pháp lý" },
            },
        };
        db.PermitChecklistItems.Add(permit);
        db.Contracts.Add(new Contract
        {
            OperationalProjectId = project.Id,
            CustomerId = project.CustomerId,
            ContractNumber = PendingApprovalFixture.Unique("HD"),
            Direction = ContractDirection.Upstream,
            Type = ContractType.Construction,
            Status = ContractStatus.Signed,
            SignedDate = DateTime.UtcNow.Date,
        });
        db.IfcReleases.Add(new IfcRelease
        {
            DesignProject = new DesignProject
            {
                OperationalProjectId = project.Id,
                CustomerId = project.CustomerId,
                ProjectCode = PendingApprovalFixture.Unique("DP"),
                Name = project.Name,
            },
            Status = IfcReleaseStatus.Released,
            ReleaseNumber = PendingApprovalFixture.Unique("IFC"),
            Title = "Hồ sơ thi công",
        });
        var revision = new ProjectScheduleRevision
        {
            OperationalProjectId = project.Id,
            Version = 1,
            Status = ProjectScheduleRevisionStatus.Published,
            CreatedByUserId = pm,
        };
        db.ProjectScheduleRevisions.Add(revision);
        var documents = Enumerable.Range(1, 8).Select(i => new ProjectDocument
        {
            OperationalProjectId = project.Id,
            Category = ProjectDocumentCategory.ConstructionPreparation,
            LocalPath = $"/files/project-documents/{project.Code}-{i}.pdf",
            OriginalFileName = $"baseline-{i}.pdf",
            Sha256 = new string('a', 64),
        }).ToList();
        db.ProjectDocuments.AddRange(documents);
        await db.SaveChangesAsync();
        db.CmScheduleBaselines.Add(new CmScheduleBaseline
        {
            OperationalProjectId = project.Id,
            CrmRevisionId = revision.Id,
            Version = 1,
            Status = "Published",
        });
        var preparation = new ConstructionPreparation
        {
            OperationalProjectId = project.Id,
            CreatedByUserId = pm,
            UpdatedByUserId = pm,
            WbsBaselineDocumentId = documents[0].Id,
            ScheduleBaselineDocumentId = documents[1].Id,
            SCurveBaselineDocumentId = documents[2].Id,
            BchOrganizationDocumentId = documents[3].Id,
            ResourcePlanDocumentId = documents[4].Id,
            BudgetBaselineDocumentId = documents[5].Id,
            SiteHandoverDocumentId = documents[6].Id,
            QualityPlanDocumentId = documents[7].Id,
        };
        db.ConstructionPreparations.Add(preparation);
        await db.SaveChangesAsync();
        return new Fixture(project.Id, permit.Id, CrmConcurrency.Encode(preparation.RowVersion));
    });
}
