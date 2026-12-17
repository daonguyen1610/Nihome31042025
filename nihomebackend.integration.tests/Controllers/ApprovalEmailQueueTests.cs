using System.Text.Json;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class ApprovalEmailQueueTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task List_ShowsWhoIsCopiedOnEachQueuedEmail()
    {
        string[] cc = ["cc.one@example.test", "cc.two@example.test"];
        var id = await WithDbAsync(async db =>
        {
            var row = new ApprovalEmail
            {
                TemplateCode = "design-review.internal-requested",
                RefEntityType = "DesignReview",
                RefEntityId = 1,
                ToUserId = 1,
                ToEmail = "to.person@example.test",
                CcEmailsJson = JsonSerializer.Serialize(cc),
                Subject = "Queue CC check",
                Body = "<p>x</p>",
            };
            db.ApprovalEmails.Add(row);
            await db.SaveChangesAsync();
            return row.Id;
        });
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);

        var list = await ReadJsonAsync(await Client.GetAsync("/api/approval-emails?skip=0&take=50"));

        var item = list.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetInt64() == id);
        JsonSerializer.Deserialize<string[]>(item.GetProperty("ccEmailsJson").GetString()!).Should().Equal(cc);
    }
}
