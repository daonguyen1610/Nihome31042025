using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using System.Net;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class DesignApprovalInboxControllerTests : IntegrationTestBase
{
    public DesignApprovalInboxControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Theory]
    [InlineData("/api/design-approval-inbox/summary")]
    [InlineData("/api/design-approval-inbox/tasks")]
    [InlineData("/api/design-approval-inbox/reviews")]
    public async Task Get_RequiresSignInButNoModulePermission(string url)
    {
        (await Client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // The inbox only lists work addressed to the caller.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "USER"));
        (await Client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Lists_ArePagedAndEmptyForSomeoneWithNoDesignWork()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "USER"));

        var summary = await ReadJsonAsync(await Client.GetAsync("/api/design-approval-inbox/summary"));
        var tasks = await ReadJsonAsync(await Client.GetAsync("/api/design-approval-inbox/tasks?page=2&pageSize=5"));

        summary.GetProperty("taskCount").GetInt32().Should().Be(0);
        summary.GetProperty("reviewCount").GetInt32().Should().Be(0);
        summary.GetProperty("dossiers").GetArrayLength().Should().Be(0);
        tasks.GetProperty("page").GetInt32().Should().Be(2);
        tasks.GetProperty("pageSize").GetInt32().Should().Be(5);
        tasks.GetProperty("total").GetInt32().Should().Be(0);
        tasks.GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task ReviewInbox_ListsAddressedInternalReviewAndDropsItAfterReturn()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "USER"));
        var recipientId = UserIdOf(Client);
        var review = await WithDbAsync(async db =>
        {
            var managerId = await db.Users.Where(user => user.Id != recipientId).Select(user => user.Id).FirstAsync();
            var customer = new Customer { Name = "Design inbox customer" };
            var design = new DesignProject
            {
                ProjectCode = $"INBOX-{Guid.NewGuid():N}"[..20],
                Name = "Design inbox fixture",
                Customer = customer,
                ProjectManagerUserId = managerId,
            };
            var internalReview = new DesignReview
            {
                DesignProject = design,
                Stage = DesignReviewStage.Concept,
                RevisionNumber = 1,
                Title = "Addressed to inbox",
                DesignManagerUserId = managerId,
                Status = DesignReviewStatus.InternalReview,
                InternalSubmittedAt = DateTime.UtcNow,
                CreatedByUserId = managerId,
                UpdatedByUserId = managerId,
                Recipients = [new DesignReviewRecipient { UserId = recipientId }],
            };
            db.DesignReviews.Add(internalReview);
            await db.SaveChangesAsync();
            return internalReview;
        });
        var route = $"/api/design-approval-inbox/reviews?designProjectId={review.DesignProjectId}";
        var addressed = await ReadJsonAsync(await Client.GetAsync(route));
        addressed.GetProperty("items")[0].GetProperty("reviewId").GetInt32().Should().Be(review.Id);
        await WithDbAsync(async db =>
        {
            var returned = await db.DesignReviews.SingleAsync(item => item.Id == review.Id);
            returned.Status = DesignReviewStatus.ReturnedInternally;
            await db.SaveChangesAsync();
        });
        var closed = await ReadJsonAsync(await Client.GetAsync(route));
        closed.GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Reviews_RejectUnknownStageAndOversizedPages()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "USER"));

        var stage = await Client.GetAsync("/api/design-approval-inbox/reviews?stage=Permit");
        stage.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await stage.Content.ReadAsStringAsync()).Should().Contain("Giai đoạn không hợp lệ");
        (await Client.GetAsync("/api/design-approval-inbox/tasks?pageSize=500"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
