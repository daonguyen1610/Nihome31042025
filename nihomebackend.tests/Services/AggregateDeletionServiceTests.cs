using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.HardDelete;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class AggregateDeletionServiceTests : IDisposable
{
    private readonly AppDbContext db = DbContextFactory.Create();
    private readonly Mock<IProjectDocumentStagingService> projectDocuments = new();

    public void Dispose() => db.Dispose();

    [Fact]
    public async Task DeleteOperationalProjectAsync_RemovesConstructionPreparations()
    {
        var project = new OperationalProject { Code = "OP-1", Name = "Project", CustomerId = 1 };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        var first = new ConstructionPreparation { OperationalProjectId = project.Id, Version = 1 };
        db.ConstructionPreparations.Add(first);
        await db.SaveChangesAsync();
        db.ConstructionPreparations.Add(new ConstructionPreparation
        {
            OperationalProjectId = project.Id,
            Version = 2,
            SupersedesPreparationId = first.Id,
        });
        await db.SaveChangesAsync();

        await AggregateDeletionService.DeleteOperationalProjectAsync(
            db, project, projectDocuments.Object, null, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.False(await db.OperationalProjects.AnyAsync(item => item.Id == project.Id));
        Assert.False(await db.ConstructionPreparations.AnyAsync(
            item => item.OperationalProjectId == project.Id));
    }

    // Q-16 step 2: construction work belongs to the Project; a dossier is only its source.
    [Fact]
    public async Task DeleteDesignProjectsAsync_UnlinksConstructionWork_AndKeepsItsDependencies()
    {
        var (project, dossier) = await SeedProjectWithDossierAsync();
        var (first, second) = await SeedConstructionWorkAsync(project.Id, dossier.Id);

        await AggregateDeletionService.DeleteDesignProjectsAsync(
            db, [dossier.Id], projectDocuments.Object, null, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.False(await db.DesignProjects.AnyAsync(item => item.Id == dossier.Id));
        Assert.Equal(2, await db.ConstructionTasks.CountAsync(item => item.OperationalProjectId == project.Id && item.DesignProjectId == null));
        Assert.True(await db.ConstructionTaskDependencies.AnyAsync(item => item.TaskId == second && item.PredecessorTaskId == first));
        Assert.Null((await db.SiteDiaries.SingleAsync()).DesignProjectId);
        Assert.Null((await db.PunchItems.SingleAsync()).DesignProjectId);
        Assert.Null((await db.AcceptanceRecords.SingleAsync(item => item.OperationalProjectId == project.Id)).DesignProjectId);
        Assert.Null((await db.AsBuiltDocuments.SingleAsync(item => item.OperationalProjectId == project.Id)).DesignProjectId);
        Assert.Null((await db.HandoverRecords.SingleAsync(item => item.OperationalProjectId == project.Id)).DesignProjectId);
    }

    [Fact]
    public async Task DeleteDesignProjectsAsync_DropsQueuedApprovalEmailsOfItsRecords_AndKeepsOthers()
    {
        var (_, dossier) = await SeedProjectWithDossierAsync();
        var review = new DesignReview { DesignProjectId = dossier.Id, DesignManagerUserId = 1, Title = "Concept R01" };
        db.DesignReviews.Add(review);
        await db.SaveChangesAsync();
        db.ApprovalEmails.AddRange(
            new ApprovalEmail { TemplateCode = "design-review.internal-requested", RefEntityType = "DesignReview", RefEntityId = review.Id },
            new ApprovalEmail { TemplateCode = "design-review.internal-requested", RefEntityType = "DesignReview", RefEntityId = review.Id + 100 });
        await db.SaveChangesAsync();

        await AggregateDeletionService.DeleteDesignProjectsAsync(
            db, [dossier.Id], projectDocuments.Object, null, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.Equal(review.Id + 100, (await db.ApprovalEmails.SingleAsync()).RefEntityId);
    }

    // QA/QC dossiers belong to the Project; a dossier's IFC release going away only clears the link.
    [Fact]
    public async Task DeleteDesignProjectsAsync_UnlinksQaQcDossierOfItsIfcRelease_AndKeepsTheDossier()
    {
        var (project, dossier) = await SeedProjectWithDossierAsync();
        var (release, qaQcDossier) = await SeedQaQcDossierOfIfcReleaseAsync(project.Id, dossier.Id);

        var impact = await DeletionImpactPlanner.ForDesignProjectAsync(db, dossier.Id, CancellationToken.None);
        Assert.Contains(impact!.Items, item => item.Key == "design.qaQcDossiers"
            && item.Action == DeletionImpactActions.Unlink && item.Count == 1);

        await AggregateDeletionService.DeleteDesignProjectsAsync(
            db, [dossier.Id], projectDocuments.Object, null, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.False(await db.IfcReleases.AnyAsync(item => item.Id == release.Id));
        Assert.Null((await db.QaQcDossiers.SingleAsync(item => item.Id == qaQcDossier.Id)).IfcReleaseId);
    }

    [Fact]
    public async Task DesignProjectDeletionImpact_ListsSentEmailsAsDelete_AndBlocksOnesStillWaitingToSend()
    {
        var (project, dossier) = await SeedProjectWithDossierAsync();
        var review = new DesignReview { DesignProjectId = dossier.Id, DesignManagerUserId = 1, Title = "Concept R01" };
        var task = new DesignScheduleTask
        {
            OperationalProjectId = project.Id,
            DesignProjectId = dossier.Id,
            Code = "CON-ARC-001",
            Name = "Phương án kiến trúc",
            DepartmentCode = "DESIGN",
        };
        var release = new IfcRelease { DesignProjectId = dossier.Id, ReleaseNumber = "IFC-001", Title = "Bản vẽ IFC đợt 1" };
        db.AddRange(review, task, release);
        await db.SaveChangesAsync();
        db.ApprovalEmails.AddRange(
            new ApprovalEmail { RefEntityType = DesignReviewEmails.RefType, RefEntityId = review.Id, Status = ApprovalEmail.Sent },
            new ApprovalEmail { RefEntityType = DesignReviewEmails.RefType, RefEntityId = review.Id, Status = ApprovalEmail.Sending },
            new ApprovalEmail { RefEntityType = DesignReviewEmails.RefType, RefEntityId = review.Id + 100, Status = ApprovalEmail.Pending },
            new ApprovalEmail { RefEntityType = DesignTaskEmails.RefType, RefEntityId = task.Id, Status = ApprovalEmail.Sent },
            new ApprovalEmail { RefEntityType = IfcReleaseEmails.RefType, RefEntityId = release.Id, Status = ApprovalEmail.NeedsAction },
            new ApprovalEmail { RefEntityType = IfcReleaseEmails.RefType, RefEntityId = release.Id, Status = ApprovalEmail.Pending });
        await db.SaveChangesAsync();

        var impact = await DeletionImpactPlanner.ForDesignProjectAsync(db, dossier.Id, CancellationToken.None);

        Assert.Contains(impact!.Items, item => item.Key == "design.approvalEmails"
            && item.Action == DeletionImpactActions.Delete && item.Count == 3);
        Assert.Contains(impact.Items, item => item.Key == "design.approvalEmailsPending"
            && item.Action == DeletionImpactActions.Block && item.Count == 2);
        Assert.False(impact.CanDelete);
    }

    [Fact]
    public async Task OperationalProjectDeletionImpact_ListsTheEmailsOfItsOpenBoqAndRequests_AndBlocksOnesStillWaiting()
    {
        var (project, _) = await SeedProjectWithDossierAsync();
        var draftBoq = new ProjectBoqRevision { OperationalProjectId = project.Id, RevisionNumber = 2, Status = ProjectBoqRevisionStatus.Rejected };
        var request = new MaterialRequest { OperationalProjectId = project.Id, Code = "MR-Q16-01", Status = MaterialRequestStatus.Cancelled };
        db.AddRange(draftBoq, request);
        await db.SaveChangesAsync();
        db.ApprovalEmails.AddRange(
            new ApprovalEmail { RefEntityType = ProcurementEmails.BoqRefType, RefEntityId = draftBoq.Id, Status = ApprovalEmail.Sent },
            new ApprovalEmail { RefEntityType = ProcurementEmails.RequestRefType, RefEntityId = request.Id, Status = ApprovalEmail.NeedsAction },
            new ApprovalEmail { RefEntityType = ProcurementEmails.RequestRefType, RefEntityId = request.Id, Status = ApprovalEmail.Pending },
            new ApprovalEmail { RefEntityType = ProcurementEmails.RequestRefType, RefEntityId = request.Id + 100, Status = ApprovalEmail.Pending });
        await db.SaveChangesAsync();

        var impact = await DeletionImpactPlanner.ForOperationalProjectAsync(db, project.Id, CancellationToken.None);

        Assert.Contains(impact!.Items, item => item.Key == "operations.approvalEmails"
            && item.Action == DeletionImpactActions.Delete && item.Count == 2);
        Assert.Contains(impact.Items, item => item.Key == "operations.approvalEmailsPending"
            && item.Action == DeletionImpactActions.Block && item.Count == 1);
        Assert.False(impact.CanDelete);
    }

    [Fact]
    public async Task OperationalProjectDeletion_ListsAndRemovesItsScheduleAndWorkPackageEmails_AndBlocksOnesStillWaiting()
    {
        var (project, _) = await SeedProjectWithDossierAsync();
        var revision = new ProjectScheduleRevision { OperationalProjectId = project.Id, Version = 1, CreatedByUserId = 1 };
        db.ProjectScheduleRevisions.Add(revision);
        await db.SaveChangesAsync();
        var plan = new CmScheduleBaseline { OperationalProjectId = project.Id, CrmRevisionId = revision.Id, Version = 1, Status = "Draft", ItemsJson = "[]" };
        var review = new DepartmentFinanceReview { CreatedByUserId = 1, UpdatedByUserId = 1 };
        db.AddRange(plan, new DepartmentWorkPackage
        {
            Code = "WP-Q16-FIN",
            Name = "Rà soát tài chính nhà xưởng",
            OperationalProjectId = project.Id,
            LeadUserId = 1,
            CreatedByUserId = 1,
            UpdatedByUserId = 1,
            FinanceReview = review,
        });
        await db.SaveChangesAsync();
        var waiting = new ApprovalEmail { RefEntityType = CmScheduleNotifier.RefType, RefEntityId = plan.Id, Status = ApprovalEmail.Pending };
        var otherProject = new ApprovalEmail { RefEntityType = ProjectScheduleNotifier.RefType, RefEntityId = revision.Id + 100, Status = ApprovalEmail.Sent };
        db.ApprovalEmails.AddRange(waiting, otherProject,
            new ApprovalEmail { RefEntityType = ProjectScheduleNotifier.RefType, RefEntityId = revision.Id, Status = ApprovalEmail.Sent },
            new ApprovalEmail { RefEntityType = EntityTypes.DepartmentFinanceReview, RefEntityId = review.Id, Status = ApprovalEmail.NeedsAction });
        await db.SaveChangesAsync();

        var impact = await DeletionImpactPlanner.ForOperationalProjectAsync(db, project.Id, CancellationToken.None);

        Assert.Contains(impact!.Items, item => item.Key == "operations.scheduleEmails"
            && item.Action == DeletionImpactActions.Delete && item.Count == 1);
        Assert.Contains(impact.Items, item => item.Key == "operations.scheduleEmailsInFlight"
            && item.Action == DeletionImpactActions.Block && item.Count == 1);
        Assert.Contains(impact.Items, item => item.Key == "operations.approvalEmails"
            && item.Action == DeletionImpactActions.Delete && item.Count == 1);

        waiting.Status = ApprovalEmail.Sent;
        await db.SaveChangesAsync();
        await AggregateDeletionService.DeleteOperationalProjectAsync(db, project, projectDocuments.Object, null, CancellationToken.None);
        await db.SaveChangesAsync();
        Assert.Equal([otherProject.Id], await db.ApprovalEmails.Select(email => email.Id).ToListAsync());
    }

    [Fact]
    public async Task DesignProjectDeletionImpact_ListsTheDossiersConstructionWorkAsUnlink()
    {
        var (project, dossier) = await SeedProjectWithDossierAsync();
        await SeedConstructionWorkAsync(project.Id, dossier.Id);

        var impact = await DeletionImpactPlanner.ForDesignProjectAsync(db, dossier.Id, CancellationToken.None);

        foreach (var (key, count) in new[] { ("design.constructionTasks", 2), ("design.siteDiaries", 1), ("design.punchItems", 1),
                     ("design.acceptanceRecords", 1), ("design.asBuiltDocuments", 1), ("design.handoverRecords", 1) })
            Assert.Contains(impact!.Items, item => item.Key == key && item.Action == DeletionImpactActions.Unlink && item.Count == count);
    }

    [Fact]
    public async Task DeleteOperationalProjectAsync_DeletesItsConstructionWork_WithOrWithoutADossier()
    {
        var (project, dossier) = await SeedProjectWithDossierAsync();
        await SeedConstructionWorkAsync(project.Id, dossier.Id);
        db.ConstructionTasks.Add(new ConstructionTask
        {
            OperationalProjectId = project.Id,
            TaskCode = "T-003",
            Name = "Chỉ theo Dự án",
            PlannedStart = new DateOnly(2026, 12, 1),
            PlannedEnd = new DateOnly(2026, 12, 2),
        });
        await db.SaveChangesAsync();

        await AggregateDeletionService.DeleteOperationalProjectAsync(
            db, project, projectDocuments.Object, null, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.False(await db.ConstructionTasks.AnyAsync());
        Assert.False(await db.ConstructionTaskDependencies.AnyAsync());
        Assert.False(await db.SiteDiaries.AnyAsync());
        Assert.False(await db.PunchItems.AnyAsync());
        Assert.False(await db.AcceptanceRecords.AnyAsync());
        Assert.False(await db.AsBuiltDocuments.AnyAsync());
        Assert.False(await db.HandoverRecords.AnyAsync());
    }

    // The Project is the central record: its gates and site requests go with it, and the company's equipment returns to the warehouse.
    [Fact]
    public async Task DeleteOperationalProjectAsync_DeletesGatesAndSiteRequests_AndReturnsEquipmentToTheWarehouse()
    {
        var (project, _) = await SeedProjectWithDossierAsync();
        db.ProjectClosureGates.Add(new ProjectClosureGate
        {
            OperationalProjectId = project.Id,
            SubmittedByUserId = 1,
            ApproverUserId = 2,
        });
        db.ConstructionResourceRequests.Add(new ConstructionResourceRequest
        {
            Lines = [new ConstructionResourceRequestLine { Unit = "m3" }],
            OperationalProjectId = project.Id,
            Code = "RR-1",
            Reason = "Đổ bê tông",
            CreatedByUserId = 1,
            LastEditedByUserId = 1,
        });
        var machine = new Equipment { Code = "TB-01", Name = "Máy phát", CurrentProjectId = project.Id, HolderUserId = 1 };
        db.Equipment.Add(machine);
        await db.SaveChangesAsync();
        db.EquipmentTransfers.Add(new EquipmentTransfer
        {
            EquipmentId = machine.Id,
            ToProjectId = project.Id,
            CreatedByUserId = 1,
            ConfirmerUserId = 2,
        });
        await db.SaveChangesAsync();

        var impact = await DeletionImpactPlanner.ForOperationalProjectAsync(db, project.Id, CancellationToken.None);
        Assert.True(impact!.CanDelete);
        Assert.Contains(impact.Items, item => item.Key == "operations.equipment" && item.Action == DeletionImpactActions.Unlink);

        await AggregateDeletionService.DeleteOperationalProjectAsync(
            db, await db.OperationalProjects.SingleAsync(item => item.Id == project.Id), projectDocuments.Object, null, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.False(await db.ProjectClosureGates.AnyAsync());
        Assert.False(await db.ConstructionResourceRequests.AnyAsync());
        Assert.Null((await db.Equipment.SingleAsync()).CurrentProjectId);
        var transfers = await db.EquipmentTransfers.OrderBy(item => item.Id).ToListAsync();
        Assert.Equal(2, transfers.Count);
        Assert.Null(transfers[0].ToProjectId);
        Assert.Equal(EquipmentTransferStatus.Confirmed, transfers[1].Status);
    }

    [Fact]
    public async Task DeleteOperationalProjectAsync_DeletesRfqsAndApprovedBoqs_AndKeepsTheQuoteThatUsedTheBoq()
    {
        var (project, _) = await SeedProjectWithDossierAsync();
        var boq = new ProjectBoqRevision
        {
            OperationalProjectId = project.Id,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
        };
        var line = new ProjectBoqLine { ProjectBoqRevision = boq, ItemCode = "A.01", Description = "Bê tông", Unit = "m3" };
        db.ProjectBoqLines.Add(line);
        var quote = new Quote { Code = "BG-1", ProjectBoqRevision = boq };
        db.ProjectBoqForecasts.Add(new ProjectBoqForecast { OperationalProject = project, ItemCode = "A.01", Unit = "m3" });
        db.Quotes.Add(quote);
        var contract = new Contract { ContractNumber = "HD-1" };
        db.ContractLines.Add(new ContractLine { Contract = contract, ProjectBoqLine = line, Quantity = 4, NegotiatedUnitPrice = 900 });
        var rfq = new Rfq { OperationalProjectId = project.Id, Code = "RFQ-1", SourceBoqRevision = boq };
        rfq.Lines.Add(new RfqLine { ProjectBoqLine = line });
        db.Rfqs.Add(rfq);
        await db.SaveChangesAsync();

        var impact = await DeletionImpactPlanner.ForOperationalProjectAsync(db, project.Id, CancellationToken.None);
        Assert.True(impact!.CanDelete);
        Assert.Contains(impact.Items, item => item.Key == "operations.rfqs" && item.Action == DeletionImpactActions.Delete);
        Assert.Contains(impact.Items, item => item.Key == "operations.procurementApprovedBoqs" && item.Action == DeletionImpactActions.Delete);

        await AggregateDeletionService.DeleteOperationalProjectAsync(
            db, await db.OperationalProjects.SingleAsync(item => item.Id == project.Id), projectDocuments.Object, null, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.False(await db.Rfqs.AnyAsync());
        Assert.False(await db.Set<RfqLine>().AnyAsync());
        Assert.False(await db.ProjectBoqRevisions.AnyAsync());
        Assert.False(await db.ProjectBoqForecasts.AnyAsync());
        Assert.False(await db.ProjectBoqLines.AnyAsync());
        Assert.Null((await db.Quotes.SingleAsync()).ProjectBoqRevisionId);
        Assert.Contains(db.AuditLogs, item => item.Action == "contract.boq_lines_removed" &&
            item.ResourceId == contract.Id.ToString() && item.MetadataJson!.Contains("A.01"));
        Assert.Contains(db.AuditLogs, item => item.Action == "quote.boq_revision_unlinked" &&
            item.ResourceId == quote.Id.ToString());
    }

    [Fact]
    public async Task DeleteOperationalProjectAsync_CancelsWaitingEquipmentMoves_AndAuditsTheReturnToTheWarehouse()
    {
        var (project, _) = await SeedProjectWithDossierAsync();
        var machine = new Equipment { Code = "TB-1", Name = "May cat", CurrentProjectId = project.Id, HolderUserId = 1 };
        db.Equipment.Add(machine);
        await db.SaveChangesAsync();
        db.EquipmentTransfers.AddRange(
            new EquipmentTransfer { EquipmentId = machine.Id, FromProjectId = project.Id, Status = EquipmentTransferStatus.Pending, CreatedByUserId = 1, ConfirmerUserId = 2 },
            new EquipmentTransfer { EquipmentId = machine.Id, ToProjectId = project.Id, Status = EquipmentTransferStatus.Confirmed, CreatedByUserId = 1, ConfirmerUserId = 2 });
        await db.SaveChangesAsync();

        var impact = await DeletionImpactPlanner.ForOperationalProjectAsync(db, project.Id, CancellationToken.None);
        Assert.Contains(impact!.Items, item => item.Key == "operations.equipmentTransfersCancelled" && item.Count == 1);
        Assert.Contains(impact.Items, item => item.Key == "operations.equipmentTransfers" && item.Count == 1);

        await AggregateDeletionService.DeleteOperationalProjectAsync(
            db, await db.OperationalProjects.SingleAsync(item => item.Id == project.Id), projectDocuments.Object, 7, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.Null((await db.Equipment.SingleAsync()).CurrentProjectId);
        var transfers = await db.EquipmentTransfers.OrderBy(item => item.Id).ToListAsync();
        Assert.Equal(EquipmentTransferStatus.Cancelled, transfers[0].Status);
        Assert.Equal(EquipmentTransferStatus.Confirmed, transfers[1].Status);
        Assert.All(transfers, item => Assert.True(item.FromProjectId is null && item.ToProjectId is null));
        // The history card gets a confirmed move for the return, with the deleted project named in the note.
        Assert.Equal(3, transfers.Count);
        Assert.Equal(EquipmentTransferStatus.Confirmed, transfers[2].Status);
        Assert.Contains(project.Code, transfers[2].Note);
        Assert.Equal(7, transfers[2].CreatedByUserId);
        Assert.Contains(db.Notifications, item => item.UserId == 2 && item.Title == "equipment.notice.transferCancelled");
        Assert.Single(db.AuditLogs.Where(item => item.Action == "equipment.returned_to_warehouse" && item.ActorUserId == 7));
        Assert.Equal(2, db.AuditLogs.Count(item => item.Action == "equipment_transfer.project_unlinked"));
    }

    // A posted receipt of another project that drew on this project's material request is ledger data, so the delete stops.
    [Fact]
    public async Task OperationalProjectDeletionImpact_BlocksOnAPostedReceiptOfAnotherProjectThatUsesItsRequest()
    {
        var (project, _) = await SeedProjectWithDossierAsync();
        var request = new MaterialRequest { OperationalProjectId = project.Id, Code = "MR-9", Status = MaterialRequestStatus.Approved };
        var boqLine = new ProjectBoqLine
        {
            ProjectBoqRevision = new ProjectBoqRevision { OperationalProjectId = project.Id + 99, RevisionNumber = 1 },
            ItemCode = "B.01",
            Description = "x",
            Unit = "m",
        };
        var requestLine = new MaterialRequestLine { MaterialRequest = request, ProjectBoqLine = boqLine };
        db.WarehouseReceipts.Add(new WarehouseReceipt
        {
            OperationalProjectId = project.Id + 1,
            Code = "PN-9",
            Status = WarehouseLedgerStatus.Posted,
            Lines = [new WarehouseReceiptLine { MaterialRequestLine = requestLine }],
        });
        await db.SaveChangesAsync();

        var impact = await DeletionImpactPlanner.ForOperationalProjectAsync(db, project.Id, CancellationToken.None);

        Assert.Contains(impact!.Items, item => item.Key == "operations.procurementPostedReceipts" &&
            item.Action == DeletionImpactActions.Block && item.Count == 1);
        Assert.False(impact.CanDelete);
    }

    [Theory]
    [InlineData("The DELETE statement conflicted with the REFERENCE constraint \"FK_x\". The conflict occurred in database \"NihomeDB\", table \"dbo.design_reviews\", column 'Id'.", "design_reviews")]
    [InlineData("no table here", null)]
    public void ReferencingTable_ReadsTheTableOfTheForeignKeyError(string message, string? expected) =>
        Assert.Equal(expected, HardDeleteOperationService.ReferencingTable(message));

    // Records the delete used to miss failed at the database (QS batches, RFIs, QA/QC dossiers) or blocked (requests, ratings, change orders).
    [Fact]
    public async Task DeleteOperationalProjectAsync_DeletesSiteAndProcurementRecordsInAnyStatus()
    {
        var (project, _) = await SeedProjectWithDossierAsync();
        db.MaterialRequests.Add(new MaterialRequest { OperationalProjectId = project.Id, Code = "MR-1", Status = MaterialRequestStatus.Approved });
        var first = new VendorRating { OperationalProjectId = project.Id, Status = VendorRatingStatus.Approved };
        db.VendorRatings.Add(first);
        await db.SaveChangesAsync();
        db.VendorRatings.Add(new VendorRating { OperationalProjectId = project.Id, Status = VendorRatingStatus.Approved, SupersedesVendorRatingId = first.Id });
        db.Rfis.Add(new Rfi { OperationalProjectId = project.Id, Subject = "Cao độ sàn", Entries = [new RfiEntry()] });
        db.QaQcDossiers.Add(new QaQcDossier { OperationalProjectId = project.Id, Code = "QC-1" });
        db.ConstructionQsBatches.Add(new ConstructionQsBatch { OperationalProjectId = project.Id, Code = "QS-1", ContractId = 1 });
        db.VariationOrders.Add(new VariationOrder { OperationalProjectId = project.Id, Title = "VO-1", Lines = [new VariationOrderLine()] });
        await db.SaveChangesAsync();

        var impact = await DeletionImpactPlanner.ForOperationalProjectAsync(db, project.Id, CancellationToken.None);
        Assert.True(impact!.CanDelete);
        foreach (var key in new[] { "operations.rfis", "operations.qaQcDossiers", "operations.qsBatches", "operations.variationOrders", "operations.procurementCommittedRequests" })
            Assert.Contains(impact.Items, item => item.Key == key && item.Action == DeletionImpactActions.Delete);

        await AggregateDeletionService.DeleteOperationalProjectAsync(
            db, await db.OperationalProjects.SingleAsync(item => item.Id == project.Id), projectDocuments.Object, null, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.False(await db.MaterialRequests.AnyAsync());
        Assert.False(await db.VendorRatings.AnyAsync());
        Assert.False(await db.Rfis.AnyAsync());
        Assert.False(await db.QaQcDossiers.AnyAsync());
        Assert.False(await db.ConstructionQsBatches.AnyAsync());
        Assert.False(await db.VariationOrders.AnyAsync());
    }

    [Fact]
    public async Task DeleteOperationalProjectAsync_DeletesComplaintsSubmittalsAndSamples()
    {
        var (project, _) = await SeedProjectWithDossierAsync();
        db.ProjectComplaints.Add(new ProjectComplaint
        {
            OperationalProjectId = project.Id,
            Number = 1,
            Content = "Khách báo thấm tường tầng 2 sau mưa.",
            ReceivedOn = new DateOnly(2027, 3, 1),
            CreatedByUserId = 1,
            Files = [new ProjectComplaintFile { Path = "/files/business-documents/complaints/a.pdf", OriginalFileName = "a.pdf" }],
        });
        db.SiteSubmittals.Add(new SiteSubmittal
        {
            OperationalProjectId = project.Id,
            WorkItem = "Shop drawing mai",
            Submissions = [new SiteSubmittalSubmission { FilePath = "/files/business-documents/site-submittals/s.pdf" }],
        });
        var boq = new ProjectBoqRevision
        {
            OperationalProjectId = project.Id,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
        };
        var line = new ProjectBoqLine { ProjectBoqRevision = boq, ItemCode = "CT-02", Description = "Thep", Unit = "kg" };
        db.MaterialSamples.Add(new MaterialSample
        {
            OperationalProjectId = project.Id,
            Number = 1,
            Lines = [new MaterialSampleLine
            {
                LineNumber = 1,
                Name = "Thep D16",
                BoqLines = [new MaterialSampleBoqLine { ProjectBoqLine = line }],
            }],
            Rounds = [new MaterialSampleRound
            {
                Round = 1,
                Lines = [new MaterialSampleRoundLine { LineNumber = 1, Name = "Thep D16" }],
                ConfirmationFilePath = "/files/business-documents/material-samples/c.pdf",
                Files = [new MaterialSampleFile { FilePath = "/files/business-documents/material-samples/evidence.pdf" }],
            }],
        });
        await db.SaveChangesAsync();

        db.ChangeTracker.Clear();
        var impact = await DeletionImpactPlanner.ForOperationalProjectAsync(db, project.Id, CancellationToken.None);

        Assert.True(impact!.CanDelete);
        foreach (var key in new[] { "operations.projectComplaints", "operations.siteSubmittals", "operations.materialSamples" })
            Assert.Contains(impact.Items, item => item.Key == key && item.Action == DeletionImpactActions.Delete && item.Count == 1);

        await AggregateDeletionService.DeleteOperationalProjectAsync(
            db, await db.OperationalProjects.SingleAsync(item => item.Id == project.Id), projectDocuments.Object, null,
            CancellationToken.None, stageExternalDeletes: false);
        await db.SaveChangesAsync();

        Assert.False(await db.ProjectComplaints.AnyAsync());
        Assert.False(await db.SiteSubmittals.AnyAsync());
        Assert.False(await db.MaterialSamples.AnyAsync());
        Assert.False(await db.MaterialSampleLines.AnyAsync());
        Assert.False(await db.MaterialSampleBoqLines.AnyAsync());
        Assert.False(await db.ProjectBoqLines.AnyAsync());
        Assert.False(await db.MaterialSampleRounds.AnyAsync());
        Assert.False(await db.MaterialSampleRoundLines.AnyAsync());
        Assert.False(await db.MaterialSampleFiles.AnyAsync());
    }

    [Fact]
    public async Task OperationalProjectDeletionImpact_BlocksWhenAQuotationUsesAWorkPackageInputPrice()
    {
        var (project, _) = await SeedProjectWithDossierAsync();
        var package = new DepartmentWorkPackage
        {
            Code = "WP-LT-01",
            Name = "Giá đầu vào thép",
            OperationalProjectId = project.Id,
        };
        var offer = new ProcurementInputPriceOffer { WorkPackage = package, VendorId = 1, SupplierReference = "BG-01" };
        db.ProcurementInputPriceOffers.Add(offer);
        await db.SaveChangesAsync();
        db.Quotes.Add(new Quote { Code = "QT-LT-01", InputPriceOfferId = offer.Id });
        await db.SaveChangesAsync();

        var impact = await DeletionImpactPlanner.ForOperationalProjectAsync(db, project.Id, CancellationToken.None);

        Assert.Contains(impact!.Items, item => item.Key == "workPackages.quoteOffers"
            && item.Action == DeletionImpactActions.Block && item.Count == 1);
        Assert.False(impact.CanDelete);
    }

    [Fact]
    public async Task DeleteOperationalProjectAsync_RemovesDependenciesBetweenItsWorkTasks()
    {
        var (project, _) = await SeedProjectWithDossierAsync();
        var package = new DepartmentWorkPackage
        {
            Code = "WP-LT-02",
            Name = "Kế hoạch thiết kế",
            OperationalProjectId = project.Id,
        };
        var first = new DepartmentWorkTask { WorkPackage = package, Title = "Dựng phương án" };
        var second = new DepartmentWorkTask { WorkPackage = package, Title = "Triển khai bản vẽ" };
        db.DepartmentWorkTasks.AddRange(first, second);
        await db.SaveChangesAsync();
        db.DepartmentWorkTaskDependencies.Add(
            new DepartmentWorkTaskDependency { WorkTaskId = second.Id, PredecessorTaskId = first.Id });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await AggregateDeletionService.DeleteOperationalProjectAsync(
            db, await db.OperationalProjects.SingleAsync(item => item.Id == project.Id),
            projectDocuments.Object, null, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.False(await db.DepartmentWorkTaskDependencies.AnyAsync());
    }

    [Fact]
    public async Task DeleteOperationalProjectAsync_RemovesItsScheduleExtensionRequests()
    {
        var (project, dossier) = await SeedProjectWithDossierAsync();
        var (taskId, _) = await SeedConstructionWorkAsync(project.Id, dossier.Id);
        db.ScheduleExtensionRequests.Add(new ScheduleExtensionRequest
        {
            OperationalProjectId = project.Id,
            Number = 1,
            ConstructionTaskId = taskId,
            ExtraDays = 7,
            Explanation = "Mưa lớn liên tục nên không đổ được bê tông.",
            RequestedByUserId = 1,
        });
        await db.SaveChangesAsync();

        await AggregateDeletionService.DeleteOperationalProjectAsync(
            db, project, projectDocuments.Object, null, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.False(await db.ScheduleExtensionRequests.AnyAsync());
    }

    private async Task<(OperationalProject Project, DesignProject Dossier)> SeedProjectWithDossierAsync()
    {
        var project = new OperationalProject { Code = "OP-Q16", Name = "Nhà xưởng Q-16", CustomerId = 1 };
        var dossier = new DesignProject { ProjectCode = "DP-Q16", Name = "Hồ sơ kết cấu", CustomerId = 1, OperationalProject = project };
        db.DesignProjects.Add(dossier);
        await db.SaveChangesAsync();
        return (project, dossier);
    }

    private async Task<(IfcRelease Release, QaQcDossier Dossier)> SeedQaQcDossierOfIfcReleaseAsync(int projectId, int dossierId)
    {
        var release = new IfcRelease { DesignProjectId = dossierId, ReleaseNumber = "IFC-QA", Title = "Đợt IFC có hồ sơ QA/QC" };
        var template = new QaQcTemplate { Code = "QA-T", Name = "Mẫu QA/QC", NameVi = "Mẫu QA/QC", NameZh = "Mẫu QA/QC", NameJa = "Mẫu QA/QC" };
        db.AddRange(release, template);
        await db.SaveChangesAsync();
        var qaQcDossier = new QaQcDossier
        {
            OperationalProjectId = projectId,
            Code = "QAQC-001",
            QaQcTemplateId = template.Id,
            IfcReleaseId = release.Id,
            WbsCode = "1.1",
            Title = "Nghiệm thu cốt thép",
        };
        db.QaQcDossiers.Add(qaQcDossier);
        await db.SaveChangesAsync();
        return (release, qaQcDossier);
    }

    private async Task<(int First, int Second)> SeedConstructionWorkAsync(int projectId, int dossierId)
    {
        var first = new ConstructionTask
        {
            OperationalProjectId = projectId,
            DesignProjectId = dossierId,
            TaskCode = "T-001",
            Name = "Đào móng",
            PlannedStart = new DateOnly(2026, 12, 1),
            PlannedEnd = new DateOnly(2026, 12, 3),
        };
        var second = new ConstructionTask
        {
            OperationalProjectId = projectId,
            DesignProjectId = dossierId,
            TaskCode = "T-002",
            Name = "Đổ bê tông móng",
            PlannedStart = new DateOnly(2026, 12, 4),
            PlannedEnd = new DateOnly(2026, 12, 6),
        };
        db.ConstructionTasks.AddRange(first, second);
        db.SiteDiaries.Add(new SiteDiary
        {
            OperationalProjectId = projectId,
            DesignProjectId = dossierId,
            DiaryDate = new DateOnly(2026, 12, 1),
            WeatherCode = "sunny",
            WorkPerformed = "Đào móng trục A",
        });
        db.PunchItems.Add(new PunchItem { OperationalProjectId = projectId, DesignProjectId = dossierId, PunchCode = "P-001", Title = "Thiếu lan can tạm" });
        // Q-16 step 3: acceptance, as-built and handover follow the same rule.
        db.AcceptanceRecords.Add(new AcceptanceRecord { OperationalProjectId = projectId, DesignProjectId = dossierId, AcceptanceCode = "A-001", Title = "Nghiệm thu móng", AcceptanceDate = new DateOnly(2026, 12, 3) });
        db.AsBuiltDocuments.Add(new AsBuiltDocument { OperationalProjectId = projectId, DesignProjectId = dossierId, DocumentCode = "AB-001", Title = "Hoàn công móng", CategoryId = 1 });
        db.HandoverRecords.Add(new HandoverRecord { OperationalProjectId = projectId, DesignProjectId = dossierId, HandoverCode = "HO-001", Title = "Bàn giao nhà xưởng", PlannedHandoverDate = new DateOnly(2026, 12, 20), ResponsibleUserId = 1, CreatedByUserId = 1 });
        await db.SaveChangesAsync();
        db.ConstructionTaskDependencies.Add(new ConstructionTaskDependency { TaskId = second.Id, PredecessorTaskId = first.Id });
        await db.SaveChangesAsync();
        return (first.Id, second.Id);
    }
}
