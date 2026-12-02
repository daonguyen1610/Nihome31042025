using System.Net;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// "Chờ tôi duyệt" in Việc của tôi. For each source: the person who decides now sees the record,
/// its author and an unrelated person do not, and once the approver decides it is gone.
/// Records are set up in the database; the decision goes through the real endpoint.
/// </summary>
public sealed class PendingApprovalsControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Unrelated = "ARCHITECT";

    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new(System.Text.Json.JsonSerializerDefaults.Web);

    /// <summary>A waiting record and the people around it.</summary>
    private sealed record Waiting(string Source, int RecordId, string ApproverRole, string AuthorRole, Func<Task> Decide);

    private async Task<HttpResponseMessage> SendAsync(string role, HttpMethod method, string url, object? body = null)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        if (body is not null) request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task DecideAsync(string role, string url, object body)
    {
        using var response = await SendAsync(role, HttpMethod.Post, url, body);
        response.StatusCode.Should().BeOneOf([HttpStatusCode.OK, HttpStatusCode.NoContent], await response.Content.ReadAsStringAsync());
    }

    private async Task<List<PendingApprovalItemResponse>> ListAsync(string role)
    {
        using var response = await SendAsync(role, HttpMethod.Get, "/api/my-work/approvals");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<PendingApprovalsResponse>(JsonOptions))!.Items;
    }

    private async Task<bool> SeesAsync(string role, Waiting waiting) =>
        (await ListAsync(role)).Any(item => item.Source == waiting.Source && item.Id == waiting.RecordId);

    private Task<Waiting> SeedAsync(string source) => source switch
    {
        PendingApprovalSources.Quote => QuoteAsync(),
        PendingApprovalSources.ContractReview => ContractReviewAsync(),
        PendingApprovalSources.TenderStage => TenderStageAsync(),
        PendingApprovalSources.ContractAppendix => ContractAppendixAsync(),
        PendingApprovalSources.InputPriceOffer => InputPriceOfferAsync(),
        PendingApprovalSources.FinanceReview => FinanceReviewAsync(),
        PendingApprovalSources.WorkPackageBoq => WorkPackageBoqAsync(),
        PendingApprovalSources.TaskConfirmation => TaskConfirmationAsync(),
        PendingApprovalSources.BoqRevision => BoqRevisionAsync(),
        PendingApprovalSources.MaterialRequest => MaterialRequestAsync(),
        PendingApprovalSources.VariationOrderCheck => VariationOrderAsync(VariationOrderStatus.Submitted, requiresBoard: false),
        PendingApprovalSources.VariationOrder => VariationOrderAsync(VariationOrderStatus.Checked, requiresBoard: false),
        PendingApprovalSources.DesignTask => DesignTaskAsync(),
        PendingApprovalSources.DesignReview => DesignReviewAsync(),
        PendingApprovalSources.CmSchedule => CmScheduleAsync(),
        PendingApprovalSources.ProjectSchedule => ProjectScheduleAsync(),
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
    };

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task OnlyThePersonWhoDecidesNowSeesIt_AndItLeavesTheListOnceDecided(string source)
    {
        var waiting = await SeedAsync(source);

        (await SeesAsync(waiting.ApproverRole, waiting)).Should().BeTrue("the approver has it to decide");
        (await SeesAsync(waiting.AuthorRole, waiting)).Should().BeFalse("the author never decides their own record");
        (await SeesAsync(Unrelated, waiting)).Should().BeFalse("a person outside the flow has nothing to decide");

        await waiting.Decide();

        (await SeesAsync(waiting.ApproverRole, waiting)).Should().BeFalse("a decided record is no longer waiting");
    }

    public static TheoryData<string> Sources => new()
    {
        PendingApprovalSources.Quote,
        PendingApprovalSources.ContractReview,
        PendingApprovalSources.TenderStage,
        PendingApprovalSources.ContractAppendix,
        PendingApprovalSources.InputPriceOffer,
        PendingApprovalSources.FinanceReview,
        PendingApprovalSources.WorkPackageBoq,
        PendingApprovalSources.TaskConfirmation,
        PendingApprovalSources.BoqRevision,
        PendingApprovalSources.MaterialRequest,
        PendingApprovalSources.VariationOrderCheck,
        PendingApprovalSources.VariationOrder,
        PendingApprovalSources.DesignTask,
        PendingApprovalSources.DesignReview,
        PendingApprovalSources.CmSchedule,
        PendingApprovalSources.ProjectSchedule
    };

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task TheAuthorWhoIsAlsoTheNamedApprover_DoesNotSeeTheirOwnRecord(string source)
    {
        var waiting = await SeedAsync(source);
        (await SeesAsync(waiting.ApproverRole, waiting)).Should().BeTrue("the approver has it to decide before they author it");

        await SelfSendAsync(waiting);

        (await SeesAsync(waiting.ApproverRole, waiting)).Should().BeFalse("nobody decides a record they made themselves");
    }

    /// <summary>Makes the approver the author of the waiting record, as if they had sent it themselves.</summary>
    private Task SelfSendAsync(Waiting waiting) => WithDbAsync(async db =>
    {
        var approver = await PendingApprovalFixture.UserIdAsync(db, waiting.ApproverRole);
        var id = waiting.RecordId;
        switch (waiting.Source)
        {
            case PendingApprovalSources.Quote: (await db.Quotes.SingleAsync(x => x.Id == id)).SubmittedByUserId = approver; break;
            case PendingApprovalSources.ContractReview: (await db.Contracts.SingleAsync(x => x.Id == id)).ReviewSubmittedByUserId = approver; break;
            case PendingApprovalSources.TenderStage: (await db.Tenders.SingleAsync(x => x.Id == id)).StageRequestedByUserId = approver; break;
            case PendingApprovalSources.ContractAppendix: (await db.ContractAppendices.SingleAsync(x => x.Id == id)).SubmittedByUserId = approver; break;
            case PendingApprovalSources.InputPriceOffer: (await db.ProcurementInputPriceOffers.SingleAsync(x => x.Id == id)).CreatedByUserId = approver; break;
            case PendingApprovalSources.FinanceReview: (await db.DepartmentFinanceReviews.SingleAsync(x => x.Id == id)).CreatedByUserId = approver; break;
            case PendingApprovalSources.WorkPackageBoq: (await db.ProjectBoqRevisions.SingleAsync(x => x.Id == id)).PreparedByUserId = approver; break;
            case PendingApprovalSources.TaskConfirmation: (await db.DepartmentWorkTasks.SingleAsync(x => x.Id == id)).AssigneeUserId = approver; break;
            case PendingApprovalSources.BoqRevision: (await db.ProjectBoqRevisions.SingleAsync(x => x.Id == id)).PreparedByUserId = approver; break;
            case PendingApprovalSources.MaterialRequest: (await db.MaterialRequests.SingleAsync(x => x.Id == id)).SiteRequesterUserId = approver; break;
            case PendingApprovalSources.VariationOrderCheck:
            case PendingApprovalSources.VariationOrder: (await db.VariationOrders.SingleAsync(x => x.Id == id)).PreparedByUserId = approver; break;
            case PendingApprovalSources.DesignTask:
                var task = await db.DesignScheduleTasks.SingleAsync(x => x.Id == id);
                task.AssigneeMemberId = task.ApproverMemberId;
                break;
            case PendingApprovalSources.DesignReview: (await db.DesignReviews.SingleAsync(x => x.Id == id)).DesignManagerUserId = approver; break;
            case PendingApprovalSources.CmSchedule: (await db.CmScheduleBaselines.SingleAsync(x => x.Id == id)).CreatedByUserId = approver; break;
            case PendingApprovalSources.ProjectSchedule: (await db.ProjectScheduleRevisions.SingleAsync(x => x.Id == id)).SubmittedByUserId = approver; break;
            default: throw new ArgumentOutOfRangeException(nameof(waiting), waiting.Source, null);
        }
        await db.SaveChangesAsync();
    });

    [Fact]
    public async Task TheListNeedsASignedInUser()
    {
        Client.DefaultRequestHeaders.Authorization = null;

        (await Client.GetAsync("/api/my-work/approvals")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---- Quote: the current step's approver, never the sender ----

    private async Task<Waiting> QuoteAsync()
    {
        var (quoteId, version) = await WithDbAsync(async db =>
        {
            var customer = await PendingApprovalFixture.CustomerAsync(db);
            var opportunity = new Opportunity { Name = "Nhà xưởng Hưng Phát", CustomerId = customer.Id, Stage = OpportunityStage.Proposal };
            db.Opportunities.Add(opportunity);
            await db.SaveChangesAsync();
            var author = await PendingApprovalFixture.UserIdAsync(db, "SALE");
            var approver = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:PROCUREMENT");
            var step = new QuoteApprovalStep(1, "Trưởng phòng Cung ứng duyệt", "DEPT_HEAD:PROCUREMENT", null, 24, approver,
                "Trưởng phòng Cung ứng", DateTime.UtcNow, null);
            var quote = new Quote
            {
                Code = PendingApprovalFixture.Unique("QT-PA"),
                OpportunityId = opportunity.Id,
                Status = QuoteStatus.PendingApproval,
                ValidUntil = DateTime.UtcNow.AddDays(30),
                GrandTotal = 750_000_000m,
                OwnerUserId = author,
                SubmittedByUserId = author,
                SubmittedAt = DateTime.UtcNow,
                ApprovalApproverUserId = approver,
                ApprovalStepsJson = QuoteApprovalChain.Write([step]),
                ApprovalStepIndex = 0,
            };
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
            return (quote.Id, Convert.ToBase64String(quote.RowVersion));
        });
        return new(PendingApprovalSources.Quote, quoteId, "DEPT_HEAD:PROCUREMENT", "SALE", () =>
            DecideAsync("DEPT_HEAD:PROCUREMENT", $"/api/quotes/{quoteId}/reject-internal",
                new { rowVersion = version, note = "Đơn giá thép chưa khớp bảng giá cung ứng." }));
    }

    // ---- Contract review: the reviewer whose turn it is, never the sender or the owner ----

    private async Task<Waiting> ContractReviewAsync()
    {
        var (contractId, version) = await WithDbAsync(async db =>
        {
            var customer = await PendingApprovalFixture.CustomerAsync(db);
            var author = await PendingApprovalFixture.UserIdAsync(db, "SALE");
            var reviewer = await PendingApprovalFixture.UserIdAsync(db, "LEGAL_OFFICER");
            var step = new QuoteApprovalStep(1, "Pháp chế kiểm tra", "LEGAL_OFFICER", null, 24, reviewer, "Pháp chế",
                DateTime.UtcNow, null);
            var contract = new Contract
            {
                ContractNumber = PendingApprovalFixture.Unique("HD-PA"),
                CustomerId = customer.Id,
                Direction = ContractDirection.Upstream,
                Type = ContractType.DesignAndBuild,
                Status = ContractStatus.UnderReview,
                Value = 2_000_000_000m,
                OwnerUserId = author,
                ReviewSubmittedByUserId = author,
                ReviewStepsJson = QuoteApprovalChain.Write([step]),
                ReviewStepIndex = 0,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            return (contract.Id, Convert.ToBase64String(contract.RowVersion));
        });
        return new(PendingApprovalSources.ContractReview, contractId, "LEGAL_OFFICER", "SALE", () =>
            DecideAsync("LEGAL_OFFICER", $"/api/contracts/{contractId}/review/reject",
                new { rowVersion = version, note = "Điều khoản bảo hành chưa đúng mẫu." }));
    }

    // ---- Tender stage: the person asked to approve finishing the stage, never the sender or the preparer ----

    private async Task<Waiting> TenderStageAsync()
    {
        var (tenderId, version) = await WithDbAsync(async db =>
        {
            // The test seeder does not load workflows; the stage's approver role comes from this one (the shipped default).
            if (!await db.WorkflowConfigs.AnyAsync(item => item.Module == TenderStageFlow.Module && item.Action == TenderStageFlow.Action))
                db.WorkflowConfigs.Add(new WorkflowConfig
                {
                    Module = TenderStageFlow.Module,
                    Action = TenderStageFlow.Action,
                    Name = "Duyệt chuyển bước gói thầu",
                    StepsJson = """[{"order":1,"name":"Duyệt hoàn tất Nhận thông tin","approverRoleCode":"DEPT_HEAD:CRM","slaHours":24}]""",
                });
            var customer = await PendingApprovalFixture.CustomerAsync(db);
            var preparer = await PendingApprovalFixture.UserIdAsync(db, "TENDER_QS");
            var approver = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:CRM");
            var tender = new Tender
            {
                Code = PendingApprovalFixture.Unique("TD-PA"),
                Name = "Gói thầu nhà máy Hưng Phát",
                CustomerId = customer.Id,
                InvitationReceivedByUserId = preparer,
                SubmissionDeadline = DateTime.UtcNow.AddDays(20),
                PreparerUserId = preparer,
                Stage = TenderStage.Received,
                StageApproverUserId = approver,
                StageRequestedByUserId = preparer,
                StageRequestedAt = DateTime.UtcNow,
            };
            db.Tenders.Add(tender);
            await db.SaveChangesAsync();
            return (tender.Id, Convert.ToBase64String(tender.RowVersion));
        });
        return new(PendingApprovalSources.TenderStage, tenderId, "DEPT_HEAD:CRM", "TENDER_QS", () =>
            DecideAsync("DEPT_HEAD:CRM", $"/api/tenders/{tenderId}/stage-approval/return",
                new { rowVersion = version, note = "Kế hoạch chưa phân công phòng Thiết kế." }));
    }

    // ---- Contract appendix: holders of the contract approve right, never the sender ----

    private async Task<Waiting> ContractAppendixAsync()
    {
        var (contractId, appendixId) = await WithDbAsync(async db =>
        {
            var customer = await PendingApprovalFixture.CustomerAsync(db);
            var author = await PendingApprovalFixture.UserIdAsync(db, "SALE");
            var contract = new Contract
            {
                ContractNumber = PendingApprovalFixture.Unique("HD-PA"),
                CustomerId = customer.Id,
                Direction = ContractDirection.Upstream,
                Type = ContractType.DesignAndBuild,
                Status = ContractStatus.Signed,
                Value = 2_000_000_000m,
                OwnerUserId = author,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            var appendix = new ContractAppendix
            {
                ContractId = contract.Id,
                VoNumber = 1,
                Title = "Bổ sung hạng mục sân bãi",
                Reason = "Chủ đầu tư yêu cầu thêm sân bãi",
                ValueDelta = 150_000_000m,
                Status = ContractAppendixStatus.Submitted,
                SubmittedAt = DateTime.UtcNow,
                SubmittedByUserId = author,
            };
            db.ContractAppendices.Add(appendix);
            await db.SaveChangesAsync();
            return (contract.Id, appendix.Id);
        });
        return new(PendingApprovalSources.ContractAppendix, appendixId, "DEPT_HEAD:CRM", "SALE", () =>
            DecideAsync("DEPT_HEAD:CRM", $"/api/contracts/{contractId}/appendices/{appendixId}/reject",
                new { note = "Giá trị phụ lục chưa có biên bản xác nhận khối lượng." }));
    }

    [Fact]
    public async Task ATenderStage_LeavesTheListOfAnApproverWhoNoLongerHoldsTheStageRole()
    {
        var waiting = await TenderStageAsync();
        await WithDbAsync(async db =>
        {
            var sale = await PendingApprovalFixture.UserIdAsync(db, "SALE");
            (await db.Tenders.SingleAsync(x => x.Id == waiting.RecordId)).StageApproverUserId = sale;
            await db.SaveChangesAsync();
        });

        (await SeesAsync("SALE", waiting)).Should().BeFalse("the approve action would refuse them");
    }

    [Fact]
    public async Task AVariationOrderAboveLimitB_IsForTheBoardOnly_NotTheProjectManager()
    {
        var waiting = await VariationOrderAsync(VariationOrderStatus.Checked, requiresBoard: true);

        (await SeesAsync("BGD", waiting with { ApproverRole = "BGD" })).Should().BeTrue("BGĐ decides above limit B");
        (await SeesAsync("PM", waiting)).Should().BeFalse("the PM decides only within limit B");
    }

    // ---- Material request and BOQ revision: the project's PM or BGĐ, never the person who made it ----

    private async Task<(HttpStatusCode Status, string Body)> TryDecideAsync(string role, string url, object body)
    {
        using var response = await SendAsync(role, HttpMethod.Post, url, body);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <summary>The detail read tells the page whether to show Phê duyệt / Từ chối.</summary>
    private async Task<bool> DetailSaysCanDecideAsync(string role, string decisionUrl)
    {
        using var response = await SendAsync(role, HttpMethod.Get, decisionUrl[..^"/decision".Length], null);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await ReadJsonAsync(response)).GetProperty("canDecide").GetBoolean();
    }

    private static string MaterialRequestDecisionUrl(int projectId, int requestId) =>
        $"/api/operational-projects/{projectId}/procurement/material-requests/{requestId}/decision";

    private static string BoqDecisionUrl(int projectId, int revisionId) =>
        $"/api/operational-projects/{projectId}/procurement/boq-revisions/{revisionId}/decision";

    private Task<(int ProjectId, string RowVersion)> MaterialRequestStateAsync(int requestId) => WithDbAsync(async db =>
    {
        var request = await db.MaterialRequests.AsNoTracking().SingleAsync(x => x.Id == requestId);
        return (request.OperationalProjectId, Convert.ToBase64String(request.RowVersion));
    });

    private Task<(int ProjectId, string RowVersion)> BoqStateAsync(int revisionId) => WithDbAsync(async db =>
    {
        var revision = await db.ProjectBoqRevisions.AsNoTracking().SingleAsync(x => x.Id == revisionId);
        return (revision.OperationalProjectId, Convert.ToBase64String(revision.RowVersion));
    });

    [Fact]
    public async Task AMaterialRequest_IsRefusedForAdminAndForItsAuthor_AndBgdMayDecideIt()
    {
        var waiting = await MaterialRequestAsync();
        var (projectId, version) = await MaterialRequestStateAsync(waiting.RecordId);
        var reject = new { approved = false, reason = "Khối lượng vượt kế hoạch tuần.", rowVersion = version };

        var admin = await TryDecideAsync("ADMIN", MaterialRequestDecisionUrl(projectId, waiting.RecordId), reject);
        admin.Status.Should().Be(HttpStatusCode.BadRequest, admin.Body);
        admin.Body.Should().Contain("PROJECT_RECORD_PM_OR_BOARD_ONLY", "Admin holds the right and sees every project, but is not its PM or BGĐ");

        (await SeesAsync("BGD", waiting)).Should().BeTrue("BGĐ may decide a material request of any project");
        (await DetailSaysCanDecideAsync("ADMIN", MaterialRequestDecisionUrl(projectId, waiting.RecordId))).Should().BeFalse();
        (await DetailSaysCanDecideAsync("BGD", MaterialRequestDecisionUrl(projectId, waiting.RecordId))).Should().BeTrue();

        await SelfSendAsync(waiting);
        var author = await TryDecideAsync("PM", MaterialRequestDecisionUrl(projectId, waiting.RecordId), reject);
        author.Status.Should().Be(HttpStatusCode.BadRequest, author.Body);
        author.Body.Should().Contain("PROJECT_RECORD_AUTHOR_CANNOT_DECIDE", "the PM made this request themselves");
        (await DetailSaysCanDecideAsync("PM", MaterialRequestDecisionUrl(projectId, waiting.RecordId))).Should().BeFalse();

        (_, version) = await MaterialRequestStateAsync(waiting.RecordId);
        await DecideAsync("BGD", MaterialRequestDecisionUrl(projectId, waiting.RecordId), reject with { rowVersion = version });
        (await WithDbAsync(db => db.MaterialRequests.AsNoTracking().SingleAsync(x => x.Id == waiting.RecordId)))
            .Status.Should().Be(MaterialRequestStatus.Rejected);
    }

    [Fact]
    public async Task AProjectBoqRevision_IsRefusedForAdminAndForItsAuthor_AndBgdMayDecideIt()
    {
        var waiting = await BoqRevisionAsync();
        var (projectId, version) = await BoqStateAsync(waiting.RecordId);
        var reject = new { approved = false, reason = "Thiếu đơn giá hạng mục móng.", rowVersion = version };

        var admin = await TryDecideAsync("ADMIN", BoqDecisionUrl(projectId, waiting.RecordId), reject);
        admin.Status.Should().Be(HttpStatusCode.BadRequest, admin.Body);
        admin.Body.Should().Contain("PROJECT_RECORD_PM_OR_BOARD_ONLY", "Admin configures the system and does not approve a project's BOQ");

        (await SeesAsync("BGD", waiting)).Should().BeTrue("BGĐ may decide a BOQ revision of any project");
        (await DetailSaysCanDecideAsync("ADMIN", BoqDecisionUrl(projectId, waiting.RecordId))).Should().BeFalse();
        (await DetailSaysCanDecideAsync("BGD", BoqDecisionUrl(projectId, waiting.RecordId))).Should().BeTrue();

        await SelfSendAsync(waiting);
        var author = await TryDecideAsync("PM", BoqDecisionUrl(projectId, waiting.RecordId), reject);
        author.Status.Should().Be(HttpStatusCode.BadRequest, author.Body);
        author.Body.Should().Contain("PROJECT_RECORD_AUTHOR_CANNOT_DECIDE", "the PM prepared this BOQ themselves");
        (await DetailSaysCanDecideAsync("PM", BoqDecisionUrl(projectId, waiting.RecordId))).Should().BeFalse();

        (_, version) = await BoqStateAsync(waiting.RecordId);
        await DecideAsync("BGD", BoqDecisionUrl(projectId, waiting.RecordId), reject with { rowVersion = version });
        (await WithDbAsync(db => db.ProjectBoqRevisions.AsNoTracking().SingleAsync(x => x.Id == waiting.RecordId)))
            .Status.Should().Be(ProjectBoqRevisionStatus.Rejected);
    }

    [Fact]
    public async Task AContractAppendix_CannotBeApprovedOrRejectedByThePersonWhoSubmittedIt()
    {
        var waiting = await ContractAppendixAsync();
        await SelfSendAsync(waiting);
        var contractId = await WithDbAsync(db => db.ContractAppendices.AsNoTracking()
            .Where(x => x.Id == waiting.RecordId).Select(x => x.ContractId).SingleAsync());

        foreach (var (action, body) in new (string, object)[]
                 {
                     ("approve", new { note = "Đồng ý." }),
                     ("reject", new { note = "Thiếu biên bản xác nhận khối lượng." }),
                 })
        {
            var result = await TryDecideAsync(waiting.ApproverRole, $"/api/contracts/{contractId}/appendices/{waiting.RecordId}/{action}", body);
            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.Body.Should().Contain("CONTRACT_APPENDIX_SUBMITTER_CANNOT_DECIDE");
        }
        (await WithDbAsync(db => db.ContractAppendices.AsNoTracking().SingleAsync(x => x.Id == waiting.RecordId)))
            .Status.Should().Be(ContractAppendixStatus.Submitted);
    }


    [Fact]
    public async Task AProjectBoqRevision_IsRefusedForThePmWhoSentIt_EvenWhenSomeoneElsePreparedIt()
    {
        var waiting = await BoqRevisionAsync();
        await WithDbAsync(async db =>
        {
            var revision = await db.ProjectBoqRevisions.SingleAsync(x => x.Id == waiting.RecordId);
            revision.PreparedByUserId = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
            revision.SubmittedByUserId = await PendingApprovalFixture.UserIdAsync(db, "PM");
            await db.SaveChangesAsync();
        });
        var (projectId, version) = await BoqStateAsync(waiting.RecordId);
        var reject = new { approved = false, reason = "Thiếu đơn giá hạng mục móng.", rowVersion = version };

        (await SeesAsync("PM", waiting)).Should().BeFalse("the PM sent this BOQ for approval");
        (await DetailSaysCanDecideAsync("PM", BoqDecisionUrl(projectId, waiting.RecordId))).Should().BeFalse();
        var sender = await TryDecideAsync("PM", BoqDecisionUrl(projectId, waiting.RecordId), reject);
        sender.Status.Should().Be(HttpStatusCode.BadRequest, sender.Body);
        sender.Body.Should().Contain("PROJECT_RECORD_AUTHOR_CANNOT_DECIDE");

        (await SeesAsync("BGD", waiting)).Should().BeTrue();
        await DecideAsync("BGD", BoqDecisionUrl(projectId, waiting.RecordId), reject);
        (await WithDbAsync(db => db.ProjectBoqRevisions.AsNoTracking().SingleAsync(x => x.Id == waiting.RecordId)))
            .Status.Should().Be(ProjectBoqRevisionStatus.Rejected);
    }

    private async Task<Waiting> BoqRevisionAsync()
    {
        var (projectId, revisionId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var author = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
            var revision = new ProjectBoqRevision
            {
                OperationalProjectId = project.Id,
                RevisionNumber = 1,
                Status = ProjectBoqRevisionStatus.Submitted,
                PreparedByUserId = author,
                SubmittedByUserId = author,
                SubmittedAt = DateTime.UtcNow,
            };
            db.ProjectBoqRevisions.Add(revision);
            await db.SaveChangesAsync();
            return (project.Id, revision.Id, Convert.ToBase64String(revision.RowVersion));
        });
        return new(PendingApprovalSources.BoqRevision, revisionId, "PM", "PROCUREMENT", () =>
            DecideAsync("PM", $"/api/operational-projects/{projectId}/procurement/boq-revisions/{revisionId}/decision",
                new { approved = false, reason = "Thiếu đơn giá hạng mục móng.", rowVersion = version }));
    }

    private async Task<Waiting> MaterialRequestAsync()
    {
        var (projectId, requestId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var requester = await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER");
            var request = new MaterialRequest
            {
                OperationalProjectId = project.Id,
                Code = PendingApprovalFixture.Unique("MR-PA"),
                Status = MaterialRequestStatus.Submitted,
                SiteRequesterUserId = requester,
                ResponsibleSiteUserId = requester,
                AssignedProcurementUserId = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT"),
                RequiredAt = DateTime.UtcNow.AddDays(7),
                SubmittedAt = DateTime.UtcNow,
            };
            db.MaterialRequests.Add(request);
            await db.SaveChangesAsync();
            return (project.Id, request.Id, Convert.ToBase64String(request.RowVersion));
        });
        return new(PendingApprovalSources.MaterialRequest, requestId, "PM", "SITE_COMMANDER", () =>
            DecideAsync("PM", $"/api/operational-projects/{projectId}/procurement/material-requests/{requestId}/decision",
                new { approved = false, reason = "Khối lượng vượt kế hoạch tuần.", rowVersion = version }));
    }

    // ---- Variation order: Phòng CM checks it, then the PM (within limit B) or BGĐ (above it) approves ----

    private async Task<Waiting> VariationOrderAsync(VariationOrderStatus status, bool requiresBoard)
    {
        var checkStep = status == VariationOrderStatus.Submitted;
        var (projectId, orderId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var preparer = await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER");
            var contract = new Contract
            {
                ContractNumber = PendingApprovalFixture.Unique("HD-PA"),
                CustomerId = project.CustomerId,
                Direction = ContractDirection.Upstream,
                Type = ContractType.DesignAndBuild,
                Status = ContractStatus.Signed,
                Value = 2_000_000_000m,
            };
            var boq = new ProjectBoqRevision
            {
                OperationalProjectId = project.Id,
                RevisionNumber = 1,
                Status = ProjectBoqRevisionStatus.Approved,
                PreparedByUserId = preparer,
            };
            db.Contracts.Add(contract);
            db.ProjectBoqRevisions.Add(boq);
            await db.SaveChangesAsync();
            var order = new VariationOrder
            {
                OperationalProjectId = project.Id,
                ContractId = contract.Id,
                SourceBoqRevisionId = boq.Id,
                Number = 1,
                Title = "Bổ sung móng cọc khu B",
                Reason = "Địa chất khác khảo sát",
                Status = status,
                TotalAmount = 120_000_000m,
                PreparedByUserId = preparer,
                SubmittedAt = DateTime.UtcNow,
                CheckedByUserId = checkStep ? null : await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:CONSTRUCTION"),
                CheckedAt = checkStep ? null : DateTime.UtcNow,
                RequiresBoardApproval = requiresBoard,
            };
            db.VariationOrders.Add(order);
            await db.SaveChangesAsync();
            return (project.Id, order.Id, Convert.ToBase64String(order.RowVersion));
        });
        var approver = checkStep ? "DEPT_HEAD:CONSTRUCTION" : requiresBoard ? "BGD" : "PM";
        var step = checkStep ? "cm-check" : "decision";
        return new(checkStep ? PendingApprovalSources.VariationOrderCheck : PendingApprovalSources.VariationOrder, orderId,
            approver, "SITE_COMMANDER", () =>
            DecideAsync(approver, $"/api/operational-projects/{projectId}/construction/variation-orders/{orderId}/{step}",
                new { approved = false, reason = "Thiếu biên bản khảo sát địa chất.", rowVersion = version }));
    }

    // ---- Schedules: the PM named on the CM baseline, the approver named on the master schedule revision ----

    private async Task<Waiting> CmScheduleAsync()
    {
        var (projectId, baselineId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var author = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:CONSTRUCTION");
            var baseline = new CmScheduleBaseline
            {
                OperationalProjectId = project.Id,
                Version = 1,
                Status = "PendingApproval",
                ChangeReason = "Lập mốc tiến độ thi công ban đầu",
                SiteManagerUserId = await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER"),
                ApproverUserId = project.ProjectManagerUserId!.Value,
                CreatedByUserId = author,
            };
            db.CmScheduleBaselines.Add(baseline);
            await db.SaveChangesAsync();
            return (project.Id, baseline.Id, Convert.ToBase64String(baseline.RowVersion));
        });
        return new(PendingApprovalSources.CmSchedule, baselineId, "PM", "DEPT_HEAD:CONSTRUCTION", () =>
            DecideAsync("PM", $"/api/operational-projects/{projectId}/construction/schedule/baselines/{baselineId}/decision",
                new { rowVersion = version, approve = false, note = "Thiếu hạng mục hoàn thiện khu B." }));
    }

    private async Task<Waiting> ProjectScheduleAsync()
    {
        var (projectId, revisionId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var author = await PendingApprovalFixture.UserIdAsync(db, "SALE");
            var revision = new ProjectScheduleRevision
            {
                OperationalProjectId = project.Id,
                Version = 1,
                Status = ProjectScheduleRevisionStatus.PendingApproval,
                ApproverUserId = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:CRM"),
                SubmittedAt = DateTime.UtcNow,
                SubmittedByUserId = author,
                CreatedByUserId = author,
            };
            db.ProjectScheduleRevisions.Add(revision);
            await db.SaveChangesAsync();
            return (project.Id, revision.Id, Convert.ToBase64String(revision.RowVersion));
        });
        return new(PendingApprovalSources.ProjectSchedule, revisionId, "DEPT_HEAD:CRM", "SALE", () =>
            DecideAsync("DEPT_HEAD:CRM", $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/review",
                new { decision = "Reject", comment = "Mốc bàn giao mặt bằng chưa khớp hợp đồng.", rowVersion = version }));
    }

    // ---- Design: the approver of a submitted design task, and the people an internal review was sent to ----

    private static OperationalProjectMember DesignMember(int projectId, int designProjectId, int userId, int actorId, string position, ProjectTeamRoleCode role)
    {
        var member = new OperationalProjectMember
        {
            OperationalProjectId = projectId,
            DesignProjectId = designProjectId,
            UserId = userId,
            Position = position,
            StartedAt = DateTime.UtcNow.AddDays(-1),
            CreatedByUserId = actorId,
            UpdatedByUserId = actorId,
        };
        member.Roles.Add(new OperationalProjectMemberRole { RoleCode = role, Scope = ProjectRoleScope.Project, StartedAt = member.StartedAt });
        return member;
    }

    private async Task<Waiting> DesignTaskAsync()
    {
        var (projectId, taskId, version) = await WithDbAsync(async db =>
        {
            var manager = await PendingApprovalFixture.UserIdAsync(db, "DESIGN_MANAGER");
            var lead = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:DESIGN");
            var architect = await PendingApprovalFixture.UserIdAsync(db, "ARCHITECT");
            var customer = await PendingApprovalFixture.CustomerAsync(db);
            var project = new OperationalProject
            {
                Code = PendingApprovalFixture.Unique("OP-PA"),
                Name = "Nhà máy Hưng Phát",
                CustomerId = customer.Id,
                ProjectManagerUserId = manager,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            var design = new DesignProject
            {
                OperationalProjectId = project.Id,
                ProjectCode = PendingApprovalFixture.Unique("DP-PA"),
                Name = "Thiết kế nhà máy Hưng Phát",
                CustomerId = customer.Id,
                ProjectManagerUserId = manager,
                DesignLeadUserId = lead,
                CurrentStage = DesignProjectStage.Concept,
            };
            db.DesignProjects.Add(design);
            await db.SaveChangesAsync();
            var assignee = DesignMember(project.Id, design.Id, architect, manager, "Kiến trúc sư", ProjectTeamRoleCode.Architect);
            var approver = DesignMember(project.Id, design.Id, lead, manager, "Design Lead", ProjectTeamRoleCode.DesignLead);
            db.OperationalProjectMembers.AddRange(assignee, approver);
            await db.SaveChangesAsync();
            var phase = new DesignSchedulePhase
            {
                OperationalProjectId = project.Id,
                DesignProjectId = design.Id,
                Code = DesignSchedulePhaseCode.Concept,
                PlannedStart = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-7)),
                PlannedEnd = DateOnly.FromDateTime(DateTime.UtcNow),
                Status = DesignScheduleStatus.InProgress,
                ProgressPercent = 100,
                Weight = 100,
                CreatedByUserId = manager,
                UpdatedByUserId = manager,
            };
            db.DesignSchedulePhases.Add(phase);
            await db.SaveChangesAsync();
            var task = new DesignScheduleTask
            {
                OperationalProjectId = project.Id,
                DesignProjectId = design.Id,
                PhaseId = phase.Id,
                Code = "CON-ARC-001",
                Name = "Hoàn thiện Concept kiến trúc",
                DepartmentCode = "DESIGN",
                AssigneeMemberId = assignee.Id,
                ApproverMemberId = approver.Id,
                PlannedStart = phase.PlannedStart,
                PlannedEnd = phase.PlannedEnd,
                ActualEnd = phase.PlannedEnd,
                Status = DesignScheduleStatus.Completed,
                ApprovalStatus = DesignTaskApprovalStatus.Pending,
                SubmittedAt = DateTime.UtcNow,
                SubmittedByUserId = architect,
                ProgressPercent = 100,
                Weight = 100,
                CreatedByUserId = manager,
                UpdatedByUserId = manager,
            };
            db.DesignScheduleTasks.Add(task);
            await db.SaveChangesAsync();
            return (project.Id, task.Id, Convert.ToBase64String(task.RowVersion));
        });
        return new(PendingApprovalSources.DesignTask, taskId, "DEPT_HEAD:DESIGN", "ARCHITECT", () =>
            DecideAsync("DEPT_HEAD:DESIGN", $"/api/operational-projects/{projectId}/design-schedule/tasks/{taskId}/review",
                new { decision = "Reject", comment = "Cập nhật lại kích thước trục A-3.", rowVersion = version }));
    }

    private async Task<Waiting> DesignReviewAsync()
    {
        var (designId, reviewId, version) = await WithDbAsync(async db =>
        {
            var manager = await PendingApprovalFixture.UserIdAsync(db, "DESIGN_MANAGER");
            var recipient = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:DESIGN");
            var project = await PendingApprovalFixture.ProjectAsync(db, "DESIGN_MANAGER");
            var customer = await db.Customers.SingleAsync(item => item.Id == project.CustomerId);
            var design = new DesignProject
            {
                OperationalProjectId = project.Id,
                ProjectCode = PendingApprovalFixture.Unique("DP-PA"),
                Name = "Thiết kế nhà máy Hưng Phát",
                CustomerId = customer.Id,
                ProjectManagerUserId = manager,
                CurrentStage = DesignProjectStage.Concept,
            };
            db.DesignProjects.Add(design);
            await db.SaveChangesAsync();
            var review = new DesignReview
            {
                DesignProjectId = design.Id,
                Stage = DesignReviewStage.Concept,
                RevisionNumber = 1,
                Title = "Review nội bộ Concept R01",
                Status = DesignReviewStatus.InternalReview,
                DesignManagerUserId = manager,
                InternalSubmittedAt = DateTime.UtcNow,
                CreatedByUserId = manager,
                UpdatedByUserId = manager,
                Recipients = [new DesignReviewRecipient { UserId = recipient }],
            };
            db.DesignReviews.Add(review);
            await db.SaveChangesAsync();
            return (design.Id, review.Id, Convert.ToBase64String(review.RowVersion));
        });
        return new(PendingApprovalSources.DesignReview, reviewId, "DEPT_HEAD:DESIGN", "DESIGN_MANAGER", () =>
            DecideAsync("DESIGN_MANAGER", $"/api/design-projects/{designId}/reviews/{reviewId}/return-internal",
                new { reason = "Cần bổ sung mặt cắt A-A.", rowVersion = version }));
    }

    // ---- Work package records: the approver the sender chose, never the person who made the record ----

    private static async Task<DepartmentWorkPackage> PackageAsync(AppDbContext db, WorkPackagePurpose purpose, string leadRole,
        string creatorRole, WorkPackageStatus status = WorkPackageStatus.Active)
    {
        var project = await PendingApprovalFixture.ProjectAsync(db);
        var lead = await PendingApprovalFixture.UserIdAsync(db, leadRole);
        var creator = await PendingApprovalFixture.UserIdAsync(db, creatorRole);
        var package = new DepartmentWorkPackage
        {
            Code = PendingApprovalFixture.Unique("WP-PA"),
            Kind = WorkPackageKind.Project,
            Purpose = purpose,
            Name = "Hồ sơ giá đầu vào nhà xưởng Hưng Phát",
            OperationalProjectId = project.Id,
            DepartmentRoleGroupId = await PendingApprovalFixture.DepartmentIdAsync(db, leadRole),
            LeadUserId = lead,
            Status = status,
            CreatedByUserId = creator,
            UpdatedByUserId = creator,
        };
        db.DepartmentWorkPackages.Add(package);
        await db.SaveChangesAsync();
        return package;
    }

    private async Task<Waiting> InputPriceOfferAsync()
    {
        var (packageId, offerId, version) = await WithDbAsync(async db =>
        {
            var package = await PackageAsync(db, WorkPackagePurpose.ProcurementInputPricing, "DEPT_HEAD:PROCUREMENT", "PROCUREMENT");
            var creator = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
            var vendor = new Vendor { VendorCode = PendingApprovalFixture.Unique("NCC"), CompanyName = "Thép Hòa Phát Dung Quất", CreatedByUserId = creator };
            db.Vendors.Add(vendor);
            await db.SaveChangesAsync();
            var offer = new ProcurementInputPriceOffer
            {
                WorkPackageId = package.Id,
                VendorId = vendor.Id,
                SupplierReference = "BG-2026-118",
                ValidUntil = DateTime.UtcNow.AddDays(30),
                Status = InputPriceOfferStatus.Submitted,
                SubmittedAt = DateTime.UtcNow,
                ApprovalApproverUserId = package.LeadUserId,
                CreatedByUserId = creator,
                UpdatedByUserId = creator,
            };
            db.ProcurementInputPriceOffers.Add(offer);
            await db.SaveChangesAsync();
            return (package.Id, offer.Id, Convert.ToBase64String(offer.RowVersion));
        });
        return new(PendingApprovalSources.InputPriceOffer, offerId, "DEPT_HEAD:PROCUREMENT", "PROCUREMENT", () =>
            DecideAsync("DEPT_HEAD:PROCUREMENT", $"/api/work-packages/{packageId}/input-price-offers/{offerId}/decision",
                new { approved = false, reason = "Đơn giá thép cao hơn bảng giá quý này.", rowVersion = version }));
    }

    private async Task<Waiting> FinanceReviewAsync()
    {
        var (packageId, reviewId, version) = await WithDbAsync(async db =>
        {
            var package = await PackageAsync(db, WorkPackagePurpose.FinanceCommercialReview, "DEPT_HEAD:CRM", "ACCOUNTANT");
            var creator = await PendingApprovalFixture.UserIdAsync(db, "ACCOUNTANT");
            var approver = await PendingApprovalFixture.UserIdAsync(db, "PM");
            var review = new DepartmentFinanceReview
            {
                WorkPackageId = package.Id,
                Status = FinanceReviewStatus.Submitted,
                SubmittedAt = DateTime.UtcNow,
                ApprovalApproverUserId = approver,
                CreatedByUserId = creator,
                UpdatedByUserId = creator,
            };
            db.DepartmentFinanceReviews.Add(review);
            await db.SaveChangesAsync();
            return (package.Id, review.Id, Convert.ToBase64String(review.RowVersion));
        });
        return new(PendingApprovalSources.FinanceReview, reviewId, "PM", "ACCOUNTANT", () =>
            DecideAsync("PM", $"/api/work-packages/{packageId}/finance-review/decision",
                new { approved = false, reason = "Điều khoản thanh toán chưa khớp hợp đồng.", rowVersion = version }));
    }

    private async Task<Waiting> WorkPackageBoqAsync()
    {
        var (packageId, revisionId, version) = await WithDbAsync(async db =>
        {
            var package = await PackageAsync(db, WorkPackagePurpose.ProcurementInputPricing, "DEPT_HEAD:PROCUREMENT", "PROCUREMENT");
            var creator = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
            var revision = new ProjectBoqRevision
            {
                OperationalProjectId = package.OperationalProjectId!.Value,
                SourceWorkPackageId = package.Id,
                RevisionNumber = 1,
                Status = ProjectBoqRevisionStatus.Submitted,
                PreparedByUserId = creator,
                SubmittedByUserId = creator,
                SubmittedAt = DateTime.UtcNow,
                ApprovalApproverUserId = package.LeadUserId,
            };
            db.ProjectBoqRevisions.Add(revision);
            await db.SaveChangesAsync();
            return (package.Id, revision.Id, Convert.ToBase64String(revision.RowVersion));
        });
        return new(PendingApprovalSources.WorkPackageBoq, revisionId, "DEPT_HEAD:PROCUREMENT", "PROCUREMENT", () =>
            DecideAsync("DEPT_HEAD:PROCUREMENT", $"/api/work-packages/{packageId}/boq-workbooks/{revisionId}/decision",
                new { approved = false, reason = "Thiếu khối lượng hạng mục móng.", rowVersion = version }));
    }

    // ---- Task confirmation: the assigner confirms a completed task, never the assignee ----

    private async Task<Waiting> TaskConfirmationAsync()
    {
        var (packageId, taskId, version) = await WithDbAsync(async db =>
        {
            var package = await PackageAsync(db, WorkPackagePurpose.General, "DEPT_HEAD:DESIGN", "DEPT_HEAD:DESIGN");
            var assignee = await PendingApprovalFixture.UserIdAsync(db, "ARCHITECT");
            var task = new DepartmentWorkTask
            {
                WorkPackageId = package.Id,
                WbsCode = "1.1",
                Title = "Soát bản vẽ mặt bằng tầng 2",
                DepartmentRoleGroupId = package.DepartmentRoleGroupId,
                AssigneeUserId = assignee,
                Status = WorkTaskStatus.Completed,
                ProgressPercent = 100,
                PlannedStart = DateTime.UtcNow.AddDays(-5),
                PlannedEnd = DateTime.UtcNow.AddDays(-1),
                CompletedAt = DateTime.UtcNow,
                CreatedByUserId = package.LeadUserId,
                UpdatedByUserId = package.LeadUserId,
            };
            db.DepartmentWorkTasks.Add(task);
            await db.SaveChangesAsync();
            return (package.Id, task.Id, Convert.ToBase64String(task.RowVersion));
        });
        return new(PendingApprovalSources.TaskConfirmation, taskId, "DEPT_HEAD:DESIGN", "ARCHITECT", () =>
            DecideAsync("DEPT_HEAD:DESIGN", $"/api/work-packages/{packageId}/tasks/{taskId}/verify",
                new { confirm = false, reason = "Thiếu bản vẽ mặt đứng.", rowVersion = version }));
    }
}
