using System.Data;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>A business-rule refusal with a stable code; the controller returns it as a 400.</summary>
public sealed class ProjectClosureException(string code, string message, IReadOnlyList<ClosureMissingItem>? missing = null)
    : Exception(message)
{
    public string Code { get; } = code;
    /// <summary>What still blocks the gate, each with the screen that fixes it.</summary>
    public IReadOnlyList<ClosureMissingItem> Missing { get; } = missing ?? [];
}

public interface IProjectClosureService
{
    Task<ProjectClosureResponse?> GetAsync(int projectId, ProjectClosureGateKind gate, int userId, CancellationToken ct);
    Task<IReadOnlyList<ClosureApproverResponse>?> ListApproversAsync(int projectId, int userId, CancellationToken ct);
    Task<bool> CanReplayDecisionAsync(int projectId, int gateId, CancellationToken ct);
    Task<ProjectClosureResponse?> SubmitAsync(int projectId, ClosureSubmitRequest request, int userId, CancellationToken ct);
    Task<ProjectClosureResponse?> DecideAsync(int projectId, int gateId, ClosureDecisionRequest request, int actor, CancellationToken ct,
        int? actedByUserId = null);
}

/// <summary>Gates 6 (bàn giao và quyết toán) and 7 (đóng dự án): the project manager submits, one chosen approver decides (#529).</summary>
public sealed class ProjectClosureService(
    AppDbContext db, IPermissionService permissions, IProjectAccessService access, IOperationalProjectService projects,
    ProjectClosureEmails approvalEmails, IHandoverRecordService handoverRecords, IProjectComplaintService complaints)
    : IProjectClosureService
{
    public const string Module = "operations.closure";
    public const string SubmitPermission = Module + ".submit";
    public const string ApprovePermission = Module + ".approve";
    private const int MinNoteLength = 3;

    public static string GateNameKey(ProjectClosureGateKind gate) => $"projectClosure.gate.{gate}";

    public async Task<ProjectClosureResponse?> GetAsync(int projectId, ProjectClosureGateKind gate, int userId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == projectId, ct);
        if (project is null || !await CanReadAsync(projectId, userId, ct)) return null;

        var rows = await db.ProjectClosureGates.AsNoTracking()
            .Include(x => x.SubmittedBy).Include(x => x.Approver).Include(x => x.DecidedBy)
            .Where(x => x.OperationalProjectId == projectId && x.Gate == gate)
            .OrderByDescending(x => x.SubmittedAt).ThenByDescending(x => x.Id).ToListAsync(ct);
        var pending = rows.FirstOrDefault(x => x.Status == ProjectClosureGateStatus.Pending);
        var missing = await MissingAsync(project, gate, userId, ct);
        var canSubmit = pending is null && !IsPassed(project, gate, rows) && await permissions.HasAsync(userId, SubmitPermission, ct);
        var canDecide = pending is not null && await CanDecideAsync(pending, userId, ct);
        return new ProjectClosureResponse(projectId, project.Status.ToString(), missing, canSubmit, canDecide,
            pending is null ? null : Map(pending), await WarrantyEndsOnAsync(projectId, ct), rows.Select(Map).ToList());
    }

    public async Task<IReadOnlyList<ClosureApproverResponse>?> ListApproversAsync(int projectId, int userId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == projectId, ct);
        if (project is null || !await access.CanViewOperationalProjectAsync(userId, projectId, ct)) return null;
        var ids = await EligibleApproverIdsAsync(project, userId, ct);
        return await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).OrderBy(x => x.FullName)
            .Select(x => new ClosureApproverResponse(x.Id, x.FullName ?? x.PhoneNumber,
                x.RoleEntity == null ? null : x.RoleEntity.LabelKey, x.RoleEntity == null ? null : x.RoleEntity.Name,
                x.DepartmentRoleGroupId, x.Department == null ? null : x.Department.LabelKey, x.Email)).ToListAsync(ct);
    }

    public async Task<ProjectClosureResponse?> SubmitAsync(int projectId, ClosureSubmitRequest request, int userId, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var project = await db.OperationalProjects.SingleOrDefaultAsync(x => x.Id == projectId, ct);
        if (project is null || !await access.CanViewOperationalProjectAsync(userId, projectId, ct)) return null;
        var gate = request.Gate;
        var existing = await db.ProjectClosureGates.Where(x => x.OperationalProjectId == projectId && x.Gate == gate).ToListAsync(ct);
        if (existing.Any(x => x.Status == ProjectClosureGateStatus.Pending) || IsPassed(project, gate, existing))
            throw Error("CLOSURE_GATE_ALREADY_OPEN", "Cổng này đã có đề nghị đang chờ hoặc đã được duyệt.");
        var missing = await MissingAsync(project, gate, userId, ct);
        if (missing.Count > 0) throw Error("CLOSURE_CONDITIONS_NOT_MET", "Dự án chưa đủ điều kiện qua cổng. Xem danh sách các mục còn thiếu.", missing);
        var lessons = request.LessonsLearned?.Trim();
        if (gate == ProjectClosureGateKind.ProjectClose)
        {
            if ((lessons?.Length ?? 0) < MinNoteLength)
                throw Error("CLOSURE_LESSONS_REQUIRED", "Hãy ghi bài học kinh nghiệm của dự án (ít nhất 3 ký tự) trước khi trình cổng 7.");
        }
        var eligible = await EligibleApproverIdsAsync(project, userId, ct);
        if (eligible.Count == 0)
            throw Error("CLOSURE_NO_APPROVER", "Chưa có ai giữ quyền duyệt cổng. ADMIN cần cấp quyền \"Duyệt cổng dự án (bàn giao, đóng dự án, mở lại)\" cho một vai trò.");
        if (!eligible.Contains(request.ApproverUserId))
            throw Error("CLOSURE_APPROVER_INVALID", "Người duyệt đã chọn không nằm trong danh sách người giữ quyền duyệt.");
        await approvalEmails.EnsureReachableAsync(request.ApproverUserId, ct);

        var row = new ProjectClosureGate
        {
            OperationalProjectId = projectId,
            Gate = gate,
            SubmittedByUserId = userId,
            LessonsLearned = gate == ProjectClosureGateKind.ProjectClose ? lessons : null,
            SubmitNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            ApproverUserId = request.ApproverUserId,
            EvidenceJson = JsonSerializer.Serialize(await EvidenceAsync(projectId, gate, ct)),
        };
        db.ProjectClosureGates.Add(row);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        Notify(row, project, row.ApproverUserId, "projectClosure.notice.approval");
        await approvalEmails.EnqueueRequestAsync(row, project, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetAsync(projectId, gate, userId, ct);
    }

    public async Task<ProjectClosureResponse?> DecideAsync(int projectId, int gateId, ClosureDecisionRequest request, int actor, CancellationToken ct,
        int? actedByUserId = null)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var row = await db.ProjectClosureGates.Include(x => x.OperationalProject)
            .SingleOrDefaultAsync(x => x.Id == gateId && x.OperationalProjectId == projectId, ct);
        if (row is null) return null;
        if (row.Status != ProjectClosureGateStatus.Pending) throw Error("CLOSURE_STATE_INVALID", "Đề nghị này đã được quyết định.");
        if (!await IsChosenApproverAsync(row, actor, ct))
            throw Error("CLOSURE_NOT_APPROVER", "Chỉ người được chọn duyệt (hoặc người được ủy quyền) mới quyết định đề nghị này.");
        var note = request.Note?.Trim();
        if (!request.Approve && (note?.Length ?? 0) < MinNoteLength)
            throw Error("CLOSURE_REASON_REQUIRED", "Hãy ghi lý do trả lại (ít nhất 3 ký tự).");
        CrmConcurrency.Apply(db, row, request.RowVersion);
        if (request.Approve)
        {
            // A delegate reads the reply, so the blockers follow the rights of the person who clicked.
            var missing = await MissingAsync(row.OperationalProject, row.Gate, actedByUserId ?? actor, ct);
            if (missing.Count > 0) throw Error("CLOSURE_CONDITIONS_NOT_MET", "Điều kiện qua cổng đã thay đổi từ lúc trình. Xem danh sách các mục còn thiếu.", missing);
            await AddApprovalEvidenceAsync(row, ct);
            if (row.Gate == ProjectClosureGateKind.ProjectClose) await CompleteProjectAsync(row.OperationalProject, actor, ct);
            else SetWarranty(row, await DisplaySettings.TodayAsync(db, ct), await ContractFactsAsync(projectId, ct));
        }
        row.Status = request.Approve ? ProjectClosureGateStatus.Approved : ProjectClosureGateStatus.Rejected;
        row.DecidedByUserId = actor;
        row.DecidedAt = DateTime.UtcNow;
        row.DecisionNote = note;
        Notify(row, row.OperationalProject, row.SubmittedByUserId,
            request.Approve ? "projectClosure.notice.approved" : "projectClosure.notice.returned");
        await approvalEmails.EnqueueResultAsync(row, row.OperationalProject, actor, actedByUserId, request.Approve, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        var state = await GetAsync(projectId, row.Gate, actor, ct);
        if (state is null || actedByUserId is not { } viewer || viewer == actor) return state;
        return state with { Missing = await HideUnreadableAsync(state.Missing, projectId, viewer, ct) };
    }

    /// <summary>Keeps the submit snapshot and adds what was checked when the gate was approved.</summary>
    private async Task AddApprovalEvidenceAsync(ProjectClosureGate row, CancellationToken ct)
    {
        var approval = JsonSerializer.SerializeToNode(await EvidenceAsync(row.OperationalProjectId, row.Gate, ct))!.AsObject();
        // Read before this approval is saved: only an earlier, approved gate 6 has set a warranty date.
        var skipsGateSix = await WarrantyEndsOnAsync(row.OperationalProjectId, ct) is null &&
            ProjectClosureConditions.IsGateSixNotApplicable(await ContractFactsAsync(row.OperationalProjectId, ct),
                await SiteWorkRecordedAsync(row.OperationalProjectId, ct));
        approval["checkedItems"] = JsonSerializer.SerializeToNode(ProjectClosureConditions.ChecksFor(row.Gate, skipsGateSix));
        var evidence = JsonNode.Parse(row.EvidenceJson)!.AsObject();
        evidence["approval"] = approval;
        row.EvidenceJson = evidence.ToJsonString();
    }

    private static void SetWarranty(ProjectClosureGate row, DateOnly approvedOn, IEnumerable<ClosureContractFact> contracts)
    {
        row.WarrantyEndsOn = ProjectClosureConditions.WarrantyEndsOn(approvedOn, contracts);
        // A warranty of 0 months ends the day it starts, so there is nothing left to remind about.
        if (row.WarrantyEndsOn <= approvedOn) row.WarrantyReminderSentAt = DateTime.UtcNow;
    }

    private async Task<bool> CanReadAsync(int projectId, int userId, CancellationToken ct) =>
        await access.CanViewOperationalProjectAsync(userId, projectId, ct) ||
        await access.ReachesDelegatedRecordAsync(userId, entry =>
            entry.Item.Source == PendingApprovalSources.ProjectClosure && entry.ProjectId == projectId, ct);

    private async Task<bool> CanDecideAsync(ProjectClosureGate pending, int userId, CancellationToken ct) =>
        await IsChosenApproverAsync(pending, userId, ct) ||
        (pending.SubmittedByUserId != userId && await access.ReachesDelegatedRecordAsync(userId, entry =>
            entry.Item.Source == PendingApprovalSources.ProjectClosure && entry.Key == pending.Id, ct));

    /// <summary>The person the submitter picked, still holding the approve permission and never the submitter.</summary>
    public async Task<bool> CanReplayDecisionAsync(int projectId, int gateId, CancellationToken ct) =>
        await db.ProjectClosureGates.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OperationalProjectId == projectId && item.Id == gateId, ct) is { DecidedByUserId: int actor } row &&
        await IsChosenApproverAsync(row, actor, ct);

    private async Task<bool> IsChosenApproverAsync(ProjectClosureGate row, int userId, CancellationToken ct) =>
        row.ApproverUserId == userId && row.SubmittedByUserId != userId && await permissions.HasAsync(userId, ApprovePermission, ct);

    /// <summary>Holders of the approve permission, minus the submitter and the author of the project (Principle X).</summary>
    private async Task<IReadOnlySet<int>> EligibleApproverIdsAsync(OperationalProject project, int submitterId, CancellationToken ct)
    {
        var holders = await permissions.ActiveHoldersAsync(db, ApprovePermission, ct);
        return holders.Where(id => id != submitterId && id != project.CreatedByUserId).ToHashSet();
    }

    /// <summary>Gate 6 passes once approved. Gate 7 passes only while the project is Completed, so a reopened project can close again.</summary>
    private static bool IsPassed(OperationalProject project, ProjectClosureGateKind gate, IEnumerable<ProjectClosureGate> rows) =>
        rows.Any(x => x.Status == ProjectClosureGateStatus.Approved)
        && (gate == ProjectClosureGateKind.HandoverSettlement || project.Status == OperationalProjectStatus.Completed);

    private async Task<List<ClosureMissingItem>> MissingAsync(
        OperationalProject project, ProjectClosureGateKind gate, int viewerId, CancellationToken ct) =>
        await HideUnreadableAsync(
            gate == ProjectClosureGateKind.ProjectClose ? await CloseMissingAsync(project, ct) : await HandoverMissingAsync(project, ct),
            project.Id, viewerId, ct);

    /// <summary>001 FR-102: every blocker stays; a record the viewer may not read loses its code and link.</summary>
    private async Task<List<ClosureMissingItem>> HideUnreadableAsync(
        IReadOnlyList<ClosureMissingItem> missing, int projectId, int viewerId, CancellationToken ct)
    {
        var contracts = await permissions.HasAsync(viewerId, "crm.contracts.view", ct);
        var payments = await permissions.HasAsync(viewerId, "finance.payments.view", ct) &&
            (await access.GetAccessibleOperationalProjectIdsAsync(viewerId, ct)).Contains(projectId);
        var handovers = await permissions.HasAsync(viewerId, "construction.handover.view", ct);
        var allHandovers = handovers && await permissions.HasAsync(viewerId, ConstructionProjectKey.HandoverViewAll, ct);
        var result = new List<ClosureMissingItem>(missing.Count);
        foreach (var item in missing)
        {
            var readable = item.Code switch
            {
                ProjectClosureConditions.ContractNotSettled or ProjectClosureConditions.WarrantyMonthsMissing or
                    ProjectClosureConditions.PurchaseContractNotSettled or ProjectClosureConditions.ContractNotLiquidated or
                    ProjectClosureConditions.ReceivableOpen or ProjectClosureConditions.PayableOpen => contracts,
                ProjectClosureConditions.PaymentRequestOpen => payments,
                ProjectClosureConditions.ComplaintOpen => await complaints.CanViewAsync(viewerId, item.RecordId!.Value, ct),
                ProjectClosureConditions.HandoverOpen or ProjectClosureConditions.HandoverReturned =>
                    handovers && await handoverRecords.GetAsync(item.RecordId!.Value, viewerId, allHandovers, ct) is not null,
                _ => true,
            };
            result.Add(readable ? item : item with { Reference = null, LinkUrl = null });
        }
        return result;
    }

    private async Task<List<ClosureMissingItem>> HandoverMissingAsync(OperationalProject project, CancellationToken ct)
    {
        var handovers = await db.HandoverRecords.AsNoTracking().Where(x => x.OperationalProjectId == project.Id && x.ArchivedAt == null)
            .Select(x => new ClosureHandoverFact(x.Id, x.HandoverCode, x.Status)).ToListAsync(ct);
        return ProjectClosureConditions.HandoverSettlement(
            project.Status, handovers, await ContractFactsAsync(project.Id, ct), await ReadinessFactAsync(project.Id, ct),
            await SiteWorkRecordedAsync(project.Id, ct));
    }

    /// <summary>Construction started, or a live handover, approved acceptance or confirmed diary: the project built something.</summary>
    private async Task<bool> SiteWorkRecordedAsync(int projectId, CancellationToken ct) =>
        await db.HandoverRecords.AnyAsync(x => x.OperationalProjectId == projectId && x.Status != HandoverStatus.Cancelled, ct) ||
        await db.AcceptanceRecords.AnyAsync(x => x.OperationalProjectId == projectId && x.Status == AcceptanceStatus.Approved, ct) ||
        await db.SiteDiaries.AnyAsync(x => x.OperationalProjectId == projectId && x.Status == SiteDiaryStatus.Confirmed, ct) ||
        await db.ConstructionPreparations.AnyAsync(
            x => x.OperationalProjectId == projectId && x.Status == ConstructionPreparationStatus.InConstruction, ct);

    private async Task<List<ClosureMissingItem>> CloseMissingAsync(OperationalProject project, CancellationToken ct)
    {
        var missing = ProjectClosureConditions.ProjectClose(
            await DisplaySettings.TodayAsync(db, ct), await WarrantyEndsOnAsync(project.Id, ct),
            await ContractFactsAsync(project.Id, ct), await InstalmentFactsAsync(project.Id, ct),
            await PaymentFactsAsync(project.Id, ct), await ComplaintFactsAsync(project.Id, ct),
            await SiteWorkRecordedAsync(project.Id, ct));
        if (project.Status != OperationalProjectStatus.Active)
            missing.Insert(0, new ClosureMissingItem(ProjectClosureConditions.ProjectNotActive));
        else
            await AddCompletionBlockersAsync(project.Id, missing, ct);
        return missing;
    }

    private async Task<DateOnly?> WarrantyEndsOnAsync(int projectId, CancellationToken ct) =>
        await db.ProjectClosureGates.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Gate == ProjectClosureGateKind.HandoverSettlement
                && x.Status == ProjectClosureGateStatus.Approved)
            .OrderByDescending(x => x.DecidedAt).Select(x => x.WarrantyEndsOn).FirstOrDefaultAsync(ct);

    private async Task<List<ClosureInstalmentFact>> InstalmentFactsAsync(int projectId, CancellationToken ct) =>
        await db.ContractPaymentMilestones.AsNoTracking()
            .Where(x => x.Contract.OperationalProjectId == projectId && x.Contract.Status != ContractStatus.Cancelled)
            .OrderBy(x => x.ContractId).ThenBy(x => x.Order)
            .Select(x => new ClosureInstalmentFact(
                x.ContractId, x.Contract.ContractNumber, x.Name, x.Status, x.Contract.Direction)).ToListAsync(ct);

    private async Task<ClosureReadinessFact> ReadinessFactAsync(int projectId, CancellationToken ct)
    {
        var readiness = await handoverRecords.GetProjectReadinessAsync(projectId, ct);
        return new ClosureReadinessFact(readiness.ApprovedRequiredAsBuiltCategories, readiness.RequiredAsBuiltCategories,
            readiness.UnresolvedPunchItems);
    }

    private async Task<List<ClosurePaymentFact>> PaymentFactsAsync(int projectId, CancellationToken ct) =>
        await db.PaymentRequests.AsNoTracking().Where(x => x.Contract.OperationalProjectId == projectId)
            .OrderBy(x => x.Id).Select(x => new ClosurePaymentFact(x.Id, x.Code, x.ContractId, x.Status)).ToListAsync(ct);

    private async Task<List<ClosureComplaintFact>> ComplaintFactsAsync(int projectId, CancellationToken ct) =>
        (await db.ProjectComplaints.AsNoTracking().Where(x => x.OperationalProjectId == projectId).OrderBy(x => x.Number)
            .Select(x => new { x.Id, x.Number, x.Status }).ToListAsync(ct))
        .Select(x => new ClosureComplaintFact(x.Id, ProjectComplaintService.Code(x.Number), x.Status)).ToList();

    /// <summary>The project's own completion rules (contracts, work, material, design) also block gate 7; list each one before the user submits.</summary>
    private async Task AddCompletionBlockersAsync(int projectId, List<ClosureMissingItem> missing, CancellationToken ct)
    {
        // The liquidation list names each contract, so the general "contracts open" line would only repeat it.
        var contractsListed = missing.Any(x => x.Code == ProjectClosureConditions.ContractNotLiquidated);
        missing.AddRange((await projects.CompletionBlockersAsync(projectId, ct))
            .Where(x => !contractsListed || x.Code != OperationalProjectService.ContractsOpenBlockerCode)
            .Select(x => new ClosureMissingItem(x.Code, null, x.LinkUrl)));
    }

    private async Task CompleteProjectAsync(OperationalProject project, int actor, CancellationToken ct)
    {
        try { await projects.CompleteAsync(project, ct); }
        catch (OperationalProjectOperationException ex) { throw Error("CLOSURE_COMPLETION_BLOCKED", ex.Message); }
        project.UpdatedAt = DateTime.UtcNow;
        project.UpdatedByUserId = actor;
    }

    private async Task<List<ClosureContractFact>> ContractFactsAsync(int projectId, CancellationToken ct) =>
        await db.Contracts.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId).OrderBy(x => x.Id)
            .Select(x => new ClosureContractFact(
                x.Id, x.ContractNumber, x.Type, x.Direction, x.Status, x.WarrantyMonths, x.SettlementValue)).ToListAsync(ct);

    private async Task<object> EvidenceAsync(int projectId, ProjectClosureGateKind gate, CancellationToken ct) => gate == ProjectClosureGateKind.ProjectClose
        ? new
        {
            warrantyEndsOn = await WarrantyEndsOnAsync(projectId, ct),
            receivables = await InstalmentEvidenceAsync(projectId, ContractDirection.Upstream, ct),
            payables = await InstalmentEvidenceAsync(projectId, ContractDirection.Downstream, ct),
            contracts = await ContractEvidenceAsync(projectId, ct),
            payments = (await PaymentFactsAsync(projectId, ct)).Select(x => new { x.Code, status = x.Status.ToString() }),
            complaints = (await ComplaintFactsAsync(projectId, ct)).Select(x => new { x.Code, status = x.Status.ToString() }),
        }
        : await HandoverEvidenceAsync(projectId, ct);

    private async Task<object> HandoverEvidenceAsync(int projectId, CancellationToken ct) => new
    {
        readiness = await ReadinessFactAsync(projectId, ct),
        handovers = await db.HandoverRecords.AsNoTracking().Where(x => x.OperationalProjectId == projectId && x.ArchivedAt == null)
            .Select(x => new { x.Id, x.HandoverCode, status = x.Status.ToString() }).ToListAsync(ct),
        contracts = await ContractEvidenceAsync(projectId, ct),
    };

    private async Task<IEnumerable<object>> InstalmentEvidenceAsync(
        int projectId, ContractDirection direction, CancellationToken ct) =>
        (await InstalmentFactsAsync(projectId, ct)).Where(x => x.Direction == direction)
            .Select(x => new { x.ContractNumber, x.Name, status = x.Status.ToString() });

    private async Task<IEnumerable<object>> ContractEvidenceAsync(int projectId, CancellationToken ct)
    {
        var paid = await db.PaymentRequests.AsNoTracking()
            .Where(x => x.Contract.OperationalProjectId == projectId && x.Status == PaymentRequestStatus.Paid)
            .GroupBy(x => x.ContractId)
            .Select(group => new { group.Key, Total = group.Sum(x => x.InvoiceAmount) })
            .ToDictionaryAsync(x => x.Key, x => x.Total, ct);
        return (await ContractFactsAsync(projectId, ct)).Select(x =>
        {
            var row = JsonSerializer.SerializeToNode(new
            {
                x.Id,
                x.Number,
                direction = x.Direction.ToString(),
                type = x.Type.ToString(),
                status = x.Status.ToString(),
                x.WarrantyMonths,
                x.SettlementValue,
            })!.AsObject();
            // Payment requests exist only against purchase contracts.
            if (x.Direction == ContractDirection.Downstream) row["paidRequestTotal"] = paid.GetValueOrDefault(x.Id);
            return row;
        });
    }

    private void Notify(ProjectClosureGate row, OperationalProject project, int recipientUserId, string titleKey) =>
        db.Notifications.Add(new Notification
        {
            UserId = recipientUserId,
            Module = Module,
            Title = titleKey,
            Body = project.Code,
            LinkUrl = $"/admin/operational-projects/{project.Id}?tab=closure",
            RefEntityType = nameof(ProjectClosureGate),
            RefEntityId = row.Id,
        });

    private static ClosureGateRequestResponse Map(ProjectClosureGate x) => new(
        x.Id, x.Gate.ToString(), x.Status.ToString(), x.SubmittedByUserId, Name(x.SubmittedBy),
        DateTime.SpecifyKind(x.SubmittedAt, DateTimeKind.Utc), x.SubmitNote, x.ApproverUserId, Name(x.Approver),
        x.DecidedBy is null ? null : Name(x.DecidedBy), x.DecidedAt is { } at ? DateTime.SpecifyKind(at, DateTimeKind.Utc) : null,
        x.DecisionNote, x.WarrantyEndsOn, x.LessonsLearned, CrmConcurrency.Encode(x.RowVersion));

    private static string Name(ApplicationUser user) => user.FullName ?? user.PhoneNumber ?? "";
    private static ProjectClosureException Error(string code, string message, IReadOnlyList<ClosureMissingItem>? missing = null) =>
        new(code, message, missing);
}
