using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class ConstructionPreparationChangesControllerTests(NihomeWebApplicationFactory factory)
    : IntegrationTestBase(factory)
{
    private const string Author = "DEPT_HEAD:CONSTRUCTION";
    private const string Preview = "/email-preview";
    private const string Prefix = "CM_PREPARATION_CHANGE_";
    private sealed record Fixture(int Project, int Order, long Document, ConstructionPreparationChangeRequest Body)
    {
        public string Root => $"/api/operational-projects/{Project}/construction/preparation-changes";
    }

    private Task Login(string role) =>
        AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));

    private async Task<Fixture> Seed()
    {
        await Login(Author);
        return await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db);
            var author = await PendingApprovalFixture.UserIdAsync(db, Author);
            var doc = new ProjectDocument
            {
                OperationalProjectId = project.Id,
                Category = ProjectDocumentCategory.ConstructionPreparation,
                OriginalFileName = "BCH.pdf",
                LocalPath = "/files/project-documents/BCH.pdf",
                Sha256 = new string('a', 64)
            };
            var order = new VariationOrder
            {
                OperationalProjectId = project.Id,
                Contract = new Contract
                {
                    OperationalProjectId = project.Id,
                    CustomerId = project.CustomerId,
                    ContractNumber = PendingApprovalFixture.Unique("HD"),
                    Direction = ContractDirection.Upstream,
                    Type = ContractType.Construction,
                    Status = ContractStatus.Signed
                },
                Number = 1,
                Title = "Bổ sung móng",
                PreparedByUserId = author,
                Status = VariationOrderStatus.Approved,
                ApprovedAt = DateTime.UtcNow
            };
            var current = new ConstructionPreparation
            {
                OperationalProjectId = project.Id,
                Status = ConstructionPreparationStatus.InConstruction,
                CreatedByUserId = author,
                UpdatedByUserId = author,
                WbsBaselineReference = "W1",
                BudgetBaselineReference = "B1",
                ScheduleBaselineReference = "S1",
                SCurveBaselineReference = "C1",
                BchOrganizationReference = "BCH1",
                ResourcePlanReference = "R1",
                SiteHandoverRequired = true,
                BudgetBaselineLocked = true,
                SiteHandoverComplete = true,
                MethodStatementApproved = true,
                HsePlanApproved = true,
                StartedAt = DateTime.UtcNow.AddDays(-6),
                StartedByUserId = project.ProjectManagerUserId,
                PublishedAt = DateTime.UtcNow.AddDays(-7),
                PublishedByUserId = author,
                ReadinessSnapshotJson = """{"ready":true}"""
            };
            db.AddRange(doc, current, order);
            await db.SaveChangesAsync();
            return new Fixture(project.Id, order.Id, doc.Id, new ConstructionPreparationChangeRequest
            {
                Reason = "Thay sơ đồ BCH",
                Preparation = new UpsertConstructionPreparationRequest
                {
                    WbsBaselineReference = " W1 ",
                    BudgetBaselineReference = "B1",
                    ScheduleBaselineReference = "S1",
                    SCurveBaselineReference = "C1",
                    BchOrganizationReference = "BCH1",
                    BchOrganizationDocumentId = doc.Id,
                    ResourcePlanReference = "R1",
                    SiteHandoverRequired = true,
                    RowVersion = CrmConcurrency.Encode(current.RowVersion)
                }
            });
        });
    }

    private async Task<JsonElement> Post(Fixture f, string path, object body,
        string? error = null, HttpStatusCode? status = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, f.Root + path)
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var response = await Client.SendAsync(request);
        var expected = status ?? (error == null ? HttpStatusCode.OK : HttpStatusCode.BadRequest);
        response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync());
        if (expected == HttpStatusCode.Forbidden) return default;
        var result = await ReadJsonAsync(response);
        if (error != null) result.GetProperty("code").GetString().Should().Be(Prefix + error);
        return result;
    }

    private async Task<(int Id, string RowVersion)> Submit(Fixture f)
    {
        var preview = await Post(f, Preview, f.Body);
        f.Body.PreviewToken = preview.GetProperty("previewToken").GetString();
        var result = await Post(f, "", f.Body);
        var id = result.GetProperty("id").GetInt32();
        var email = await WithDbAsync(db => db.ApprovalEmails.SingleAsync(x =>
            x.RefEntityType == ConstructionPreparationChangeNotifier.RefType && x.RefEntityId == id));
        email.Body.Should().Be(preview.GetProperty("emails")[0].GetProperty("body").GetString());
        email.ToEmail.Should().Be(TestDataSeeder.BusinessRoleEmail("PM"));
        return (id, result.GetProperty("rowVersion").GetString()!);
    }

    [Fact]
    public async Task ApprovalAloneCreatesVersionAndPreservesStartEvidence()
    {
        var f = await Seed();
        var (id, rowVersion) = await Submit(f);
        await Post(f, "", f.Body, "EXISTS", HttpStatusCode.Conflict);
        var path = $"/{id}/decision";
        var approval = new { rowVersion, approve = true, note = "Đồng ý" };
        await Post(f, path, approval, "INDEPENDENT_REVIEW");
        await Login("PM");
        var pending = (await ReadJsonAsync(await Client.GetAsync(f.Root)))[0];
        pending.GetProperty("diff")[0].GetProperty("field").GetString().Should().Be("bchOrganizationDocumentId");
        pending.GetProperty("canDecide").GetBoolean().Should().BeTrue();
        using var deleted = await Client.DeleteAsync($"/api/operational-projects/{f.Project}/documents/{f.Document}");
        deleted.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(deleted)).GetProperty("code").GetString().Should().Be("CONSTRUCTION_EVIDENCE_LINKED");
        await Post(f, path, new { rowVersion, approve = false, note = " " }, "NOTE_REQUIRED");
        await Post(f, path, new { rowVersion = "old", approve = true }, "STALE", HttpStatusCode.Conflict);
        await Post(f, path, approval);
        await Post(f, path, approval, "STALE", HttpStatusCode.Conflict);
        await WithDbAsync(async db =>
        {
            var rows = await db.ConstructionPreparations.Where(x => x.OperationalProjectId == f.Project)
                .OrderBy(x => x.Version).ToListAsync();
            rows.Should().HaveCount(2);
            var (old, next) = (rows[0], rows[1]);
            old.Status.Should().Be(ConstructionPreparationStatus.Superseded);
            old.BchOrganizationDocumentId.Should().BeNull();
            next.SupersedesPreparationId.Should().Be(old.Id);
            next.Status.Should().Be(ConstructionPreparationStatus.InConstruction);
            next.Version.Should().Be(2);
            next.BchOrganizationDocumentId.Should().Be(f.Document);
            next.StartedAt.Should().Be(old.StartedAt);
            next.StartedByUserId.Should().Be(old.StartedByUserId);
            next.PublishedAt.Should().Be(old.PublishedAt);
            next.PublishedByUserId.Should().Be(old.PublishedByUserId);
            next.ReadinessSnapshotJson.Should().Be(old.ReadinessSnapshotJson);
            next.BudgetBaselineLocked.Should().BeTrue();
            next.SiteHandoverComplete.Should().BeTrue();
            next.MethodStatementApproved.Should().BeTrue();
            next.HsePlanApproved.Should().BeTrue();
            var change = await db.ConstructionPreparationChanges.SingleAsync(x => x.Id == id);
            change.DecisionNote.Should().Be("Đồng ý");
            change.DecidedByUserId.Should().Be(old.StartedByUserId);
            (await db.ApprovalEmails.AnyAsync(x => x.RefEntityId == id &&
                x.TemplateCode == ConstructionPreparationChangeNotifier.Approved)).Should().BeTrue();
        });
    }

    [Fact]
    public async Task VoMustRemainApprovedInThisProjectAtEveryStep()
    {
        var f = await Seed();
        var other = await Seed();
        f.Body.Preparation.BudgetBaselineReference = "B2";
        var failure = await Post(f, Preview, f.Body, "VO_REQUIRED");
        failure.GetProperty("values").GetProperty("changedFields")[0].GetString().Should()
            .Be("budgetBaselineReference");
        f.Body.VariationOrderId = other.Order;
        await Post(f, Preview, f.Body, "VO_INVALID");
        f.Body.VariationOrderId = f.Order;
        Task SetOrder(VariationOrderStatus status) => WithDbAsync(async db =>
        {
            (await db.VariationOrders.SingleAsync(x => x.Id == f.Order)).Status = status;
            await db.SaveChangesAsync();
        });
        f.Body.PreviewToken = (await Post(f, Preview, f.Body)).GetProperty("previewToken").GetString();
        await SetOrder(VariationOrderStatus.Draft);
        await Post(f, "", f.Body, "VO_INVALID");
        await SetOrder(VariationOrderStatus.Approved);
        var (id, rowVersion) = await Submit(f);
        await Login("PM");
        var detail = (await ReadJsonAsync(await Client.GetAsync(f.Root)))[0];
        detail.GetProperty("variationOrder").GetProperty("clientConfirmationMissing").GetBoolean().Should().BeTrue();
        await SetOrder(VariationOrderStatus.Draft);
        await Post(f, $"/{id}/decision", new { rowVersion, approve = true }, "VO_INVALID");
        await Post(f, $"/{id}/decision", new { rowVersion, approve = false, note = "Chọn lại VO" });
        await Unchanged(f);
    }

    [Fact]
    public async Task RejectsStaleFormsChangedPreviewsAndIneligibleReviewers()
    {
        var f = await Seed();
        f.Body.Reason = " ab ";
        await Post(f, Preview, f.Body, "REASON_REQUIRED");
        f.Body.Reason = "Thay tài liệu";
        f.Body.PreviewToken = (await Post(f, Preview, f.Body)).GetProperty("previewToken").GetString();
        f.Body.Preparation.ScheduleBaselineReference = "S2";
        await Post(f, "", f.Body, "PREVIEW_REQUIRED");
        var (id, rowVersion) = await Submit(f);
        await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(x => x.Id == f.Project);
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProject = project,
                UserId = project.ProjectManagerUserId!.Value,
                Position = "Giám sát",
                StartedAt = DateTime.UtcNow.AddDays(-1)
            });
            project.ProjectManagerUserId = await PendingApprovalFixture.UserIdAsync(db, Author);
            await db.SaveChangesAsync();
        });
        await Login("PM");
        await Post(f, $"/{id}/decision", new { rowVersion, approve = true }, "INDEPENDENT_REVIEW");
        await Login(Author);
        await Post(f, $"/{id}/decision", new { rowVersion, approve = true }, "INDEPENDENT_REVIEW");
        await Post(f, $"/{id}/withdraw", new { rowVersion });
        await Post(f, Preview, f.Body, "APPROVER_MISSING");
        f.Body.Preparation.RowVersion = "old";
        await Post(f, Preview, f.Body, "STALE", HttpStatusCode.Conflict);
        await Login("ARCHITECT");
        await Post(f, Preview, f.Body, status: HttpStatusCode.Forbidden);
        await Unchanged(f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApprovalRechecksBaseAndEvidenceButRejectionStillWorks(bool stale)
    {
        var f = await Seed();
        var (id, rowVersion) = await Submit(f);
        await WithDbAsync(async db =>
        {
            if (stale)
                (await db.ConstructionPreparations.SingleAsync(x => x.OperationalProjectId == f.Project))
                    .UpdatedAt = DateTime.UtcNow.AddDays(1);
            else
                (await db.ProjectDocuments.SingleAsync(x => x.Id == f.Document)).DeletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });
        await Login("PM");
        await Post(f, $"/{id}/decision", new { rowVersion, approve = true },
            stale ? "STALE" : "DOCUMENT_INVALID", stale ? HttpStatusCode.Conflict : HttpStatusCode.BadRequest);
        await Post(f, $"/{id}/decision", new { rowVersion, approve = false, note = "Kiểm tra lại" });
        await Unchanged(f);
    }

    [Fact]
    public async Task DelegateMayApproveButNeverTheSubmitter()
    {
        var f = await Seed();
        f.Body.VariationOrderId = f.Order;
        f.Body.Preparation.WbsBaselineReference = "W2";
        var (id, rowVersion) = await Submit(f);
        var standIn = await WithDbAsync(async db =>
        {
            var pm = await PendingApprovalFixture.UserIdAsync(db, "PM");
            var deputy = await PendingApprovalFixture.StandInAsync(db, "PM");
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            foreach (var user in new[] { deputy.Id, await PendingApprovalFixture.UserIdAsync(db, Author) })
                db.ApprovalDelegations.Add(new ApprovalDelegation
                {
                    DelegatorUserId = pm,
                    DelegateUserId = user,
                    Sources = PendingApprovalSources.CmPreparationChange,
                    StartDate = today.AddDays(-1),
                    EndDate = today.AddDays(2),
                    CreatedByUserId = pm
                });
            await db.SaveChangesAsync();
            return deputy;
        });
        var body = new { rowVersion, approve = true };
        await Post(f, $"/{id}/decision", body, "INDEPENDENT_REVIEW");
        await AuthTestHelper.AuthenticateAsync(Client,
            c => AuthTestHelper.LoginAsync(c, standIn.Phone, TestDataSeeder.DefaultPassword));
        var pending = (await ReadJsonAsync(await Client.GetAsync(f.Root)))[0];
        pending.GetProperty("diff").EnumerateArray()
            .Single(x => x.GetProperty("field").GetString() == "bchOrganizationDocumentId")
            .GetProperty("after").GetString().Should().Be("BCH.pdf");
        await Post(f, $"/{id}/decision", body);
        var change = await WithDbAsync(db => db.ConstructionPreparationChanges.SingleAsync(x => x.Id == id));
        change.DecidedByUserId.Should().Be(standIn.Id);
        await Login(Author);
        var options = await ReadJsonAsync(await Client.GetAsync(f.Root + "/options"));
        options.GetProperty("variationOrders")[0].GetProperty("preparationVersions")[0].GetInt32().Should().Be(2);
    }

    private async Task Unchanged(Fixture f)
    {
        var current = await WithDbAsync(db => db.ConstructionPreparations
            .SingleAsync(x => x.OperationalProjectId == f.Project));
        current.Status.Should().Be(ConstructionPreparationStatus.InConstruction);
        current.Version.Should().Be(1);
        current.BchOrganizationDocumentId.Should().BeNull();
    }
}
