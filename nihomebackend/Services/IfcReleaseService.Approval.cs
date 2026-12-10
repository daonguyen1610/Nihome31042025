using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// The approval of an IFC release: Draft → PendingCheck → PendingApproval → Released, following the
/// "design.shop / issue-for-construction" workflow. Chủ nhiệm and PM chính are read live; the PM decides last.
/// </summary>
public partial class IfcReleaseService
{
    public const string ApprovalRequestedTemplateCode = "design-ifc.approval-requested";
    public const string ReturnedTemplateCode = "design-ifc.returned";
    private const string EntityType = "IfcRelease";
    private static readonly string[] ApproverPermissions = ["design.ifc.release"];

    private sealed record ReleasePeople(int? DesignManagerUserId, int? ProjectManagerUserId, string ProjectCode);

    private sealed record Person(int Id, string Name, bool Active, bool Permitted)
    {
        public string? Ineligibility => !Active ? "Inactive" : !Permitted ? "NoPermission" : null;
    }

    private sealed record PreparedChain(IfcChain Chain, IReadOnlyDictionary<int, Person> People,
        IReadOnlyDictionary<int, IReadOnlyList<QuoteApprovalCandidateResponse>> Candidates);

    public async Task<IfcReleaseApprovalChainResponse?> ApprovalChainAsync(int id, int callerUserId,
        CancellationToken ct = default)
    {
        var entity = await db.IfcReleases.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (entity is null) return null;
        var authors = AuthorsOf(entity.CreatedByUserId, callerUserId);
        var prepared = await PrepareChainAsync(entity.DesignProjectId, authors, chosen: null, ct);
        var excluded = authors.Concat(prepared.Chain.Steps
                .Where(s => s.Kind != IfcStepKind.Chosen && s.ApproverUserId.HasValue)
                .Select(s => s.ApproverUserId!.Value))
            .ToHashSet();
        var problems = prepared.Chain.Problems.Concat(EligibilityProblems(prepared)).ToList();
        return new IfcReleaseApprovalChainResponse
        {
            Steps = prepared.Chain.Steps.Select(s => new IfcReleaseChainStepResponse
            {
                Order = s.Configured.Order,
                Name = s.Configured.Name,
                RoleCode = s.Configured.RoleCode,
                SlaHours = s.Configured.SlaHours,
                Kind = s.Kind.ToString(),
                ApproverUserId = s.ApproverUserId,
                ApproverName = NameOf(prepared.People, s.ApproverUserId),
                Skipped = s.Skipped,
                Candidates = s.Kind == IfcStepKind.Chosen && prepared.Candidates.TryGetValue(s.Configured.Order, out var people)
                    ? people.Where(c => !excluded.Contains(c.Id))
                        .Select(c => new IfcReleaseChainCandidateResponse { UserId = c.Id, Name = c.Name }).ToList()
                    : [],
            }).ToList(),
            Blockers = problems.Select(problem =>
            {
                var personName = NameOf(prepared.People, problem.PersonUserId);
                var reason = ReasonOf(prepared, problem);
                return new IfcReleaseChainBlockerResponse
                {
                    Code = problem.Code,
                    Message = MessageOf(problem.Code, problem.StepName, personName, reason),
                    StepName = problem.StepName,
                    PersonName = personName,
                    Reason = reason,
                };
            }).ToList(),
        };
    }

    public async Task<IfcReleaseResponse> SubmitAsync(int id, SubmitIfcReleaseRequest request, int callerUserId,
        CancellationToken ct = default)
    {
        var entity = await LoadForDecisionAsync(id, request.RowVersion, ct);
        EnsureDraft(entity, "gửi duyệt");
        await CheckReleasableAsync(entity, ct);

        var authors = AuthorsOf(entity.CreatedByUserId, callerUserId);
        var prepared = await PrepareChainAsync(entity.DesignProjectId, authors, request.ApproverUserIds ?? [], ct);
        if (prepared.Chain.Problems.Concat(EligibilityProblems(prepared)).FirstOrDefault() is { } problem)
            throw Refusal(problem.Code, problem.StepName, NameOf(prepared.People, problem.PersonUserId),
                ReasonOf(prepared, problem));

        var now = DateTime.UtcNow;
        var steps = prepared.Chain.Steps.Where(s => !s.Skipped)
            .Select(s => new QuoteApprovalStep(s.Configured.Order, s.Configured.Name, s.Configured.RoleCode, null,
                s.Configured.SlaHours, s.ApproverUserId!.Value, NameOf(prepared.People, s.ApproverUserId) ?? "",
                null, null))
            .ToList();
        await EnsureHoldersReachableAsync(steps, entity.DesignProjectId, ct);
        steps[0] = steps[0] with { StartedAt = now };
        entity.ApprovalStepsJson = QuoteApprovalChain.Write(steps);
        entity.ApprovalStepIndex = 0;
        entity.Status = ApprovalDecisionRules.IfcStatusAt(0, steps.Count);
        entity.SubmittedByUserId = callerUserId;
        entity.SubmittedAt = now;
        Touch(entity, callerUserId, now);
        AddDecision(entity, IfcReleaseDecisionActions.Submit, null, callerUserId, null, null, now);
        await QueueRequestEmailAsync(entity, steps[0], callerUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        logger.LogInformation("IfcRelease {Id} submitted for approval by user {UserId}", entity.Id, callerUserId);
        await NotifyApprovalRequestedAsync(entity, steps[0], callerUserId, ct);
        return (await GetAsync(id, ct, callerUserId))!;
    }

    /// <summary>
    /// The current step is approved. <paramref name="holderUserId"/> holds the step;
    /// <paramref name="clickerUserId"/> is the same person, or their delegate. The last step releases the packet.
    /// </summary>
    public async Task<IfcReleaseResponse> ApproveAsync(int id, IfcReleaseDecisionRequest request, int holderUserId,
        int clickerUserId, CancellationToken ct = default)
    {
        var entity = await LoadForDecisionAsync(id, request.RowVersion, ct);
        var (steps, index) = CurrentStep(entity);
        var step = steps[index];
        var people = await ReleasePeopleAsync(entity.DesignProjectId, ct);
        await EnsureMayDecideAsync(entity, step, people, holderUserId, clickerUserId, ct);

        var now = DateTime.UtcNow;
        var last = index == steps.Count - 1;
        if (!last) await EnsureHoldersReachableAsync([steps[index + 1]], entity.DesignProjectId, ct);
        var replaced = new List<ShopDrawing>();
        if (last)
        {
            // Everything checked at send is checked again: files, client approval and recipients may have moved.
            var hashes = await CheckReleasableAsync(entity, ct);
            Publish(entity, hashes, clickerUserId, now);
            replaced = await ExpireReplacedAsync(entity, now, ct);
        }
        var clicker = (await PeopleAsync([clickerUserId], ct)).GetValueOrDefault(clickerUserId);
        steps[index] = step with { DecidedAt = now, ApproverUserId = clickerUserId, ApproverName = clicker?.Name ?? "" };
        if (!last) steps[index + 1] = steps[index + 1] with { StartedAt = now };
        entity.ApprovalStepsJson = QuoteApprovalChain.Write(steps);
        entity.ApprovalStepIndex = last ? null : index + 1;
        if (!last) entity.Status = ApprovalDecisionRules.IfcStatusAt(index + 1, steps.Count);
        Touch(entity, clickerUserId, now);
        AddDecision(entity, IfcReleaseDecisionActions.Approve, step, clickerUserId,
            holderUserId == clickerUserId ? null : holderUserId, null, now);
        if (last)
            await QueueResultEmailAsync(IfcReleaseEmails.Released, entity, entity.SubmittedByUserId, holderUserId,
                clickerUserId, step.Name, null, ct);
        else
            await QueueRequestEmailAsync(entity, steps[index + 1], entity.SubmittedByUserId ?? holderUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        logger.LogInformation("IfcRelease {Id} step {Step} approved by user {UserId}", entity.Id, step.Order,
            clickerUserId);
        if (last)
        {
            logger.LogInformation("IfcRelease {Id} released with {Count} drawings by user {UserId}",
                entity.Id, entity.Items.Count, clickerUserId);
            await NotifyReleasedAsync(entity, ct);
            await NotifyRevisionReleasedAsync(entity, replaced, ct);
        }
        else
        {
            await NotifyApprovalRequestedAsync(entity, steps[index + 1], entity.SubmittedByUserId, ct);
        }
        return (await GetAsync(id, ct, clickerUserId))!;
    }

    public async Task<IfcReleaseResponse> ReturnAsync(int id, IfcReleaseDecisionRequest request, int holderUserId,
        int clickerUserId, CancellationToken ct = default)
    {
        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) throw Refusal("IFC_RETURN_REASON_REQUIRED");
        var entity = await LoadForDecisionAsync(id, request.RowVersion, ct);
        var (steps, index) = CurrentStep(entity);
        var step = steps[index];
        var people = await ReleasePeopleAsync(entity.DesignProjectId, ct);
        await EnsureMayDecideAsync(entity, step, people, holderUserId, clickerUserId, ct);

        var now = DateTime.UtcNow;
        var recipients = new[] { entity.CreatedByUserId, entity.SubmittedByUserId }
            .OfType<int>().Distinct().ToList();
        var sender = entity.SubmittedByUserId;
        BackToDraft(entity, clickerUserId, now);
        AddDecision(entity, IfcReleaseDecisionActions.Return, step, clickerUserId,
            holderUserId == clickerUserId ? null : holderUserId, reason, now);
        await QueueResultEmailAsync(IfcReleaseEmails.Returned, entity, sender, holderUserId, clickerUserId, step.Name,
            reason, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        logger.LogInformation("IfcRelease {Id} returned at step {Step} by user {UserId}", entity.Id, step.Order,
            clickerUserId);
        var returner = (await PeopleAsync([clickerUserId], ct)).GetValueOrDefault(clickerUserId);
        await NotifyApprovalAsync(entity, recipients, ReturnedTemplateCode, new Dictionary<string, string>
        {
            ["reason"] = reason,
            ["returnedBy"] = returner?.Name ?? "",
        }, $"/admin/design-projects/{entity.DesignProjectId}?tab=ifc", ct);
        return (await GetAsync(id, ct, clickerUserId))!;
    }

    public async Task<IfcReleaseResponse> WithdrawAsync(int id, WithdrawIfcReleaseRequest request, int callerUserId,
        CancellationToken ct = default)
    {
        var entity = await LoadForDecisionAsync(id, request.RowVersion, ct);
        var (steps, index) = CurrentStep(entity);
        if (callerUserId != entity.CreatedByUserId && callerUserId != entity.SubmittedByUserId)
            throw Refusal("IFC_WITHDRAW_NOT_AUTHOR");
        var now = DateTime.UtcNow;
        var holder = await HolderOfAsync(steps[index], entity.DesignProjectId, ct);
        var sender = entity.SubmittedByUserId;
        BackToDraft(entity, callerUserId, now);
        AddDecision(entity, IfcReleaseDecisionActions.Withdraw, null, callerUserId, null, null, now);
        await QueueResultEmailAsync(IfcReleaseEmails.Withdrawn, entity, sender, callerUserId, null, steps[index].Name,
            null, ct, holder);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        logger.LogInformation("IfcRelease {Id} withdrawn by user {UserId}", entity.Id, callerUserId);
        return (await GetAsync(id, ct, callerUserId))!;
    }

    /// <summary>The primary file of a drawing in the packet, for people deciding it. Null when not in the packet.</summary>
    public async Task<ManagedDocumentContent?> GetItemContentAsync(int id, int itemId, CancellationToken ct = default)
    {
        var item = await db.IfcReleaseItems.AsNoTracking()
            .Include(i => i.ShopDrawing).ThenInclude(d => d.DesignProject)
            .FirstOrDefaultAsync(i => i.IfcReleaseId == id && i.Id == itemId, ct);
        if (item is null) return null;
        return shopDrawings?.ResolvePrimaryContent(item.ShopDrawing)
            ?? throw PrimaryFileError(item, PrimaryUnavailableCode,
                "Không đọc được tệp chính. Nhờ người lập tải lại tệp chính của bản vẽ.");
    }

    // ------------------------------ Approval helpers ------------------------

    /// <summary>Marks decision rows, and the reminders keyed by them, for permanent deletion with their release.</summary>
    internal static async Task RemoveDecisionsAsync(AppDbContext db, IReadOnlyList<IfcReleaseDecision> decisions,
        CancellationToken ct)
    {
        if (decisions.Count == 0) return;
        var ids = decisions.Select(decision => decision.Id).ToList();
        db.CrmDueReminders.RemoveRange(await db.CrmDueReminders
            .Where(sent => sent.Kind == CrmDueReminderKinds.IfcApprovalOverdue && ids.Contains(sent.EntityId))
            .ToListAsync(ct));
        db.IfcReleaseDecisions.RemoveRange(decisions);
    }

    private static HashSet<int> AuthorsOf(int? createdByUserId, int submitterUserId) =>
        createdByUserId is int creator ? [creator, submitterUserId] : [submitterUserId];

    private async Task<ReleasePeople> ReleasePeopleAsync(int designProjectId, CancellationToken ct) =>
        await db.DesignProjects.AsNoTracking().Where(p => p.Id == designProjectId)
            .Select(p => new ReleasePeople(p.ProjectManagerUserId,
                p.OperationalProject != null ? p.OperationalProject.ProjectManagerUserId : null, p.ProjectCode))
            .SingleAsync(ct);

    private async Task<Dictionary<int, Person>> PeopleAsync(IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var wanted = ids.Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => wanted.Contains(u.Id))
            .Select(u => new { u.Id, Name = u.FullName ?? u.Email, u.IsActive }).ToListAsync(ct);
        // Without the permission service nobody counts as permitted.
        IReadOnlySet<int> permitted = permissions is null
            ? new HashSet<int>()
            : await permissions.FilterByRolePermissionsAsync(wanted, ApproverPermissions, ct);
        return users.ToDictionary(u => u.Id, u => new Person(u.Id, u.Name, u.IsActive, permitted.Contains(u.Id)));
    }

    private async Task<PreparedChain> PrepareChainAsync(int designProjectId, IReadOnlyCollection<int> authors,
        IReadOnlyList<int>? chosen, CancellationToken ct)
    {
        var configured = await QuoteApprovalChain.ConfiguredAsync(db, ApprovalDecisionRules.IfcModule,
            ApprovalDecisionRules.IfcAction, ct);
        var people = await ReleasePeopleAsync(designProjectId, ct);
        var extra = configured.Where(s => ApprovalDecisionRules.IfcStepKindOf(s.RoleCode) == IfcStepKind.Chosen).ToList();
        var candidates = new Dictionary<int, IReadOnlyList<QuoteApprovalCandidateResponse>>();
        if (extra.Count > 0 && permissions is not null && ApprovalDecisionRules.IfcFlowIsValid(configured))
            foreach (var step in await QuoteApprovalChain.WithCandidatesAsync(db, permissions, extra, [],
                         ApproverPermissions, ct))
                candidates[step.Order] = step.Candidates;
        var chain = ApprovalDecisionRules.IfcBuildChain(configured, people.DesignManagerUserId,
            people.ProjectManagerUserId, authors, chosen,
            (roleCode, userId) => extra.Any(s => s.RoleCode == roleCode &&
                candidates.TryGetValue(s.Order, out var holders) && holders.Any(h => h.Id == userId)));
        var ids = chain.Steps.Select(s => s.ApproverUserId).Concat(chain.Problems.Select(p => p.PersonUserId))
            .OfType<int>().ToList();
        return new PreparedChain(chain, await PeopleAsync(ids, ct), candidates);
    }

    /// <summary>Each person who will decide must be active and hold the release right when the packet is sent.</summary>
    private static IEnumerable<IfcChainProblem> EligibilityProblems(PreparedChain prepared) =>
        prepared.Chain.Problems.Count > 0
            ? []
            : prepared.Chain.Steps
                .Where(s => !s.Skipped && s.ApproverUserId is int id &&
                    (!prepared.People.TryGetValue(id, out var person) || person.Ineligibility is not null))
                .Select(s => new IfcChainProblem("IFC_APPROVER_NOT_ELIGIBLE", s.Configured.Name, s.ApproverUserId));

    private static string? ReasonOf(PreparedChain prepared, IfcChainProblem problem) =>
        problem.Code != "IFC_APPROVER_NOT_ELIGIBLE" ? null
        : problem.PersonUserId is int id && prepared.People.TryGetValue(id, out var person) ? person.Ineligibility
        : "Inactive";

    private static string? NameOf(IReadOnlyDictionary<int, Person> people, int? userId) =>
        userId is int id && people.TryGetValue(id, out var person) ? person.Name : null;

    private async Task<IfcRelease> LoadForDecisionAsync(int id, string? rowVersion, CancellationToken ct)
    {
        var entity = await db.IfcReleases
            .Include(r => r.Items).ThenInclude(i => i.ShopDrawing)
            .Include(r => r.Recipients)
            .Include(r => r.Decisions)
            .FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new IfcReleaseOperationException($"Phiếu IFC #{id} không tồn tại.");
        if (!string.IsNullOrWhiteSpace(rowVersion))
        {
            // The version the person saw comes first: an old page is told to reload (409), not judged
            // on a packet that has since moved on.
            CrmConcurrency.EnsureMatches(entity.RowVersion, rowVersion);
            CrmConcurrency.Apply(db, entity, rowVersion);
        }
        return entity;
    }

    private static (List<QuoteApprovalStep> Steps, int Index) CurrentStep(IfcRelease entity)
    {
        var steps = QuoteApprovalChain.Read(entity.ApprovalStepsJson);
        if (entity.Status is not (IfcReleaseStatus.PendingCheck or IfcReleaseStatus.PendingApproval) ||
            entity.ApprovalStepIndex is not int index || index < 0 || index >= steps.Count)
            throw Refusal("IFC_NOT_PENDING");
        return (steps, index);
    }

    private async Task EnsureMayDecideAsync(IfcRelease entity, QuoteApprovalStep step, ReleasePeople people,
        int holderUserId, int clickerUserId, CancellationToken ct)
    {
        var holder = ApprovalDecisionRules.IfcHolderOf(step, people.DesignManagerUserId, people.ProjectManagerUserId);
        var block = ApprovalDecisionRules.IfcDecisionBlockOf(holder, entity.CreatedByUserId, entity.SubmittedByUserId,
            holderUserId);
        if (block == IfcDecisionBlock.NotYourTurn) throw Refusal("IFC_NOT_YOUR_TURN", step.Name);
        var persons = await PeopleAsync([holderUserId, clickerUserId], ct);
        if (block == IfcDecisionBlock.Author || clickerUserId == entity.CreatedByUserId ||
            clickerUserId == entity.SubmittedByUserId ||
            !persons.TryGetValue(holderUserId, out var held) || held.Ineligibility is not null)
            throw Refusal("IFC_NOT_ALLOWED", step.Name);
        if (ApprovalDecisionRules.IfcPersonAlreadyDecided(entity.Decisions, holderUserId, clickerUserId))
            throw Refusal("IFC_APPROVER_ALREADY_DECIDED", step.Name, NameOf(persons, clickerUserId));
    }

    private static void BackToDraft(IfcRelease entity, int userId, DateTime now)
    {
        entity.Status = IfcReleaseStatus.Draft;
        entity.ApprovalStepsJson = null;
        entity.ApprovalStepIndex = null;
        Touch(entity, userId, now);
    }

    private static void Touch(IfcRelease entity, int userId, DateTime now)
    {
        entity.UpdatedByUserId = userId;
        entity.UpdatedAt = now;
    }

    private void AddDecision(IfcRelease entity, string action, QuoteApprovalStep? step, int actorUserId,
        int? onBehalfOfUserId, string? reason, DateTime now) =>
        db.IfcReleaseDecisions.Add(new IfcReleaseDecision
        {
            IfcReleaseId = entity.Id,
            Action = action,
            StepOrder = step?.Order,
            StepName = step?.Name,
            ActorUserId = actorUserId,
            OnBehalfOfUserId = onBehalfOfUserId,
            Reason = reason,
            CreatedAt = now,
        });

    private async Task<int?> HolderOfAsync(QuoteApprovalStep step, int designProjectId, CancellationToken ct)
    {
        var people = await ReleasePeopleAsync(designProjectId, ct);
        return ApprovalDecisionRules.IfcHolderOf(step, people.DesignManagerUserId, people.ProjectManagerUserId);
    }

    /// <summary>Stops a step when a holder has no valid email (FR-042); the error names who.</summary>
    private async Task EnsureHoldersReachableAsync(IEnumerable<QuoteApprovalStep> steps, int designProjectId, CancellationToken ct)
    {
        if (approvalEmails is null) return;
        var people = await ReleasePeopleAsync(designProjectId, ct);
        await approvalEmails.EnsureReachableAsync(steps
            .Select(s => ApprovalDecisionRules.IfcHolderOf(s, people.DesignManagerUserId, people.ProjectManagerUserId))
            .OfType<int>(), ct);
    }

    private async Task QueueRequestEmailAsync(IfcRelease entity, QuoteApprovalStep step, int submitterUserId, CancellationToken ct)
    {
        if (approvalEmails is null) return;
        // Kept even when the request email is switched off: the overdue email has its own switch.
        // An address longer than the column (a forged Host header) is not saved, so the step still opens.
        if (approvalEmails.RequestOrigin is { Length: <= IfcRelease.LinkOriginMaxLength } origin) entity.LinkOrigin = origin;
        if (await HolderOfAsync(step, entity.DesignProjectId, ct) is not int holder) return;
        await approvalEmails.EnqueueRequestAsync(entity, holder, submitterUserId, step.Name, ct);
    }

    private async Task QueueResultEmailAsync(string code, IfcRelease entity, int? recipientUserId, int deciderUserId,
        int? actedByUserId, string stepName, string? reason, CancellationToken ct, int? alsoCcUserId = null)
    {
        if (approvalEmails is null || recipientUserId is not int recipient) return;
        await approvalEmails.EnqueueResultAsync(code, entity, recipient, deciderUserId,
            actedByUserId == deciderUserId ? null : actedByUserId, stepName, reason, alsoCcUserId, ct);
    }

    private async Task NotifyApprovalRequestedAsync(IfcRelease entity, QuoteApprovalStep step, int? submitterUserId,
        CancellationToken ct)
    {
        var people = await ReleasePeopleAsync(entity.DesignProjectId, ct);
        if (ApprovalDecisionRules.IfcHolderOf(step, people.DesignManagerUserId, people.ProjectManagerUserId)
            is not int holder) return;
        var submitter = submitterUserId is int id ? (await PeopleAsync([id], ct)).GetValueOrDefault(id) : null;
        await NotifyApprovalAsync(entity, [holder], ApprovalRequestedTemplateCode, new Dictionary<string, string>
        {
            ["stepName"] = step.Name,
            ["submittedBy"] = submitter?.Name ?? "",
        }, $"/admin/ifc-releases/{entity.Id}", ct);
    }

    private async Task NotifyApprovalAsync(IfcRelease entity, IReadOnlyCollection<int> userIds, string templateCode,
        Dictionary<string, string> data, string linkUrl, CancellationToken ct)
    {
        if (notifications is null || userIds.Count == 0) return;
        try
        {
            var people = await ReleasePeopleAsync(entity.DesignProjectId, ct);
            data["releaseNumber"] = entity.ReleaseNumber;
            data["title"] = entity.Title;
            data["projectCode"] = people.ProjectCode;
            foreach (var userId in userIds)
                await notifications.NotifyFromTemplateAsync(userId, templateCode, data, EntityType, entity.Id, linkUrl);
        }
        catch (Exception exception)
        {
            // The decision is already saved; a missed notice must not undo it.
            logger.LogWarning(exception,
                "IFC release {Id} saved but notice {Template} failed. Tell the people on the packet.",
                entity.Id, templateCode);
        }
    }

    // ------------------------------ Approval state for responses ------------

    /// <summary>What the response of one or many releases needs, fetched once so a list does not query per row.</summary>
    private sealed record ApprovalLookups(IReadOnlyDictionary<int, ReleasePeople> Projects,
        IReadOnlyDictionary<int, Person> People, IReadOnlyList<ActiveApprovalDelegation> Delegations);

    private static bool IsPending(IfcRelease entity) =>
        entity.Status is IfcReleaseStatus.PendingCheck or IfcReleaseStatus.PendingApproval;

    private static ReleasePeople? LiveOf(IfcRelease entity, IReadOnlyDictionary<int, ReleasePeople> projects) =>
        IsPending(entity) && projects.TryGetValue(entity.DesignProjectId, out var live) ? live : null;

    private static int? HolderOf(QuoteApprovalStep step, ReleasePeople? live) =>
        step.DecidedAt is null && live is not null
            ? ApprovalDecisionRules.IfcHolderOf(step, live.DesignManagerUserId, live.ProjectManagerUserId)
            : step.ApproverUserId;

    private async Task<ApprovalLookups> ApprovalLookupsAsync(IReadOnlyCollection<IfcRelease> entities,
        int? viewerUserId, CancellationToken ct)
    {
        var projectIds = entities.Where(IsPending).Select(e => e.DesignProjectId).Distinct().ToList();
        var projects = projectIds.Count == 0
            ? new Dictionary<int, ReleasePeople>()
            : (await db.DesignProjects.AsNoTracking().Where(p => projectIds.Contains(p.Id))
                .Select(p => new
                {
                    p.Id,
                    DesignManager = p.ProjectManagerUserId,
                    ProjectManager = p.OperationalProject != null ? p.OperationalProject.ProjectManagerUserId : null,
                    p.ProjectCode,
                }).ToListAsync(ct))
            .ToDictionary(p => p.Id, p => new ReleasePeople(p.DesignManager, p.ProjectManager, p.ProjectCode));
        var ids = entities.SelectMany(entity =>
        {
            var live = LiveOf(entity, projects);
            return QuoteApprovalChain.Read(entity.ApprovalStepsJson).Select(step => HolderOf(step, live)).OfType<int>()
                .Concat(entity.Decisions.Select(d => d.ActorUserId))
                .Concat(entity.Decisions.Select(d => d.OnBehalfOfUserId).OfType<int>())
                .Concat(new[] { entity.SubmittedByUserId }.OfType<int>());
        }).ToList();
        var delegations = viewerUserId is int viewer && projectIds.Count > 0
            ? await ApprovalDelegationRules.ActiveForDelegateAsync(db, viewer, await DisplaySettings.TodayAsync(db, ct), ct)
            : [];
        return new ApprovalLookups(projects, await PeopleAsync(ids, ct), delegations);
    }

    private static IfcReleaseResponse WithApproval(IfcRelease entity, IfcReleaseResponse response, int? viewerUserId,
        ApprovalLookups lookups)
    {
        response.RowVersion = CrmConcurrency.Encode(entity.RowVersion);
        var pending = IsPending(entity);
        var steps = QuoteApprovalChain.Read(entity.ApprovalStepsJson);
        var live = LiveOf(entity, lookups.Projects);
        var people = lookups.People;

        response.Decisions = entity.Decisions.OrderBy(d => d.Id).Select(d => new IfcReleaseDecisionResponse
        {
            Action = d.Action,
            StepOrder = d.StepOrder,
            StepName = d.StepName,
            ActorUserId = d.ActorUserId,
            ActorName = NameOf(people, d.ActorUserId),
            OnBehalfOfUserId = d.OnBehalfOfUserId,
            OnBehalfOfName = NameOf(people, d.OnBehalfOfUserId),
            Reason = d.Reason,
            At = Utc(d.CreatedAt),
        }).ToList();

        var draft = entity.Status == IfcReleaseStatus.Draft;
        var current = pending && entity.ApprovalStepIndex is int index && index >= 0 && index < steps.Count
            ? steps[index]
            : null;
        var holder = current is null ? null : HolderOf(current, live);
        var block = current is null ? null : WaitingBlockOf(entity, current, holder, people);
        response.Approval = new IfcReleaseApprovalResponse
        {
            SubmittedByUserId = draft ? null : entity.SubmittedByUserId,
            SubmittedByName = draft ? null : NameOf(people, entity.SubmittedByUserId),
            SubmittedAt = draft || entity.SubmittedAt is null ? null : Utc(entity.SubmittedAt.Value),
            CurrentStepOrder = current?.Order,
            CurrentStepName = current?.Name,
            CurrentApproverUserId = holder,
            CurrentApproverName = NameOf(people, holder),
            DueAt = current?.StartedAt is DateTime started ? Utc(started.AddHours(current.SlaHours)) : null,
            IsOverdue = current is not null &&
                ApprovalDecisionRules.IfcIsOverdue(current.StartedAt, current.SlaHours, DateTime.UtcNow),
            Steps = steps.Select(step => new IfcReleaseApprovalStepResponse
            {
                Order = step.Order,
                Name = step.Name,
                State = step.DecidedAt is not null ? "Approved" : ReferenceEquals(step, current) ? "Current" : "Waiting",
                ApproverUserId = HolderOf(step, live),
                ApproverName = NameOf(people, HolderOf(step, live)) ?? step.ApproverName,
                DecidedAt = step.DecidedAt is DateTime decided ? Utc(decided) : null,
            }).ToList(),
            CanSubmit = draft,
            CanDecide = current is not null && block is null &&
                ViewerMayDecide(entity, holder, viewerUserId, lookups.Delegations),
            CanWithdraw = pending && viewerUserId is int author &&
                (author == entity.CreatedByUserId || author == entity.SubmittedByUserId),
            WaitingBlock = block,
        };
        return response;
    }

    /// <summary>The holder, or someone they delegated to who made no part of this send.</summary>
    private static bool ViewerMayDecide(IfcRelease entity, int? holderUserId, int? viewerUserId,
        IReadOnlyList<ActiveApprovalDelegation> delegations)
    {
        if (viewerUserId is not int viewer) return false;
        if (viewer == holderUserId) return true;
        if (viewer == entity.CreatedByUserId || viewer == entity.SubmittedByUserId ||
            ApprovalDecisionRules.IfcPersonAlreadyDecided(entity.Decisions, viewer)) return false;
        return delegations.Any(d => d.DelegatorUserId == holderUserId && d.Covers(PendingApprovalSources.IfcRelease));
    }

    /// <summary>Why nobody can decide the current step, so the author knows to fix it or withdraw.</summary>
    private static IfcReleaseWaitingBlockResponse? WaitingBlockOf(IfcRelease entity, QuoteApprovalStep step,
        int? holderUserId, IReadOnlyDictionary<int, Person> people)
    {
        var reason = holderUserId is not int holder ? "Missing"
            : holder == entity.CreatedByUserId || holder == entity.SubmittedByUserId ? "IsAuthor"
            : ApprovalDecisionRules.IfcPersonAlreadyDecided(entity.Decisions, holder) ? "AlreadyDecided"
            : people.TryGetValue(holder, out var person) ? person.Ineligibility
            : "Inactive";
        return reason is null
            ? null
            : new IfcReleaseWaitingBlockResponse
            {
                Reason = reason,
                StepName = step.Name,
                PersonName = NameOf(people, holderUserId),
            };
    }

    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    // ------------------------------ Refusals --------------------------------

    private static IfcReleaseOperationException Refusal(string code, string? stepName = null,
        string? personName = null, string? reason = null)
    {
        var context = new Dictionary<string, object>();
        if (stepName is not null) context["stepName"] = stepName;
        if (personName is not null) context["personName"] = personName;
        if (reason is not null) context["reason"] = reason;
        return new IfcReleaseOperationException(MessageOf(code, stepName, personName, reason), code, context: context);
    }

    private static string MessageOf(string code, string? stepName, string? personName, string? reason) => code switch
    {
        "IFC_APPROVAL_FLOW_MISSING" =>
            "Luồng Phát hành bản vẽ thi công (IFC) đang thiếu hoặc tắt. Nhờ ADMIN bật luồng trong Cấu hình, Luồng duyệt.",
        "IFC_APPROVAL_FLOW_INVALID" =>
            "Luồng Phát hành bản vẽ thi công (IFC) cấu hình sai: bước cuối phải là PM, mỗi bước một vai trò. Nhờ ADMIN sửa luồng.",
        "IFC_PM_MISSING" =>
            "Dự án chưa có PM chính. Nhờ người quản lý dự án chỉ định PM trong hồ sơ Dự án rồi gửi lại.",
        "IFC_DESIGN_MANAGER_MISSING" =>
            "Hồ sơ thiết kế chưa có Chủ nhiệm. Nhờ Trưởng bộ phận Thiết kế chỉ định Chủ nhiệm rồi gửi lại.",
        "IFC_APPROVAL_CHAIN_EMPTY" =>
            $"Không còn ai ngoài người lập để duyệt ({personName}). Cần PM chính hoặc Chủ nhiệm khác, hoặc để người khác lập và gửi gói.",
        "IFC_AUTHOR_IS_APPROVER" =>
            $"{personName} đã lập hoặc gửi gói nên không duyệt bước \"{stepName}\". Đổi người ở bước này hoặc để người khác lập và gửi.",
        "IFC_APPROVERS_SAME_PERSON" =>
            $"{personName} vừa là Chủ nhiệm vừa là PM chính, mà phát hành cần hai người xác nhận. Đặt Chủ nhiệm khác hoặc PM khác.",
        "IFC_APPROVER_NOT_CHOSEN" =>
            $"Chọn một người đúng vai trò, có quyền phát hành IFC cho bước \"{stepName}\".",
        "IFC_APPROVER_TWICE" =>
            $"{personName} đã giữ một bước khác. Chọn người khác cho bước \"{stepName}\".",
        "IFC_APPROVER_NOT_ELIGIBLE" => reason == "NoPermission"
            ? $"{personName} ở bước \"{stepName}\" chưa có quyền phát hành IFC. Nhờ ADMIN cấp quyền hoặc đổi người."
            : $"{personName} ở bước \"{stepName}\" đã ngừng hoạt động. Nhờ người phụ trách hồ sơ hoặc dự án đổi người.",
        "IFC_NOT_DRAFT" => "Thao tác này chỉ dành cho phiếu Nháp.",
        "IFC_PENDING_LOCKED" => "Phiếu đang chờ duyệt nên bị khóa. Người lập rút phiếu về Nháp rồi sửa.",
        "IFC_NOT_PENDING" => "Phiếu không còn chờ duyệt. Tải lại trang để xem trạng thái mới.",
        "IFC_NOT_YOUR_TURN" => $"Bước \"{stepName}\" đang chờ người khác quyết định.",
        "IFC_NOT_ALLOWED" =>
            $"Bạn không quyết định được bước \"{stepName}\": người lập, người gửi và người đã mất quyền phát hành không duyệt.",
        "IFC_APPROVER_ALREADY_DECIDED" =>
            $"{personName} đã quyết định một bước của lần gửi này. Bước còn lại cần người khác.",
        "IFC_RETURN_REASON_REQUIRED" => "Nhập lý do trả lại để người lập biết cần sửa gì.",
        "IFC_WITHDRAW_NOT_AUTHOR" => "Chỉ người lập hoặc người gửi duyệt rút được phiếu.",
        _ => "Thao tác trên phiếu IFC không thực hiện được. Tải lại trang rồi thử lại.",
    };
}
