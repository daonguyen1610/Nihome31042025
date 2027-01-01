using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// Issue #512: a new Rev of a released drawing goes through the same review chain, and when it is
/// released the drawing it replaces is no longer in force on site, with its file and row left alone.
/// </summary>
public partial class IfcReleasesControllerTests
{
    [Fact]
    public async Task ReleasingANewRev_ExpiresTheOldDrawing_LeavesItsRowAndTellsTheTaskOwner()
    {
        var (projectId, releaseId) = await CompleteDraftAsync();
        await OkStepAsync(Preparer, releaseId, "submit");
        await OkStepAsync(ChuNhiem, releaseId, "approve");
        await OkStepAsync(ProjectManager, releaseId, "approve");
        var oldId = await WithDbAsync(db => db.IfcReleaseItems.Where(x => x.IfcReleaseId == releaseId).Select(x => x.ShopDrawingId).SingleAsync());
        var oldItemId = await WithDbAsync(db => db.IfcReleaseItems.Where(x => x.IfcReleaseId == releaseId).Select(x => x.Id).SingleAsync());
        var owner = await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, ProjectManager));
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var taskRes = await Client.PostAsJsonAsync("/api/construction-tasks", new
        {
            designProjectId = projectId,
            name = "Móng",
            plannedStart = "2026-06-01",
            plannedEnd = "2026-06-10",
            ownerUserId = owner,
        });
        taskRes.EnsureSuccessStatusCode();
        var taskId = (await ReadJsonAsync(taskRes)).GetProperty("id").GetInt32();
        var (packetOnly, outsider) = await WithDbAsync(async db =>
        {
            db.ConstructionTaskDrawings.Add(new ConstructionTaskDrawing { ConstructionTaskId = taskId, IfcReleaseItemId = oldItemId, CreatedByUserId = owner });
            // The owner is also on the old packet, so the dedupe is tested; a second person is only on the packet.
            var other = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["ARCHITECT"]).Select(user => user.Id).SingleAsync();
            var stranger = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["TENDER_QS"]).Select(user => user.Id).SingleAsync();
            db.IfcReleaseRecipients.AddRange(
                new IfcReleaseRecipient { IfcReleaseId = releaseId, RecipientUserId = owner, Name = "PM", RecipientTypeCode = "main-contractor" },
                new IfcReleaseRecipient { IfcReleaseId = releaseId, RecipientUserId = other, Name = "KTS", RecipientTypeCode = "main-contractor" });
            await db.SaveChangesAsync();
            return (other, stranger);
        });

        // The Rev goes through the drawing review, the customer's review round and the IFC chain again.
        var rev = await Client.PostAsJsonAsync($"/api/shop-drawings/{oldId}/revisions", new { reasonCode = "internal-error", note = "Sai cao độ móng" });
        rev.StatusCode.Should().Be(HttpStatusCode.Created, await rev.Content.ReadAsStringAsync());
        var revId = (await ReadJsonAsync(rev)).GetProperty("id").GetInt32();
        (await Client.PostAsJsonAsync($"/api/shop-drawings/{revId}/status", new { status = "InReview" })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/shop-drawings/{revId}/status", new { status = "Approved" })).EnsureSuccessStatusCode();
        (await WithDbAsync(db => db.ShopDrawings.Where(x => x.Id == oldId).Select(x => x.SupersededAt).SingleAsync())).Should().BeNull();
        await CreateClientApprovedDesignReviewAsync(projectId, DesignReviewStage.ShopDrawing, revId);
        var draft = await Client.PostAsJsonAsync("/api/ifc-releases", new { designProjectId = projectId, title = "Rev 1 móng" });
        var revReleaseId = (await ReadJsonAsync(draft)).GetProperty("id").GetInt32();
        (await Client.PostAsJsonAsync($"/api/ifc-releases/{revReleaseId}/items", new { shopDrawingIds = new[] { revId } })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/ifc-releases/{revReleaseId}/recipients", new { name = "ABC Corp", recipientTypeCode = "main-contractor" })).EnsureSuccessStatusCode();
        await OkStepAsync(Preparer, revReleaseId, "submit");
        await OkStepAsync(ChuNhiem, revReleaseId, "approve");
        (await ReadJsonAsync(await OkStepAsync(ProjectManager, revReleaseId, "approve"))).GetProperty("status").GetString().Should().Be("Released");

        var old = await WithDbAsync(db => db.ShopDrawings.AsNoTracking().SingleAsync(x => x.Id == oldId));
        (old.Status, old.SupersededAt.HasValue).Should().Be((ShopDrawingStatus.Released, true));
        var told = await WithDbAsync(db => db.Notifications.Where(x => x.TemplateCode == "design-ifc.revision-released").Select(x => x.UserId).ToListAsync());
        told.Count(x => x == owner).Should().Be(1);
        told.Count(x => x == packetOnly).Should().Be(1);
        told.Should().NotContain(outsider);
    }

    // Issue #750: a pin keeps the exact released version it was placed on, through a new Rev and a reopen.
    [Fact]
    public async Task PunchPinOnRevA_StillOpensRevABytes_AfterRevBIsReleasedAndThePunchReopens()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var (projectId, draftDrawing, _) = await CreateShopStageProjectWithApprovedDrawingAsync();
        using (var form = new MultipartFormDataContent { { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes($"ShopDrawing:{draftDrawing}")), "file", "rev-a.pdf" } })
        {
            var uploadedA = await Client.PostAsync($"/api/shop-drawings/{draftDrawing}/upload", form);
            uploadedA.StatusCode.Should().Be(HttpStatusCode.OK, await uploadedA.Content.ReadAsStringAsync());
        }
        foreach (var status in new[] { "InReview", "Approved" })
            (await Client.PostAsJsonAsync($"/api/shop-drawings/{draftDrawing}/status", new { status })).EnsureSuccessStatusCode();
        var releaseId = await CreateFullDraftAsync(projectId, draftDrawing);
        await OkStepAsync(Preparer, releaseId, "submit");
        await OkStepAsync(ChuNhiem, releaseId, "approve");
        await OkStepAsync(ProjectManager, releaseId, "approve");
        var (itemA, drawingA, pathA, operationalProjectId) = await WithDbAsync(db => db.IfcReleaseItems
            .Where(x => x.IfcReleaseId == releaseId)
            .Select(x => new ValueTuple<int, int, string, int>(x.Id, x.ShopDrawingId, x.ShopDrawing.FilePath!,
                x.ShopDrawing.DesignProject.OperationalProjectId!.Value))
            .SingleAsync());
        var root = Factory.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>().ContentRootPath;
        var bytesA = await File.ReadAllBytesAsync(Path.Combine(root, "wwwroot", pathA.TrimStart('/')));

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var created = await Client.PostAsJsonAsync("/api/punch-items",
            new { operationalProjectId, title = "Lệch bu lông neo móng", severity = "High" });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var punch = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();
        Task<HttpResponseMessage> Pin(int item, decimal x, int cycle = 0) =>
            Client.PostAsJsonAsync($"/api/punch-items/{punch}/pins", new { ifcReleaseItemId = item, reopenCycle = cycle, page = 1, x, y = 0.5m });
        (await Pin(itemA, 0.2m)).EnsureSuccessStatusCode();
        foreach (var status in new[] { "InProgress", "Fixed" })
            (await Client.PostAsJsonAsync($"/api/punch-items/{punch}/status", new { status })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/punch-items/{punch}/verify", new { rootCause = "Construction" })).EnsureSuccessStatusCode();

        // Rev B goes through the whole chain with its own file.
        var rev = await Client.PostAsJsonAsync($"/api/shop-drawings/{drawingA}/revisions", new { reasonCode = "internal-error", note = "Sai cao độ" });
        rev.StatusCode.Should().Be(HttpStatusCode.Created);
        var revId = (await ReadJsonAsync(rev)).GetProperty("id").GetInt32();
        // The approval fixture records this content as the file the client approved.
        var bytesB = System.Text.Encoding.UTF8.GetBytes($"ShopDrawing:{revId}");
        using (var form = new MultipartFormDataContent { { new ByteArrayContent(bytesB), "file", "rev-b.pdf" } })
        {
            var uploaded = await Client.PostAsync($"/api/shop-drawings/{revId}/upload", form);
            uploaded.StatusCode.Should().Be(HttpStatusCode.OK, await uploaded.Content.ReadAsStringAsync());
        }
        foreach (var status in new[] { "InReview", "Approved" })
            (await Client.PostAsJsonAsync($"/api/shop-drawings/{revId}/status", new { status })).EnsureSuccessStatusCode();
        await CreateClientApprovedDesignReviewAsync(projectId, DesignReviewStage.ShopDrawing, revId);
        var draft = await Client.PostAsJsonAsync("/api/ifc-releases", new { designProjectId = projectId, title = "Rev 1" });
        var revReleaseId = (await ReadJsonAsync(draft)).GetProperty("id").GetInt32();
        (await Client.PostAsJsonAsync($"/api/ifc-releases/{revReleaseId}/items", new { shopDrawingIds = new[] { revId } })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/ifc-releases/{revReleaseId}/recipients", new { name = "ABC Corp", recipientTypeCode = "main-contractor" })).EnsureSuccessStatusCode();
        await OkStepAsync(Preparer, revReleaseId, "submit");
        await OkStepAsync(ChuNhiem, revReleaseId, "approve");
        await OkStepAsync(ProjectManager, revReleaseId, "approve");
        var itemB = await WithDbAsync(db => db.IfcReleaseItems.Where(x => x.IfcReleaseId == revReleaseId).Select(x => x.Id).SingleAsync());

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        (await Client.PostAsJsonAsync($"/api/punch-items/{punch}/status", new { status = "Open" })).EnsureSuccessStatusCode();
        (await Pin(itemA, 0.4m, cycle: 1)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Pin(itemB, 0.6m, cycle: 1)).EnsureSuccessStatusCode();

        var evidence = await ReadJsonAsync(await Client.GetAsync($"/api/punch-items/{punch}/evidence"));
        evidence.GetProperty("drawings").EnumerateArray().Select(x => x.GetProperty("ifcReleaseItemId").GetInt32())
            .Should().Equal(itemB);
        var pins = evidence.GetProperty("pins").EnumerateArray().ToList();
        pins.Select(x => (x.GetProperty("ifcReleaseItemId").GetInt32(), x.GetProperty("reopenCycle").GetInt32()))
            .Should().Equal((itemB, 1), (itemA, 0));
        pins[1].GetProperty("drawing").GetProperty("supersededAt").ValueKind.Should().NotBe(System.Text.Json.JsonValueKind.Null);
        async Task<byte[]> Plan(int item) => await Client.GetByteArrayAsync($"/api/punch-items/{punch}/plans/{item}/content");
        (await Plan(itemA)).Should().Equal(bytesA);
        (await Plan(itemB)).Should().Equal(bytesB);

        // Changed or missing bytes of the old version fail closed; Rev B is not served in their place.
        var diskA = Path.Combine(root, "wwwroot", pathA.TrimStart('/'));
        await File.WriteAllBytesAsync(diskA, bytesB);
        (await Client.GetAsync($"/api/punch-items/{punch}/plans/{itemA}/content")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        File.Delete(diskA);
        (await Client.GetAsync($"/api/punch-items/{punch}/plans/{itemA}/content")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
