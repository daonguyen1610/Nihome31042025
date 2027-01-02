using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services;

internal static class AggregateDeletionService
{
    public static async Task<IReadOnlyList<int>> DeleteOpportunitiesAsync(
        AppDbContext db,
        IReadOnlyCollection<int> opportunityIds,
        IProjectDocumentStagingService projectDocuments,
        int? userId,
        CancellationToken ct)
    {
        if (opportunityIds.Count == 0) return Array.Empty<int>();

        var opportunities = await db.Opportunities
            .Where(opportunity => opportunityIds.Contains(opportunity.Id))
            .ToListAsync(ct);
        if (opportunities.Count == 0) return Array.Empty<int>();

        var foundIds = opportunities.Select(opportunity => opportunity.Id).ToList();
        var quoteIds = await db.Quotes
            .Where(quote => quote.OpportunityId.HasValue && foundIds.Contains(quote.OpportunityId.Value))
            .Select(quote => quote.Id)
            .ToListAsync(ct);
        var quotes = await db.Quotes
            .Where(quote => quoteIds.Contains(quote.Id))
            .ToListAsync(ct);
        await StageQuoteDocumentDeletesAsync(db, quotes, projectDocuments, userId, ct);
        var contracts = await db.Contracts
            .Where(contract => contract.OpportunityId.HasValue
                && foundIds.Contains(contract.OpportunityId.Value))
            .ToListAsync(ct);
        var surveys = await db.Surveys
            .Where(survey => survey.LinkedOpportunityId.HasValue
                && foundIds.Contains(survey.LinkedOpportunityId.Value))
            .ToListAsync(ct);
        var convertedLeads = await db.Leads
            .Where(lead => lead.ConvertedOpportunityId.HasValue
                && foundIds.Contains(lead.ConvertedOpportunityId.Value))
            .ToListAsync(ct);
        var winningTenders = await db.Tenders
            .Where(tender => tender.WonOpportunityId.HasValue
                && foundIds.Contains(tender.WonOpportunityId.Value))
            .ToListAsync(ct);

        foreach (var contract in contracts) contract.OpportunityId = null;
        foreach (var survey in surveys) survey.LinkedOpportunityId = null;
        foreach (var lead in convertedLeads) lead.ConvertedOpportunityId = null;
        foreach (var tender in winningTenders) tender.WonOpportunityId = null;

        db.Quotes.RemoveRange(quotes);
        db.Opportunities.RemoveRange(opportunities);
        await RemoveTranslationsAsync(db, EntityTypes.Quote, quoteIds, ct);
        await RemoveTranslationsAsync(db, EntityTypes.Opportunity, foundIds, ct);
        return quoteIds;
    }

    public static async Task DeleteDesignProjectsAsync(
        AppDbContext db,
        IReadOnlyCollection<int> designProjectIds,
        IProjectDocumentStagingService projectDocuments,
        int? userId,
        CancellationToken ct,
        bool stageExternalDeletes = true)
    {
        if (designProjectIds.Count == 0) return;

        var projects = await db.DesignProjects
            .Where(project => designProjectIds.Contains(project.Id))
            .ToListAsync(ct);
        if (projects.Count == 0) return;
        await AddSeedDeletionTombstonesAsync(
            db,
            EntityTypes.DesignProject,
            projects.Where(project => project.ProjectCode.StartsWith("DP-SAMPLE-", StringComparison.Ordinal))
                .Select(project => project.ProjectCode),
            userId,
            ct);

        var foundIds = projects.Select(project => project.Id).ToList();
        if (stageExternalDeletes)
            await StageDesignDocumentDeletesAsync(db, projects, projectDocuments, userId, ct);
        var conceptIds = await db.ConceptOptions
            .Where(option => foundIds.Contains(option.DesignProjectId))
            .Select(option => option.Id)
            .ToListAsync(ct);
        var linkedPermits = await db.PermitChecklistItems
            .Where(permit => permit.DesignProjectId.HasValue && foundIds.Contains(permit.DesignProjectId.Value))
            .ToListAsync(ct);
        var basicDesignDocIds = await db.BasicDesignDocs
            .Where(document => foundIds.Contains(document.DesignProjectId))
            .Select(document => document.Id)
            .ToListAsync(ct);
        var shopDrawingIds = await db.ShopDrawings
            .Where(drawing => foundIds.Contains(drawing.DesignProjectId))
            .Select(drawing => drawing.Id)
            .ToListAsync(ct);
        var ifcReleaseIds = await db.IfcReleases
            .Where(release => foundIds.Contains(release.DesignProjectId))
            .Select(release => release.Id)
            .ToListAsync(ct);
        // Q-16: construction tasks, site diaries, punch items, acceptance, as-built and handover records belong to
        // the Project. Deleting their source dossier only clears the link; their files, history and translations stay.
        foreach (var task in await db.ConstructionTasks
            .Where(task => task.DesignProjectId.HasValue && foundIds.Contains(task.DesignProjectId.Value)).ToListAsync(ct))
            task.DesignProjectId = null;
        foreach (var diary in await db.SiteDiaries
            .Where(diary => diary.DesignProjectId.HasValue && foundIds.Contains(diary.DesignProjectId.Value)).ToListAsync(ct))
            diary.DesignProjectId = null;
        foreach (var item in await db.PunchItems
            .Where(item => item.DesignProjectId.HasValue && foundIds.Contains(item.DesignProjectId.Value)).ToListAsync(ct))
            item.DesignProjectId = null;
        foreach (var record in await db.AcceptanceRecords
            .Where(record => record.DesignProjectId.HasValue && foundIds.Contains(record.DesignProjectId.Value)).ToListAsync(ct))
            record.DesignProjectId = null;
        foreach (var document in await db.AsBuiltDocuments
            .Where(document => document.DesignProjectId.HasValue && foundIds.Contains(document.DesignProjectId.Value)).ToListAsync(ct))
            document.DesignProjectId = null;
        foreach (var record in await db.HandoverRecords
            .Where(record => record.DesignProjectId.HasValue && foundIds.Contains(record.DesignProjectId.Value)).ToListAsync(ct))
            record.DesignProjectId = null;
        // QA/QC dossiers belong to the operational project; only their link to this dossier's IFC release goes.
        foreach (var dossier in await db.QaQcDossiers
            .Where(dossier => dossier.IfcReleaseId.HasValue && ifcReleaseIds.Contains(dossier.IfcReleaseId.Value)).ToListAsync(ct))
            dossier.IfcReleaseId = null;
        var reviewIds = await db.DesignReviews
            .Where(review => foundIds.Contains(review.DesignProjectId))
            .Select(review => review.Id)
            .ToListAsync(ct);
        var scheduleTaskIds = await db.DesignScheduleTasks
            .Where(task => foundIds.Contains(task.DesignProjectId))
            .Select(task => task.Id)
            .ToListAsync(ct);
        var scheduleTasks = await db.DesignScheduleTasks
            .Where(task => foundIds.Contains(task.DesignProjectId))
            .ToListAsync(ct);
        var schedulePhases = await db.DesignSchedulePhases
            .Where(phase => foundIds.Contains(phase.DesignProjectId))
            .ToListAsync(ct);
        var scheduleHistory = await db.DesignScheduleHistory
            .Where(history => foundIds.Contains(history.DesignProjectId))
            .ToListAsync(ct);

        var revisions = await db.DrawingRevisions
            .Where(revision =>
                (revision.TargetType == DrawingRevisionTargetType.BasicDesignDoc
                    && basicDesignDocIds.Contains(revision.TargetId))
                || (revision.TargetType == DrawingRevisionTargetType.ShopDrawing
                    && shopDrawingIds.Contains(revision.TargetId)))
            .ToListAsync(ct);
        var releaseItems = await db.IfcReleaseItems
            .Where(item => ifcReleaseIds.Contains(item.IfcReleaseId))
            .ToListAsync(ct);
        var releaseRecipients = await db.IfcReleaseRecipients
            .Where(item => ifcReleaseIds.Contains(item.IfcReleaseId))
            .ToListAsync(ct);
        var releaseDecisions = await db.IfcReleaseDecisions
            .Where(item => ifcReleaseIds.Contains(item.IfcReleaseId))
            .ToListAsync(ct);
        // A task keeps its drawings from other dossiers; links to this dossier's IFC items go with them.
        var taskDrawings = await db.ConstructionTaskDrawings
            .Where(item => ifcReleaseIds.Contains(item.IfcReleaseItem.IfcReleaseId)).ToListAsync(ct);
        db.ConstructionTaskDrawings.RemoveRange(taskDrawings);
        db.PunchPins.RemoveRange(await db.PunchPins
            .Where(item => ifcReleaseIds.Contains(item.IfcReleaseItem.IfcReleaseId)).ToListAsync(ct));
        var scheduleTaskDependencies = await db.DesignScheduleTaskDependencies
            .Where(dependency => scheduleTaskIds.Contains(dependency.TaskId)
                || scheduleTaskIds.Contains(dependency.PredecessorTaskId))
            .ToListAsync(ct);
        var revisionIds = revisions.Select(revision => revision.Id).ToList();

        db.DrawingRevisions.RemoveRange(revisions);
        db.IfcReleaseItems.RemoveRange(releaseItems);
        // The cascade would take the releases too, but EF must see them to delete pins and items before the dossier.
        db.IfcReleases.RemoveRange(await db.IfcReleases.Where(release => ifcReleaseIds.Contains(release.Id)).ToListAsync(ct));
        db.IfcReleaseRecipients.RemoveRange(releaseRecipients);
        await IfcReleaseService.RemoveDecisionsAsync(db, releaseDecisions, ct);
        db.DesignScheduleTaskDependencies.RemoveRange(scheduleTaskDependencies);
        db.DesignScheduleHistory.RemoveRange(scheduleHistory);
        db.DesignScheduleTasks.RemoveRange(scheduleTasks);
        db.DesignSchedulePhases.RemoveRange(schedulePhases);
        var flowMembers = await db.OperationalProjectMembers.Include(member => member.Roles)
            .Where(member => member.DesignProjectId.HasValue && foundIds.Contains(member.DesignProjectId.Value))
            .ToListAsync(ct);
        var flowMemberIds = flowMembers.Select(member => member.Id).ToList();
        db.OperationalProjectAssignmentAttachments.RemoveRange(await db.OperationalProjectAssignmentAttachments
            .Where(item => flowMemberIds.Contains(item.Assignment.AssigneeMemberId)).ToListAsync(ct));
        db.OperationalProjectAssignments.RemoveRange(await db.OperationalProjectAssignments
            .Where(assignment => flowMemberIds.Contains(assignment.AssigneeMemberId)).ToListAsync(ct));
        foreach (var member in flowMembers) member.ReportsToMemberId = null;
        db.OperationalProjectMemberRoles.RemoveRange(flowMembers.SelectMany(member => member.Roles));
        db.OperationalProjectMembers.RemoveRange(flowMembers);
        foreach (var permit in linkedPermits)
            permit.DesignProjectId = null;
        db.DesignProjects.RemoveRange(projects);

        await RemoveTranslationsAsync(db, EntityTypes.ConceptOption, conceptIds, ct);
        await RemoveTranslationsAsync(db, EntityTypes.BasicDesignDoc, basicDesignDocIds, ct);
        await RemoveTranslationsAsync(db, EntityTypes.ShopDrawing, shopDrawingIds, ct);
        await RemoveTranslationsAsync(db, EntityTypes.DrawingRevision, revisionIds, ct);
        await RemoveTranslationsAsync(db, EntityTypes.IfcRelease, ifcReleaseIds, ct);
        await RemoveTranslationsAsync(db, EntityTypes.DesignProject, foundIds, ct);
        // Queued approval emails point at their record by type and id, without a foreign key: they go with it.
        await RemoveApprovalEmailsAsync(db, DesignTaskEmails.RefType, scheduleTaskIds, ct);
        await RemoveApprovalEmailsAsync(db, IfcReleaseEmails.RefType, ifcReleaseIds, ct);
        await RemoveApprovalEmailsAsync(db, DesignReviewEmails.RefType, reviewIds, ct);
    }

    public static async Task DeleteOperationalProjectAsync(
        AppDbContext db,
        OperationalProject project,
        IProjectDocumentStagingService projectDocuments,
        int? userId,
        CancellationToken ct,
        bool stageExternalDeletes = true)
    {
        var projectId = project.Id;
        if (project.Code.StartsWith("PJ-SAMPLE-", StringComparison.Ordinal))
        {
            await AddSeedDeletionTombstonesAsync(
                db, EntityTypes.OperationalProject, [project.Code], userId, ct);
        }
        // The Project and its BOQ revisions point at each other, so the pointer is cleared in its own save first.
        if (project.FinalProjectBoqRevisionId is not null)
        {
            project.FinalProjectBoqRevisionId = null;
            await db.SaveChangesAsync(ct);
        }
        var designProjectIds = await db.DesignProjects
            .Where(item => item.OperationalProjectId == projectId)
            .Select(item => item.Id)
            .ToListAsync(ct);
        await DeleteDesignProjectsAsync(
            db, designProjectIds, projectDocuments, userId, ct, stageExternalDeletes);
        await DeleteConstructionWorkAsync(db, projectId, projectDocuments, userId, ct, stageExternalDeletes);

        var opportunities = await db.Opportunities
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        var quotes = await db.Quotes
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        var contracts = await db.Contracts
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        foreach (var item in opportunities) item.OperationalProjectId = null;
        foreach (var item in quotes) item.OperationalProjectId = null;
        foreach (var item in contracts) item.OperationalProjectId = null;

        var surveys = await db.Surveys
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        var surveyIds = surveys.Select(item => item.Id).ToList();
        var surveyChecklistResults = await db.SurveyChecklistResults
            .Where(item => surveyIds.Contains(item.SurveyId))
            .ToListAsync(ct);
        var surveySiteConditions = await db.SurveySiteConditions
            .Where(item => surveyIds.Contains(item.SurveyId))
            .ToListAsync(ct);
        db.SurveyChecklistResults.RemoveRange(surveyChecklistResults);
        db.SurveySiteConditions.RemoveRange(surveySiteConditions);
        // The completion audit names the project only, so each purged survey gets its own row (010 FR-027).
        foreach (var survey in surveys)
            AddAudit(db, userId, "survey.delete", EntityTypes.Survey, survey.Id,
                $"Survey {survey.Code} was purged with project {project.Code}.", new { projectId, projectCode = project.Code },
                SensitiveDataMasker.Serialize(RecordArchiving.Snapshot(survey, survey.ArchiveStatus, userId ?? 0)));
        db.Surveys.RemoveRange(surveys);

        var assignments = await db.OperationalProjectAssignments
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        db.OperationalProjectAssignmentAttachments.RemoveRange(await db.OperationalProjectAssignmentAttachments
            .Where(item => item.Assignment.OperationalProjectId == projectId).ToListAsync(ct));
        db.OperationalProjectAssignments.RemoveRange(assignments);

        var members = await db.OperationalProjectMembers
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        var memberIds = members.Select(item => item.Id).ToList();
        var memberRoles = await db.OperationalProjectMemberRoles
            .Where(item => memberIds.Contains(item.MemberId))
            .ToListAsync(ct);
        db.OperationalProjectMemberRoles.RemoveRange(memberRoles);
        foreach (var member in members) member.ReportsToMemberId = null;
        db.OperationalProjectMembers.RemoveRange(members);

        var teamHistory = await db.OperationalProjectTeamHistory
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        db.OperationalProjectTeamHistory.RemoveRange(teamHistory);

        var workPackages = await db.DepartmentWorkPackages
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        // The predecessor key does not cascade, so the links go before the tasks.
        db.DepartmentWorkTaskDependencies.RemoveRange(await db.DepartmentWorkTaskDependencies
            .Where(item => item.WorkTask.WorkPackage.OperationalProjectId == projectId ||
                item.PredecessorTask.WorkPackage.OperationalProjectId == projectId)
            .ToListAsync(ct));
        db.DepartmentWorkTasks.RemoveRange(await db.DepartmentWorkTasks
            .Where(item => item.WorkPackage.OperationalProjectId == projectId).ToListAsync(ct));
        db.DesignScheduleTasks.RemoveRange(await db.DesignScheduleTasks
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct));
        db.ApprovalEmails.RemoveRange(await DeletionImpactPlanner.ScheduleApprovalEmails(db, projectId).ToListAsync(ct));
        db.RollingPlans.RemoveRange(await db.RollingPlans.Include(x => x.Lines).Where(x => x.OperationalProjectId == projectId).ToListAsync(ct));
        db.CmProgressSnapshots.RemoveRange(await db.CmProgressSnapshots.Where(x => x.OperationalProjectId == projectId).ToListAsync(ct));
        db.ProjectScheduleProgressSnapshots.RemoveRange(await db.ProjectScheduleProgressSnapshots.Where(x => x.OperationalProjectId == projectId).ToListAsync(ct));
        db.CmScheduleBaselines.RemoveRange(await db.CmScheduleBaselines.Where(x => x.OperationalProjectId == projectId).ToListAsync(ct));
        db.ConstructionPreparationChanges.RemoveRange(await db.ConstructionPreparationChanges
            .Where(x => x.OperationalProjectId == projectId).ToListAsync(ct));
        var preparations = await db.ConstructionPreparations
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        foreach (var preparation in preparations) preparation.SupersedesPreparationId = null;
        db.ConstructionPreparations.RemoveRange(preparations);
        var projectScheduleRevisions = await db.ProjectScheduleRevisions
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct);
        var projectScheduleNodes = await db.ProjectScheduleNodes
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct);
        db.ProjectScheduleOverruns.RemoveRange(await db.ProjectScheduleOverruns
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct));
        db.ProjectScheduleItems.RemoveRange(await db.ProjectScheduleItems
            .Where(item => item.Revision.OperationalProjectId == projectId).ToListAsync(ct));
        db.ProjectScheduleRevisions.RemoveRange(projectScheduleRevisions);
        db.ProjectScheduleNodes.RemoveRange(projectScheduleNodes);
        var legalPermitIds = await db.PermitChecklistItems
            .Where(item => item.OperationalProjectId == projectId)
            .Select(item => item.Id).ToListAsync(ct);
        db.ContractLegalActivations.RemoveRange(
            await db.ContractLegalActivations.Where(item => item.OperationalProjectId == projectId).ToListAsync(ct));
        db.PermitChecklistItems.RemoveRange(
            await db.PermitChecklistItems.Where(item => item.OperationalProjectId == projectId).ToListAsync(ct));
        db.DepartmentWorkPackages.RemoveRange(workPackages);

        var hseViolations = await db.HseViolations
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        db.HseViolationEvidences.RemoveRange(await db.HseViolationEvidences
            .Where(item => item.HseViolation.OperationalProjectId == projectId).ToListAsync(ct));
        db.HseViolations.RemoveRange(hseViolations);

        db.ProjectClosureGates.RemoveRange(
            await db.ProjectClosureGates.Where(item => item.OperationalProjectId == projectId).ToListAsync(ct));
        var resources = await db.ConstructionResourceRequests.Include(item => item.Lines)
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct);
        db.ConstructionResourceRequestLines.RemoveRange(resources.SelectMany(item => item.Lines));
        db.ConstructionResourceRequests.RemoveRange(resources);
        await ReturnEquipmentAsync(db, project, userId, ct);

        var materialAlerts = await db.MaterialAlerts
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        var materialAlertIds = materialAlerts.Select(item => item.Id).ToList();
        var materialAlertEvents = await db.MaterialAlertEvents
            .Where(item => materialAlertIds.Contains(item.MaterialAlertId))
            .ToListAsync(ct);
        db.MaterialAlertEvents.RemoveRange(materialAlertEvents);
        db.MaterialAlerts.RemoveRange(materialAlerts);
        var draftReceipts = await db.WarehouseReceipts
            .Where(item => item.OperationalProjectId == projectId && item.Status == WarehouseLedgerStatus.Draft)
            .ToListAsync(ct);
        db.WarehouseReceipts.RemoveRange(draftReceipts);
        var draftIssues = await db.WarehouseIssues
            .Where(item => item.OperationalProjectId == projectId && item.Status == WarehouseLedgerStatus.Draft)
            .ToListAsync(ct);
        db.WarehouseIssues.RemoveRange(draftIssues);
        await DeleteMaterialRequestsAsync(db, projectId, ct);
        await DeleteVendorRatingsAsync(db, projectId, ct);
        await DeleteSiteRecordsAsync(db, project, userId, ct);
        var removableCorrections = await db.AccountingCorrections
            .Where(item => item.OperationalProjectId == projectId &&
                (item.Status == AccountingCorrectionStatus.Draft || item.Status == AccountingCorrectionStatus.Submitted ||
                 item.Status == AccountingCorrectionStatus.Rejected))
            .ToListAsync(ct);
        db.AccountingCorrections.RemoveRange(removableCorrections);
        await DeleteRfqsAsync(db, projectId, ct);
        await DeleteFeedbackRecordsAsync(db, project, userId, ct);
        await DeleteBoqRevisionsAsync(db, project, userId, ct);
        db.ApprovalEmails.RemoveRange(await DeletionImpactPlanner.ProjectApprovalEmails(db, projectId).ToListAsync(ct));

        await DropDocumentReferencesAsync(db, projectId, ct);
        var deletedDocuments = await db.ProjectDocuments
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        foreach (var document in deletedDocuments) document.ConflictWithDocumentId = null;
        db.ProjectDocuments.RemoveRange(deletedDocuments);

        var driveFolderBindings = await db.ProjectDriveFolders
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        db.ProjectDriveFolders.RemoveRange(driveFolderBindings);

        await RemoveTranslationsAsync(db, EntityTypes.Survey, surveyIds, ct);
        await RemoveTranslationsAsync(db, EntityTypes.PermitChecklistItem, legalPermitIds, ct);
        await RemoveTranslationsAsync(db, EntityTypes.OperationalProject, new[] { projectId }, ct);
        db.OperationalProjects.Remove(project);
    }

    /// <summary>Rows that only exist to point at a Project document go before the document, since none of them cascade.</summary>
    private static async Task DropDocumentReferencesAsync(AppDbContext db, int projectId, CancellationToken ct)
    {
        db.ConceptArtifacts.RemoveRange(await db.ConceptArtifacts
            .Where(item => item.ProjectDocument.OperationalProjectId == projectId).ToListAsync(ct));
        db.DesignReviewDocuments.RemoveRange(await db.DesignReviewDocuments
            .Where(item => item.ProjectDocument.OperationalProjectId == projectId).ToListAsync(ct));
        foreach (var review in await db.DesignReviews
                     .Where(item => item.ClientAcceptanceDocument != null &&
                                    item.ClientAcceptanceDocument.OperationalProjectId == projectId)
                     .ToListAsync(ct))
            review.ClientAcceptanceDocumentId = null;
        foreach (var feedback in await db.ConceptFeedback
                     .Where(item => item.ProjectDocument != null && item.ProjectDocument.OperationalProjectId == projectId)
                     .ToListAsync(ct))
            feedback.ProjectDocumentId = null;
        foreach (var order in await db.VariationOrders
                     .Where(item => item.ClientConfirmationDocument != null &&
                                    item.ClientConfirmationDocument.OperationalProjectId == projectId)
                     .ToListAsync(ct))
            order.ClientConfirmationDocumentId = null;
    }

    /// <summary>
    /// Equipment belongs to the company, so it goes back to the warehouse. A move still waiting for the receiver is
    /// cancelled, since confirming it later would send the machine to a place that no longer exists. Every change is
    /// written to the audit log with the project code, because the machine card no longer shows the project.
    /// </summary>
    private static async Task ReturnEquipmentAsync(AppDbContext db, OperationalProject project, int? userId, CancellationToken ct)
    {
        var projectId = project.Id;
        foreach (var equipment in await db.Equipment.Where(item => item.CurrentProjectId == projectId).ToListAsync(ct))
        {
            equipment.CurrentProjectId = null;
            // The history card lists confirmed moves, so the return shows there too. The source project is
            // gone with this delete, so the note names it.
            var actor = userId ?? equipment.CreatedByUserId;
            db.EquipmentTransfers.Add(new EquipmentTransfer
            {
                Equipment = equipment,
                Status = EquipmentTransferStatus.Confirmed,
                Note = $"Trả về kho vì dự án {project.Code} bị xóa.",
                CreatedByUserId = actor,
                ConfirmerUserId = actor,
                ConfirmedAt = DateTime.UtcNow,
            });
            AddAudit(db, userId, "equipment.returned_to_warehouse", nameof(Equipment), equipment.Id,
                $"Equipment {equipment.Code} returned to the warehouse because project {project.Code} was deleted.",
                new { projectId, projectCode = project.Code });
        }
        foreach (var transfer in await db.EquipmentTransfers.Include(item => item.Equipment)
                     .Where(item => item.FromProjectId == projectId || item.ToProjectId == projectId).ToListAsync(ct))
        {
            if (transfer.Status == EquipmentTransferStatus.Pending)
            {
                transfer.Status = EquipmentTransferStatus.Cancelled;
                transfer.CancelledAt = DateTime.UtcNow;
                EquipmentRules.AddNotice(db, transfer.ConfirmerUserId, "equipment.notice.transferCancelled",
                    transfer.Equipment, nameof(EquipmentTransfer), transfer.Id);
            }
            AddAudit(db, userId, "equipment_transfer.project_unlinked", nameof(EquipmentTransfer), transfer.Id,
                $"Move of {transfer.Equipment.Code} lost its project link because project {project.Code} was deleted.",
                new { projectId, projectCode = project.Code, transfer.FromProjectId, transfer.ToProjectId, status = transfer.Status.ToString() });
            if (transfer.FromProjectId == projectId) transfer.FromProjectId = null;
            if (transfer.ToProjectId == projectId) transfer.ToProjectId = null;
        }
    }

    /// <summary>One audit row for a link or record the delete changes without deleting its owner; saved with the delete.</summary>
    private static void AddAudit(AppDbContext db, int? userId, string action, string resourceType, int resourceId,
        string message, object metadata, string? oldValueJson = null) =>
        db.AuditLogs.Add(new AuditLog
        {
            AuditId = Guid.NewGuid().ToString("N"),
            CreatedAt = DateTime.UtcNow,
            ActorUserId = userId,
            ActorType = userId.HasValue ? "user" : "service",
            Action = action,
            ResourceType = resourceType,
            ResourceId = resourceId.ToString(),
            Message = message,
            Channel = "job",
            Status = "success",
            MetadataJson = System.Text.Json.JsonSerializer.Serialize(metadata),
            OldValueJson = oldValueJson,
        });

    /// <summary>
    /// Customer complaints, site submittals and material samples of a deleted Project. Their files on disk are
    /// removed by the durable file plan; here only the rows go. A task opened from a complaint outside the Project
    /// only loses that link, and a sample's BOQ lines go before the BOQ lines they point at.
    /// </summary>
    private static async Task DeleteFeedbackRecordsAsync(
        AppDbContext db, OperationalProject project, int? userId, CancellationToken ct)
    {
        var projectId = project.Id;
        var complaints = await db.ProjectComplaints.Include(item => item.Files).Include(item => item.Events)
            .Include(item => item.Improvement)
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct);
        var complaintIds = complaints.Select(item => item.Id).ToList();
        foreach (var task in await db.DepartmentWorkTasks
                     .Where(item => item.SourceComplaintId.HasValue && complaintIds.Contains(item.SourceComplaintId.Value) &&
                                    item.WorkPackage.OperationalProjectId != projectId).ToListAsync(ct))
        {
            AddAudit(db, userId, "task.complaint_unlinked", nameof(DepartmentWorkTask), task.Id,
                $"Task lost its source complaint because project {project.Code} was deleted.",
                new { projectId, projectCode = project.Code, complaintId = task.SourceComplaintId });
            task.SourceComplaintId = null;
        }
        db.ProjectComplaints.RemoveRange(complaints);
        // Their tasks belong to this Project's work packages, which are removed in the same save.
        db.ProjectMeetingMinutes.RemoveRange(await db.ProjectMeetingMinutes
            .Include(item => item.Conclusions).Include(item => item.History)
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct));
        db.ProjectWeeklySummarySends.RemoveRange(await db.ProjectWeeklySummarySends
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct));

        db.SiteSubmittals.RemoveRange(await db.SiteSubmittals
            .Include(item => item.Submissions).ThenInclude(item => item.Recipients)
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct));
        db.MaterialSamples.RemoveRange(await db.MaterialSamples
            .Include(item => item.Lines).ThenInclude(item => item.BoqLines)
            .Include(item => item.Rounds).ThenInclude(item => item.Lines)
            .Include(item => item.Rounds).ThenInclude(item => item.Files)
            .Where(item => item.OperationalProjectId == projectId).AsSplitQuery().ToListAsync(ct));
    }

    /// <summary>Material requests of a deleted Project in any status; the receipts that drew on them are drafts, since posted ones block.</summary>
    private static async Task DeleteMaterialRequestsAsync(AppDbContext db, int projectId, CancellationToken ct)
    {
        var requests = await db.MaterialRequests
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct);
        var lines = await db.MaterialRequestLines
            .Where(item => item.MaterialRequest.OperationalProjectId == projectId).ToListAsync(ct);
        db.WarehouseReceiptLines.RemoveRange(await db.WarehouseReceiptLines
            .Where(item => item.MaterialRequestLine.MaterialRequest.OperationalProjectId == projectId).ToListAsync(ct));
        db.MaterialRequestLines.RemoveRange(lines);
        db.MaterialRequests.RemoveRange(requests);
    }

    /// <summary>Vendor ratings of a deleted Project in any status; a later rating that supersedes one is cleared first.</summary>
    private static async Task DeleteVendorRatingsAsync(AppDbContext db, int projectId, CancellationToken ct)
    {
        var ratings = await db.VendorRatings.Where(item => item.OperationalProjectId == projectId).ToListAsync(ct);
        foreach (var rating in ratings) rating.SupersedesVendorRatingId = null;
        db.VendorRatings.RemoveRange(ratings);
    }

    /// <summary>
    /// QA/QC dossiers, RFIs, QS batches and variation orders of a deleted Project. Their evidence files are
    /// Project documents and go with them; the payment dossiers that point at a QS batch only lose that pointer.
    /// </summary>
    private static async Task DeleteSiteRecordsAsync(
        AppDbContext db, OperationalProject project, int? userId, CancellationToken ct)
    {
        var projectId = project.Id;
        db.QaQcDossierEvidence.RemoveRange(await db.QaQcDossierEvidence
            .Where(item => item.QaQcDossier.OperationalProjectId == projectId).ToListAsync(ct));
        db.QaQcDossiers.RemoveRange(await db.QaQcDossiers
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct));
        db.Rfis.RemoveRange(await db.Rfis.Include(item => item.Entries)
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct));

        var plans = await db.ConstructionQuantityPlans.Where(x => x.OperationalProjectId == projectId)
            .Include(x => x.Lines).ToListAsync(ct);
        db.ConstructionQuantityPlanLines.RemoveRange(plans.SelectMany(x => x.Lines));
        db.ConstructionQuantityPlans.RemoveRange(plans);
        var batches = await db.ConstructionQsBatches.Where(item => item.OperationalProjectId == projectId).ToListAsync(ct);
        var batchIds = batches.Select(item => item.Id).ToList();
        foreach (var payment in await db.PaymentRequests
                     .Where(item => item.ConstructionQsBatchId.HasValue && batchIds.Contains(item.ConstructionQsBatchId.Value))
                     .ToListAsync(ct))
        {
            AddAudit(db, userId, "payment_request.qs_batch_unlinked", nameof(PaymentRequest), payment.Id,
                $"Payment request lost its QS batch because project {project.Code} was deleted.",
                new { projectId, projectCode = project.Code, qsBatchId = payment.ConstructionQsBatchId });
            payment.ConstructionQsBatchId = null;
        }
        db.ConstructionQsBatchEvidence.RemoveRange(await db.ConstructionQsBatchEvidence
            .Where(item => batchIds.Contains(item.ConstructionQsBatchId)).ToListAsync(ct));
        db.ConstructionQsBatchLines.RemoveRange(await db.ConstructionQsBatchLines
            .Where(item => batchIds.Contains(item.ConstructionQsBatchId)).ToListAsync(ct));
        db.ConstructionQsBatches.RemoveRange(batches);

        db.VariationOrders.RemoveRange(await db.VariationOrders.Include(item => item.Lines)
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct));
    }

    /// <summary>RFQs of a deleted Project with their bids, awards and document links; the files go with the Project documents.</summary>
    private static async Task DeleteRfqsAsync(AppDbContext db, int projectId, CancellationToken ct)
    {
        var rfqs = await db.Rfqs.AsSplitQuery()
            .Include(item => item.Lines)
            .Include(item => item.Invitations)
            .Include(item => item.Events)
            .Include(item => item.Documents)
            .Include(item => item.Bids).ThenInclude(item => item.Lines)
            .Include(item => item.Awards).ThenInclude(item => item.Lines).ThenInclude(item => item.MaterialRequestAllocations)
            .Where(item => item.OperationalProjectId == projectId)
            .ToListAsync(ct);
        foreach (var rfq in rfqs) rfq.SelectedBidId = null;
        db.RemoveRange(rfqs.SelectMany(rfq => rfq.Awards.SelectMany(award => award.Lines.SelectMany(line => line.MaterialRequestAllocations))));
        db.RemoveRange(rfqs.SelectMany(rfq => rfq.Awards.SelectMany(award => award.Lines)));
        db.RemoveRange(rfqs.SelectMany(rfq => rfq.Awards));
        db.RemoveRange(rfqs.SelectMany(rfq => rfq.Documents));
        db.RemoveRange(rfqs.SelectMany(rfq => rfq.Bids.SelectMany(bid => bid.Lines)));
        db.RemoveRange(rfqs.SelectMany(rfq => rfq.Bids));
        db.RemoveRange(rfqs.SelectMany(rfq => rfq.Lines));
        db.RemoveRange(rfqs.SelectMany(rfq => rfq.Invitations));
        db.RemoveRange(rfqs.SelectMany(rfq => rfq.Events));
        db.Rfqs.RemoveRange(rfqs);
    }

    /// <summary>
    /// BOQ revisions of a deleted Project, approved ones included, with every row that points at their lines.
    /// Quotes keep their own record and only lose the pointer to the revision.
    /// </summary>
    private static async Task DeleteBoqRevisionsAsync(AppDbContext db, OperationalProject project, int? userId, CancellationToken ct)
    {
        var projectId = project.Id;
        db.ProjectBoqForecasts.RemoveRange(await db.ProjectBoqForecasts
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct));
        var revisions = await db.ProjectBoqRevisions
            .Where(item => item.OperationalProjectId == projectId).ToListAsync(ct);
        var revisionIds = revisions.Select(item => item.Id).ToList();
        var lines = await db.ProjectBoqLines.Where(item => revisionIds.Contains(item.ProjectBoqRevisionId)).ToListAsync(ct);
        var lineIds = lines.Select(item => item.Id).ToList();
        var contractLines = await db.ContractLines.Where(item => lineIds.Contains(item.ProjectBoqLineId)).ToListAsync(ct);
        var contractLineIds = contractLines.Select(item => item.Id).ToList();
        db.WarehouseReceiptLines.RemoveRange(await db.WarehouseReceiptLines
            .Where(item => item.ContractLineId.HasValue && contractLineIds.Contains(item.ContractLineId.Value)).ToListAsync(ct));
        db.WarehouseReceiptLines.RemoveRange(await db.WarehouseReceiptLines
            .Where(item => lineIds.Contains(item.MaterialRequestLine.ProjectBoqLineId)).ToListAsync(ct));
        db.WarehouseIssueLines.RemoveRange(await db.WarehouseIssueLines
            .Where(item => lineIds.Contains(item.ProjectBoqLineId)).ToListAsync(ct));
        db.MaterialRequestLines.RemoveRange(await db.MaterialRequestLines
            .Where(item => lineIds.Contains(item.ProjectBoqLineId)).ToListAsync(ct));
        AuditContractLinesRemoved(db, project, userId, contractLines, lines);
        db.ContractLines.RemoveRange(contractLines);
        var revisionNumbers = revisions.ToDictionary(item => item.Id, item => item.RevisionNumber);
        foreach (var quote in await db.Quotes
                     .Where(item => item.ProjectBoqRevisionId.HasValue && revisionIds.Contains(item.ProjectBoqRevisionId.Value))
                     .ToListAsync(ct))
        {
            AddAudit(db, userId, "quote.boq_revision_unlinked", nameof(Quote), quote.Id,
                $"Quote {quote.Code} lost its BOQ link because project {project.Code} was deleted.",
                new { projectId, projectCode = project.Code, boqRevisionNumber = revisionNumbers[quote.ProjectBoqRevisionId!.Value] });
            quote.ProjectBoqRevisionId = null;
        }
        foreach (var snapshot in await db.QuoteVersionSnapshots
                     .Where(item => item.ProjectBoqRevisionId.HasValue && revisionIds.Contains(item.ProjectBoqRevisionId.Value))
                     .ToListAsync(ct))
        {
            AddAudit(db, userId, "quote.boq_revision_unlinked", nameof(QuoteVersionSnapshot), snapshot.Id,
                $"Quote version {snapshot.VersionNumber} lost its BOQ link because project {project.Code} was deleted.",
                new { projectId, projectCode = project.Code, quoteId = snapshot.QuoteId, boqRevisionNumber = revisionNumbers[snapshot.ProjectBoqRevisionId!.Value] });
            snapshot.ProjectBoqRevisionId = null;
        }
        db.ProjectBoqLines.RemoveRange(lines);
        db.ProjectBoqRevisions.RemoveRange(revisions);
    }

    /// <summary>A contract keeps its value but loses its BOQ lines, so one audit row per contract records which lines went and why.</summary>
    private static void AuditContractLinesRemoved(AppDbContext db, OperationalProject project, int? userId,
        List<ContractLine> contractLines, List<ProjectBoqLine> boqLines)
    {
        var itemCodes = boqLines.ToDictionary(item => item.Id, item => item.ItemCode);
        foreach (var contract in contractLines.GroupBy(item => item.ContractId))
            AddAudit(db, userId, "contract.boq_lines_removed", nameof(Contract), contract.Key,
                $"{contract.Count()} contract lines removed because their BOQ went with project {project.Code}.",
                new
                {
                    projectId = project.Id,
                    projectCode = project.Code,
                    lines = contract.Select(line => new
                    {
                        itemCode = itemCodes[line.ProjectBoqLineId],
                        line.Quantity,
                        unitPrice = line.NegotiatedUnitPrice,
                    }),
                });
    }

    /// <summary>Construction, acceptance, as-built and handover records of a deleted Project, with or without a source dossier (Q-16).</summary>
    private static async Task DeleteConstructionWorkAsync(AppDbContext db, int projectId,
        IProjectDocumentStagingService projectDocuments, int? userId, CancellationToken ct, bool stageExternalDeletes)
    {
        if (stageExternalDeletes)
            foreach (var reference in await DeletionImpactPlanner.GetCompletionFileReferencesAsync(db, projectId, ct))
                await RequireStagedDeleteAsync(projectDocuments, projectId, reference.SourceModule,
                    reference.SourceEntityType, reference.SourceSlot, reference.SourceRecordId, reference.LocalPath, userId, ct);
        var acceptances = await db.AcceptanceRecords.Where(record => record.OperationalProjectId == projectId).ToListAsync(ct);
        var asBuiltDocuments = await db.AsBuiltDocuments.Where(document => document.OperationalProjectId == projectId).ToListAsync(ct);
        var handovers = await db.HandoverRecords.Where(record => record.OperationalProjectId == projectId).ToListAsync(ct);
        var handoverIds = handovers.Select(record => record.Id).ToList();
        db.HandoverStatusHistory.RemoveRange(await db.HandoverStatusHistory
            .Where(history => handoverIds.Contains(history.HandoverRecordId)).ToListAsync(ct));
        db.HandoverRecords.RemoveRange(handovers);
        db.AsBuiltDocuments.RemoveRange(asBuiltDocuments);
        db.AcceptanceRecords.RemoveRange(acceptances);
        await RemoveTranslationsAsync(db, EntityTypes.AcceptanceRecord, acceptances.Select(record => record.Id).ToList(), ct);
        await RemoveTranslationsAsync(db, EntityTypes.AsBuiltDocument, asBuiltDocuments.Select(document => document.Id).ToList(), ct);
        await RemoveTranslationsAsync(db, EntityTypes.HandoverRecord, handoverIds, ct);

        var tasks = await db.ConstructionTasks.Where(task => task.OperationalProjectId == projectId).ToListAsync(ct);
        var taskIds = tasks.Select(task => task.Id).ToList();
        db.ConstructionTaskDrawings.RemoveRange(await db.ConstructionTaskDrawings
            .Where(item => taskIds.Contains(item.ConstructionTaskId)).ToListAsync(ct));
        db.ConstructionTaskDependencies.RemoveRange(await db.ConstructionTaskDependencies
            .Where(dependency => taskIds.Contains(dependency.TaskId) || taskIds.Contains(dependency.PredecessorTaskId))
            .ToListAsync(ct));
        // Requests point at tasks with a required key, so they go first.
        db.ScheduleExtensionRequests.RemoveRange(await db.ScheduleExtensionRequests.Where(x => x.OperationalProjectId == projectId).ToListAsync(ct));
        db.ConstructionTasks.RemoveRange(tasks);
        var diaries = await db.SiteDiaries.Where(diary => diary.OperationalProjectId == projectId).ToListAsync(ct);
        db.SiteDiaryPhotos.RemoveRange(await db.SiteDiaryPhotos
            .Where(photo => photo.SiteDiary.OperationalProjectId == projectId).ToListAsync(ct));
        db.SiteDiaries.RemoveRange(diaries);
        var punchItems = await db.PunchItems.Where(item => item.OperationalProjectId == projectId).ToListAsync(ct);
        db.PunchEvidence.RemoveRange(await db.PunchEvidence
            .Where(item => item.PunchItem.OperationalProjectId == projectId).ToListAsync(ct));
        db.PunchPins.RemoveRange(await db.PunchPins
            .Where(item => item.PunchItem.OperationalProjectId == projectId).ToListAsync(ct));
        db.PunchItems.RemoveRange(punchItems);
        await RemoveTranslationsAsync(db, EntityTypes.ConstructionTask, taskIds, ct);
        await RemoveTranslationsAsync(db, EntityTypes.SiteDiary, diaries.Select(diary => diary.Id).ToList(), ct);
        await RemoveTranslationsAsync(db, EntityTypes.PunchItem, punchItems.Select(item => item.Id).ToList(), ct);
    }

    private static async Task AddSeedDeletionTombstonesAsync(
        AppDbContext db,
        string resourceType,
        IEnumerable<string> resourceKeys,
        int? userId,
        CancellationToken ct)
    {
        var keys = resourceKeys.Distinct(StringComparer.Ordinal).ToList();
        if (keys.Count == 0) return;
        var existingKeys = await db.SeededRootDeletions
            .Where(item => item.ResourceType == resourceType && keys.Contains(item.ResourceKey))
            .Select(item => item.ResourceKey)
            .ToListAsync(ct);
        db.SeededRootDeletions.AddRange(keys
            .Except(existingKeys, StringComparer.Ordinal)
            .Select(key => new SeededRootDeletion
            {
                ResourceType = resourceType,
                ResourceKey = key,
                DeletedByUserId = userId,
            }));
    }

    private static async Task StageQuoteDocumentDeletesAsync(
        AppDbContext db, IReadOnlyCollection<Quote> quotes,
        IProjectDocumentStagingService projectDocuments, int? userId, CancellationToken ct)
    {
        var linked = quotes.Where(quote => quote.OperationalProjectId.HasValue).ToList();
        if (linked.Count == 0) return;
        var quoteIds = linked.Select(quote => quote.Id).ToList();
        var documents = await db.QuoteDocuments
            .Where(document => quoteIds.Contains(document.QuoteId))
            .ToListAsync(ct);
        var projectByQuote = linked.ToDictionary(quote => quote.Id, quote => quote.OperationalProjectId!.Value);
        foreach (var document in documents)
            await projectDocuments.StageExistingManagedFileDeleteAsync(
                projectByQuote[document.QuoteId], ProjectDocumentSourceModule.Crm,
                nameof(QuoteDocument), "file", document.Id, document.FilePath, userId, ct);
    }

    private static async Task StageContractDocumentDeletesAsync(
        AppDbContext db, IReadOnlyCollection<Contract> contracts,
        IProjectDocumentStagingService projectDocuments, int? userId, CancellationToken ct)
    {
        var linked = contracts.Where(contract => contract.OperationalProjectId.HasValue).ToList();
        if (linked.Count == 0) return;
        var contractIds = linked.Select(contract => contract.Id).ToList();
        var projectByContract = linked.ToDictionary(contract => contract.Id, contract => contract.OperationalProjectId!.Value);
        var attachments = await db.ContractAttachments
            .Where(document => contractIds.Contains(document.ContractId)).ToListAsync(ct);
        foreach (var document in attachments)
            await projectDocuments.StageExistingManagedFileDeleteAsync(
                projectByContract[document.ContractId], ProjectDocumentSourceModule.Crm,
                nameof(ContractAttachment), "file", document.Id, document.FilePath, userId, ct);
        var appendices = await db.ContractAppendices
            .Where(document => contractIds.Contains(document.ContractId) && document.FilePath != null).ToListAsync(ct);
        foreach (var document in appendices)
            await projectDocuments.StageExistingManagedFileDeleteAsync(
                projectByContract[document.ContractId], ProjectDocumentSourceModule.Crm,
                nameof(ContractAppendix), "file", document.Id, document.FilePath!, userId, ct);
    }

    private static async Task StageDesignDocumentDeletesAsync(
        AppDbContext db, IReadOnlyCollection<DesignProject> projects,
        IProjectDocumentStagingService projectDocuments, int? userId, CancellationToken ct)
    {
        var linked = projects.Where(project => project.OperationalProjectId.HasValue).ToList();
        if (linked.Count == 0) return;
        var designProjectIds = linked.Select(project => project.Id).ToList();
        var projectByDesign = linked.ToDictionary(project => project.Id, project => project.OperationalProjectId!.Value);
        var basicDocuments = await db.BasicDesignDocs
            .Where(document => designProjectIds.Contains(document.DesignProjectId) && document.FilePath != null)
            .ToListAsync(ct);
        foreach (var document in basicDocuments)
            await RequireStagedDeleteAsync(projectDocuments,
                projectByDesign[document.DesignProjectId], ProjectDocumentSourceModule.Design,
                nameof(BasicDesignDoc), "file", document.Id, document.FilePath!, userId, ct);
        var shopDrawings = await db.ShopDrawings
            .Where(document => designProjectIds.Contains(document.DesignProjectId) && document.FilePath != null)
            .ToListAsync(ct);
        foreach (var document in shopDrawings)
            await RequireStagedDeleteAsync(projectDocuments,
                projectByDesign[document.DesignProjectId], ProjectDocumentSourceModule.Design,
                nameof(ShopDrawing), "file", document.Id, document.FilePath!, userId, ct);
    }

    private static async Task RequireStagedDeleteAsync(
        IProjectDocumentStagingService projectDocuments,
        int projectId,
        ProjectDocumentSourceModule sourceModule,
        string sourceEntityType,
        string sourceSlot,
        long sourceRecordId,
        string localPath,
        int? userId,
        CancellationToken ct)
    {
        if (!await projectDocuments.StageExistingManagedFileDeleteAsync(
                projectId, sourceModule, sourceEntityType, sourceSlot, sourceRecordId, localPath, userId, ct))
            throw new AggregateDeletionBlockedException(
                $"Không thể dọn an toàn tệp '{localPath}'. Vui lòng đồng bộ tệp vào hồ sơ dự án rồi thử lại.");
    }

    private static async Task RemoveApprovalEmailsAsync(
        AppDbContext db,
        string entityType,
        IReadOnlyCollection<int> entityIds,
        CancellationToken ct)
    {
        if (entityIds.Count == 0) return;
        db.ApprovalEmails.RemoveRange(await db.ApprovalEmails
            .Where(email => email.RefEntityType == entityType && entityIds.Contains(email.RefEntityId))
            .ToListAsync(ct));
    }

    private static async Task RemoveTranslationsAsync(
        AppDbContext db,
        string entityType,
        IReadOnlyCollection<int> entityIds,
        CancellationToken ct)
    {
        if (entityIds.Count == 0) return;
        var translations = await db.EntityTranslations
            .Where(translation => translation.EntityType == entityType
                && entityIds.Contains(translation.EntityId))
            .ToListAsync(ct);
        db.EntityTranslations.RemoveRange(translations);
    }
}
