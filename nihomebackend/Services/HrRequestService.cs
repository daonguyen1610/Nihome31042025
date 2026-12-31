using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services;

/// <summary>A rule of internal HR requests was broken. <see cref="Code"/> is the stable code the client translates.</summary>
public sealed class HrRequestException(string code, string message, int status = StatusCodes.Status400BadRequest)
    : Exception(message)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}

public interface IHrRequestService
{
    Task<HrRequestListResponse> ListAsync(int userId, HrRequestType? type, HrRequestStatus? status, string? search,
        int skip, int take, CancellationToken ct = default);
    Task<HrCalendarResponse> CalendarAsync(int userId, string? from, string? to, string lang, CancellationToken ct = default);
    Task<HrRequestDetailResponse?> GetAsync(int id, int userId, CancellationToken ct = default);
    Task<bool> CanViewAsync(int id, int userId, CancellationToken ct = default);
    Task<IReadOnlyList<QuoteApprovalChainStepResponse>> ChainAsync(HrRequestType type, int userId, CancellationToken ct = default);
    Task<IReadOnlyList<HrRequestPersonResponse>> ReceiversAsync(int leaverUserId, CancellationToken ct = default);
    Task<HrRequestDetailResponse> CreateAsync(HrRequestUpsertRequest request, int userId, CancellationToken ct = default);
    Task<HrRequestDetailResponse?> ResubmitAsync(int id, HrRequestUpsertRequest request, int userId, CancellationToken ct = default);
    Task<HrRequestDetailResponse?> DecideAsync(int id, HrDecisionRequest request, int actingUserId, int callerUserId,
        CancellationToken ct = default);
    Task<HrRequestDetailResponse?> WithdrawAsync(int id, string? rowVersion, int userId, CancellationToken ct = default);
    Task<HrRequestDetailResponse?> CorrectApprovedLeaveAsync(int id, HrRequestNoteRequest request, int userId,
        bool returnForCorrection, CancellationToken ct = default);
    Task<HrRequestDetailResponse?> CancelAsync(int id, HrRequestNoteRequest request, int userId, CancellationToken ct = default);
    Task<HrRequestDetailResponse?> SetReceiverAsync(int id, HrReceiverRequest request, int userId, CancellationToken ct = default);
    Task<HrRequestDetailResponse?> RecordDecisionAsync(int id, HrResignationDecisionRequest request, int userId,
        CancellationToken ct = default);
    Task<HrRequestDetailResponse?> ConfirmDriveRemovedAsync(int id, string? rowVersion, int userId, CancellationToken ct = default);
    Task ProcessDueResignationsAsync(CancellationToken ct = default);
}

public sealed class HrRequestService(
    AppDbContext db,
    IPermissionService permissions,
    INotificationService notifications,
    MyWorkService myWork,
    IProjectAccessService projectAccess,
    PendingApprovalService pending,
    UserService users,
    IAuditLogger audit,
    ILogger<HrRequestService> logger) : IHrRequestService
{
    public const string ViewPermission = "hr.requests.view";
    public const string CreatePermission = "hr.requests.create";
    public const string ViewAllPermission = "hr.requests.view.all";
    public const string RecruitmentPermission = "hr.recruitment.create";
    public const string ManageApprovedLeaveAction = "manage-approved";
    public const string ManageApprovedLeavePermission = "hr.leave." + ManageApprovedLeaveAction;
    public const string ManageResignationsPermission = "hr.resignations.manage";
    public const string ConfirmAccessPermission = "hr.resignations.confirm-access";
    public const string LeadDepartmentPermission = "work.packages.lead-department";

    public const string WorkflowAction = "approve";

    public static string WorkflowModule(HrRequestType type) => type switch
    {
        HrRequestType.Recruitment => "hr.recruitment",
        HrRequestType.Leave => "hr.leave",
        _ => "hr.resignation",
    };

    private const int MaxReason = 2000;
    private const int MaxNote = 1000;
    private const int MaxRequirements = 4000;
    private const int MaxPosition = 200;
    private const int MaxQuantity = 999;
    private const int MaxLeaveDays = 366;
    private const int MaxDecisionNumber = 50;
    private const int MaxSearchLength = 200;
    private const int DefaultTake = 20;
    private const int MaxTake = 100;
    private const string NotificationModule = "hr.requests";

    // translation-keys: hrRequests.event.
    private static class Events
    {
        public const string Submit = "submit";
        public const string Resubmit = "resubmit";
        public const string Approve = "approve";
        public const string Return = "return";
        public const string Reject = "reject";
        public const string Withdraw = "withdraw";
        public const string Cancel = "cancel";
        // Reopening approved leave does not make the actor a party to the request.
        public const string LeaveReturn = "leave-return";
        public const string LeaveCancel = "leave-cancel";
        public const string Receiver = "receiver";
        public const string Decision = "decision";
        public const string WorkMoved = "work-moved";
        public const string ReceiverUnavailable = "receiver-unavailable";
        public const string AccessLocked = "access-locked";
        public const string DriveRemoved = "drive-removed";
    }

    private enum DelegationState
    {
        NotNeeded,
        Covered,
        NoneEligible,
        Missing,
    }

    public async Task<HrRequestListResponse> ListAsync(int userId, HrRequestType? type, HrRequestStatus? status,
        string? search, int skip, int take, CancellationToken ct = default)
    {
        var query = (await VisibleAsync(userId, ct)).AsNoTracking();
        if (type is { } wantedType) query = query.Where(x => x.Type == wantedType);

        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            term = term[..Math.Min(term.Length, MaxSearchLength)];
            var like = "%" + term.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_").Replace("[", @"\[") + "%";
            query = query.Where(x => EF.Functions.Like(x.Code, like, @"\")
                || EF.Functions.Like(x.RequesterUser.FullName ?? x.RequesterUser.Email, like, @"\"));
        }

        var statusCounts = await query.GroupBy(x => x.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Status.ToString(), group => group.Count, ct);
        var total = statusCounts.Values.Sum();
        if (status is { } wantedStatus)
        {
            total = statusCounts.GetValueOrDefault(wantedStatus.ToString());
            query = query.Where(x => x.Status == wantedStatus);
        }

        skip = Math.Max(skip, 0);
        List<HrRequestSummaryResponse> rows = skip >= total ? [] : await query
            .OrderByDescending(x => x.SubmittedAt).ThenByDescending(x => x.Id)
            .Skip(skip)
            .Take(take <= 0 ? DefaultTake : Math.Min(take, MaxTake))
            .Select(x => new HrRequestSummaryResponse
            {
                Id = x.Id,
                Code = x.Code,
                Type = x.Type,
                Status = x.Status,
                RequesterName = x.RequesterUser.FullName ?? x.RequesterUser.Email,
                CurrentApproverName = x.Status == HrRequestStatus.Pending && x.CurrentApproverUser != null
                    ? x.CurrentApproverUser.FullName ?? x.CurrentApproverUser.Email
                    : null,
                LeaveFrom = x.LeaveFrom,
                LeaveTo = x.LeaveTo,
                LastWorkingDate = x.LastWorkingDate,
                Position = x.Position,
                Quantity = x.Quantity,
                NeededBy = x.NeededBy,
            })
            .ToListAsync(ct);

        var creatable = new List<HrRequestType>();
        if (await permissions.HasAsync(userId, CreatePermission, ct))
            creatable.AddRange([HrRequestType.Leave, HrRequestType.Resignation]);
        if (await permissions.HasAsync(userId, RecruitmentPermission, ct))
            creatable.Add(HrRequestType.Recruitment);

        return new HrRequestListResponse
        {
            Items = rows,
            Total = total,
            StatusCounts = statusCounts,
            CreatableTypes = creatable,
            CanViewAll = await permissions.HasAsync(userId, ViewAllPermission, ct),
        };
    }

    public async Task<HrCalendarResponse> CalendarAsync(int userId, string? from, string? to, string lang,
        CancellationToken ct = default)
    {
        const int maxCalendarDays = 62;
        if (!DateOnly.TryParseExact(from, MasterDataOption.HolidayDateFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var first)
            || !DateOnly.TryParseExact(to, MasterDataOption.HolidayDateFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var last)
            || last < first || last.DayNumber - first.DayNumber >= maxCalendarDays)
            throw new HrRequestException("HR_CALENDAR_RANGE", "Chọn khoảng ngày hợp lệ, tối đa 62 ngày.");

        var codes = Enumerable.Range(0, last.DayNumber - first.DayNumber + 1)
            .Select(offset => HolidayCode(first.AddDays(offset))).ToList();
        var options = await ActiveHolidays().Where(x => codes.Contains(x.Code)).OrderBy(x => x.Code).ToListAsync(ct);
        var names = await MasterDataNames.LocalizeAsync(db, options, lang, ct);
        var holidays = options.Select(x => new HrCalendarHolidayResponse(x.Code, names[x.Id])).ToList();
        var workingDays = LeaveWorkingDays(first, last, options.Select(x => x.Code));

        var leaves = await (await VisibleAsync(userId, ct)).AsNoTracking()
            .Where(x => x.Type == HrRequestType.Leave
                && (x.Status == HrRequestStatus.Pending || x.Status == HrRequestStatus.Approved)
                && x.LeaveFrom <= last && x.LeaveTo >= first)
            .OrderBy(x => x.LeaveFrom).ThenBy(x => x.Id)
            .Select(x => new HrCalendarLeaveResponse(x.Id, x.Code,
                x.RequesterUser == null ? string.Empty : x.RequesterUser.FullName ?? x.RequesterUser.Email,
                x.LeaveFrom!.Value, x.LeaveTo!.Value, x.Status, x.RequesterUserId == userId))
            .ToListAsync(ct);

        return new HrCalendarResponse(holidays, leaves, workingDays);
    }

    public async Task<HrRequestDetailResponse?> GetAsync(int id, int userId, CancellationToken ct = default) =>
        await DetailAsync(await VisibleAsync(userId, ct), id, userId, ct);

    private async Task<HrRequestDetailResponse?> DetailAsync(IQueryable<HrRequest> source, int id, int userId,
        CancellationToken ct)
    {
        var entity = await source.AsNoTracking()
            .Include(x => x.RequesterUser)
            .Include(x => x.CurrentApproverUser)
            .Include(x => x.HandoverUser)
            .Include(x => x.Department)
            .Include(x => x.DriveRemovedByUser)
            .Include(x => x.Events).ThenInclude(x => x.ActorUser)
            .Include(x => x.Events).ThenInclude(x => x.OnBehalfOfUser)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity is null) return null;

        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var response = FillDetail(entity);
        response.Reason = entity.Reason;
        response.RowVersion = CrmConcurrency.Encode(entity.RowVersion);
        response.HandoverUserId = entity.HandoverUserId;
        response.HandoverName = NameOf(entity.HandoverUser);
        response.RecruitReason = entity.RecruitReason;
        response.WorkingTime = entity.WorkingTime;
        response.Requirements = entity.Requirements;
        response.DepartmentLabelKey = entity.Department?.LabelKey;
        response.NoticeDays = entity.LastWorkingDate is { } last
            ? last.DayNumber - LocalDate(entity.SubmittedAt, zone).DayNumber
            : null;
        response.DecisionDate = entity.DecisionDate;
        response.DriveRemovedByName = NameOf(entity.DriveRemovedByUser);
        response.Steps = QuoteApprovalChain.MapSteps(entity.StepsJson, entity.Status == HrRequestStatus.Pending,
            entity.CurrentStepIndex);
        response.Events = entity.Events.OrderBy(x => x.Id).Select(x => new HrRequestEventResponse
        {
            Action = x.Action,
            ActorName = NameOf(x.ActorUser),
            OnBehalfOfName = NameOf(x.OnBehalfOfUser),
            Note = x.Note,
            At = x.At,
        }).ToList();
        if (entity.LeaveFrom is { } from && entity.LeaveTo is { } to)
        {
            var days = await LeaveWorkingDaysAsync(from, to, ct);
            response.LeaveWorkingDays = days.Count;
            if (entity.Status == HrRequestStatus.Pending)
                response.NoEligibleDelegate = await DelegationStateAsync(entity, days, ct) == DelegationState.NoneEligible;
        }
        if (IsApprovedResignation(entity))
        {
            var work = await OpenWorkAsync(entity.RequesterUserId, ct);
            // The handover list (BB-13): the receiver and HCNS see the tasks and packages. Pending approvals
            // were read with the leaver's rights, so everyone else only sees how many there are.
            var listed = userId == entity.RequesterUserId ? work
                : userId == entity.HandoverUserId || await permissions.HasAsync(userId, ManageResignationsPermission, ct)
                    ? work.Where(item => item.Kind != "Approval").ToList()
                    : [];
            // 007-finance FR-073: a tax task's title reaches only its own people and tax viewers.
            if (userId != entity.RequesterUserId && listed.Count > 0 &&
                !await permissions.HasAsync(userId, DepartmentWorkPackageService.TaxViewPermission, ct))
            {
                var taxPackages = await db.DepartmentWorkPackages.AsNoTracking()
                    .Where(x => x.Purpose == WorkPackagePurpose.Tax).Select(x => x.Id).ToListAsync(ct);
                listed = listed.Where(item => !taxPackages.Exists(package =>
                    item.LinkUrl?.StartsWith($"/admin/work-packages/{package}?", StringComparison.Ordinal) == true)).ToList();
            }

            response.OpenWork = listed;
            var counts = work.Except(listed).GroupBy(item => item.Kind)
                .ToDictionary(group => group.Key, group => group.Count());
            var lockNote = entity.Events.LastOrDefault(x => x.Action == Events.AccessLocked)?.Note;
            if (int.TryParse(lockNote, CultureInfo.InvariantCulture, out var approvals) && approvals > 0 &&
                work.All(item => item.Kind != "Approval"))
                counts["Approval"] = approvals;
            response.OpenWorkCounts = counts;
        }
        response.Actions = await ActionsAsync(entity, userId, ct);
        return response;
    }

    public async Task<bool> CanViewAsync(int id, int userId, CancellationToken ct = default) =>
        await (await VisibleAsync(userId, ct)).AnyAsync(x => x.Id == id, ct);

    public async Task<IReadOnlyList<QuoteApprovalChainStepResponse>> ChainAsync(HrRequestType type, int userId,
        CancellationToken ct = default)
    {
        await EnsureMayFileAsync(type, userId, ct);
        return await CandidateChainAsync(type, userId, ct);
    }

    public async Task<IReadOnlyList<HrRequestPersonResponse>> ReceiversAsync(int leaverUserId, CancellationToken ct = default)
    {
        var departmentId = await db.Users.AsNoTracking().Where(x => x.Id == leaverUserId)
            .Select(x => x.DepartmentRoleGroupId).FirstOrDefaultAsync(ct);
        var active = await db.Users.AsNoTracking()
            .Where(x => x.IsActive && x.Id != leaverUserId && x.RoleEntity != null && !x.RoleEntity.IsSystem)
            .Select(x => x.Id).ToListAsync(ct);
        var holders = await permissions.FilterByRolePermissionsAsync(active, [LeadDepartmentPermission], ct);
        var people = await db.Users.AsNoTracking()
            .Where(x => holders.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                Name = x.FullName ?? x.Email,
                x.DepartmentRoleGroupId,
                LabelKey = x.Department == null ? null : x.Department.LabelKey,
            })
            .ToListAsync(ct);
        // The leaver's own department head comes first; the department never removes anyone.
        return people.OrderBy(x => x.DepartmentRoleGroupId == departmentId ? 0 : 1).ThenBy(x => x.Name)
            .Select(x => new HrRequestPersonResponse(x.Id, x.Name, x.LabelKey)).ToList();
    }

    public async Task<HrRequestDetailResponse> CreateAsync(HrRequestUpsertRequest request, int userId,
        CancellationToken ct = default)
    {
        await EnsureMayFileAsync(request.Type, userId, ct);
        var today = await DisplaySettings.TodayAsync(db, ct);
        var entity = new HrRequest { Type = request.Type, RequesterUserId = userId, CreatedAt = DateTime.UtcNow };

        // Serializable, so two sends at once cannot both pass the overlap check or take the same code.
        await using var transaction = await BeginAsync(ct);
        await SendAsync(entity, request, today, ct);
        entity.Code = await SequentialCodes.NextAsync(db.HrRequests.Select(x => x.Code), $"NS-{today.Year}-", 4, ct);
        entity.Events.Add(NewEvent(Events.Submit, userId));
        db.HrRequests.Add(entity);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        Audit(entity, Events.Submit);

        await NotifyCurrentApproverAsync(entity);
        return (await GetAsync(entity.Id, userId, ct))!;
    }

    public async Task<HrRequestDetailResponse?> ResubmitAsync(int id, HrRequestUpsertRequest request, int userId,
        CancellationToken ct = default)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        await using var transaction = await BeginAsync(ct);
        var entity = await db.HrRequests.FirstOrDefaultAsync(x => x.Id == id && x.RequesterUserId == userId, ct);
        if (entity is null) return null;
        if (entity.Status != HrRequestStatus.Returned)
            throw new HrRequestException("HR_NOT_RETURNED", "Chỉ phiếu bị trả lại mới gửi lại được.", StatusCodes.Status409Conflict);
        if (request.Type != entity.Type)
            throw new HrRequestException("HR_TYPE_FIXED", "Không đổi được loại phiếu. Hãy lập phiếu mới.");
        await EnsureMayFileAsync(entity.Type, userId, ct);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        await SendAsync(entity, request, today, ct);
        db.HrRequestEvents.Add(NewEvent(Events.Resubmit, userId, entity.Id));
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        Audit(entity, Events.Resubmit);

        await NotifyCurrentApproverAsync(entity);
        // The actor may no longer see the request after this; the answer to their action is still theirs.
        return await DetailAsync(db.HrRequests, id, userId, ct);
    }

    public async Task<HrRequestDetailResponse?> DecideAsync(int id, HrDecisionRequest request, int actingUserId,
        int callerUserId, CancellationToken ct = default)
    {
        var entity = await db.HrRequests.Include(x => x.Events).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity is null) return null;
        if (entity.Status != HrRequestStatus.Pending || entity.CurrentApproverUserId != actingUserId)
        {
            if (!await CanViewAsync(id, callerUserId, ct)) return null;
            throw new HrRequestException("HR_NOT_YOUR_TURN", "Phiếu không chờ bạn duyệt. Tải lại để xem trạng thái mới.",
                StatusCodes.Status409Conflict);
        }

        var steps = QuoteApprovalChain.Read(entity.StepsJson);
        var index = entity.CurrentStepIndex;
        var step = steps[index];
        if ((await QuoteApprovalChain.CanDecideAsync(db, permissions, [(actingUserId, step.RuleKey)], [ViewPermission], ct)).Count == 0
            || entity.Type == HrRequestType.Leave && index == steps.Count - 1
                && (await ExcludedLeaveApproversAsync(entity.RequesterUserId, step.RuleKey, [actingUserId], ct)).Count > 0)
            throw new HrRequestException("HR_APPROVER_NOT_ELIGIBLE",
                "Người được chọn không còn đủ quyền duyệt bước này. Người lập rút phiếu và gửi lại.", StatusCodes.Status403Forbidden);
        // The person who clicks counts, also when they decide for someone else.
        if (callerUserId == entity.RequesterUserId || ExcludedDeciders(entity, steps, index).Contains(callerUserId))
            throw new HrRequestException("HR_SEPARATION_OF_DUTIES",
                "Bạn không được duyệt phiếu do mình lập hoặc duyệt hai bước của cùng một phiếu.", StatusCodes.Status403Forbidden);

        if (!Enum.IsDefined(request.Action))
            throw new HrRequestException("HR_DECISION_ACTION_INVALID", "Chọn duyệt, trả lại hoặc từ chối.");
        var note = Optional(request.Note, MaxNote);
        if (request.Action != HrDecisionAction.Approve && note is null)
            throw new HrRequestException("HR_NOTE_REQUIRED", "Ghi lý do khi trả lại hoặc từ chối.");
        var approve = request.Action == HrDecisionAction.Approve;
        if (approve && entity.Type == HrRequestType.Resignation && index == 0)
            entity.HandoverUserId = await ReceiverAsync(entity.RequesterUserId, request.HandoverUserId, ct);
        if (approve && entity.Type == HrRequestType.Leave && index == steps.Count - 1)
            await EnsureDelegationAsync(entity, ct);

        CrmConcurrency.Apply(db, entity, request.RowVersion);
        var now = DateTime.UtcNow;
        if (approve)
        {
            steps[index] = step with { DecidedAt = now };
            if (index < steps.Count - 1)
            {
                steps[index + 1] = steps[index + 1] with { StartedAt = now };
                entity.CurrentStepIndex = index + 1;
                entity.CurrentApproverUserId = steps[index + 1].ApproverUserId;
            }
            else
            {
                Close(entity, HrRequestStatus.Approved, now);
            }
            entity.StepsJson = QuoteApprovalChain.Write(steps);
        }
        else
        {
            Close(entity, request.Action == HrDecisionAction.Return ? HrRequestStatus.Returned : HrRequestStatus.Rejected, now);
        }

        var decision = NewEvent(
            request.Action switch
            {
                HrDecisionAction.Approve => Events.Approve,
                HrDecisionAction.Return => Events.Return,
                _ => Events.Reject,
            }, callerUserId, entity.Id, note);
        decision.OnBehalfOfUserId = actingUserId == callerUserId ? null : actingUserId;
        db.HrRequestEvents.Add(decision);
        await CrmConcurrency.SaveChangesAsync(db, ct);
        Audit(entity, decision.Action);

        if (entity.Status == HrRequestStatus.Pending)
        {
            await NotifyCurrentApproverAsync(entity);
            await NotifyAsync([entity.RequesterUserId], entity, "đã qua một bước duyệt");
        }
        else
        {
            await NotifyAsync([entity.RequesterUserId], entity, entity.Status switch
            {
                HrRequestStatus.Approved => "đã được duyệt",
                HrRequestStatus.Returned => "bị trả lại",
                _ => "bị từ chối",
            });
        }
        if (IsApprovedResignation(entity))
        {
            var handover = await HoldersAsync(ManageResignationsPermission, ct);
            await NotifyAsync(handover.Append(entity.HandoverUserId ?? 0), entity, "đã được duyệt, cần bàn giao công việc");
        }
        return await GetAsync(id, callerUserId, ct);
    }

    public async Task<HrRequestDetailResponse?> WithdrawAsync(int id, string? rowVersion, int userId,
        CancellationToken ct = default)
    {
        var entity = await db.HrRequests.FirstOrDefaultAsync(x => x.Id == id && x.RequesterUserId == userId, ct);
        if (entity is null) return null;
        if (entity.Status is not (HrRequestStatus.Pending or HrRequestStatus.Returned))
            throw new HrRequestException("HR_NOT_WITHDRAWABLE", "Phiếu đã có kết quả nên không rút được.",
                StatusCodes.Status409Conflict);
        CrmConcurrency.Apply(db, entity, rowVersion);
        Close(entity, HrRequestStatus.Withdrawn, DateTime.UtcNow);
        db.HrRequestEvents.Add(NewEvent(Events.Withdraw, userId, id));
        await CrmConcurrency.SaveChangesAsync(db, ct);
        Audit(entity, Events.Withdraw);
        return await GetAsync(id, userId, ct);
    }

    public async Task<HrRequestDetailResponse?> CorrectApprovedLeaveAsync(int id, HrRequestNoteRequest request,
        int userId, bool returnForCorrection, CancellationToken ct = default)
    {
        var entity = await (await VisibleAsync(userId, ct)).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity is null) return null;
        if (entity.RequesterUserId == userId)
            throw new HrRequestException("HR_SEPARATION_OF_DUTIES", "Bạn không được xử lý đơn của mình.",
                StatusCodes.Status403Forbidden);
        if (entity.Type != HrRequestType.Leave || entity.Status != HrRequestStatus.Approved)
            throw new HrRequestException("HR_NOT_APPROVED_LEAVE", "Chỉ hủy hoặc trả lại đơn nghỉ phép đã duyệt.",
                StatusCodes.Status409Conflict);

        var note = Optional(request.Note, MaxNote)
            ?? throw new HrRequestException("HR_NOTE_REQUIRED", "Ghi lý do hủy hoặc trả lại đơn.");
        CrmConcurrency.EnsureMatches(entity.RowVersion, request.RowVersion);
        var action = returnForCorrection ? Events.LeaveReturn : Events.LeaveCancel;
        Close(entity, returnForCorrection ? HrRequestStatus.Returned : HrRequestStatus.Withdrawn, DateTime.UtcNow);
        db.HrRequestEvents.Add(NewEvent(action, userId, id, note));
        db.Notifications.Add(new Notification
        {
            UserId = entity.RequesterUserId,
            Module = NotificationModule,
            Title = returnForCorrection ? "hrRequests.notification.leaveReturned" : "hrRequests.notification.leaveCancelled",
            Body = entity.Code,
            LinkUrl = $"/admin/hr-requests?id={id}",
        });
        await CrmConcurrency.SaveChangesAsync(db, ct);
        Audit(entity, action);
        return await GetAsync(id, userId, ct);
    }

    public async Task<HrRequestDetailResponse?> CancelAsync(int id, HrRequestNoteRequest request, int userId,
        CancellationToken ct = default)
    {
        var entity = await ManagedResignationAsync(id, userId, ct);
        if (entity is null) return null;
        EnsureNotLocked(entity);
        var note = Optional(request.Note, MaxNote)
            ?? throw new HrRequestException("HR_NOTE_REQUIRED", "Ghi lý do hủy đơn nghỉ việc.");
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        Close(entity, HrRequestStatus.Withdrawn, DateTime.UtcNow);
        db.HrRequestEvents.Add(NewEvent(Events.Cancel, userId, id, note));
        await CrmConcurrency.SaveChangesAsync(db, ct);
        Audit(entity, Events.Cancel);
        await NotifyAsync([entity.RequesterUserId, entity.HandoverUserId ?? 0], entity, "đã bị hủy");
        return await GetAsync(id, userId, ct);
    }

    public async Task<HrRequestDetailResponse?> SetReceiverAsync(int id, HrReceiverRequest request, int userId,
        CancellationToken ct = default)
    {
        await using var transaction = await BeginAsync(ct);
        var entity = await ManagedResignationAsync(id, userId, ct);
        if (entity is null) return null;
        EnsureNotLocked(entity);
        if (await db.HrRequestEvents.AnyAsync(x => x.HrRequestId == id && x.Action == Events.WorkMoved, ct))
            throw new HrRequestException("HR_WORK_ALREADY_MOVED", "Việc đã được bàn giao. Hãy giao lại từng việc nếu cần.",
                StatusCodes.Status409Conflict);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        entity.HandoverUserId = await ReceiverAsync(entity.RequesterUserId, request.HandoverUserId, ct);
        db.HrRequestEvents.Add(NewEvent(Events.Receiver, userId, id));
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        Audit(entity, Events.Receiver);
        await NotifyAsync([entity.HandoverUserId.Value], entity, "giao bạn nhận bàn giao");
        return await GetAsync(id, userId, ct);
    }

    public async Task<HrRequestDetailResponse?> RecordDecisionAsync(int id, HrResignationDecisionRequest request, int userId,
        CancellationToken ct = default)
    {
        var entity = await ManagedResignationAsync(id, userId, ct);
        if (entity is null) return null;
        if (entity.DecisionNumber is not null)
            throw new HrRequestException("HR_DECISION_RECORDED", "Quyết định nghỉ việc đã được ghi.",
                StatusCodes.Status409Conflict);
        var number = Required(request.DecisionNumber, MaxDecisionNumber, "HR_DECISION_NUMBER_REQUIRED",
            "Nhập số quyết định, tối đa 50 ký tự.");
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var today = await DisplaySettings.TodayAsync(db, ct);
        if (request.DecisionDate is not { } date || date > today || date < LocalDate(entity.SubmittedAt, zone))
            throw new HrRequestException("HR_DECISION_DATE_INVALID", "Ngày quyết định từ ngày gửi đơn đến hôm nay.");
        // Handover, then decision, then lock. On the last day the worker moves what is left, so it stops blocking.
        var open = (await AssignedOpenWorkAsync(entity.RequesterUserId, ct)).Count;
        if (open > 0 && today < entity.LastWorkingDate)
            throw new HrRequestException("HR_OPEN_WORK_REMAINING",
                $"Còn {open} việc chưa bàn giao. Giao lại trước khi ghi quyết định.", StatusCodes.Status409Conflict);
        CrmConcurrency.Apply(db, entity, request.RowVersion);
        entity.DecisionNumber = number;
        entity.DecisionDate = date;
        entity.DecisionRecordedByUserId = userId;
        db.HrRequestEvents.Add(NewEvent(Events.Decision, userId, id, number));
        await CrmConcurrency.SaveChangesAsync(db, ct);
        Audit(entity, Events.Decision);
        await NotifyAsync([entity.RequesterUserId], entity, "đã có quyết định nghỉ việc");
        return await GetAsync(id, userId, ct);
    }

    public async Task<HrRequestDetailResponse?> ConfirmDriveRemovedAsync(int id, string? rowVersion, int userId,
        CancellationToken ct = default)
    {
        var entity = await ManagedResignationAsync(id, userId, ct);
        if (entity is null) return null;
        if (entity.AccessLockedAt is null || entity.DriveRemovedAt is not null)
            throw new HrRequestException("HR_DRIVE_NOT_PENDING", "Chỉ xác nhận một lần, sau khi tài khoản đã khóa.",
                StatusCodes.Status409Conflict);
        CrmConcurrency.Apply(db, entity, rowVersion);
        entity.DriveRemovedAt = DateTime.UtcNow;
        entity.DriveRemovedByUserId = userId;
        db.HrRequestEvents.Add(NewEvent(Events.DriveRemoved, userId, id));
        await CrmConcurrency.SaveChangesAsync(db, ct);
        Audit(entity, Events.DriveRemoved);
        return await GetAsync(id, userId, ct);
    }

    public async Task ProcessDueResignationsAsync(CancellationToken ct = default)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        var due = await db.HrRequests.AsNoTracking()
            .Where(x => x.Type == HrRequestType.Resignation && x.Status == HrRequestStatus.Approved
                && x.AccessLockedAt == null && x.LastWorkingDate <= today)
            .Select(x => x.Id).ToListAsync(ct);
        foreach (var id in due)
        {
            try
            {
                await ProcessResignationAsync(id, today, ct);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                logger.LogError(error, "Resignation {HrRequestId} could not be processed; the next run retries", id);
            }
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>On the last working day the open work moves; after it ends the account is locked.</summary>
    private async Task ProcessResignationAsync(int id, DateOnly today, CancellationToken ct)
    {
        await using var transaction = await BeginAsync(ct);
        var entity = await db.HrRequests.Include(x => x.Events).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity is null || !IsApprovedResignation(entity) || entity.AccessLockedAt is not null) return;

        var notices = new List<(IReadOnlyCollection<int> Users, string What)>();
        var managers = await HoldersAsync(ManageResignationsPermission, ct);
        var receiver = entity.HandoverUserId;
        var movedSiteTasks = new List<ConstructionTask>();
        if (receiver is { } receiverId && (await ReceiversAsync(entity.RequesterUserId, ct)).Any(x => x.Id == receiverId))
        {
            movedSiteTasks = await MoveSiteTasksAsync(entity, receiverId, ct);
            var moved = await MoveWorkAsync(entity, receiverId, ct) + movedSiteTasks.Count;
            if (moved > 0)
            {
                // Advance the request version so a concurrent receiver change cannot save.
                db.Entry(entity).Property(x => x.HandoverUserId).IsModified = true;
                db.HrRequestEvents.Add(NewEvent(Events.WorkMoved, null, id, moved.ToString(CultureInfo.InvariantCulture)));
                notices.Add(([receiverId], "đã chuyển cho bạn các việc còn mở"));
            }
        }
        else if (entity.Events.All(x => x.Action != Events.ReceiverUnavailable))
        {
            db.HrRequestEvents.Add(NewEvent(Events.ReceiverUnavailable, null, id));
            // After the first transfer the receiver is fixed, so what is left is reassigned one by one.
            notices.Add((managers, entity.Events.Any(x => x.Action == Events.WorkMoved)
                ? "người nhận bàn giao không còn nhận được việc, cần giao lại từng việc còn mở"
                : "cần chọn lại người nhận bàn giao"));
        }

        var left = 0;
        if (today > entity.LastWorkingDate)
        {
            // Count before locking: a locked account has no rights, so its pending approvals would not be listed.
            await CrmConcurrency.SaveChangesAsync(db, ct);
            var open = await OpenWorkAsync(entity.RequesterUserId, ct);
            if (await users.DeactivateBySystemAsync(entity.RequesterUserId))
            {
                entity.AccessLockedAt = DateTime.UtcNow;
                left = open.Count;
                // The note keeps the approval count for the request detail after the lock.
                db.HrRequestEvents.Add(NewEvent(Events.AccessLocked, null, id,
                    open.Count(item => item.Kind == "Approval").ToString(CultureInfo.InvariantCulture)));
                var confirmers = await HoldersAsync(ConfirmAccessPermission, ct);
                notices.Add((managers.Concat(confirmers).Append(receiver ?? 0).ToList(),
                    "đã khóa tài khoản người nghỉ việc, cần gỡ quyền Drive"));
            }
            else
            {
                logger.LogWarning("Resignation {HrRequestId}: the account cannot be locked automatically; lock it in Users", id);
            }
        }
        await CrmConcurrency.SaveChangesAsync(db, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        if (entity.AccessLockedAt is not null) Audit(entity, Events.AccessLocked);
        // Written after the commit, so a rolled-back run leaves no trace of a move.
        foreach (var task in movedSiteTasks)
            audit.Log("construction-task.update", EntityTypes.ConstructionTask, task.Id.ToString(CultureInfo.InvariantCulture),
                $"Handed over task {task.TaskCode} from user #{entity.RequesterUserId} to #{task.OwnerUserId} ({entity.Code}).");
        foreach (var (userIds, what) in notices) await NotifyAsync(userIds, entity, what);
        // Tasks that cannot move and pending approvals stay on the locked account until someone reassigns them.
        if (left > 0) await NotifyAsync(managers, entity, $"đã khóa tài khoản, còn {left} việc mở cần giao lại");
    }

    /// <summary>Open site tasks move when the receiver could be given them by hand (001 FR-106).</summary>
    private async Task<List<ConstructionTask>> MoveSiteTasksAsync(HrRequest request, int receiverId, CancellationToken ct)
    {
        var tasks = await db.ConstructionTasks
            .Where(x => x.OwnerUserId == request.RequesterUserId && x.ArchivedAt == null &&
                x.Status != ConstructionTaskStatus.Completed && x.Status != ConstructionTaskStatus.Cancelled &&
                x.OperationalProject.Status != OperationalProjectStatus.Completed &&
                x.OperationalProject.Status != OperationalProjectStatus.Cancelled)
            .ToListAsync(ct);
        var moved = new List<ConstructionTask>();
        var finalApproverId = QuoteApprovalChain.Read(request.StepsJson)[^1].ApproverUserId;
        foreach (var project in tasks.GroupBy(x => x.OperationalProjectId))
        {
            if (!(await projectAccess.GetConstructionTaskAssigneeIdsAsync(project.Key, ct)).Contains(receiverId)) continue;
            foreach (var task in project)
            {
                task.OwnerUserId = receiverId;
                task.UpdatedAt = DateTime.UtcNow;
                task.UpdatedByUserId = finalApproverId;
                moved.Add(task);
            }
        }
        return moved;
    }

    /// <summary>Moves the tasks that stay valid with the receiver; the rest stay listed for reassignment by hand.</summary>
    private async Task<int> MoveWorkAsync(HrRequest request, int receiverId, CancellationToken ct)
    {
        var leaverId = request.RequesterUserId;
        var now = DateTime.UtcNow;
        var finalApproverId = QuoteApprovalChain.Read(request.StepsJson)[^1].ApproverUserId;
        var receiverDepartment = await db.Users.AsNoTracking().Where(x => x.Id == receiverId)
            .Select(x => x.DepartmentRoleGroupId).FirstOrDefaultAsync(ct);
        var memberships = await db.OperationalProjectMembers.AsNoTracking()
            .Where(x => x.UserId == receiverId && x.StartedAt <= now && (x.EndedAt == null || x.EndedAt > now))
            .Select(x => new { x.Id, x.OperationalProjectId, x.DesignProjectId })
            .ToListAsync(ct);
        var moved = 0;

        var tasks = await db.DepartmentWorkTasks.Include(x => x.WorkPackage)
            .Where(x => x.AssigneeUserId == leaverId
                && (x.Status == WorkTaskStatus.Planned || x.Status == WorkTaskStatus.InProgress)
                // A tax task moves only on the tax page, which checks who may hold it (007-finance FR-073).
                && x.WorkPackage.Purpose != WorkPackagePurpose.Tax)
            .ToListAsync(ct);
        foreach (var task in tasks)
        {
            var package = task.WorkPackage;
            var mayHold = package.Purpose == WorkPackagePurpose.LegalPermitting
                ? memberships.Any(x => x.OperationalProjectId == package.OperationalProjectId && x.DesignProjectId == null)
                : receiverDepartment == task.DepartmentRoleGroupId;
            // The receiver must not confirm their own task, and a task that needs a confirmer must keep one.
            // A KPI link needs a matching position, so a person reassigns such a task.
            if (!mayHold || task.KpiDefinitionId is not null || task.ApproverUserId == receiverId || task.ApproverUserId is null
                && DepartmentWorkPackageService.RequiresConfirmation(package, task.KpiDefinitionId, null, receiverId))
                continue;
            task.AssigneeUserId = receiverId;
            task.UpdatedAt = now;
            task.UpdatedByUserId = finalApproverId;
            db.DepartmentWorkPackageHistory.Add(new DepartmentWorkPackageHistory
            {
                WorkPackageId = package.Id,
                EntityType = "Task",
                EntityId = task.Id,
                Action = "Updated",
                SnapshotJson = JsonSerializer.Serialize(new { request.Code, previousAssigneeUserId = leaverId, assigneeUserId = receiverId }),
                ChangedByUserId = finalApproverId,
            });
            moved++;
        }

        var designTasks = await db.DesignScheduleTasks
            .Include(x => x.AssigneeMember)
            .Include(x => x.ApproverMember)
            .Where(x => x.AssigneeMember.UserId == leaverId && x.Status != DesignScheduleStatus.Completed
                && x.ApprovalStatus != DesignTaskApprovalStatus.Pending && x.ApprovalStatus != DesignTaskApprovalStatus.Approved)
            .ToListAsync(ct);
        foreach (var task in designTasks)
        {
            var seat = memberships.FirstOrDefault(x => x.OperationalProjectId == task.AssigneeMember.OperationalProjectId
                && x.DesignProjectId == task.AssigneeMember.DesignProjectId);
            if (seat is null || task.ApproverMember.UserId == receiverId) continue;
            task.AssigneeMemberId = seat.Id;
            task.UpdatedAt = now;
            task.UpdatedByUserId = finalApproverId;
            db.DesignScheduleHistory.Add(new DesignScheduleHistory
            {
                OperationalProjectId = task.OperationalProjectId,
                DesignProjectId = task.DesignProjectId,
                EntityType = "Task",
                EntityId = task.Id,
                Action = "Updated",
                SnapshotJson = JsonSerializer.Serialize(new { request.Code, previousAssigneeUserId = leaverId, assigneeUserId = receiverId }),
                ChangedByUserId = finalApproverId,
            });
            moved++;
        }
        return moved;
    }

    private async Task<IQueryable<HrRequest>> VisibleAsync(int userId, CancellationToken ct)
    {
        if (!await permissions.HasAsync(userId, ViewPermission, ct)) return db.HrRequests.Where(_ => false);
        if (await permissions.HasAsync(userId, ViewAllPermission, ct)) return db.HrRequests;
        var seesApprovedLeave = await permissions.HasAsync(userId, ManageApprovedLeavePermission, ct);
        var seesResignations = await permissions.HasAsync(userId, ConfirmAccessPermission, ct)
            || await permissions.HasAsync(userId, ManageResignationsPermission, ct);
        var today = await DisplaySettings.TodayAsync(db, ct);
        var delegators = (await ApprovalDelegationRules.ActiveForDelegateAsync(db, userId, today, ct))
            .Where(x => x.Covers(PendingApprovalSources.HrRequest))
            .Select(x => x.DelegatorUserId).ToList();
        return db.HrRequests.Where(x => x.RequesterUserId == userId
            || x.CurrentApproverUserId == userId
            || x.CurrentApproverUserId != null && delegators.Contains(x.CurrentApproverUserId.Value)
            || x.Events.Any(e => (e.ActorUserId == userId || e.OnBehalfOfUserId == userId)
                && e.Action != Events.LeaveReturn && e.Action != Events.LeaveCancel)
            || seesApprovedLeave && x.Type == HrRequestType.Leave && x.Status == HrRequestStatus.Approved
            || x.Type == HrRequestType.Resignation && x.Status == HrRequestStatus.Approved
                && (x.HandoverUserId == userId || seesResignations));
    }

    private async Task<HrRequestActionsResponse> ActionsAsync(HrRequest entity, int userId, CancellationToken ct)
    {
        var mine = entity.RequesterUserId == userId;
        var actions = new HrRequestActionsResponse
        {
            CanResubmit = mine && entity.Status == HrRequestStatus.Returned,
            CanWithdraw = mine && entity.Status is HrRequestStatus.Pending or HrRequestStatus.Returned,
        };
        if (entity.Status == HrRequestStatus.Pending)
        {
            string[] source = [PendingApprovalSources.HrRequest];
            actions.CanDecide =
                (await pending.WaitingForAsync(userId, source, ct)).Any(x => x.Key == entity.Id)
                || (await pending.OnBehalfAsync(userId, source, null, ct)).Any(x => x.Entry.Key == entity.Id);
            actions.NeedsReceiver = actions.CanDecide && entity.Type == HrRequestType.Resignation && entity.CurrentStepIndex == 0;
        }
        if (mine || entity.Status != HrRequestStatus.Approved) return actions;
        if (entity.Type == HrRequestType.Leave)
        {
            actions.CanCorrectApprovedLeave = await permissions.HasAsync(userId, ManageApprovedLeavePermission, ct);
            return actions;
        }
        if (!IsApprovedResignation(entity)) return actions;
        if (await permissions.HasAsync(userId, ManageResignationsPermission, ct))
        {
            actions.CanCancel = entity.AccessLockedAt is null;
            actions.CanChangeReceiver = actions.CanCancel && entity.Events.All(x => x.Action != Events.WorkMoved);
            actions.CanRecordDecision = entity.DecisionNumber is null;
        }
        actions.CanConfirmDrive = entity.AccessLockedAt is not null && entity.DriveRemovedAt is null
            && await permissions.HasAsync(userId, ConfirmAccessPermission, ct);
        return actions;
    }

    private async Task<List<HrOpenWorkResponse>> OpenWorkAsync(int leaverId, CancellationToken ct)
    {
        var result = (await AssignedOpenWorkAsync(leaverId, ct))
            .Select(x => new HrOpenWorkResponse("Task", x.Code, x.Title, x.LinkUrl)).ToList();
        result.AddRange((await pending.WaitingForAsync(leaverId, null, ct))
            .Select(x => new HrOpenWorkResponse("Approval", x.Item.Code, x.Item.Title, x.Item.LinkUrl)));
        var packages = await db.DepartmentWorkPackages.AsNoTracking()
            .Where(x => x.LeadUserId == leaverId
                && (x.Status == WorkPackageStatus.Planned || x.Status == WorkPackageStatus.Active))
            // Leading the tax package gives no work of its own (007-finance FR-073).
            .Where(x => x.Purpose != WorkPackagePurpose.Tax)
            // A package of self-added tasks is handed over only when someone else still has work in it;
            // the leaver's own open tasks are listed above.
            .Where(x => !x.Code.StartsWith(PersonalTaskService.CodeRoot) || x.Tasks.Any(task =>
                task.AssigneeUserId != leaverId &&
                (task.Status == WorkTaskStatus.Planned || task.Status == WorkTaskStatus.InProgress)))
            .Select(x => new { x.Id, x.Code, x.Name }).ToListAsync(ct);
        result.AddRange(packages.Select(x => new HrOpenWorkResponse("Package", x.Code, x.Name, $"/admin/work-packages/{x.Id}")));
        return result;
    }

    private async Task<List<MyWorkItemResponse>> AssignedOpenWorkAsync(int userId, CancellationToken ct) =>
        (await myWork.GetAsync(userId, null, null, ct)).Items
        .Where(x => x.IsOpen && x.Relation == MyWorkRelations.Assigned).ToList();

    private async Task EnsureMayFileAsync(HrRequestType type, int userId, CancellationToken ct)
    {
        if (!Enum.IsDefined(type))
            throw new HrRequestException("HR_TYPE_INVALID", "Chọn loại phiếu: nghỉ phép, nghỉ việc hoặc tuyển dụng.");
        var permission = type == HrRequestType.Recruitment ? RecruitmentPermission : CreatePermission;
        if (!await permissions.HasAsync(userId, permission, ct))
            throw new HrRequestException("HR_CREATE_FORBIDDEN", "Bạn không có quyền lập loại phiếu này.",
                StatusCodes.Status403Forbidden);
    }

    /// <summary>Validates the fields, then starts the approval chain the sender picked.</summary>
    private async Task SendAsync(HrRequest entity, HrRequestUpsertRequest request, DateOnly today, CancellationToken ct)
    {
        entity.Reason = Required(request.Reason, MaxReason, "HR_REASON_REQUIRED", "Nhập lý do, tối đa 2.000 ký tự.");
        switch (entity.Type)
        {
            case HrRequestType.Leave:
                await FillLeaveAsync(entity, request, today, ct);
                break;
            case HrRequestType.Resignation:
                await FillResignationAsync(entity, request, today, ct);
                break;
            default:
                await FillRecruitmentAsync(entity, request, today, ct);
                break;
        }

        var chain = await CandidateChainAsync(entity.Type, entity.RequesterUserId, ct);
        var blocked = chain.FirstOrDefault(x => x.Candidates.Count == 0);
        if (blocked is not null)
            throw new HrRequestException("HR_NO_APPROVER",
                $"Bước \"{blocked.Name}\" chưa có người duyệt. Nhờ quản trị viên sửa vai trò của bước trong Cấu hình, Luồng duyệt.");
        var picks = request.ApproverUserIds;
        if (picks.Count != chain.Count || picks.Distinct().Count() != picks.Count)
            throw new HrRequestException("HR_APPROVER_NOT_CHOSEN", "Chọn cho mỗi bước một người duyệt khác nhau.");

        var now = DateTime.UtcNow;
        var steps = chain.Select((step, index) =>
        {
            var person = step.Candidates.FirstOrDefault(x => x.Id == picks[index])
                ?? throw new HrRequestException("HR_APPROVER_NOT_CHOSEN", $"Người chọn cho bước \"{step.Name}\" không duyệt được bước này.");
            return new QuoteApprovalStep(step.Order, step.Name, step.RuleKey, step.SlaHours, person.Id, person.Name,
                index == 0 ? now : null, null);
        }).ToList();
        entity.StepsJson = QuoteApprovalChain.Write(steps);
        entity.CurrentStepIndex = 0;
        entity.CurrentApproverUserId = steps[0].ApproverUserId;
        entity.Status = HrRequestStatus.Pending;
        entity.SubmittedAt = now;
        entity.DecidedAt = null;
    }

    private async Task FillLeaveAsync(HrRequest entity, HrRequestUpsertRequest request, DateOnly today, CancellationToken ct)
    {
        if (request.LeaveFrom is not { } from || request.LeaveTo is not { } to || from < today || to < from
            || to.DayNumber - from.DayNumber >= MaxLeaveDays)
            throw new HrRequestException("HR_LEAVE_DATES_INVALID",
                "Chọn ngày nghỉ từ hôm nay trở đi, ngày cuối không trước ngày đầu, tối đa 366 ngày.");
        if (request.HandoverUserId is not { } cover || cover == entity.RequesterUserId
            || !await db.Users.AsNoTracking().AnyAsync(x => x.Id == cover && x.IsActive, ct))
            throw new HrRequestException("HR_HANDOVER_REQUIRED", "Chọn một đồng nghiệp đang hoạt động nhận bàn giao.");
        if (await db.HrRequests.AnyAsync(x => x.Id != entity.Id && x.Type == HrRequestType.Leave
                && x.RequesterUserId == entity.RequesterUserId
                && (x.Status == HrRequestStatus.Pending || x.Status == HrRequestStatus.Returned || x.Status == HrRequestStatus.Approved)
                && x.LeaveFrom <= to && x.LeaveTo >= from, ct))
            throw new HrRequestException("HR_LEAVE_OVERLAP", "Bạn đã có đơn nghỉ phép trùng ngày.", StatusCodes.Status409Conflict);
        entity.LeaveFrom = from;
        entity.LeaveTo = to;
        entity.HandoverUserId = cover;
        await EnsureDelegationAsync(entity, ct);
    }

    private async Task FillResignationAsync(HrRequest entity, HrRequestUpsertRequest request, DateOnly today,
        CancellationToken ct)
    {
        if (request.LastWorkingDate is not { } last || last < today)
            throw new HrRequestException("HR_LAST_DATE_INVALID", "Chọn ngày làm việc cuối cùng từ hôm nay trở đi.");
        if (await db.HrRequests.AnyAsync(x => x.Id != entity.Id && x.Type == HrRequestType.Resignation
                && x.RequesterUserId == entity.RequesterUserId
                && (x.Status == HrRequestStatus.Pending || x.Status == HrRequestStatus.Returned
                    || x.Status == HrRequestStatus.Approved && x.AccessLockedAt == null), ct))
            throw new HrRequestException("HR_RESIGNATION_OPEN", "Bạn đang có một đơn nghỉ việc chưa kết thúc.",
                StatusCodes.Status409Conflict);
        entity.LastWorkingDate = last;
        entity.HandoverUserId = null;
    }

    private async Task FillRecruitmentAsync(HrRequest entity, HrRequestUpsertRequest request, DateOnly today,
        CancellationToken ct)
    {
        entity.Position = Required(request.Position, MaxPosition, "HR_POSITION_REQUIRED", "Nhập vị trí cần tuyển, tối đa 200 ký tự.");
        if (request.Quantity is not (>= 1 and <= MaxQuantity))
            throw new HrRequestException("HR_QUANTITY_INVALID", "Số lượng từ 1 đến 999 người.");
        if (request.RecruitReason is not { } reason || !Enum.IsDefined(reason)
            || request.WorkingTime is not { } time || !Enum.IsDefined(time))
            throw new HrRequestException("HR_RECRUITMENT_CHOICE_REQUIRED", "Chọn lý do tuyển và thời gian làm việc.");
        if (request.NeededBy is not { } neededBy || neededBy < today)
            throw new HrRequestException("HR_NEEDED_BY_INVALID", "Chọn ngày cần nhân sự từ hôm nay trở đi.");
        entity.Requirements = Required(request.Requirements, MaxRequirements, "HR_REQUIREMENTS_REQUIRED",
            "Nhập yêu cầu đối với ứng viên, tối đa 4.000 ký tự.");
        entity.Quantity = request.Quantity;
        entity.RecruitReason = reason;
        entity.WorkingTime = time;
        entity.NeededBy = neededBy;
        // The sheet names the requesting department; it is the sender's own, shown as a label.
        entity.DepartmentRoleGroupId = await db.Users.AsNoTracking()
            .Where(x => x.Id == entity.RequesterUserId).Select(x => x.DepartmentRoleGroupId).FirstOrDefaultAsync(ct);
    }

    private async Task<IReadOnlyList<QuoteApprovalChainStepResponse>> CandidateChainAsync(HrRequestType type, int requesterId,
        CancellationToken ct)
    {
        var configured = await QuoteApprovalChain.ConfiguredAsync(db, WorkflowModule(type), WorkflowAction, ct);
        if (configured.Count == 0)
            throw new HrRequestException("HR_APPROVAL_FLOW_MISSING",
                "Chưa có luồng duyệt đang bật. Nhờ quản trị viên cấu hình trong Cấu hình, Luồng duyệt.");
        var chain = (await QuoteApprovalChain.WithCandidatesAsync(db, permissions, configured, [requesterId],
            [ViewPermission], ct)).ToList();

        if (type == HrRequestType.Leave)
        {
            var last = chain[^1];
            var peers = await ExcludedLeaveApproversAsync(requesterId, last.RuleKey, last.Candidates.Select(x => x.Id).ToList(), ct);
            chain[^1] = last with { Candidates = last.Candidates.Where(x => !peers.Contains(x.Id)).ToList() };
        }
        return chain;
    }

    private async Task<IReadOnlySet<int>> ExcludedLeaveApproversAsync(int requesterId, string ruleKey,
        IReadOnlyCollection<int> candidates, CancellationToken ct)
    {
        var heads = new ApproverRule([RbacRoleCodes.DepartmentHead], []);
        var peers = await permissions.FilterByApproverRuleAsync(candidates, heads, [], ct);
        if (peers.Count == 0) return peers;

        var rule = ApproverRule.FromKey(ruleKey) ?? ApproverRule.None;
        var seniorRequesters = rule with { Roles = [.. rule.Roles, RbacRoleCodes.DepartmentHead] };
        return (await permissions.FilterByApproverRuleAsync([requesterId], seniorRequesters, [], ct)).Count > 0
            ? peers
            : new HashSet<int>();
    }

    private async Task<int> ReceiverAsync(int leaverId, int? receiverId, CancellationToken ct) =>
        receiverId is { } id && (await ReceiversAsync(leaverId, ct)).Any(x => x.Id == id)
            ? id
            : throw new HrRequestException("HR_RECEIVER_REQUIRED", "Chọn trưởng bộ phận nhận bàn giao.");

    private async Task EnsureDelegationAsync(HrRequest leave, CancellationToken ct)
    {
        var days = await LeaveWorkingDaysAsync(leave.LeaveFrom!.Value, leave.LeaveTo!.Value, ct);
        if (await DelegationStateAsync(leave, days, ct) == DelegationState.Missing)
            throw new HrRequestException("HR_LEAVE_DELEGATION_REQUIRED",
                "Người có quyền duyệt phải tạo ủy quyền cho mọi ngày làm việc được nghỉ trước khi phiếu đi tiếp.",
                StatusCodes.Status409Conflict);
    }

    private IQueryable<MasterDataOption> ActiveHolidays() => db.MasterDataOptions.AsNoTracking()
        .Where(x => x.Category == MasterDataOption.VietnamHolidayCategory && x.IsActive);

    private static string HolidayCode(DateOnly day) =>
        day.ToString(MasterDataOption.HolidayDateFormat, CultureInfo.InvariantCulture);

    private async Task<List<DateOnly>> LeaveWorkingDaysAsync(DateOnly from, DateOnly to, CancellationToken ct) =>
        LeaveWorkingDays(from, to, await ActiveHolidays().Select(x => x.Code).ToListAsync(ct));

    private static List<DateOnly> LeaveWorkingDays(DateOnly from, DateOnly to, IEnumerable<string> holidayCodes)
    {
        var holidays = holidayCodes.ToHashSet(StringComparer.Ordinal);
        return Enumerable.Range(0, to.DayNumber - from.DayNumber + 1)
            .Select(offset => from.AddDays(offset))
            .Where(day => day.DayOfWeek != DayOfWeek.Sunday && !holidays.Contains(HolidayCode(day)))
            .ToList();
    }

    private async Task<DelegationState> DelegationStateAsync(HrRequest leave, List<DateOnly> workingDays, CancellationToken ct)
    {
        var userId = leave.RequesterUserId;
        if (!await ApprovalDelegationRules.HoldsApprovalRightAsync(db, permissions, userId, ct)) return DelegationState.NotNeeded;
        var today = await DisplaySettings.TodayAsync(db, ct);
        var days = workingDays.Where(day => day >= today).ToList();
        if (days.Count == 0) return DelegationState.NotNeeded;
        var first = days[0];
        var last = days[^1];
        var delegations = (await db.ApprovalDelegations.AsNoTracking()
                .Where(x => x.DelegatorUserId == userId && x.RevokedAt == null && x.DelegateUser.IsActive
                    && x.EndDate >= first && x.StartDate <= last)
                .Select(x => new { x.StartDate, x.EndDate, x.Sources })
                .ToListAsync(ct))
            .Where(x => ApprovalDelegationRules.Split(x.Sources).Intersect(ApprovalDelegationRules.ApprovalSources).Any())
            .ToList();
        if (days.All(day => delegations.Any(x => x.StartDate <= day && x.EndDate >= day))) return DelegationState.Covered;

        var others = await db.Users.AsNoTracking()
            .Where(x => x.IsActive && x.Id != userId && x.RoleEntity != null && !x.RoleEntity.IsSystem)
            .Select(x => x.Id).ToListAsync(ct);
        return (await ApprovalDelegationRules.HoldersOfSameRightsAsync(db, permissions, userId, others, ct)).Count > 0
            ? DelegationState.Missing
            : DelegationState.NoneEligible;
    }

    /// <summary>
    /// People who may not decide the current step: those picked for another step and those who already
    /// approved since the last send, by their own click or through a delegate.
    /// </summary>
    internal static IReadOnlyList<int> ExcludedDeciders(HrRequest request, IReadOnlyList<QuoteApprovalStep> steps, int index)
    {
        var decided = request.Events.OrderByDescending(x => x.Id)
            .TakeWhile(x => x.Action is not (Events.Submit or Events.Resubmit))
            .Where(x => x.Action == Events.Approve)
            .SelectMany(x => new[] { x.ActorUserId, x.OnBehalfOfUserId })
            .OfType<int>();
        return steps.Where((_, i) => i != index).Select(x => x.ApproverUserId).Concat(decided).Distinct().ToList();
    }

    private async Task<IReadOnlyCollection<int>> HoldersAsync(string permission, CancellationToken ct)
    {
        var active = await db.Users.AsNoTracking().Where(x => x.IsActive).Select(x => x.Id).ToListAsync(ct);
        return await permissions.FilterByRolePermissionsAsync(active, [permission], ct);
    }

    private async Task<HrRequest?> ManagedResignationAsync(int id, int userId, CancellationToken ct)
    {
        var entity = await (await VisibleAsync(userId, ct)).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity is null) return null;
        if (entity.RequesterUserId == userId)
            throw new HrRequestException("HR_SEPARATION_OF_DUTIES", "Bạn không được xử lý đơn nghỉ việc của chính mình.",
                StatusCodes.Status403Forbidden);
        if (!IsApprovedResignation(entity))
            throw new HrRequestException("HR_NOT_APPROVED_RESIGNATION", "Thao tác này chỉ dùng cho đơn nghỉ việc đã duyệt.",
                StatusCodes.Status409Conflict);
        return entity;
    }

    private static void EnsureNotLocked(HrRequest entity)
    {
        if (entity.AccessLockedAt is not null)
            throw new HrRequestException("HR_ALREADY_LOCKED", "Tài khoản đã khóa nên không đổi được nữa.",
                StatusCodes.Status409Conflict);
    }

    private static bool IsApprovedResignation(HrRequest entity) =>
        entity is { Type: HrRequestType.Resignation, Status: HrRequestStatus.Approved };

    private static void Close(HrRequest entity, HrRequestStatus status, DateTime now)
    {
        entity.Status = status;
        entity.CurrentApproverUserId = null;
        entity.DecidedAt = now;
    }

    private static HrRequestEvent NewEvent(string action, int? actorUserId, int requestId = 0, string? note = null) =>
        new() { HrRequestId = requestId, Action = action, ActorUserId = actorUserId, Note = note };

    private async Task<IDbContextTransaction?> BeginAsync(CancellationToken ct) =>
        db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;

    private void Audit(HrRequest entity, string action) =>
        audit.Log($"hr-request.{action}", "HrRequest", entity.Id.ToString(CultureInfo.InvariantCulture), $"{entity.Code}: {action}");

    private Task NotifyCurrentApproverAsync(HrRequest entity) =>
        NotifyAsync([entity.CurrentApproverUserId ?? 0], entity, "đang chờ bạn duyệt");

    private async Task NotifyAsync(IEnumerable<int> userIds, HrRequest entity, string what)
    {
        foreach (var userId in userIds.Where(x => x > 0).Distinct())
        {
            try
            {
                await notifications.CreateAsync(userId, NotificationModule, $"Phiếu nhân sự {entity.Code} {what}", null,
                    $"/admin/hr-requests?id={entity.Id}");
            }
            catch (Exception error)
            {
                // The change is saved; a lost notification must not report it as failed.
                logger.LogWarning(error, "Notification for HR request {HrRequestId} failed", entity.Id);
            }
        }
    }

    private static HrRequestDetailResponse FillDetail(HrRequest entity)
    {
        var response = new HrRequestDetailResponse();
        response.Id = entity.Id;
        response.Code = entity.Code;
        response.Type = entity.Type;
        response.Status = entity.Status;
        response.RequesterUserId = entity.RequesterUserId;
        response.RequesterName = NameOf(entity.RequesterUser) ?? string.Empty;
        response.SubmittedAt = entity.SubmittedAt;
        if (entity.Status == HrRequestStatus.Pending)
        {
            var steps = QuoteApprovalChain.Read(entity.StepsJson);
            response.CurrentStepName = steps.ElementAtOrDefault(entity.CurrentStepIndex)?.Name;
            response.CurrentApproverName = NameOf(entity.CurrentApproverUser);
        }
        response.LeaveFrom = entity.LeaveFrom;
        response.LeaveTo = entity.LeaveTo;
        response.LastWorkingDate = entity.LastWorkingDate;
        response.Position = entity.Position;
        response.Quantity = entity.Quantity;
        response.NeededBy = entity.NeededBy;
        response.DecisionNumber = entity.DecisionNumber;
        response.AccessLockedAt = entity.AccessLockedAt;
        response.DriveRemovedAt = entity.DriveRemovedAt;
        return response;
    }

    private static string? NameOf(ApplicationUser? user) => user is null ? null : user.FullName ?? user.Email;

    private static DateOnly LocalDate(DateTime utc, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone));

    private static string Required(string? value, int max, string code, string message) =>
        value?.Trim() is { Length: > 0 } text && text.Length <= max ? text : throw new HrRequestException(code, message);

    private static string? Optional(string? value, int max)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        return text.Length <= max
            ? text
            : throw new HrRequestException("HR_NOTE_TOO_LONG", "Lý do tối đa 1.000 ký tự.");
    }
}
