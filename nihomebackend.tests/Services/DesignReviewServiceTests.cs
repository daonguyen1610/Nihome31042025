using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class DesignReviewServiceTests : IDisposable
{
    private readonly AppDbContext db = DbContextFactory.Create();
    private readonly DesignReviewService service;
    private readonly Mock<INotificationService> notifications = new();
    private readonly Mock<IProjectAccessService> access = new();
    private readonly Mock<IPermissionService> permissions = new();
    private readonly Mock<IBasicDesignDocService> basicDesign = new();
    private readonly int managerId;
    private readonly int recipientId;
    private readonly int projectId;
    private readonly long documentId;
    private readonly long perspectiveDocumentId;
    private readonly long acceptanceDocumentId;
    private readonly int conceptRevisionId;
    private readonly int operationalProjectId;
    private readonly int customerId;

    public DesignReviewServiceTests()
    {
        var saleRole = new Role { Code = "SALE", Name = "Kinh doanh", IsActive = true };
        saleRole.RolePermissions.Add(new RolePermission
        {
            Permission = new Permission { Module = "design.reviews", Action = "receive", IsActive = true },
        });
        db.Add(saleRole);
        var manager = User("design.manager@example.test", "Chủ nhiệm thiết kế");
        var recipient = User("sales.reviewer@example.test", "Kinh doanh góp ý", saleRole);
        var lead = User("design.lead@example.test", "Design Lead");
        var customer = new Customer { Name = "NICON design review customer", Type = CustomerType.Company };
        db.Add(customer);
        db.SaveChanges();
        var operational = new OperationalProject { Code = "NICON-DR-01", Name = "NICON office design", CustomerId = customer.Id };
        db.Add(operational);
        db.SaveChanges();
        var project = new DesignProject
        {
            OperationalProjectId = operational.Id,
            ProjectCode = "DP-NICON-DR-01",
            Name = "Thiết kế văn phòng NICON",
            CustomerId = customer.Id,
            ProjectManagerUserId = manager.Id,
        };
        db.Add(project);
        db.SaveChanges();
        var concept = new ConceptOption
        {
            DesignProjectId = project.Id,
            Name = "Phương án kiến trúc NICON R01",
            Status = ConceptOptionStatus.Drafting,
        };
        var assignee = new OperationalProjectMember
        {
            OperationalProjectId = operational.Id,
            UserId = manager.Id,
            Position = "Kiến trúc sư",
            StartedAt = DateTime.UtcNow.AddDays(-1),
            CreatedByUserId = manager.Id,
            UpdatedByUserId = manager.Id,
        };
        var approver = new OperationalProjectMember
        {
            OperationalProjectId = operational.Id,
            UserId = lead.Id,
            Position = "Design Lead",
            StartedAt = DateTime.UtcNow.AddDays(-1),
            CreatedByUserId = manager.Id,
            UpdatedByUserId = manager.Id,
        };
        db.AddRange(concept, assignee, approver);
        db.SaveChanges();
        var phase = new DesignSchedulePhase
        {
            OperationalProjectId = operational.Id,
            DesignProjectId = project.Id,
            Code = DesignSchedulePhaseCode.Concept,
            PlannedStart = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-5)),
            PlannedEnd = DateOnly.FromDateTime(DateTime.UtcNow),
            Status = DesignScheduleStatus.Completed,
            ProgressPercent = 100,
            Weight = 100,
            CreatedByUserId = manager.Id,
            UpdatedByUserId = manager.Id,
        };
        db.Add(phase);
        db.SaveChanges();
        db.Add(new DesignScheduleTask
        {
            OperationalProjectId = operational.Id,
            DesignProjectId = project.Id,
            PhaseId = phase.Id,
            Code = "CON-ARC-001",
            Name = "Hoàn thiện phương án kiến trúc",
            DepartmentCode = "DESIGN",
            AssigneeMemberId = assignee.Id,
            ApproverMemberId = approver.Id,
            PlannedStart = phase.PlannedStart,
            PlannedEnd = phase.PlannedEnd,
            ActualEnd = phase.PlannedEnd,
            Status = DesignScheduleStatus.Completed,
            ProgressPercent = 100,
            Weight = 100,
            ApprovalStatus = DesignTaskApprovalStatus.Approved,
            CreatedByUserId = manager.Id,
            UpdatedByUserId = manager.Id,
        });
        var document = new ProjectDocument
        {
            OperationalProjectId = operational.Id,
            Category = ProjectDocumentCategory.DesignConcept,
            SourceModule = ProjectDocumentSourceModule.Design,
            SourceEntityType = nameof(ConceptOption),
            SourceRecordId = concept.Id,
            LocalPath = "/files/project-documents/concept.pdf",
            OriginalFileName = "PA-KT-Concept-R01.pdf",
            ContentType = "application/pdf",
            Sha256 = new string('a', 64),
            SyncStatus = ProjectDocumentSyncStatus.Synced,
        };
        db.Add(document);
        var perspective = new ProjectDocument
        {
            OperationalProjectId = operational.Id,
            Category = ProjectDocumentCategory.DesignConcept,
            SourceModule = ProjectDocumentSourceModule.Design,
            SourceEntityType = nameof(ConceptOption),
            SourceRecordId = concept.Id,
            LocalPath = "/files/project-documents/concept-perspective.jpg",
            OriginalFileName = "Phối cảnh văn phòng NICON.jpg",
            ContentType = "image/jpeg",
            Sha256 = new string('b', 64),
            SyncStatus = ProjectDocumentSyncStatus.Synced,
        };
        var acceptance = new ProjectDocument
        {
            OperationalProjectId = operational.Id,
            Category = ProjectDocumentCategory.DesignConcept,
            SourceModule = ProjectDocumentSourceModule.Design,
            SourceEntityType = nameof(ConceptOption),
            SourceRecordId = concept.Id,
            LocalPath = "/files/project-documents/TK-M03.pdf",
            OriginalFileName = "TK-M03-NICON-da-ky.pdf",
            ContentType = "application/pdf",
            Sha256 = new string('c', 64),
            SyncStatus = ProjectDocumentSyncStatus.Synced,
        };
        db.AddRange(perspective, acceptance);
        db.SaveChanges();
        var revision = new ConceptRevision
        {
            ConceptOptionId = concept.Id,
            Number = 0,
            CreatedByUserId = manager.Id,
            Artifacts =
            [
                new ConceptArtifact { ProjectDocumentId = document.Id, Kind = ConceptArtifactKind.Presentation, CreatedByUserId = manager.Id },
                new ConceptArtifact { ProjectDocumentId = perspective.Id, Kind = ConceptArtifactKind.Perspective, CreatedByUserId = manager.Id },
            ],
            Waivers =
            [
                new ConceptChecklistWaiver { Kind = ConceptArtifactKind.SiteRoofPlan, Reason = "Không áp dụng cho hồ sơ thử nghiệm", CreatedByUserId = manager.Id },
                new ConceptChecklistWaiver { Kind = ConceptArtifactKind.FloorPlan, Reason = "Không áp dụng cho hồ sơ thử nghiệm", CreatedByUserId = manager.Id },
                new ConceptChecklistWaiver { Kind = ConceptArtifactKind.Section, Reason = "Không áp dụng cho hồ sơ thử nghiệm", CreatedByUserId = manager.Id },
            ],
        };
        db.Add(revision);
        db.SaveChanges();
        managerId = manager.Id;
        recipientId = recipient.Id;
        projectId = project.Id;
        documentId = document.Id;
        perspectiveDocumentId = perspective.Id;
        acceptanceDocumentId = acceptance.Id;
        operationalProjectId = operational.Id;
        customerId = customer.Id;
        conceptRevisionId = revision.Id;
        access.Setup(item => item.CanViewDesignProjectAsync(It.IsAny<int>(), projectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        access.Setup(item => item.HasAdministrativeBypassAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        access.Setup(item => item.HasDesignTeamPermissionAsync(
                manager.Id, projectId, It.IsAny<DesignProjectAction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        db.ApprovalEmailTemplates.AddRange(ApprovalEmailCatalog.All.Select(d => new ApprovalEmailTemplate
        {
            Code = d.Code,
            SubjectVi = d.DefaultSubject,
            BodyVi = d.DefaultBody,
        }));
        db.SaveChanges();
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new Microsoft.AspNetCore.Http.HostString("nihome.test");
        service = new DesignReviewService(db, new ConceptDossierService(db, new PermissionService(db), access.Object), access.Object, notifications.Object,
            NullLogger<DesignReviewService>.Instance,
            new ConceptOptionService(db, NullLogger<ConceptOptionService>.Instance), basicDesign.Object,
            permissions.Object,
            new DesignAcceptanceMilestoneService(db, notifications.Object, NullLogger<DesignAcceptanceMilestoneService>.Instance),
            new DesignReviewEmails(db,
                new ApprovalEmailService(db, Mock.Of<IEmailService>(), notifications.Object, NullLogger<ApprovalEmailService>.Instance),
                Mock.Of<Microsoft.AspNetCore.Http.IHttpContextAccessor>(a => a.HttpContext == http),
                NullLogger<DesignReviewEmails>.Instance));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Lifecycle_RestrictsRecipientToViewAndComment_ThenRecordsClientDecision(bool canFinalize)
    {
        access.Setup(item => item.CanApproveDesignProjectAsync(managerId, projectId, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(canFinalize);
        permissions.Setup(item => item.HasAsync(managerId, "design.concepts.finalize", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var created = await service.CreateAsync(projectId, new CreateDesignReviewRequest
        {
            Stage = "Concept",
            Title = "Phương án Concept R01",
            RecipientUserIds = [recipientId],
            ProjectDocumentIds = [documentId, perspectiveDocumentId],
            ConceptRevisionId = conceptRevisionId,
        }, managerId, default);
        Assert.Equal("Draft", created.Status);

        var submitted = await service.SubmitInternalAsync(projectId, created.Id, "", managerId, default);
        Assert.Equal("InternalReview", submitted!.Status);
        var visible = await service.ListAsync(projectId, recipientId, default);
        Assert.Single(visible!);
        Assert.False(visible![0].CanManage);
        Assert.True(visible[0].CanComment);

        var commented = await service.AddCommentAsync(projectId, created.Id,
            new AddDesignReviewCommentRequest { Body = "Kinh doanh đề nghị làm rõ vật liệu hoàn thiện." }, recipientId, default);
        Assert.Single(commented!.Comments);

        var consolidated = await service.ConsolidateAsync(projectId, created.Id,
            new ConsolidateDesignReviewRequest { InternalSummary = "Đã cập nhật vật liệu theo góp ý.", RowVersion = "" }, managerId, default);
        Assert.Equal("ReadyForClient", consolidated!.Status);
        var clientSubmitted = await service.SubmitClientAsync(projectId, created.Id, "", managerId, default);
        Assert.Equal("SubmittedToClient", clientSubmitted!.Status);
        var approved = await service.RecordClientDecisionAsync(projectId, created.Id,
            new RecordDesignClientDecisionRequest
            {
                Decision = "ClientApproved",
                RowVersion = "",
                ClientAcceptanceDocumentId = acceptanceDocumentId,
                ClientAcceptanceSignedBy = "Đại diện chủ đầu tư",
                ClientAcceptanceSignedAt = DateTime.UtcNow,
            }, managerId, default);
        Assert.Equal("ClientApproved", approved!.Status);
        // Client approval moves the dossier on only when the recorder could finalize the option by hand.
        var stage = db.DesignProjects.AsNoTracking().Single(item => item.Id == projectId).CurrentStage;
        Assert.Equal(canFinalize ? DesignProjectStage.BasicDesign : DesignProjectStage.Concept, stage);
    }

    /// <summary>A Basic design review sent to the client, with its signed BB-02 uploaded for the same dossier record.</summary>
    private (DesignReview Review, long AcceptanceId) BasicReviewWithAcceptance(int[]? recipients = null)
    {
        var submitted = DesignDocument("ho-so-co-so-kien-truc.pdf", 'd');
        var acceptance = DesignDocument("BB-02-nghiem-thu-co-so.pdf", 'e');
        var review = new DesignReview
        {
            DesignProjectId = projectId,
            Stage = DesignReviewStage.BasicDesign,
            RevisionNumber = 1,
            Title = "Hồ sơ cơ sở",
            Status = DesignReviewStatus.SubmittedToClient,
            DesignManagerUserId = managerId,
            CreatedByUserId = managerId,
            UpdatedByUserId = managerId,
            Recipients = (recipients ?? []).Select(id => new DesignReviewRecipient { UserId = id }).ToList(),
            Documents =
            [
                new DesignReviewDocument
                {
                    ProjectDocumentId = submitted.Id,
                    SourceEntityTypeSnapshot = nameof(BasicDesignDoc),
                    SourceRecordIdSnapshot = 41,
                    Sha256Snapshot = submitted.Sha256,
                },
            ],
        };
        db.Add(review);
        db.SaveChanges();
        return (review, acceptance.Id);
    }

    private ProjectDocument DesignDocument(string fileName, char hash)
    {
        var document = new ProjectDocument
        {
            OperationalProjectId = operationalProjectId,
            Category = ProjectDocumentCategory.DesignBasic,
            SourceModule = ProjectDocumentSourceModule.Design,
            SourceEntityType = nameof(BasicDesignDoc),
            SourceRecordId = 41,
            OriginalFileName = fileName,
            ContentType = "application/pdf",
            LocalPath = "/files/design/" + fileName,
            Sha256 = new string(hash, 64),
            SyncStatus = ProjectDocumentSyncStatus.Synced,
        };
        db.Add(document);
        db.SaveChanges();
        return document;
    }

    private static RecordDesignClientDecisionRequest Bb02Approval(long acceptanceId) => new()
    {
        Decision = "ClientApproved",
        RowVersion = "",
        ClientAcceptanceDocumentId = acceptanceId,
        ClientAcceptanceSignedBy = "Ông Trần Văn Hải - Giám đốc Nhà máy may An Phú",
        ClientAcceptanceSignedAt = DateTime.UtcNow.Date.AddDays(-1).AddHours(5),
    };

    private ContractPaymentMilestone CustomerMilestone(DesignReviewStage? stage, ContractDirection direction = ContractDirection.Upstream)
    {
        var contract = new Contract
        {
            ContractNumber = "HD-DR-" + Guid.NewGuid().ToString("N")[..8],
            CustomerId = customerId,
            OperationalProjectId = operationalProjectId,
            OwnerUserId = recipientId,
            Direction = direction,
            Type = ContractType.DesignAndBuild,
            Status = ContractStatus.InProgress,
            Value = 1_500_000_000m,
        };
        db.Add(contract);
        db.SaveChanges();
        var milestone = new ContractPaymentMilestone
        {
            ContractId = contract.Id,
            Order = 1,
            Name = "Đợt 2 - Nghiệm thu thiết kế cơ sở",
            PercentValue = 100m,
            ResponsibleAccountantUserId = managerId,
            OpensOnDesignStage = stage,
        };
        db.Add(milestone);
        db.SaveChanges();
        return milestone;
    }

    [Fact]
    public async Task SignedBb02_OpensOnlyTheCustomerMilestoneTiedToThatStageAndTellsAccounting()
    {
        access.Setup(item => item.CanApproveDesignProjectAsync(managerId, projectId, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(true);
        var basic = CustomerMilestone(DesignReviewStage.BasicDesign);
        var detail = CustomerMilestone(DesignReviewStage.ShopDrawing);
        var purchase = CustomerMilestone(DesignReviewStage.BasicDesign, ContractDirection.Downstream);
        var (review, bb02) = BasicReviewWithAcceptance();

        await service.RecordClientDecisionAsync(projectId, review.Id, Bb02Approval(bb02), managerId, default);

        db.ChangeTracker.Clear();
        var opened = db.ContractPaymentMilestones.Single(item => item.Id == basic.Id);
        Assert.NotNull(opened.OpenedAt);
        Assert.Equal(review.Id, opened.OpenedByDesignReviewId);
        Assert.Equal(DateTime.UtcNow.Date.AddDays(-1), opened.DueDate);
        Assert.Equal(PaymentMilestoneStatus.Pending, opened.Status);
        Assert.Null(db.ContractPaymentMilestones.Single(item => item.Id == detail.Id).OpenedAt);
        Assert.Null(db.ContractPaymentMilestones.Single(item => item.Id == purchase.Id).OpenedAt);
        notifications.Verify(item => item.NotifyManyFromTemplateAsync(
            It.Is<IEnumerable<int>>(ids => ids.Contains(managerId) && ids.Contains(recipientId)),
            DesignAcceptanceMilestoneService.TemplateCode, It.IsAny<IDictionary<string, string>>(),
            nameof(ContractPaymentMilestone), basic.Id, It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SignedBb02_DueDateIsTheSigningDayUsersSeeInVietnam(bool dateOnly)
    {
        var milestone = CustomerMilestone(DesignReviewStage.BasicDesign);
        var (review, bb02) = BasicReviewWithAcceptance();
        var approval = Bb02Approval(bb02);
        approval.ClientAcceptanceSignedOn = dateOnly ? new DateOnly(2026, 11, 28) : null;
        approval.ClientAcceptanceSignedAt = dateOnly ? null : new DateTime(2026, 11, 27, 17, 0, 0, DateTimeKind.Utc);

        await service.RecordClientDecisionAsync(projectId, review.Id, approval, managerId, default);

        db.ChangeTracker.Clear();
        Assert.Equal(new DateTime(2026, 11, 28), db.ContractPaymentMilestones.Single(item => item.Id == milestone.Id).DueDate);
        Assert.Equal(new DateTime(2026, 11, 27, 17, 0, 0, DateTimeKind.Utc),
            db.DesignReviews.Single(item => item.Id == review.Id).ClientAcceptanceSignedAt);
    }

    [Fact]
    public async Task ClientApproval_RejectsAnOversizedNote()
    {
        var (review, bb02) = BasicReviewWithAcceptance();
        var approval = Bb02Approval(bb02);
        approval.Note = new string('a', 4001);

        var error = await Assert.ThrowsAsync<DesignReviewOperationException>(() =>
            service.RecordClientDecisionAsync(projectId, review.Id, approval, managerId, default));

        Assert.Equal("DESIGN_STAGE_DECISION_INVALID", error.Code);
        Assert.Equal("note", error.Field);
        Assert.Equal(DesignReviewStatus.SubmittedToClient, db.DesignReviews.Single(item => item.Id == review.Id).Status);
    }

    [Theory]
    [InlineData("Rejected")]
    [InlineData("ClientChangesRequested")]
    public async Task ReplacedBasicFile_ReviewCanRecordNegativeDecisionButCannotApprove(string decision)
    {
        var (review, bb02) = BasicReviewWithAcceptance();
        var project = await db.DesignProjects.SingleAsync(item => item.Id == projectId);
        project.CurrentStage = DesignProjectStage.BasicDesign;
        var snapshot = review.Documents.Single();
        var file = db.ProjectDocuments.Single(item => item.Id == snapshot.ProjectDocumentId);
        file.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<DesignReviewOperationException>(() =>
            service.RecordClientDecisionAsync(projectId, review.Id, Bb02Approval(bb02), managerId, default));
        var recorded = await service.RecordClientDecisionAsync(projectId, review.Id,
            new RecordDesignClientDecisionRequest
            {
                Decision = decision,
                RowVersion = "",
                Note = "Revise the submitted layout.",
                ClientDecisionSpeaker = "Customer",
                ClientDecisionChannel = "Meeting",
                ClientDecisionStatedOn = "2026-01-01",
            }, managerId, default);

        Assert.Equal(decision, recorded!.Status);
        db.ChangeTracker.Clear();
        var saved = await db.DesignReviews.Include(item => item.Documents).SingleAsync(item => item.Id == review.Id);
        Assert.Equal(snapshot.ProjectDocumentId, Assert.Single(saved.Documents).ProjectDocumentId);
        Assert.Null(saved.ClientAcceptanceDocumentId);
    }

    [Theory]
    [InlineData(ProjectDocumentSyncStatus.Synced, false)]
    [InlineData(ProjectDocumentSyncStatus.Missing, true)]
    public async Task FrozenConcept_CanCreateRevisionOnlyWhenSignedAcceptanceIsUnavailable(
        ProjectDocumentSyncStatus syncStatus, bool canRevise)
    {
        var revision = await db.ConceptRevisions.SingleAsync(item => item.Id == conceptRevisionId);
        revision.FrozenAt = DateTime.UtcNow;
        var acceptance = await db.ProjectDocuments.SingleAsync(item => item.Id == acceptanceDocumentId);
        acceptance.SyncStatus = syncStatus;
        db.DesignReviews.Add(new DesignReview
        {
            DesignProjectId = projectId,
            ConceptRevisionId = revision.Id,
            Stage = DesignReviewStage.Concept,
            Status = DesignReviewStatus.ClientApproved,
            RevisionNumber = 1,
            DesignManagerUserId = managerId,
            ClientAcceptanceDocumentId = acceptance.Id,
            ClientAcceptanceSignedBy = "Customer",
            ClientAcceptanceSignedAt = DateTime.UtcNow.AddDays(-1),
        });
        db.MasterDataOptions.Add(new MasterDataOption
        {
            Category = "drawing_revision_reason",
            Code = "client-request",
            Name = "Customer request",
            IsActive = true,
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var dossier = new ConceptDossierService(db, new PermissionService(db), access.Object);
        var request = new CreateConceptRevisionRequest { ReasonCode = "client-request" };
        if (canRevise)
        {
            var next = await dossier.CreateRevisionAsync(revision.ConceptOptionId, request, managerId, default);
            Assert.Equal(1, next.Number);
            Assert.Equal(acceptance.Id, (await db.DesignReviews.SingleAsync()).ClientAcceptanceDocumentId);
        }
        else
        {
            await Assert.ThrowsAsync<ConceptOptionOperationException>(() =>
                dossier.CreateRevisionAsync(revision.ConceptOptionId, request, managerId, default));
        }
    }

    [Fact]
    public async Task ClientApprovalOfBasicDesign_NeedsASeparateSignedBb02()
    {
        var milestone = CustomerMilestone(DesignReviewStage.BasicDesign);
        var (review, _) = BasicReviewWithAcceptance();
        var submittedFile = review.Documents.Single().ProjectDocumentId;

        var missing = await Assert.ThrowsAsync<DesignReviewOperationException>(() => service.RecordClientDecisionAsync(
            projectId, review.Id, new RecordDesignClientDecisionRequest { Decision = "ClientApproved", RowVersion = "" },
            managerId, default));
        Assert.Contains("BB-02", missing.Message);
        await Assert.ThrowsAsync<DesignReviewOperationException>(() => service.RecordClientDecisionAsync(
            projectId, review.Id, Bb02Approval(submittedFile), managerId, default));

        db.ChangeTracker.Clear();
        Assert.Equal(DesignReviewStatus.SubmittedToClient, db.DesignReviews.Single(item => item.Id == review.Id).Status);
        Assert.Null(db.ContractPaymentMilestones.Single(item => item.Id == milestone.Id).OpenedAt);
    }

    [Fact]
    public async Task ClientApprovalOfBasicDesign_OpensDetailDesignThroughTheGuardedUnlock()
    {
        permissions.Setup(item => item.HasAsync(managerId, "design.basic.approve", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        access.Setup(item => item.CanApproveDesignProjectAsync(managerId, projectId, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(true);
        var (review, bb02) = BasicReviewWithAcceptance();

        await service.RecordClientDecisionAsync(projectId, review.Id,
            Bb02Approval(bb02), managerId, default);

        basicDesign.Verify(item => item.UnlockShopDrawingAsync(projectId, managerId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ClientApproval_StaysRecordedAndNotifiedWhenTheStageGateIsUnmet()
    {
        permissions.Setup(item => item.HasAsync(managerId, "design.basic.approve", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        access.Setup(item => item.CanApproveDesignProjectAsync(managerId, projectId, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(true);
        basicDesign.Setup(item => item.UnlockShopDrawingAsync(projectId, managerId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BasicDesignDocOperationException("Required disciplines have not been approved."));
        var (review, bb02) = BasicReviewWithAcceptance(recipients: [recipientId]);

        var approved = await service.RecordClientDecisionAsync(projectId, review.Id,
            Bb02Approval(bb02), managerId, default);

        Assert.Equal("ClientApproved", approved!.Status);
        notifications.Verify(item => item.NotifyManyFromTemplateAsync(
            It.IsAny<IEnumerable<int>>(), "design-review.client-decision", It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task SubmitClient_TellsInternalReviewersTheDossierWentToTheClient()
    {
        var created = await service.CreateAsync(projectId, new CreateDesignReviewRequest
        {
            Stage = "Concept",
            Title = "Phương án Concept R02",
            RecipientUserIds = [recipientId],
            ProjectDocumentIds = [documentId, perspectiveDocumentId],
            ConceptRevisionId = conceptRevisionId,
        }, managerId, default);
        await service.SubmitInternalAsync(projectId, created.Id, "", managerId, default);
        await service.ConsolidateAsync(projectId, created.Id,
            new ConsolidateDesignReviewRequest { InternalSummary = "Không có góp ý thêm.", RowVersion = "" }, managerId, default);

        await service.SubmitClientAsync(projectId, created.Id, "", managerId, default);

        notifications.Verify(item => item.NotifyManyFromTemplateAsync(
            It.Is<IEnumerable<int>>(ids => ids.SequenceEqual(new[] { recipientId })),
            "design-review.client-submitted",
            It.Is<IDictionary<string, string>>(data => data["title"] == "Phương án Concept R02" &&
                data["stage"] == NotificationService.Label("designProjects.stage.Concept")),
            "DesignReview", created.Id,
            $"/admin/design-reviews/{projectId}?reviewId={created.Id}", "vi"), Times.Once);
    }

    [Fact]
    public async Task Create_RejectsWrongStageDocument()
    {
        await Assert.ThrowsAsync<DesignReviewOperationException>(() => service.CreateAsync(projectId,
            new CreateDesignReviewRequest
            {
                Stage = "BasicDesign",
                Title = "Wrong category",
                RecipientUserIds = [recipientId],
                ProjectDocumentIds = [documentId],
            }, managerId, default));
        Assert.Empty(db.DesignReviews);
    }

    [Fact]
    public async Task Create_RejectsRecipientOutsideApprovedBusinessRoles()
    {
        var observer = User("observer@example.test", "Người không thuộc luồng trình");

        await Assert.ThrowsAsync<DesignReviewOperationException>(() => service.CreateAsync(projectId,
            new CreateDesignReviewRequest
            {
                Stage = "Concept",
                Title = "Phương án không đúng người nhận",
                RecipientUserIds = [observer.Id],
                ProjectDocumentIds = [documentId],
            }, managerId, default));
    }

    [Fact]
    public async Task Create_ExpandsDepartmentIntoActiveRecipientsWithReceivePermission()
    {
        var (department, role) = CreateDepartment("DESIGN_DEPT");
        var first = User("dept.architect.one@example.test", "Kiến trúc sư 1", role);
        var second = User("dept.architect.two@example.test", "Kiến trúc sư 2", role);
        var inactive = User("dept.architect.inactive@example.test", "Kiến trúc sư nghỉ việc", role);
        inactive.IsActive = false;
        var manager = await db.Users.SingleAsync(item => item.Id == managerId);
        manager.RoleEntity = role;
        await db.SaveChangesAsync();

        var created = await service.CreateAsync(projectId, new CreateDesignReviewRequest
        {
            Stage = "Concept",
            Title = "Phương án gửi theo phòng ban",
            RecipientDepartmentRoleGroupIds = [department.Id],
            ProjectDocumentIds = [documentId, perspectiveDocumentId],
            ConceptRevisionId = conceptRevisionId,
        }, managerId, default);

        Assert.Equal(
            new[] { first.Id, second.Id }.OrderBy(id => id),
            created.Recipients.Select(item => item.UserId).OrderBy(id => id));
    }

    [Fact]
    public async Task Create_DeduplicatesRecipientChosenDirectlyAndThroughDepartment()
    {
        var (department, role) = CreateDepartment("DESIGN_DEPT");
        var direct = User("dept.direct@example.test", "Người nhận trực tiếp", role);

        var created = await service.CreateAsync(projectId, new CreateDesignReviewRequest
        {
            Stage = "Concept",
            Title = "Phương án chọn cả người và phòng ban",
            RecipientUserIds = [direct.Id],
            RecipientDepartmentRoleGroupIds = [department.Id],
            ProjectDocumentIds = [documentId, perspectiveDocumentId],
            ConceptRevisionId = conceptRevisionId,
        }, managerId, default);

        Assert.Equal([direct.Id], created.Recipients.Select(item => item.UserId));
    }

    [Fact]
    public async Task Create_RejectsDepartmentWithoutEligibleRecipients()
    {
        var department = new RoleGroup { Code = "NO_REVIEW_DEPT", LabelKey = "rbac.group.none", IsActive = true };
        var role = new Role { Code = "NO_REVIEW_ROLE", Name = "Không nhận hồ sơ", IsActive = true, RoleGroup = department };
        db.AddRange(department, role);
        db.SaveChanges();
        User("no.permission@example.test", "Không có quyền nhận", role);

        var error = await Assert.ThrowsAsync<DesignReviewOperationException>(() => service.CreateAsync(projectId,
            new CreateDesignReviewRequest
            {
                Stage = "Concept",
                Title = "Phương án phòng ban rỗng",
                RecipientDepartmentRoleGroupIds = [department.Id],
                ProjectDocumentIds = [documentId, perspectiveDocumentId],
                ConceptRevisionId = conceptRevisionId,
            }, managerId, default));

        Assert.Contains("Phòng ban", error.Message);
        Assert.Empty(db.DesignReviews);
    }

    [Fact]
    public async Task Create_RejectsInactiveDepartment()
    {
        var department = new RoleGroup { Code = "INACTIVE_DEPT", LabelKey = "rbac.group.inactive", IsActive = false };
        db.Add(department);
        db.SaveChanges();

        var error = await Assert.ThrowsAsync<DesignReviewOperationException>(() => service.CreateAsync(projectId,
            new CreateDesignReviewRequest
            {
                Stage = "Concept",
                Title = "Phương án phòng ban ngừng hoạt động",
                RecipientDepartmentRoleGroupIds = [department.Id],
                ProjectDocumentIds = [documentId, perspectiveDocumentId],
                ConceptRevisionId = conceptRevisionId,
            }, managerId, default));

        Assert.Contains("Phòng ban", error.Message);
        Assert.Empty(db.DesignReviews);
    }

    [Fact]
    public async Task Create_RejectsEmptyRecipientSelection()
    {
        var error = await Assert.ThrowsAsync<DesignReviewOperationException>(() => service.CreateAsync(projectId,
            new CreateDesignReviewRequest
            {
                Stage = "Concept",
                Title = "Phương án không có người nhận",
                ProjectDocumentIds = [documentId, perspectiveDocumentId],
                ConceptRevisionId = conceptRevisionId,
            }, managerId, default));

        Assert.Contains("người nhận hoặc một phòng ban", error.Message);
    }

    [Fact]
    public async Task SubmitInternal_DoesNotWaitForStageTasks()
    {
        var created = await CreateReviewAsync();
        db.DesignScheduleTasks.RemoveRange(db.DesignScheduleTasks);
        await db.SaveChangesAsync();

        var submitted = await service.SubmitInternalAsync(projectId, created.Id, "", managerId, default);

        Assert.Equal("InternalReview", submitted!.Status);
    }

    [Fact]
    public async Task SubmitInternal_IsOpenToATeamMemberWithTheUpdateRight_AndRefusedWithout()
    {
        var created = await CreateReviewAsync();

        var refused = await Assert.ThrowsAsync<DesignReviewOperationException>(() =>
            service.SubmitInternalAsync(projectId, created.Id, "", recipientId, default));
        Assert.Contains("thành viên đội ngũ thiết kế", refused.Message);

        access.Setup(item => item.HasDesignTeamPermissionAsync(
                recipientId, projectId, DesignProjectAction.Update, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var submitted = await service.SubmitInternalAsync(projectId, created.Id, "", recipientId, default);

        Assert.Equal("InternalReview", submitted!.Status);
    }

    [Fact]
    public async Task SubmitInternal_RejectsChangedEvidenceSnapshot()
    {
        var created = await CreateReviewAsync();
        var document = db.ProjectDocuments.Single(item => item.Id == documentId);
        document.Sha256 = new string('b', 64);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<DesignReviewOperationException>(() =>
            service.SubmitInternalAsync(projectId, created.Id, "", managerId, default));
    }

    public void Dispose() => db.Dispose();

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task RecipientEligibility_UsesCapabilityAndActiveRoleInsteadOfRoleCode(bool granted, bool activeRole)
    {
        var recipient = await db.Users.Include(item => item.RoleEntity).ThenInclude(role => role!.RolePermissions)
            .SingleAsync(item => item.Id == recipientId);
        recipient.RoleEntity!.Code = "NICON_CM_REVIEWER";
        recipient.RoleEntity.IsActive = activeRole;
        if (!granted) db.RolePermissions.RemoveRange(recipient.RoleEntity.RolePermissions);
        await db.SaveChangesAsync();

        var candidates = await service.ListRecipientCandidatesAsync(projectId, managerId, default);
        Assert.Equal(granted && activeRole, candidates.Any(item => item.UserId == recipientId));
        if (granted && activeRole)
            Assert.Equal("Draft", (await CreateReviewAsync()).Status);
        else
        {
            await Assert.ThrowsAsync<DesignReviewOperationException>(CreateReviewAsync);
            Assert.Empty(db.DesignReviews);
        }
    }

    [Fact]
    public async Task RecipientCandidates_CarryTheEmailSoTheScreenCanHideUnreachablePeople()
    {
        var email = (await db.Users.SingleAsync(item => item.Id == recipientId)).Email;
        Assert.False(string.IsNullOrWhiteSpace(email));

        var candidates = await service.ListRecipientCandidatesAsync(projectId, managerId, default);

        Assert.Equal(email, candidates.Single(item => item.UserId == recipientId).Email);
    }

    [Fact]
    public async Task ApprovalEmails_AreOneEmailPerStep_AndTheReturnCarriesTheReason()
    {
        var created = await CreateReviewAsync();
        await service.SubmitInternalAsync(projectId, created.Id, "", managerId, default);
        await service.ReturnInternallyAsync(projectId, created.Id,
            new ReturnDesignReviewRequest { Reason = "Cần bổ sung phối cảnh", RowVersion = "" }, managerId, default);

        var emails = db.ApprovalEmails.AsNoTracking().OrderBy(item => item.Id).ToList();
        Assert.Equal([DesignReviewEmails.Requested, DesignReviewEmails.Returned],
            emails.Select(item => item.TemplateCode));
        // The request goes to the recipients; the internal return goes back to the manager.
        Assert.Equal([recipientId, managerId], emails.Select(item => item.ToUserId));
        Assert.Contains(db.Users.Find(managerId)!.Email!, emails[0].CcEmailsJson);
        Assert.Contains(db.Users.Find(recipientId)!.Email!, emails[1].CcEmailsJson);
        Assert.Contains("Cần bổ sung phối cảnh", emails[1].Body);
    }

    [Fact]
    public async Task SubmitInternal_WithSeveralRecipients_QueuesOneEmailCopyingThemAll()
    {
        var created = await CreateReviewAsync();
        var lead = await db.Users.SingleAsync(item => item.Email == "design.lead@example.test");
        db.Add(new DesignReviewRecipient { DesignReviewId = created.Id, UserId = lead.Id });
        await db.SaveChangesAsync();

        await service.SubmitInternalAsync(projectId, created.Id, "", managerId, default);

        var email = await db.ApprovalEmails.AsNoTracking().SingleAsync(item => item.TemplateCode == DesignReviewEmails.Requested);
        Assert.NotEqual(managerId, email.ToUserId);
        var copied = JsonSerializer.Deserialize<string[]>(email.CcEmailsJson)!;
        Assert.Equal(["design.lead@example.test", "sales.reviewer@example.test"],
            new[] { email.ToEmail, copied[0] }.Order());
        Assert.Equal((await db.Users.FindAsync(managerId))!.Email, copied[^1]);
    }

    [Fact]
    public async Task SubmitInternal_RecipientWithoutEmail_IsBlockedAndTheReviewStaysADraft()
    {
        var created = await CreateReviewAsync();
        (await db.Users.FindAsync(recipientId))!.Email = "";
        await db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ApprovalEmailMissingException>(() =>
            service.SubmitInternalAsync(projectId, created.Id, "", managerId, default));

        Assert.Equal([recipientId], error.People.Select(person => person.UserId));
        Assert.Equal(DesignReviewStatus.Draft, (await db.DesignReviews.SingleAsync()).Status);
        Assert.Empty(db.ApprovalEmails);
    }

    [Fact]
    public async Task SubmitInternal_DepartmentMemberWithoutEmail_IsBlockedAndNamed()
    {
        var (department, role) = CreateDepartment("DESIGN_DEPT");
        User("dept.architect.one@example.test", "Kiến trúc sư có email", role);
        var withoutEmail = User("", "Kiến trúc sư thiếu email", role);
        var created = await service.CreateAsync(projectId, new CreateDesignReviewRequest
        {
            Stage = "Concept",
            Title = "Phương án gửi theo phòng ban",
            RecipientDepartmentRoleGroupIds = [department.Id],
            ProjectDocumentIds = [documentId, perspectiveDocumentId],
            ConceptRevisionId = conceptRevisionId,
        }, managerId, default);

        var error = await Assert.ThrowsAsync<ApprovalEmailMissingException>(() =>
            service.SubmitInternalAsync(projectId, created.Id, "", managerId, default));

        Assert.Equal([withoutEmail.Id], error.People.Select(person => person.UserId));
        Assert.Equal(DesignReviewStatus.Draft, (await db.DesignReviews.SingleAsync()).Status);
        Assert.Empty(db.ApprovalEmails);
    }

    private Task<DesignReviewResponse> CreateReviewAsync() => service.CreateAsync(projectId,
        new CreateDesignReviewRequest
        {
            Stage = "Concept",
            Title = "Phương án Concept R01",
            RecipientUserIds = [recipientId],
            ProjectDocumentIds = [documentId, perspectiveDocumentId],
            ConceptRevisionId = conceptRevisionId,
        }, managerId, default);

    private (RoleGroup Department, Role Role) CreateDepartment(string code)
    {
        var department = new RoleGroup
        {
            Code = code,
            LabelKey = $"rbac.group.{code.ToLowerInvariant()}",
            IsActive = true,
        };
        var role = new Role
        {
            Code = $"{code}_ARCHITECT",
            Name = "Architect",
            IsActive = true,
            RoleGroup = department,
        };
        role.RolePermissions.Add(new RolePermission
        {
            Permission = new Permission { Module = "design.reviews", Action = "receive", IsActive = true },
        });
        db.AddRange(department, role);
        db.SaveChanges();
        return (department, role);
    }

    private ApplicationUser User(string email, string name, Role? role = null)
    {
        var user = new ApplicationUser
        {
            Email = email,
            PhoneNumber = $"09{db.Users.Count() + 1:00000000}",
            FullName = name,
            PasswordHash = "test",
            IsActive = true,
            RoleEntity = role,
        };
        db.Add(user);
        db.SaveChanges();
        return user;
    }
}
