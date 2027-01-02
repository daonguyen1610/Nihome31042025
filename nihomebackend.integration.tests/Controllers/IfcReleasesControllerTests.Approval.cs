using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// The approval chain of an IFC packet through the real endpoints, run as the people who do it:
/// the design head sends, the Chủ nhiệm checks, the project's PM approves last and issues the packet.
/// Who sees a waiting packet and who decides for an absent approver is covered in
/// <c>PendingApprovalsControllerTests</c>.
/// </summary>
public partial class IfcReleasesControllerTests
{
    private const string Preparer = IfcApprovalTestHelper.Preparer;
    private const string ChuNhiem = IfcApprovalTestHelper.ChuNhiem;
    private const string ProjectManager = IfcApprovalTestHelper.ProjectManager;

    /// <summary>A complete draft: client-approved drawing, one recipient; the dossier's approvers are assigned.</summary>
    private async Task<(int ProjectId, int ReleaseId)> CompleteDraftAsync()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var (projectId, approvedId, _) = await CreateShopStageProjectWithApprovedDrawingAsync();
        return (projectId, await CreateFullDraftAsync(projectId, approvedId));
    }

    private Task<HttpResponseMessage> StepAsync(string role, int releaseId, string action, string? reason = null) =>
        IfcApprovalTestHelper.StepAsync(Client, Factory.Services, role, releaseId, action, reason);

    private async Task<HttpResponseMessage> OkStepAsync(string role, int releaseId, string action)
    {
        var response = await StepAsync(role, releaseId, action);
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"{role} {action}: {await response.Content.ReadAsStringAsync()}");
        return response;
    }

    private async Task<string> StatusOfAsync(int releaseId) =>
        await WithDbAsync(db => db.IfcReleases.Where(x => x.Id == releaseId).Select(x => x.Status.ToString()).SingleAsync());

    private static async Task<string?> CodeOfAsync(HttpResponseMessage response) =>
        (await ReadJsonAsync(response)).GetProperty("code").GetString();

    private async Task AssertRefusedAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodeOfAsync(response)).Should().Be(code);
    }

    [Fact]
    public async Task Chain_SendCheckApprove_ReleasesOnThePmsApproval()
    {
        var (_, releaseId) = await CompleteDraftAsync();

        (await ReadJsonAsync(await OkStepAsync(Preparer, releaseId, "submit"))).GetProperty("status").GetString()
            .Should().Be("PendingCheck");
        (await ReadJsonAsync(await OkStepAsync(ChuNhiem, releaseId, "approve"))).GetProperty("status").GetString()
            .Should().Be("PendingApproval");
        var released = await ReadJsonAsync(await OkStepAsync(ProjectManager, releaseId, "approve"));

        released.GetProperty("status").GetString().Should().Be("Released");
        released.GetProperty("decisions").GetArrayLength().Should().Be(3);
        var pm = await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, ProjectManager));
        released.GetProperty("issuedByUserId").GetInt32().Should().Be(pm);
    }

    [Fact]
    public async Task ApprovalChain_ListsTwoStepsWithPeopleToPick_AndNoBlocker()
    {
        var (_, releaseId) = await CompleteDraftAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, Preparer));

        var response = await Client.GetAsync($"/api/ifc-releases/{releaseId}/approval-chain");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var chain = await ReadJsonAsync(response);
        chain.GetProperty("steps").GetArrayLength().Should().Be(2);
        // Nobody is named yet: the sender picks one holder of each step's permission.
        chain.GetProperty("steps")[0].GetProperty("candidates").GetArrayLength().Should().BeGreaterThan(0);
        chain.GetProperty("steps")[1].GetProperty("candidates").GetArrayLength().Should().BeGreaterThan(0);
        chain.GetProperty("blockers").GetArrayLength().Should().Be(0);
        chain.GetProperty("steps")[0].GetProperty("candidates")[0].GetProperty("roleName").GetString()
            .Should().NotBeNullOrWhiteSpace("the picker shows each candidate's role");
    }

    [Fact]
    public async Task ChuNhiemWhoSends_HasNobodyElseToCheck_BecauseTheSenderIsNeverOffered()
    {
        var (_, releaseId) = await CompleteDraftAsync();

        await AssertRefusedAsync(await StepAsync(ChuNhiem, releaseId, "submit"), "APPROVAL_NO_HOLDER");
        (await StatusOfAsync(releaseId)).Should().Be("Draft");
    }

    [Fact]
    public async Task Approve_ByTheOneWhoSentIt_IsRefusedAsNotTheirTurn()
    {
        var (_, releaseId) = await CompleteDraftAsync();
        await OkStepAsync(Preparer, releaseId, "submit");

        await AssertRefusedAsync(await StepAsync(Preparer, releaseId, "approve"), "IFC_NOT_YOUR_TURN");
        (await StatusOfAsync(releaseId)).Should().Be("PendingCheck");
    }

    [Fact]
    public async Task Submit_RequiresCurrentSignedAcceptanceAndAcceptsItsReplacement()
    {
        var (projectId, releaseId) = await CompleteDraftAsync();
        var (reviewId, replacementId) = await WithDbAsync(async db =>
        {
            var review = await db.DesignReviews.Include(item => item.ClientAcceptanceDocument)
                .Include(item => item.Documents).ThenInclude(item => item.ProjectDocument)
                .SingleAsync(item => item.DesignProjectId == projectId);
            var invalid = review.ClientAcceptanceDocument!;
            invalid.SyncStatus = ProjectDocumentSyncStatus.Failed;
            review.Documents.Single().ProjectDocument.SourceSlot = "file";
            var replacement = new ProjectDocument
            {
                OperationalProjectId = invalid.OperationalProjectId,
                Category = invalid.Category,
                SourceModule = invalid.SourceModule,
                SourceEntityType = invalid.SourceEntityType,
                SourceRecordId = invalid.SourceRecordId,
                LocalPath = "/files/project-documents/BB-02-replacement.pdf",
                OriginalFileName = "BB-02-replacement.pdf",
                ContentType = "application/pdf",
                Sha256 = new string('e', 64),
                SyncStatus = ProjectDocumentSyncStatus.Synced,
                CreatedByUserId = invalid.CreatedByUserId,
                UpdatedByUserId = invalid.UpdatedByUserId,
            };
            db.ProjectDocuments.Add(replacement);
            await db.SaveChangesAsync();
            return (review.Id, replacement.Id);
        });

        await AssertRefusedAsync(await StepAsync(Preparer, releaseId, "submit"), "DESIGN_STAGE_ACCEPTANCE_NOT_SYNCED");
        (await StatusOfAsync(releaseId)).Should().Be("Draft");

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var route = $"/api/design-projects/{projectId}/reviews/complete-stage";
        var preview = await ReadJsonAsync(await Client.GetAsync($"{route}?stage=ShopDrawing"));
        var signedOn = new DateOnly(2026, 10, 21);
        using var request = new HttpRequestMessage(HttpMethod.Post, route);
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        request.Content = JsonContent.Create(new
        {
            stage = "ShopDrawing",
            decision = "ClientApproved",
            files = preview.GetProperty("files"),
            latestNonDraftReviewId = reviewId,
            clientAcceptanceDocumentId = replacementId,
            clientAcceptanceSignedBy = "Đại diện khách hàng",
            clientAcceptanceSignedOn = signedOn,
        });
        using var result = await Client.SendAsync(request);
        result.StatusCode.Should().Be(HttpStatusCode.OK, await result.Content.ReadAsStringAsync());
        (await ReadJsonAsync(result)).GetProperty("reusedReview").GetBoolean().Should().BeFalse();
        var replacementReview = await WithDbAsync(db => db.DesignReviews.AsNoTracking()
            .SingleAsync(item => item.DesignProjectId == projectId && item.Id != reviewId));
        replacementReview.ClientAcceptanceDocumentId.Should().Be(replacementId);
        replacementReview.ClientAcceptanceSignedAt.Should().Be(
            new DateTime(2026, 10, 20, 17, 0, 0, DateTimeKind.Utc));
        (await ReadJsonAsync(await OkStepAsync(Preparer, releaseId, "submit"))).GetProperty("status")
            .GetString().Should().Be("PendingCheck");
    }

    [Fact]
    public async Task Submit_WithoutAPickedApprover_IsRefusedAndThePacketStaysADraft()
    {
        var (_, releaseId) = await CompleteDraftAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, Preparer));
        var rowVersion = await IfcApprovalTestHelper.RowVersionAsync(Factory.Services, releaseId);

        var response = await Client.PostAsJsonAsync($"/api/ifc-releases/{releaseId}/submit",
            new { rowVersion, approverUserIds = Array.Empty<int>() });

        await AssertRefusedAsync(response, "IFC_APPROVER_NOT_CHOSEN");
        (await StatusOfAsync(releaseId)).Should().Be("Draft");
    }

    [Fact]
    public async Task Submit_WhenNobodyIsInAStepsRoles_IsRefusedAndNamesTheStep()
    {
        var (_, releaseId) = await CompleteDraftAsync();
        var original = await WithDbAsync(async db =>
        {
            var flow = await db.WorkflowConfigs.SingleAsync(w =>
                w.Module == NihomeBackend.Services.ApprovalDecisionRules.IfcModule && w.Action == NihomeBackend.Services.ApprovalDecisionRules.IfcAction);
            var steps = flow.StepsJson;
            flow.StepsJson = steps.Replace("\"PM\"", "\"ROLE_NOBODY_HOLDS\"");
            await db.SaveChangesAsync();
            return steps;
        });
        try
        {
            var response = await StepAsync(Preparer, releaseId, "submit");

            await AssertRefusedAsync(response, "APPROVAL_NO_HOLDER");
            (await StatusOfAsync(releaseId)).Should().Be("Draft");
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                var flow = await db.WorkflowConfigs.SingleAsync(w =>
                    w.Module == NihomeBackend.Services.ApprovalDecisionRules.IfcModule && w.Action == NihomeBackend.Services.ApprovalDecisionRules.IfcAction);
                flow.StepsJson = original;
                await db.SaveChangesAsync();
                return 0;
            });
        }
    }

    [Fact]
    public async Task Submit_WhenTheClientApprovalIsNoLongerThere_IsRefused()
    {
        var (projectId, releaseId) = await CompleteDraftAsync();
        await WithDbAsync(async db =>
        {
            var review = await db.DesignReviews.SingleAsync(r => r.DesignProjectId == projectId);
            review.Status = DesignReviewStatus.Draft;
            await db.SaveChangesAsync();
        });

        await AssertRefusedAsync(await StepAsync(Preparer, releaseId, "submit"), "IFC_CLIENT_APPROVAL_MISSING");
        (await StatusOfAsync(releaseId)).Should().Be("Draft");
    }

    [Fact]
    public async Task Return_NeedsAReason_AndSendsThePacketBackToDraft()
    {
        var (_, releaseId) = await CompleteDraftAsync();
        await OkStepAsync(Preparer, releaseId, "submit");

        await AssertRefusedAsync(await StepAsync(ChuNhiem, releaseId, "return", "   "), "IFC_RETURN_REASON_REQUIRED");
        (await StatusOfAsync(releaseId)).Should().Be("PendingCheck");
        var returned = await ReadJsonAsync(await StepAsync(ChuNhiem, releaseId, "return", "Thiếu bản vẽ chi tiết móng trục A-3."));

        returned.GetProperty("status").GetString().Should().Be("Draft");
        await WithDbAsync(async db =>
        {
            (await db.IfcReleases.SingleAsync(x => x.Id == releaseId)).ApprovalStepsJson.Should().BeNull();
            (await db.IfcReleaseDecisions.SingleAsync(d => d.IfcReleaseId == releaseId && d.Action == IfcReleaseDecisionActions.Return))
                .Reason.Should().Be("Thiếu bản vẽ chi tiết móng trục A-3.");
        });
    }

    [Fact]
    public async Task Withdraw_OnlyTheOneWhoSentItDoesIt_AndTheNextSendStartsAgainAtChuNhiem()
    {
        var (_, releaseId) = await CompleteDraftAsync();
        await OkStepAsync(Preparer, releaseId, "submit");
        await OkStepAsync(ChuNhiem, releaseId, "approve");

        await AssertRefusedAsync(await StepAsync(ChuNhiem, releaseId, "withdraw"), "IFC_WITHDRAW_NOT_AUTHOR");
        (await ReadJsonAsync(await OkStepAsync(Preparer, releaseId, "withdraw"))).GetProperty("status").GetString()
            .Should().Be("Draft");
        (await ReadJsonAsync(await OkStepAsync(Preparer, releaseId, "submit"))).GetProperty("status").GetString()
            .Should().Be("PendingCheck");
    }

    [Fact]
    public async Task PendingPacket_CannotBeEdited_UntilItIsWithdrawnOrReturned()
    {
        var (_, releaseId) = await CompleteDraftAsync();
        await OkStepAsync(Preparer, releaseId, "submit");

        var edited = await Client.PutAsJsonAsync($"/api/ifc-releases/{releaseId}", new { title = "Đổi tên khi đang chờ" });

        await AssertRefusedAsync(edited, "IFC_PENDING_LOCKED");
    }

    [Fact]
    public async Task Decision_WithAStaleOrMissingVersion_IsRefusedAndNothingChanges()
    {
        var (_, releaseId) = await CompleteDraftAsync();
        await OkStepAsync(Preparer, releaseId, "submit");
        var staleVersion = await IfcApprovalTestHelper.RowVersionAsync(Factory.Services, releaseId);
        await OkStepAsync(ChuNhiem, releaseId, "approve");

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, ProjectManager));
        var stale = await Client.PostAsJsonAsync($"/api/ifc-releases/{releaseId}/approve", new { rowVersion = staleVersion });
        var missing = await Client.PostAsJsonAsync($"/api/ifc-releases/{releaseId}/approve", new { });

        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await StatusOfAsync(releaseId)).Should().Be("PendingApproval");
    }
}
