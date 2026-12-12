using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// Who may prepare the Cổng 1 assessment (PH-01): the opportunity owner, or someone who may view all
/// opportunities (Trưởng bộ phận Kinh doanh, admins). Another Sales person may not.
/// </summary>
public sealed class OpportunityAssessmentAccessTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Theory]
    [InlineData("SALE", "SALE", true)]
    [InlineData("SALE", "TENDER_QS", false)]
    [InlineData("DEPT_HEAD:CRM", "SALE", true)]
    [InlineData("ADMIN", "SALE", true)]
    public async Task SaveAssessment_IsOpenToTheOwnerAndToWhoMayViewAll_NotToAnotherSale(
        string callerRole, string ownerRole, bool allowed)
    {
        var opportunityId = await WithDbAsync(async db =>
        {
            var customer = await PendingApprovalFixture.CustomerAsync(db);
            var opportunity = new Opportunity
            {
                Name = "Nhà xưởng Bình Dương",
                CustomerId = customer.Id,
                OwnerUserId = await PendingApprovalFixture.UserIdAsync(db, ownerRole),
                Stage = OpportunityStage.Qualification,
            };
            db.Opportunities.Add(opportunity);
            await db.SaveChangesAsync();
            return opportunity.Id;
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, callerRole));
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/opportunities/{opportunityId}/assessment")
        {
            Content = JsonContent.Create(new SaveOpportunityAssessmentRequest
            {
                ExpectedContract = OpportunityExpectedContract.DesignBuildQuoted,
                CustomerRequirements = "Mở rộng xưởng 2.000 m2",
            }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));

        var response = await Client.SendAsync(request);

        if (allowed)
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            (await WithDbAsync(db => db.OpportunityAssessments.CountAsync(a => a.OpportunityId == opportunityId)))
                .Should().Be(1);
            return;
        }
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("OPPORTUNITY_ASSESSMENT_OWNER_ONLY");
        (await WithDbAsync(db => db.OpportunityAssessments.CountAsync(a => a.OpportunityId == opportunityId)))
            .Should().Be(0);
    }
}
