using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>A business-rule refusal with a stable code; the controller returns it as a 400.</summary>
public sealed class ProjectClosureException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public interface IProjectClosureService
{
    Task<ProjectClosureResponse?> GetAsync(int projectId, int userId, CancellationToken ct);
    Task<IReadOnlyList<ClosureApproverResponse>?> ListApproversAsync(int projectId, int userId, CancellationToken ct);
    Task<ProjectClosureResponse?> SubmitAsync(int projectId, ClosureSubmitRequest request, int userId, CancellationToken ct);
    Task<ProjectClosureResponse?> DecideAsync(int projectId, int gateId, ClosureDecisionRequest request, int actor, CancellationToken ct);
}

/// <summary>Gate 6 (bàn giao và quyết toán): the project manager submits, one chosen approver decides (#529).</summary>
public sealed class ProjectClosureService(AppDbContext db, IPermissionService permissions, IProjectAccessService access)
    : IProjectClosureService
{
    public const string Module = "operations.closure";
    public const string SubmitPermission = Module + ".submit";
    public const string ApprovePermission = Module + ".approve";
    private const ProjectClosureGateKind Gate = ProjectClosureGateKind.HandoverSettlement;
    private const int MinNoteLength = 3;

    public static string GateNameKey(ProjectClosureGateKind gate) => $"projectClosure.gate.{gate}";

    public async Task<ProjectClosureResponse?> GetAsync(int projectId, int userId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == projectId, ct);
        if (project is null || !await CanReadAsync(projectId, userId, ct)) return null;

        var rows = await db.ProjectClosureGates.AsNoTracking()
            .Include(x => x.SubmittedBy).Include(x => x.Approver).Include(x => x.DecidedBy)
            .Where(x => x.OperationalProjectId == projectId && x.Gate == Gate)
            .OrderByDescending(x => x.SubmittedAt).ThenByDescending(x => x.Id).ToListAsync(ct);
        var pending = rows.FirstOrDefault(x => x.Status == ProjectClosureGateStatus.Pending);
        var approved = rows.FirstOrDefault(x => x.Status == ProjectClosureGateStatus.Approved);
        var missing = await MissingAsync(project, ct);
        var canSubmit = pending is null && approved is null && await permissions.HasAsync(userId, SubmitPermission, ct);
        var canDecide = pending is not null && await CanDecideAsync(pending, userId, ct);
        return new ProjectClosureResponse(projectId, project.Status.ToString(), missing, canSubmit, canDecide,
            pending is null ? null : Map(pending), approved?.WarrantyEndsOn, rows.Select(Map).ToList());
    }

    public async Task<IReadOnlyList<ClosureApproverResponse>?> ListApproversAsync(int projectId, int userId, CancellationToken ct)
    {
        var project = await db.OperationalProjects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == projectId, ct);
        if (project is null || !await access.CanViewOperationalProjectAsync(userId, projectId, ct)) return null;
        var ids = await EligibleApproverIdsAsync(project, userId, ct);
        return await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).OrderBy(x => x.FullName)
            .Select(x => new ClosureApproverResponse(x.Id, x.FullName ?? x.PhoneNumber,
                x.RoleEntity == null ? null : x.RoleEntity.LabelKey, x.RoleEntity == null ? null : x.RoleEntity.Name,
                x.DepartmentRoleGroupId, x.Department == null ? null : x.Department.LabelKey)).ToListAsync(ct);
    }

    public async Task<ProjectClosureResponse?> SubmitAsync(int projectId, ClosureSubmitRequest request, int userId, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var project = await db.OperationalProjects.SingleOrDefaultAsync(x => x.Id == projectId, ct);
        if (project is null || !await access.CanViewOperationalProjectAsync(userId, projectId, ct)) return null;
        if (await db.ProjectClosureGates.AnyAsync(x => x.OperationalProjectId == projectId && x.Gate == Gate
            && x.Status != ProjectClosureGateStatus.Rejected, ct))
            throw Error("CLOSURE_GATE_ALREADY_OPEN", "Cổng này đã có đề nghị đang chờ hoặc đã được duyệt.");
        var missing = await MissingAsync(project, ct);
        if (missing.Count > 0) throw Error("CLOSURE_CONDITIONS_NOT_MET", "Dự án chưa đủ điều kiện qua cổng. Xem danh sách các mục còn thiếu.");
        var eligible = await EligibleApproverIdsAsync(project, userId, ct);
        if (eligible.Count == 0)
            throw Error("CLOSURE_NO_APPROVER", "Chưa có ai giữ quyền duyệt cổng bàn giao. ADMIN cần cấp quyền \"Duyệt cổng bàn giao và quyết toán\" cho một vai trò.");
        if (!eligible.Contains(request.ApproverUserId))
            throw Error("CLOSURE_APPROVER_INVALID", "Người duyệt đã chọn không nằm trong danh sách người giữ quyền duyệt.");

        var row = new ProjectClosureGate
        {
            OperationalProjectId = projectId,
            Gate = Gate,
            SubmittedByUserId = userId,
            SubmitNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            ApproverUserId = request.ApproverUserId,
            EvidenceJson = JsonSerializer.Serialize(await EvidenceAsync(projectId, ct)),
        };
        db.ProjectClosureGates.Add(row);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        Notify(row, project, row.ApproverUserId, "projectClosure.notice.approval");
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetAsync(projectId, userId, ct);
    }

    public async Task<ProjectClosureResponse?> DecideAsync(int projectId, int gateId, ClosureDecisionRequest request, int actor, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var row = await db.ProjectClosureGates.Include(x => x.OperationalProject)
            .SingleOrDefaultAsync(x => x.Id == gateId && x.OperationalProjectId == projectId, ct);
        if (row is null) return null;
        if (row.Status != ProjectClosureGateStatus.Pending) throw Error("CLOSURE_STATE_INVALID", "Đề nghị này đã được quyết định.");
        if (row.ApproverUserId != actor || row.SubmittedByUserId == actor || !await permissions.HasAsync(actor, ApprovePermission, ct))
            throw Error("CLOSURE_NOT_APPROVER", "Chỉ người được chọn duyệt (hoặc người được ủy quyền) mới quyết định đề nghị này.");
        var note = request.Note?.Trim();
        if (!request.Approve && (note?.Length ?? 0) < MinNoteLength)
            throw Error("CLOSURE_REASON_REQUIRED", "Hãy ghi lý do trả lại (ít nhất 3 ký tự).");
        CrmConcurrency.Apply(db, row, request.RowVersion);
        if (request.Approve)
        {
            var missing = await MissingAsync(row.OperationalProject, ct);
            if (missing.Count > 0) throw Error("CLOSURE_CONDITIONS_NOT_MET", "Điều kiện qua cổng đã thay đổi từ lúc trình. Xem danh sách các mục còn thiếu.");
            row.WarrantyEndsOn = ProjectClosureConditions.WarrantyEndsOn(await DisplaySettings.TodayAsync(db, ct), await ContractFactsAsync(projectId, ct));
        }
        row.Status = request.Approve ? ProjectClosureGateStatus.Approved : ProjectClosureGateStatus.Rejected;
        row.DecidedByUserId = actor;
        row.DecidedAt = DateTime.UtcNow;
        row.DecisionNote = note;
        Notify(row, row.OperationalProject, row.SubmittedByUserId,
            request.Approve ? "projectClosure.notice.approved" : "projectClosure.notice.returned");
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await GetAsync(projectId, actor, ct);
    }

    private async Task<bool> CanReadAsync(int projectId, int userId, CancellationToken ct) =>
        await access.CanViewOperationalProjectAsync(userId, projectId, ct) ||
        await access.ReachesDelegatedRecordAsync(userId, entry =>
            entry.Item.Source == PendingApprovalSources.ProjectClosure && entry.ProjectId == projectId, ct);

    private async Task<bool> CanDecideAsync(ProjectClosureGate pending, int userId, CancellationToken ct) =>
        pending.SubmittedByUserId != userId &&
        ((pending.ApproverUserId == userId && await permissions.HasAsync(userId, ApprovePermission, ct)) ||
         await access.ReachesDelegatedRecordAsync(userId, entry =>
             entry.Item.Source == PendingApprovalSources.ProjectClosure && entry.Key == pending.Id, ct));

    /// <summary>Holders of the approve permission, minus the submitter and the author of the project (Principle X).</summary>
    private async Task<IReadOnlySet<int>> EligibleApproverIdsAsync(OperationalProject project, int submitterId, CancellationToken ct)
    {
        var holders = await permissions.ActiveHoldersAsync(db, ApprovePermission, ct);
        return holders.Where(id => id != submitterId && id != project.CreatedByUserId).ToHashSet();
    }

    private async Task<List<ClosureMissingItem>> MissingAsync(OperationalProject project, CancellationToken ct)
    {
        var handovers = await db.HandoverRecords.AsNoTracking().Where(x => x.OperationalProjectId == project.Id)
            .Select(x => new ClosureHandoverFact(x.Id, x.HandoverCode, x.Status)).ToListAsync(ct);
        return ProjectClosureConditions.HandoverSettlement(project.Status, handovers, await ContractFactsAsync(project.Id, ct));
    }

    private async Task<List<ClosureContractFact>> ContractFactsAsync(int projectId, CancellationToken ct) =>
        await db.Contracts.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.Direction == ContractDirection.Upstream)
            .Select(x => new ClosureContractFact(x.Id, x.ContractNumber, x.Type, x.Direction, x.Status, x.WarrantyMonths)).ToListAsync(ct);

    private async Task<object> EvidenceAsync(int projectId, CancellationToken ct) => new
    {
        handovers = await db.HandoverRecords.AsNoTracking().Where(x => x.OperationalProjectId == projectId)
            .Select(x => new { x.Id, x.HandoverCode, status = x.Status.ToString() }).ToListAsync(ct),
        contracts = (await ContractFactsAsync(projectId, ct)).Select(x => new { x.Id, x.Number, type = x.Type.ToString(), status = x.Status.ToString(), x.WarrantyMonths }),
    };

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
        x.DecisionNote, x.WarrantyEndsOn, CrmConcurrency.Encode(x.RowVersion));

    private static string Name(ApplicationUser user) => user.FullName ?? user.PhoneNumber ?? "";
    private static ProjectClosureException Error(string code, string message) => new(code, message);
}
