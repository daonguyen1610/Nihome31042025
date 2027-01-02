using NihomeBackend.IntegrationTests.Infrastructure;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// End-to-end coverage for <c>ShopDrawingsController</c> (NIH-116):
/// RBAC gating, CRUD round-trip, state transitions with the stricter
/// approve permission, and the bulk delete endpoint with partial success.
/// </summary>
public class ShopDrawingsControllerTests : IntegrationTestBase
{
    public ShopDrawingsControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task List_WithoutAuth_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/shop-drawings?designProjectId=1")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsSale_IsForbidden()
    {
        // SALE has no design.shop.* bundle.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync("/api/shop-drawings?designProjectId=1")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task List_AsDesign_ReturnsOkWithStatusCounts()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DESIGN_MANAGER"));
        var res = await Client.GetAsync($"/api/shop-drawings?designProjectId={projectId}");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);
        body.GetProperty("items").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Array);
        body.GetProperty("statusCounts").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Object);
    }

    [Fact]
    public async Task DisciplineScopedMember_ListDetailAndContent_HideOtherDisciplines()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();
        var architectureId = await CreateDrawingAsync(projectId, "architecture");
        var structureId = await CreateDrawingAsync(projectId, "structure");
        using (var file = CreateFileForm("restricted structure", "structure.pdf", "application/pdf"))
            (await Client.PostAsync($"/api/shop-drawings/{structureId}/upload", file)).EnsureSuccessStatusCode();
        await SeedDisciplineMemberAsync(projectId, "architecture");

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ARCHITECT"));
        var list = await Client.GetAsync($"/api/shop-drawings?designProjectId={projectId}");
        var body = await ReadJsonAsync(list);

        list.StatusCode.Should().Be(HttpStatusCode.OK);
        body.GetProperty("total").GetInt32().Should().Be(1);
        body.GetProperty("items")[0].GetProperty("id").GetInt32().Should().Be(architectureId);
        body.GetProperty("statusCounts").GetProperty("Drafting").GetInt32().Should().Be(1);
        (await Client.GetAsync($"/api/shop-drawings/{architectureId}"))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.GetAsync($"/api/shop-drawings/{structureId}"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync($"/api/shop-drawings/{structureId}/content"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Upload_UsesAuthenticatedContentRouteAndRejectsUnsupportedFiles()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();
        var drawingId = await CreateDrawingAsync(projectId, "architecture");

        using var invalidForm = CreateFileForm("invalid", "malware.exe", "application/octet-stream");
        (await Client.PostAsync($"/api/shop-drawings/{drawingId}/upload", invalidForm))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var validForm = CreateFileForm("shop drawing content", "shop-drawing.pdf", "application/pdf");
        var upload = await Client.PostAsync($"/api/shop-drawings/{drawingId}/upload", validForm);
        upload.StatusCode.Should().Be(HttpStatusCode.OK);
        var filePath = (await ReadJsonAsync(upload)).GetProperty("filePath").GetString();

        (await Client.GetAsync(filePath)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var content = await Client.GetAsync($"/api/shop-drawings/{drawingId}/content");
        content.StatusCode.Should().Be(HttpStatusCode.OK);
        (await content.Content.ReadAsStringAsync()).Should().Be("shop drawing content");

        (await Client.PostAsJsonAsync($"/api/shop-drawings/{drawingId}/status", new { status = "InReview" }))
            .EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/shop-drawings/{drawingId}/status", new { status = "Approved" }))
            .EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/shop-drawings/{drawingId}/status", new { status = "PendingIfc" }))
            .EnsureSuccessStatusCode();
        (await WithDbAsync(db => db.ShopDrawings.Where(item => item.Id == drawingId)
            .Select(item => item.ApprovedAt).SingleAsync())).Should().NotBeNull();
        using var replacementForm = CreateFileForm("replacement", "replacement.pdf", "application/pdf");
        var replacement = await Client.PostAsync($"/api/shop-drawings/{drawingId}/upload", replacementForm);
        replacement.EnsureSuccessStatusCode();
        var updated = await ReadJsonAsync(replacement);
        updated.GetProperty("status").GetString().Should().Be("Drafting");
        (await WithDbAsync(db => db.ShopDrawings.Where(item => item.Id == drawingId)
            .Select(item => item.ApprovedAt).SingleAsync())).Should().BeNull();
        (await Client.PostAsJsonAsync($"/api/shop-drawings/{drawingId}/status", new { status = "InReview" }))
            .EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/shop-drawings/{drawingId}/status", new { status = "Approved" }))
            .EnsureSuccessStatusCode();

        (await WithDbAsync(db => db.ShopDrawings.Where(item => item.Id == drawingId)
            .Select(item => item.ApprovedAt).SingleAsync())).Should().NotBeNull();

        using var anonymousClient = Factory.CreateClient();
        (await anonymousClient.GetAsync($"/api/shop-drawings/{drawingId}/content"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Create_HappyPath_AllocatesCode()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();

        var res = await Client.PostAsJsonAsync("/api/shop-drawings", new
        {
            designProjectId = projectId,
            disciplineCode = "architecture",
            constructionItem = "Móng cọc",
            title = $"Test drawing {Guid.NewGuid():N}",
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ReadJsonAsync(res);
        body.GetProperty("status").GetString().Should().Be("Drafting");
        body.GetProperty("drawingCode").GetString().Should().StartWith("KT-SD-");
        body.GetProperty("constructionItem").GetString().Should().Be("Móng cọc");
    }

    [Fact]
    public async Task Create_RejectsOwnerOutsideDesignTeam()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();
        var outsiderId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PROCUREMENT"])
            .Select(user => user.Id).SingleAsync());
        var response = await Client.PostAsJsonAsync("/api/shop-drawings", new
        {
            designProjectId = projectId,
            disciplineCode = "architecture",
            constructionItem = "Móng cọc",
            title = "Bản vẽ kết cấu móng NICON",
            ownerUserId = outsiderId,
        });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("đội ngũ");

        var drawingId = await CreateDrawingAsync(projectId, "architecture");
        var updated = await Client.PutAsJsonAsync($"/api/shop-drawings/{drawingId}", new
        {
            disciplineCode = "architecture",
            constructionItem = "Móng cọc",
            title = "Bản vẽ kết cấu móng NICON",
            ownerUserId = outsiderId,
        });
        updated.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var persistedOwner = await WithDbAsync(db => db.ShopDrawings.AsNoTracking()
            .Where(drawing => drawing.Id == drawingId).Select(drawing => drawing.OwnerUserId).SingleAsync());
        persistedOwner.Should().BeNull();
    }

    [Fact]
    public async Task Create_ProjectNotInShopStage_IsBadRequest()
    {
        // The auto-created project after DesignProject POST is at Concept stage.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var customerId = await FirstCustomerIdAsync();
        var operationalProjectId = await CreateOperationalProjectAsync(customerId);
        var proj = await DesignProjectCreateFixture.PostAsync(Client, new
        {
            name = $"Concept-stage {Guid.NewGuid():N}",
            customerId,
            operationalProjectId,
        });
        var projectId = (await ReadJsonAsync(proj)).GetProperty("id").GetInt32();

        var res = await Client.PostAsJsonAsync("/api/shop-drawings", new
        {
            designProjectId = projectId,
            disciplineCode = "architecture",
            constructionItem = "Móng cọc",
            title = "should fail",
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Mutations_EnforceProjectStage()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();
        var drawingId = await CreateDrawingAsync(projectId, "architecture");

        await WithDbAsync(async db =>
        {
            var project = await db.DesignProjects.FindAsync(projectId);
            project!.CurrentStage = DesignProjectStage.BasicDesign;
            await db.SaveChangesAsync();
        });
        await WithDbAsync(async db =>
        {
            var project = await db.DesignProjects.FindAsync(projectId);
            project!.CurrentStage = DesignProjectStage.Completed;
            await db.SaveChangesAsync();
        });
        (await Client.PutAsJsonAsync($"/api/shop-drawings/{drawingId}", new
        {
            disciplineCode = "architecture",
            constructionItem = "Closed stage",
            title = "Closed-stage update",
        })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.PostAsJsonAsync($"/api/shop-drawings/{drawingId}/status", new
        {
            status = "InReview",
        })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Transition_HappyPath_ToApproved()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();
        var id = await CreateDrawingAsync(projectId, "architecture");
        (await Client.PostAsJsonAsync($"/api/shop-drawings/{id}/status", new { status = "InReview" }))
            .EnsureSuccessStatusCode();
        var res = await Client.PostAsJsonAsync($"/api/shop-drawings/{id}/status", new { status = "Approved" });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(res)).GetProperty("status").GetString().Should().Be("Approved");
    }

    [Fact]
    public async Task Transition_InvalidStatus_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();
        var id = await CreateDrawingAsync(projectId, "architecture");
        var res = await Client.PostAsJsonAsync($"/api/shop-drawings/{id}/status", new { status = "Bogus" });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Transition_ReleasedNotReachable_IsBadRequest()
    {
        // Released is the exclusive output of the (future) IFC release flow.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();
        var id = await CreateDrawingAsync(projectId, "architecture");
        foreach (var s in new[] { "InReview", "Approved", "PendingIfc" })
        {
            (await Client.PostAsJsonAsync($"/api/shop-drawings/{id}/status", new { status = s }))
                .EnsureSuccessStatusCode();
        }
        var res = await Client.PostAsJsonAsync($"/api/shop-drawings/{id}/status", new { status = "Released" });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>The project's design manager (Chủ nhiệm thiết kế) is the seeded DESIGN_MANAGER.</summary>
    private Task SetDesignManagerAsync(int designProjectId) => WithDbAsync(async db =>
    {
        var managerId = await db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DESIGN_MANAGER"])
            .Select(user => user.Id).SingleAsync();
        (await db.DesignProjects.FindAsync(designProjectId))!.ProjectManagerUserId = managerId;
        await db.SaveChangesAsync();
    });

    private async Task<int> ArchitectDrawingAsync()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();
        await SetDesignManagerAsync(projectId);
        await SeedDisciplineMemberAsync(projectId, "architecture");
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ARCHITECT"));
        return await CreateDrawingAsync(projectId, "architecture");
    }

    private Task<HttpResponseMessage> CancelAsync(int drawingId, string? reason) =>
        Client.PostAsJsonAsync($"/api/shop-drawings/{drawingId}/cancel", new { reason });

    [Fact]
    public async Task Cancel_ByTheAuthorWithAReason_KeepsTheDrawingLockedAndFreesNothingElse()
    {
        var drawingId = await ArchitectDrawingAsync();

        var res = await CancelAsync(drawingId, "Lập nhầm hạng mục");

        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(res);
        body.GetProperty("status").GetString().Should().Be("Cancelled");
        body.GetProperty("cancelReason").GetString().Should().Be("Lập nhầm hạng mục");
        using var form = CreateFileForm("late", "late.pdf", "application/pdf");
        (await Client.PostAsync($"/api/shop-drawings/{drawingId}/upload", form))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.PostAsJsonAsync($"/api/shop-drawings/{drawingId}/status", new { status = "InReview" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.DeleteAsync($"/api/shop-drawings/{drawingId}"))
            .StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task Cancel_ByTheDesignManager_Works_ButAnotherActorWithAccessIsRefused()
    {
        var drawingId = await ArchitectDrawingAsync();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var refused = await CancelAsync(drawingId, "Trùng bản vẽ");
        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("DESIGN_CANCEL_NOT_ALLOWED");
        (await WithDbAsync(db => db.ShopDrawings.Where(d => d.Id == drawingId).Select(d => d.Status).SingleAsync()))
            .Should().Be(ShopDrawingStatus.Drafting);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DESIGN_MANAGER"));
        (await CancelAsync(drawingId, "Trùng bản vẽ")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Cancel_WithoutAReason_OrAfterRelease_IsRefusedWithAStableCode()
    {
        var drawingId = await ArchitectDrawingAsync();
        var noReason = await CancelAsync(drawingId, "  ");
        noReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(noReason)).GetProperty("code").GetString().Should().Be("DESIGN_CANCEL_REASON_REQUIRED");

        await WithDbAsync(async db =>
        {
            (await db.ShopDrawings.FindAsync(drawingId))!.Status = ShopDrawingStatus.Released;
            await db.SaveChangesAsync();
        });
        var released = await CancelAsync(drawingId, "Muộn rồi");
        released.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(released)).GetProperty("code").GetString().Should().Be("DESIGN_CANCEL_ALREADY_SENT");
    }

    [Fact]
    public async Task Cancel_AsSale_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await CancelAsync(1, "Không liên quan")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Sale_CannotCreate()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        var res = await Client.PostAsJsonAsync("/api/shop-drawings", new
        {
            designProjectId = projectId,
            disciplineCode = "architecture",
            constructionItem = "blocked",
            title = "blocked",
        });
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // -------- helpers --------

    /// <summary>
    /// Create a fresh DesignProject and seed the required setup stage.
    /// </summary>
    private async Task ReleaseDrawingAsync(int drawingId) => await WithDbAsync(async db =>
    {
        var drawing = await db.ShopDrawings.SingleAsync(item => item.Id == drawingId);
        drawing.Status = ShopDrawingStatus.Released;
        await db.SaveChangesAsync();
    });

    private Task<HttpResponseMessage> StartRevAsync(int drawingId, string reasonCode = "client-request", string note = "Khách đổi vị trí cột trục B") =>
        Client.PostAsJsonAsync($"/api/shop-drawings/{drawingId}/revisions", new { reasonCode, note });

    [Fact]
    public async Task CompletedDossier_RefusesNewAndApprovedDrawingRevisions()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();
        var drawingId = await CreateDrawingAsync(projectId, "architecture");
        await ReleaseDrawingAsync(drawingId);
        var revision = await StartRevAsync(drawingId);
        revision.EnsureSuccessStatusCode();
        var revisionId = (await ReadJsonAsync(revision)).GetProperty("id").GetInt32();
        await WithDbAsync(async db =>
        {
            var project = await db.DesignProjects.SingleAsync(item => item.Id == projectId);
            project.CurrentStage = DesignProjectStage.Completed;
            await db.SaveChangesAsync();
        });
        (await StartRevAsync(drawingId)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.PostAsJsonAsync($"/api/shop-drawings/{revisionId}/status", new { status = "Approved" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateRevision_OfAReleasedDrawing_KeepsTheCodeAndTheReleasedRowInForce()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();
        var drawingId = await CreateDrawingAsync(projectId, "structure");
        await ReleaseDrawingAsync(drawingId);
        var code = await WithDbAsync(db => db.ShopDrawings.Where(item => item.Id == drawingId).Select(item => item.DrawingCode).SingleAsync());

        var res = await StartRevAsync(drawingId);

        res.StatusCode.Should().Be(HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(res);
        body.GetProperty("drawingCode").GetString().Should().Be(code);
        body.GetProperty("revisionNumber").GetInt32().Should().Be(1);
        body.GetProperty("status").GetString().Should().Be("Drafting");
        body.GetProperty("supersedesShopDrawingId").GetInt32().Should().Be(drawingId);
        var old = await WithDbAsync(db => db.ShopDrawings.AsNoTracking().SingleAsync(item => item.Id == drawingId));
        (old.Status, old.SupersededAt).Should().Be((ShopDrawingStatus.Released, (DateTime?)null));
        (await WithDbAsync(db => db.DrawingRevisions.CountAsync(item =>
            item.TargetType == DrawingRevisionTargetType.ShopDrawing && item.TargetId == drawingId && item.ReasonCode == "client-request")))
            .Should().Be(1);
    }

    [Fact]
    public async Task CreateRevision_RefusesADrawingNotReleased_ASecondOpenRev_AndBadInput()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();
        var drawingId = await CreateDrawingAsync(projectId, "structure");

        var notReleased = await StartRevAsync(drawingId);
        notReleased.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(notReleased)).GetProperty("code").GetString().Should().Be("SHOP_REV_NOT_RELEASED");

        await ReleaseDrawingAsync(drawingId);
        var badReason = await StartRevAsync(drawingId, reasonCode: "khong-co");
        badReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(badReason)).GetProperty("code").GetString().Should().Be("SHOP_REV_REASON_INVALID");
        (await StartRevAsync(drawingId, note: " ")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.ShopDrawings.CountAsync(item => item.SupersedesShopDrawingId == drawingId))).Should().Be(0);

        (await StartRevAsync(drawingId)).StatusCode.Should().Be(HttpStatusCode.Created);
        var second = await StartRevAsync(drawingId);
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(second)).GetProperty("code").GetString().Should().Be("SHOP_REV_OPEN_EXISTS");
        (await WithDbAsync(db => db.ShopDrawings.CountAsync(item => item.SupersedesShopDrawingId == drawingId))).Should().Be(1);
    }

    [Fact]
    public async Task CreateRevision_AfterARejectedRev_CountsOnAndStartsANewOne()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();
        var drawingId = await CreateDrawingAsync(projectId, "structure");
        await ReleaseDrawingAsync(drawingId);
        var first = (await ReadJsonAsync(await StartRevAsync(drawingId))).GetProperty("id").GetInt32();
        await WithDbAsync(async db =>
        {
            (await db.ShopDrawings.SingleAsync(item => item.Id == first)).Status = ShopDrawingStatus.Rejected;
            await db.SaveChangesAsync();
        });

        var again = await StartRevAsync(drawingId);

        again.StatusCode.Should().Be(HttpStatusCode.Created, await again.Content.ReadAsStringAsync());
        (await ReadJsonAsync(again)).GetProperty("revisionNumber").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task CreateRevision_ARevCannotChangeItsDiscipline_AndAnOutsiderCannotStartOne()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var projectId = await CreateShopStageProjectAsync();
        var drawingId = await CreateDrawingAsync(projectId, "structure");
        await ReleaseDrawingAsync(drawingId);
        var revId = (await ReadJsonAsync(await StartRevAsync(drawingId))).GetProperty("id").GetInt32();

        var change = await Client.PutAsJsonAsync($"/api/shop-drawings/{revId}", new
        {
            disciplineCode = "architecture",
            constructionItem = "Móng cọc",
            title = "Đổi bộ môn",
        });
        change.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        Client.DefaultRequestHeaders.Authorization = null;
        (await StartRevAsync(drawingId)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await StartRevAsync(drawingId)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private async Task<int> CreateShopStageProjectAsync()
    {
        var customerId = await FirstCustomerIdAsync();
        var operationalProjectId = await CreateOperationalProjectAsync(customerId);
        var proj = await DesignProjectCreateFixture.PostAsync(Client, new
        {
            name = $"Shop-stage {Guid.NewGuid():N}",
            customerId,
            operationalProjectId,
        });
        proj.EnsureSuccessStatusCode();
        var projectId = (await ReadJsonAsync(proj)).GetProperty("id").GetInt32();

        await WithDbAsync(async db =>
        {
            var project = await db.DesignProjects.FindAsync(projectId);
            project!.CurrentStage = DesignProjectStage.ShopDrawing;
            await db.SaveChangesAsync();
        });
        return projectId;
    }

    private async Task<int> CreateOperationalProjectAsync(int customerId)
    {
        return await WithDbAsync<int>(async db =>
        {
            var designUserId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["DESIGN_MANAGER"])
                .Select(user => user.Id)
                .SingleAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-TEST-{Guid.NewGuid():N}",
                Name = "Shop drawing integration fixture",
                CustomerId = customerId,
                ProjectManagerUserId = designUserId,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            return project.Id;
        });
    }

    private async Task<int> CreateDrawingAsync(int projectId, string discipline, string constructionItem = "Móng cọc")
    {
        var res = await Client.PostAsJsonAsync("/api/shop-drawings", new
        {
            designProjectId = projectId,
            disciplineCode = discipline,
            constructionItem,
            title = $"{discipline} SD {Guid.NewGuid():N}",
        });
        res.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
    }

    private async Task SeedDisciplineMemberAsync(int designProjectId, string discipline)
    {
        await WithDbAsync(async db =>
        {
            var userId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["ARCHITECT"])
                .Select(user => user.Id)
                .SingleAsync();
            var operationalProjectId = await db.DesignProjects
                .Where(project => project.Id == designProjectId)
                .Select(project => project.OperationalProjectId!.Value)
                .SingleAsync();
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = operationalProjectId,
                DesignProjectId = designProjectId,
                UserId = userId,
                Position = "Architect",
                StartedAt = DateTime.UtcNow.AddDays(-1),
                CreatedByUserId = userId,
                UpdatedByUserId = userId,
                Roles =
                [
                    new OperationalProjectMemberRole
                    {
                        RoleCode = ProjectTeamRoleCode.Architect,
                        Scope = ProjectRoleScope.Discipline,
                        ScopeValue = discipline,
                        StartedAt = DateTime.UtcNow.AddDays(-1),
                    },
                ],
            });
            await db.SaveChangesAsync();
        });
    }

    private static MultipartFormDataContent CreateFileForm(string content, string fileName, string contentType)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        return form;
    }

    private async Task<int> FirstCustomerIdAsync()
    {
        return await WithDbAsync<int>(async db =>
        {
            var existing = await db.Customers.OrderBy(c => c.Id).FirstOrDefaultAsync();
            if (existing != null) return existing.Id;
            var customer = new Customer
            {
                Name = "Shop Test Customer " + Guid.NewGuid().ToString("N")[..6],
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
