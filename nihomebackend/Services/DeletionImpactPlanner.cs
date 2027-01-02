using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.GoogleDrive;
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Services;

internal static class DeletionImpactPlanner
{
    public static async Task<DeletionImpactResponse?> ForRoleGroupAsync(AppDbContext db, int id, CancellationToken ct)
    {
        var group = await db.RoleGroups.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        if (group is null) return null;
        var items = new List<PlanItem>();
        if (RbacSeedData.Default.RoleGroups.Any(item => item.Code == group.Code))
            AddRaw(items, "roleGroups.seeded", DeletionImpactActions.Block, [group.Code], [group.Code]);
        await AddAsync(items, "roleGroups.roles", DeletionImpactActions.Block,
            db.Roles.Where(item => item.RoleGroupId == id), item => item.Id, item => item.Code, ct);
        await AddAsync(items, "roleGroups.users", DeletionImpactActions.Block,
            db.Users.Where(item => item.DepartmentRoleGroupId == id),
            item => item.Id, item => item.FullName ?? item.Email, ct);
        await AddAsync(items, "roleGroups.packages", DeletionImpactActions.Block,
            db.DepartmentWorkPackages.Where(item => item.DepartmentRoleGroupId == id),
            item => item.Id, item => item.Code, ct);
        await AddAsync(items, "roleGroups.tasks", DeletionImpactActions.Block,
            db.DepartmentWorkTasks.Where(item => item.DepartmentRoleGroupId == id),
            item => item.Id, item => item.Title, ct);
        await AddAsync(items, "roleGroups.hrRequests", DeletionImpactActions.Block,
            db.HrRequests.Where(item => item.DepartmentRoleGroupId == id), item => item.Id, item => item.Code, ct);
        var participants = await db.DepartmentWorkPackageParticipantGroups.AsNoTracking()
            .Where(item => item.RoleGroupId == id).Select(item => item.WorkPackageId).ToListAsync(ct);
        AddRaw(items, "roleGroups.participants", DeletionImpactActions.Block,
            participants.Select(item => item.ToString()), []);
        await AddAsync(items, "roleGroups.baseline", DeletionImpactActions.Delete,
            db.RoleGroupPermissions.Where(item => item.RoleGroupId == id),
            item => item.Id, item => item.Permission.Module + "." + item.Permission.Action, ct);
        await AddAsync(items, "roleGroups.departmentGrants", DeletionImpactActions.Delete,
            db.RolePermissions.Where(item => item.RoleGroupId == id),
            item => item.Id, item => item.Permission.Module + "." + item.Permission.Action, ct);
        if (group.LabelKey.StartsWith("rbac.group.custom.", StringComparison.Ordinal))
        {
            await AddAsync(items, "roleGroups.translations", DeletionImpactActions.Delete,
                db.Translations.Where(item => item.Key == group.LabelKey),
                item => item.TranslationId, item => item.LanguageCode, ct);
            await AddTranslationsAsync(items, db, EntityTypes.RoleGroup,
                db.RoleGroups.Where(item => item.Id == id).Select(item => item.Id), ct, "roleGroups.translations");
        }
        var impact = Build("rbac.roleGroup", id, group.Code, group.Code, items);
        var translations = await db.Translations.AsNoTracking()
            .Where(item => item.Key == group.LabelKey)
            .OrderBy(item => item.LanguageCode)
            .Select(item => new { item.LanguageCode, item.Value, item.UpdatedAt })
            .ToListAsync(ct);
        var version = $"{group.SortOrder}:{group.IsActive}:{group.UpdatedAt?.Ticks}:{group.LabelKey}:" +
            string.Join('|', translations.Select(item => $"{item.LanguageCode}:{item.Value}:{item.UpdatedAt.Ticks}"));
        impact.PlanToken = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{impact.PlanToken}:{version}"))).ToLowerInvariant();
        return impact;
    }

    private static readonly (string Group, string[] Prefixes)[] UserRecordGroups =
    [
        ("sales", ["Customer", "Lead", "Opportunity", "Quote", "Survey", "Tender", "CapabilityDocument"]),
        ("contracts", ["Contract", "VariationOrder"]),
        ("design", ["BasicDesignDoc", "ConceptOption", "DesignProject", "DesignReview", "DesignSchedule",
            "DrawingRevision", "IfcRelease", "ShopDrawing"]),
        ("projects", ["OperationalProject", "DepartmentWork", "DepartmentFinance", "ProjectBoq", "ProjectSchedule",
            "ProjectComplaint", "ProjectMeeting", "ScheduleExtension", "PermitChecklist", "PermitExemption"]),
        ("construction", ["AcceptanceRecord", "AsBuilt", "Construction", "DailyWork", "Handover", "Hse",
            "MaterialAlert", "MaterialSample", "Punch", "QaQc", "Rfi", "Site"]),
        ("procurementFinance", ["Accounting", "MaterialRequest", "PaymentRequest", "Procurement", "Rfq", "Vendor", "Warehouse"]),
        ("kpi", ["Kpi"]),
        ("approvals", ["ApprovalDelegation", "ApprovalEmail"]),
    ];

    internal static string UserRecordGroup(string entity) =>
        UserRecordGroups.FirstOrDefault(group => group.Prefixes.Any(prefix =>
            entity.StartsWith(prefix, StringComparison.Ordinal))).Group ?? "other";

    /// <summary>
    /// What deleting an account removes, unlinks or is blocked by. Records that carry the person's
    /// name as creator, owner or approver block the delete: they are history, and the account can be
    /// deactivated instead.
    /// </summary>
    public static async Task<DeletionImpactResponse?> ForUserAsync(AppDbContext db, int id, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        if (user is null) return null;
        var items = new List<PlanItem>();
        var blocked = new Dictionary<string, (List<string> Ids, List<string> Labels)>();
        var personal = new List<string>();
        var unlinked = new List<string>();
        foreach (var reference in await UserReferenceScanner.ScanAsync(db, id, ct))
        {
            var rows = Enumerable.Range(1, reference.Count).Select(index => $"{reference.Entity}.{reference.Property}:{index}");
            var (ids, labels) = reference.Behavior switch
            {
                // Only the blocking records need names; the rest is cleanup the user cannot act on.
                DeleteBehavior.Cascade => (personal, new List<string>()),
                DeleteBehavior.SetNull => (unlinked, new List<string>()),
                _ => blocked.TryGetValue(UserRecordGroup(reference.Entity), out var group)
                    ? group
                    : blocked[UserRecordGroup(reference.Entity)] = ([], []),
            };
            ids.AddRange(rows);
            labels.AddRange(reference.Examples);
        }
        foreach (var (group, (ids, labels)) in blocked)
            AddRaw(items, $"user.records.{group}", DeletionImpactActions.Block, ids, labels);
        AddRaw(items, "user.personalData", DeletionImpactActions.Delete, personal, []);
        AddRaw(items, "user.unlinked", DeletionImpactActions.Unlink, unlinked, []);
        // Their place in quote approval chains only gave them sight of those quotes.
        await AddAsync(items, "user.approvalChains", DeletionImpactActions.Delete,
            db.QuoteChainApprovers.Where(item => item.UserId == id), item => item.Id, item => item.QuoteId.ToString(), ct);
        await AddDriveAccessAsync(items, "user.driveAccess", db.ProjectDriveAccessGrants.Where(item => item.UserId == id), ct);
        var label = user.FullName ?? user.Email;
        return Build("User", id, label, user.Email, items);
    }

    internal static void ApplyDurableFileEvidence(
        DeletionImpactResponse impact,
        IReadOnlyCollection<string> identities,
        IReadOnlyCollection<string> blockers,
        IReadOnlyCollection<HardDeleteItemDefinition> definitions)
    {
        impact.Items.RemoveAll(item => item.Key is "design.filesPendingCleanup" or
            "operations.pendingDocuments");
        var deleteCount = definitions.Count(item => item.Kind != HardDeleteItemKind.DatabaseAggregate);
        if (deleteCount > 0)
            impact.Items.Add(new DeletionImpactItemResponse
            {
                Key = "hardDelete.managedExternalItems",
                Action = DeletionImpactActions.Delete,
                Count = deleteCount,
                Examples = definitions.Select(item => item.ActionIdentifier).Take(3).ToList(),
            });
        if (blockers.Count > 0)
        {
            var key = impact.ResourceType == EntityTypes.DesignProject
                ? "design.filesPendingCleanup"
                : "operations.pendingDocuments";
            impact.Items.Add(new DeletionImpactItemResponse
            {
                Key = key,
                Action = DeletionImpactActions.Block,
                Count = blockers.Count,
                Examples = blockers.Take(3).ToList(),
                ResolutionUrl = DeletionImpactResolutions.For(key, impact.ResourceId),
            });
        }
        impact.Items = impact.Items.OrderBy(item => item.Key, StringComparer.Ordinal).ToList();
        impact.CanDelete = impact.Items.All(item => item.Action != DeletionImpactActions.Block);
        impact.TotalAffected = 1 + impact.Items.Sum(item => item.Count);
        var source = string.Join('|',
            identities.Select(item => $"identity:{item}")
                .Concat(blockers.Select(item => $"blocker:{item}"))
                .Concat(definitions.Select(item =>
                    $"definition:{item.Kind}:{item.ActionIdentifier}:{item.ExpectedParentId}:" +
                    string.Join(',', item.ExpectedAppProperties?.OrderBy(pair => pair.Key)
                        .Select(pair => $"{pair.Key}={pair.Value}") ?? [])))
                .OrderBy(item => item, StringComparer.Ordinal));
        impact.PlanToken = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{impact.PlanToken}:{source}"))).ToLowerInvariant();
    }

    // Input offers and finance reviews of a package can be referenced by quotations and tender
    // submissions, which outlive the package and its project.
    private static async Task AddWorkPackageReferencesAsync(
        List<PlanItem> items, AppDbContext db, IQueryable<int> packageIds, CancellationToken ct)
    {
        var offerIds = db.ProcurementInputPriceOffers
            .Where(item => packageIds.Contains(item.WorkPackageId)).Select(item => item.Id);
        await AddAsync(items, "workPackages.quoteOffers", DeletionImpactActions.Block, db.Quotes.Where(item => item.InputPriceOfferId.HasValue && offerIds.Contains(item.InputPriceOfferId.Value)), item => item.Id, item => item.Code, ct);
        await AddAsync(items, "workPackages.quoteSnapshots", DeletionImpactActions.Block, db.QuoteVersionSnapshots.Where(item => item.InputPriceOfferId.HasValue && offerIds.Contains(item.InputPriceOfferId.Value)), item => item.Id, item => item.Id.ToString(), ct);
        await AddAsync(items, "workPackages.submissions", DeletionImpactActions.Block, db.TenderSubmissions.Where(item => item.FinanceReviewWorkPackageId.HasValue &&
                packageIds.Contains(item.FinanceReviewWorkPackageId.Value)), item => item.Id, item => item.Id.ToString(), ct);
    }

    public static async Task<DeletionImpactResponse?> ForWorkPackageAsync(AppDbContext db, int id, CancellationToken ct)
    {
        var package = await db.DepartmentWorkPackages.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        if (package is null) return null;
        var items = new List<PlanItem>();
        var tasks = db.DepartmentWorkTasks.Where(item => item.WorkPackageId == id);
        var taskIds = tasks.Select(item => item.Id);
        var offers = db.ProcurementInputPriceOffers.Where(item => item.WorkPackageId == id);
        var offerIds = offers.Select(item => item.Id);
        await AddAsync(items, "workPackages.tasks", DeletionImpactActions.Delete, tasks, item => item.Id, item => item.Title, ct);
        var attachments = db.DepartmentWorkTaskAttachments.Where(item => taskIds.Contains(item.WorkTaskId));
        await AddAsync(items, "workPackages.attachmentFiles", DeletionImpactActions.Delete,
            attachments, item => item.Id, item => item.OriginalFileName, ct);
        var cc = await db.DepartmentWorkTaskCcUsers.AsNoTracking().Where(item => taskIds.Contains(item.WorkTaskId)).Select(item => new { item.WorkTaskId, item.UserId }).ToListAsync(ct);
        AddRaw(items, "workPackages.cc", DeletionImpactActions.Delete, cc.Select(item => $"{item.WorkTaskId}:{item.UserId}"), []);
        var dependencies = await db.DepartmentWorkTaskDependencies.AsNoTracking().Where(item => taskIds.Contains(item.WorkTaskId) || taskIds.Contains(item.PredecessorTaskId)).Select(item => new { item.WorkTaskId, item.PredecessorTaskId }).ToListAsync(ct);
        AddRaw(items, "workPackages.dependencies", DeletionImpactActions.Delete, dependencies.Select(item => $"{item.WorkTaskId}:{item.PredecessorTaskId}"), []);
        var groups = await db.DepartmentWorkPackageParticipantGroups.AsNoTracking().Where(item => item.WorkPackageId == id).Select(item => item.RoleGroupId).ToListAsync(ct);
        AddRaw(items, "workPackages.groups", DeletionImpactActions.Delete, groups.Select(item => item.ToString()), []);
        await AddAsync(items, "workPackages.history", DeletionImpactActions.Delete, db.DepartmentWorkPackageHistory.Where(item => item.WorkPackageId == id), item => item.Id, item => NoExample, ct);
        await AddApprovalEmailsAsync(items, "workPackages.approvalEmails", WorkPackageApprovalEmailService.EmailsOf(db, id), ct,
            "workPackages.sendingEmails");
        await AddApprovalEmailsAsync(items, "workPackages.taskApprovalEmails", WorkTaskApprovalEmails(db, taskIds), ct);
        await AddAsync(items, "workPackages.offers", DeletionImpactActions.Delete, offers, item => item.Id, item => item.SupplierReference, ct);
        await AddAsync(items, "workPackages.offerLines", DeletionImpactActions.Delete, db.ProcurementInputPriceLines.Where(item => offerIds.Contains(item.OfferId)), item => item.Id, item => item.Description, ct);
        await AddAsync(items, "workPackages.financeReview", DeletionImpactActions.Delete, db.DepartmentFinanceReviews.Where(item => item.WorkPackageId == id), item => item.Id, item => NoExample, ct);
        await AddAsync(items, "workPackages.permits", DeletionImpactActions.Unlink, db.PermitChecklistItems.Where(item => item.WorkTaskId.HasValue && taskIds.Contains(item.WorkTaskId.Value)), item => item.Id, item => NoExample, ct);
        await AddAsync(items, "workPackages.tenderChecklist", DeletionImpactActions.Unlink, db.TenderChecklistItems.Where(item => item.WorkTaskId.HasValue && taskIds.Contains(item.WorkTaskId.Value)), item => item.Id, item => item.Title, ct);
        await AddWorkPackageReferencesAsync(items, db,
            db.DepartmentWorkPackages.Where(item => item.Id == id).Select(item => item.Id), ct);
        await AddAsync(items, "workPackages.legalActivations", DeletionImpactActions.Block, db.ContractLegalActivations.Where(item => item.WorkPackageId == id), item => item.Id, item => NoExample, ct);
        if (package.SourceQuoteId.HasValue && package.Purpose == WorkPackagePurpose.FinanceCommercialReview)
            await AddAsync(items, "workPackages.sentQuotes", DeletionImpactActions.Block, db.Quotes.Where(item => item.Id == package.SourceQuoteId &&
                (item.Status == QuoteStatus.SentToCustomer || item.Status == QuoteStatus.CustomerApproved ||
                 db.QuoteApprovalLogs.Any(log => log.QuoteId == item.Id && log.Action == QuoteWorkflowAction.Send))), item => item.Id, item => item.Code, ct);
        if (package.SourceTenderId.HasValue && package.Purpose is WorkPackagePurpose.TenderPlanning or WorkPackagePurpose.General)
            await AddAsync(items, "workPackages.submittedPlanning", DeletionImpactActions.Block, db.TenderSubmissions.Where(item => item.TenderId == package.SourceTenderId), item => item.Id, item => NoExample, ct);
        var documents = WorkPackageDocuments(db, id);
        await AddAsync(items, "workPackages.files", DeletionImpactActions.Block, documents.Where(item => item.SyncStatus != ProjectDocumentSyncStatus.Deleted || item.LocalPath != "" || item.DesiredOperation != ProjectDocumentDesiredOperation.None), item => item.Id, item => item.OriginalFileName, ct);
        await AddAsync(items, "workPackages.documentLinks", DeletionImpactActions.Unlink, documents, item => item.Id, item => item.OriginalFileName, ct);
        await AddTranslationsAsync(items, db, EntityTypes.DepartmentWorkPackage, db.DepartmentWorkPackages.Where(item => item.Id == id).Select(item => item.Id), ct, "workPackages.translations");
        await AddTranslationsAsync(items, db, EntityTypes.DepartmentWorkTask, taskIds, ct, "workPackages.translations");
        AddRaw(items, "workPackages.parents", DeletionImpactActions.Unlink, new[] {
            package.OperationalProjectId.HasValue ? $"project:{package.OperationalProjectId}" : null,
            package.ContractId.HasValue ? $"contract:{package.ContractId}" : null,
            package.SourceOpportunityId.HasValue ? $"opportunity:{package.SourceOpportunityId}" : null,
            package.SourceQuoteId.HasValue ? $"quote:{package.SourceQuoteId}" : null,
            package.SourceTenderId.HasValue ? $"tender:{package.SourceTenderId}" : null,
        }.OfType<string>(), []);
        return Build(EntityTypes.DepartmentWorkPackage, id, $"{package.Code} · {package.Name}", package.Code, items);
    }

    public static async Task<DeletionImpactResponse?> ForWorkTaskAsync(
        AppDbContext db, int packageId, int taskId, CancellationToken ct)
    {
        var package = await db.DepartmentWorkPackages.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == packageId, ct);
        if (package is null) return null;
        var tasks = await db.DepartmentWorkTasks.AsNoTracking()
            .Where(item => item.WorkPackageId == packageId)
            .Select(item => new { item.Id, item.ParentTaskId, item.WbsCode, item.Title })
            .ToListAsync(ct);
        var root = tasks.SingleOrDefault(item => item.Id == taskId);
        if (root is null) return null;
        var taskIds = new HashSet<int> { taskId };
        while (true)
        {
            var children = tasks.Where(item => item.ParentTaskId.HasValue && taskIds.Contains(item.ParentTaskId.Value))
                .Select(item => item.Id).Where(id => taskIds.Add(id)).ToList();
            if (children.Count == 0) break;
        }

        var ids = taskIds.ToList();
        var items = new List<PlanItem>();
        AddRaw(items, "workTasks.descendants", DeletionImpactActions.Delete,
            tasks.Where(item => taskIds.Contains(item.Id)).Select(item => item.Id.ToString()),
            tasks.Where(item => taskIds.Contains(item.Id)).Select(item => item.WbsCode + " · " + item.Title));
        var attachments = db.DepartmentWorkTaskAttachments.Where(item => ids.Contains(item.WorkTaskId));
        await AddAsync(items, "workTasks.attachmentFiles", DeletionImpactActions.Delete,
            attachments, item => item.Id, item => item.OriginalFileName, ct);
        var dependencies = await db.DepartmentWorkTaskDependencies.AsNoTracking()
            .Where(item => ids.Contains(item.WorkTaskId) || ids.Contains(item.PredecessorTaskId))
            .Select(item => new { item.WorkTaskId, item.PredecessorTaskId }).ToListAsync(ct);
        AddRaw(items, "workTasks.dependencies", DeletionImpactActions.Delete,
            dependencies.Select(item => $"{item.WorkTaskId}:{item.PredecessorTaskId}"), []);
        var cc = await db.DepartmentWorkTaskCcUsers.AsNoTracking().Where(item => ids.Contains(item.WorkTaskId))
            .Select(item => new { item.WorkTaskId, item.UserId }).ToListAsync(ct);
        AddRaw(items, "workTasks.cc", DeletionImpactActions.Delete,
            cc.Select(item => $"{item.WorkTaskId}:{item.UserId}"), []);
        await AddApprovalEmailsAsync(items, "workTasks.approvalEmails",
            db.ApprovalEmails.Where(email => email.RefEntityType == WorkTaskEmails.RefType && ids.Contains(email.RefEntityId)), ct);
        await AddAsync(items, "workTasks.permits", DeletionImpactActions.Unlink,
            db.PermitChecklistItems.Where(item => item.WorkTaskId.HasValue && ids.Contains(item.WorkTaskId.Value)),
            item => item.Id, item => item.PermitTypeCode, ct);
        await AddAsync(items, "workTasks.tenderChecklist", DeletionImpactActions.Unlink,
            db.TenderChecklistItems.Where(item => item.WorkTaskId.HasValue && ids.Contains(item.WorkTaskId.Value)),
            item => item.Id, item => item.Title, ct);
        await AddTranslationsAsync(items, db, EntityTypes.DepartmentWorkTask,
            db.DepartmentWorkTasks.Where(item => ids.Contains(item.Id)).Select(item => item.Id), ct,
            "workTasks.translations");
        var confirmation = $"{package.Code}:{root.WbsCode}";
        return Build(EntityTypes.DepartmentWorkTask, taskId,
            $"{root.WbsCode} · {root.Title}", confirmation, items);
    }

    internal static IQueryable<ProjectDocument> WorkPackageDocuments(AppDbContext db, int id)
    {
        var taskIds = db.DepartmentWorkTasks.Where(item => item.WorkPackageId == id).Select(item => item.Id);
        var offerIds = db.ProcurementInputPriceOffers.Where(item => item.WorkPackageId == id).Select(item => item.Id);
        var sourceTypes = new[] { EntityTypes.DepartmentWorkPackage, EntityTypes.DepartmentWorkTask, nameof(ProcurementInputPriceOffer), nameof(DepartmentFinanceReview) };
        return db.ProjectDocuments.Where(item => sourceTypes.Contains(item.SourceEntityType!) &&
            ((item.SourceEntityType == EntityTypes.DepartmentWorkPackage && item.SourceRecordId == id) ||
             (item.SourceEntityType == EntityTypes.DepartmentWorkTask && item.SourceRecordId.HasValue && taskIds.Select(value => (long)value).Contains(item.SourceRecordId.Value)) ||
             (item.SourceEntityType == nameof(ProcurementInputPriceOffer) && item.SourceRecordId.HasValue && offerIds.Select(value => (long)value).Contains(item.SourceRecordId.Value)) ||
             (item.SourceEntityType == nameof(DepartmentFinanceReview) && db.DepartmentFinanceReviews.Where(review => review.WorkPackageId == id).Select(review => (long)review.Id).Contains(item.SourceRecordId ?? 0))));
    }

    public static async Task<DeletionImpactResponse?> ForDesignProjectAsync(
        AppDbContext db, int projectId, CancellationToken ct)
    {
        var project = await db.DesignProjects.AsNoTracking()
            .Where(item => item.Id == projectId)
            .Select(item => new { item.Id, item.ProjectCode, item.Name })
            .SingleOrDefaultAsync(ct);
        if (project is null) return null;

        var items = new List<PlanItem>();
        await AddDesignDependenciesAsync(db, [projectId], items, ct);
        // A pin is construction evidence: the dossier is closed with a reason instead of deleted.
        // Project deletion counts the same pins by their punch item, so only the dossier plan adds them here.
        await AddAsync(items, "construction.punchPinsKept", DeletionImpactActions.Block,
            db.PunchPins.Where(item => item.IfcReleaseItem.IfcRelease.DesignProjectId == projectId),
            item => item.Id, item => item.PunchItem.PunchCode, ct);
        // Q-16: construction work belongs to the Project, so deleting its source dossier only clears the link.
        await AddAsync(items, "design.constructionTasks", DeletionImpactActions.Unlink,
            db.ConstructionTasks.Where(item => item.DesignProjectId == projectId), item => item.Id,
            item => item.Name, ct);
        await AddAsync(items, "design.siteDiaries", DeletionImpactActions.Unlink,
            db.SiteDiaries.Where(item => item.DesignProjectId == projectId), item => item.Id,
            item => item.WorkPerformed, ct);
        await AddAsync(items, "design.punchItems", DeletionImpactActions.Unlink,
            db.PunchItems.Where(item => item.DesignProjectId == projectId), item => item.Id,
            item => item.Title, ct);
        await AddAsync(items, "design.acceptanceRecords", DeletionImpactActions.Unlink,
            db.AcceptanceRecords.Where(item => item.DesignProjectId == projectId), item => item.Id,
            item => item.Title, ct);
        await AddAsync(items, "design.asBuiltDocuments", DeletionImpactActions.Unlink,
            db.AsBuiltDocuments.Where(item => item.DesignProjectId == projectId), item => item.Id,
            item => item.Title, ct);
        await AddAsync(items, "design.handoverRecords", DeletionImpactActions.Unlink,
            db.HandoverRecords.Where(item => item.DesignProjectId == projectId), item => item.Id,
            item => item.Title, ct);
        await AddAsync(items, "design.qaQcDossiers", DeletionImpactActions.Unlink,
            db.QaQcDossiers.Where(item => item.IfcReleaseId.HasValue && db.IfcReleases.Any(release =>
                release.Id == item.IfcReleaseId.Value && release.DesignProjectId == projectId)),
            item => item.Id, item => item.Title, ct);
        var scopedMembers = db.OperationalProjectMembers.Where(member => member.DesignProjectId == projectId);
        var scopedMemberIds = scopedMembers.Select(member => member.Id);
        await AddAsync(items, "operations.teamMembers", DeletionImpactActions.Delete,
            scopedMembers, member => member.Id, member => member.Position, ct);
        await AddAsync(items, "operations.teamRoles", DeletionImpactActions.Delete,
            db.OperationalProjectMemberRoles.Where(role => scopedMemberIds.Contains(role.MemberId)),
            role => role.Id, role => role.Source, ct);
        await AddAsync(items, "operations.assignments", DeletionImpactActions.Delete,
            db.OperationalProjectAssignments.Where(assignment => scopedMemberIds.Contains(assignment.AssigneeMemberId)),
            assignment => assignment.Id, assignment => assignment.Title, ct);
        await AddAsync(items, "operations.assignmentAttachments", DeletionImpactActions.Delete,
            db.OperationalProjectAssignmentAttachments.Where(item => scopedMemberIds.Contains(item.Assignment.AssigneeMemberId)),
            item => item.Id, item => item.OriginalFileName, ct);
        await AddAsync(items, "design.otherTeamReferences", DeletionImpactActions.Block,
            db.OperationalProjectAssignments.Where(assignment => !scopedMemberIds.Contains(assignment.AssigneeMemberId) &&
                assignment.ManagerMemberId.HasValue && scopedMemberIds.Contains(assignment.ManagerMemberId.Value)),
            assignment => assignment.Id, assignment => assignment.Title, ct);
        await AddAsync(items, "design.otherReportingLines", DeletionImpactActions.Block,
            db.OperationalProjectMembers.Where(member => member.DesignProjectId != projectId &&
                member.ReportsToMemberId.HasValue && scopedMemberIds.Contains(member.ReportsToMemberId.Value)),
            member => member.Id, member => member.Position, ct);

        return Build("DesignProject", project.Id, $"{project.ProjectCode} · {project.Name}",
            project.ProjectCode, items);
    }

    private static async Task AddDesignDependenciesAsync(
        AppDbContext db,
        IReadOnlyCollection<int> projectIds,
        List<PlanItem> items,
        CancellationToken ct)
    {
        if (projectIds.Count == 0) return;

        await AddAsync(items, "design.conceptOptions", DeletionImpactActions.Delete,
            db.ConceptOptions.Where(item => projectIds.Contains(item.DesignProjectId)), item => item.Id,
            item => item.Name, ct);
        await AddAsync(items, "design.permits", DeletionImpactActions.Unlink,
            db.PermitChecklistItems.Where(item => item.DesignProjectId.HasValue &&
                projectIds.Contains(item.DesignProjectId.Value)), item => item.Id,
            item => item.PermitTypeCode, ct);
        await AddAsync(items, "design.basicDocuments", DeletionImpactActions.Delete,
            db.BasicDesignDocs.Where(item => projectIds.Contains(item.DesignProjectId)), item => item.Id,
            item => item.Title, ct);
        await AddAsync(items, "design.shopDrawings", DeletionImpactActions.Delete,
            db.ShopDrawings.Where(item => projectIds.Contains(item.DesignProjectId)), item => item.Id,
            item => item.Title, ct);
        await AddAsync(items, "design.ifcReleases", DeletionImpactActions.Delete,
            db.IfcReleases.Where(item => projectIds.Contains(item.DesignProjectId)), item => item.Id,
            item => item.ReleaseNumber, ct);
        await AddAsync(items, "design.schedulePhases", DeletionImpactActions.Delete,
            db.DesignSchedulePhases.Where(item => projectIds.Contains(item.DesignProjectId)), item => item.Id,
            item => item.Code.ToString(), ct);
        await AddAsync(items, "design.scheduleTasks", DeletionImpactActions.Delete,
            db.DesignScheduleTasks.Where(item => projectIds.Contains(item.DesignProjectId)), item => item.Id,
            item => item.Name, ct);
        await AddAsync(items, "design.scheduleHistory", DeletionImpactActions.Delete,
            db.DesignScheduleHistory.Where(item => projectIds.Contains(item.DesignProjectId)), item => item.Id,
            item => item.EntityType, ct);

        var basicDocumentIds = db.BasicDesignDocs
            .Where(item => projectIds.Contains(item.DesignProjectId))
            .Select(item => item.Id);
        var conceptOptionIds = db.ConceptOptions
            .Where(item => projectIds.Contains(item.DesignProjectId))
            .Select(item => item.Id);
        var shopDrawingIds = db.ShopDrawings
            .Where(item => projectIds.Contains(item.DesignProjectId))
            .Select(item => item.Id);
        var ifcReleaseIds = db.IfcReleases
            .Where(item => projectIds.Contains(item.DesignProjectId))
            .Select(item => item.Id);
        var scheduleTaskIds = db.DesignScheduleTasks
            .Where(item => projectIds.Contains(item.DesignProjectId))
            .Select(item => item.Id);

        await AddAsync(items, "design.drawingRevisions", DeletionImpactActions.Delete,
            db.DrawingRevisions.Where(item =>
                item.TargetType == DrawingRevisionTargetType.BasicDesignDoc && basicDocumentIds.Contains(item.TargetId) ||
                item.TargetType == DrawingRevisionTargetType.ShopDrawing && shopDrawingIds.Contains(item.TargetId)),
            item => item.Id, item => item.Note, ct);
        await AddAsync(items, "design.ifcReleaseItems", DeletionImpactActions.Delete,
            db.IfcReleaseItems.Where(item => ifcReleaseIds.Contains(item.IfcReleaseId)),
            item => item.Id, item => item.ShopDrawing.DrawingCode, ct);
        await AddAsync(items, "design.ifcRecipients", DeletionImpactActions.Delete,
            db.IfcReleaseRecipients.Where(item => ifcReleaseIds.Contains(item.IfcReleaseId)),
            item => item.Id, item => item.Name, ct);
        await AddAsync(items, "design.ifcReleaseDecisions", DeletionImpactActions.Delete,
            db.IfcReleaseDecisions.Where(item => ifcReleaseIds.Contains(item.IfcReleaseId)),
            item => item.Id, item => item.Action, ct);
        // A task's link to a drawing of these dossiers goes with the drawing; the task itself stays.
        await AddAsync(items, "design.taskDrawings", DeletionImpactActions.Delete,
            db.ConstructionTaskDrawings.Where(item => ifcReleaseIds.Contains(item.IfcReleaseItem.IfcReleaseId)),
            item => item.Id, item => item.IfcReleaseItem.ShopDrawing.DrawingCode, ct);
        await AddAsync(items, "design.scheduleTaskDependencies", DeletionImpactActions.Delete,
            db.DesignScheduleTaskDependencies.Where(item => scheduleTaskIds.Contains(item.TaskId) ||
                scheduleTaskIds.Contains(item.PredecessorTaskId)),
            item => item.Id, item => item.Task.Name, ct);
        var reviewIds = db.DesignReviews.Where(item => projectIds.Contains(item.DesignProjectId)).Select(item => item.Id);
        var approvalEmails = db.ApprovalEmails.Where(email =>
            email.RefEntityType == DesignTaskEmails.RefType && scheduleTaskIds.Contains(email.RefEntityId) ||
            email.RefEntityType == IfcReleaseEmails.RefType && ifcReleaseIds.Contains(email.RefEntityId) ||
            email.RefEntityType == DesignReviewEmails.RefType && reviewIds.Contains(email.RefEntityId));
        await AddAsync(items, "design.approvalEmails", DeletionImpactActions.Delete,
            approvalEmails.Where(email => email.Status != ApprovalEmail.Pending && email.Status != ApprovalEmail.Sending),
            email => email.Id, email => NoExample, ct);
        await AddAsync(items, "design.approvalEmailsPending", DeletionImpactActions.Block,
            approvalEmails.Where(email => email.Status == ApprovalEmail.Pending || email.Status == ApprovalEmail.Sending),
            email => email.Id, email => NoExample, ct);

        await AddTranslationsAsync(items, db, EntityTypes.DesignProject,
            db.DesignProjects.Where(item => projectIds.Contains(item.Id)).Select(item => item.Id), ct);
        await AddTranslationsAsync(items, db, EntityTypes.ConceptOption, conceptOptionIds, ct);
        await AddTranslationsAsync(items, db, EntityTypes.BasicDesignDoc, basicDocumentIds, ct);
        await AddTranslationsAsync(items, db, EntityTypes.ShopDrawing, shopDrawingIds, ct);
        await AddTranslationsAsync(items, db, EntityTypes.DrawingRevision,
            db.DrawingRevisions.Where(item =>
                item.TargetType == DrawingRevisionTargetType.BasicDesignDoc && basicDocumentIds.Contains(item.TargetId) ||
                item.TargetType == DrawingRevisionTargetType.ShopDrawing && shopDrawingIds.Contains(item.TargetId))
                .Select(item => item.Id), ct);
        await AddTranslationsAsync(items, db, EntityTypes.IfcRelease, ifcReleaseIds, ct);
    }

    internal static async Task<IReadOnlyList<ManagedFileReference>> GetDesignManagedFileReferencesAsync(
        AppDbContext db,
        IReadOnlyCollection<int> projectIds,
        CancellationToken ct)
    {
        var references = new List<ManagedFileReference>();

        var basicDocuments = await db.BasicDesignDocs.AsNoTracking()
            .Where(item => projectIds.Contains(item.DesignProjectId) && item.FilePath != null)
            .Select(item => new { item.Id, item.DesignProjectId, item.DocumentCode, item.Title, item.FilePath })
            .ToListAsync(ct);
        references.AddRange(basicDocuments.Select(item => new ManagedFileReference(
            item.DesignProjectId, ProjectDocumentSourceModule.Design, nameof(BasicDesignDoc),
            "file", item.Id, item.FilePath!, $"{item.DocumentCode} · {item.Title}")));

        var shopDrawings = await db.ShopDrawings.AsNoTracking()
            .Where(item => projectIds.Contains(item.DesignProjectId) && item.FilePath != null)
            .Select(item => new { item.Id, item.DesignProjectId, item.DrawingCode, item.Title, item.FilePath })
            .ToListAsync(ct);
        references.AddRange(shopDrawings.Select(item => new ManagedFileReference(
            item.DesignProjectId, ProjectDocumentSourceModule.Design, nameof(ShopDrawing),
            "file", item.Id, item.FilePath!, $"{item.DrawingCode} · {item.Title}")));

        return references;
    }

    /// <summary>
    /// Files of a Project's acceptance, as-built and handover records (Q-16): they belong to the Project, so only
    /// deleting the Project removes them; deleting a source dossier leaves them.
    /// </summary>
    internal static async Task<IReadOnlyList<ManagedFileReference>> GetCompletionFileReferencesAsync(
        AppDbContext db,
        int operationalProjectId,
        CancellationToken ct)
    {
        var references = new List<ManagedFileReference>();
        var acceptances = await db.AcceptanceRecords.AsNoTracking()
            .Where(item => item.OperationalProjectId == operationalProjectId && item.Documents != null)
            .Select(item => new { item.Id, item.Title, item.Documents })
            .ToListAsync(ct);
        foreach (var acceptance in acceptances)
            foreach (var path in DeserializeManagedPaths(acceptance.Documents,
                         "/files/business-documents/acceptance/"))
                references.Add(new ManagedFileReference(operationalProjectId,
                    ProjectDocumentSourceModule.Acceptance, nameof(AcceptanceRecord), "documents",
                    acceptance.Id, path, acceptance.Title));

        var asBuiltDocuments = await db.AsBuiltDocuments.AsNoTracking()
            .Where(item => item.OperationalProjectId == operationalProjectId && item.FileUrl != null &&
                item.FileUrl.StartsWith("/files/business-documents/as-built/"))
            .Select(item => new { item.Id, item.Title, item.FileUrl })
            .ToListAsync(ct);
        references.AddRange(asBuiltDocuments.Select(item => new ManagedFileReference(
            operationalProjectId, ProjectDocumentSourceModule.Acceptance, nameof(AsBuiltDocument),
            "file", item.Id, item.FileUrl!, item.Title)));

        var handovers = await db.HandoverRecords.AsNoTracking()
            .Where(item => item.OperationalProjectId == operationalProjectId && item.Documents != null)
            .Select(item => new { item.Id, item.Title, item.Documents })
            .ToListAsync(ct);
        foreach (var handover in handovers)
            foreach (var path in DeserializeManagedPaths(handover.Documents,
                         "/files/business-documents/handover/"))
                references.Add(new ManagedFileReference(operationalProjectId,
                    ProjectDocumentSourceModule.Handover, nameof(HandoverRecord), "documents",
                    handover.Id, path, handover.Title));

        var complaintFiles = await db.ProjectComplaintFiles.AsNoTracking()
            .Where(item => item.Complaint.OperationalProjectId == operationalProjectId &&
                item.Path.StartsWith("/files/business-documents/complaints/"))
            .Select(item => new { item.ComplaintId, item.Path, item.OriginalFileName })
            .ToListAsync(ct);
        // The PDF copies of locked records go with the Project, whatever record type they copy.
        var lockedPdfs = await db.ProjectDocuments.AsNoTracking()
            .Where(item => item.OperationalProjectId == operationalProjectId && item.SourceSlot == LockedRecordPdfs.Slot)
            .Select(item => new
            {
                item.SourceModule,
                item.SourceEntityType,
                item.SourceRecordId,
                item.LocalPath,
                item.OriginalFileName,
            })
            .ToListAsync(ct);
        references.AddRange(lockedPdfs.Select(item => new ManagedFileReference(
            operationalProjectId, item.SourceModule, item.SourceEntityType!, LockedRecordPdfs.Slot,
            checked((int)item.SourceRecordId!.Value), item.LocalPath, item.OriginalFileName)));
        references.AddRange(complaintFiles.Select(item => new ManagedFileReference(
            operationalProjectId, ProjectDocumentSourceModule.Complaint, nameof(ProjectComplaint),
            ProjectComplaintService.DocumentSlot, item.ComplaintId, item.Path, item.OriginalFileName)));
        return references;
    }

    internal static string ManagedFileKey(
        int projectId,
        ProjectDocumentSourceModule sourceModule,
        string sourceEntityType,
        string sourceSlot,
        long sourceRecordId,
        string localPath) =>
        $"{projectId}:{sourceModule}:{sourceEntityType}:{sourceSlot}:{sourceRecordId}:{localPath.Trim()}";

    private static IEnumerable<string> DeserializeManagedPaths(string? json, string prefix)
    {
        if (string.IsNullOrWhiteSpace(json)) yield break;
        List<string>? paths;
        try { paths = System.Text.Json.JsonSerializer.Deserialize<List<string>>(json); }
        catch (System.Text.Json.JsonException) { yield break; }
        if (paths is null) yield break;
        foreach (var path in paths.Select(value => value?.Trim()).Where(value => !string.IsNullOrWhiteSpace(value)))
            if (path!.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) yield return path;
    }

    public static async Task<DeletionImpactResponse?> ForOperationalProjectAsync(
        AppDbContext db, int projectId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking()
            .Where(item => item.Id == projectId)
            .Select(item => new { item.Id, item.Code, item.Name })
            .SingleOrDefaultAsync(ct);
        if (project is null) return null;

        var items = new List<PlanItem>();
        var designProjectIds = await db.DesignProjects.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId)
            .Select(item => item.Id)
            .ToListAsync(ct);
        await AddDriveAccessAsync(items, "operations.driveAccess",
            db.ProjectDriveAccessGrants.Where(item => item.OperationalProjectId == projectId), ct);
        await AddAsync(items, "operations.designProjects", DeletionImpactActions.Delete,
            db.DesignProjects.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.ProjectCode, ct);
        await AddDesignDependenciesAsync(db, designProjectIds, items, ct);
        // Q-16: the Project's construction work goes with it, with or without a source dossier.
        var constructionTaskIds = db.ConstructionTasks.Where(item => item.OperationalProjectId == projectId)
            .Select(item => item.Id);
        await AddAsync(items, "design.constructionTasks", DeletionImpactActions.Delete,
            db.ConstructionTasks.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Name, ct);
        // Look-ahead plans belong to the Project and hold no files, so they go with it (FR-058).
        await AddAsync(items, "operations.rollingPlans", DeletionImpactActions.Delete,
            db.RollingPlans.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.WeekStart.Day.ToString() + "/" + item.WeekStart.Month.ToString() + "/" + item.WeekStart.Year.ToString(), ct);
        await AddAsync(items, "design.taskDependencies", DeletionImpactActions.Delete,
            db.ConstructionTaskDependencies.Where(item => constructionTaskIds.Contains(item.TaskId) ||
                constructionTaskIds.Contains(item.PredecessorTaskId)),
            item => item.Id, item => item.Task.Name, ct);
        await AddAsync(items, "design.siteDiaries", DeletionImpactActions.Delete,
            db.SiteDiaries.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.WorkPerformed, ct);
        await AddAsync(items, "design.punchItems", DeletionImpactActions.Delete,
            db.PunchItems.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Title, ct);
        await AddAsync(items, "construction.punchEvidence", DeletionImpactActions.Delete,
            db.PunchEvidence.Where(item => item.PunchItem.OperationalProjectId == projectId), item => item.Id,
            item => item.PunchItem.PunchCode, ct);
        await AddAsync(items, "construction.punchPins", DeletionImpactActions.Delete,
            db.PunchPins.Where(item => item.PunchItem.OperationalProjectId == projectId), item => item.Id,
            item => item.PunchItem.PunchCode, ct);
        await AddTranslationsAsync(items, db, EntityTypes.ConstructionTask, constructionTaskIds, ct);
        await AddTranslationsAsync(items, db, EntityTypes.SiteDiary,
            db.SiteDiaries.Where(item => item.OperationalProjectId == projectId).Select(item => item.Id), ct);
        await AddTranslationsAsync(items, db, EntityTypes.PunchItem,
            db.PunchItems.Where(item => item.OperationalProjectId == projectId).Select(item => item.Id), ct);
        var handoverRecordIds = db.HandoverRecords.Where(item => item.OperationalProjectId == projectId)
            .Select(item => item.Id);
        await AddAsync(items, "design.acceptanceRecords", DeletionImpactActions.Delete,
            db.AcceptanceRecords.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Title, ct);
        await AddAsync(items, "design.asBuiltDocuments", DeletionImpactActions.Delete,
            db.AsBuiltDocuments.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Title, ct);
        await AddAsync(items, "design.handoverRecords", DeletionImpactActions.Delete,
            db.HandoverRecords.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Title, ct);
        await AddAsync(items, "design.handoverHistory", DeletionImpactActions.Delete,
            db.HandoverStatusHistory.Where(item => handoverRecordIds.Contains(item.HandoverRecordId)),
            item => item.Id, item => item.Note!, ct);
        await AddTranslationsAsync(items, db, EntityTypes.AcceptanceRecord,
            db.AcceptanceRecords.Where(item => item.OperationalProjectId == projectId).Select(item => item.Id), ct);
        await AddTranslationsAsync(items, db, EntityTypes.AsBuiltDocument,
            db.AsBuiltDocuments.Where(item => item.OperationalProjectId == projectId).Select(item => item.Id), ct);
        await AddTranslationsAsync(items, db, EntityTypes.HandoverRecord, handoverRecordIds, ct);
        // Each survey is listed once: active ones and Gate 1 evidence block, the other archived ones are deleted
        // with the project (002-crm-sales FR-052).
        var surveys = db.Surveys.Where(item => item.OperationalProjectId == projectId);
        var gateOpportunityIds = db.OpportunityAssessments
            .Where(item => item.Status == OpportunityAssessmentStatus.Approved).Select(item => item.OpportunityId);
        var gateSurveys = surveys.Where(item => item.ArchivedAt != null && item.Status == SurveyStatus.Completed &&
            item.LinkedOpportunityId != null && gateOpportunityIds.Contains(item.LinkedOpportunityId.Value));
        await AddAsync(items, "operations.activeSurveys", DeletionImpactActions.Block,
            surveys.Where(item => item.ArchivedAt == null), item => item.Id, item => item.Code, ct);
        await AddAsync(items, "operations.gateEvidenceSurveys", DeletionImpactActions.Block,
            gateSurveys, item => item.Id, item => item.Code, ct);
        await AddAsync(items, "operations.surveys", DeletionImpactActions.Delete,
            surveys.Where(item => item.ArchivedAt != null && !gateSurveys.Any(gate => gate.Id == item.Id)),
            item => item.Id, item => item.Code, ct);
        await AddAsync(items, "operations.surveyChecklistResults", DeletionImpactActions.Delete,
            db.SurveyChecklistResults.Where(item => item.Survey.OperationalProjectId == projectId), item => item.Id,
            item => item.TemplateTitle, ct);
        await AddAsync(items, "operations.surveySiteConditions", DeletionImpactActions.Delete,
            db.SurveySiteConditions.Where(item => item.Survey.OperationalProjectId == projectId), item => item.Id,
            item => item.Code, ct);
        await AddAsync(items, "operations.teamMembers", DeletionImpactActions.Delete,
            db.OperationalProjectMembers.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Position, ct);
        await AddAsync(items, "operations.teamRoles", DeletionImpactActions.Delete,
            db.OperationalProjectMemberRoles.Where(item => item.Member.OperationalProjectId == projectId), item => item.Id,
            item => item.Source, ct);
        await AddAsync(items, "operations.assignments", DeletionImpactActions.Delete,
            db.OperationalProjectAssignments.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Title, ct);
        await AddAsync(items, "operations.assignmentAttachments", DeletionImpactActions.Delete,
            db.OperationalProjectAssignmentAttachments.Where(item => item.Assignment.OperationalProjectId == projectId),
            item => item.Id, item => item.OriginalFileName, ct);
        await AddAsync(items, "operations.teamHistory", DeletionImpactActions.Delete,
            db.OperationalProjectTeamHistory.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Action, ct);
        await AddAsync(items, "operations.projectScheduleRevisions", DeletionImpactActions.Delete,
            db.ProjectScheduleRevisions.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => $"v{item.Version}", ct);
        await AddAsync(items, "operations.projectScheduleItems", DeletionImpactActions.Delete,
            db.ProjectScheduleItems.Where(item => item.Revision.OperationalProjectId == projectId), item => item.Id,
            item => item.WbsCode, ct);
        await AddAsync(items, "operations.projectScheduleNodes", DeletionImpactActions.Delete,
            db.ProjectScheduleNodes.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Id.ToString(), ct);
        await AddAsync(items, "operations.projectScheduleOverruns", DeletionImpactActions.Delete,
            db.ProjectScheduleOverruns.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.WbsCode, ct);
        await AddAsync(items, "operations.workPackages", DeletionImpactActions.Delete,
            db.DepartmentWorkPackages.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Code, ct);
        await AddWorkPackageReferencesAsync(items, db, db.DepartmentWorkPackages
            .Where(item => item.OperationalProjectId == projectId).Select(item => item.Id), ct);
        await AddAsync(items, "operations.legalPermitExemptions", DeletionImpactActions.Delete,
            db.PermitExemptions.Where(item => item.PermitChecklistItem.OperationalProjectId == projectId), item => item.Id,
            item => item.PermitChecklistItem.PermitTypeCode, ct);
        await AddAsync(items, "operations.legalPermits", DeletionImpactActions.Delete,
            db.PermitChecklistItems.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.PermitTypeCode, ct);
        await AddAsync(items, "operations.legalActivations", DeletionImpactActions.Delete,
            db.ContractLegalActivations.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Contract.ContractNumber, ct);
        await AddAsync(items, "construction.hseFines", DeletionImpactActions.Block,
            db.HseFines.Where(x => x.HseViolation.OperationalProjectId == projectId || x.Contract.OperationalProjectId == projectId),
            x => x.Id, x => x.HseViolation.Code, ct);
        await AddAsync(items, "operations.hseViolations", DeletionImpactActions.Delete,
            db.HseViolations.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Code, ct);
        await AddAsync(items, "construction.hseEvidence", DeletionImpactActions.Delete,
            db.HseViolationEvidences.Where(item => item.HseViolation.OperationalProjectId == projectId), item => item.Id,
            item => item.HseViolation.Code, ct);
        await AddAsync(items, "operations.hseViolationEvents", DeletionImpactActions.Delete,
            db.HseViolationEvents.Where(item => item.HseViolation.OperationalProjectId == projectId), item => item.Id,
            item => item.Type.ToString(), ct);
        await AddAsync(items, "construction.hseDeclarations", DeletionImpactActions.Delete,
            db.HseIncidentDeclarations.Where(item => item.HseViolation.OperationalProjectId == projectId), item => item.Id,
            item => item.HseViolation.Code, ct);
        await AddAsync(items, "operations.rfqs", DeletionImpactActions.Delete,
            db.Rfqs.Where(item => item.OperationalProjectId == projectId), item => item.Id, item => item.Code, ct);
        await AddAsync(items, "operations.materialAlerts", DeletionImpactActions.Delete,
            db.MaterialAlerts.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Code, ct);
        await AddAsync(items, "operations.procurementDraftBoqs", DeletionImpactActions.Delete,
            db.ProjectBoqRevisions.Where(item => item.OperationalProjectId == projectId &&
                item.Status != ProjectBoqRevisionStatus.Approved), item => item.Id,
            item => $"BOQ-{item.RevisionNumber}", ct);
        await AddAsync(items, "operations.procurementApprovedBoqs", DeletionImpactActions.Delete,
            db.ProjectBoqRevisions.Where(item => item.OperationalProjectId == projectId &&
                item.Status == ProjectBoqRevisionStatus.Approved), item => item.Id,
            item => $"BOQ-{item.RevisionNumber}", ct);
        await AddAsync(items, "operations.boqForecasts", DeletionImpactActions.Delete,
            db.ProjectBoqForecasts.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.ItemCode, ct);
        await AddAsync(items, "operations.qaQcDossiers", DeletionImpactActions.Delete,
            db.QaQcDossiers.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Code, ct);
        await AddAsync(items, "operations.requiredQaQcTemplates", DeletionImpactActions.Delete,
            db.ProjectRequiredQaQcTemplates.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.TemplateCode, ct);
        await AddAsync(items, "operations.rfis", DeletionImpactActions.Delete,
            db.Rfis.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Subject, ct);
        await AddAsync(items, "operations.quantityPlans", DeletionImpactActions.Delete,
            db.ConstructionQuantityPlans.Where(x => x.OperationalProjectId == projectId), x => x.Id, x => "v" + x.Version, ct);
        await AddAsync(items, "operations.qsBatches", DeletionImpactActions.Delete,
            db.ConstructionQsBatches.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Code, ct);
        await AddAsync(items, "operations.variationOrders", DeletionImpactActions.Delete,
            db.VariationOrders.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Title, ct);
        await AddAsync(items, "operations.procurementContractLines", DeletionImpactActions.Delete,
            db.ContractLines.Where(item => item.ProjectBoqLine.ProjectBoqRevision.OperationalProjectId == projectId), item => item.Id,
            item => item.ProjectBoqLine.ItemCode, ct);
        await AddApprovalEmailsAsync(items, "operations.scheduleEmails", ScheduleApprovalEmails(db, projectId), ct,
            "operations.scheduleEmailsInFlight");
        await AddAsync(items, "operations.preparationChanges", DeletionImpactActions.Delete,
            db.ConstructionPreparationChanges.Where(x => x.OperationalProjectId == projectId),
            x => x.Id, x => x.Reason, ct);
        await AddAsync(items, "operations.cmScheduleBaselines", DeletionImpactActions.Delete,
            db.CmScheduleBaselines.Where(x => x.OperationalProjectId == projectId), x => x.Id, x => x.Version.ToString(), ct);
        await AddAsync(items, "operations.scheduleExtensionRequests", DeletionImpactActions.Delete,
            db.ScheduleExtensionRequests.Where(x => x.OperationalProjectId == projectId), x => x.Id, x => x.Number.ToString(), ct);
        await AddAsync(items, "operations.projectComplaints", DeletionImpactActions.Delete,
            db.ProjectComplaints.Where(x => x.OperationalProjectId == projectId), x => x.Id, x => x.Number.ToString(), ct);
        await AddAsync(items, "operations.meetingMinutes", DeletionImpactActions.Delete,
            db.ProjectMeetingMinutes.Where(x => x.OperationalProjectId == projectId), x => x.Id, x => x.Title, ct);
        await AddAsync(items, "operations.projectClosureGates", DeletionImpactActions.Delete,
            db.ProjectClosureGates.Where(x => x.OperationalProjectId == projectId), x => x.Id, x => x.Gate.ToString(), ct);
        // Equipment belongs to the company, not the Project: it goes back to the warehouse, its finished moves stay and its waiting moves are cancelled.
        await AddAsync(items, "operations.equipment", DeletionImpactActions.Unlink,
            db.Equipment.Where(x => x.CurrentProjectId == projectId), x => x.Id, x => x.Code, ct);
        await AddAsync(items, "operations.equipmentTransfers", DeletionImpactActions.Unlink,
            db.EquipmentTransfers.Where(x => (x.FromProjectId == projectId || x.ToProjectId == projectId) &&
                x.Status != EquipmentTransferStatus.Pending), x => x.Id, x => x.Equipment.Code, ct);
        await AddAsync(items, "operations.equipmentTransfersCancelled", DeletionImpactActions.Unlink,
            db.EquipmentTransfers.Where(x => (x.FromProjectId == projectId || x.ToProjectId == projectId) &&
                x.Status == EquipmentTransferStatus.Pending), x => x.Id, x => x.Equipment.Code, ct);
        await AddAsync(items, "operations.cmProgressSnapshots", DeletionImpactActions.Delete,
            db.CmProgressSnapshots.Where(x => x.OperationalProjectId == projectId), x => x.Id, x => x.AsOfDate.ToString(), ct);
        await AddAsync(items, "operations.projectScheduleProgressSnapshots", DeletionImpactActions.Delete,
            db.ProjectScheduleProgressSnapshots.Where(x => x.OperationalProjectId == projectId), x => x.Id, x => x.AsOfDate.ToString(), ct);
        await AddAsync(items, "operations.constructionResources", DeletionImpactActions.Delete,
            db.ConstructionResourceRequests.Where(item => item.OperationalProjectId == projectId),
            item => item.Id, item => item.Code, ct);
        await AddAsync(items, "construction.resourceLines", DeletionImpactActions.Delete,
            db.ConstructionResourceRequestLines.Where(item => item.Request.OperationalProjectId == projectId),
            item => item.Id, item => item.Request.Code, ct);
        await AddAsync(items, "operations.siteSubmittals", DeletionImpactActions.Delete,
            db.SiteSubmittals.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.WorkItem, ct);
        await AddAsync(items, "operations.materialSamples", DeletionImpactActions.Delete,
            db.MaterialSamples.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => MaterialSampleService.Code(item.Number), ct);
        await AddAsync(items, "operations.procurementOpenRequests", DeletionImpactActions.Delete,
            db.MaterialRequests.Where(item => item.OperationalProjectId == projectId &&
                (item.Status == MaterialRequestStatus.Draft || item.Status == MaterialRequestStatus.Rejected ||
                 item.Status == MaterialRequestStatus.Cancelled)), item => item.Id, item => item.Code, ct);
        await AddAsync(items, "operations.procurementCommittedRequests", DeletionImpactActions.Delete,
            db.MaterialRequests.Where(item => item.OperationalProjectId == projectId &&
                item.Status != MaterialRequestStatus.Draft && item.Status != MaterialRequestStatus.Rejected &&
                item.Status != MaterialRequestStatus.Cancelled), item => item.Id, item => item.Code, ct);
        await AddApprovalEmailsAsync(items, "operations.approvalEmails", ProjectApprovalEmails(db, projectId), ct);
        await AddAsync(items, "operations.procurementDraftReceipts", DeletionImpactActions.Delete,
            db.WarehouseReceipts.Where(item => item.OperationalProjectId == projectId &&
                item.Status == WarehouseLedgerStatus.Draft), item => item.Id, item => item.Code, ct);
        await AddAsync(items, "operations.procurementPostedReceipts", DeletionImpactActions.Block,
            db.WarehouseReceipts.Where(item => item.Status != WarehouseLedgerStatus.Draft &&
                (item.OperationalProjectId == projectId || item.Lines.Any(line =>
                    line.MaterialRequestLine.MaterialRequest.OperationalProjectId == projectId ||
                    line.MaterialRequestLine.ProjectBoqLine.ProjectBoqRevision.OperationalProjectId == projectId ||
                    line.ContractLine != null &&
                    line.ContractLine.ProjectBoqLine.ProjectBoqRevision.OperationalProjectId == projectId))),
            item => item.Id, item => item.Code, ct);
        // Draft receipts and issues of other projects keep their header but lose the lines that draw on this project.
        await AddAsync(items, "operations.otherDraftReceiptLines", DeletionImpactActions.Delete,
            db.WarehouseReceiptLines.Where(line => line.WarehouseReceipt.OperationalProjectId != projectId &&
                line.WarehouseReceipt.Status == WarehouseLedgerStatus.Draft &&
                (line.MaterialRequestLine.MaterialRequest.OperationalProjectId == projectId ||
                 line.MaterialRequestLine.ProjectBoqLine.ProjectBoqRevision.OperationalProjectId == projectId ||
                 line.ContractLine != null &&
                 line.ContractLine.ProjectBoqLine.ProjectBoqRevision.OperationalProjectId == projectId)),
            line => line.Id, line => line.WarehouseReceipt.Code, ct);
        await AddAsync(items, "operations.otherDraftIssueLines", DeletionImpactActions.Delete,
            db.WarehouseIssueLines.Where(line => line.WarehouseIssue.OperationalProjectId != projectId &&
                line.WarehouseIssue.Status == WarehouseLedgerStatus.Draft &&
                line.ProjectBoqLine.ProjectBoqRevision.OperationalProjectId == projectId),
            line => line.Id, line => line.WarehouseIssue.Code, ct);
        await AddAsync(items, "operations.procurementDraftIssues", DeletionImpactActions.Delete,
            db.WarehouseIssues.Where(item => item.OperationalProjectId == projectId &&
                item.Status == WarehouseLedgerStatus.Draft), item => item.Id, item => item.Code, ct);
        await AddAsync(items, "operations.procurementPostedIssues", DeletionImpactActions.Block,
            db.WarehouseIssues.Where(item => item.Status != WarehouseLedgerStatus.Draft &&
                (item.OperationalProjectId == projectId || item.Lines.Any(line =>
                    line.ProjectBoqLine.ProjectBoqRevision.OperationalProjectId == projectId))),
            item => item.Id, item => item.Code, ct);
        await AddAsync(items, "operations.procurementDraftRatings", DeletionImpactActions.Delete,
            db.VendorRatings.Where(item => item.OperationalProjectId == projectId &&
                (item.Status == VendorRatingStatus.Draft || item.Status == VendorRatingStatus.Rejected)), item => item.Id,
            item => item.Contract.ContractNumber, ct);
        await AddAsync(items, "operations.procurementApprovedRatings", DeletionImpactActions.Delete,
            db.VendorRatings.Where(item => item.OperationalProjectId == projectId &&
                item.Status != VendorRatingStatus.Draft && item.Status != VendorRatingStatus.Rejected), item => item.Id,
            item => item.Contract.ContractNumber, ct);
        await AddAsync(items, "operations.financeOpenPayments", DeletionImpactActions.Unlink,
            db.PaymentRequests.Where(item => item.Contract.OperationalProjectId == projectId &&
                item.Status != PaymentRequestStatus.Approved && item.Status != PaymentRequestStatus.Paid &&
                item.Status != PaymentRequestStatus.Reversed), item => item.Id,
            item => item.Code, ct);
        await AddAsync(items, "operations.financePaymentDocuments", DeletionImpactActions.Block,
            db.ProjectDocuments.Where(item => item.OperationalProjectId == projectId && item.DeletedAt == null &&
                item.SourceEntityType == nameof(PaymentRequestAttachment) &&
                db.PaymentRequests.Any(payment => payment.Id == item.SourceRecordId)), item => item.Id,
            item => item.OriginalFileName, ct);
        await AddAsync(items, "operations.financeCommittedPayments", DeletionImpactActions.Block,
            db.PaymentRequests.Where(item => (item.Contract.OperationalProjectId == projectId ||
                    item.ConstructionQsBatch != null && item.ConstructionQsBatch.OperationalProjectId == projectId) &&
                (item.Status == PaymentRequestStatus.Approved || item.Status == PaymentRequestStatus.Paid ||
                 item.Status == PaymentRequestStatus.Reversed)), item => item.Id,
            item => item.Code, ct);
        await AddAsync(items, "operations.financeReceipts", DeletionImpactActions.Block,
            db.ContractReceipts.Where(item => item.Milestone.Contract.OperationalProjectId == projectId), item => item.Id,
            item => item.Reference, ct);
        await AddAsync(items, "operations.financeCashOpening", DeletionImpactActions.Block,
            db.ProjectCashOpenings.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Note, ct);
        await AddAsync(items, "operations.financeDraftCorrections", DeletionImpactActions.Delete,
            db.AccountingCorrections.Where(item => item.OperationalProjectId == projectId &&
                (item.Status == AccountingCorrectionStatus.Draft || item.Status == AccountingCorrectionStatus.Submitted ||
                 item.Status == AccountingCorrectionStatus.Rejected)), item => item.Id, item => item.Code, ct);
        await AddAsync(items, "operations.financePostedCorrections", DeletionImpactActions.Block,
            db.AccountingCorrections.Where(item => item.OperationalProjectId == projectId &&
                (item.Status == AccountingCorrectionStatus.Approved || item.Status == AccountingCorrectionStatus.Reversed)),
            item => item.Id, item => item.Code, ct);
        await AddAsync(items, "operations.opportunities", DeletionImpactActions.Unlink,
            db.Opportunities.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Name, ct);
        await AddAsync(items, "operations.quotes", DeletionImpactActions.Unlink,
            db.Quotes.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Code, ct);
        await AddAsync(items, "operations.contracts", DeletionImpactActions.Unlink,
            db.Contracts.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.ContractNumber, ct);
        await AddAsync(items, "operations.pendingDocuments", DeletionImpactActions.Block,
            db.ProjectDocuments.Where(item => item.OperationalProjectId == projectId &&
                item.SyncStatus != ProjectDocumentSyncStatus.Deleted), item => item.Id,
            item => item.OriginalFileName, ct);
        await AddAsync(items, "operations.driveFolders", DeletionImpactActions.Unlink,
            db.ProjectDriveFolders.Where(item => item.OperationalProjectId == projectId), item => item.Id,
            item => item.Category.ToString(), ct);
        await AddAsync(items, "operations.surveyMedia", DeletionImpactActions.Delete,
            db.SurveyMedia.Where(item => item.Survey.OperationalProjectId == projectId), item => item.Id,
            item => item.OriginalFileName, ct);
        var surveyFolders = await db.Surveys.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId && item.DriveFolderId != null)
            .Select(item => new { item.Id, item.DriveFolderId })
            .ToListAsync(ct);
        AddRaw(items, "operations.surveyDriveFolders", DeletionImpactActions.Block,
            surveyFolders.Select(item => $"{item.Id}:{item.DriveFolderId}"),
            surveyFolders.Select(item => item.DriveFolderId!));
        await AddTranslationsAsync(items, db, EntityTypes.Survey,
            db.Surveys.Where(item => item.OperationalProjectId == projectId).Select(item => item.Id), ct,
            "operations.translations");
        await AddTranslationsAsync(items, db, EntityTypes.OperationalProject,
            db.OperationalProjects.Where(item => item.Id == projectId).Select(item => item.Id), ct,
            "operations.translations");

        return Build("OperationalProject", project.Id, $"{project.Code} · {project.Name}",
            project.Code, items);
    }

    /// <summary>Lists the evidence and translations owned by an archived diary.</summary>
    public static async Task<DeletionImpactResponse> ForSiteDiaryAsync(AppDbContext db, SiteDiary diary,
        IGoogleDriveSettingsStore? driveSettings, CancellationToken ct)
    {
        var items = new List<PlanItem>();
        var photos = await db.SiteDiaryPhotos.AsNoTracking().Where(x => x.SiteDiaryId == diary.Id)
            .Select(x => new { x.Id, x.ProjectDocument.OriginalFileName }).ToListAsync(ct);
        AddRaw(items, "siteDiary.photos", DeletionImpactActions.Delete,
            photos.Select(x => x.Id.ToString()), photos.Select(x => x.OriginalFileName));
        var files = await LockedRecordPdfs.PathsAsync(db, nameof(SiteDiary), diary.Id, ct);
        await AddRecordFilesAsync(items, db, files, ct);
        await AddConstructionDocumentsAsync(items, db, nameof(SiteDiary), diary.Id, files, driveSettings, ct);
        await AddTranslationsAsync(items, db, EntityTypes.SiteDiary,
            db.SiteDiaries.Where(x => x.Id == diary.Id).Select(x => x.Id), ct, "construction.diary.translations");
        var code = $"{diary.OperationalProject.Code} {diary.DiaryDate:yyyy-MM-dd}";
        var impact = Build("construction.siteDiary", diary.Id, code, code, items);
        // A restore and a new archive make an open preview stale.
        impact.PlanToken = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{impact.PlanToken}:{diary.ArchivedAt?.Ticks}:{diary.Status}"))).ToLowerInvariant();
        return impact;
    }

    /// <summary>Purge of an acceptance, as-built or handover record: its files, translations and status history go with it.</summary>
    public static async Task<DeletionImpactResponse> ForConstructionRecordAsync(AppDbContext db, string resourceType,
        string entityType, int id, string code, IReadOnlyList<string> files, int historyRows,
        IGoogleDriveSettingsStore? driveSettings, CancellationToken ct)
    {
        var items = new List<PlanItem>();
        // An external link leaves with the record; only files on the server are deleted.
        var stored = files.Where(x => x.StartsWith("/files/", StringComparison.OrdinalIgnoreCase)).ToList();
        await AddRecordFilesAsync(items, db, stored, ct);
        await AddConstructionDocumentsAsync(items, db, entityType, id, stored, driveSettings, ct);
        AddRaw(items, "construction.record.history", DeletionImpactActions.Delete,
            Enumerable.Range(1, historyRows).Select(x => x.ToString()), []);
        await AddAsync(items, "design.translations", DeletionImpactActions.Delete,
            db.EntityTranslations.Where(x => x.EntityType == entityType && x.EntityId == id),
            x => x.Id, x => x.FieldName, ct);
        return Build(resourceType, id, code, code, items);
    }

    /// <summary>The PDF copies of a locked record go with its permanent deletion (008-documents-drive FR-021).</summary>
    internal static async Task AddLockedPdfsAsync(List<PlanItem> items, AppDbContext db, string entityType, int id,
        IGoogleDriveSettingsStore? driveSettings, CancellationToken ct)
    {
        var files = await LockedRecordPdfs.PathsAsync(db, entityType, id, ct);
        await AddRecordFilesAsync(items, db, files, ct);
        await AddConstructionDocumentsAsync(items, db, entityType, id, files, driveSettings, ct);
    }

    // Server files are named by GUID; a person confirms the deletion by the name the document list shows.
    private static async Task AddRecordFilesAsync(List<PlanItem> items, AppDbContext db, List<string> files,
        CancellationToken ct)
    {
        var names = (await db.ProjectDocuments.AsNoTracking().Where(x => files.Contains(x.LocalPath))
                .Select(x => new { x.LocalPath, x.OriginalFileName }).ToListAsync(ct))
            .GroupBy(x => x.LocalPath).ToDictionary(x => x.Key, x => x.First().OriginalFileName);
        AddRaw(items, "construction.record.files", DeletionImpactActions.Delete, files,
            files.Select(x => names.GetValueOrDefault(x) ?? Path.GetFileName(x)));
    }

    private static async Task AddConstructionDocumentsAsync(List<PlanItem> items, AppDbContext db,
        string entityType, int id, List<string> files, IGoogleDriveSettingsStore? driveSettings, CancellationToken ct)
    {
        var documents = await db.ProjectDocuments.AsNoTracking()
            .Where(x => x.SourceEntityType == entityType && x.SourceRecordId == id && files.Contains(x.LocalPath) &&
                x.SyncStatus != ProjectDocumentSyncStatus.Deleted)
            .OrderBy(x => x.Id).ToListAsync(ct);
        if (documents.Count == 0) return;
        var deleteDrive = driveSettings is not null &&
            (await driveSettings.GetRuntimeAsync(ct)).DeleteDriveFilesOnWebDelete;
        foreach (var document in documents)
        {
            var blocked = document.SyncStatus == ProjectDocumentSyncStatus.Processing ||
                await ProjectDocumentService.IsDeletionEvidenceAsync(db, document.OperationalProjectId, document.Id, ct);
            if (blocked)
                AddRaw(items, "construction.record.fileBlockers", DeletionImpactActions.Block,
                    [$"{document.Id}:{document.SyncStatus}"], [document.OriginalFileName]);
            else if (!string.IsNullOrWhiteSpace(document.DriveFileId) &&
                     document.SyncStatus != ProjectDocumentSyncStatus.Missing)
                AddRaw(items, "construction.record.driveCopies",
                    deleteDrive ? DeletionImpactActions.Delete : DeletionImpactActions.Unlink,
                    [document.DriveFileId], [document.OriginalFileName]);
        }
    }

    internal static async Task<List<PlanItem>> ContractAppendixReferencesAsync(AppDbContext db, int id, CancellationToken ct)
    {
        var items = new List<PlanItem>();
        await AddAsync(items, "contractAppendix.variationOrders", DeletionImpactActions.Block,
            db.VariationOrders.Where(item => item.ContractAppendixId == id), item => item.Id,
            item => "VO-" + item.Number + " · " + item.Title, ct);
        await AddAsync(items, "contractAppendix.qsBatches", DeletionImpactActions.Block,
            db.ConstructionQsBatches.Where(item => item.ContractAppendixId == id), item => item.Id, item => item.Code, ct);
        await AddAsync(items, "contractAppendix.boqRevisions", DeletionImpactActions.Block,
            db.ProjectBoqRevisions.Where(item => item.SourceContractAppendixId == id), item => item.Id,
            item => "BOQ #" + item.RevisionNumber, ct);
        return items;
    }

    internal static IQueryable<ApprovalEmail> ContractAppendixApprovalEmails(AppDbContext db, int id) =>
        db.ApprovalEmails.Where(item => item.RefEntityType == nameof(ContractAppendix) && item.RefEntityId == id);

    internal static async Task<(DeletionImpactResponse Impact, HashSet<long> RetainedDriveDocuments, HashSet<string> KeptFiles)> ForContractAppendixAsync(
        AppDbContext db, ContractAppendix appendix,
        IHardDeleteFileService? files, IGoogleDriveSettingsStore? driveSettings, CancellationToken ct)
    {
        var items = await ContractAppendixReferencesAsync(db, appendix.Id, ct);
        await AddApprovalEmailsAsync(items, "contractAppendix.approvalEmails", ContractAppendixApprovalEmails(db, appendix.Id), ct);
        var attachments = ContractAppendixService.StoredFiles(appendix);
        var paths = attachments.Select(item => item.FilePath).ToList();
        var keptFiles = new HashSet<string>(StringComparer.Ordinal);
        if (paths.Count > 0)
        {
            var sharedPaths = await ContractAppendixService.SharedFilePathsAsync(
                db.ContractAppendices.Where(item => item.Id != appendix.Id), db.ContractAttachments, paths, ct);
            foreach (var attachment in attachments)
            {
                var path = attachment.FilePath;
                var valid = path == $"/files/contracts/{Path.GetFileName(path)}" &&
                    (files is null || files.TryValidateManagedPath(path) == path);
                // A file another record still uses stays on the server; only the appendix lets go of it.
                var kept = valid && sharedPaths.Contains(path);
                if (kept) keptFiles.Add(path);
                AddRaw(items,
                    !valid ? "contract.fileBlockers" : kept ? "contractAppendix.sharedFiles" : "contract.localFiles",
                    !valid ? DeletionImpactActions.Block : kept ? DeletionImpactActions.Unlink : DeletionImpactActions.Delete,
                    [path], [attachment.OriginalFileName ?? Path.GetFileName(path)]);
            }
        }

        // Another record's sync row for a kept file is not this appendix's to judge.
        var ownPaths = paths.Where(path => !keptFiles.Contains(path)).ToList();
        var documents = await db.ProjectDocuments.AsNoTracking().Where(item =>
                item.SyncStatus != ProjectDocumentSyncStatus.Deleted && (ownPaths.Contains(item.LocalPath) ||
                    item.SourceModule == ProjectDocumentSourceModule.Crm && item.SourceEntityType == nameof(ContractAppendix) &&
                    item.SourceSlot == "file" && item.SourceRecordId == appendix.Id))
            .OrderBy(item => item.Id).ToListAsync(ct);
        var deleteDrive = documents.Count > 0 && driveSettings is not null &&
            (await driveSettings.GetRuntimeAsync(ct)).DeleteDriveFilesOnWebDelete;
        var driveIds = documents.Where(item => !string.IsNullOrWhiteSpace(item.DriveFileId))
            .Select(item => item.DriveFileId!).Distinct().ToList();
        List<string?> sharedDriveIds = driveIds.Count == 0 ? [] : await db.ProjectDocuments.AsNoTracking()
            .Where(item => item.DriveFileId != null && driveIds.Contains(item.DriveFileId))
            .GroupBy(item => item.DriveFileId).Where(group => group.Count() > 1).Select(group => group.Key).ToListAsync(ct);
        var retainedDriveDocuments = new HashSet<long>();
        foreach (var document in documents)
        {
            var owned = document.OperationalProjectId == appendix.Contract.OperationalProjectId &&
                document.SourceModule == ProjectDocumentSourceModule.Crm && document.SourceEntityType == nameof(ContractAppendix) &&
                document.SourceSlot == "file" && document.SourceRecordId == appendix.Id && paths.Contains(document.LocalPath);
            var blocked = !owned || document.SyncStatus == ProjectDocumentSyncStatus.Processing ||
                document.DesiredOperation == ProjectDocumentDesiredOperation.Delete ||
                document.DriveFileId is not null && sharedDriveIds.Contains(document.DriveFileId) ||
                await ProjectDocumentService.IsDeletionEvidenceAsync(db, document.OperationalProjectId, document.Id, ct);
            var identity = $"{document.Id}:{document.SyncStatus}:{document.DesiredOperation}:{document.DriveFileId}:{document.UpdatedAt.Ticks}";
            AddRaw(items, blocked ? "contract.projectDocumentSidecarBlockers" : "contractAppendix.projectDocuments",
                blocked ? DeletionImpactActions.Block : DeletionImpactActions.Unlink, [identity], [document.OriginalFileName]);
            if (blocked || string.IsNullOrWhiteSpace(document.DriveFileId)) continue;
            var removeDriveCopy = deleteDrive && document.SyncStatus != ProjectDocumentSyncStatus.Missing;
            if (!removeDriveCopy) retainedDriveDocuments.Add(document.Id);
            if (document.SyncStatus != ProjectDocumentSyncStatus.Missing)
                AddRaw(items, "contractAppendix.driveCopies", removeDriveCopy ? DeletionImpactActions.Delete : DeletionImpactActions.Unlink,
                    [document.DriveFileId], [document.OriginalFileName]);
        }

        var code = $"{appendix.Contract.ContractNumber} #{appendix.VoNumber}";
        var impact = Build(nameof(ContractAppendix), appendix.Id, $"{code} · {appendix.Title}", code, items);
        impact.PlanToken = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{impact.PlanToken}:{appendix.ArchivedAt?.Ticks}:{appendix.ArchivedFromStatus}:{appendix.RestoreUntil?.Ticks}:{appendix.ArchiveReason}"))).ToLowerInvariant();
        return (impact, retainedDriveDocuments, keptFiles);
    }

    private static Task AddTranslationsAsync(
        List<PlanItem> items,
        AppDbContext db,
        string entityType,
        IQueryable<int> entityIds,
        CancellationToken ct,
        string key = "design.translations") =>
        AddAsync(items, key, DeletionImpactActions.Delete,
            db.EntityTranslations.Where(item => item.EntityType == entityType && entityIds.Contains(item.EntityId)),
            item => item.Id, item => item.FieldName, ct);

    /// <summary>The approval emails of these work tasks (issue #571, TaskConfirmation).</summary>
    public static IQueryable<ApprovalEmail> WorkTaskApprovalEmails(AppDbContext db, IQueryable<int> taskIds) =>
        db.ApprovalEmails.Where(email => email.RefEntityType == WorkTaskEmails.RefType && taskIds.Contains(email.RefEntityId));

    /// <summary>The approval emails of a project's master schedule revisions and CM plans (issue #571 phase 5).</summary>
    public static IQueryable<ApprovalEmail> ScheduleApprovalEmails(AppDbContext db, int projectId) => db.ApprovalEmails.Where(email =>
        email.RefEntityType == ProjectScheduleNotifier.RefType &&
            db.ProjectScheduleRevisions.Any(revision => revision.Id == email.RefEntityId && revision.OperationalProjectId == projectId) ||
        email.RefEntityType == ConstructionPreparationChangeNotifier.RefType &&
            db.ConstructionPreparationChanges.Any(x => x.Id == email.RefEntityId &&
                x.OperationalProjectId == projectId) ||
        email.RefEntityType == CmScheduleNotifier.RefType &&
            db.CmScheduleBaselines.Any(baseline => baseline.Id == email.RefEntityId && baseline.OperationalProjectId == projectId));

    /// <summary>
    /// The approval emails of the project records a project delete removes: the tasks, input price offers and finance
    /// reviews of its work packages, all its BOQ revisions, material requests, variation orders and closure gates.
    /// </summary>
    public static IQueryable<ApprovalEmail> ProjectApprovalEmails(AppDbContext db, int projectId)
    {
        var packageIds = db.DepartmentWorkPackages.Where(item => item.OperationalProjectId == projectId).Select(item => item.Id);
        var offerIds = db.ProcurementInputPriceOffers.Where(item => packageIds.Contains(item.WorkPackageId)).Select(item => item.Id);
        var reviewIds = db.DepartmentFinanceReviews.Where(item => packageIds.Contains(item.WorkPackageId)).Select(item => item.Id);
        var taskIds = db.DepartmentWorkTasks.Where(item => item.WorkPackage.OperationalProjectId == projectId).Select(item => item.Id);
        var boqIds = db.ProjectBoqRevisions.Where(item => item.OperationalProjectId == projectId).Select(item => item.Id);
        var requestIds = db.MaterialRequests.Where(item => item.OperationalProjectId == projectId).Select(item => item.Id);
        var orderIds = db.VariationOrders.Where(item => item.OperationalProjectId == projectId).Select(item => item.Id);
        var gateIds = db.ProjectClosureGates.Where(item => item.OperationalProjectId == projectId).Select(item => item.Id);
        var planIds = db.ConstructionQuantityPlans.Where(item => item.OperationalProjectId == projectId).Select(item => item.Id);
        var exemptionIds = db.PermitExemptions.Where(item => item.PermitChecklistItem.OperationalProjectId == projectId).Select(item => item.Id);
        return db.ApprovalEmails.Where(email =>
            email.RefEntityType == EntityTypes.ConstructionQuantityPlan && planIds.Contains(email.RefEntityId) ||
            email.RefEntityType == WorkTaskEmails.RefType && taskIds.Contains(email.RefEntityId) ||
            email.RefEntityType == ProcurementEmails.BoqRefType && boqIds.Contains(email.RefEntityId) ||
            email.RefEntityType == ProcurementEmails.RequestRefType && requestIds.Contains(email.RefEntityId) ||
            email.RefEntityType == VariationOrderEmails.RefType && orderIds.Contains(email.RefEntityId) ||
            email.RefEntityType == ProjectClosureEmails.RefType && gateIds.Contains(email.RefEntityId) ||
            email.RefEntityType == PermitExemptionEmails.RefType && exemptionIds.Contains(email.RefEntityId) ||
            email.RefEntityType == EntityTypes.ProcurementInputPriceOffer && offerIds.Contains(email.RefEntityId) ||
            email.RefEntityType == EntityTypes.DepartmentFinanceReview && reviewIds.Contains(email.RefEntityId));
    }

    // A record with no name worth showing (a status such as Sent says nothing to the person) lists no example.
    private const string NoExample = "";

    /// <summary>Sent or failed emails go with the record; one still waiting or sending blocks until it is sent.</summary>
    private static async Task AddApprovalEmailsAsync(List<PlanItem> items, string group, IQueryable<ApprovalEmail> emails,
        CancellationToken ct, string? blockGroup = null)
    {
        await AddAsync(items, group, DeletionImpactActions.Delete,
            emails.Where(email => email.Status != ApprovalEmail.Pending && email.Status != ApprovalEmail.Sending),
            email => email.Id, email => NoExample, ct);
        await AddAsync(items, blockGroup ?? group + "Pending", DeletionImpactActions.Block,
            emails.Where(email => email.Status == ApprovalEmail.Pending || email.Status == ApprovalEmail.Sending),
            email => email.Id, email => NoExample, ct);
    }

    // The rows outlive the deletion: the Drive worker takes the permissions back and then drops them.
    // Outside the token, so that the worker finishing a revoke does not stop a running delete.
    private static async Task AddDriveAccessAsync(
        List<PlanItem> items, string key, IQueryable<ProjectDriveAccessGrant> grants, CancellationToken ct)
    {
        await AddAsync(items, key, DeletionImpactActions.Delete,
            grants.Where(item => item.Status == DriveAccessStatus.Granting || item.Status == DriveAccessStatus.Granted ||
                item.Status == DriveAccessStatus.Revoking),
            item => item.Id, item => item.UserName + " · " + item.ProjectCode, ct);
        var index = items.FindIndex(item => item.Key == key);
        if (index >= 0) items[index] = items[index] with { OutsideToken = true };
    }

    internal static async Task AddAsync<TEntity, TKey>(
        List<PlanItem> items,
        string key,
        string action,
        IQueryable<TEntity> query,
        System.Linq.Expressions.Expression<Func<TEntity, TKey>> idSelector,
        System.Linq.Expressions.Expression<Func<TEntity, string>> labelSelector,
        CancellationToken ct)
        where TEntity : class
        where TKey : struct
    {
        var ids = await query.AsNoTracking().Select(idSelector).OrderBy(id => id).ToListAsync(ct);
        if (ids.Count == 0) return;
        var labels = (await query.AsNoTracking().Select(labelSelector).ToListAsync(ct))
            .Where(label => !string.IsNullOrWhiteSpace(label))
            .Distinct(StringComparer.Ordinal).OrderBy(label => label, StringComparer.Ordinal).Take(3).ToList();
        var records = new List<(string Id, string Label)>();
        if (action == DeletionImpactActions.Block)
        {
            var firstLabels = await query.AsNoTracking().OrderBy(idSelector).Select(labelSelector).Take(3).ToListAsync(ct);
            records.AddRange(ids.Take(3).Zip(firstLabels, (id, label) => (id.ToString()!, label)));
        }
        var existing = items.FirstOrDefault(item => item.Key == key && item.Action == action);
        if (existing is null)
        {
            items.Add(new PlanItem(key, action, ids.Select(id => id.ToString()!).ToList(), labels) { Records = records });
            return;
        }

        existing.Records.AddRange(records);
        existing.Ids.AddRange(ids.Select(id => id.ToString()!));
        existing.Ids.Sort(StringComparer.Ordinal);
        existing.Labels.AddRange(labels);
        var distinctLabels = existing.Labels.Distinct(StringComparer.Ordinal).OrderBy(label => label).Take(3).ToList();
        existing.Labels.Clear();
        existing.Labels.AddRange(distinctLabels);
    }

    internal static void AddRaw(
        List<PlanItem> items,
        string key,
        string action,
        IEnumerable<string> identifiers,
        IEnumerable<string> labels)
    {
        var ids = identifiers.Distinct(StringComparer.Ordinal).OrderBy(item => item, StringComparer.Ordinal).ToList();
        if (ids.Count == 0) return;
        var examples = labels.Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.Ordinal).OrderBy(item => item, StringComparer.Ordinal).Take(3).ToList();
        var existing = items.FirstOrDefault(item => item.Key == key && item.Action == action);
        if (existing is null)
        {
            items.Add(new PlanItem(key, action, ids, examples));
            return;
        }
        existing.Ids.AddRange(ids);
        var distinctIds = existing.Ids.Distinct(StringComparer.Ordinal).OrderBy(item => item, StringComparer.Ordinal).ToList();
        existing.Ids.Clear();
        existing.Ids.AddRange(distinctIds);
        existing.Labels.AddRange(examples);
        var distinctLabels = existing.Labels.Distinct(StringComparer.Ordinal)
            .OrderBy(item => item, StringComparer.Ordinal).Take(3).ToList();
        existing.Labels.Clear();
        existing.Labels.AddRange(distinctLabels);
    }

    internal static DeletionImpactResponse Build(
        string resourceType,
        int resourceId,
        string resourceLabel,
        string requiredConfirmation,
        List<PlanItem> items)
    {
        items.Sort((left, right) => string.CompareOrdinal(left.Key, right.Key));
        var tokenSource = string.Join('|', items.Where(item => !item.OutsideToken).Select(item =>
            $"{item.Key}:{item.Action}:{string.Join(',', item.Ids)}"));
        var token = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{resourceType}:{resourceId}:{resourceLabel}:{requiredConfirmation}:{tokenSource}"))).ToLowerInvariant();
        return new DeletionImpactResponse
        {
            ResourceType = resourceType,
            ResourceId = resourceId,
            ResourceLabel = resourceLabel,
            RequiredConfirmation = requiredConfirmation,
            PlanToken = token,
            CanDelete = items.All(item => item.Action != DeletionImpactActions.Block),
            TotalAffected = 1 + items.Sum(item => item.Ids.Count),
            Items = items.Select(item => new DeletionImpactItemResponse
            {
                Key = item.Key,
                Action = item.Action,
                Count = item.Ids.Count,
                Examples = item.Labels,
                ResolutionUrl = item.Action == DeletionImpactActions.Block
                    ? DeletionImpactResolutions.For(item.Key, resourceId)
                    : null,
                ResolutionLinks = item.Action == DeletionImpactActions.Block
                    ? DeletionImpactResolutions.LinksFor(item.Key, resourceId, item.Records)
                    : [],
            }).ToList(),
        };
    }

    internal sealed record PlanItem(string Key, string Action, List<string> Ids, List<string> Labels)
    {
        /// <summary>The first records by id with their own label, so a link can name the record it opens.</summary>
        public List<(string Id, string Label)> Records { get; init; } = [];

        /// <summary>Shown in the preview but left out of the plan token, for rows a worker changes on its own.</summary>
        public bool OutsideToken { get; init; }
    }

    /// <param name="OwnerId">The design dossier of a design file, or the Project of an acceptance, as-built or handover file (Q-16).</param>
    internal sealed record ManagedFileReference(
        int OwnerId,
        ProjectDocumentSourceModule SourceModule,
        string SourceEntityType,
        string SourceSlot,
        long SourceRecordId,
        string LocalPath,
        string Label)
    {
        public string Identifier =>
            $"{OwnerId}:{SourceModule}:{SourceEntityType}:{SourceSlot}:{SourceRecordId}:{LocalPath.Trim()}";
    }
}
