using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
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
            OperationalProjectId = project.Id, SubmittedByUserId = 1, ApproverUserId = 2,
        });
        db.ConstructionResourceRequests.Add(new ConstructionResourceRequest
        {
            OperationalProjectId = project.Id, Code = "RR-1", Unit = "m3", Reason = "Đổ bê tông",
            CreatedByUserId = 1, LastEditedByUserId = 1,
        });
        var machine = new Equipment { Code = "TB-01", Name = "Máy phát", CurrentProjectId = project.Id, HolderUserId = 1 };
        db.Equipment.Add(machine);
        await db.SaveChangesAsync();
        db.EquipmentTransfers.Add(new EquipmentTransfer
        {
            EquipmentId = machine.Id, ToProjectId = project.Id, CreatedByUserId = 1, ConfirmerUserId = 2,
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
        Assert.Null((await db.EquipmentTransfers.SingleAsync()).ToProjectId);
    }

    [Fact]
    public async Task OperationalProjectDeletionImpact_BlocksOnItsComplaintTickets()
    {
        var (project, _) = await SeedProjectWithDossierAsync();
        db.ProjectComplaints.Add(new ProjectComplaint
        {
            OperationalProjectId = project.Id,
            Number = 1,
            Content = "Khách báo thấm tường tầng 2 sau mưa.",
            ReceivedOn = new DateOnly(2027, 3, 1),
            CreatedByUserId = 1,
        });
        await db.SaveChangesAsync();

        var impact = await DeletionImpactPlanner.ForOperationalProjectAsync(db, project.Id, CancellationToken.None);

        Assert.Contains(impact!.Items, item => item.Key == "operations.projectComplaints"
            && item.Action == DeletionImpactActions.Block && item.Count == 1);
        Assert.False(impact.CanDelete);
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
