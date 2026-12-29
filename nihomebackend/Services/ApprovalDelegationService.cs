using System.Data;
using System.Globalization;
using System.Linq.Expressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Services;

/// <summary>A rule of approval delegation was broken. <see cref="Code"/> is the stable code the client translates.</summary>
public sealed class ApprovalDelegationException(string code, string message, bool forbidden = false) : Exception(message)
{
    public string Code { get; } = code;
    public bool Forbidden { get; } = forbidden;
}

public interface IApprovalDelegationService
{
    /// <summary>
    /// Runs a decision. When the caller does not decide the record themselves but a delegation lets them
    /// decide it for its approver, the decision runs as that approver, under the approver's own limits, and
    /// the use is saved by the decision's own save (same transaction) and audited.
    /// </summary>
    Task<T> DecideAsync<T>(int callerUserId, string source, int recordKey, string action,
        Func<int, Task<T>> decide, CancellationToken ct = default);

    /// <summary>The records the caller decides today for someone else, with that person's name.</summary>
    Task<IReadOnlyList<ApprovalDelegationOnBehalfResponse>> OnBehalfAsync(int callerUserId, CancellationToken ct = default);

    /// <summary>Every on-behalf decision of one record, for the people who may see its history.</summary>
    Task<IReadOnlyList<ApprovalDelegationRecordUseResponse>> UsesAsync(int callerUserId, string source, int recordKey,
        CancellationToken ct = default);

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
    ILogger<ApprovalDelegationService> logger,
    IProjectComplaintService complaints,
    IHrRequestService hrRequests,
    IProjectAccessService projectAccess) : IApprovalDelegationService
{
    private static readonly Expression<Func<ApplicationUser, ApprovalDelegationPersonResponse>> PersonOf = user => new()
    {
        Id = user.Id,
        Name = user.FullName ?? user.Email,
        RoleLabelKey = user.RoleEntity == null ? null : user.RoleEntity.LabelKey,
        RoleName = user.RoleEntity == null ? null : user.RoleEntity.Name,
        DepartmentId = user.DepartmentRoleGroupId,
        DepartmentLabelKey = user.Department == null ? null : user.Department.LabelKey,
    };

    public const string ManageAllPermission = "approval.delegations.manage-all";
    public const string CreatedTemplate = "approval-delegation.created";
    public const string RevokedTemplate = "approval-delegation.revoked";

    /// <summary>The newest delegations the list returns; <see cref="ApprovalDelegationListResponse.HasMore"/> says when more exist.</summary>
    public const int ListLimit = 500;

    private const string LockResource = "approval-delegations";

    public async Task<T> DecideAsync<T>(int callerUserId, string source, int recordKey, string action,
        Func<int, Task<T>> decide, CancellationToken ct = default)
    {
        var onBehalf = await FindAsync(callerUserId, source, recordKey, ct);
        if (onBehalf is null) return await decide(callerUserId);

        var revocation = source is PendingApprovalSources.HrRequest or PendingApprovalSources.RfqSelection
                or PendingApprovalSources.QsBatch or PendingApprovalSources.CmPreparationChange
                or PendingApprovalSources.HseFine
            ? db.Entry(await db.ApprovalDelegations.SingleAsync(item => item.Id == onBehalf.Delegation.Id, ct))
                .Property(item => item.RevokedAt)
            : null;
        if (revocation?.CurrentValue is not null) return await decide(callerUserId);
        // Update the unchanged value with the decision so a concurrent revocation fails the same save.
        if (revocation is not null) revocation.IsModified = true;

        var item = onBehalf.Entry.Item;
        var use = new ApprovalDelegationUse
        {
            ApprovalDelegationId = onBehalf.Delegation.Id,
            Source = source,
            RecordId = recordKey,
            Action = action,
            DecidedAt = DateTime.UtcNow,
            RecordCode = Clip(item.Code, 100),
            RecordTitle = Clip(item.Title, 300),
            LinkUrl = Clip(onBehalf.Entry.OnBehalfLinkUrl ?? item.LinkUrl, 300),
        };
        // Added before the decision so the decision's own save stores it, in the same transaction.
        db.ApprovalDelegationUses.Add(use);
        T result;
        try
        {
            result = await decide(onBehalf.Delegation.DelegatorUserId);
        }
        catch
        {
            Forget(use);
            if (revocation is not null) revocation.IsModified = false;
            throw;
        }

        if (result is null)
        {
            Forget(use);
            if (revocation is not null) revocation.IsModified = false;
            return result;
        }
        if (db.Entry(use).State == EntityState.Added)
        {
            // Every decide path saves through the change tracker today; one that does not must still leave the record.
            logger.LogWarning("Decision {Source} {RecordId} did not save its on-behalf record; saving it now", source, recordKey);
            await db.SaveChangesAsync(ct);
        }
        audit.Log(new AuditEvent
        {
            Action = "approval-delegation.decide",
            ResourceType = source,
            ResourceId = recordKey.ToString(CultureInfo.InvariantCulture),
            Message = $"User #{callerUserId} decided {source} #{recordKey} ({action}) on behalf of user #{onBehalf.Delegation.DelegatorUserId}.",
            Metadata = new { delegationId = onBehalf.Delegation.Id, delegateUserId = callerUserId, delegatorUserId = onBehalf.Delegation.DelegatorUserId, action },
        });
        return result;
    }

    /// <summary>A decision that failed or found nothing leaves no on-behalf record.</summary>
    private void Forget(ApprovalDelegationUse use)
    {
        var entry = db.Entry(use);
        if (entry.State == EntityState.Added)
        {
            entry.State = EntityState.Detached;
            return;
        }
        // Saved by a save inside the failed decision. Each decide path saves the decision last, in one
        // transaction with this record, so a rollback removed both; only a path that saves and then fails
        // without a transaction would leave it.
        logger.LogWarning("On-behalf record {UseId} was saved by a decision that then failed ({Source} {RecordId}); check it",
            use.Id, use.Source, use.RecordId);
        entry.State = EntityState.Detached;
    }

    /// <summary>
    /// The delegation through which the caller decides the record, or null when they decide it themselves
    /// or cannot decide it. A delegate who is one of the record's authors cannot decide it either.
    /// </summary>
    private async Task<PendingApprovalService.OnBehalfEntry?> FindAsync(int callerUserId, string source, int recordKey, CancellationToken ct)
    {
        if (!ApprovalDelegationRules.DelegableSources.Contains(source)) return null;
        return (await pending.OnBehalfAsync(callerUserId, [source], null, ct))
            .FirstOrDefault(item => item.Entry.Key == recordKey);
    }

    public async Task<IReadOnlyList<ApprovalDelegationOnBehalfResponse>> OnBehalfAsync(int callerUserId, CancellationToken ct = default) =>
        (await pending.OnBehalfAsync(callerUserId, null, null, ct))
            .Select(item => new ApprovalDelegationOnBehalfResponse
            {
                Source = item.Entry.Item.Source,
                RecordId = item.Entry.Key,
                DelegatorUserId = item.Delegation.DelegatorUserId,
                DelegatorName = item.Delegation.DelegatorName,
            })
            .ToList();

    public async Task<IReadOnlyList<ApprovalDelegationRecordUseResponse>> UsesAsync(int callerUserId, string source, int recordKey,
        CancellationToken ct = default)
    {
        if (ApprovalDelegationRules.ViewPermissionOf(source) is not { } viewPermission) return [];
        if (source == PendingApprovalSources.HrRequest && !await hrRequests.CanViewAsync(recordKey, callerUserId, ct))
            return [];
        if (source is PendingApprovalSources.RfqSelection or PendingApprovalSources.CmPreparationChange)
        {
            var projectId = source == PendingApprovalSources.RfqSelection
                ? await db.Rfqs.AsNoTracking().Where(x => x.Id == recordKey)
                    .Select(x => (int?)x.OperationalProjectId).SingleOrDefaultAsync(ct)
                : await db.ConstructionPreparationChanges.AsNoTracking().Where(x => x.Id == recordKey)
                    .Select(x => (int?)x.OperationalProjectId).SingleOrDefaultAsync(ct);
            if (projectId is null || !await permissions.HasAsync(callerUserId, viewPermission, ct) ||
                !await new ProjectAccessService(db, permissions)
                    .CanViewOperationalProjectAsync(callerUserId, projectId.Value, ct))
                return [];
        }
        if (source == PendingApprovalSources.HseFine && !(await VisibleFineIdsAsync(callerUserId, [recordKey], ct)).Contains(recordKey))
            return [];
        if (source == PendingApprovalSources.QsBatch && !(await VisibleQsHistoryIdsAsync(callerUserId, [recordKey], ct)).Contains(recordKey))
            return [];
        var uses = await db.ApprovalDelegationUses.AsNoTracking()
            .Where(use => use.Source == source && use.RecordId == recordKey)
            .OrderBy(use => use.Id)
            .Select(use => new
            {
                use.ApprovalDelegation.DelegateUserId,
                use.ApprovalDelegation.DelegatorUserId,
                Response = new ApprovalDelegationRecordUseResponse
                {
                    Action = use.Action,
                    DecidedAt = use.DecidedAt,
                    DelegateName = use.ApprovalDelegation.DelegateUser.FullName ?? use.ApprovalDelegation.DelegateUser.Email,
                    DelegatorName = use.ApprovalDelegation.DelegatorUser.FullName ?? use.ApprovalDelegation.DelegatorUser.Email,
                },
            })
            .ToListAsync(ct);
        if (uses.Count == 0) return [];
        // HR and QS history use the same scope as the record. Other sources also show participants their own uses.
        var seesRecord = source switch
        {
            PendingApprovalSources.HrRequest or PendingApprovalSources.QsBatch => true,
            PendingApprovalSources.Complaint => await complaints.CanViewAsync(callerUserId, recordKey, ct),
            _ => await permissions.HasAsync(callerUserId, viewPermission, ct),
        };
        return uses.Where(use => seesRecord || use.DelegateUserId == callerUserId || use.DelegatorUserId == callerUserId)
            .Select(use => use.Response).ToList();
    }

    public async Task<ApprovalDelegationListResponse> ListAsync(int callerUserId, CancellationToken ct = default)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        var manageAll = await IsAdministratorAsync(callerUserId, ct);
        var query = db.ApprovalDelegations.AsNoTracking();
        if (!manageAll)
            query = query.Where(item => item.DelegatorUserId == callerUserId || item.DelegateUserId == callerUserId);
        var rows = await Project(query.OrderByDescending(item => item.StartDate).ThenByDescending(item => item.Id))
            .Take(ListLimit + 1).ToListAsync(ct);
        var hasMore = rows.Count > ListLimit;
        if (hasMore) rows.RemoveAt(ListLimit);
        foreach (var row in rows) Finish(row, callerUserId, manageAll, today);
        await ScopeConstructionHistoryAsync(callerUserId, rows, ct);
        return new ApprovalDelegationListResponse
        {
            Today = today,
            CanManageAll = manageAll,
            Sources = ApprovalDelegationRules.DelegableSources.ToList(),
            Items = rows,
            HasMore = hasMore,
        };
    }

    public async Task<IReadOnlyList<ApprovalDelegationPersonResponse>> CandidatesAsync(
        int callerUserId, int? delegatorUserId, CancellationToken ct = default)
    {
        var delegatorId = await DelegatorIdAsync(callerUserId, delegatorUserId, ct);
        var active = await db.Users.AsNoTracking()
            .Where(user => user.IsActive && user.Id != delegatorId && user.RoleEntityId != null)
            .Select(user => user.Id).ToListAsync(ct);
        var approvers = await ApprovalDelegationRules.HoldersOfSameRightsAsync(db, permissions, delegatorId, active, ct);
        // A complaint handler may have no approval right at all; other handlers can still stand in for the tickets.
        var handlers = new HashSet<int>();
        if (await permissions.HasAsync(delegatorId, ProjectComplaintService.HandlePermission, ct))
            handlers.UnionWith(await permissions.FilterByRolePermissionsAsync(active, [ProjectComplaintService.HandlePermission], ct));
        var holders = approvers.Union(handlers).ToHashSet();
        var people = await db.Users.AsNoTracking()
            .Where(user => holders.Contains(user.Id))
            .OrderBy(user => user.FullName ?? user.Email)
            .Select(PersonOf)
            .ToListAsync(ct);
        foreach (var person in people)
        {
            person.CanApprove = approvers.Contains(person.Id);
            person.CanHandleComplaints = handlers.Contains(person.Id);
        }
        return people;
    }

    public async Task<IReadOnlyList<ApprovalDelegationPersonResponse>> DelegatorsAsync(int callerUserId, CancellationToken ct = default)
    {
        if (!await IsAdministratorAsync(callerUserId, ct)) throw NotAdministrator();
        var people = await db.Users.AsNoTracking()
            .Where(user => user.IsActive && user.RoleEntityId != null && !user.RoleEntity!.IsSystem)
            .OrderBy(user => user.FullName ?? user.Email)
            .Select(PersonOf)
            .ToListAsync(ct);
        // The form offers the complaint scope only for a delegator who handles complaints.
        var handlers = await permissions.FilterByRolePermissionsAsync(
            people.Select(person => person.Id).ToList(), [ProjectComplaintService.HandlePermission], ct);
        foreach (var person in people) person.CanHandleComplaints = handlers.Contains(person.Id);
        return people;
    }

    public async Task<ApprovalDelegationResponse> CreateAsync(int callerUserId, CreateApprovalDelegationRequest request, CancellationToken ct = default)
    {
        var delegatorId = await DelegatorIdAsync(callerUserId, request.DelegatorUserId, ct);
        var people = await db.Users.AsNoTracking()
            .Where(user => user.Id == delegatorId || user.Id == request.DelegateUserId)
            .Select(user => new { user.Id, user.IsActive, Name = user.FullName ?? user.Email })
            .ToListAsync(ct);
        var delegator = people.SingleOrDefault(user => user.Id == delegatorId);
        var delegate_ = people.SingleOrDefault(user => user.Id == request.DelegateUserId);
        if (delegator is null || !delegator.IsActive)
            throw new ApprovalDelegationException("DELEGATION_DELEGATOR_INVALID", "Người ủy quyền không tồn tại hoặc đã bị khóa.");
        if (delegate_ is null || !delegate_.IsActive || delegate_.Id == delegator.Id)
            throw new ApprovalDelegationException("DELEGATION_DELEGATE_INVALID",
                "Người nhận ủy quyền phải là một người khác đang hoạt động.");

        var today = await DisplaySettings.TodayAsync(db, ct);
        if (request.StartDate < today)
            throw new ApprovalDelegationException("DELEGATION_START_IN_PAST", "Ngày bắt đầu không được trước hôm nay.");
        if (request.EndDate < request.StartDate)
            throw new ApprovalDelegationException("DELEGATION_END_BEFORE_START", "Ngày kết thúc không được trước ngày bắt đầu.");

        var requested = request.Sources.Select(source => source.Trim()).Where(source => source.Length > 0).Distinct().ToList();
        if (requested.Any(source => !ApprovalDelegationRules.DelegableSources.Contains(source)))
            throw new ApprovalDelegationException("DELEGATION_SCOPE_INVALID", "Phạm vi ủy quyền có loại phiếu không hỗ trợ.");
        var handlesComplaints = requested.Contains(PendingApprovalSources.Complaint);
        if (handlesComplaints
            && !await permissions.HasAsync(delegator.Id, ProjectComplaintService.HandlePermission, ct))
            throw new ApprovalDelegationException("DELEGATION_DELEGATOR_NOT_HANDLER",
                "Người ủy quyền phải có quyền Xử lý phiếu khiếu nại.");
        // A delegation for complaint handling alone asks for no approval right.
        if ((!handlesComplaints || requested.Count > 1)
            && !(await ApprovalDelegationRules.HoldersOfSameRightsAsync(db, permissions, delegator.Id, [delegate_.Id], ct)).Contains(delegate_.Id))
            throw new ApprovalDelegationException("DELEGATION_PERMISSION_MISMATCH",
                "Người nhận ủy quyền phải có đủ các quyền duyệt của người ủy quyền.");
        if (handlesComplaints
            && !await permissions.HasAsync(delegate_.Id, ProjectComplaintService.HandlePermission, ct))
            throw new ApprovalDelegationException("DELEGATION_HANDLE_PERMISSION_MISSING",
                "Người nhận xử lý thay khiếu nại, bảo hành phải có quyền Xử lý phiếu khiếu nại.");
        var sources = requested.Count == 0 || requested.ToHashSet().SetEquals(ApprovalDelegationRules.ApprovalSources)
            ? null
            : string.Join(',', ApprovalDelegationRules.DelegableSources.Where(requested.Contains));

        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason))
            throw new ApprovalDelegationException("DELEGATION_REASON_REQUIRED", "Hãy ghi lý do ủy quyền, ví dụ: Nghỉ phép.");

        // The overlap and chain checks read other delegations; one lock keeps two creates from both passing them.
        await using var transaction = await LockAsync(ct);
        var overlapping = await db.ApprovalDelegations.AsNoTracking()
            .Where(item => item.RevokedAt == null && item.StartDate <= request.EndDate && item.EndDate >= request.StartDate
                && (item.DelegatorUserId == delegatorId || item.DelegatorUserId == delegate_.Id || item.DelegateUserId == delegatorId))
            .Select(item => new { item.DelegatorUserId, item.DelegateUserId, item.Sources })
            .ToListAsync(ct);
        // Two delegations of one person for one kind of approval on one day would leave two deciders for a record.
        if (overlapping.Any(item => item.DelegatorUserId == delegatorId && ApprovalDelegationRules.ScopesOverlap(item.Sources, sources)))
            throw new ApprovalDelegationException("DELEGATION_OVERLAP",
                "Người này đã có ủy quyền khác trùng thời gian và loại phiếu. Hãy thu hồi ủy quyền cũ hoặc chọn ngày khác.");
        // No chains for the same kind of approval: the delegate is not handing it on, and the delegator is not deciding it for someone else.
        if (overlapping.Any(item => (item.DelegatorUserId == delegate_.Id || item.DelegateUserId == delegatorId)
                && ApprovalDelegationRules.ScopesOverlap(item.Sources, sources)))
            throw new ApprovalDelegationException("DELEGATION_REDELEGATION",
                "Không ủy quyền tiếp: người nhận đang ủy quyền cho người khác, hoặc người ủy quyền đang duyệt thay người khác, cùng loại phiếu trong khoảng ngày này.");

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
        if (transaction is not null) await transaction.CommitAsync(ct);
        audit.Log(new AuditEvent
        {
            Action = "approval-delegation.create",
            ResourceType = "ApprovalDelegation",
            ResourceId = entity.Id.ToString(CultureInfo.InvariantCulture),
            Message = $"User #{delegatorId} delegated approvals to user #{delegate_.Id} from {entity.StartDate:yyyy-MM-dd} to {entity.EndDate:yyyy-MM-dd}.",
            Metadata = new { createdByUserId = callerUserId, sources },
        });
        await NotifyDelegateAsync(entity, delegator.Name, CreatedTemplate, ct);
        return await GetAsync(entity.Id, callerUserId, today, ct);
    }

    public async Task<ApprovalDelegationResponse?> RevokeAsync(int callerUserId, int id, CancellationToken ct = default)
    {
        var manageAll = await IsAdministratorAsync(callerUserId, ct);
        var today = await DisplaySettings.TodayAsync(db, ct);
        // The same lock as create, so two people revoking at once revoke it once.
        await using var transaction = await LockAsync(ct);
        var entity = await db.ApprovalDelegations.Include(item => item.DelegatorUser)
            .SingleOrDefaultAsync(item => item.Id == id, ct);
        if (entity is null) return null;
        if (entity.DelegatorUserId != callerUserId && !manageAll)
        {
            if (entity.DelegateUserId != callerUserId) return null;
            throw new ApprovalDelegationException("DELEGATION_NOT_ALLOWED",
                "Chỉ người ủy quyền hoặc quản trị viên được thu hồi ủy quyền.", forbidden: true);
        }
        if (entity.RevokedAt is not null || entity.EndDate < today)
            throw new ApprovalDelegationException("DELEGATION_NOT_REVOCABLE", "Ủy quyền này đã thu hồi hoặc đã hết hạn.");
        entity.RevokedAt = DateTime.UtcNow;
        entity.RevokedByUserId = callerUserId;
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        audit.Log(new AuditEvent
        {
            Action = "approval-delegation.revoke",
            ResourceType = "ApprovalDelegation",
            ResourceId = entity.Id.ToString(CultureInfo.InvariantCulture),
            Message = $"User #{callerUserId} revoked approval delegation #{entity.Id}.",
        });
        await NotifyDelegateAsync(entity, entity.DelegatorUser.FullName ?? entity.DelegatorUser.Email, RevokedTemplate, ct);
        return await GetAsync(entity.Id, callerUserId, today, ct);
    }

    /// <summary>
    /// One application lock for every change of delegations, held until the transaction ends. Changes are
    /// rare, and the overlap and chain rules span several people, so a finer lock would not help.
    /// </summary>
    private async Task<IDbContextTransaction?> LockAsync(CancellationToken ct)
    {
        if (!db.Database.IsRelational()) return null;
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            if (db.Database.IsSqlServer())
            {
                var result = new SqlParameter("@lockResult", SqlDbType.Int) { Direction = ParameterDirection.Output };
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    EXEC {result} = sys.sp_getapplock
                        @Resource = {LockResource}, @LockMode = 'Exclusive',
                        @LockOwner = 'Transaction', @LockTimeout = 15000;
                    """, ct);
                if ((int)result.Value < 0)
                    throw new ApprovalDelegationException("DELEGATION_BUSY",
                        "Đang có người khác thay đổi ủy quyền. Hãy thử lại sau ít giây.");
            }
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    /// <summary>The caller themselves, or the named person when the caller is an administrator.</summary>
    private async Task<int> DelegatorIdAsync(int callerUserId, int? delegatorUserId, CancellationToken ct)
    {
        if (delegatorUserId is null || delegatorUserId == callerUserId) return callerUserId;
        if (!await IsAdministratorAsync(callerUserId, ct)) throw NotAdministrator();
        return delegatorUserId.Value;
    }

    /// <summary>Holders of <see cref="ManageAllPermission"/> manage everyone's delegations (Bộ quy trình NICON: thu hồi bởi người ủy quyền hoặc quản trị).</summary>
    private Task<bool> IsAdministratorAsync(int userId, CancellationToken ct) =>
        permissions.HasAsync(userId, ManageAllPermission, ct);

    private static ApprovalDelegationException NotAdministrator() => new("DELEGATION_NOT_ALLOWED",
        "Chỉ người được cấp quyền quản lý ủy quyền của mọi người mới tạo được ủy quyền cho người khác.", forbidden: true);

    private async Task<ApprovalDelegationResponse> GetAsync(int id, int callerUserId, DateOnly today, CancellationToken ct)
    {
        var row = await Project(db.ApprovalDelegations.AsNoTracking().Where(item => item.Id == id)).SingleAsync(ct);
        Finish(row, callerUserId, await IsAdministratorAsync(callerUserId, ct), today);
        await ScopeConstructionHistoryAsync(callerUserId, [row], ct);
        return row;
    }

    private async Task ScopeConstructionHistoryAsync(int callerUserId, List<ApprovalDelegationResponse> rows, CancellationToken ct)
    {
        var fineIds = rows.SelectMany(row => row.Uses).Where(use => use.Source == PendingApprovalSources.HseFine)
            .Select(use => use.RecordId).Distinct().ToList();
        var fines = await VisibleFineIdsAsync(callerUserId, fineIds, ct);
        foreach (var row in rows)
            row.Uses.RemoveAll(use => use.Source == PendingApprovalSources.HseFine && !fines.Contains(use.RecordId));
        var ids = rows.SelectMany(row => row.Uses).Where(use => use.Source == PendingApprovalSources.QsBatch)
            .Select(use => use.RecordId).Distinct().ToList();
        var visible = await VisibleQsHistoryIdsAsync(callerUserId, ids, ct);
        foreach (var row in rows)
            row.Uses.RemoveAll(use => use.Source == PendingApprovalSources.QsBatch && !visible.Contains(use.RecordId));
    }

    private async Task<HashSet<int>> VisibleFineIdsAsync(int userId, List<int> ids, CancellationToken ct)
    {
        var visible = new HashSet<int>();
        if (ids.Count == 0 || !HseFineService.CanRead(await permissions.GetForUserAsync(userId, ct))) return visible;
        var fines = await db.HseFines.Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, x.HseViolation.OperationalProjectId }).ToListAsync(ct);
        foreach (var fine in fines)
            if (await projectAccess.CanViewOperationalProjectAsync(userId, fine.OperationalProjectId, ct))
                visible.Add(fine.Id);
        return visible;
    }

    private async Task<HashSet<int>> VisibleQsHistoryIdsAsync(int callerUserId, List<int> ids, CancellationToken ct)
    {
        var visible = new HashSet<int>();
        if (ids.Count == 0 || !await permissions.HasAsync(callerUserId, "construction.qs.view", ct)) return visible;
        var batches = await db.ConstructionQsBatches.AsNoTracking().Where(batch => ids.Contains(batch.Id))
            .Select(batch => new { batch.Id, batch.OperationalProjectId }).ToListAsync(ct);
        foreach (var batch in batches)
        {
            if (await projectAccess.CanViewQsBatchAsync(callerUserId, batch.OperationalProjectId, batch.Id, ct))
                visible.Add(batch.Id);
        }
        return visible;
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
                RecordCode = use.RecordCode,
                RecordTitle = use.RecordTitle,
                LinkUrl = use.LinkUrl,
                Action = use.Action,
                DecidedAt = use.DecidedAt,
            }).ToList(),
        });

    private static void Finish(ApprovalDelegationResponse row, int callerUserId, bool manageAll, DateOnly today)
    {
        // The projection carries the stored comma list as one item; split it here, outside SQL.
        row.Sources = row.Sources.SelectMany(value => value.Split(',', StringSplitOptions.RemoveEmptyEntries)).ToList();
        row.Status = ApprovalDelegationRules.StatusOf(row.StartDate, row.EndDate, row.RevokedAt, today);
        row.CanRevoke = row.Status is ApprovalDelegationStatuses.Upcoming or ApprovalDelegationStatuses.Active
            && (row.DelegatorUserId == callerUserId || manageAll);
    }

    private static string? Clip(string? value, int length) =>
        string.IsNullOrEmpty(value) ? null : value.Length <= length ? value : value[..length];

    private async Task NotifyDelegateAsync(ApprovalDelegation entity, string delegatorName, string template, CancellationToken ct)
    {
        var sources = ApprovalDelegationRules.Split(entity.Sources);
        var link = "/admin/approval-delegations";
        if (sources.Contains(PendingApprovalSources.Complaint))
        {
            var prefix = sources.Count == 1 ? "complaint-delegation" : "mixed-delegation";
            template = template == CreatedTemplate ? $"{prefix}.created" : $"{prefix}.revoked";
            link = "/admin/complaints";
        }
        try
        {
            await notifications.NotifyFromTemplateAsync(entity.DelegateUserId, template, new Dictionary<string, string>
            {
                ["delegatorName"] = delegatorName,
                ["startDate"] = entity.StartDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                ["endDate"] = entity.EndDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            }, "ApprovalDelegation", entity.Id, link);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Approval delegation notification {Template} failed for delegation {DelegationId}",
                template, entity.Id);
        }
    }
}
