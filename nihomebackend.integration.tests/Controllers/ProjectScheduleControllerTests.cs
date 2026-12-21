using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class ProjectScheduleControllerTests : IntegrationTestBase
{
    public ProjectScheduleControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Submit_RequiresTheEmailPreviewBeforeQueueing()
    {
        var projectId = await CreateProjectAsync(await UserIdAsync("PM"));
        var approverId = await UserIdAsync("DEPT_HEAD:CRM");
        await AuthenticateAsync("SUPER_ADMIN");
        using var createdResponse = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions",
            RevisionPayload(), $"schedule-create-{Guid.NewGuid():N}");
        var revision = (await ReadJsonAsync(createdResponse)).GetProperty("revisions")[0];
        var revisionId = revision.GetProperty("id").GetInt32();

        using var submittedResponse = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/submit",
            new { approverUserId = approverId, rowVersion = revision.GetProperty("rowVersion").GetString() },
            $"schedule-submit-without-preview-{Guid.NewGuid():N}");

        submittedResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await submittedResponse.Content.ReadAsStringAsync()).Should().Contain("Hãy xem trước email");
        (await EmailsAsync(revisionId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Submit_RejectsPreviewAfterRecipientChangesAndQueuesFreshPreview()
    {
        var projectId = await CreateProjectAsync(await UserIdAsync("PM"));
        var approverId = await UserIdAsync("DEPT_HEAD:CRM");
        await AuthenticateAsync("SUPER_ADMIN");
        using var createdResponse = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions",
            RevisionPayload(), $"schedule-create-{Guid.NewGuid():N}");
        var revision = (await ReadJsonAsync(createdResponse)).GetProperty("revisions")[0];
        var revisionId = revision.GetProperty("id").GetInt32();
        var rowVersion = revision.GetProperty("rowVersion").GetString();
        var previewPath = $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/email-preview?action=Submit&recipientUserId={approverId}";
        using var originalPreviewResponse = await Client.GetAsync(previewPath);
        var originalToken = (await ReadJsonAsync(originalPreviewResponse)).GetProperty("previewToken").GetString();
        var originalEmail = await WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == approverId);
            var email = user.Email;
            user.Email = $"schedule-{Guid.NewGuid():N}@example.com";
            await db.SaveChangesAsync();
            return email;
        });
        try
        {
            using var staleResponse = await SendJsonWithKeyAsync(HttpMethod.Post,
                $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/submit",
                new { approverUserId = approverId, rowVersion, previewToken = originalToken },
                $"schedule-submit-stale-preview-{Guid.NewGuid():N}");
            staleResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await EmailsAsync(revisionId)).Should().BeEmpty();
            (await WithDbAsync(db => db.ProjectScheduleRevisions.AsNoTracking()
                .SingleAsync(item => item.Id == revisionId))).Status.Should().Be(ProjectScheduleRevisionStatus.Draft);

            using var freshPreviewResponse = await Client.GetAsync(previewPath);
            var freshPreview = await ReadJsonAsync(freshPreviewResponse);
            var freshToken = freshPreview.GetProperty("previewToken").GetString();
            using var submitted = await SendJsonWithKeyAsync(HttpMethod.Post,
                $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/submit",
                new { approverUserId = approverId, rowVersion, previewToken = freshToken },
                $"schedule-submit-fresh-preview-{Guid.NewGuid():N}");
            submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
            var queued = (await EmailsAsync(revisionId)).Single();
            queued.ToEmail.Should().Be(freshPreview.GetProperty("emails")[0].GetProperty("toEmail").GetString());
            queued.Body.Should().Be(freshPreview.GetProperty("emails")[0].GetProperty("body").GetString());
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                var user = await db.Users.SingleAsync(item => item.Id == approverId);
                user.Email = originalEmail;
                await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task SubmitAndApprove_PublishesRevisionAndQueuesDurableApprovalEmail()
    {
        var projectId = await CreateProjectAsync(await UserIdAsync("PM"));
        var approverId = await UserIdAsync("DEPT_HEAD:CRM");
        var approver = await WithDbAsync(db => db.Users.AsNoTracking()
            .Where(user => user.Id == approverId).Select(user => new { user.Email, user.FullName }).SingleAsync());
        await AuthenticateAsync("SUPER_ADMIN");

        using var createdResponse = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions",
            RevisionPayload(), $"schedule-create-{Guid.NewGuid():N}");
        createdResponse.StatusCode.Should().Be(HttpStatusCode.OK,
            await createdResponse.Content.ReadAsStringAsync());
        var created = await ReadJsonAsync(createdResponse);
        created.GetProperty("hasSignedUpstreamContract").GetBoolean().Should().BeFalse();
        var revision = created.GetProperty("revisions")[0];
        revision.GetProperty("status").GetString().Should().Be("Draft");
        revision.GetProperty("version").GetInt32().Should().Be(1);
        revision.GetProperty("items").GetArrayLength().Should().Be(2);
        var revisionId = revision.GetProperty("id").GetInt32();
        var approverOptions = created.GetProperty("approverOptions").EnumerateArray()
            .Select(option => option.GetProperty("userId").GetInt32()).ToList();
        approverOptions.Should().Contain(approverId);
        created.GetProperty("approverOptions").EnumerateArray()
            .Single(option => option.GetProperty("userId").GetInt32() == approverId)
            .GetProperty("roleName").GetString().Should().NotBeNullOrWhiteSpace("the picker shows each approver's role");

        using var previewResponse = await Client.GetAsync(
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/email-preview?action=Submit&recipientUserId={approverId}");
        previewResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var previewResult = await ReadJsonAsync(previewResponse);
        var preview = previewResult.GetProperty("emails")[0];
        var previewToken = previewResult.GetProperty("previewToken").GetString();
        preview.GetProperty("toEmail").GetString().Should().Be(approver.Email);
        preview.GetProperty("body").GetString().Should().Contain(WebUtility.HtmlEncode("Công trình tiến độ tổng thể"));

        using var wrongPreviewResponse = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/submit",
            new { approverUserId = approverId, rowVersion = revision.GetProperty("rowVersion").GetString(), previewToken = "invalid" },
            $"schedule-submit-invalid-preview-{Guid.NewGuid():N}");
        wrongPreviewResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await EmailsAsync(revisionId)).Should().BeEmpty();

        using var submittedResponse = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/submit",
            new { approverUserId = approverId, rowVersion = revision.GetProperty("rowVersion").GetString(), previewToken },
            $"schedule-submit-{Guid.NewGuid():N}");
        submittedResponse.StatusCode.Should().Be(HttpStatusCode.OK,
            await submittedResponse.Content.ReadAsStringAsync());
        var submitted = await ReadJsonAsync(submittedResponse);
        var submittedRevision = submitted.GetProperty("revisions")[0];
        submittedRevision.GetProperty("status").GetString().Should().Be("PendingApproval");
        submittedRevision.GetProperty("approverUserId").GetInt32().Should().Be(approverId);

        var queued = await EmailsAsync(revisionId);
        var queuedApproval = queued.Should().ContainSingle().Subject;
        queuedApproval.TemplateCode.Should().Be(ProjectScheduleNotifier.Requested);
        queuedApproval.ToEmail.Should().Be(approver.Email);
        queuedApproval.Subject.Should().Contain("Yêu cầu duyệt tiến độ tổng thể");
        queuedApproval.Body.Should().Contain("<table role=\"presentation\"");
        queuedApproval.Body.Should().Contain("PJ-");
        queuedApproval.Body.Should().Contain(WebUtility.HtmlEncode(approver.FullName));
        queuedApproval.Body.Should().NotContain("{{");
        queuedApproval.Body.Should().Be(preview.GetProperty("body").GetString());
        queuedApproval.Subject.Should().Be(preview.GetProperty("subject").GetString());
        queuedApproval.Status.Should().Be(ApprovalEmail.Pending);

        await AuthenticateAsync("DEPT_HEAD:CRM");
        using var publicationPreviewResponse = await Client.GetAsync(
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/email-preview?action=Publish");
        publicationPreviewResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var publicationToken = (await ReadJsonAsync(publicationPreviewResponse)).GetProperty("previewToken").GetString();
        using var missingPublicationPreview = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/review",
            new { decision = "Approve", rowVersion = submittedRevision.GetProperty("rowVersion").GetString() },
            $"schedule-approve-without-preview-{Guid.NewGuid():N}");
        missingPublicationPreview.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await missingPublicationPreview.Content.ReadAsStringAsync()).Should().Contain("Hãy xem trước email");
        (await WithDbAsync(db => db.ProjectScheduleRevisions.AsNoTracking()
            .SingleAsync(item => item.Id == revisionId))).Status.Should().Be(ProjectScheduleRevisionStatus.PendingApproval);
        using var approvedResponse = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/review",
            new { decision = "Approve", comment = "Đồng ý phát hành", rowVersion = submittedRevision.GetProperty("rowVersion").GetString(), previewToken = publicationToken },
            $"schedule-approve-{Guid.NewGuid():N}");
        approvedResponse.StatusCode.Should().Be(HttpStatusCode.OK,
            await approvedResponse.Content.ReadAsStringAsync());
        var approved = await ReadJsonAsync(approvedResponse);
        approved.GetProperty("publishedRevisionId").GetInt32().Should().Be(revisionId);
        approved.GetProperty("revisions")[0].GetProperty("status").GetString().Should().Be("Published");
        // The decision keeps the request already queued: the shared worker sends what was queued.
        (await EmailsAsync(revisionId)).Should().ContainSingle(email => email.TemplateCode == ProjectScheduleNotifier.Requested);
    }

    [Fact]
    public async Task RemovedEmailReviewEndpoints_AreGone()
    {
        var projectId = await CreateProjectAsync(await UserIdAsync("PM"));
        await AuthenticateAsync("PM");
        (await Client.GetAsync($"/api/operational-projects/{projectId}/master-schedule/emails/needs-review"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var resolve = await Client.PostAsJsonAsync(
            $"/api/operational-projects/{projectId}/master-schedule/emails/1/resolve", new { decision = "Retry" });
        resolve.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task CrmAuthorSends_ResendsToAnotherApprover_ThenTheApproverRejects()
    {
        var projectId = await CreateProjectAsync(await UserIdAsync("PM"));
        var (authorId, headId) = (await UserIdAsync("SALE"), await UserIdAsync("DEPT_HEAD:CRM"));
        var firstApproverId = await WithDbAsync(async db =>
        {
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = projectId,
                UserId = authorId,
                Position = "Kinh doanh",
                StartedAt = DateTime.UtcNow.AddDays(-1),
            });
            // A second head of CRM, so the author can move the waiting schedule to the seeded one.
            var head = await db.Users.AsNoTracking().SingleAsync(user => user.Id == headId);
            var other = new ApplicationUser
            {
                Email = $"crm-head-{Guid.NewGuid():N}@example.test",
                FullName = "Phó phòng Kinh doanh",
                PhoneNumber = "0987654321",
                Role = head.Role,
                RoleEntityId = head.RoleEntityId,
                DepartmentRoleGroupId = head.DepartmentRoleGroupId,
                IsActive = true,
            };
            db.Users.Add(other);
            await db.SaveChangesAsync();
            return other.Id;
        });

        await AuthenticateAsync("SALE");
        using var createdResponse = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions", RevisionPayload(), $"schedule-create-{Guid.NewGuid():N}");
        createdResponse.StatusCode.Should().Be(HttpStatusCode.OK, await createdResponse.Content.ReadAsStringAsync());
        var revision = (await ReadJsonAsync(createdResponse)).GetProperty("revisions")[0];
        var revisionId = revision.GetProperty("id").GetInt32();
        var pending = await SubmitAsync(projectId, revisionId, firstApproverId, revision.GetProperty("rowVersion").GetString()!);
        await SubmitAsync(projectId, revisionId, headId, pending.GetProperty("rowVersion").GetString()!);

        var emails = await EmailsAsync(revisionId);
        // Each person gets one email: the old approver the notice, the new one the request that copies the author.
        emails.Should().ContainSingle(e => e.TemplateCode == ProjectScheduleNotifier.Reassigned && e.ToUserId == firstApproverId)
            .Which.CcEmailsJson.Should().Be("[]");
        emails.Should().ContainSingle(e => e.TemplateCode == ProjectScheduleNotifier.Requested && e.ToUserId == headId)
            .Which.CcEmailsJson.Should().Contain(TestDataSeeder.BusinessRoleEmail("SALE"));

        await AuthenticateAsync("DEPT_HEAD:CRM");
        var current = (await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}/master-schedule")))
            .GetProperty("revisions")[0];
        using var rejected = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/review",
            new { decision = "Reject", comment = "Mốc bàn giao chưa theo yêu cầu mới của chủ đầu tư", rowVersion = current.GetProperty("rowVersion").GetString() },
            $"schedule-reject-{Guid.NewGuid():N}");
        rejected.StatusCode.Should().Be(HttpStatusCode.OK, await rejected.Content.ReadAsStringAsync());
        var result = (await EmailsAsync(revisionId)).Single(e => e.TemplateCode == ProjectScheduleNotifier.Rejected);
        result.ToUserId.Should().Be(authorId);
        result.CcEmailsJson.Should().Contain(TestDataSeeder.BusinessRoleEmail("DEPT_HEAD:CRM"));
    }

    [Fact]
    public async Task MasterSchedule_EnforcesAuthorizationAndValidation()
    {
        var projectId = await CreateProjectAsync(await UserIdAsync("PM"));
        var approverId = await UserIdAsync("DEPT_HEAD:CRM");
        var otherApproverId = await UserIdAsync("BGD");

        Client.DefaultRequestHeaders.Authorization = null;
        (await Client.GetAsync($"/api/operational-projects/{projectId}/master-schedule"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var anonymousCreate = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions",
            RevisionPayload(), $"schedule-anon-{Guid.NewGuid():N}");
        anonymousCreate.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        await AuthenticateAsync("USER");
        (await Client.GetAsync($"/api/operational-projects/{projectId}/master-schedule"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var customerCreate = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions",
            RevisionPayload(), $"schedule-customer-{Guid.NewGuid():N}");
        customerCreate.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthenticateAsync("SUPER_ADMIN");
        // Each rejected create runs on its own project: the InMemory provider
        // used by these tests cannot roll back the draft row created before the
        // item validation fails.
        var duplicateProjectId = await CreateProjectAsync(await UserIdAsync("PM"));
        using var duplicateWbs = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{duplicateProjectId}/master-schedule/revisions",
            new
            {
                changeReason = "Trùng mã WBS",
                items = new object[]
                {
                    Item("1", "Móng", "2026-06-01", "2026-06-30", null, Guid.NewGuid()),
                    Item("1", "Thân", "2026-07-01", "2026-07-31", null, Guid.NewGuid()),
                },
            },
            $"schedule-duplicate-{Guid.NewGuid():N}");
        duplicateWbs.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var frameProjectId = await CreateProjectAsync(await UserIdAsync("PM"));
        var frameParent = Guid.NewGuid();
        using var outsideParentFrame = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{frameProjectId}/master-schedule/revisions",
            new
            {
                changeReason = "Con ngoài khung cha",
                items = new object[]
                {
                    Item("1", "Móng", "2026-06-01", "2026-06-30", null, frameParent),
                    Item("1.1", "Ép cọc", "2026-07-01", "2026-07-10", frameParent, Guid.NewGuid()),
                },
            },
            $"schedule-frame-{Guid.NewGuid():N}");
        outsideParentFrame.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var parentNode = Guid.NewGuid();
        var childNode = Guid.NewGuid();
        using var validCreate = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions",
            new
            {
                changeReason = "Thiết lập tiến độ tổng thể",
                items = new object[]
                {
                    Item("1", "Móng", "2026-06-01", "2026-06-30", null, parentNode),
                    Item("1.1", "Ép cọc", "2026-06-02", "2026-06-10", parentNode, childNode),
                },
            },
            $"schedule-valid-{Guid.NewGuid():N}");
        validCreate.StatusCode.Should().Be(HttpStatusCode.OK,
            await validCreate.Content.ReadAsStringAsync());
        var revision = (await ReadJsonAsync(validCreate)).GetProperty("revisions")[0];
        var revisionId = revision.GetProperty("id").GetInt32();
        var rowVersion = revision.GetProperty("rowVersion").GetString();
        using var validPreviewResponse = await Client.GetAsync(
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/email-preview?action=Submit&recipientUserId={approverId}");
        var validPreviewToken = (await ReadJsonAsync(validPreviewResponse)).GetProperty("previewToken").GetString();

        using var secondDraft = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions",
            RevisionPayload(), $"schedule-second-{Guid.NewGuid():N}");
        secondDraft.StatusCode.Should().Be(HttpStatusCode.Conflict);

        using var ineligibleApprover = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/submit",
            new { approverUserId = await UserIdAsync("PM"), rowVersion, previewToken = validPreviewToken },
            $"schedule-ineligible-{Guid.NewGuid():N}");
        ineligibleApprover.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ineligibleApprover.Content.ReadAsStringAsync())
            .Should().Contain("Người duyệt");

        using var staleSubmit = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/submit",
            new { approverUserId = approverId, rowVersion = "AAAAAAAAAAA=", previewToken = validPreviewToken },
            $"schedule-stale-{Guid.NewGuid():N}");
        staleSubmit.StatusCode.Should().Be(HttpStatusCode.Conflict);

        using var submit = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/submit",
            new { approverUserId = approverId, rowVersion, previewToken = validPreviewToken },
            $"schedule-submit-{Guid.NewGuid():N}");
        submit.StatusCode.Should().Be(HttpStatusCode.OK,
            await submit.Content.ReadAsStringAsync());
        var pendingRevision = (await ReadJsonAsync(submit)).GetProperty("revisions")[0];
        var pendingVersion = pendingRevision.GetProperty("rowVersion").GetString();

        await AuthenticateAsync("BGD");
        using var wrongReviewer = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/review",
            new { decision = "Approve", rowVersion = pendingVersion },
            $"schedule-wrong-reviewer-{Guid.NewGuid():N}");
        wrongReviewer.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.ProjectScheduleRevisions.AsNoTracking()
            .SingleAsync(item => item.Id == revisionId))).Status
            .Should().Be(ProjectScheduleRevisionStatus.PendingApproval);

        await AuthenticateAsync("DEPT_HEAD:CRM");
        using var rejectWithoutReason = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/review",
            new { decision = "Reject", rowVersion = pendingVersion },
            $"schedule-reject-empty-{Guid.NewGuid():N}");
        rejectWithoutReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var reject = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/review",
            new { decision = "Reject", comment = "Cần bổ sung mốc nghiệm thu", rowVersion = pendingVersion },
            $"schedule-reject-{Guid.NewGuid():N}");
        reject.StatusCode.Should().Be(HttpStatusCode.OK, await reject.Content.ReadAsStringAsync());
        (await ReadJsonAsync(reject)).GetProperty("revisions")[0].GetProperty("status")
            .GetString().Should().Be("Rejected");
        (await WithDbAsync(db => db.ProjectScheduleRevisions.AsNoTracking()
            .CountAsync(item => item.OperationalProjectId == projectId)))
            .Should().Be(1);
        otherApproverId.Should().BePositive();
    }

    [Fact]
    public async Task Publishing_WarnsAboutActiveDepartmentTasksOutsideTheFrameAndIgnoresDisabledOnes()
    {
        var projectId = await CreateProjectAsync(await UserIdAsync("PM"));
        var approverId = await UserIdAsync("DEPT_HEAD:CRM");
        await AuthenticateAsync("SUPER_ADMIN");
        using var createdResponse = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions",
            RevisionPayload(), $"schedule-create-{Guid.NewGuid():N}");
        createdResponse.StatusCode.Should().Be(HttpStatusCode.OK,
            await createdResponse.Content.ReadAsStringAsync());
        var revision = (await ReadJsonAsync(createdResponse)).GetProperty("revisions")[0];
        var revisionId = revision.GetProperty("id").GetInt32();
        var nodeId = revision.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("wbsCode").GetString() == "1.1")
            .GetProperty("nodeId").GetGuid();
        var (packageId, taskId) = await SeedLinkedDepartmentTaskAsync(projectId, nodeId);

        var submitPreviewPath =
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/email-preview?action=Submit&recipientUserId={approverId}";
        var submitToken = (await ReadJsonAsync(await Client.GetAsync(submitPreviewPath)))
            .GetProperty("previewToken").GetString();
        using var submitted = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/submit",
            new
            {
                approverUserId = approverId,
                rowVersion = revision.GetProperty("rowVersion").GetString(),
                previewToken = submitToken,
            }, $"schedule-submit-linked-{Guid.NewGuid():N}");
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        var pendingVersion = (await ReadJsonAsync(submitted)).GetProperty("revisions")[0]
            .GetProperty("rowVersion").GetString();

        var schedulePath = $"/api/operational-projects/{projectId}/master-schedule";
        var publishPreviewPath = $"{schedulePath}/revisions/{revisionId}/email-preview?action=Publish";
        async Task<int> WarningCountAsync()
        {
            var warnings = (await ReadJsonAsync(await Client.GetAsync(schedulePath))).GetProperty("revisions")[0]
                .GetProperty("linkedTaskWarnings");
            return warnings.ValueKind == System.Text.Json.JsonValueKind.Null ? 0 : warnings.GetArrayLength();
        }
        (await WarningCountAsync()).Should().Be(1);
        await AuthenticateAsync("DEPT_HEAD:CRM");
        var seenWithWarning = await ReadJsonAsync(await Client.GetAsync(publishPreviewPath));
        seenWithWarning.GetProperty("linkedTaskWarnings").GetArrayLength().Should().Be(1);

        await AuthenticateAsync("SUPER_ADMIN");
        var package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        var taskRowVersion = package.GetProperty("tasks").EnumerateArray()
            .Single(item => item.GetProperty("id").GetInt32() == taskId)
            .GetProperty("rowVersion").GetString();
        using var disabled = await SendJsonWithKeyAsync(HttpMethod.Delete,
            $"/api/work-packages/{packageId}/tasks/{taskId}",
            new { rowVersion = taskRowVersion }, $"work-task-disable-{Guid.NewGuid():N}");
        disabled.StatusCode.Should().Be(HttpStatusCode.NoContent,
            await disabled.Content.ReadAsStringAsync());

        await AuthenticateAsync("DEPT_HEAD:CRM");
        (await WarningCountAsync()).Should().Be(0);
        // The list changed after the approver looked at it, so they have to look again (FR-077).
        using var stale = await SendJsonWithKeyAsync(HttpMethod.Post, $"{schedulePath}/revisions/{revisionId}/review",
            new
            {
                decision = "Approve",
                rowVersion = pendingVersion,
                previewToken = seenWithWarning.GetProperty("previewToken").GetString(),
            }, $"schedule-approve-stale-{Guid.NewGuid():N}");
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict, await stale.Content.ReadAsStringAsync());
        var freshPublishToken = (await ReadJsonAsync(await Client.GetAsync(publishPreviewPath)))
            .GetProperty("previewToken").GetString();
        using var approved = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/review",
            new
            {
                decision = "Approve",
                comment = "Đã vô hiệu công việc phòng ban không còn làm",
                rowVersion = pendingVersion,
                previewToken = freshPublishToken,
            }, $"schedule-approve-after-disable-{Guid.NewGuid():N}");
        approved.StatusCode.Should().Be(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync());
        (await ReadJsonAsync(approved)).GetProperty("revisions")[0].GetProperty("status").GetString()
            .Should().Be("Published");
    }

    // NICON answer 11 (19/11/2026): the master schedule also comes from the system's Excel template.
    [Fact]
    public async Task ExcelTemplate_FilledIn_ImportsAsADraftOfTheMasterSchedule()
    {
        var salesManager = await UserIdAsync("DEPT_HEAD:CRM");
        var projectId = await CreateProjectAsync(salesManager);
        await AuthenticateAsync("DEPT_HEAD:CRM");

        using var template = await Client.GetAsync(
            $"/api/operational-projects/{projectId}/master-schedule/import-template?language=vi");
        template.StatusCode.Should().Be(HttpStatusCode.OK, await template.Content.ReadAsStringAsync());
        template.Content.Headers.ContentType!.MediaType.Should()
            .Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        var filled = FillTemplate(await template.Content.ReadAsByteArrayAsync(),
            ["1", "Thiết kế", null, "01/12/2026", "31/01/2027", null, null, null, null],
            ["1.1", "Thiết kế cơ sở", null, "01/12/2026", "31/12/2026", null, null, "01/12/2026", "25/12/2026"],
            ["1.2", "Thiết kế chi tiết", null, "02/01/2027", "31/01/2027", null, "1.1 FS+1", null, null]);

        using var imported = await UploadScheduleAsync(projectId, filled, "tien-do-nha-xuong.xlsx");

        imported.StatusCode.Should().Be(HttpStatusCode.OK, await imported.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(imported);
        body.GetProperty("sourceName").GetString().Should().Be("tien-do-nha-xuong.xlsx");
        var items = body.GetProperty("items").EnumerateArray().ToList();
        items.Select(item => item.GetProperty("wbsCode").GetString()).Should().Equal("1", "1.1", "1.2");
        items[1].GetProperty("parentNodeId").GetString().Should().Be(items[0].GetProperty("nodeId").GetString());
        var link = items[2].GetProperty("predecessors")[0];
        link.GetProperty("predecessorNodeId").GetString().Should().Be(items[1].GetProperty("nodeId").GetString());
        link.GetProperty("type").GetString().Should().Be("FS");
        link.GetProperty("lagDays").GetInt32().Should().Be(1);
        items[1].GetProperty("baselineEnd").GetString().Should().Be("2026-12-25");
        // Nothing is saved until the planner saves the draft.
        (await WithDbAsync(db => db.ProjectScheduleRevisions.CountAsync(item => item.OperationalProjectId == projectId)))
            .Should().Be(0);
    }

    [Fact]
    public async Task ExcelImport_ReportsEveryBadRowAndSavesNothing()
    {
        var projectId = await CreateProjectAsync(await UserIdAsync("DEPT_HEAD:CRM"));
        await AuthenticateAsync("DEPT_HEAD:CRM");
        using var template = await Client.GetAsync($"/api/operational-projects/{projectId}/master-schedule/import-template");
        var filled = FillTemplate(await template.Content.ReadAsByteArrayAsync(),
            ["1", "Móng", null, "05/02/2027", "01/02/2027", null, null, null, null],
            ["2", "Thân", null, "06/02/2027", "20/02/2027", null, "9 FS", null, null]);

        using var response = await UploadScheduleAsync(projectId, filled, "tien-do-loi.xlsx");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var message = (await ReadJsonAsync(response)).GetProperty("message").GetString();
        message.Should().Contain("Dòng 3").And.Contain("Dòng 4").And.Contain("chưa có gì thay đổi");
    }

    [Fact]
    public async Task ExcelTemplateAndImport_NeedTheScheduleAuthorRight()
    {
        var projectId = await CreateProjectAsync(await UserIdAsync("PM"));
        await AuthenticateAsync("WAREHOUSE");

        (await Client.GetAsync($"/api/operational-projects/{projectId}/master-schedule/import-template"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var upload = await UploadScheduleAsync(projectId, [0x50, 0x4B, 0x03, 0x04], "tien-do.xlsx");
        upload.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private static byte[] FillTemplate(byte[] template, params string?[][] rows)
    {
        using var workbook = new ClosedXML.Excel.XLWorkbook(new MemoryStream(template));
        var sheet = workbook.Worksheet(1);
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                if (rows[r][c] is { } value) sheet.Cell(MasterScheduleExcelImporter.FirstDataRow + r, c + 1).Value = value;
        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    private Task<HttpResponseMessage> UploadScheduleAsync(int projectId, byte[] content, string fileName)
    {
        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(content), "file", fileName);
        return Client.PostAsync($"/api/operational-projects/{projectId}/master-schedule/import", form);
    }

    [Fact]
    public async Task PublishingAShrunkItem_WarnsAboutOpenWorkOutsideItAndKeepsTheList()
    {
        var projectId = await CreateProjectAsync(await UserIdAsync("PM"));
        var (saleId, headId) = (await UserIdAsync("SALE"), await UserIdAsync("DEPT_HEAD:CRM"));
        var nodeId = await WithDbAsync(async db =>
        {
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = projectId,
                UserId = saleId,
                Position = "Kinh doanh",
                StartedAt = DateTime.UtcNow.AddDays(-1),
            });
            return await ScheduleFrameFixture.PublishAsync(
                db, projectId, saleId, new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31));
        });
        await SeedLinkedDepartmentTaskAsync(projectId, nodeId);
        var path = $"/api/operational-projects/{projectId}/master-schedule/revisions";
        await AuthenticateAsync("SALE");

        using var createdResponse = await SendJsonWithKeyAsync(HttpMethod.Post, path, new
        {
            changeReason = "Rút ngắn hạng mục ép cọc",
            items = new[] { Item("1.1", "Ép cọc", "2026-05-10", "2026-05-20", null, nodeId) },
        }, $"schedule-shrink-{Guid.NewGuid():N}");
        createdResponse.StatusCode.Should().Be(HttpStatusCode.OK, await createdResponse.Content.ReadAsStringAsync());
        var draft = (await ReadJsonAsync(createdResponse)).GetProperty("revisions").EnumerateArray()
            .Single(item => item.GetProperty("status").GetString() == "Draft");
        draft.GetProperty("linkedTaskWarnings").GetArrayLength().Should().Be(1);
        var revisionId = draft.GetProperty("id").GetInt32();
        var submitted = await SubmitAsync(projectId, revisionId, headId, draft.GetProperty("rowVersion").GetString()!);

        await AuthenticateAsync("DEPT_HEAD:CRM");
        var previewToken = (await ReadJsonAsync(await Client.GetAsync($"{path}/{revisionId}/email-preview?action=Publish")))
            .GetProperty("previewToken").GetString();
        using var approved = await SendJsonWithKeyAsync(HttpMethod.Post, $"{path}/{revisionId}/review",
            new { decision = "Approve", rowVersion = submitted.GetProperty("rowVersion").GetString(), previewToken },
            $"schedule-approve-shrink-{Guid.NewGuid():N}");

        approved.StatusCode.Should().Be(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync());
        var warning = (await ReadJsonAsync(approved)).GetProperty("revisions").EnumerateArray()
            .Single(item => item.GetProperty("id").GetInt32() == revisionId)
            .GetProperty("linkedTaskWarnings").EnumerateArray().Single();
        warning.GetProperty("startsBeforeItem").GetBoolean().Should().BeTrue();
        warning.GetProperty("endsAfterItem").GetBoolean().Should().BeTrue();
        (await WithDbAsync(db => db.ProjectScheduleRevisions.AsNoTracking().SingleAsync(item => item.Id == revisionId)))
            .PublishedFrameWarningsJson.Should().NotBeNullOrEmpty();

        // The list names every department's tasks, so a reader who neither writes nor decides gets none.
        await AuthenticateAsync("PM");
        var seenByPm = (await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}/master-schedule")))
            .GetProperty("revisions").EnumerateArray().Single(item => item.GetProperty("id").GetInt32() == revisionId);
        seenByPm.GetProperty("linkedTaskWarnings").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
    }

    private Task<List<ApprovalEmail>> EmailsAsync(int revisionId) => WithDbAsync(db => db.ApprovalEmails.AsNoTracking()
        .Where(email => email.RefEntityType == ProjectScheduleNotifier.RefType && email.RefEntityId == revisionId).ToListAsync());

    private async Task<System.Text.Json.JsonElement> SubmitAsync(int projectId, int revisionId, int approverId, string rowVersion)
    {
        using var previewResponse = await Client.GetAsync(
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/email-preview?action=Submit&recipientUserId={approverId}");
        previewResponse.StatusCode.Should().Be(HttpStatusCode.OK, await previewResponse.Content.ReadAsStringAsync());
        var previewToken = (await ReadJsonAsync(previewResponse)).GetProperty("previewToken").GetString();
        using var submitted = await SendJsonWithKeyAsync(HttpMethod.Post,
            $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/submit",
            new { approverUserId = approverId, rowVersion, previewToken }, $"schedule-submit-{Guid.NewGuid():N}");
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        return (await ReadJsonAsync(submitted)).GetProperty("revisions").EnumerateArray()
            .Single(item => item.GetProperty("id").GetInt32() == revisionId);
    }

    private Task AuthenticateAsync(string roleCode) => AuthTestHelper.AuthenticateAsync(
        Client, client => AuthTestHelper.LoginAsRoleAsync(client, roleCode));

    private async Task<int> UserIdAsync(string roleCode)
    {
        var phone = roleCode == "SUPER_ADMIN"
            ? TestDataSeeder.SuperAdminPhone
            : TestDataSeeder.BusinessRolePhonesByCode[roleCode];
        return await WithDbAsync(db => db.Users.Where(user => user.PhoneNumber == phone)
            .Select(user => user.Id).SingleAsync());
    }

    private Task<int> CreateProjectAsync(int managerUserId) => WithDbAsync(async db =>
    {
        var customer = new Customer
        {
            Name = $"Master schedule customer {Guid.NewGuid():N}",
            Type = CustomerType.Company,
            SourceCode = "referral",
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        var project = new OperationalProject
        {
            Code = $"PJ-MS-{Guid.NewGuid():N}"[..30],
            Name = "Công trình tiến độ tổng thể",
            CustomerId = customer.Id,
            ProjectManagerUserId = managerUserId,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        return project.Id;
    });

    private Task<(int PackageId, int TaskId)> SeedLinkedDepartmentTaskAsync(int projectId, Guid nodeId) =>
        WithDbAsync(async db =>
        {
            var groupId = await db.RoleGroups.Where(item => item.Code == "PROCUREMENT")
                .Select(item => item.Id).SingleAsync();
            var leadId = await db.Users
                .Where(item => item.RoleEntity != null && item.RoleEntity.Code == "PROCUREMENT")
                .Select(item => item.Id).SingleAsync();
            var staffId = await db.Users
                .Where(item => item.RoleEntity != null && item.RoleEntity.Code == "WAREHOUSE")
                .Select(item => item.Id).SingleAsync();
            var adminId = await db.Users
                .Where(item => item.RoleEntity != null && item.RoleEntity.Code == "SUPER_ADMIN")
                .Select(item => item.Id).SingleAsync();
            var package = new DepartmentWorkPackage
            {
                Code = $"WP-SCHED-{Guid.NewGuid():N}"[..24],
                Kind = WorkPackageKind.Project,
                Purpose = WorkPackagePurpose.General,
                Name = "Điều phối vật tư phần móng",
                OperationalProjectId = projectId,
                DepartmentRoleGroupId = groupId,
                LeadUserId = leadId,
                Status = WorkPackageStatus.Active,
                PlannedStart = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc),
                PlannedEnd = new DateTime(2026, 6, 30, 0, 0, 0, DateTimeKind.Utc),
                CreatedByUserId = adminId,
                UpdatedByUserId = adminId,
            };
            db.DepartmentWorkPackages.Add(package);
            await db.SaveChangesAsync();
            var task = new DepartmentWorkTask
            {
                WorkPackageId = package.Id,
                WbsCode = "SUP-SCHED-01",
                Title = "Điều phối vật tư cọc móng",
                DepartmentRoleGroupId = groupId,
                AssigneeUserId = staffId,
                ApproverUserId = leadId,
                ProjectScheduleNodeId = nodeId,
                Status = WorkTaskStatus.Planned,
                PlannedStart = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc),
                PlannedEnd = new DateTime(2026, 5, 31, 0, 0, 0, DateTimeKind.Utc),
                CreatedByUserId = adminId,
                UpdatedByUserId = adminId,
            };
            db.DepartmentWorkTasks.Add(task);
            await db.SaveChangesAsync();
            return (package.Id, task.Id);
        });

    private static object RevisionPayload()
    {
        var parent = Guid.NewGuid();
        return new
        {
            changeReason = "Thiết lập tiến độ tổng thể dự án",
            items = new object[]
            {
                Item("1", "Phần móng", "2026-06-01", "2026-06-30", null, parent),
                Item("1.1", "Ép cọc", "2026-06-02", "2026-06-10", parent, Guid.NewGuid()),
            },
        };
    }

    private static object Item(string wbsCode, string title, string start, string end,
        Guid? parentNodeId, Guid nodeId) => new
        {
            nodeId,
            parentNodeId,
            wbsCode,
            title,
            plannedStart = start,
            plannedEnd = end,
            sortOrder = 0,
        };

    private async Task<HttpResponseMessage> SendJsonWithKeyAsync(
        HttpMethod method, string uri, object payload, string key)
    {
        using var request = new HttpRequestMessage(method, uri) { Content = JsonContent.Create(payload) };
        request.Headers.Add("Idempotency-Key", key);
        return await Client.SendAsync(request);
    }
}
