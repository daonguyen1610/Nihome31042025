using System.Globalization;
using System.Text.Json;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed class DesignScheduleOperationException(string message) : Exception(message);

public static class DesignScheduleRules
{
    private static readonly IReadOnlyDictionary<DesignScheduleStatus, DesignScheduleStatus[]> Transitions =
        new Dictionary<DesignScheduleStatus, DesignScheduleStatus[]>
        {
            [DesignScheduleStatus.NotStarted] =
                [DesignScheduleStatus.InProgress, DesignScheduleStatus.OnHold, DesignScheduleStatus.WaitingForDepartment],
            [DesignScheduleStatus.InProgress] =
                [DesignScheduleStatus.Completed, DesignScheduleStatus.OnHold, DesignScheduleStatus.WaitingForDepartment],
            [DesignScheduleStatus.OnHold] =
                [DesignScheduleStatus.InProgress, DesignScheduleStatus.WaitingForDepartment],
            [DesignScheduleStatus.WaitingForDepartment] =
                [DesignScheduleStatus.InProgress, DesignScheduleStatus.OnHold],
            [DesignScheduleStatus.Completed] = [],
        };

    public static DesignScheduleStatus ParseStatus(string value)
    {
        if (!Enum.TryParse<DesignScheduleStatus>(value?.Trim(), true, out var status) ||
            !Enum.IsDefined(status))
            throw new DesignScheduleOperationException(
                "Trạng thái không hợp lệ. Giá trị hợp lệ: NotStarted, InProgress, Completed, OnHold, WaitingForDepartment.");
        return status;
    }

    public static void ValidateDatesAndStatus(
        DateOnly plannedStart,
        DateOnly plannedEnd,
        DateOnly? actualStart,
        DateOnly? actualEnd,
        DesignScheduleStatus status,
        int progressPercent,
        int weight,
        bool isMilestone = false)
    {
        if (plannedEnd < plannedStart)
            throw new DesignScheduleOperationException("Ngày kết thúc kế hoạch không được trước ngày bắt đầu kế hoạch.");
        if (isMilestone && plannedStart != plannedEnd)
            throw new DesignScheduleOperationException("Mốc thiết kế phải có ngày bắt đầu và kết thúc kế hoạch giống nhau.");
        if (actualEnd.HasValue && !actualStart.HasValue)
            throw new DesignScheduleOperationException("Ngày kết thúc thực tế yêu cầu ngày bắt đầu thực tế.");
        if (actualEnd < actualStart)
            throw new DesignScheduleOperationException("Ngày kết thúc thực tế không được trước ngày bắt đầu thực tế.");
        if (progressPercent is < 0 or > 100)
            throw new DesignScheduleOperationException("Tiến độ phải từ 0 đến 100 phần trăm.");
        if (weight is < 1 or > 100)
            throw new DesignScheduleOperationException("Trọng số phải từ 1 đến 100.");
        if (status == DesignScheduleStatus.NotStarted &&
            (actualStart.HasValue || actualEnd.HasValue || progressPercent != 0))
            throw new DesignScheduleOperationException("NotStarted yêu cầu chưa có ngày thực tế và tiến độ bằng 0.");
        if (status == DesignScheduleStatus.InProgress && !actualStart.HasValue)
            throw new DesignScheduleOperationException("InProgress yêu cầu ngày bắt đầu thực tế.");
        if (status == DesignScheduleStatus.Completed &&
            (!actualStart.HasValue || !actualEnd.HasValue || progressPercent != 100))
            throw new DesignScheduleOperationException(
                "Completed yêu cầu ngày bắt đầu, ngày kết thúc thực tế và tiến độ bằng 100.");
        if (status != DesignScheduleStatus.Completed && actualEnd.HasValue)
            throw new DesignScheduleOperationException("Ngày kết thúc thực tế chỉ được ghi nhận khi trạng thái là Completed.");
    }

    public static void ValidateTransition(DesignScheduleStatus current, DesignScheduleStatus next)
    {
        if (current == next) return;
        if (!Transitions[current].Contains(next))
            throw new DesignScheduleOperationException(
                $"Không thể chuyển trạng thái từ {current} sang {next}.");
    }

    public static (bool BaselineReady, decimal? Progress) CalculateRollup(
        IEnumerable<(int Weight, int Progress)> sources)
    {
        var values = sources.ToList();
        var ready = values.Count > 0 && values.Sum(value => value.Weight) == 100;
        return (ready, ready
            ? Math.Round(values.Sum(value => value.Weight * value.Progress) / 100m, 2)
            : null);
    }

    public static bool HasCycle(int taskId, IReadOnlyDictionary<int, IReadOnlyCollection<int>> predecessors)
    {
        var visiting = new HashSet<int>();
        var visited = new HashSet<int>();
        return Visit(taskId);

        bool Visit(int current)
        {
            if (visited.Contains(current)) return false;
            if (!visiting.Add(current)) return true;
            foreach (var predecessor in predecessors.GetValueOrDefault(current) ?? [])
                if (Visit(predecessor)) return true;
            visiting.Remove(current);
            visited.Add(current);
            return false;
        }
    }
}

public interface IDetailDesignScheduleService
{
    Task<DesignScheduleResponse?> GetAsync(int projectId, DesignScheduleQuery query, int callerUserId, CancellationToken ct);
    Task<List<DesignScheduleOutsourceOptionResponse>> GetOutsourceOptionsAsync(int projectId, int callerUserId, CancellationToken ct);
    Task<DesignScheduleResponse> InitializeAsync(int projectId, InitializeDesignScheduleRequest request, int callerUserId, CancellationToken ct);
    Task<DesignSchedulePhaseResponse?> UpdatePhaseAsync(int projectId, int phaseId, UpsertDesignSchedulePhaseRequest request, int callerUserId, CancellationToken ct);
    Task<DesignScheduleTaskResponse?> CreateTaskAsync(int projectId, int phaseId, UpsertDesignScheduleTaskRequest request, int callerUserId, CancellationToken ct);
    Task<DesignScheduleTaskResponse?> UpdateTaskAsync(int projectId, int taskId, UpsertDesignScheduleTaskRequest request, int callerUserId, CancellationToken ct);
    Task<IReadOnlyList<TaskPriorityChangeResponse>?> GetTaskPriorityHistoryAsync(int projectId, int taskId, int callerUserId, CancellationToken ct);
    Task<IReadOnlyList<ScheduleOverrunResponse>?> GetTaskScheduleOverrunsAsync(int projectId, int taskId, int callerUserId, CancellationToken ct);
    Task<DesignScheduleTaskResponse?> SetTaskPriorityAsync(int projectId, int taskId, SetTaskPriorityRequest request, int callerUserId, CancellationToken ct);
    Task<DesignScheduleTaskResponse?> UpdateTaskProgressAsync(int projectId, int taskId, UpdateDesignScheduleTaskProgressRequest request, int callerUserId, CancellationToken ct);
    Task<DesignScheduleTaskResponse?> CompleteTaskAsync(int projectId, int taskId, string rowVersion, int callerUserId, CancellationToken ct);
    /// <param name="actedByUserId">The delegate who pressed the button, when the decision is made for the approver.</param>
    Task<DesignScheduleTaskResponse?> ReviewTaskAsync(int projectId, int taskId, ReviewDesignScheduleTaskRequest request, int callerUserId, CancellationToken ct, int? actedByUserId = null);
}

public sealed class DetailDesignScheduleService(
    AppDbContext db,
    IProjectAccessService access,
    INotificationService notifications,
    DesignTaskEmails approvalEmails,
    ILogger<DetailDesignScheduleService> logger)
    : IDetailDesignScheduleService
{
    private const string DisciplineCategory = "design_discipline";

    public async Task<DesignScheduleResponse?> GetAsync(
        int projectId,
        DesignScheduleQuery query,
        int callerUserId,
        CancellationToken ct)
    {
        if (!await access.CanViewOperationalProjectAsync(callerUserId, projectId, ct)) return null;
        var designProjectId = await GetDesignProjectIdAsync(projectId, ct, query.DesignProjectId);
        if (!designProjectId.HasValue) return null;
        if (!await access.CanViewDesignProjectAsync(callerUserId, designProjectId.Value, ct)) return null;
        return await BuildResponseAsync(projectId, designProjectId.Value, query, callerUserId, ct);
    }

    public async Task<List<DesignScheduleOutsourceOptionResponse>> GetOutsourceOptionsAsync(
        int projectId,
        int callerUserId,
        CancellationToken ct)
    {
        await EnsureCanManageAsync(projectId, callerUserId, ct);
        return await db.Contracts.AsNoTracking()
            .Where(contract => contract.OperationalProjectId == projectId &&
                contract.Direction == ContractDirection.Downstream &&
                (contract.Type == ContractType.Design || contract.Type == ContractType.Subcontract) &&
                contract.Status != ContractStatus.Cancelled && contract.VendorId.HasValue)
            .OrderBy(contract => contract.Vendor!.CompanyName)
            .ThenBy(contract => contract.ContractNumber)
            .Select(contract => new DesignScheduleOutsourceOptionResponse
            {
                VendorId = contract.VendorId!.Value,
                VendorCode = contract.Vendor!.VendorCode,
                VendorName = contract.Vendor.CompanyName,
                ContractId = contract.Id,
                ContractNumber = contract.ContractNumber,
                ContractType = contract.Type.ToString(),
            })
            .ToListAsync(ct);
    }

    public async Task<DesignScheduleResponse> InitializeAsync(
        int projectId,
        InitializeDesignScheduleRequest request,
        int callerUserId,
        CancellationToken ct)
    {
        await EnsureCanManageAsync(projectId, callerUserId, ct);
        var selectedDesignId = await GetDesignProjectIdAsync(projectId, ct, request.DesignProjectId);
        var project = await db.DesignProjects.SingleOrDefaultAsync(item =>
            item.OperationalProjectId == projectId && item.Id == selectedDesignId, ct)
            ?? throw new DesignScheduleOperationException("Dự án thiết kế không tồn tại trong Dự án.");
        await EnsureCanManageFlowAsync(projectId, project.Id, callerUserId, ct);
        if (!project.StartDate.HasValue || !project.Deadline.HasValue)
            throw new DesignScheduleOperationException(
                "Khởi tạo lịch yêu cầu Dự án thiết kế có ngày bắt đầu và hạn hoàn thành.");

        var definitions = ParseInitialization(request);
        await using var transaction = await BeginScheduleMutationAsync(projectId, ct);
        var existing = await db.DesignSchedulePhases.Where(item =>
                item.OperationalProjectId == projectId && item.DesignProjectId == project.Id)
            .OrderBy(item => item.Code)
            .ToListAsync(ct);
        if (existing.Count > 0)
        {
            var canonicalCodes = Enum.GetValues<DesignSchedulePhaseCode>();
            if (existing.Count != canonicalCodes.Length ||
                existing.Select(item => item.Code).Distinct().Count() != canonicalCodes.Length ||
                canonicalCodes.Any(code => existing.All(item => item.Code != code)) ||
                existing.Any(item => item.DesignProjectId != project.Id))
                throw new DesignScheduleOperationException(
                    "Lịch thiết kế hiện có không chứa đúng ba giai đoạn chuẩn; cần xử lý dữ liệu trước khi khởi tạo lại.");
        }
        else
        {
            var start = DateOnly.FromDateTime(project.StartDate.Value.ToUniversalTime());
            var end = DateOnly.FromDateTime(project.Deadline.Value.ToUniversalTime());
            if (end < start)
                throw new DesignScheduleOperationException("Hạn hoàn thành Dự án thiết kế không được trước ngày bắt đầu.");
            var inclusiveDays = end.DayNumber - start.DayNumber + 1;
            if (inclusiveDays < definitions.Count)
                throw new DesignScheduleOperationException(
                    "Khoảng ngày Dự án thiết kế phải có ít nhất ba ngày để khởi tạo ba giai đoạn không chồng lấn.");
            var baseLength = inclusiveDays / definitions.Count;
            var remainder = inclusiveDays % definitions.Count;
            var phaseStart = start;
            var now = DateTime.UtcNow;
            foreach (var (code, weight, index) in definitions.Select((value, index) =>
                         (value.Code, value.Weight, index)))
            {
                var phaseLength = baseLength + (index < remainder ? 1 : 0);
                var phaseEnd = phaseStart.AddDays(phaseLength - 1);
                var phase = new DesignSchedulePhase
                {
                    OperationalProjectId = projectId,
                    DesignProjectId = project.Id,
                    Code = code,
                    PlannedStart = phaseStart,
                    PlannedEnd = phaseEnd,
                    Status = DesignScheduleStatus.NotStarted,
                    ProgressPercent = 0,
                    Weight = weight,
                    CreatedAt = now,
                    UpdatedAt = now,
                    CreatedByUserId = callerUserId,
                    UpdatedByUserId = callerUserId,
                };
                db.DesignSchedulePhases.Add(phase);
                phaseStart = phaseEnd.AddDays(1);
            }
            await db.SaveChangesAsync(ct);
            foreach (var phase in await db.DesignSchedulePhases.Where(item =>
                         item.OperationalProjectId == projectId && item.DesignProjectId == project.Id).ToListAsync(ct))
                await AddHistoryAsync(phase, "Phase", phase.Id, "Initialized", callerUserId, ct);
        }

        if (transaction is not null) await transaction.CommitAsync(ct);

        return await BuildResponseAsync(projectId, project.Id, new DesignScheduleQuery(), callerUserId, ct);
    }

    public async Task<DesignSchedulePhaseResponse?> UpdatePhaseAsync(
        int projectId,
        int phaseId,
        UpsertDesignSchedulePhaseRequest request,
        int callerUserId,
        CancellationToken ct)
    {
        await EnsureCanManageAsync(projectId, callerUserId, ct);
        await using var transaction = await BeginScheduleMutationAsync(projectId, ct);
        var phase = await db.DesignSchedulePhases.SingleOrDefaultAsync(item =>
            item.Id == phaseId && item.OperationalProjectId == projectId, ct);
        if (phase is null) return null;
        await EnsureCanManageFlowAsync(projectId, phase.DesignProjectId, callerUserId, ct);
        var status = DesignScheduleRules.ParseStatus(request.Status);
        // Phases complete only when their last task is approved; a completed phase can still have its dates corrected.
        if (status == DesignScheduleStatus.Completed && phase.Status != DesignScheduleStatus.Completed)
            throw new DesignScheduleOperationException(
                "Dùng thao tác Hoàn thành để tự động gửi đầu việc đến đúng người duyệt.");
        DesignScheduleRules.ValidateTransition(phase.Status, status);
        var plannedStart = RequireDate(request.PlannedStart, "Ngày bắt đầu kế hoạch");
        var plannedEnd = RequireDate(request.PlannedEnd, "Ngày kết thúc kế hoạch");
        DesignScheduleRules.ValidateDatesAndStatus(plannedStart, plannedEnd,
            request.ActualStart, request.ActualEnd, status, request.ProgressPercent, request.Weight);
        var baseline = await db.DesignSchedulePhases.AsNoTracking()
            .Where(item => item.OperationalProjectId == projectId && item.DesignProjectId == phase.DesignProjectId)
            .Select(item => new { item.Id, item.DesignProjectId, item.Code, item.Weight })
            .ToListAsync(ct);
        var canonicalCodes = Enum.GetValues<DesignSchedulePhaseCode>();
        if (baseline.Count != canonicalCodes.Length ||
            baseline.Select(item => item.Code).Distinct().Count() != canonicalCodes.Length ||
            canonicalCodes.Any(code => baseline.All(item => item.Code != code)) ||
            baseline.Any(item => item.DesignProjectId != phase.DesignProjectId))
            throw new DesignScheduleOperationException(
                "Lịch thiết kế hiện có không chứa đúng ba giai đoạn chuẩn; cần xử lý dữ liệu trước khi cập nhật.");
        var resultingWeightTotal = request.Weight + baseline
            .Where(item => item.Id != phaseId)
            .Sum(item => item.Weight);
        if (resultingWeightTotal != 100)
            throw new DesignScheduleOperationException("Tổng trọng số ba giai đoạn phải bằng 100.");
        CrmConcurrency.Apply(db, phase, request.RowVersion);
        phase.PlannedStart = plannedStart;
        phase.PlannedEnd = plannedEnd;
        phase.ActualStart = request.ActualStart;
        phase.ActualEnd = request.ActualEnd;
        phase.Status = status;
        phase.ProgressPercent = request.ProgressPercent;
        phase.Weight = request.Weight;
        phase.UpdatedAt = DateTime.UtcNow;
        phase.UpdatedByUserId = callerUserId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        var response = await MapPhaseAsync(phase.Id, ct);
        await AddHistoryAsync(phase, "Phase", phase.Id, "Updated", callerUserId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return response;
    }

    public async Task<DesignScheduleTaskResponse?> CreateTaskAsync(
        int projectId,
        int phaseId,
        UpsertDesignScheduleTaskRequest request,
        int callerUserId,
        CancellationToken ct)
    {
        await EnsureCanManageAsync(projectId, callerUserId, ct);
        await using var transaction = await BeginScheduleMutationAsync(projectId, ct);
        var phase = await db.DesignSchedulePhases.AsNoTracking().SingleOrDefaultAsync(item =>
            item.Id == phaseId && item.OperationalProjectId == projectId, ct);
        if (phase is null) return null;
        await EnsureCanManageFlowAsync(projectId, phase.DesignProjectId, callerUserId, ct);
        if (string.IsNullOrWhiteSpace(request.Code))
            request.Code = await NextTaskCodeAsync(projectId, phase.DesignProjectId, phase.Code, ct);
        var (status, frame) = await ValidateTaskAsync(projectId, phase.DesignProjectId, null, request, ct);
        var predecessorIds = NormalizePredecessors(request.PredecessorTaskIds);
        var ccMemberIds = NormalizeMemberIds(request.CcMemberIds);
        await ValidatePredecessorScopeAsync(projectId, predecessorIds, ct, phase.DesignProjectId);
        var plannedStart = RequireDate(request.PlannedStart, "Ngày bắt đầu kế hoạch");
        var plannedEnd = RequireDate(request.PlannedEnd, "Ngày kết thúc kế hoạch");
        var now = DateTime.UtcNow;
        var task = new DesignScheduleTask
        {
            OperationalProjectId = projectId,
            DesignProjectId = phase.DesignProjectId,
            PhaseId = phase.Id,
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            Description = NormalizeOptional(request.Description),
            DepartmentCode = NormalizeDepartmentCode(request.DepartmentCode),
            DisciplineCode = NormalizeDisciplineCode(request.DisciplineCode),
            AssigneeMemberId = request.AssigneeMemberId,
            ApproverMemberId = request.ApproverMemberId,
            ParentTaskId = request.ParentTaskId,
            ProjectScheduleNodeId = request.ProjectScheduleNodeId,
            ResourceSummary = NormalizeOptional(request.ResourceSummary),
            VendorId = request.VendorId,
            DownstreamContractId = request.DownstreamContractId,
            Priority = ReadPriority(request.Priority, TaskPriority.Medium),
            IsCritical = request.IsCritical,
            IsMilestone = request.IsMilestone,
            PlannedStart = plannedStart,
            PlannedEnd = plannedEnd,
            ActualStart = request.ActualStart,
            ActualEnd = request.ActualEnd,
            Status = status,
            ProgressPercent = request.ProgressPercent,
            Weight = request.Weight,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedByUserId = callerUserId,
            UpdatedByUserId = callerUserId,
        };
        db.DesignScheduleTasks.Add(task);
        await db.SaveChangesAsync(ct);
        await ReplaceDependenciesAsync(task, predecessorIds, ct);
        ReplaceCcMembers(task, ccMemberIds);
        var overrun = await ProjectScheduleFrame.RecordAsync(
            db, frame, projectId, TaskPrioritySources.DesignTask, task.Id, callerUserId, ct);
        await db.SaveChangesAsync(ct);
        var response = await MapTaskAsync(task.Id, ct);
        await AddHistoryAsync(task, "Task", task.Id, "Created", callerUserId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        await NotifyAssigneeAsync(task, callerUserId, projectId, ct);
        await NotifyOverrunAsync(overrun, task, callerUserId, ct);
        return response;
    }

    public async Task<DesignScheduleTaskResponse?> UpdateTaskAsync(
        int projectId,
        int taskId,
        UpsertDesignScheduleTaskRequest request,
        int callerUserId,
        CancellationToken ct)
    {
        await EnsureCanManageAsync(projectId, callerUserId, ct);
        await using var transaction = await BeginScheduleMutationAsync(projectId, ct);
        var task = await db.DesignScheduleTasks.Include(item => item.Predecessors)
            .Include(item => item.CcMembers).SingleOrDefaultAsync(item =>
            item.Id == taskId && item.OperationalProjectId == projectId, ct);
        if (task is null) return null;
        await EnsureCanManageFlowAsync(projectId, task.DesignProjectId, callerUserId, ct);
        if (task.ApprovalStatus is DesignTaskApprovalStatus.Pending or DesignTaskApprovalStatus.Approved)
            throw new DesignScheduleOperationException(
                "Đầu việc đang chờ duyệt hoặc đã duyệt không được sửa nội dung.");
        if (string.IsNullOrWhiteSpace(request.Code)) request.Code = task.Code;
        var (status, frame) = await ValidateTaskAsync(projectId, task.DesignProjectId, task, request, ct);
        DesignScheduleRules.ValidateTransition(task.Status, status);
        var predecessorIds = NormalizePredecessors(request.PredecessorTaskIds);
        var ccMemberIds = NormalizeMemberIds(request.CcMemberIds);
        var plannedStart = RequireDate(request.PlannedStart, "Ngày bắt đầu kế hoạch");
        var plannedEnd = RequireDate(request.PlannedEnd, "Ngày kết thúc kế hoạch");
        CrmConcurrency.Apply(db, task, request.RowVersion);
        var reassigned = task.AssigneeMemberId != request.AssigneeMemberId;
        task.Code = request.Code.Trim();
        task.Name = request.Name.Trim();
        task.Description = NormalizeOptional(request.Description);
        task.DepartmentCode = NormalizeDepartmentCode(request.DepartmentCode);
        task.DisciplineCode = NormalizeDisciplineCode(request.DisciplineCode);
        task.AssigneeMemberId = request.AssigneeMemberId;
        task.ApproverMemberId = request.ApproverMemberId;
        task.ParentTaskId = request.ParentTaskId;
        task.ProjectScheduleNodeId = request.ProjectScheduleNodeId;
        task.ResourceSummary = NormalizeOptional(request.ResourceSummary);
        task.VendorId = request.VendorId;
        task.DownstreamContractId = request.DownstreamContractId;
        task.Priority = await TaskPriorityHistory.ChangeAsync(db, TaskPrioritySources.DesignTask, task.Id, task.Priority,
            request.Priority, request.PriorityReason, callerUserId, message => new DesignScheduleOperationException(message), ct);
        task.IsCritical = request.IsCritical;
        task.IsMilestone = request.IsMilestone;
        task.PlannedStart = plannedStart;
        task.PlannedEnd = plannedEnd;
        task.ActualStart = request.ActualStart;
        task.ActualEnd = request.ActualEnd;
        task.Status = status;
        task.ProgressPercent = request.ProgressPercent;
        task.Weight = request.Weight;
        task.UpdatedAt = DateTime.UtcNow;
        task.UpdatedByUserId = callerUserId;
        await ReplaceDependenciesAsync(task, predecessorIds, ct);
        ReplaceCcMembers(task, ccMemberIds);
        var overrun = await ProjectScheduleFrame.RecordAsync(
            db, frame, projectId, TaskPrioritySources.DesignTask, task.Id, callerUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        var response = await MapTaskAsync(task.Id, ct);
        await AddHistoryAsync(task, "Task", task.Id, "Updated", callerUserId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        if (reassigned) await NotifyAssigneeAsync(task, callerUserId, projectId, ct);
        await NotifyOverrunAsync(overrun, task, callerUserId, ct);
        return response;
    }

    public async Task<DesignScheduleTaskResponse?> SetTaskPriorityAsync(
        int projectId,
        int taskId,
        SetTaskPriorityRequest request,
        int callerUserId,
        CancellationToken ct)
    {
        await using var transaction = await BeginScheduleMutationAsync(projectId, ct);
        var task = await db.DesignScheduleTasks
            .Include(item => item.AssigneeMember)
            .SingleOrDefaultAsync(item => item.Id == taskId && item.OperationalProjectId == projectId, ct);
        if (task is null) return null;
        await EnsureDossierOpenAsync(task.DesignProjectId, ct);
        if (task.AssigneeMember.UserId == callerUserId)
            await EnsureActiveAssignmentAsync(task, ct);
        else
        {
            await EnsureCanManageAsync(projectId, callerUserId, ct);
            await EnsureCanManageFlowAsync(projectId, task.DesignProjectId, callerUserId, ct);
        }
        if (task.Status == DesignScheduleStatus.Completed)
            throw new DesignScheduleOperationException("Đầu việc đã hoàn thành nên không đổi mức ưu tiên được.");
        var priority = await TaskPriorityHistory.ChangeAsync(db, TaskPrioritySources.DesignTask, task.Id, task.Priority,
            request.Priority, request.Reason, callerUserId, message => new DesignScheduleOperationException(message), ct);
        if (task.Priority != priority)
        {
            CrmConcurrency.Apply(db, task, request.RowVersion);
            task.Priority = priority;
            task.UpdatedAt = DateTime.UtcNow;
            task.UpdatedByUserId = callerUserId;
            await CrmConcurrency.SaveChangesAsync(db, ct);
            await AddHistoryAsync(task, "Task", task.Id, "PriorityChanged", callerUserId, ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        return await MapTaskAsync(task.Id, ct);
    }

    public async Task<IReadOnlyList<TaskPriorityChangeResponse>?> GetTaskPriorityHistoryAsync(
        int projectId, int taskId, int callerUserId, CancellationToken ct) =>
        await CanViewTaskHistoryAsync(projectId, taskId, callerUserId, ct)
            ? await TaskPriorityHistory.ListAsync(db, TaskPrioritySources.DesignTask, taskId, ct)
            : null;

    public async Task<IReadOnlyList<ScheduleOverrunResponse>?> GetTaskScheduleOverrunsAsync(
        int projectId, int taskId, int callerUserId, CancellationToken ct) =>
        await CanViewTaskHistoryAsync(projectId, taskId, callerUserId, ct)
            ? await ProjectScheduleFrame.ListAsync(db, TaskPrioritySources.DesignTask, taskId, ct)
            : null;

    private async Task<bool> CanViewTaskHistoryAsync(int projectId, int taskId, int callerUserId, CancellationToken ct)
    {
        var dossierId = await db.DesignScheduleTasks.AsNoTracking()
            .Where(item => item.Id == taskId && item.OperationalProjectId == projectId)
            .Select(item => (int?)item.DesignProjectId).SingleOrDefaultAsync(ct);
        return dossierId is not null &&
            await access.CanViewOperationalProjectAsync(callerUserId, projectId, ct) &&
            await access.CanViewDesignProjectAsync(callerUserId, dossierId.Value, ct);
    }

    private static TaskPriority ReadPriority(string? value, TaskPriority current) =>
        TaskPriorityRules.TryRead(value, current, out var priority)
            ? priority
            : throw new DesignScheduleOperationException(TaskPriorityRules.InvalidMessage);

    public async Task<DesignScheduleTaskResponse?> UpdateTaskProgressAsync(
        int projectId,
        int taskId,
        UpdateDesignScheduleTaskProgressRequest request,
        int callerUserId,
        CancellationToken ct)
    {
        await using var transaction = await BeginScheduleMutationAsync(projectId, ct);
        var task = await db.DesignScheduleTasks
            .Include(item => item.AssigneeMember)
            .SingleOrDefaultAsync(item => item.Id == taskId && item.OperationalProjectId == projectId, ct);
        if (task is null) return null;
        await EnsureDossierOpenAsync(task.DesignProjectId, ct);
        if (task.AssigneeMember.UserId != callerUserId)
            throw new DesignScheduleOperationException(
                "Chỉ người phụ trách đầu việc được tự bắt đầu và cập nhật tiến độ. Người quản lý lịch cập nhật tại nút Sửa.");
        await EnsureActiveAssignmentAsync(task, ct);
        if (task.ApprovalStatus == DesignTaskApprovalStatus.Pending)
            throw new DesignScheduleOperationException(
                "Đầu việc đang chờ duyệt nên chưa cập nhật được tiến độ. Hãy chờ người duyệt phản hồi.");
        if (task.ApprovalStatus == DesignTaskApprovalStatus.Approved)
            throw new DesignScheduleOperationException("Đầu việc đã được duyệt nên không cập nhật tiến độ được nữa.");
        if (task.Status is not (DesignScheduleStatus.NotStarted or DesignScheduleStatus.InProgress))
            throw new DesignScheduleOperationException(
                "Đầu việc đang tạm dừng hoặc chờ phòng ban khác. Người quản lý lịch cần mở lại trước khi bạn tiếp tục.");
        if (request.ProgressPercent is < 0 or > 99)
            throw new DesignScheduleOperationException(
                "Tiến độ phải từ 0 đến 99%. Khi xong việc, bấm Hoàn thành & gửi duyệt.");

        CrmConcurrency.Apply(db, task, request.RowVersion);
        var now = DateTime.UtcNow;
        var started = task.Status == DesignScheduleStatus.NotStarted;
        task.Status = DesignScheduleStatus.InProgress;
        // Actual dates are calendar dates in the business time zone, not the UTC date.
        task.ActualStart ??= await DisplaySettings.TodayAsync(db, ct);
        task.ProgressPercent = request.ProgressPercent;
        task.UpdatedAt = now;
        task.UpdatedByUserId = callerUserId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await AddHistoryAsync(task, "Task", task.Id, started ? "Started" : "ProgressUpdated", callerUserId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return await MapTaskAsync(task.Id, ct);
    }

    public async Task<DesignScheduleTaskResponse?> CompleteTaskAsync(
        int projectId, int taskId, string rowVersion, int callerUserId, CancellationToken ct)
    {
        await using var transaction = await BeginScheduleMutationAsync(projectId, ct);
        var task = await db.DesignScheduleTasks
            .Include(item => item.AssigneeMember)
            .Include(item => item.ApproverMember)
            .Include(item => item.CcMembers).ThenInclude(item => item.Member)
            .Include(item => item.Predecessors)
            .SingleOrDefaultAsync(item => item.Id == taskId && item.OperationalProjectId == projectId, ct);
        if (task is null) return null;
        await EnsureDossierOpenAsync(task.DesignProjectId, ct);
        if (task.AssigneeMember.UserId != callerUserId)
            throw new DesignScheduleOperationException("Chỉ người phụ trách được đánh dấu hoàn thành đầu việc thiết kế.");
        await EnsureActiveAssignmentAsync(task, ct);
        if (task.ApprovalStatus == DesignTaskApprovalStatus.Pending)
            throw new DesignScheduleOperationException("Đầu việc đã được gửi duyệt.");
        if (task.ApprovalStatus == DesignTaskApprovalStatus.Approved)
            throw new DesignScheduleOperationException("Đầu việc đã được duyệt và không thể gửi lại.");
        await approvalEmails.EnsureReachableAsync(task.ApproverMember.UserId, ct);

        var hasIncompletePredecessor = await db.DesignScheduleTaskDependencies.AsNoTracking()
            .Where(item => item.TaskId == taskId)
            .AnyAsync(item => item.PredecessorTask.Status != DesignScheduleStatus.Completed ||
                              item.PredecessorTask.ApprovalStatus != DesignTaskApprovalStatus.Approved, ct);
        if (hasIncompletePredecessor)
            throw new DesignScheduleOperationException(
                "Mọi công việc tiền nhiệm phải hoàn thành và được duyệt trước khi gửi đầu việc này.");

        CrmConcurrency.Apply(db, task, rowVersion);
        var now = DateTime.UtcNow;
        task.Status = DesignScheduleStatus.Completed;
        task.ProgressPercent = 100;
        var today = await DisplaySettings.TodayAsync(db, ct);
        task.ActualStart ??= today;
        task.ActualEnd = today;
        task.ApprovalStatus = DesignTaskApprovalStatus.Pending;
        task.SubmittedAt = now;
        task.SubmittedByUserId = callerUserId;
        task.ReviewedAt = null;
        task.ReviewedByUserId = null;
        task.ReviewComment = null;
        task.UpdatedAt = now;
        task.UpdatedByUserId = callerUserId;
        await approvalEmails.EnqueueRequestAsync(task, callerUserId, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await AddHistoryAsync(task, "Task", task.Id, "Submitted", callerUserId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);

        var recipients = task.CcMembers.Select(item => item.Member.UserId)
            .Append(task.ApproverMember.UserId).Distinct().ToList();
        await NotifyTaskAsync(recipients, "design-task.awaiting-approval", task, projectId);
        return await MapTaskAsync(task.Id, ct);
    }

    public async Task<DesignScheduleTaskResponse?> ReviewTaskAsync(
        int projectId, int taskId, ReviewDesignScheduleTaskRequest request, int callerUserId, CancellationToken ct,
        int? actedByUserId = null)
    {
        await using var transaction = await BeginScheduleMutationAsync(projectId, ct);
        var task = await db.DesignScheduleTasks
            .Include(item => item.AssigneeMember)
            .Include(item => item.ApproverMember)
            .Include(item => item.CcMembers).ThenInclude(item => item.Member)
            .Include(item => item.Predecessors)
            .SingleOrDefaultAsync(item => item.Id == taskId && item.OperationalProjectId == projectId, ct);
        if (task is null) return null;
        await EnsureDossierOpenAsync(task.DesignProjectId, ct);
        if (task.ApproverMember.UserId != callerUserId)
            throw new DesignScheduleOperationException("Chỉ người duyệt đã được chỉ định được duyệt đầu việc này.");
        await EnsureActiveAssignmentAsync(task, ct);
        if (task.AssigneeMember.UserId == callerUserId)
            throw new DesignScheduleOperationException("Người thực hiện không được tự duyệt đầu việc của mình.");
        if (task.ApprovalStatus != DesignTaskApprovalStatus.Pending)
            throw new DesignScheduleOperationException("Chỉ đầu việc đang chờ duyệt mới được xử lý.");

        var decision = request.Decision.Trim();
        var approved = decision.Equals("Approve", StringComparison.OrdinalIgnoreCase);
        var rejected = decision.Equals("Reject", StringComparison.OrdinalIgnoreCase);
        if (!approved && !rejected)
            throw new DesignScheduleOperationException("Quyết định duyệt phải là Approve hoặc Reject.");
        if (rejected && string.IsNullOrWhiteSpace(request.Comment))
            throw new DesignScheduleOperationException(
                "Lý do từ chối là bắt buộc. Ví dụ: Cập nhật lại kích thước trục A-3.");

        CrmConcurrency.Apply(db, task, request.RowVersion);
        var now = DateTime.UtcNow;
        task.ApprovalStatus = approved ? DesignTaskApprovalStatus.Approved : DesignTaskApprovalStatus.Rejected;
        task.ReviewedAt = now;
        task.ReviewedByUserId = callerUserId;
        task.ReviewComment = NormalizeOptional(request.Comment);
        if (rejected)
        {
            task.Status = DesignScheduleStatus.InProgress;
            task.ProgressPercent = Math.Min(task.ProgressPercent, 99);
            task.ActualEnd = null;
        }
        task.UpdatedAt = now;
        task.UpdatedByUserId = callerUserId;
        await approvalEmails.EnqueueResultAsync(approved ? DesignTaskEmails.Approved : DesignTaskEmails.Rejected, task,
            callerUserId, actedByUserId, task.ReviewComment, ct);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await AddHistoryAsync(task, "Task", task.Id, approved ? "Approved" : "Rejected", callerUserId, ct);
        var opened = approved ? await OpenNextStepsAsync(task, callerUserId, ct) : [];
        if (transaction is not null) await transaction.CommitAsync(ct);

        await NotifyTaskAsync([task.AssigneeMember.UserId],
            approved ? "design-task.approved" : "design-task.rejected", task, projectId);
        foreach (var next in opened)
            await NotifyTaskAsync([next.AssigneeMember.UserId], "design-task.opened", next, projectId);
        return await MapTaskAsync(task.Id, ct);
    }

    /// <summary>
    /// Approval moves the flow on: successors whose predecessors are now all approved start, and once
    /// every task of the phase is approved the phase completes and the next phase starts with its ready tasks.
    /// </summary>
    private async Task<List<DesignScheduleTask>> OpenNextStepsAsync(
        DesignScheduleTask approved, int callerUserId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var today = await DisplaySettings.TodayAsync(db, ct);
        var phases = await db.DesignSchedulePhases.Where(item =>
                item.OperationalProjectId == approved.OperationalProjectId &&
                item.DesignProjectId == approved.DesignProjectId)
            .OrderBy(item => item.Code).ToListAsync(ct);
        var phase = phases.Single(item => item.Id == approved.PhaseId);
        int? openedPhaseId = null;
        var phaseCompleted = false;
        var phaseTasks = await db.DesignScheduleTasks.AsNoTracking().Where(item => item.PhaseId == phase.Id)
            .Select(item => new { item.ApprovalStatus, item.ActualStart }).ToListAsync(ct);
        if (phase.Status != DesignScheduleStatus.Completed &&
            phaseTasks.All(item => item.ApprovalStatus == DesignTaskApprovalStatus.Approved))
        {
            var firstStart = phaseTasks.Min(item => item.ActualStart);
            phase.ActualStart ??= firstStart is { } start && start < today ? start : today;
            phase.ActualEnd = today;
            phase.Status = DesignScheduleStatus.Completed;
            phase.ProgressPercent = 100;
            phase.UpdatedAt = now;
            phase.UpdatedByUserId = callerUserId;
            phaseCompleted = true;
            var next = phases.FirstOrDefault(item => item.Code > phase.Code);
            if (next?.Status == DesignScheduleStatus.NotStarted)
            {
                next.Status = DesignScheduleStatus.InProgress;
                next.ActualStart = today;
                next.UpdatedAt = now;
                next.UpdatedByUserId = callerUserId;
                openedPhaseId = next.Id;
            }
        }

        var opened = await db.DesignScheduleTasks
            .Include(item => item.AssigneeMember)
            .Where(item => item.DesignProjectId == approved.DesignProjectId &&
                item.Status == DesignScheduleStatus.NotStarted &&
                (item.PhaseId == openedPhaseId ||
                 item.Predecessors.Any(link => link.PredecessorTaskId == approved.Id) &&
                 (item.PhaseId == approved.PhaseId || item.Phase.Status == DesignScheduleStatus.InProgress)) &&
                item.Predecessors.All(link =>
                    link.PredecessorTask.Status == DesignScheduleStatus.Completed &&
                    link.PredecessorTask.ApprovalStatus == DesignTaskApprovalStatus.Approved))
            .ToListAsync(ct);
        foreach (var next in opened)
        {
            next.Status = DesignScheduleStatus.InProgress;
            next.ActualStart = today;
            next.UpdatedAt = now;
            next.UpdatedByUserId = callerUserId;
        }
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (phaseCompleted)
        {
            await AddHistoryAsync(phase, "Phase", phase.Id, "Completed", callerUserId, ct);
            if (openedPhaseId.HasValue)
                await AddHistoryAsync(phases.Single(item => item.Id == openedPhaseId), "Phase", openedPhaseId.Value,
                    "Started", callerUserId, ct);
        }
        foreach (var next in opened)
            await AddHistoryAsync(next, "Task", next.Id, "Opened", callerUserId, ct);
        return opened;
    }

    private async Task EnsureActiveAssignmentAsync(DesignScheduleTask task, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var activeMembers = await db.OperationalProjectMembers.AsNoTracking()
            .Where(member => (member.Id == task.AssigneeMemberId || member.Id == task.ApproverMemberId) &&
                member.OperationalProjectId == task.OperationalProjectId && member.User.IsActive &&
                member.DesignProjectId == task.DesignProjectId &&
                member.StartedAt <= now && (!member.EndedAt.HasValue || member.EndedAt > now))
            .Select(member => new
            {
                member.Id,
                IsDesignLead = member.Roles.Any(role => role.StartedAt <= now &&
                    (!role.EndedAt.HasValue || role.EndedAt > now) && role.RoleCode == ProjectTeamRoleCode.DesignLead &&
                    (role.Scope == ProjectRoleScope.Project ||
                     role.Scope == ProjectRoleScope.Module && role.ScopeValue == "Design" ||
                     role.Scope == ProjectRoleScope.Discipline)),
                member.UserId,
            }).ToListAsync(ct);
        if (activeMembers.All(member => member.Id != task.AssigneeMemberId) ||
            activeMembers.All(member => member.Id != task.ApproverMemberId))
            throw new DesignScheduleOperationException(
                "Người phụ trách và người duyệt phải còn phân công hiệu lực trong Dự án.");
        var approver = activeMembers.Single(member => member.Id == task.ApproverMemberId);
        var assignedLead = await db.DesignProjects.AsNoTracking()
            .Where(project => project.Id == task.DesignProjectId)
            .Select(project => project.DesignLeadUserId).SingleAsync(ct);
        if (!approver.IsDesignLead && approver.UserId != assignedLead)
            throw new DesignScheduleOperationException(
                "Người duyệt phải còn được phân công Design Lead của Dự án hoặc bộ môn.");
    }

    private async Task<(DesignScheduleStatus Status, FrameEvaluation? Frame)> ValidateTaskAsync(
        int projectId,
        int designProjectId,
        DesignScheduleTask? existing,
        UpsertDesignScheduleTaskRequest request,
        CancellationToken ct)
    {
        var taskId = existing?.Id;
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new DesignScheduleOperationException("Tên công việc là bắt buộc.");
        var status = DesignScheduleRules.ParseStatus(request.Status);
        if (status == DesignScheduleStatus.Completed)
            throw new DesignScheduleOperationException(
                "Dùng thao tác Hoàn thành để tự động gửi đầu việc đến đúng người duyệt.");
        var plannedStart = RequireDate(request.PlannedStart, "Ngày bắt đầu kế hoạch");
        var plannedEnd = RequireDate(request.PlannedEnd, "Ngày kết thúc kế hoạch");
        DesignScheduleRules.ValidateDatesAndStatus(plannedStart, plannedEnd,
            request.ActualStart, request.ActualEnd, status, request.ProgressPercent, request.Weight,
            request.IsMilestone);
        var department = NormalizeDepartmentCode(request.DepartmentCode);
        if (!await db.RoleGroups.AsNoTracking().AnyAsync(group =>
                group.IsActive && group.Code.ToUpper() == department, ct))
            throw new DesignScheduleOperationException(
                "Phòng ban không hợp lệ hoặc đã ngừng hoạt động. Phòng ban phải là nhóm vai trò đang hoạt động.");
        var discipline = NormalizeDisciplineCode(request.DisciplineCode);
        if (discipline is not null && !await db.MasterDataOptions.AsNoTracking().AnyAsync(option =>
                option.Category == DisciplineCategory && option.Code == discipline && option.IsActive, ct))
            throw new DesignScheduleOperationException(
                "Bộ môn không hợp lệ hoặc đã ngừng hoạt động.");
        if (request.VendorId.HasValue != request.DownstreamContractId.HasValue)
            throw new DesignScheduleOperationException(
                "Công việc thiết kế thuê ngoài phải chọn đồng thời nhà cung cấp và hợp đồng đầu vào.");
        if (request.DownstreamContractId.HasValue && !await db.Contracts.AsNoTracking().AnyAsync(contract =>
                contract.Id == request.DownstreamContractId &&
                contract.OperationalProjectId == projectId &&
                contract.Direction == ContractDirection.Downstream &&
                (contract.Type == ContractType.Design || contract.Type == ContractType.Subcontract) &&
                contract.VendorId == request.VendorId &&
                contract.Status != ContractStatus.Cancelled, ct))
            throw new DesignScheduleOperationException(
                "Hợp đồng thiết kế thuê ngoài phải thuộc cùng Dự án, đúng nhà cung cấp, có chiều đầu vào và loại Thiết kế hoặc Thầu phụ.");
        if (!await db.OperationalProjectMembers.AsNoTracking().AnyAsync(member =>
                member.Id == request.AssigneeMemberId && member.OperationalProjectId == projectId &&
                member.DesignProjectId == designProjectId &&
                member.EndedAt == null && member.User.IsActive, ct))
            throw new DesignScheduleOperationException(
                "Người phụ trách phải là thành viên đang hiệu lực của cùng Dự án.");
        var ccMemberIds = NormalizeMemberIds(request.CcMemberIds);
        var memberIds = ccMemberIds.Append(request.AssigneeMemberId)
            .Append(request.ApproverMemberId).Distinct().ToList();
        var activeMembers = await db.OperationalProjectMembers.AsNoTracking().Where(member =>
            memberIds.Contains(member.Id) && member.OperationalProjectId == projectId &&
            member.DesignProjectId == designProjectId &&
            member.EndedAt == null && member.User.IsActive)
            .Select(member => new
            {
                member.Id,
                member.UserId,
                IsDesignLead = member.Roles.Any(role => role.EndedAt == null &&
                    role.RoleCode == ProjectTeamRoleCode.DesignLead &&
                    (role.Scope == ProjectRoleScope.Project ||
                     role.Scope == ProjectRoleScope.Module && role.ScopeValue == "Design" ||
                     role.Scope == ProjectRoleScope.Discipline)),
            })
            .ToListAsync(ct);
        if (activeMembers.Count != memberIds.Count)
            throw new DesignScheduleOperationException(
                "Người duyệt và người CC phải là thành viên đang hiệu lực của cùng Dự án.");
        if (request.AssigneeMemberId == request.ApproverMemberId)
            throw new DesignScheduleOperationException("Người duyệt phải khác người phụ trách đầu việc.");
        if (activeMembers.Single(member => member.Id == request.AssigneeMemberId).UserId ==
            activeMembers.Single(member => member.Id == request.ApproverMemberId).UserId)
            throw new DesignScheduleOperationException(
                "Người duyệt phải là một người khác người phụ trách đầu việc.");
        var approver = activeMembers.Single(member => member.Id == request.ApproverMemberId);
        var assignedDesignLeadUserId = await db.DesignProjects.AsNoTracking()
            .Where(item => item.Id == designProjectId && item.OperationalProjectId == projectId)
            .Select(item => item.DesignLeadUserId)
            .SingleOrDefaultAsync(ct);
        if (!approver.IsDesignLead && approver.UserId != assignedDesignLeadUserId)
            throw new DesignScheduleOperationException(
                "Người duyệt đầu việc phải là Design Lead được phân công cho Dự án hoặc bộ môn.");
        if (ccMemberIds.Contains(request.AssigneeMemberId) || ccMemberIds.Contains(request.ApproverMemberId))
            throw new DesignScheduleOperationException(
                "Danh sách CC không được trùng người phụ trách hoặc người duyệt.");
        if (request.ParentTaskId.HasValue)
        {
            if (request.ParentTaskId == taskId)
                throw new DesignScheduleOperationException("Đầu việc không thể là công việc cha của chính nó.");
            if (!await db.DesignScheduleTasks.AsNoTracking().AnyAsync(item =>
                    item.Id == request.ParentTaskId && item.OperationalProjectId == projectId &&
                    item.DesignProjectId == designProjectId, ct))
                throw new DesignScheduleOperationException("Công việc cha phải thuộc cùng lịch thiết kế.");
            if (taskId.HasValue && await WouldCreateParentCycleAsync(taskId.Value, request.ParentTaskId.Value, ct))
                throw new DesignScheduleOperationException("Cấu trúc đầu việc con tạo thành vòng lặp.");
        }
        if (await db.DesignScheduleTasks.AsNoTracking().AnyAsync(item =>
                item.OperationalProjectId == projectId && item.Code == request.Code.Trim() &&
                item.DesignProjectId == designProjectId &&
                item.Id != taskId, ct))
            throw new DesignScheduleOperationException("Mã công việc đã tồn tại trong lịch thiết kế.");
        // Last, so nobody types an overrun reason for a save that another rule refuses anyway.
        var frame = await ProjectScheduleFrame.EvaluateAsync(db, projectId, TaskPrioritySources.DesignTask, taskId,
            new FrameInput(request.ProjectScheduleNodeId, plannedStart, plannedEnd, existing?.ProjectScheduleNodeId,
                existing?.PlannedStart, existing?.PlannedEnd, Reason: request.ScheduleOverrunReason),
            FrameRefused, ct);
        return (status, frame);
    }

    private static DesignScheduleOperationException FrameRefused(FrameRefusal refusal, FrameWindow? frame) =>
        new(refusal switch
        {
            FrameRefusal.NoPublishedSchedule => "Chưa có tiến độ tổng thể đã phát hành để liên kết đầu việc.",
            FrameRefusal.NodeRequired => "Cần liên kết đầu việc với một mốc WBS trong tiến độ tổng thể đã phát hành.",
            FrameRefusal.NodeNotPublished => "Mốc WBS đã bị gỡ khỏi tiến độ tổng thể hiện hành. Chọn lại mốc đang phát hành.",
            _ => $"Ngày bắt đầu của đầu việc không được trước ngày bắt đầu của WBS {frame!.WbsCode} ({frame.ItemStart:yyyy-MM-dd}).",
        });

    private async Task NotifyOverrunAsync(
        ProjectScheduleOverrun? overrun, DesignScheduleTask task, int actorUserId, CancellationToken ct)
    {
        if (overrun is null) return;
        var leadUserId = await db.DesignProjects.AsNoTracking().Where(item => item.Id == task.DesignProjectId)
            .Select(item => item.DesignLeadUserId).SingleOrDefaultAsync(ct);
        await ProjectScheduleFrame.NotifyAsync(db, notifications, logger, overrun, task.Name, leadUserId, actorUserId, ct);
    }

    private async Task ReplaceDependenciesAsync(
        DesignScheduleTask task,
        IEnumerable<int> requestedIds,
        CancellationToken ct)
    {
        var predecessorIds = requestedIds.Distinct().ToList();
        if (predecessorIds.Contains(task.Id))
            throw new DesignScheduleOperationException("Công việc không thể phụ thuộc vào chính nó.");
        await ValidatePredecessorScopeAsync(task.OperationalProjectId, predecessorIds, ct, task.DesignProjectId);

        var edges = (await db.DesignScheduleTaskDependencies.AsNoTracking()
                .Where(item => item.OperationalProjectId == task.OperationalProjectId && item.TaskId != task.Id)
                .Select(item => new { item.TaskId, item.PredecessorTaskId })
                .ToListAsync(ct))
            .GroupBy(item => item.TaskId)
            .ToDictionary(group => group.Key,
                group => (IReadOnlyCollection<int>)group.Select(item => item.PredecessorTaskId).ToList());
        edges[task.Id] = predecessorIds;
        if (DesignScheduleRules.HasCycle(task.Id, edges))
            throw new DesignScheduleOperationException("Quan hệ công việc tiền nhiệm tạo thành vòng lặp.");

        db.DesignScheduleTaskDependencies.RemoveRange(task.Predecessors);
        task.Predecessors = predecessorIds.Select(predecessorId => new DesignScheduleTaskDependency
        {
            OperationalProjectId = task.OperationalProjectId,
            TaskId = task.Id,
            PredecessorTaskId = predecessorId,
        }).ToList();
    }

    private void ReplaceCcMembers(DesignScheduleTask task, IReadOnlyCollection<int> memberIds)
    {
        if (task.CcMembers.Count > 0) db.DesignScheduleTaskCcMembers.RemoveRange(task.CcMembers);
        task.CcMembers = memberIds.Select(memberId => new DesignScheduleTaskCcMember
        {
            TaskId = task.Id,
            MemberId = memberId,
        }).ToList();
    }

    private async Task<bool> WouldCreateParentCycleAsync(int taskId, int parentTaskId, CancellationToken ct)
    {
        var current = parentTaskId;
        var visited = new HashSet<int>();
        while (visited.Add(current))
        {
            if (current == taskId) return true;
            var next = await db.DesignScheduleTasks.AsNoTracking()
                .Where(item => item.Id == current)
                .Select(item => item.ParentTaskId)
                .SingleOrDefaultAsync(ct);
            if (!next.HasValue) return false;
            current = next.Value;
        }
        return true;
    }

    private async Task ValidatePredecessorScopeAsync(
        int projectId,
        IEnumerable<int> requestedIds,
        CancellationToken ct,
        int designProjectId)
    {
        var predecessorIds = requestedIds.Distinct().ToList();
        var validCount = await db.DesignScheduleTasks.AsNoTracking().CountAsync(item =>
            predecessorIds.Contains(item.Id) && item.OperationalProjectId == projectId &&
            item.DesignProjectId == designProjectId, ct);
        if (validCount != predecessorIds.Count)
            throw new DesignScheduleOperationException(
                "Mọi công việc tiền nhiệm phải thuộc cùng Dự án.");
    }

    private static DateOnly RequireDate(DateOnly? value, string fieldName) =>
        value ?? throw new DesignScheduleOperationException($"{fieldName} là bắt buộc.");

    private static IReadOnlyList<int> NormalizePredecessors(IEnumerable<int>? requestedIds)
    {
        if (requestedIds is null)
            throw new DesignScheduleOperationException("Danh sách công việc tiền nhiệm là bắt buộc.");
        var predecessorIds = requestedIds.Distinct().ToList();
        if (predecessorIds.Count > 100)
            throw new DesignScheduleOperationException("Danh sách công việc tiền nhiệm không được vượt quá 100 mục.");
        if (predecessorIds.Any(id => id <= 0))
            throw new DesignScheduleOperationException("Mã công việc tiền nhiệm phải là số nguyên dương.");
        return predecessorIds;
    }

    private static IReadOnlyList<int> NormalizeMemberIds(IEnumerable<int>? requestedIds)
    {
        if (requestedIds is null)
            throw new DesignScheduleOperationException("Danh sách người CC là bắt buộc; dùng danh sách rỗng khi không có CC.");
        var memberIds = requestedIds.Distinct().ToList();
        if (memberIds.Count > 100)
            throw new DesignScheduleOperationException("Danh sách người CC không được vượt quá 100 người.");
        if (memberIds.Any(id => id <= 0))
            throw new DesignScheduleOperationException("Mã thành viên CC phải là số nguyên dương.");
        return memberIds;
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NormalizeDepartmentCode(string value) => value.Trim().ToUpperInvariant();

    private static string? NormalizeDisciplineCode(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();

    /// <summary>
    /// Next free code for a task in a phase: YT-01… for concept, CS-01… for basic design,
    /// CT-01… for detail design. Existing codes, typed or generated, are never reused.
    /// </summary>
    private async Task<string> NextTaskCodeAsync(
        int projectId, int designProjectId, DesignSchedulePhaseCode phase, CancellationToken ct)
    {
        var prefix = phase switch
        {
            DesignSchedulePhaseCode.Concept => "YT",
            DesignSchedulePhaseCode.BasicDesign => "CS",
            _ => "CT",
        } + "-";
        var used = await db.DesignScheduleTasks.AsNoTracking()
            .Where(task => task.OperationalProjectId == projectId && task.DesignProjectId == designProjectId &&
                task.Code.StartsWith(prefix))
            .Select(task => task.Code)
            .ToListAsync(ct);
        var highest = used
            .Select(code => int.TryParse(code[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture,
                out var number) ? number : 0)
            .DefaultIfEmpty(0)
            .Max();
        return $"{prefix}{highest + 1:00}";
    }

    /// <summary>Tells the person now responsible for a task, unless they assigned it to themselves.</summary>
    private async Task NotifyAssigneeAsync(DesignScheduleTask task, int callerUserId, int projectId, CancellationToken ct)
    {
        var assigneeUserId = await db.OperationalProjectMembers.AsNoTracking()
            .Where(member => member.Id == task.AssigneeMemberId)
            .Select(member => member.UserId)
            .SingleAsync(ct);
        if (assigneeUserId != callerUserId)
            await NotifyTaskAsync([assigneeUserId], "design-task.assigned", task, projectId);
    }

    private async Task NotifyTaskAsync(
        IEnumerable<int> userIds,
        string templateCode,
        DesignScheduleTask task,
        int projectId)
    {
        try
        {
            await notifications.NotifyManyFromTemplateAsync(
                userIds.Distinct(),
                templateCode,
                new Dictionary<string, string>
                {
                    ["taskCode"] = task.Code,
                    ["taskTitle"] = task.Name,
                    ["plannedEnd"] = task.PlannedEnd.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                },
                "DesignScheduleTask",
                task.Id,
                $"/admin/design-projects/{task.DesignProjectId}?tab=schedule");
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception,
                "Design task notification {TemplateCode} failed for task {TaskId} in project {ProjectId}",
                templateCode, task.Id, projectId);
        }
    }

    private async Task<IDbContextTransaction?> BeginScheduleMutationAsync(
        int projectId,
        CancellationToken ct)
    {
        if (!db.Database.IsRelational()) return null;
        var isSqlServer = string.Equals(
            db.Database.ProviderName,
            "Microsoft.EntityFrameworkCore.SqlServer",
            StringComparison.Ordinal);
        var transaction = await db.Database.BeginTransactionAsync(
            isSqlServer ? IsolationLevel.ReadCommitted : IsolationLevel.Serializable,
            ct);
        if (!isSqlServer) return transaction;

        try
        {
            var resource = $"detail-design-schedule-{projectId}";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock
                    @Resource = {resource},
                    @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction',
                    @LockTimeout = 15000;
                IF @result < 0
                    THROW 51000, 'Unable to acquire the detail design schedule lock.', 1;
                """, ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private async Task<DesignScheduleResponse> BuildResponseAsync(
        int projectId,
        int designProjectId,
        DesignScheduleQuery query,
        int callerUserId,
        CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        // Code is stored as text, so SQL would sort BasicDesign before Concept; order by stage in memory.
        var phases = (await db.DesignSchedulePhases.AsNoTracking()
                .Where(item => item.OperationalProjectId == projectId && item.DesignProjectId == designProjectId)
                .ToListAsync(ct))
            .OrderBy(item => item.Code)
            .ToList();
        var allTasks = await db.DesignScheduleTasks.AsNoTracking()
            .Include(item => item.Predecessors)
            .Include(item => item.Successors)
            .Include(item => item.CcMembers)
            .Include(item => item.Phase)
            .Include(item => item.Vendor)
            .Include(item => item.DownstreamContract)
            .Where(item => item.OperationalProjectId == projectId && item.DesignProjectId == designProjectId)
            .ToListAsync(ct);
        var filtered = allTasks.AsEnumerable();
        HashSet<int>? callerMembers = null;
        if (query.AssignedToMe)
        {
            callerMembers = (await db.OperationalProjectMembers.AsNoTracking()
                .Where(member => member.OperationalProjectId == projectId && member.UserId == callerUserId &&
                    (member.DesignProjectId == null || member.DesignProjectId == designProjectId))
                .Select(member => member.Id).ToListAsync(ct)).ToHashSet();
            filtered = filtered.Where(task => callerMembers.Contains(task.AssigneeMemberId));
        }

        bool TaskIsOverdue(DesignScheduleTask task) =>
            IsOverdue(task.PlannedEnd, task.Status, today) ||
            query.AssignedToMe && task.PlannedEnd < today &&
                task.Status == DesignScheduleStatus.Completed && task.ApprovalStatus == DesignTaskApprovalStatus.Pending;
        if (query.TaskId.HasValue)
            filtered = filtered.Where(item => item.Id == query.TaskId);
        if (!string.IsNullOrWhiteSpace(query.Phase))
        {
            if (!Enum.TryParse<DesignSchedulePhaseCode>(query.Phase.Trim(), true, out var phaseCode) ||
                !Enum.IsDefined(phaseCode))
                throw new DesignScheduleOperationException("Giai đoạn không hợp lệ.");
            filtered = filtered.Where(item => item.Phase.Code == phaseCode);
        }
        if (query.AssigneeMemberId.HasValue)
            filtered = filtered.Where(item => item.AssigneeMemberId == query.AssigneeMemberId);
        if (!string.IsNullOrWhiteSpace(query.DepartmentCode))
            filtered = filtered.Where(item => string.Equals(item.DepartmentCode,
                query.DepartmentCode.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(query.DisciplineCode))
            filtered = filtered.Where(item => string.Equals(item.DisciplineCode,
                query.DisciplineCode.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = DesignScheduleRules.ParseStatus(query.Status);
            filtered = filtered.Where(item => item.Status == status);
        }
        if (query.PlannedFrom.HasValue)
            filtered = filtered.Where(item => item.PlannedEnd >= query.PlannedFrom.Value);
        if (query.PlannedTo.HasValue)
            filtered = filtered.Where(item => item.PlannedStart <= query.PlannedTo.Value);
        if (!string.IsNullOrWhiteSpace(query.Priority))
        {
            var priority = ReadPriority(query.Priority, TaskPriority.Medium);
            filtered = filtered.Where(item => item.Priority == priority);
        }
        if (query.OverdueOnly)
            filtered = filtered.Where(TaskIsOverdue);
        if (query.PendingApprovalOnly)
            filtered = filtered.Where(item => item.ApprovalStatus == DesignTaskApprovalStatus.Pending);
        var ordered = (query.AssignedToMe
            ? filtered.OrderBy(item => item.Status == DesignScheduleStatus.Completed &&
                item.ApprovalStatus == DesignTaskApprovalStatus.Approved).ThenBy(item => item.PlannedEnd)
            : filtered.OrderBy(item => item.PlannedStart)).ThenBy(item => item.Id).ToList();
        var skip = (long)(query.Page - 1) * query.PageSize;

        var rollupSources = phases.Select(phase =>
        {
            var taskSources = allTasks.Where(task => task.PhaseId == phase.Id)
                .Select(task => new DesignScheduleTaskRollupSourceResponse
                {
                    TaskId = task.Id,
                    Weight = task.Weight,
                    ProgressPercent = task.ProgressPercent,
                    WeightedValue = task.Weight * task.ProgressPercent / 100m,
                }).ToList();
            var result = DesignScheduleRules.CalculateRollup(taskSources.Select(source =>
                (source.Weight, source.ProgressPercent)));
            return new DesignSchedulePhaseRollupResponse
            {
                PhaseId = phase.Id,
                Weight = phase.Weight,
                BaselineReady = result.BaselineReady,
                ProgressPercent = result.Progress,
                WeightedValue = result.Progress.HasValue ? phase.Weight * result.Progress / 100m : null,
                TaskSources = taskSources,
            };
        }).ToList();
        var projectReady = phases.Count == 3 && phases.Sum(item => item.Weight) == 100 &&
            rollupSources.All(item => item.BaselineReady);

        var departments = await db.RoleGroups.AsNoTracking()
            .Where(group => group.IsActive)
            .OrderBy(group => group.SortOrder).ThenBy(group => group.Code)
            .Select(group => new DesignScheduleDepartmentResponse
            {
                Code = group.Code,
                LabelKey = group.LabelKey,
            })
            .ToListAsync(ct);
        var items = skip >= ordered.Count
            ? []
            : ordered.Skip((int)skip).Take(query.PageSize).ToList();
        var mapped = items.Select(task => MapTask(task, today)).ToList();
        if (callerMembers is not null)
        {
            var visibleTaskIds = allTasks.Where(task => callerMembers.Contains(task.AssigneeMemberId))
                .Select(task => task.Id).ToHashSet();
            foreach (var source in rollupSources)
                source.TaskSources.RemoveAll(task => !visibleTaskIds.Contains(task.TaskId));
            for (var index = 0; index < items.Count; index++)
                mapped[index].Overdue = TaskIsOverdue(items[index]);
        }
        else
        {
            await AttachFramesAsync(projectId, designProjectId, items, mapped, ct);
        }
        return new DesignScheduleResponse
        {
            OperationalProjectId = projectId,
            DesignProjectId = designProjectId,
            CanManage = await CanManageFlowAsync(projectId, designProjectId, callerUserId, ct),
            BaselineReady = projectReady,
            ProgressPercent = projectReady ? rollupSources.Sum(item => item.WeightedValue!.Value) : null,
            Phases = phases.Select(phase => MapPhase(phase, rollupSources.Single(item =>
                item.PhaseId == phase.Id), today)).ToList(),
            Departments = departments,
            RollupSources = rollupSources,
            Tasks = new PagedDesignScheduleTasksResponse
            {
                Page = query.Page,
                PageSize = query.PageSize,
                TotalCount = ordered.Count,
                Items = mapped,
            },
        };
    }

    private async Task<DesignSchedulePhaseResponse> MapPhaseAsync(int phaseId, CancellationToken ct)
    {
        var phase = await db.DesignSchedulePhases.AsNoTracking().SingleAsync(item => item.Id == phaseId, ct);
        var tasks = await db.DesignScheduleTasks.AsNoTracking().Where(item => item.PhaseId == phaseId).ToListAsync(ct);
        var rollup = DesignScheduleRules.CalculateRollup(tasks.Select(item => (item.Weight, item.ProgressPercent)));
        return MapPhase(phase, new DesignSchedulePhaseRollupResponse
        {
            PhaseId = phase.Id,
            Weight = phase.Weight,
            BaselineReady = rollup.BaselineReady,
            ProgressPercent = rollup.Progress,
        }, await DisplaySettings.TodayAsync(db, ct));
    }

    private async Task<DesignScheduleTaskResponse> MapTaskAsync(int taskId, CancellationToken ct)
    {
        var task = await db.DesignScheduleTasks.AsNoTracking().Include(item => item.Phase)
            .Include(item => item.Predecessors).Include(item => item.Successors)
            .Include(item => item.CcMembers)
            .Include(item => item.Vendor).Include(item => item.DownstreamContract)
            .SingleAsync(item => item.Id == taskId, ct);
        var response = MapTask(task, await DisplaySettings.TodayAsync(db, ct));
        await AttachFramesAsync(task.OperationalProjectId, task.DesignProjectId, [task], [response], ct);
        return response;
    }

    private async Task AttachFramesAsync(
        int projectId, int designProjectId, IReadOnlyList<DesignScheduleTask> tasks,
        IReadOnlyList<DesignScheduleTaskResponse> responses, CancellationToken ct)
    {
        var dossier = await db.DesignProjects.AsNoTracking().Where(item => item.Id == designProjectId)
            .Select(item => item.Status).SingleOrDefaultAsync(ct);
        var rows = tasks.Where(task => task.ProjectScheduleNodeId.HasValue)
            .Select(task => new FrameRow(task.Id, projectId, task.ProjectScheduleNodeId!.Value, task.PlannedStart,
                task.PlannedEnd, ProjectScheduleLinkedWork.IsOpen(task.Status, task.ApprovalStatus, dossier)))
            .ToList();
        var states = await ProjectScheduleFrame.StatesAsync(db, TaskPrioritySources.DesignTask, rows, ct);
        foreach (var response in responses) response.ScheduleFrame = states.GetValueOrDefault(response.Id);
    }

    private static DesignSchedulePhaseResponse MapPhase(
        DesignSchedulePhase phase,
        DesignSchedulePhaseRollupResponse rollup,
        DateOnly today) => new()
        {
            Id = phase.Id,
            Code = phase.Code.ToString(),
            PlannedStart = phase.PlannedStart,
            PlannedEnd = phase.PlannedEnd,
            ActualStart = phase.ActualStart,
            ActualEnd = phase.ActualEnd,
            Status = phase.Status.ToString(),
            ProgressPercent = phase.ProgressPercent,
            Weight = phase.Weight,
            Overdue = IsOverdue(phase.PlannedEnd, phase.Status, today),
            BaselineReady = rollup.BaselineReady,
            RolledUpProgressPercent = rollup.ProgressPercent,
            RowVersion = CrmConcurrency.Encode(phase.RowVersion),
        };

    private static DesignScheduleTaskResponse MapTask(DesignScheduleTask task, DateOnly today) => new()
    {
        Id = task.Id,
        PhaseId = task.PhaseId,
        PhaseCode = task.Phase.Code.ToString(),
        Code = task.Code,
        Name = task.Name,
        Description = task.Description,
        DepartmentCode = task.DepartmentCode,
        DisciplineCode = task.DisciplineCode,
        AssigneeMemberId = task.AssigneeMemberId,
        ApproverMemberId = task.ApproverMemberId,
        ParentTaskId = task.ParentTaskId,
        ProjectScheduleNodeId = task.ProjectScheduleNodeId,
        ResourceSummary = task.ResourceSummary,
        VendorId = task.VendorId,
        VendorName = task.Vendor?.CompanyName,
        DownstreamContractId = task.DownstreamContractId,
        DownstreamContractNumber = task.DownstreamContract?.ContractNumber,
        Priority = task.Priority.ToString(),
        IsCritical = task.IsCritical,
        IsMilestone = task.IsMilestone,
        PlannedStart = task.PlannedStart,
        PlannedEnd = task.PlannedEnd,
        ActualStart = task.ActualStart,
        ActualEnd = task.ActualEnd,
        Status = task.Status.ToString(),
        ProgressPercent = task.ProgressPercent,
        Weight = task.Weight,
        Overdue = IsOverdue(task.PlannedEnd, task.Status, today),
        PredecessorTaskIds = task.Predecessors.Select(item => item.PredecessorTaskId).Order().ToList(),
        SuccessorTaskIds = task.Successors.Select(item => item.TaskId).Order().ToList(),
        CcMemberIds = task.CcMembers.Select(item => item.MemberId).Order().ToList(),
        ApprovalStatus = task.ApprovalStatus.ToString(),
        SubmittedAt = task.SubmittedAt,
        SubmittedByUserId = task.SubmittedByUserId,
        ReviewedAt = task.ReviewedAt,
        ReviewedByUserId = task.ReviewedByUserId,
        ReviewComment = task.ReviewComment,
        RowVersion = CrmConcurrency.Encode(task.RowVersion),
    };

    private static bool IsOverdue(DateOnly plannedEnd, DesignScheduleStatus status, DateOnly today) =>
        plannedEnd < today && status != DesignScheduleStatus.Completed;

    private static List<(DesignSchedulePhaseCode Code, int Weight)> ParseInitialization(
        InitializeDesignScheduleRequest request)
    {
        var expected = Enum.GetValues<DesignSchedulePhaseCode>();
        var parsed = request.Phases.Select(item =>
        {
            if (!Enum.TryParse<DesignSchedulePhaseCode>(item.Code?.Trim(), true, out var code))
                throw new DesignScheduleOperationException("Giai đoạn khởi tạo không hợp lệ.");
            if (item.Weight is < 1 or > 100)
                throw new DesignScheduleOperationException("Trọng số giai đoạn phải từ 1 đến 100.");
            return (Code: code, item.Weight);
        }).ToList();
        if (parsed.Count != expected.Length || parsed.Select(item => item.Code).Distinct().Count() != expected.Length ||
            expected.Any(code => parsed.All(item => item.Code != code)))
            throw new DesignScheduleOperationException(
                "Khởi tạo yêu cầu đúng ba giai đoạn Concept, BasicDesign và ShopDrawing, không trùng lặp.");
        if (parsed.Sum(item => item.Weight) != 100)
            throw new DesignScheduleOperationException("Tổng trọng số ba giai đoạn phải bằng 100.");
        return parsed.OrderBy(item => item.Code).ToList();
    }

    private async Task<int?> GetDesignProjectIdAsync(int projectId, CancellationToken ct, int? selectedId = null)
    {
        var ids = await db.DesignProjects.AsNoTracking().Where(item => item.OperationalProjectId == projectId &&
            (!selectedId.HasValue || item.Id == selectedId.Value)).Select(item => item.Id).Take(2).ToListAsync(ct);
        if (ids.Count > 1) throw new DesignScheduleOperationException(
            "Dự án có nhiều luồng Thiết kế. Hãy mở tab Tiến độ từ đúng Dự án thiết kế cần quản lý.");
        return ids.Count == 0 ? null : ids[0];
    }

    private async Task<bool> CanManageFlowAsync(int projectId, int designProjectId, int userId, CancellationToken ct) =>
        await access.CanManageDesignScheduleAsync(userId, projectId, ct) &&
        await access.CanManageDesignProjectAsync(userId, designProjectId, ct);

    private async Task EnsureCanManageFlowAsync(int projectId, int designProjectId, int userId, CancellationToken ct)
    {
        if (!await CanManageFlowAsync(projectId, designProjectId, userId, ct))
            throw new DesignScheduleOperationException("Bạn không có quyền quản lý tiến độ của luồng Thiết kế này. Hãy liên hệ người phụ trách luồng để được phân công.");
    }

    private async Task EnsureDossierOpenAsync(int designProjectId, CancellationToken ct)
    {
        if (await db.DesignProjects.AsNoTracking().AnyAsync(item =>
                item.Id == designProjectId && item.Status == DesignProjectStatus.Cancelled, ct))
            throw new DesignScheduleOperationException("Hồ sơ thiết kế đã đóng, chỉ xem được.");
    }

    private async Task EnsureCanManageAsync(int projectId, int callerUserId, CancellationToken ct)
    {
        if (!await access.CanManageDesignScheduleAsync(callerUserId, projectId, ct))
            throw new DesignScheduleOperationException(
                "Không tìm thấy Dự án hoặc bạn không có quyền quản lý lịch thiết kế.");
    }

    private async Task AddHistoryAsync(
        object snapshot,
        string entityType,
        int entityId,
        string action,
        int callerUserId,
        CancellationToken ct)
    {
        var projectId = snapshot switch
        {
            DesignSchedulePhase phase => (phase.OperationalProjectId, phase.DesignProjectId),
            DesignScheduleTask task => (task.OperationalProjectId, task.DesignProjectId),
            _ => throw new ArgumentOutOfRangeException(nameof(snapshot)),
        };
        object historySnapshot = snapshot switch
        {
            DesignSchedulePhase phase => new
            {
                phase.Id,
                phase.OperationalProjectId,
                phase.DesignProjectId,
                Code = phase.Code.ToString(),
                phase.PlannedStart,
                phase.PlannedEnd,
                phase.ActualStart,
                phase.ActualEnd,
                Status = phase.Status.ToString(),
                phase.ProgressPercent,
                phase.Weight,
                phase.CreatedAt,
                phase.CreatedByUserId,
                phase.UpdatedAt,
                phase.UpdatedByUserId,
            },
            DesignScheduleTask task => new
            {
                task.Id,
                task.OperationalProjectId,
                task.DesignProjectId,
                task.PhaseId,
                task.Code,
                task.Name,
                task.Description,
                task.DepartmentCode,
                task.DisciplineCode,
                task.AssigneeMemberId,
                task.ApproverMemberId,
                task.ParentTaskId,
                task.ResourceSummary,
                task.IsCritical,
                task.IsMilestone,
                task.PlannedStart,
                task.PlannedEnd,
                task.ActualStart,
                task.ActualEnd,
                Status = task.Status.ToString(),
                task.ProgressPercent,
                task.Weight,
                ApprovalStatus = task.ApprovalStatus.ToString(),
                task.SubmittedAt,
                task.SubmittedByUserId,
                task.ReviewedAt,
                task.ReviewedByUserId,
                task.ReviewComment,
                PredecessorTaskIds = task.Predecessors.Select(item => item.PredecessorTaskId).Order().ToList(),
                CcMemberIds = task.CcMembers.Select(item => item.MemberId).Order().ToList(),
                task.CreatedAt,
                task.CreatedByUserId,
                task.UpdatedAt,
                task.UpdatedByUserId,
            },
            _ => throw new ArgumentOutOfRangeException(nameof(snapshot)),
        };
        db.DesignScheduleHistory.Add(new DesignScheduleHistory
        {
            OperationalProjectId = projectId.OperationalProjectId,
            DesignProjectId = projectId.DesignProjectId,
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            SnapshotJson = JsonSerializer.Serialize(historySnapshot),
            ChangedAt = DateTime.UtcNow,
            ChangedByUserId = callerUserId,
        });
        await db.SaveChangesAsync(ct);
    }
}
