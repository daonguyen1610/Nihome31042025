using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>
/// Everything waiting for one person's decision, from every flow that has a "who decides now" rule.
/// Each source asks the same rule its decide action enforces (see <see cref="ApprovalDecisionRules"/>);
/// a query only narrows the rows first. Flows without a per-record approver are listed for the people
/// the decide action's permission names, except the author.
/// </summary>
public sealed class PendingApprovalService(AppDbContext db, IPermissionService permissions,
    IQuoteApprovalEmailService quoteApprovals, DesignApprovalInboxService designInbox, IBoqComparisonService comparison)
{
    /// <summary>
    /// One record waiting for a person. <see cref="Key"/> is the id the decide endpoint names (the
    /// record, or the work package for a finance review). The submitter and <see cref="OtherAuthors"/>
    /// may not decide it, and neither may a delegate who is one of them. <see cref="ProjectId"/> is the
    /// operating project the record belongs to, when its pages are under that project, and
    /// <see cref="WorkPackageId"/> the work package whose page shows it.
    /// </summary>
    public sealed record Entry(PendingApprovalItemResponse Item, int? SubmittedByUserId)
    {
        public int Key { get; init; } = Item.Id;
        public IReadOnlyList<int?> OtherAuthors { get; init; } = [];
        public int? ProjectId { get; init; }
        /// <summary>
        /// The operating projects of a record that sets no <see cref="ProjectId"/>; a payment run covers several.
        /// </summary>
        public IReadOnlyList<int?> RecordProjectIds { get; init; } = [];
        public bool IsIn(int projectId) => ProjectId == projectId || RecordProjectIds.Contains(projectId);
        /// <summary>The design dossier whose page shows the record.</summary>
        public int? DesignProjectId { get; init; }
        public int? WorkPackageId { get; init; }

        /// <summary>Where a delegate opens the record, when the usual link is a list of the approver's own work.</summary>
        public string? OnBehalfLinkUrl { get; init; }

        public bool IsAuthor(int userId) => SubmittedByUserId == userId || OtherAuthors.Contains(userId);
    }

    /// <summary>A record a delegate decides for the approver named by <see cref="Delegation"/>.</summary>
    public sealed record OnBehalfEntry(Entry Entry, ActiveApprovalDelegation Delegation);

    /// <summary>With <paramref name="projectId"/>, only what belongs to that operating project.</summary>
    public async Task<PendingApprovalsResponse> ListAsync(int userId, CancellationToken ct, int? projectId = null)
    {
        var entries = await WaitingForAsync(userId, null, ct);

        // While a delegation runs, the delegate also sees what waits for the delegator, inside its scope.
        var own = entries.Select(entry => (entry.Item.Source, entry.Key)).ToHashSet();
        foreach (var onBehalf in await OnBehalfAsync(userId, null, own, ct))
        {
            onBehalf.Entry.Item.OnBehalfOfUserName = onBehalf.Delegation.DelegatorName;
            if (onBehalf.Entry.OnBehalfLinkUrl is { } link) onBehalf.Entry.Item.LinkUrl = link;
            entries.Add(onBehalf.Entry);
        }
        if (projectId is int onlyProject) entries.RemoveAll(entry => !entry.IsIn(onlyProject));

        var authorIds = entries.Select(entry => entry.SubmittedByUserId).OfType<int>().Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(user => authorIds.Contains(user.Id))
            .Select(user => new { user.Id, Name = user.FullName ?? user.Email }).ToDictionaryAsync(user => user.Id, user => user.Name, ct);
        foreach (var entry in entries)
            if (entry.SubmittedByUserId is int author && names.TryGetValue(author, out var name))
                entry.Item.SubmittedByName = name;

        return new PendingApprovalsResponse
        {
            Items = entries.Select(entry => entry.Item)
                .OrderBy(item => item.SubmittedAt ?? DateTime.MaxValue).ThenBy(item => item.Source).ThenBy(item => item.Id).ToList(),
        };
    }

    /// <summary>
    /// What <paramref name="userId"/> decides today as a delegate: records of a source in a delegation's
    /// scope (and in <paramref name="sources"/>, null for all) that wait for its delegator, never one the
    /// delegate authored. Records in <paramref name="own"/> (source, key) are left out because the caller
    /// decides them themselves; null computes that set, an empty set skips it.
    /// </summary>
    public async Task<List<OnBehalfEntry>> OnBehalfAsync(int userId, IReadOnlyCollection<string>? sources,
        ISet<(string Source, int Key)>? own, CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        var delegations = await ApprovalDelegationRules.ActiveForDelegateAsync(db, userId, today, ct);
        var result = new List<OnBehalfEntry>();
        if (delegations.Count == 0) return result;

        var includePlans = (sources == null || sources.Contains(PendingApprovalSources.QuantityPlan))
            && await QuantityPlanService.MayApproveAsync(permissions, userId, ct);
        var canViewRfq = (sources == null || sources.Contains(PendingApprovalSources.RfqSelection)) &&
            await permissions.HasAsync(userId, RfqService.SelectionView, ct);
        var includeMaterials = (sources == null || sources.Contains(PendingApprovalSources.MaterialRequest))
            && await ResourceApprovalChain.CanViewMaterialRequestAsync(permissions, userId, ct);
        var includePreparation = (sources == null || sources.Contains(PendingApprovalSources.CmPreparationChange))
            && await permissions.HasAsync(userId, ConstructionPreparationChangeService.View, ct);
        var includeFines = (sources == null || sources.Contains(PendingApprovalSources.HseFine)) &&
            await permissions.HasAsync(userId, "construction.hse.view", ct) &&
            await permissions.HasAsync(userId, "construction.hse.fine.approve", ct);
        var includeQs = (sources == null || sources.Contains(PendingApprovalSources.QsBatch))
            && await permissions.HasAsync(userId, "construction.qs.view", ct);
        var projectAccess = new ProjectAccessService(db, permissions);
        List<string> Scope(ActiveApprovalDelegation delegation) => ApprovalDelegationRules.Split(delegation.Sources)
            .Where(source => (sources is null || sources.Contains(source))
                && (source != PendingApprovalSources.QuantityPlan || includePlans)
                && (source != PendingApprovalSources.RfqSelection || canViewRfq)
                && (source != PendingApprovalSources.MaterialRequest || includeMaterials)
                && (source != PendingApprovalSources.CmPreparationChange || includePreparation)
                && (source != PendingApprovalSources.HseFine || includeFines)
                && (source != PendingApprovalSources.QsBatch || includeQs)).ToList();
        own ??= (await WaitingForAsync(userId, delegations.SelectMany(Scope).Distinct().ToList(), ct))
            .Select(entry => (entry.Item.Source, entry.Key)).ToHashSet();
        var listed = new HashSet<(string Source, int Key)>(own);
        foreach (var delegation in delegations)
        {
            var scope = Scope(delegation);
            if (scope.Count == 0) continue;
            foreach (var entry in await WaitingForAsync(delegation.DelegatorUserId, scope, ct))
                if (!entry.IsAuthor(userId) && (entry.Item.Source is not (PendingApprovalSources.RfqSelection or PendingApprovalSources.HseFine) ||
                    await projectAccess.CanViewOperationalProjectAsync(userId, entry.ProjectId!.Value, ct)) &&
                    listed.Add((entry.Item.Source, entry.Key)))
                    result.Add(new OnBehalfEntry(entry, delegation));
        }
        return result;
    }

    /// <summary>What waits for <paramref name="userId"/>'s own decision, from the named sources or (null) all of them.</summary>
    public async Task<List<Entry>> WaitingForAsync(int userId, IReadOnlyCollection<string>? sources, CancellationToken ct)
    {
        bool Wants(string name) => sources is null || sources.Contains(name);
        var entries = new List<Entry>();
        if (Wants(PendingApprovalSources.Quote)) entries.AddRange(await QuotesAsync(userId, ct));
        if (Wants(PendingApprovalSources.ContractReview)) entries.AddRange(await ContractReviewsAsync(userId, ct));
        if (Wants(PendingApprovalSources.OpportunityAssessment)) entries.AddRange(await OpportunityAssessmentsAsync(userId, ct));
        if (Wants(PendingApprovalSources.TenderStage)) entries.AddRange(await TenderStagesAsync(userId, ct));
        if (Wants(PendingApprovalSources.ContractAppendix)) entries.AddRange(await ContractAppendicesAsync(userId, ct));
        if ((Wants(PendingApprovalSources.InputPriceOffer) || Wants(PendingApprovalSources.FinanceReview)
                || Wants(PendingApprovalSources.WorkPackageBoq) || Wants(PendingApprovalSources.TaskConfirmation))
            && await permissions.HasAsync(userId, "work.packages.verify", ct))
        {
            if (Wants(PendingApprovalSources.InputPriceOffer)) entries.AddRange(await InputPriceOffersAsync(userId, ct));
            if (Wants(PendingApprovalSources.FinanceReview)) entries.AddRange(await FinanceReviewsAsync(userId, ct));
            if (Wants(PendingApprovalSources.WorkPackageBoq)) entries.AddRange(await WorkPackageBoqsAsync(userId, ct));
            if (Wants(PendingApprovalSources.TaskConfirmation)) entries.AddRange(await TaskConfirmationsAsync(userId, ct));
        }

        if (Wants(PendingApprovalSources.BoqRevision)) entries.AddRange(await BoqRevisionsAsync(userId, ct));
        if (Wants(PendingApprovalSources.MaterialRequest)) entries.AddRange(await MaterialRequestsAsync(userId, ct));
        if (Wants(PendingApprovalSources.RfqSelection)) entries.AddRange(await RfqSelectionsAsync(userId, ct));
        if (Wants(PendingApprovalSources.MaterialRequestSiteCheck)) entries.AddRange(await MaterialSiteChecksAsync(userId, ct));
        if (Wants(PendingApprovalSources.ResourceRequestSiteCheck)) entries.AddRange(await ResourceRequestStepsAsync(userId, true, ct));
        if (Wants(PendingApprovalSources.ResourceRequestApproval)) entries.AddRange(await ResourceRequestStepsAsync(userId, false, ct));
        if (Wants(PendingApprovalSources.VariationOrderCheck)) entries.AddRange(await VariationOrderChecksAsync(userId, ct));
        if (Wants(PendingApprovalSources.VariationOrder)) entries.AddRange(await VariationOrderDecisionsAsync(userId, ct));
        if (Wants(PendingApprovalSources.ScheduleExtension)) entries.AddRange(await ScheduleExtensionDecisionsAsync(userId, ct));
        if (Wants(PendingApprovalSources.QaQcSiteCheck)) entries.AddRange(await QaQcSiteChecksAsync(userId, ct));
        if (Wants(PendingApprovalSources.QaQcCmReview)) entries.AddRange(await QaQcCmReviewsAsync(userId, ct));

        if (Wants(PendingApprovalSources.DesignTask)) entries.AddRange(await DesignTasksAsync(userId, ct));
        if (Wants(PendingApprovalSources.DesignReview)) entries.AddRange(await DesignReviewsAsync(userId, ct));
        if (Wants(PendingApprovalSources.QuantityPlan)) entries.AddRange(await QuantityPlansAsync(userId, ct));
        if (Wants(PendingApprovalSources.HseFine)) entries.AddRange(await FineStepsAsync(userId, ct));
        if (Wants(PendingApprovalSources.QsBatch)) entries.AddRange(await QsBatchStepsAsync(userId, ct));
        if (Wants(PendingApprovalSources.CmPreparationChange))
            entries.AddRange(await PreparationChangesAsync(userId, ct));
        if (Wants(PendingApprovalSources.CmSchedule)) entries.AddRange(await CmSchedulesAsync(userId, ct));
        if (Wants(PendingApprovalSources.ProjectSchedule)) entries.AddRange(await ProjectSchedulesAsync(userId, ct));
        if (Wants(PendingApprovalSources.ProjectClosure)) entries.AddRange(await ProjectClosuresAsync(userId, ct));
        if (Wants(PendingApprovalSources.PaymentBatch)) entries.AddRange(await PaymentBatchesAsync(userId, ct));
        if (Wants(PendingApprovalSources.EquipmentTransfer)) entries.AddRange(await EquipmentTransfersAsync(userId, ct));
        if (Wants(PendingApprovalSources.PermitExemption)) entries.AddRange(await PermitExemptionsAsync(userId, ct));
        if (Wants(PendingApprovalSources.IfcRelease)) entries.AddRange(await IfcReleasesAsync(userId, ct));
        if (Wants(PendingApprovalSources.HrRequest)) entries.AddRange(await HrRequestsAsync(userId, ct));
        return entries;
    }

    /// <summary>Internal HR request: the person picked for the current step, still holding its role and the view right.</summary>
    private async Task<List<Entry>> HrRequestsAsync(int userId, CancellationToken ct)
    {
        var waiting = await db.HrRequests.AsNoTracking().Include(x => x.Events).Include(x => x.RequesterUser)
            .Where(x => x.Status == HrRequestStatus.Pending && x.CurrentApproverUserId == userId && x.RequesterUserId != userId)
            .ToListAsync(ct);
        var current = waiting.Select(item => (Item: item, Steps: QuoteApprovalChain.Read(item.StepsJson))).ToList();
        var canDecide = await QuoteApprovalChain.CanDecideAsync(db, permissions,
            current.Select(x => (userId, x.Steps[x.Item.CurrentStepIndex].RuleKey)).Distinct().ToList(),
            [HrRequestService.ViewPermission], ct);
        return current
            .Where(x => canDecide.Contains((userId, x.Steps[x.Item.CurrentStepIndex].RuleKey)))
            .Select(x => new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.HrRequest,
                Id = x.Item.Id,
                Code = x.Item.Code,
                Title = x.Item.RequesterUser.FullName ?? x.Item.RequesterUser.Email,
                SubmittedAt = x.Item.SubmittedAt,
                StepName = x.Steps[x.Item.CurrentStepIndex].Name,
                LinkUrl = $"/admin/hr-requests?id={x.Item.Id}",
            }, x.Item.RequesterUserId)
            {
                OtherAuthors = [.. HrRequestService.ExcludedDeciders(x.Item, x.Steps, x.Item.CurrentStepIndex)],
            }).ToList();
    }

    private async Task<List<Entry>> PermitExemptionsAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, PermitExemptionService.ApprovePermission, ct) ||
            !await permissions.HasAsync(userId, "operations.projects.view", ct) ||
            !await permissions.HasAsync(userId, "permit.checklists.view", ct)) return [];

        var waiting = db.PermitExemptions.AsNoTracking()
            .Where(x => x.Status == PermitExemptionStatus.Pending && x.RequestedByUserId != userId &&
                x.PermitChecklistItem.OperationalProject.Status != OperationalProjectStatus.Completed &&
                x.PermitChecklistItem.OperationalProject.Status != OperationalProjectStatus.Cancelled &&
                db.ConstructionPreparations.Where(p => p.OperationalProjectId == x.PermitChecklistItem.OperationalProjectId)
                    .OrderByDescending(p => p.Version).Select(p => p.Status).FirstOrDefault() != ConstructionPreparationStatus.InConstruction &&
                (x.PermitChecklistItem.IsRequired || !db.PermitChecklistItems.Any(p =>
                    p.OperationalProjectId == x.PermitChecklistItem.OperationalProjectId && p.IsRequired)) &&
                (x.PermitChecklistItem.WorkTask != null
                    ? x.PermitChecklistItem.WorkTask.AssigneeUserId
                    : x.PermitChecklistItem.OwnerUserId) != userId);
        if (!await permissions.HasAsync(userId, "operations.projects.view.all", ct))
        {
            var projects = ProjectAccessService.TeamProjects(db, userId).Select(project => project.Id);
            waiting = waiting.Where(x => projects.Contains(x.PermitChecklistItem.OperationalProjectId));
        }
        return await waiting.Select(x => new Entry(new PendingApprovalItemResponse
        {
            Source = PendingApprovalSources.PermitExemption,
            Id = x.Id,
            Code = string.Empty,
            Title = db.MasterDataOptions.Where(m => m.Category == PermitChecklistService.PermitTypeCategory &&
                    m.Code == x.PermitChecklistItem.PermitTypeCode)
                .Select(m => m.Name).FirstOrDefault() ?? x.PermitChecklistItem.PermitTypeCode,
            ProjectCode = x.PermitChecklistItem.OperationalProject.Code,
            SubmittedAt = x.RequestedAt,
            LinkUrl = PermitExemptionEmails.LinkPath(x.PermitChecklistItemId),
        }, x.RequestedByUserId)
        {
            ProjectId = x.PermitChecklistItem.OperationalProjectId,
        }).ToListAsync(ct);
    }

    /// <summary>IFC release: the live holder of the current step, still allowed to release, never an author.</summary>
    private async Task<List<Entry>> IfcReleasesAsync(int userId, CancellationToken ct)
    {
        var marker = "\"approverUserId\":" + userId;
        var waiting = await db.IfcReleases.AsNoTracking()
            .Where(release => (release.Status == IfcReleaseStatus.PendingCheck
                    || release.Status == IfcReleaseStatus.PendingApproval)
                && release.DesignProject.Status != DesignProjectStatus.Cancelled
                && release.ApprovalStepsJson!.Contains(marker))
            .Select(release => new
            {
                release.Id,
                release.ReleaseNumber,
                release.Title,
                release.DesignProject.ProjectCode,
                release.DesignProject.OperationalProjectId,
                release.ApprovalStepsJson,
                release.ApprovalStepIndex,
                release.CreatedByUserId,
                release.SubmittedByUserId,
                release.SubmittedAt,
                Decisions = release.Decisions.ToList(),
            }).ToListAsync(ct);
        if (waiting.Count == 0 ||
            !(await permissions.FilterByRolePermissionsAsync([userId], ["design.ifc.release"], ct)).Contains(userId))
            return [];

        var entries = new List<Entry>();
        foreach (var release in waiting)
        {
            var steps = QuoteApprovalChain.Read(release.ApprovalStepsJson);
            if (release.ApprovalStepIndex is not int index || index < 0 || index >= steps.Count) continue;
            if (ApprovalDecisionRules.IfcDecisionBlockOf(steps[index].ApproverUserId, release.CreatedByUserId, release.SubmittedByUserId,
                    userId) != IfcDecisionBlock.None ||
                ApprovalDecisionRules.IfcPersonAlreadyDecided(release.Decisions, userId)) continue;
            entries.Add(new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.IfcRelease,
                Id = release.Id,
                Code = release.ReleaseNumber,
                Title = release.Title,
                ProjectCode = release.ProjectCode,
                SubmittedAt = release.SubmittedAt,
                StepName = steps[index].Name,
                LinkUrl = $"/admin/ifc-releases/{release.Id}",
            }, release.SubmittedByUserId)
            {
                // A delegate who made the packet, or already decided a step of this send, may not decide it.
                OtherAuthors = [release.CreatedByUserId,
                    .. ApprovalDecisionRules.IfcDecidersSinceLastSend(release.Decisions).Select(id => (int?)id)],
                RecordProjectIds = [release.OperationalProjectId],
            });
        }
        return entries;
    }

    /// <summary>Quote: the approver of the current step, still holding the role and permissions that step needs.</summary>
    private async Task<List<Entry>> QuotesAsync(int userId, CancellationToken ct)
    {
        var waiting = await db.Quotes.AsNoTracking()
            .Where(quote => quote.Status == QuoteStatus.PendingApproval && quote.ApprovalApproverUserId == userId)
            .Select(quote => new
            {
                quote.Id,
                quote.Code,
                Title = quote.Opportunity != null ? quote.Opportunity.Name : quote.Customer.Name,
                ProjectCode = quote.OperationalProject != null ? quote.OperationalProject.Code : null,
                quote.OperationalProjectId,
                quote.SubmittedAt,
                quote.SubmittedByUserId,
                quote.OwnerUserId,
                quote.CreatedByUserId,
                quote.ApprovalApproverUserId,
                quote.ApprovalStepsJson,
                quote.ApprovalStepIndex,
            }).ToListAsync(ct);
        waiting = waiting.Where(quote => ApprovalDecisionRules.QuoteApproverMayDecide(quote.ApprovalApproverUserId,
            quote.SubmittedByUserId, quote.OwnerUserId, quote.CreatedByUserId, userId)).ToList();
        var canDecide = await quoteApprovals.CanDecideAsync(waiting
            .Select(quote => (userId, QuoteApprovalChain.CurrentRuleKey(quote.ApprovalStepsJson, quote.ApprovalStepIndex)))
            .Distinct().ToList(), ct);
        return waiting
            .Where(quote => canDecide.Contains((userId, QuoteApprovalChain.CurrentRuleKey(quote.ApprovalStepsJson, quote.ApprovalStepIndex))))
            .Select(quote => new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.Quote,
                Id = quote.Id,
                Code = quote.Code,
                Title = quote.Title,
                ProjectCode = quote.ProjectCode,
                SubmittedAt = quote.SubmittedAt,
                StepName = CurrentStepName(quote.ApprovalStepsJson, quote.ApprovalStepIndex),
                LinkUrl = $"/admin/quotes/{quote.Id}",
            }, quote.SubmittedByUserId)
            {
                OtherAuthors = [quote.OwnerUserId, quote.CreatedByUserId],
                RecordProjectIds = [quote.OperationalProjectId],
            }).ToList();
    }

    /// <summary>Contract review: the reviewer whose step is current, never the sender or the owner.</summary>
    private async Task<List<Entry>> ContractReviewsAsync(int userId, CancellationToken ct)
    {
        var waiting = await db.Contracts.AsNoTracking()
            .Where(contract => contract.Status == ContractStatus.UnderReview && contract.ReviewStepsJson != null
                && contract.ReviewStepsJson.Contains("\"approverUserId\":" + userId))
            .Select(contract => new
            {
                contract.Id,
                contract.ContractNumber,
                Title = contract.Customer.Name,
                contract.OperationalProjectId,
                contract.ReviewStepsJson,
                contract.ReviewStepIndex,
                contract.ReviewSubmittedByUserId,
                contract.OwnerUserId,
            }).ToListAsync(ct);
        var mine = waiting.Select(contract => (Contract: contract, Steps: QuoteApprovalChain.Read(contract.ReviewStepsJson)))
            .Where(item => ApprovalDecisionRules.ContractReviewTurnOf(true, item.Contract.ReviewStepIndex, item.Steps,
                item.Contract.ReviewSubmittedByUserId, item.Contract.OwnerUserId, userId) == ContractReviewTurn.Yours)
            .ToList();
        var current = mine.Select(item => (item.Contract, Step: item.Steps[item.Contract.ReviewStepIndex!.Value])).ToList();
        var canDecide = await QuoteApprovalChain.CanDecideAsync(db, permissions,
            current.Select(item => (userId, item.Step.RuleKey)).Distinct().ToList(),
            ContractReviewService.ReviewPermissions, ct);
        return current
            .Where(item => canDecide.Contains((userId, item.Step.RuleKey)))
            .Select(item => new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.ContractReview,
                Id = item.Contract.Id,
                Code = item.Contract.ContractNumber,
                Title = item.Contract.Title,
                SubmittedAt = item.Step.StartedAt,
                StepName = item.Step.Name,
                LinkUrl = $"/admin/contracts/{item.Contract.Id}",
            }, item.Contract.ReviewSubmittedByUserId)
            {
                OtherAuthors = [item.Contract.OwnerUserId],
                RecordProjectIds = [item.Contract.OperationalProjectId],
            }).ToList();
    }

    /// <summary>Cổng 1 assessment: the approver whose step is current, never the sender or the opportunity's owner.</summary>
    private async Task<List<Entry>> OpportunityAssessmentsAsync(int userId, CancellationToken ct)
    {
        var waiting = await db.OpportunityAssessments.AsNoTracking()
            .Where(assessment => assessment.Status == OpportunityAssessmentStatus.PendingApproval && assessment.StepsJson != null
                && assessment.StepsJson.Contains("\"approverUserId\":" + userId))
            .Select(assessment => new
            {
                assessment.OpportunityId,
                Title = assessment.Opportunity.Name,
                OwnerUserId = assessment.Opportunity.OwnerUserId,
                assessment.Opportunity.OperationalProjectId,
                assessment.StepsJson,
                assessment.StepIndex,
                assessment.SubmittedByUserId,
            }).ToListAsync(ct);
        var current = waiting.Select(item => (Item: item, Steps: QuoteApprovalChain.Read(item.StepsJson)))
            .Where(item => ApprovalDecisionRules.ContractReviewTurnOf(true, item.Item.StepIndex, item.Steps,
                item.Item.SubmittedByUserId, item.Item.OwnerUserId, userId) == ContractReviewTurn.Yours)
            .Select(item => (item.Item, Step: item.Steps[item.Item.StepIndex!.Value])).ToList();
        var canDecide = await QuoteApprovalChain.CanDecideAsync(db, permissions,
            current.Select(item => (userId, item.Step.RuleKey)).Distinct().ToList(),
            OpportunityAssessmentService.ReviewPermissions, ct);
        return current
            .Where(item => canDecide.Contains((userId, item.Step.RuleKey)))
            .Select(item => new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.OpportunityAssessment,
                Id = item.Item.OpportunityId,
                Code = $"#{item.Item.OpportunityId}",
                Title = item.Item.Title,
                SubmittedAt = item.Step.StartedAt,
                StepName = item.Step.Name,
                LinkUrl = $"/admin/opportunities/{item.Item.OpportunityId}?tab=assessment",
            }, item.Item.SubmittedByUserId)
            {
                OtherAuthors = [item.Item.OwnerUserId],
                RecordProjectIds = [item.Item.OperationalProjectId],
            }).ToList();
    }

    /// <summary>
    /// Tender stage: the person asked to approve it, who is neither the sender nor the preparer and
    /// still holds the stage's role and the right to view tenders.
    /// </summary>
    private async Task<List<Entry>> TenderStagesAsync(int userId, CancellationToken ct)
    {
        var waiting = await db.Tenders.AsNoTracking()
            .Where(tender => tender.StageApproverUserId == userId && tender.ArchivedAt == null)
            .Select(tender => new
            {
                tender.Id,
                tender.Code,
                tender.Name,
                ProjectCode = tender.OperationalProject != null ? tender.OperationalProject.Code : null,
                tender.OperationalProjectId,
                tender.Stage,
                GateTwoChecked = tender.GateTwoCheckedAt != null,
                tender.StageApproverUserId,
                tender.StageRequestedByUserId,
                tender.StageRequestedAt,
                tender.PreparerUserId,
                tender.CreatedByUserId,
            }).ToListAsync(ct);
        var entries = new List<Entry>();
        // The stage's approver rule and whether the caller matches it are the same for every tender in
        // that stage, so each is read once per stage or rule, not once per tender. The sender and
        // preparer are already excluded by the rule above.
        var ruleKeyByStage = new Dictionary<(TenderStage, bool), string?>();
        var holdsRule = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var tender in waiting)
        {
            if (tender.CreatedByUserId == userId || !ApprovalDecisionRules.TenderStageApproverMayApprove(
                    tender.StageApproverUserId, tender.StageRequestedByUserId, tender.PreparerUserId, userId)) continue;
            if (!ruleKeyByStage.TryGetValue((tender.Stage, tender.GateTwoChecked), out var ruleKey))
                ruleKeyByStage[(tender.Stage, tender.GateTwoChecked)] = ruleKey =
                    await TenderStageFlow.ApproverRuleKeyAsync(db, tender.Stage, tender.GateTwoChecked, ct);
            if (ruleKey is null || ApproverRule.FromKey(ruleKey) is not { } rule) continue;
            if (!holdsRule.TryGetValue(ruleKey, out var holds))
                holdsRule[ruleKey] = holds = (await permissions.FilterByApproverRuleAsync([userId], rule,
                    ApprovalRecordPermissions.For("tenders", "submit"), ct)).Contains(userId);
            if (!holds) continue;
            entries.Add(new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.TenderStage,
                Id = tender.Id,
                Code = tender.Code,
                Title = tender.Name,
                ProjectCode = tender.ProjectCode,
                SubmittedAt = tender.StageRequestedAt,
                StepNameKey = tender.Stage == TenderStage.Submission
                    ? (tender.GateTwoChecked ? "tenders.stage.GateTwoApprove" : "tenders.stage.GateTwoCheck")
                    : $"tenders.stage.{tender.Stage}",
                LinkUrl = $"/admin/tenders/{tender.Id}",
            }, tender.StageRequestedByUserId)
            {
                OtherAuthors = [tender.PreparerUserId, tender.CreatedByUserId],
                RecordProjectIds = [tender.OperationalProjectId],
            });
        }
        return entries;
    }

    /// <summary>
    /// Contract appendix: submitted ones, for the people who hold the contract approve right
    /// (the approve action's permission), except whoever submitted it.
    /// </summary>
    private async Task<List<Entry>> ContractAppendicesAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, "crm.contracts.view.all", ct)) return [];
        var waiting = await db.ContractAppendices.AsNoTracking()
            .Where(appendix => appendix.Status == ContractAppendixStatus.Submitted)
            .Select(appendix => new
            {
                appendix.Id,
                appendix.ContractId,
                appendix.Contract.ContractNumber,
                appendix.Contract.OperationalProjectId,
                appendix.VoNumber,
                appendix.Title,
                appendix.SubmittedAt,
                appendix.SubmittedByUserId,
            }).ToListAsync(ct);
        return waiting.Where(appendix => ApprovalDecisionRules.ContractAppendixMayBeDecidedBy(appendix.SubmittedByUserId, userId))
            .Select(appendix => new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.ContractAppendix,
                Id = appendix.Id,
                Code = $"{appendix.ContractNumber} · VO{appendix.VoNumber}",
                Title = appendix.Title,
                SubmittedAt = appendix.SubmittedAt,
                LinkUrl = $"/admin/contracts/{appendix.ContractId}",
            }, appendix.SubmittedByUserId)
            {
                RecordProjectIds = [appendix.OperationalProjectId],
            }).ToList();
    }

    // Work package records are decided with the work.packages.verify right (checked by the caller of these methods)
    // by the approver the sender chose, or the package lead for a record sent before that choice existed.

    private async Task<List<Entry>> InputPriceOffersAsync(int userId, CancellationToken ct)
    {
        var waiting = await db.ProcurementInputPriceOffers.AsNoTracking()
            .Where(offer => offer.Status == InputPriceOfferStatus.Submitted
                && (offer.ApprovalApproverUserId ?? offer.WorkPackage.LeadUserId) == userId
                && offer.WorkPackage.Purpose == WorkPackagePurpose.ProcurementInputPricing
                && offer.WorkPackage.Status != WorkPackageStatus.Completed && offer.WorkPackage.Status != WorkPackageStatus.Cancelled)
            .Select(offer => new
            {
                offer.Id,
                offer.WorkPackageId,
                offer.WorkPackage.Code,
                offer.WorkPackage.Name,
                VendorName = offer.Vendor.CompanyName,
                offer.SupplierReference,
                ProjectCode = offer.WorkPackage.OperationalProject != null ? offer.WorkPackage.OperationalProject.Code : null,
                offer.WorkPackage.OperationalProjectId,
                offer.SubmittedAt,
                offer.ApprovalApproverUserId,
                offer.WorkPackage.LeadUserId,
                offer.CreatedByUserId,
            }).ToListAsync(ct);
        return waiting
            .Where(offer => ApprovalDecisionRules.WorkPackageRecordMayBeDecidedBy(
                offer.ApprovalApproverUserId, offer.LeadUserId, offer.CreatedByUserId, userId))
            .Select(offer => new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.InputPriceOffer,
                Id = offer.Id,
                Code = offer.Code,
                // Several offers share one work package, so the supplier tells the rows apart.
                Title = $"{offer.Name} · {offer.VendorName} ({offer.SupplierReference})",
                ProjectCode = offer.ProjectCode,
                SubmittedAt = offer.SubmittedAt,
                LinkUrl = $"/admin/work-packages/{offer.WorkPackageId}",
            }, offer.CreatedByUserId)
            {
                WorkPackageId = offer.WorkPackageId,
                RecordProjectIds = [offer.OperationalProjectId],
            }).ToList();
    }

    private async Task<List<Entry>> FinanceReviewsAsync(int userId, CancellationToken ct)
    {
        var waiting = await db.DepartmentFinanceReviews.AsNoTracking()
            .Where(review => review.Status == FinanceReviewStatus.Submitted
                && (review.ApprovalApproverUserId ?? review.WorkPackage.LeadUserId) == userId
                && (review.WorkPackage.Purpose == WorkPackagePurpose.FinanceCommercialReview
                    || review.WorkPackage.Purpose == WorkPackagePurpose.FinanceTenderReview)
                && review.WorkPackage.Status != WorkPackageStatus.Completed && review.WorkPackage.Status != WorkPackageStatus.Cancelled)
            .Select(review => new
            {
                review.Id,
                review.WorkPackageId,
                review.WorkPackage.Code,
                review.WorkPackage.Name,
                ProjectCode = review.WorkPackage.OperationalProject != null ? review.WorkPackage.OperationalProject.Code : null,
                review.WorkPackage.OperationalProjectId,
                review.SubmittedAt,
                review.ApprovalApproverUserId,
                review.WorkPackage.LeadUserId,
                review.CreatedByUserId,
            }).ToListAsync(ct);
        return waiting
            .Where(review => ApprovalDecisionRules.WorkPackageRecordMayBeDecidedBy(
                review.ApprovalApproverUserId, review.LeadUserId, review.CreatedByUserId, userId))
            .Select(review => new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.FinanceReview,
                Id = review.Id,
                Code = review.Code,
                Title = review.Name,
                ProjectCode = review.ProjectCode,
                SubmittedAt = review.SubmittedAt,
                LinkUrl = $"/admin/work-packages/{review.WorkPackageId}",
            }, review.CreatedByUserId)
            {
                Key = review.WorkPackageId,
                WorkPackageId = review.WorkPackageId,
                RecordProjectIds = [review.OperationalProjectId],
            }).ToList();
    }

    private async Task<List<Entry>> WorkPackageBoqsAsync(int userId, CancellationToken ct)
    {
        var waiting = await db.ProjectBoqRevisions.AsNoTracking()
            .Where(revision => revision.Status == ProjectBoqRevisionStatus.Submitted && revision.SourceWorkPackageId != null
                && (revision.ApprovalApproverUserId ?? revision.SourceWorkPackage!.LeadUserId) == userId
                && revision.SourceWorkPackage!.Purpose == WorkPackagePurpose.ProcurementInputPricing
                && revision.SourceWorkPackage.Status != WorkPackageStatus.Completed
                && revision.SourceWorkPackage.Status != WorkPackageStatus.Cancelled)
            .Select(revision => new
            {
                revision.Id,
                PackageId = revision.SourceWorkPackageId!.Value,
                revision.SourceWorkPackage!.Code,
                revision.SourceWorkPackage.Name,
                revision.RevisionNumber,
                ProjectCode = revision.OperationalProject.Code,
                revision.OperationalProjectId,
                revision.SubmittedAt,
                revision.ApprovalApproverUserId,
                revision.SourceWorkPackage.LeadUserId,
                revision.PreparedByUserId,
            }).ToListAsync(ct);
        return waiting
            .Where(revision => ApprovalDecisionRules.WorkPackageRecordMayBeDecidedBy(
                revision.ApprovalApproverUserId, revision.LeadUserId, revision.PreparedByUserId, userId))
            .Select(revision => new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.WorkPackageBoq,
                Id = revision.Id,
                Code = revision.Code,
                Title = $"R{revision.RevisionNumber} · {revision.Name}",
                ProjectCode = revision.ProjectCode,
                SubmittedAt = revision.SubmittedAt,
                LinkUrl = $"/admin/work-packages/{revision.PackageId}",
            }, revision.PreparedByUserId)
            {
                WorkPackageId = revision.PackageId,
                RecordProjectIds = [revision.OperationalProjectId],
            }).ToList();
    }

    /// <summary>
    /// Completed tasks the person confirms as assigner (the task's approver, or the package lead),
    /// never their own work. Not an approval flow, so the client labels it "Chờ tôi xác nhận".
    /// </summary>
    private async Task<List<Entry>> TaskConfirmationsAsync(int userId, CancellationToken ct)
    {
        var waiting = await db.DepartmentWorkTasks.AsNoTracking()
            .Where(task => task.Status == WorkTaskStatus.Completed && task.DisabledAt == null && !task.Subtasks.Any()
                && task.WorkPackage.Status == WorkPackageStatus.Active
                && (task.ApproverUserId ?? task.WorkPackage.LeadUserId) == userId && task.AssigneeUserId != userId)
            .Select(task => new
            {
                task.Id,
                task.WorkPackageId,
                task.Title,
                task.WbsCode,
                task.AssigneeUserId,
                task.CompletedAt,
                PackageCode = task.WorkPackage.Code,
                ProjectCode = task.WorkPackage.OperationalProject != null ? task.WorkPackage.OperationalProject.Code : null,
                task.WorkPackage.OperationalProjectId,
            }).ToListAsync(ct);
        // The confirmer here is never the assignee, so every one of these tasks waits for confirmation
        // (DepartmentWorkPackageService.RequiresConfirmation).
        return waiting
            .Select(task => new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.TaskConfirmation,
                Id = task.Id,
                Code = $"{task.PackageCode} · {task.WbsCode}",
                Title = task.Title,
                ProjectCode = task.ProjectCode,
                SubmittedAt = task.CompletedAt,
                IsConfirmation = true,
                LinkUrl = $"/admin/work-packages/{task.WorkPackageId}?taskId={task.Id}",
            }, task.AssigneeUserId)
            {
                WorkPackageId = task.WorkPackageId,
                RecordProjectIds = [task.OperationalProjectId],
            }).ToList();
    }

    /// <summary>BOQ revision of a project (not of a work package): the project's PM or a member of BGĐ, with the BOQ approve right, never its author or sender.</summary>
    private async Task<List<Entry>> BoqRevisionsAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, "proc.boq.approve", ct)) return [];
        var board = await permissions.HasAsync(userId, ApprovalDecisionRules.OverLimitPermission, ct);
        var waiting = await db.ProjectBoqRevisions.AsNoTracking()
            .Where(revision => revision.Status == ProjectBoqRevisionStatus.Submitted && revision.SourceWorkPackageId == null
                && (board || revision.OperationalProject.ProjectManagerUserId == userId))
            .Select(revision => new
            {
                revision.Id,
                revision.OperationalProjectId,
                revision.RevisionNumber,
                ProjectCode = revision.OperationalProject.Code,
                ProjectName = revision.OperationalProject.Name,
                ProjectManagerUserId = revision.OperationalProject.ProjectManagerUserId,
                revision.SubmittedAt,
                revision.PreparedByUserId,
                revision.SubmittedByUserId,
            }).ToListAsync(ct);
        return waiting
            .Where(revision => ApprovalDecisionRules.ProjectRecordDecisionBlockOf(revision.ProjectManagerUserId, board,
                revision.PreparedByUserId, revision.SubmittedByUserId, false, userId) == ProjectRecordDecisionBlock.None)
            .Select(revision => new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.BoqRevision,
                Id = revision.Id,
                Code = $"BOQ R{revision.RevisionNumber}",
                Title = revision.ProjectName,
                ProjectCode = revision.ProjectCode,
                SubmittedAt = revision.SubmittedAt,
                LinkUrl = $"/admin/procurement-control/projects/{revision.OperationalProjectId}/boq/{revision.Id}",
            }, revision.PreparedByUserId)
            {
                OtherAuthors = [revision.SubmittedByUserId],
                ProjectId = revision.OperationalProjectId,
            }).ToList();
    }

    private async Task<List<Entry>> RfqSelectionsAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, RfqService.SelectionView, ct) ||
            (!await permissions.HasAsync(userId, RfqService.SelectionCheck, ct) &&
             !await permissions.HasAsync(userId, RfqService.SelectionWithin, ct) &&
             !await permissions.HasAsync(userId, RfqService.SelectionOver, ct))) return [];
        var waiting = await db.Rfqs.AsNoTracking().Include(rfq => rfq.OperationalProject)
            .Where(rfq => rfq.Status == RfqStatus.UnderEvaluation && rfq.AwardSnapshotJson != null &&
                rfq.OperationalProject.Status != OperationalProjectStatus.Completed &&
                rfq.OperationalProject.Status != OperationalProjectStatus.Cancelled).ToListAsync(ct);
        var result = new List<Entry>();
        foreach (var rfq in waiting)
        {
            if (RfqService.Pending(rfq.Status, rfq.AwardSnapshotJson) is not { } selection ||
                !await RfqService.MayDecideSelectionAsync(db, permissions, rfq, selection, userId, ct)) continue;
            result.Add(new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.RfqSelection,
                Id = rfq.Id,
                Code = rfq.Code,
                Title = rfq.Title,
                ProjectCode = rfq.OperationalProject.Code,
                SubmittedAt = selection.Current.StartedAt,
                LinkUrl = $"/admin/procurement-control/rfqs?projectId={rfq.OperationalProjectId}&rfqId={rfq.Id}",
            }, selection.SubmittedBy)
            {
                ProjectId = rfq.OperationalProjectId,
                OtherAuthors = [rfq.OwnerUserId, selection.CreatedBy, selection.CheckedBy,
                    selection.CheckedBy.HasValue ? selection.Check.ApproverUserId : selection.Approval.ApproverUserId],
            });
        }
        return result;
    }

    private async Task<List<Entry>> MaterialRequestsAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, "proc.material-requests.approve", ct)) return [];
        var board = await permissions.HasAsync(userId, ApprovalDecisionRules.OverLimitPermission, ct);
        var waiting = await db.MaterialRequests.AsNoTracking()
            .Where(request => request.Status == MaterialRequestStatus.Submitted
                && (request.ApprovalStepsJson != null || board ||
                    request.OperationalProject.ProjectManagerUserId == userId && !request.RequiresBoardApproval))
            .Select(request => new
            {
                Request = request,
                ProjectCode = request.OperationalProject.Code,
                ProjectName = request.OperationalProject.Name,
            }).ToListAsync(ct);
        var mine = new List<Entry>();
        foreach (var row in waiting)
        {
            var request = row.Request;
            if (!(await ResourceApprovalChain.MaterialRequestDeciderIdsAsync(db, permissions, request, ct, userId)).Contains(userId))
                continue;
            mine.Add(new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.MaterialRequest,
                Id = request.Id,
                Code = request.Code,
                Title = row.ProjectName,
                ProjectCode = row.ProjectCode,
                SubmittedAt = request.SubmittedAt,
                LinkUrl = $"/admin/procurement-control/projects/{request.OperationalProjectId}/material-requests/{request.Id}",
            }, request.SiteRequesterUserId)
            { ProjectId = request.OperationalProjectId });
        }
        return mine;
    }

    private async Task<List<Entry>> MaterialSiteChecksAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, "proc.material-requests.view", ct) ||
            !await permissions.HasAsync(userId, "proc.material-requests.site-check", ct)) return [];
        var waiting = await db.MaterialRequests.AsNoTracking()
            .Where(request => request.Status == MaterialRequestStatus.PendingSiteCheck && request.SiteRequesterUserId != userId)
            .Select(request => new
            {
                request.Id,
                request.Code,
                request.SubmittedAt,
                request.SiteRequesterUserId,
                request.OperationalProjectId,
                ProjectCode = request.OperationalProject.Code,
                ProjectName = request.OperationalProject.Name,
            }).ToListAsync(ct);
        var mine = new List<Entry>();
        foreach (var project in waiting.GroupBy(x => x.OperationalProjectId))
        {
            if (await QaQcAcceptanceService.SiteManagerOfAsync(db, project.Key, ct) != userId) continue;
            mine.AddRange(project.Select(request => new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.MaterialRequestSiteCheck,
                Id = request.Id,
                Code = request.Code,
                Title = request.ProjectName,
                ProjectCode = request.ProjectCode,
                SubmittedAt = request.SubmittedAt,
                LinkUrl = $"/admin/procurement-control/projects/{request.OperationalProjectId}/material-requests/{request.Id}",
            }, request.SiteRequesterUserId)
            { ProjectId = request.OperationalProjectId }));
        }
        return mine;
    }

    private async Task<List<Entry>> ResourceRequestStepsAsync(int userId, bool check, CancellationToken ct)
    {
        var permission = check ? "construction.resource-request.site-check" : "construction.resource-request.approve";
        if (!await permissions.HasAsync(userId, "construction.resource-request.view", ct) ||
            !await permissions.HasAsync(userId, permission, ct)) return [];
        var status = check ? ConstructionReviewStatus.PendingResourceSiteCheck : ConstructionReviewStatus.PendingResourceApproval;
        var waiting = await db.ConstructionResourceRequests.AsNoTracking()
            .Where(x => x.ArchivedAt == null && x.Status == status && x.CreatedByUserId != userId && x.LastEditedByUserId != userId)
            .Select(x => new
            {
                x.Id,
                x.OperationalProjectId,
                x.Code,
                x.SubmittedAt,
                x.CreatedByUserId,
                x.LastEditedByUserId,
                x.ApprovalStepsJson,
                x.RequiresBoardApproval,
                x.OperationalProject.Name,
                ProjectCode = x.OperationalProject.Code,
            }).ToListAsync(ct);
        var mine = new List<Entry>();
        foreach (var project in waiting.GroupBy(x => x.OperationalProjectId))
        {
            if (check && await QaQcAcceptanceService.SiteManagerOfAsync(db, project.Key, ct) != userId) continue;
            foreach (var row in project)
            {
                var step = QuoteApprovalChain.Read(row.ApprovalStepsJson).ElementAtOrDefault(check ? 0 : 1);
                if (!check && (step?.ApproverUserId != userId || !await ResourceApprovalChain.MayDecideAsync(db, permissions,
                        ResourceApprovalChain.ConstructionModule, project.Key, userId, row.RequiresBoardApproval,
                        step.RuleKey, [row.CreatedByUserId, row.LastEditedByUserId], ct)))
                    continue;
                mine.Add(new Entry(new PendingApprovalItemResponse
                {
                    Source = check ? PendingApprovalSources.ResourceRequestSiteCheck : PendingApprovalSources.ResourceRequestApproval,
                    Id = row.Id,
                    Title = row.Name,
                    Code = row.Code,
                    ProjectCode = row.ProjectCode,
                    StepName = step?.Name,
                    SubmittedAt = step?.StartedAt ?? row.SubmittedAt,
                    LinkUrl = $"/admin/construction/bch/resource-requests?projectId={row.OperationalProjectId}",
                }, row.CreatedByUserId)
                { ProjectId = row.OperationalProjectId });
            }
        }
        return mine;
    }

    private async Task<List<Entry>> FineStepsAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, "construction.hse.fine.approve", ct)) return [];
        var waiting = await db.HseFines.AsNoTracking().Include(x => x.HseViolation)
            .Where(x => x.ApproverUserId == userId &&
                (x.Status == HseFineStatus.PendingApproval || x.Status == HseFineStatus.Disputed)).ToListAsync(ct);
        var access = new ProjectAccessService(db, permissions);
        var result = new List<Entry>();
        foreach (var fine in waiting)
        {
            if (!await HseFineService.CanDecideAsync(db, permissions, access, fine, userId, ct)) continue;
            var violation = fine.HseViolation;
            result.Add(new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.HseFine,
                Id = fine.Id,
                Code = violation.Code,
                Title = fine.StepName!,
                StepName = fine.StepName,
                SubmittedAt = fine.SubmittedAt,
                LinkUrl = $"/admin/construction/hse?projectId={violation.OperationalProjectId}&violationId={violation.Id}&fineId={fine.Id}",
            }, fine.ProposedByUserId)
            {
                ProjectId = violation.OperationalProjectId,
                OtherAuthors = [violation.CreatedByUserId, violation.ReportedByUserId],
            });
        }
        return result;
    }

    /// <summary>A QS batch waiting for the person picked at its current step: Phòng CM checks, then the PM approves.</summary>
    private async Task<List<Entry>> QsBatchStepsAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, "construction.qs.view", ct)) return [];
        var checks = await permissions.HasAsync(userId, "construction.qs.cm-review", ct);
        var approves = await permissions.HasAsync(userId, "construction.qs.approve", ct);
        if (!checks && !approves) return [];
        var waiting = await db.ConstructionQsBatches.AsNoTracking()
            .Where(x => x.ArchivedAt == null && x.ApprovalStepsJson != null &&
                (x.Status == ConstructionReviewStatus.PendingCmReview && checks ||
                    x.Status == ConstructionReviewStatus.PendingQsPmApproval && approves) &&
                x.CreatedByUserId != userId && x.LastEditedByUserId != userId && x.CmReviewedByUserId != userId)
            .Select(x => new
            {
                x.Id,
                x.OperationalProjectId,
                x.Code,
                x.Description,
                x.Status,
                x.CreatedByUserId,
                x.LastEditedByUserId,
                x.CmReviewedByUserId,
                x.ApprovalStepsJson,
                x.ApprovalHistoryJson,
                ProjectCode = db.OperationalProjects.Where(project => project.Id == x.OperationalProjectId).Select(project => project.Code).FirstOrDefault(),
                ProjectManagerUserId = db.OperationalProjects.Where(project => project.Id == x.OperationalProjectId).Select(project => project.ProjectManagerUserId).FirstOrDefault(),
            }).ToListAsync(ct);
        var mine = new List<Entry>();
        var access = new ProjectAccessService(db, permissions);
        foreach (var row in waiting)
        {
            var index = row.Status == ConstructionReviewStatus.PendingCmReview ? 0 : 1;
            var steps = QuoteApprovalChain.Read(row.ApprovalStepsJson);
            // The last step belongs to whoever manages the project now, and never to a past author.
            var authors = ConstructionOperationsService.QsAuthorsIn(ResourceApprovalChain.History(row.ApprovalHistoryJson)).ToList();
            if (steps.Count != 2 || steps[index].ApproverUserId != userId || authors.Contains(userId) ||
                index == 1 && row.ProjectManagerUserId != userId ||
                !await access.CanViewOperationalProjectAsync(userId, row.OperationalProjectId, ct)) continue;
            var step = steps[index];
            // Someone moved out of the step's role can no longer decide, so nothing waits for them.
            if ((await QuoteApprovalChain.CanDecideAsync(db, permissions, [(userId, step.RuleKey)],
                ["construction.qs.view", index == 0 ? "construction.qs.cm-review" : "construction.qs.approve"], ct)).Count == 0)
                continue;
            mine.Add(new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.QsBatch,
                Id = row.Id,
                Title = row.Description,
                Code = row.Code,
                ProjectCode = row.ProjectCode,
                StepNameKey = index == 0 ? "construction.qs.approval.step.cm" : "construction.qs.approval.step.pm",
                SubmittedAt = step.StartedAt,
                LinkUrl = $"/admin/construction/bch/qs?projectId={row.OperationalProjectId}&batchId={row.Id}#qs-{row.Id}",
            }, row.CreatedByUserId)
            {
                ProjectId = row.OperationalProjectId,
                OtherAuthors = [row.LastEditedByUserId, row.CmReviewedByUserId, index == 0 ? steps[1].ApproverUserId : null,
                    .. authors.Cast<int?>()],
            });
        }
        return mine;
    }

    /// <summary>Variation order waiting for Phòng CM to check it (the cm-review right), except for its preparer.</summary>
    private async Task<List<Entry>> VariationOrderChecksAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, "construction.variation-orders.cm-review", ct)) return [];
        var waiting = await db.VariationOrders.AsNoTracking()
            .Where(order => order.Status == VariationOrderStatus.Submitted)
            .Select(order => new
            {
                order.Id,
                order.Number,
                order.Title,
                order.OperationalProjectId,
                ProjectCode = order.OperationalProject.Code,
                order.SubmittedAt,
                order.PreparedByUserId,
            }).ToListAsync(ct);
        return waiting
            .Where(order => ApprovalDecisionRules.VariationOrderMayBeChecked(order.PreparedByUserId, userId))
            .Select(order => VariationOrderEntry(PendingApprovalSources.VariationOrderCheck, order.Id, order.Number, order.Title,
                order.OperationalProjectId, order.ProjectCode, order.SubmittedAt, order.PreparedByUserId)).ToList();
    }

    /// <summary>Checked variation order: the PM within limit B, holders of the over-limit right above it.</summary>
    private async Task<List<Entry>> VariationOrderDecisionsAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, "construction.variation-orders.approve", ct)) return [];
        var board = await permissions.HasAsync(userId, VariationOrderService.OverLimitPermission, ct);
        var waiting = await db.VariationOrders.AsNoTracking()
            .Where(order => order.Status == VariationOrderStatus.Checked)
            .Select(order => new
            {
                order.Id,
                order.Number,
                order.Title,
                order.OperationalProjectId,
                ProjectCode = order.OperationalProject.Code,
                ProjectManagerUserId = order.OperationalProject.ProjectManagerUserId,
                order.CheckedAt,
                order.PreparedByUserId,
                order.CheckedByUserId,
                order.RequiresBoardApproval,
            }).ToListAsync(ct);
        return waiting
            .Where(order => ApprovalDecisionRules.VariationOrderDecisionBlockOf(order.PreparedByUserId, order.CheckedByUserId,
                order.RequiresBoardApproval, board, order.ProjectManagerUserId, userId) == VariationOrderDecisionBlock.None)
            .Select(order => VariationOrderEntry(PendingApprovalSources.VariationOrder, order.Id, order.Number, order.Title,
                order.OperationalProjectId, order.ProjectCode, order.CheckedAt, order.PreparedByUserId) with
            {
                OtherAuthors = [order.CheckedByUserId],
            }).ToList();
    }

    /// <summary>Extension request (PH-09) sent to the PM of its project, who holds the approve right.</summary>
    private async Task<List<Entry>> ScheduleExtensionDecisionsAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, ScheduleExtensionService.ApprovePermission, ct)) return [];
        var waiting = await db.ScheduleExtensionRequests.AsNoTracking()
            .Where(request => request.Status == ScheduleExtensionStatus.Submitted
                && request.RequestedByUserId != userId && request.OperationalProject.ProjectManagerUserId == userId
                // A closed project refuses the decision, so its requests leave the queue.
                && request.OperationalProject.Status != OperationalProjectStatus.Completed
                && request.OperationalProject.Status != OperationalProjectStatus.Cancelled)
            .Select(request => new
            {
                request.Id,
                request.Number,
                request.OperationalProjectId,
                ProjectCode = request.OperationalProject.Code,
                TaskName = request.ConstructionTask.Name,
                request.SubmittedAt,
                request.RequestedByUserId,
            }).ToListAsync(ct);
        return waiting.Select(request => new Entry(new PendingApprovalItemResponse
        {
            Source = PendingApprovalSources.ScheduleExtension,
            Id = request.Id,
            Code = ScheduleExtensionService.Code(request.Number),
            Title = request.TaskName,
            ProjectCode = request.ProjectCode,
            SubmittedAt = request.SubmittedAt,
            LinkUrl = ScheduleExtensionService.LinkPath(request.OperationalProjectId, request.Id),
        }, request.RequestedByUserId)
        {
            ProjectId = request.OperationalProjectId,
        }).ToList();
    }

    /// <summary>QA/QC dossier waiting for the site commander (CHT) of its project.</summary>
    private async Task<List<Entry>> QaQcSiteChecksAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, "construction.qa-qc.site-check", ct)) return [];
        var waiting = await QaQcDossiersIn(QaQcDossierStatus.PendingSiteCheck, ct);
        var mine = new List<Entry>();
        foreach (var projectId in waiting.Select(item => item.ProjectId).Distinct())
        {
            if (await QaQcAcceptanceService.SiteManagerOfAsync(db, projectId, ct) != userId) continue;
            mine.AddRange(waiting.Where(item => item.ProjectId == projectId).Select(item => QaQcEntry(PendingApprovalSources.QaQcSiteCheck, item, "/admin/construction/bch/qa-qc"))
                .Where(entry => !entry.IsAuthor(userId)));
        }
        return mine;
    }
    /// <summary>QA/QC dossier that passed the site check and waits for Phòng CM.</summary>
    private async Task<List<Entry>> QaQcCmReviewsAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, "construction.qa-qc.cm-review", ct)) return [];
        return (await QaQcDossiersIn(QaQcDossierStatus.PendingCm, ct))
            .Select(item => QaQcEntry(PendingApprovalSources.QaQcCmReview, item, "/admin/construction/cm/quality"))
            .Where(entry => !entry.IsAuthor(userId)).ToList();
    }
    private async Task<List<QaQcWaiting>> QaQcDossiersIn(QaQcDossierStatus status, CancellationToken ct) =>
        await db.QaQcDossiers.AsNoTracking().Where(item => item.ArchivedAt == null && item.Status == status)
            .Join(db.OperationalProjects, item => item.OperationalProjectId, project => project.Id,
                (item, project) => new QaQcWaiting(item.Id, item.Code, item.Title, project.Id, project.Code,
                    item.SubmittedAt, item.CreatedByUserId, item.LastEditedByUserId)).ToListAsync(ct);
    private static Entry QaQcEntry(string source, QaQcWaiting item, string page) => new(new PendingApprovalItemResponse
    {
        Source = source,
        Id = item.Id,
        Code = item.Code,
        Title = item.Title,
        ProjectCode = item.ProjectCode,
        SubmittedAt = item.SubmittedAt,
        LinkUrl = $"{page}?projectId={item.ProjectId}",
    }, item.CreatedByUserId)
    {
        ProjectId = item.ProjectId,
        OtherAuthors = [item.LastEditedByUserId],
    };
    private sealed record QaQcWaiting(int Id, string Code, string Title, int ProjectId, string ProjectCode, DateTime? SubmittedAt,
        int CreatedByUserId, int LastEditedByUserId);
    private static Entry VariationOrderEntry(string source, int id, int number, string title, int projectId, string projectCode,
        DateTime? since, int preparedByUserId) => new(new PendingApprovalItemResponse
        {
            Source = source,
            Id = id,
            Code = VariationOrderService.Code(number),
            Title = title,
            ProjectCode = projectCode,
            SubmittedAt = since,
            LinkUrl = VariationOrderEmails.LinkPath(projectId, id),
        }, preparedByUserId)
        {
            ProjectId = projectId,
        };

    /// <summary>Design task: the inbox query the design approvals page already uses.</summary>
    private async Task<List<Entry>> DesignTasksAsync(int userId, CancellationToken ct) =>
        (await designInbox.PendingTasks(userId)
            .Select(task => new
            {
                task.Id,
                task.Code,
                task.Name,
                task.OperationalProjectId,
                task.DesignProjectId,
                ProjectCode = task.DesignProject.ProjectCode,
                task.SubmittedAt,
                task.SubmittedByUserId,
            }).ToListAsync(ct))
        .Select(task => new Entry(new PendingApprovalItemResponse
        {
            Source = PendingApprovalSources.DesignTask,
            Id = task.Id,
            Code = task.Code,
            Title = task.Name,
            ProjectCode = task.ProjectCode,
            SubmittedAt = task.SubmittedAt,
            LinkUrl = "/admin/design-approvals",
        }, task.SubmittedByUserId)
        {
            ProjectId = task.OperationalProjectId,
            DesignProjectId = task.DesignProjectId,
            // The design approvals inbox lists the approver's own tasks only.
            OnBehalfLinkUrl = $"/admin/design-projects/{task.DesignProjectId}?tab=schedule",
        }).ToList();

    /// <summary>Internal design review sent to the person for comments, except to its own design manager.</summary>
    private async Task<List<Entry>> DesignReviewsAsync(int userId, CancellationToken ct) =>
        (await designInbox.PendingReviews(userId)
            .Where(review => review.DesignManagerUserId != userId)
            .Select(review => new
            {
                review.Id,
                review.DesignProjectId,
                review.Title,
                ProjectCode = review.DesignProject.ProjectCode,
                review.DesignProject.OperationalProjectId,
                review.InternalSubmittedAt,
                review.DesignManagerUserId,
            }).ToListAsync(ct))
        .Select(review => new Entry(new PendingApprovalItemResponse
        {
            Source = PendingApprovalSources.DesignReview,
            Id = review.Id,
            Code = review.ProjectCode,
            Title = review.Title,
            ProjectCode = review.ProjectCode,
            SubmittedAt = review.InternalSubmittedAt,
            LinkUrl = $"/admin/design-reviews/{review.DesignProjectId}?reviewId={review.Id}",
        }, review.DesignManagerUserId)
        {
            RecordProjectIds = [review.OperationalProjectId],
        }).ToList();

    private async Task<List<Entry>> QuantityPlansAsync(int userId, CancellationToken ct)
    {
        if (!await QuantityPlanService.MayApproveAsync(permissions, userId, ct)) return [];
        var open = await db.ConstructionQuantityPlans.AsNoTracking()
            .Where(x => (x.Status == QuantityPlanStatus.PendingApproval || x.Status == QuantityPlanStatus.Draft)
                && x.OperationalProject.ProjectManagerUserId == userId)
            .OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Id)
            .Include(x => x.OperationalProject).ToListAsync(ct);
        var entries = new List<Entry>();
        var byProject = open.ToLookup(x => x.OperationalProjectId);
        foreach (var plan in open.Where(x => x.Status == QuantityPlanStatus.PendingApproval))
        {
            // A merger can leave an older pending version behind the draft now shown for the table.
            var projectPlans = byProject[plan.OperationalProjectId];
            if (projectPlans.First().Id != plan.Id)
            {
                var scope = await comparison.PlanScopeAsync(plan.OperationalProjectId, plan.ContractId, true, ct);
                if (projectPlans.First(x => scope.Owns(x.ContractId)).Id != plan.Id) continue;
            }
            var editors = QuantityPlanRules.Editors(plan);
            if (!ApprovalDecisionRules.QuantityPlanApproverMayDecide(plan.OperationalProject.ProjectManagerUserId,
                    editors, plan.SubmittedByUserId, userId)) continue;
            entries.Add(new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.QuantityPlan,
                Id = plan.Id,
                Code = $"KH v{plan.Version}",
                Title = plan.OperationalProject.Name,
                ProjectCode = plan.OperationalProject.Code,
                SubmittedAt = plan.SubmittedAt,
                LinkUrl = QuantityPlanService.Link(plan.OperationalProjectId, plan.ContractId),
            }, plan.SubmittedByUserId)
            {
                OtherAuthors = editors.Select(x => (int?)x).ToList(),
                ProjectId = plan.OperationalProjectId,
            });
        }
        return entries;
    }

    private async Task<List<Entry>> PreparationChangesAsync(int userId, CancellationToken ct)
    {
        var rows = await db.ConstructionPreparationChanges.AsNoTracking()
            .Where(x => x.Status == ConstructionPreparationChange.Pending && x.ApproverUserId == userId)
            .Select(x => new
            {
                x.Id,
                x.SubmittedAt,
                x.SubmittedByUserId,
                x.ApproverUserId,
                x.BasePreparation.Version,
                x.OperationalProjectId,
                x.OperationalProject.ProjectManagerUserId,
                x.OperationalProject.Name,
                x.OperationalProject.Code
            }).ToListAsync(ct);
        if (rows.Count == 0 || !await db.Users.AnyAsync(x => x.Id == userId && x.IsActive, ct) ||
            !await permissions.HasAsync(userId, ConstructionPreparationChangeService.View, ct)) return [];
        return rows.Where(x => ApprovalDecisionRules.CmBaselineApproverMayDecide(
            x.ApproverUserId, x.ProjectManagerUserId, x.SubmittedByUserId, userId))
            .Select(x => new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.CmPreparationChange,
                Id = x.Id,
                Code = $"CM v{x.Version + 1}",
                Title = x.Name,
                ProjectCode = x.Code,
                SubmittedAt = x.SubmittedAt,
                LinkUrl = ConstructionPreparationChangeNotifier.LinkPath(x.OperationalProjectId)
            }, x.SubmittedByUserId)
            { ProjectId = x.OperationalProjectId }).ToList();
    }

    /// <summary>CM schedule baseline: the PM named on it, while they are still the project's PM.</summary>
    private async Task<List<Entry>> CmSchedulesAsync(int userId, CancellationToken ct)
    {
        var waiting = await db.CmScheduleBaselines.AsNoTracking()
            .Where(baseline => baseline.Status == "PendingApproval" && baseline.ApproverUserId == userId)
            .Select(baseline => new
            {
                baseline.Id,
                baseline.Version,
                baseline.OperationalProjectId,
                ProjectCode = baseline.OperationalProject.Code,
                ProjectName = baseline.OperationalProject.Name,
                ProjectManagerUserId = baseline.OperationalProject.ProjectManagerUserId,
                baseline.ApproverUserId,
                baseline.CreatedByUserId,
                baseline.SubmittedByUserId,
                baseline.CreatedAt,
            }).ToListAsync(ct);
        return waiting
            .Where(baseline => ApprovalDecisionRules.CmBaselineApproverMayDecide(
                baseline.ApproverUserId, baseline.ProjectManagerUserId, baseline.CreatedByUserId,
                userId, baseline.SubmittedByUserId))
            .Select(baseline => new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.CmSchedule,
                Id = baseline.Id,
                Code = $"CM v{baseline.Version}",
                Title = baseline.ProjectName,
                ProjectCode = baseline.ProjectCode,
                SubmittedAt = baseline.CreatedAt,
                LinkUrl = $"/admin/construction/cm/schedule?projectId={baseline.OperationalProjectId}",
            }, baseline.SubmittedByUserId ?? baseline.CreatedByUserId)
            {
                OtherAuthors = [baseline.CreatedByUserId],
                ProjectId = baseline.OperationalProjectId,
            }).ToList();
    }

    /// <summary>Master schedule revision: the approver named on it, while the project's rule still names them eligible.</summary>
    private async Task<List<Entry>> ProjectSchedulesAsync(int userId, CancellationToken ct)
    {
        var waiting = await db.ProjectScheduleRevisions.AsNoTracking()
            .Where(revision => revision.Status == ProjectScheduleRevisionStatus.PendingApproval
                && revision.ApproverUserId == userId && revision.SubmittedByUserId != userId)
            .Select(revision => new
            {
                revision.Id,
                revision.Version,
                revision.OperationalProjectId,
                ProjectCode = revision.OperationalProject.Code,
                ProjectName = revision.OperationalProject.Name,
                revision.SubmittedAt,
                revision.SubmittedByUserId,
            }).ToListAsync(ct);
        var entries = new List<Entry>();
        // Whether the caller may approve depends on the project, not the revision: one check per project.
        var eligibleByProject = new Dictionary<int, bool>();
        foreach (var revision in waiting)
        {
            if (!eligibleByProject.TryGetValue(revision.OperationalProjectId, out var eligible))
                eligibleByProject[revision.OperationalProjectId] = eligible =
                    await ProjectScheduleService.IsEligibleApproverAsync(db, permissions, revision.OperationalProjectId, userId, ct);
            if (!eligible) continue;
            entries.Add(new Entry(new PendingApprovalItemResponse
            {
                Source = PendingApprovalSources.ProjectSchedule,
                Id = revision.Id,
                Code = $"v{revision.Version}",
                Title = revision.ProjectName,
                ProjectCode = revision.ProjectCode,
                SubmittedAt = revision.SubmittedAt,
                LinkUrl = $"/admin/operational-projects/{revision.OperationalProjectId}?tab=schedule",
            }, revision.SubmittedByUserId)
            {
                ProjectId = revision.OperationalProjectId,
            });
        }
        return entries;
    }

    private async Task<List<Entry>> ProjectClosuresAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, ProjectClosureService.ApprovePermission, ct)) return [];
        var waiting = await db.ProjectClosureGates.AsNoTracking()
            .Where(gate => gate.Status == ProjectClosureGateStatus.Pending
                && gate.ApproverUserId == userId && gate.SubmittedByUserId != userId)
            .Select(gate => new
            {
                gate.Id,
                gate.Gate,
                gate.OperationalProjectId,
                ProjectCode = gate.OperationalProject.Code,
                ProjectName = gate.OperationalProject.Name,
                gate.SubmittedAt,
                gate.SubmittedByUserId,
            }).ToListAsync(ct);
        return waiting.Select(gate => new Entry(new PendingApprovalItemResponse
        {
            Source = PendingApprovalSources.ProjectClosure,
            Id = gate.Id,
            Code = $"G{(int)gate.Gate}",
            Title = gate.ProjectName,
            ProjectCode = gate.ProjectCode,
            SubmittedAt = gate.SubmittedAt,
            StepNameKey = ProjectClosureService.GateNameKey(gate.Gate),
            LinkUrl = $"/admin/operational-projects/{gate.OperationalProjectId}?tab=closure",
        }, gate.SubmittedByUserId)
        {
            ProjectId = gate.OperationalProjectId,
        }).ToList();
    }

    /// <summary>One entry per run that still has a line waiting for the person the accountant picked.</summary>
    private async Task<List<Entry>> PaymentBatchesAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, PaymentBatchService.ApprovePermission, ct)) return [];
        var waiting = await db.PaymentBatches.AsNoTracking()
            .Where(batch => batch.ApproverUserId == userId && batch.SubmittedByUserId != userId &&
                batch.Items.Any(item => item.Decision == null &&
                    item.PaymentRequest.RevisionNumber == item.RevisionNumber &&
                    item.PaymentRequest.Status == PaymentRequestStatus.ReadyForApproval))
            .Select(batch => new
            {
                batch.Id,
                batch.Code,
                batch.PayDate,
                batch.SubmittedAt,
                batch.SubmittedByUserId,
                ProjectIds = batch.Items.Where(item => item.Decision == null).Select(item => (int?)item.OperationalProjectId).ToList(),
            })
            .ToListAsync(ct);
        return waiting.Select(batch => new Entry(new PendingApprovalItemResponse
        {
            Source = PendingApprovalSources.PaymentBatch,
            Id = batch.Id,
            Code = batch.Code,
            Title = batch.PayDate.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture),
            SubmittedAt = batch.SubmittedAt,
            LinkUrl = PaymentBatchService.LinkOf(batch.Id),
        }, batch.SubmittedByUserId)
        {
            RecordProjectIds = batch.ProjectIds,
        }).ToList();
    }

    private async Task<List<Entry>> EquipmentTransfersAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, EquipmentRules.ConfirmPermission, ct)) return [];
        var waiting = await db.EquipmentTransfers.AsNoTracking()
            .Where(transfer => transfer.Status == EquipmentTransferStatus.Pending
                && transfer.ConfirmerUserId == userId && transfer.CreatedByUserId != userId)
            .Select(transfer => new
            {
                transfer.Id,
                transfer.EquipmentId,
                transfer.Equipment.Code,
                transfer.Equipment.Name,
                ProjectCode = transfer.ToProject == null ? null : transfer.ToProject.Code,
                transfer.ToProjectId,
                transfer.CreatedAt,
                transfer.CreatedByUserId,
            }).ToListAsync(ct);
        return waiting.Select(transfer => new Entry(new PendingApprovalItemResponse
        {
            Source = PendingApprovalSources.EquipmentTransfer,
            Id = transfer.Id,
            Code = transfer.Code,
            Title = transfer.Name,
            ProjectCode = transfer.ProjectCode,
            SubmittedAt = transfer.CreatedAt,
            StepNameKey = "equipment.action.confirmReceipt",
            LinkUrl = $"/admin/equipment?id={transfer.EquipmentId}",
        }, transfer.CreatedByUserId)
        {
            RecordProjectIds = [transfer.ToProjectId],
        }).ToList();
    }

    private static string? CurrentStepName(string? stepsJson, int? stepIndex)
    {
        var steps = QuoteApprovalChain.Read(stepsJson);
        return stepIndex is int index && index >= 0 && index < steps.Count ? steps[index].Name : null;
    }
}
