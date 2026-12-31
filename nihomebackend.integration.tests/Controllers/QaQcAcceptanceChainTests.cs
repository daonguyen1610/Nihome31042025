using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>Issue 521: a QA/QC dossier goes preparer, site commander, Phòng CM, owner, each step by its own role.</summary>
public sealed class QaQcAcceptanceChainTests : IntegrationTestBase
{
    public QaQcAcceptanceChainTests(NihomeWebApplicationFactory factory) : base(factory) { }

    private sealed record Setup(int ProjectId, int DossierId, long DocumentId, int CommanderId);

    private async Task<Setup> CreateAsync() => await WithDbAsync(async db =>
    {
        int Id(string role) => db.Users.Single(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[role]).Id;
        var pm = Id("PM"); var qa = Id("SITE_QAQC"); var cht = Id("SITE_COMMANDER");
        var customer = new Customer { Name = "QA/QC chain " + Guid.NewGuid().ToString("N")[..8], SourceCode = "referral", RelationshipStatus = CustomerRelationshipStatus.InProgress, Type = CustomerType.Company };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        var project = new OperationalProject { Code = $"PJ-QA-{Guid.NewGuid():N}"[..30], Name = "QA/QC acceptance chain", CustomerId = customer.Id, ProjectManagerUserId = pm, CreatedByUserId = pm };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        foreach (var user in new[] { qa, cht })
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = user,
                Position = "Site",
                StartedAt = DateTime.UtcNow.AddDays(-30),
                CreatedByUserId = pm,
                UpdatedByUserId = pm,
            });
        var template = new QaQcTemplate { Code = "T-" + Guid.NewGuid().ToString("N")[..6], NameVi = "Mẫu", Name = "T", NameZh = "T", NameJa = "T", IsPublished = true };
        var dossier = new QaQcDossier
        {
            OperationalProjectId = project.Id,
            Code = "QA-CHAIN-01",
            QaQcTemplate = template,
            Title = "Nghiệm thu cốt thép",
            WbsCode = "1",
            CreatedByUserId = qa,
            LastEditedByUserId = qa,
        };
        var scan = new ProjectDocument { OperationalProjectId = project.Id, OriginalFileName = "bien-ban-ky.pdf", LocalPath = "/files/bien-ban-ky.pdf", Category = ProjectDocumentCategory.ConstructionAcceptance };
        db.QaQcDossiers.Add(dossier);
        db.ProjectDocuments.Add(scan);
        await db.SaveChangesAsync();
        return new Setup(project.Id, dossier.Id, scan.Id, cht);
    });

    private async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(string role, Setup s, string action, object payload)
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
        var rowVersion = await WithDbAsync(db => db.QaQcDossiers.Where(x => x.Id == s.DossierId).Select(x => Convert.ToBase64String(x.RowVersion)).SingleAsync());
        var body = JsonSerializer.SerializeToElement(payload);
        var merged = body.EnumerateObject().ToDictionary(x => x.Name, x => (object?)x.Value);
        merged["rowVersion"] = rowVersion;
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/operational-projects/{s.ProjectId}/construction/qa-qc/dossiers/{s.DossierId}/{action}")
        { Content = JsonContent.Create(merged) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var response = await Client.SendAsync(request);
        return (response.StatusCode, await ReadJsonAsync(response));
    }

    private Task<QaQcDossierStatus> StatusAsync(Setup s) => WithDbAsync(db => db.QaQcDossiers.Where(x => x.Id == s.DossierId).Select(x => x.Status).SingleAsync());

    private async Task<bool> WaitingForAsync(string role, string source, Setup s)
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
        var list = (await Client.GetFromJsonAsync<PendingApprovalsResponse>("/api/my-work/approvals", new JsonSerializerOptions(JsonSerializerDefaults.Web)))!;
        return list.Items.Any(x => x.Source == source && x.Id == s.DossierId);
    }

    // The service reads "today" in the configured display zone (default UTC+7), not UTC.
    private static string Today() => DateTime.UtcNow.AddHours(7).ToString("yyyy-MM-dd");

    [Fact]
    public async Task Dossier_goes_through_every_step_as_the_role_that_performs_it()
    {
        var s = await CreateAsync();

        var noCht = await PostAsync("SITE_QAQC", s, "submit", new { });
        noCht.Status.Should().Be(HttpStatusCode.BadRequest);
        noCht.Body.GetProperty("code").GetString().Should().Be(QaQcAcceptanceCodes.NoSiteManager);

        await WithDbAsync(async db =>
        {
            db.CmScheduleBaselines.Add(new CmScheduleBaseline { OperationalProjectId = s.ProjectId, Version = 1, Status = "Published", SiteManagerUserId = s.CommanderId });
            await db.SaveChangesAsync();
        });
        (await PostAsync("SITE_QAQC", s, "submit", new { })).Status.Should().Be(HttpStatusCode.OK);
        (await StatusAsync(s)).Should().Be(QaQcDossierStatus.PendingSiteCheck);
        (await WaitingForAsync("SITE_COMMANDER", PendingApprovalSources.QaQcSiteCheck, s)).Should().BeTrue();
        (await WaitingForAsync("SITE_QAQC", PendingApprovalSources.QaQcSiteCheck, s)).Should().BeFalse();

        var skipped = await PostAsync("PM", s, "cm-decision", new { approved = true, reason = "Đạt" });
        skipped.Body.GetProperty("code").GetString().Should().Be(QaQcAcceptanceCodes.NotInStep);

        (await PostAsync("SITE_COMMANDER", s, "site-check", new { approved = true })).Status.Should().Be(HttpStatusCode.OK);
        (await WaitingForAsync("PM", PendingApprovalSources.QaQcCmReview, s)).Should().BeTrue();
        (await PostAsync("PM", s, "cm-decision", new { approved = true, reason = "Đạt" })).Status.Should().Be(HttpStatusCode.OK);
        (await StatusAsync(s)).Should().Be(QaQcDossierStatus.InternallyAccepted);

        var future = await PostAsync("SITE_COMMANDER", s, "owner-invite", new { invitedDate = DateTime.UtcNow.AddDays(3).ToString("yyyy-MM-dd") });
        future.Body.GetProperty("code").GetString().Should().Be(QaQcAcceptanceCodes.DateOutOfRange);
        (await PostAsync("SITE_COMMANDER", s, "owner-invite", new { invitedDate = Today() })).Status.Should().Be(HttpStatusCode.OK);

        var today = Today();
        var noScan = await PostAsync("SITE_COMMANDER", s, "owner-result", new { accepted = true, resultDate = today });
        noScan.Body.GetProperty("code").GetString().Should().Be(QaQcAcceptanceCodes.SignedScanRequired);
        var accepted = await PostAsync("SITE_COMMANDER", s, "owner-result", new { accepted = true, resultDate = today, signedDocumentId = s.DocumentId });
        accepted.Status.Should().Be(HttpStatusCode.OK);
        accepted.Body.GetProperty("status").GetString().Should().Be("OwnerAccepted");
        accepted.Body.GetProperty("reviews").GetArrayLength().Should().Be(5);
    }

    [Fact]
    public async Task Owner_rejection_returns_the_dossier_to_draft_and_keeps_the_earlier_result()
    {
        var s = await CreateAsync();
        await WithDbAsync(async db =>
        {
            db.CmScheduleBaselines.Add(new CmScheduleBaseline { OperationalProjectId = s.ProjectId, Version = 1, Status = "Published", SiteManagerUserId = s.CommanderId });
            var dossier = await db.QaQcDossiers.SingleAsync(x => x.Id == s.DossierId);
            dossier.Status = QaQcDossierStatus.PendingOwner;
            dossier.OwnerInvitedDate = DateTime.UtcNow.Date;
            await db.SaveChangesAsync();
        });
        var reject = await PostAsync("SITE_COMMANDER", s, "owner-result", new { accepted = false, resultDate = Today(), comment = "Chưa đủ tuổi bê tông" });
        reject.Status.Should().Be(HttpStatusCode.OK);
        (await StatusAsync(s)).Should().Be(QaQcDossierStatus.Draft);
        (await WithDbAsync(db => db.QaQcDossierReviews.CountAsync(x => x.QaQcDossierId == s.DossierId && x.Action == QaQcReviewAction.OwnerRejected))).Should().Be(1);
    }

    [Fact]
    public async Task Site_check_is_refused_for_a_user_who_is_not_the_projects_site_commander()
    {
        var s = await CreateAsync();
        await WithDbAsync(async db =>
        {
            var pm = await db.Users.SingleAsync(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"]);
            db.OperationalProjectMembers.Add(new OperationalProjectMember { OperationalProjectId = s.ProjectId, UserId = pm.Id, Position = "Site", StartedAt = DateTime.UtcNow.AddDays(-30), CreatedByUserId = pm.Id, UpdatedByUserId = pm.Id });
            db.CmScheduleBaselines.Add(new CmScheduleBaseline { OperationalProjectId = s.ProjectId, Version = 1, Status = "Published", SiteManagerUserId = pm.Id });
            (await db.QaQcDossiers.SingleAsync(x => x.Id == s.DossierId)).Status = QaQcDossierStatus.PendingSiteCheck;
            await db.SaveChangesAsync();
        });
        var result = await PostAsync("SITE_COMMANDER", s, "site-check", new { approved = true });
        result.Status.Should().Be(HttpStatusCode.BadRequest);
        result.Body.GetProperty("code").GetString().Should().Be(QaQcAcceptanceCodes.NotSiteManager);
        (await StatusAsync(s)).Should().Be(QaQcDossierStatus.PendingSiteCheck);
    }
}
