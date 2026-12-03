using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services;

/// <summary>A rule of approval delegation was broken. <see cref="Code"/> is the stable code the client translates.</summary>
public sealed class ApprovalDelegationException(string code, string message, bool forbidden = false) : Exception(message)
{
    public string Code { get; } = code;
    public bool Forbidden { get; } = forbidden;
}

/// <summary>A delegation in force today, as the decide and list paths need it.</summary>
public sealed record ActiveApprovalDelegation(int Id, int DelegatorUserId, string DelegatorName, string? Sources)
{
    public bool Covers(string source) => ApprovalDelegationService.Covers(Sources, source);
}

public interface IApprovalDelegationService
{
    /// <summary>The people <paramref name="userId"/> decides for on <paramref name="date"/> for <paramref name="source"/>.</summary>
    Task<IReadOnlyList<int>> ActingForAsync(int userId, DateOnly date, string source, CancellationToken ct = default);

    /// <summary>
    /// Runs a decision. When the caller does not decide the record themselves but a delegation lets them
    /// decide it for its approver, the decision runs as that approver, under the approver's own limits, and
    /// the use is saved by the decision's own save (same transaction) and audited.
    /// </summary>
    Task<T> DecideAsync<T>(int callerUserId, string source, int recordKey, string action,
        Func<int, Task<T>> decide, CancellationToken ct = default);

    /// <summary>Name of the approver the caller would decide this record for, or null.</summary>
    Task<string?> OnBehalfOfNameAsync(int callerUserId, string source, int recordKey, CancellationToken ct = default);

    /// <summary>"Delegate" and "delegator" names of the latest on-behalf decision of a record, or null.</summary>
    Task<(string DelegateName, string DelegatorName)?> LatestUseAsync(string source, int recordKey, CancellationToken ct = default);

    Task<ApprovalDelegationListResponse> ListAsync(int callerUserId, CancellationToken ct = default);
    Task<IReadOnlyList<ApprovalDelegationPersonResponse>> CandidatesAsync(int callerUserId, int? delegatorUserId, CancellationToken ct = default);
    Task<IReadOnlyList<ApprovalDelegationPersonResponse>> DelegatorsAsync(int callerUserId, CancellationToken ct = default);
    Task<ApprovalDelegationResponse> CreateAsync(int callerUserId, CreateApprovalDelegationRequest request, CancellationToken ct = default);
    Task<ApprovalDelegationResponse?> RevokeAsync(int callerUserId, int id, CancellationToken ct = default);
}

public sealed class ApprovalDelegationService(
    AppDbContext db,
    PendingApprovalService pending,
    IPermissionService permissions,
    INotificationService notifications,
    IAuditLogger audit,
    ILogger<ApprovalDelegationService> logger) : IApprovalDelegationService
{
    public const string ManagePermission = "work.approval-delegations.manage";
    public const string CreatedTemplate = "approval-delegation.created";
    public const string RevokedTemplate = "approval-delegation.revoked";

    /// <summary>
    /// Sources a delegate can decide. Design tasks and design reviews are decided on the design pages,
    /// which do not go through <see cref="DecideAsync{T}"/> yet, so they are left out.
    /// </summary>
    public static readonly IReadOnlyList<string> DelegableSources =
    [
        PendingApprovalSources.Quote,
        PendingApprovalSources.ContractReview,
        PendingApprovalSources.ContractAppendix,
        PendingApprovalSources.TenderStage,
        PendingApprovalSources.InputPriceOffer,
        PendingApprovalSources.FinanceReview,
        PendingApprovalSources.WorkPackageBoq,
        PendingApprovalSources.TaskConfirmation,
        PendingApprovalSources.BoqRevision,
        PendingApprovalSources.MaterialRequest,
        PendingApprovalSources.VariationOrderCheck,
        PendingApprovalSources.VariationOrder,
        PendingApprovalSources.CmSchedule,
        PendingApprovalSources.ProjectSchedule,
    ];

    public static bool Covers(string? sources, string source) =>
        DelegableSources.Contains(source) && (sources is null || SplitSources(sources).Contains(source));

    private static IReadOnlyList<string> SplitSources(string? sources) =>
        sources is null ? DelegableSources : sources.Split(',', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Two scopes share a source (null is every source).</summary>
    public static bool ScopesOverlap(string? left, string? right) =>
        SplitSources(left).Intersect(SplitSources(right)).Any();

    /// <summary>Status of a delegation on <paramref name="today"/>.</summary>
    public static string StatusOf(DateOnly start, DateOnly end, DateTime? revokedAt, DateOnly today) =>
        revokedAt is not null ? "Revoked" : today < start ? "Upcoming" : today > end ? "Ended" : "Active";

    /// <summary>
    /// The delegations <paramref name="delegateUserId"/> holds on <paramref name="today"/>: not revoked, in
    /// range, and both people still active. Static so the access and pending-list paths share one query.
    /// </summary>
    public static async Task<List<ActiveApprovalDelegation>> ActiveForDelegateAsync(
        AppDbContext db, int delegateUserId, DateOnly today, CancellationToken ct) =>
        await db.ApprovalDelegations.AsNoTracking()
            .Where(item => item.DelegateUserId == delegateUserId && item.RevokedAt == null
                && item.StartDate <= today && item.EndDate >= today
                && item.DelegatorUser.IsActive && item.DelegateUser.IsActive)
            .OrderBy(item => item.Id)
            .Select(item => new ActiveApprovalDelegation(item.Id, item.DelegatorUserId,
                item.DelegatorUser.FullName ?? item.DelegatorUser.Email, item.Sources))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<int>> ActingForAsync(int userId, DateOnly date, string source, CancellationToken ct = default) =>
        (await ActiveForDelegateAsync(db, userId, date, ct))
            .Where(item => item.Covers(source)).Select(item => item.DelegatorUserId).Distinct().ToList();

    public async Task<T> DecideAsync<T>(int callerUserId, string source, int recordKey, string action,
        Func<int, Task<T>> decide, CancellationToken ct = default)
    {
        var delegation = await FindDelegationAsync(callerUserId, source, recordKey, ct);
        if (delegation is null) return await decide(callerUserId);

        var use = new ApprovalDelegationUse
        {
            ApprovalDelegationId = delegation.Id,
            Source = source,
            RecordId = recordKey,
            Action = action,
            DecidedAt = DateTime.UtcNow,
        };
        db.ApprovalDelegationUses.Add(use);
        T result;
        bool saved;
        try
        {
            result = await decide(delegation.DelegatorUserId);
        }
        finally
        {
            // Saved only by the decision's own save; a refused or no-op decision leaves no use behind.
            saved = db.Entry(use).State == EntityState.Unchanged;
            if (!saved) db.Entry(use).State = EntityState.Detached;
        }

        if (!saved) return result;
        audit.Log(new AuditEvent
        {
            Action = "approval-delegation.decide",
            ResourceType = source,
            ResourceId = recordKey.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Message = $"User #{callerUserId} decided {source} #{recordKey} ({action}) on behalf of user #{delegation.DelegatorUserId}.",
            Metadata = new { delegationId = delegation.Id, delegateUserId = callerUserId, delegatorUserId = delegation.DelegatorUserId, action },
        });
        return result;
    }

    public async Task<string?> OnBehalfOfNameAsync(int callerUserId, string source, int recordKey, CancellationToken ct = default) =>
        (await FindDelegationAsync(callerUserId, source, recordKey, ct))?.DelegatorName;

    /// <summary>
    /// The delegation through which the caller decides the record, or null when they decide it themselves
    /// or cannot decide it. A delegate who is one of the record's authors cannot decide it either.
    /// </summary>
    private async Task<ActiveApprovalDelegation?> FindDelegationAsync(int callerUserId, string source, int recordKey, CancellationToken ct)
    {
        if (!DelegableSources.Contains(source)) return null;
        var today = await DisplaySettings.TodayAsync(db, ct);
        var delegations = (await ActiveForDelegateAsync(db, callerUserId, today, ct)).Where(item => item.Covers(source)).ToList();
        if (delegations.Count == 0) return null;
        if ((await pending.WaitingForAsync(callerUserId, source, ct)).Any(entry => entry.Key == recordKey)) return null;
        foreach (var delegation in delegations)
            if ((await pending.WaitingForAsync(delegation.DelegatorUserId, source, ct))
                .Any(entry => entry.Key == recordKey && !entry.IsAuthor(callerUserId)))
                return delegation;
        return null;
    }

    public async Task<(string DelegateName, string DelegatorName)?> LatestUseAsync(string source, int recordKey, CancellationToken ct = default)
    {
        var use = await db.ApprovalDelegationUses.AsNoTracking()
            .Where(item => item.Source == source && item.RecordId == recordKey)
            .OrderByDescending(item => item.Id)
            .Select(item => new
            {
                DelegateName = item.ApprovalDelegation.DelegateUser.FullName ?? item.ApprovalDelegation.DelegateUser.Email,
                DelegatorName = item.ApprovalDelegation.DelegatorUser.FullName ?? item.ApprovalDelegation.DelegatorUser.Email,
            })
            .FirstOrDefaultAsync(ct);
        return use is null ? null : (use.DelegateName, use.DelegatorName);
    }

    public async Task<ApprovalDelegationListResponse> ListAsync(int callerUserId, CancellationToken ct = default)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        var manageAll = await permissions.HasAsync(callerUserId, ManagePermission, ct);
        var query = db.ApprovalDelegations.AsNoTracking();
        if (!manageAll)
            query = query.Where(item => item.DelegatorUserId == callerUserId || item.DelegateUserId == callerUserId);
        var rows = await Project(query.OrderByDescending(item => item.StartDate).ThenByDescending(item => item.Id))
            .Take(500).ToListAsync(ct);
        foreach (var row in rows) Finish(row, callerUserId, manageAll, today);
        return new ApprovalDelegationListResponse
        {
            Today = today,
            CanManageAll = manageAll,
            Sources = DelegableSources.ToList(),
            Items = rows,
        };
    }

    public async Task<IReadOnlyList<ApprovalDelegationPersonResponse>> CandidatesAsync(
        int callerUserId, int? delegatorUserId, CancellationToken ct = default)
    {
        var delegatorId = await DelegatorIdAsync(callerUserId, delegatorUserId, ct);
        var delegator = await db.Users.AsNoTracking().Where(user => user.Id == delegatorId)
            .Select(user => new { user.RoleEntityId, user.DepartmentRoleGroupId, ByDepartment = user.RoleEntity != null && user.RoleEntity.GrantsByDepartment })
            .SingleOrDefaultAsync(ct);
        if (delegator?.RoleEntityId is null) return [];
        return await db.Users.AsNoTracking()
            .Where(user => user.IsActive && user.Id != delegatorId && user.RoleEntityId == delegator.RoleEntityId
                && (!delegator.ByDepartment || user.DepartmentRoleGroupId == delegator.DepartmentRoleGroupId))
            .OrderBy(user => user.FullName ?? user.Email)
            .Select(user => new ApprovalDelegationPersonResponse { Id = user.Id, Name = user.FullName ?? user.Email })
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ApprovalDelegationPersonResponse>> DelegatorsAsync(int callerUserId, CancellationToken ct = default)
    {
        if (!await permissions.HasAsync(callerUserId, ManagePermission, ct))
            throw new ApprovalDelegationException("DELEGATION_NOT_ALLOWED",
                "Chỉ quản trị viên được tạo ủy quyền cho người khác.", forbidden: true);
        return await db.Users.AsNoTracking()
            .Where(user => user.IsActive && user.RoleEntityId != null && !user.RoleEntity!.IsSystem)
            .OrderBy(user => user.FullName ?? user.Email)
            .Select(user => new ApprovalDelegationPersonResponse { Id = user.Id, Name = user.FullName ?? user.Email })
            .ToListAsync(ct);
    }

    public async Task<ApprovalDelegationResponse> CreateAsync(int callerUserId, CreateApprovalDelegationRequest request, CancellationToken ct = default)
    {
        var delegatorId = await DelegatorIdAsync(callerUserId, request.DelegatorUserId, ct);
        var people = await db.Users.AsNoTracking()
            .Where(user => user.Id == delegatorId || user.Id == request.DelegateUserId)
            .Select(user => new
            {
                user.Id,
                user.IsActive,
                user.RoleEntityId,
                user.DepartmentRoleGroupId,
                ByDepartment = user.RoleEntity != null && user.RoleEntity.GrantsByDepartment,
                Name = user.FullName ?? user.Email,
            })
            .ToListAsync(ct);
        var delegator = people.SingleOrDefault(user => user.Id == delegatorId);
        var delegate_ = people.SingleOrDefault(user => user.Id == request.DelegateUserId);
        if (delegator is null || !delegator.IsActive)
            throw new ApprovalDelegationException("DELEGATION_DELEGATOR_INVALID", "Người ủy quyền không tồn tại hoặc đã bị khóa.");
        if (delegate_ is null || !delegate_.IsActive || delegate_.Id == delegator.Id)
            throw new ApprovalDelegationException("DELEGATION_DELEGATE_INVALID",
                "Người nhận ủy quyền phải là một người khác đang hoạt động.");
        if (delegator.RoleEntityId is null || delegate_.RoleEntityId != delegator.RoleEntityId
            || delegator.ByDepartment && delegate_.DepartmentRoleGroupId != delegator.DepartmentRoleGroupId)
            throw new ApprovalDelegationException("DELEGATION_ROLE_MISMATCH",
                "Người nhận ủy quyền phải cùng vai trò với người ủy quyền (Trưởng bộ phận: cùng phòng).");

        var today = await DisplaySettings.TodayAsync(db, ct);
        if (request.StartDate < today)
            throw new ApprovalDelegationException("DELEGATION_START_IN_PAST", "Ngày bắt đầu không được trước hôm nay.");
        if (request.EndDate < request.StartDate)
            throw new ApprovalDelegationException("DELEGATION_END_BEFORE_START", "Ngày kết thúc không được trước ngày bắt đầu.");

        var requested = request.Sources.Select(source => source.Trim()).Where(source => source.Length > 0).Distinct().ToList();
        if (requested.Any(source => !DelegableSources.Contains(source)))
            throw new ApprovalDelegationException("DELEGATION_SCOPE_INVALID", "Phạm vi ủy quyền có loại phiếu không hỗ trợ.");
        var sources = requested.Count == 0 || requested.Count == DelegableSources.Count
            ? null
            : string.Join(',', DelegableSources.Where(requested.Contains));

        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason))
            throw new ApprovalDelegationException("DELEGATION_REASON_REQUIRED", "Hãy ghi lý do ủy quyền, ví dụ: Nghỉ phép.");

        // Overlapping delegations of one person with a shared source would leave two deciders for one record.
        var overlapping = await db.ApprovalDelegations.AsNoTracking()
            .Where(item => item.RevokedAt == null && item.StartDate <= request.EndDate && item.EndDate >= request.StartDate
                && (item.DelegatorUserId == delegatorId || item.DelegatorUserId == delegate_.Id || item.DelegateUserId == delegatorId))
            .Select(item => new { item.DelegatorUserId, item.DelegateUserId, item.Sources })
            .ToListAsync(ct);
        if (overlapping.Any(item => item.DelegatorUserId == delegatorId && ScopesOverlap(item.Sources, sources)))
            throw new ApprovalDelegationException("DELEGATION_OVERLAP",
                "Người này đã có ủy quyền khác trùng thời gian và loại phiếu. Hãy thu hồi ủy quyền cũ hoặc chọn ngày khác.");
        // No chains: the delegate is not away themselves, and a delegate does not pass the rights on.
        if (overlapping.Any(item => item.DelegatorUserId == delegate_.Id || item.DelegateUserId == delegatorId))
            throw new ApprovalDelegationException("DELEGATION_REDELEGATION",
                "Không ủy quyền tiếp: người nhận đang ủy quyền cho người khác, hoặc người ủy quyền đang duyệt thay người khác trong khoảng ngày này.");

        var entity = new ApprovalDelegation
        {
            DelegatorUserId = delegatorId,
            DelegateUserId = delegate_.Id,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            Sources = sources,
            Reason = reason,
            CreatedByUserId = callerUserId,
            CreatedAt = DateTime.UtcNow,
        };
        db.ApprovalDelegations.Add(entity);
        await db.SaveChangesAsync(ct);
        audit.Log(new AuditEvent
        {
            Action = "approval-delegation.create",
            ResourceType = "ApprovalDelegation",
            ResourceId = entity.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Message = $"User #{delegatorId} delegated approvals to user #{delegate_.Id} from {entity.StartDate:yyyy-MM-dd} to {entity.EndDate:yyyy-MM-dd}.",
            Metadata = new { createdByUserId = callerUserId, sources },
        });
        await NotifyDelegateAsync(entity, delegator.Name, CreatedTemplate, ct);
        return await GetAsync(entity.Id, callerUserId, today, ct);
    }

    public async Task<ApprovalDelegationResponse?> RevokeAsync(int callerUserId, int id, CancellationToken ct = default)
    {
        var entity = await db.ApprovalDelegations.Include(item => item.DelegatorUser)
            .SingleOrDefaultAsync(item => item.Id == id, ct);
        if (entity is null) return null;
        var manageAll = await permissions.HasAsync(callerUserId, ManagePermission, ct);
        if (entity.DelegatorUserId != callerUserId && !manageAll)
        {
            if (entity.DelegateUserId != callerUserId) return null;
            throw new ApprovalDelegationException("DELEGATION_NOT_ALLOWED",
                "Chỉ người ủy quyền hoặc quản trị viên được thu hồi ủy quyền.", forbidden: true);
        }
        var today = await DisplaySettings.TodayAsync(db, ct);
        if (entity.RevokedAt is not null || entity.EndDate < today)
            throw new ApprovalDelegationException("DELEGATION_NOT_REVOCABLE", "Ủy quyền này đã thu hồi hoặc đã hết hạn.");
        entity.RevokedAt = DateTime.UtcNow;
        entity.RevokedByUserId = callerUserId;
        await db.SaveChangesAsync(ct);
        audit.Log(new AuditEvent
        {
            Action = "approval-delegation.revoke",
            ResourceType = "ApprovalDelegation",
            ResourceId = entity.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Message = $"User #{callerUserId} revoked approval delegation #{entity.Id}.",
        });
        await NotifyDelegateAsync(entity, entity.DelegatorUser.FullName ?? entity.DelegatorUser.Email, RevokedTemplate, ct);
        return await GetAsync(entity.Id, callerUserId, today, ct);
    }

    /// <summary>The caller themselves, or the named person when the caller is an administrator.</summary>
    private async Task<int> DelegatorIdAsync(int callerUserId, int? delegatorUserId, CancellationToken ct)
    {
        if (delegatorUserId is null || delegatorUserId == callerUserId) return callerUserId;
        if (!await permissions.HasAsync(callerUserId, ManagePermission, ct))
            throw new ApprovalDelegationException("DELEGATION_NOT_ALLOWED",
                "Chỉ quản trị viên được tạo ủy quyền cho người khác.", forbidden: true);
        return delegatorUserId.Value;
    }

    private async Task<ApprovalDelegationResponse> GetAsync(int id, int callerUserId, DateOnly today, CancellationToken ct)
    {
        var row = await Project(db.ApprovalDelegations.AsNoTracking().Where(item => item.Id == id)).SingleAsync(ct);
        Finish(row, callerUserId, await permissions.HasAsync(callerUserId, ManagePermission, ct), today);
        return row;
    }

    private static IQueryable<ApprovalDelegationResponse> Project(IQueryable<ApprovalDelegation> query) =>
        query.Select(item => new ApprovalDelegationResponse
        {
            Id = item.Id,
            DelegatorUserId = item.DelegatorUserId,
            DelegatorName = item.DelegatorUser.FullName ?? item.DelegatorUser.Email,
            DelegateUserId = item.DelegateUserId,
            DelegateName = item.DelegateUser.FullName ?? item.DelegateUser.Email,
            StartDate = item.StartDate,
            EndDate = item.EndDate,
            Sources = item.Sources == null ? new List<string>() : new List<string> { item.Sources },
            Reason = item.Reason,
            CreatedByName = item.CreatedByUser.FullName ?? item.CreatedByUser.Email,
            CreatedAt = item.CreatedAt,
            RevokedAt = item.RevokedAt,
            RevokedByName = item.RevokedByUser == null ? null : item.RevokedByUser.FullName ?? item.RevokedByUser.Email,
            Uses = item.Uses.OrderBy(use => use.Id).Select(use => new ApprovalDelegationUseResponse
            {
                Source = use.Source,
                RecordId = use.RecordId,
                Action = use.Action,
                DecidedAt = use.DecidedAt,
            }).ToList(),
        });

    private static void Finish(ApprovalDelegationResponse row, int callerUserId, bool manageAll, DateOnly today)
    {
        // The projection carries the stored comma list as one item; split it here, outside SQL.
        row.Sources = row.Sources.SelectMany(value => value.Split(',', StringSplitOptions.RemoveEmptyEntries)).ToList();
        row.Status = StatusOf(row.StartDate, row.EndDate, row.RevokedAt, today);
        row.CanRevoke = row.Status is "Upcoming" or "Active" && (row.DelegatorUserId == callerUserId || manageAll);
    }

    private async Task NotifyDelegateAsync(ApprovalDelegation entity, string delegatorName, string template, CancellationToken ct)
    {
        try
        {
            await notifications.NotifyFromTemplateAsync(entity.DelegateUserId, template, new Dictionary<string, string>
            {
                ["delegatorName"] = delegatorName,
                ["startDate"] = entity.StartDate.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture),
                ["endDate"] = entity.EndDate.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture),
            }, "ApprovalDelegation", entity.Id, "/admin/approval-delegations");
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Approval delegation notification {Template} failed for delegation {DelegationId}",
                template, entity.Id);
        }
    }
}
