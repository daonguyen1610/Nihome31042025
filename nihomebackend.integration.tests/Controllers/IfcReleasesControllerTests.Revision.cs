using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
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
}
