using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

public enum UserServiceError
{
    DuplicatePhoneNumber,
    DuplicateEmail,
    InvalidRole,
    SelfActionNotAllowed,
    LastSuperAdmin,
    TooManySuperAdmins,
    DepartmentRequired,
    DeletionConfirmationMismatch,
    DeletionPlanChanged,
    DeletionBlocked,
    EmailDomainNotAllowed,
}

public class UserServiceException(UserServiceError error, string message) : InvalidOperationException(message)
{
    public UserServiceError Error { get; } = error;
}

public class UserService(AppDbContext db, PasswordService passwordService, INotificationService notifications, RefreshTokenService refreshTokenService,
    CompanyEmailRule companyEmail)
{
    /// <summary>NICON N-05 (Góp ý v2): at most two active Super Admin accounts, used only for setup.</summary>
    public const int MaxActiveSuperAdmins = 2;
    private const int DefaultTake = 20;
    private const int MaxTake = 100;

    public async Task<UserListResponse> GetListAsync(int skip, int take, string? search, string? role, int? departmentId = null)
    {
        skip = Math.Max(0, skip);
        take = take <= 0 ? DefaultTake : Math.Min(take, MaxTake);

        var query = db.Users.AsNoTracking();
        if (departmentId.HasValue)
            query = departmentId == 0
                ? query.Where(user => user.Department == null || !user.Department.IsActive)
                : query.Where(user => user.Department != null &&
                    user.Department.IsActive && user.DepartmentRoleGroupId == departmentId);

        if (!string.IsNullOrWhiteSpace(role))
        {
            var trimmed = role.Trim();
            var roleId = await db.Roles.AsNoTracking()
                .Where(r => r.Code == trimmed)
                .Select(r => (int?)r.Id)
                .FirstOrDefaultAsync();
            var hasLegacyEnum = UserRoleCodeMapper.TryFromCode(trimmed, out var legacyEnum);

            query = (roleId, hasLegacyEnum) switch
            {
                // System role: match users by RBAC FK OR legacy enum (covers users
                // not yet backfilled by RbacSeeder).
                (int rid, true) => query.Where(u => u.RoleEntityId == rid || (u.RoleEntityId == null && u.Role == legacyEnum)),
                // Custom role: must match by RBAC FK exactly.
                (int rid, false) => query.Where(u => u.RoleEntityId == rid),
                // RBAC row missing but code is a known system enum (in-memory/test path).
                (null, true) => query.Where(u => u.Role == legacyEnum),
                // Unknown code -> zero matches.
                (null, false) => query.Where(u => false),
            };
        }

        var normalizedSearch = search?.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(normalizedSearch))
        {
            query = query.Where(u =>
                u.PhoneNumber.ToLower().Contains(normalizedSearch) ||
                (u.FullName != null && u.FullName.ToLower().Contains(normalizedSearch)) ||
                (u.Email != null && u.Email.ToLower().Contains(normalizedSearch)));
        }

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(u => u.Id)
            .Skip(skip)
            .Take(take)
            .Select(u => new UserListItemResponse
            {
                Id = u.Id,
                PhoneNumber = u.PhoneNumber,
                FullName = u.FullName,
                Email = u.Email,
                Role = u.RoleEntity != null ? u.RoleEntity.Code : u.Role.ToString(),
                RoleId = u.RoleEntityId,
                RoleName = u.RoleEntity != null ? u.RoleEntity.Name : null,
                RoleLabelKey = u.RoleEntity != null ? u.RoleEntity.LabelKey : null,
                DepartmentId = u.Department != null && u.Department.IsActive ? u.DepartmentRoleGroupId : null,
                DepartmentLabelKey = u.Department != null && u.Department.IsActive ? u.Department.LabelKey : null,
                IsActive = u.IsActive,
                TwoFactorEnabled = u.TotpSecret != null,
                TwoFactorRequired = u.TwoFactorRequiredByAdmin == true,
                TwoFactorFollowsRole = u.TwoFactorRequiredByAdmin == null,
                AvatarUrl = u.AvatarUrl,
            })
            .ToListAsync();
        await MarkRoleRequirementAsync(items);

        return new UserListResponse { Items = items, Total = total };
    }

    /// <summary>
    /// Staff accounts for people pickers, one page at a time, optionally of one role.
    /// People who have left stay listed with <c>IsActive = false</c> so a picker can still
    /// name whoever was assigned before; each write path refuses assigning them anew.
    /// Website accounts (role USER) are not staff and are left out.
    /// </summary>
    public async Task<UserDirectoryResponse> GetDirectoryAsync(
        int skip, int take, string? role, CancellationToken ct = default)
    {
        skip = Math.Max(0, skip);
        take = take <= 0 ? DefaultTake : Math.Min(take, MaxTake);
        var websiteRole = SystemRoleCodes.User;
        var query = db.Users.AsNoTracking().Where(user => user.RoleEntity != null
            ? user.RoleEntity.Code != websiteRole
            : user.Role != UserRole.USER);
        if (!string.IsNullOrWhiteSpace(role))
        {
            var code = role.Trim();
            query = query.Where(user => user.RoleEntity != null && user.RoleEntity.Code == code);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(user => user.FullName ?? user.Email)
            .ThenBy(user => user.Id)
            .Skip(skip)
            .Take(take)
            .Select(user => new UserDirectoryItemResponse
            {
                Id = user.Id,
                FullName = user.FullName,
                Email = user.Email,
                Role = user.RoleEntity != null ? user.RoleEntity.Code : user.Role.ToString(),
                RoleId = user.RoleEntityId,
                RoleName = user.RoleEntity != null ? user.RoleEntity.Name : null,
                RoleLabelKey = user.RoleEntity != null ? user.RoleEntity.LabelKey : null,
                DepartmentId = user.Department != null && user.Department.IsActive ? user.DepartmentRoleGroupId : null,
                DepartmentLabelKey = user.Department != null && user.Department.IsActive ? user.Department.LabelKey : null,
                IsActive = user.IsActive,
            })
            .ToListAsync(ct);
        return new UserDirectoryResponse { Items = items, Total = total };
    }

    public async Task<UserDetailResponse?> GetByIdAsync(int id)
    {
        var user = await db.Users
            .AsNoTracking()
            .Include(u => u.RoleEntity).Include(u => u.Department)
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.Id == id);

        return user == null ? null : await DetailAsync(user);
    }

    public async Task<UserDetailResponse> CreateAsync(CreateUserRequest req)
    {
        var phoneNumber = req.PhoneNumber.Trim();
        if (await db.Users.AsNoTracking().AnyAsync(u => u.PhoneNumber == phoneNumber))
        {
            throw new UserServiceException(
                UserServiceError.DuplicatePhoneNumber,
                "Phone number already registered.");
        }

        var email = EmailUniqueness.Normalize(req.Email);
        if (string.IsNullOrEmpty(email))
        {
            throw new UserServiceException(
                UserServiceError.DuplicateEmail,
                "Email is required.");
        }

        await companyEmail.EnsureAllowedAsync(email);
        if (await EmailUniqueness.IsTakenAsync(db, email))
        {
            throw new UserServiceException(
                UserServiceError.DuplicateEmail,
                "Email already registered.");
        }

        var resolved = await ResolveRoleAsync(req.Role);
        if (resolved.RoleEntity?.Code == SystemRoleCodes.SuperAdmin || resolved.MirrorEnum == UserRole.SUPER_ADMIN)
            await EnsureSuperAdminSeatAsync(excludeUserId: null, resolved.RoleEntity?.Id);
        var headedDepartment = await HeadedDepartmentAsync(resolved.RoleEntity, req.DepartmentId);

        var user = new ApplicationUser
        {
            PhoneNumber = phoneNumber,
            FullName = req.FullName.Trim(),
            Email = email,
            Role = resolved.MirrorEnum,
            RoleEntityId = resolved.RoleEntity?.Id,
            DepartmentRoleGroupId = headedDepartment,
            IsActive = true,
        };
        user.PasswordHash = passwordService.Hash(user, req.Password);

        db.Users.Add(user);
        await db.SaveChangesAsync();

        // Attach the resolved entity so MapDetail can read RoleEntity.Code/.Name
        // without a re-query. EF tracker will accept this since RoleEntityId was
        // just persisted to the matching row.
        if (resolved.RoleEntity != null)
        {
            user.RoleEntity = resolved.RoleEntity;
        }
        if (headedDepartment.HasValue) await db.Entry(user).Reference(u => u.Department).LoadAsync();

        try
        {
            await notifications.CreateForAdminsAsync(
                "User",
                $"Người dùng mới được tạo: {user.FullName ?? user.PhoneNumber}",
                null,
                "/admin/users");
        }
        catch { /* best-effort — do not fail the create */ }

        return await DetailAsync(user);
    }

    public async Task<UserDetailResponse?> UpdateAsync(int id, UpdateUserRequest req, int currentUserId)
    {
        await using var transaction = await BeginAccountChangeAsync();
        var user = await db.Users
            .Include(u => u.RoleEntity).Include(u => u.Department)
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.Id == id);
        if (user == null)
        {
            return null;
        }

        var nextRoleEntity = user.RoleEntity;
        var nextRoleEntityId = user.RoleEntityId;
        var nextMirrorEnum = user.Role;

        if (!string.IsNullOrWhiteSpace(req.Role))
        {
            var resolved = await ResolveRoleAsync(req.Role);
            nextRoleEntity = resolved.RoleEntity;
            nextRoleEntityId = resolved.RoleEntity?.Id;
            nextMirrorEnum = resolved.MirrorEnum;
        }

        var nextIsActive = req.IsActive ?? user.IsActive;

        await EnsureRoleAndStatusChangeAllowedAsync(
            user, currentUserId, nextRoleEntityId, nextMirrorEnum, nextIsActive);
        // A department head keeps the department unless a new one is chosen. Someone moving into
        // the role must have one chosen: their old department does not make them its head.
        var headedDepartment = nextRoleEntity is { GrantsByDepartment: true }
            ? await HeadedDepartmentAsync(nextRoleEntity,
                req.DepartmentId ?? (user.RoleEntityId == nextRoleEntity.Id ? user.DepartmentRoleGroupId : null))
            : null;

        if (req.FullName != null)
        {
            user.FullName = req.FullName.Trim();
        }

        if (req.Email != null)
        {
            var email = EmailUniqueness.Normalize(req.Email);
            if (string.IsNullOrEmpty(email))
            {
                throw new UserServiceException(
                    UserServiceError.DuplicateEmail,
                    "Email is required.");
            }

            if (!email.Equals(user.Email, StringComparison.OrdinalIgnoreCase))
                await companyEmail.EnsureAllowedAsync(email);

            if (!email.Equals(user.Email, StringComparison.Ordinal) &&
                await EmailUniqueness.IsTakenAsync(db, email, excludeUserId: user.Id))
            {
                throw new UserServiceException(
                    UserServiceError.DuplicateEmail,
                    "Email already registered.");
            }

            user.Email = email;
        }

        // Detect if role changed to revoke tokens after save
        var roleChanged = user.Role != nextMirrorEnum || user.RoleEntityId != nextRoleEntityId;
        var wasActive = user.IsActive;

        roleChanged |= headedDepartment.HasValue && headedDepartment != user.DepartmentRoleGroupId;
        user.Role = nextMirrorEnum;
        user.RoleEntityId = nextRoleEntityId;
        user.RoleEntity = nextRoleEntity;
        user.IsActive = nextIsActive;
        if (headedDepartment.HasValue)
        {
            user.DepartmentRoleGroupId = headedDepartment;
            // Point the navigation at the same department: a null navigation would clear the id on save.
            user.Department = await db.RoleGroups.FindAsync(headedDepartment.Value);
            // The role has no role group; mark the department as set so the save keeps it.
            db.Entry(user).Property(u => u.DepartmentRoleGroupId).IsModified = true;
        }

        await db.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();

        // Revoke all refresh tokens so user must re-login with updated role
        // Also revoke if user was deactivated
        if (roleChanged || (wasActive && !nextIsActive))
        {
            await refreshTokenService.RevokeAllForUserAsync(user.Id);
        }

        return await DetailAsync(user);
    }

    public async Task<UserDetailResponse?> ToggleActiveAsync(int id, int currentUserId)
    {
        await using var transaction = await BeginAccountChangeAsync();
        var user = await db.Users
            .Include(u => u.RoleEntity).Include(u => u.Department)
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.Id == id);
        if (user == null)
        {
            return null;
        }

        var nextIsActive = !user.IsActive;
        await EnsureRoleAndStatusChangeAllowedAsync(
            user, currentUserId, user.RoleEntityId, user.Role, nextIsActive);

        user.IsActive = nextIsActive;
        await db.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();

        // Revoke all refresh tokens when deactivating user
        if (!nextIsActive)
        {
            await refreshTokenService.RevokeAllForUserAsync(user.Id);
        }

        try
        {
            var title = nextIsActive ? "Tài khoản đã được kích hoạt" : "Tài khoản đã bị vô hiệu hóa";
            var body = nextIsActive
                ? "Tài khoản của bạn đã được kích hoạt trở lại."
                : "Tài khoản của bạn đã bị vô hiệu hóa. Liên hệ quản trị viên nếu cần hỗ trợ.";
            await notifications.CreateAsync(user.Id, "User", title, body, null);
        }
        catch { /* best-effort — do not fail the toggle */ }

        return await DetailAsync(user);
    }

    /// <summary>
    /// Locks an account without a person at the keyboard (a leaver after the last working day). Never
    /// unlocks, and keeps the guard on the last Super Admin: false means a person must do it.
    /// </summary>
    public async Task<bool> DeactivateBySystemAsync(int id)
    {
        await using var transaction = await BeginAccountChangeAsync();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (user == null) return false;
        if (!user.IsActive) return true;
        try
        {
            await EnsureRoleAndStatusChangeAllowedAsync(user, currentUserId: 0, user.RoleEntityId, user.Role, nextIsActive: false);
        }
        catch (UserServiceException)
        {
            return false;
        }
        user.IsActive = false;
        await db.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        await refreshTokenService.RevokeAllForUserAsync(user.Id);
        return true;
    }

    public async Task<bool> DeleteAsync(int id, int currentUserId)
    {
        await using var transaction = await BeginAccountChangeAsync();
        var user = await db.Users
            .Include(u => u.RoleEntity)
            .FirstOrDefaultAsync(u => u.Id == id);
        if (user == null)
        {
            return false;
        }

        await EnsureRoleAndStatusChangeAllowedAsync(
            user, currentUserId, user.RoleEntityId, user.Role, nextIsActive: false);

        user.IsActive = false;
        await db.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();

        return true;
    }

    public async Task<DeletionImpactResponse?> GetHardDeleteImpactAsync(
        int id, int currentUserId, CancellationToken ct = default)
    {
        var impact = await DeletionImpactPlanner.ForUserAsync(db, id, ct);
        if (impact is null) return null;
        var user = await db.Users.AsNoTracking().Include(u => u.RoleEntity).SingleAsync(u => u.Id == id, ct);
        try
        {
            await EnsureRoleAndStatusChangeAllowedAsync(
                user, currentUserId, user.RoleEntityId, user.Role, nextIsActive: false);
        }
        catch (UserServiceException protection)
        {
            impact.CanDelete = false;
            impact.Items.Add(new DeletionImpactItemResponse
            {
                Key = "user.protected",
                Action = DeletionImpactActions.Block,
                Count = 1,
                Examples = [protection.Message],
            });
        }
        return impact;
    }

    public async Task<bool> HardDeleteAsync(
        int id, int currentUserId, ConfirmDeletionRequest request, CancellationToken ct = default)
    {
        await using var transaction = await BeginAccountChangeAsync(ct);
        var user = await db.Users
            .Include(u => u.RoleEntity)
            .Include(u => u.RefreshTokens)
            .Include(u => u.Notifications)
            .Include(u => u.Documents)
            .FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user == null)
        {
            return false;
        }

        await EnsureRoleAndStatusChangeAllowedAsync(
            user, currentUserId, user.RoleEntityId, user.Role, nextIsActive: false);

        var impact = (await DeletionImpactPlanner.ForUserAsync(db, id, ct))!;
        if (request.Confirmation != impact.RequiredConfirmation)
            throw new UserServiceException(UserServiceError.DeletionConfirmationMismatch,
                $"Mã xác nhận chưa đúng. Nhập đúng \"{impact.RequiredConfirmation}\".");
        if (!string.Equals(request.PlanToken, impact.PlanToken, StringComparison.Ordinal))
            throw new UserServiceException(UserServiceError.DeletionPlanChanged,
                "Dữ liệu gắn với tài khoản đã đổi. Đóng hộp này và mở lại để xem danh sách mới.");
        if (!impact.CanDelete)
            throw new UserServiceException(UserServiceError.DeletionBlocked,
                "Tài khoản còn dữ liệu gắn tên. Xử lý các mục đang chặn, hoặc vô hiệu hoá tài khoản thay vì xoá.");

        // Remove user-specific data (cascade delete)
        db.RefreshTokens.RemoveRange(user.RefreshTokens);
        db.Notifications.RemoveRange(user.Notifications);
        db.UserDocuments.RemoveRange(user.Documents);
        // Their place in quote approval chains only gave them sight of those quotes.
        db.QuoteChainApprovers.RemoveRange(db.QuoteChainApprovers.Where(item => item.UserId == id));

        // Remove the user
        db.Users.Remove(user);

        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);

        return true;
    }

    public async Task<RoleCatalogResponse> GetRoleCatalogAsync()
    {
        var counts = await db.Users
            .AsNoTracking()
            .GroupBy(u => u.Role)
            .Select(g => new { Role = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Role, x => x.Count);

        var roles = Enum.GetValues<UserRole>()
            .Select(role => new RoleMetadataResponse
            {
                Role = role.ToString(),
                LabelKey = $"adminUsers.roles.{role}.label",
                DescriptionKey = $"adminUsers.roles.{role}.description",
                UserCount = counts.GetValueOrDefault(role, 0),
                IsSystemRole = true,
            })
            .ToList();

        return new RoleCatalogResponse
        {
            Roles = roles,
            PermissionMatrix = BuildPermissionMatrix(),
        };
    }

    // Keep the Super Admin quorum check and account write in the same transaction.
    private async Task<IDbContextTransaction?> BeginAccountChangeAsync(CancellationToken ct = default) =>
        db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

    private async Task EnsureRoleAndStatusChangeAllowedAsync(
        ApplicationUser user,
        int currentUserId,
        int? nextRoleEntityId,
        UserRole nextMirrorEnum,
        bool nextIsActive)
    {
        var isSelf = user.Id == currentUserId;
        var roleChanged = nextRoleEntityId != user.RoleEntityId || nextMirrorEnum != user.Role;
        if (isSelf && (!nextIsActive || roleChanged))
        {
            throw new UserServiceException(
                UserServiceError.SelfActionNotAllowed,
                "You cannot change your own role or deactivate your own account.");
        }

        var superAdminRoleId = await db.Roles.AsNoTracking()
            .Where(r => r.Code == SystemRoleCodes.SuperAdmin)
            .Select(r => (int?)r.Id)
            .FirstOrDefaultAsync();

        var isCurrentlySuperAdmin = IsSuperAdmin(user.RoleEntityId, user.Role, superAdminRoleId);
        var willBeSuperAdmin = IsSuperAdmin(nextRoleEntityId, nextMirrorEnum, superAdminRoleId);

        if (willBeSuperAdmin && nextIsActive && !(isCurrentlySuperAdmin && user.IsActive))
            await EnsureSuperAdminSeatAsync(user.Id, superAdminRoleId);

        if (isCurrentlySuperAdmin && user.IsActive && (!nextIsActive || !willBeSuperAdmin))
        {
            // Count *other* active super admins. Matches either the RBAC FK or the
            // legacy enum fallback so users not yet backfilled by RbacSeeder still
            // count toward the safety quorum.
            var baseQuery = db.Users.AsNoTracking().Where(u => u.Id != user.Id && u.IsActive);
            var otherActiveSuperAdmins = superAdminRoleId.HasValue
                ? baseQuery.Where(u =>
                    u.RoleEntityId == superAdminRoleId.Value ||
                    (u.RoleEntityId == null && u.Role == UserRole.SUPER_ADMIN))
                : baseQuery.Where(u =>
                    u.RoleEntityId == null && u.Role == UserRole.SUPER_ADMIN);
            // A Super Admin the company domain rule blocks cannot sign in, so it does not count.
            var emails = await otherActiveSuperAdmins.Select(u => u.Email).ToListAsync();
            var domain = await companyEmail.GetAsync(CancellationToken.None);

            if (!emails.Any(email => !domain.Restrict || CompanyEmailRule.Matches(email, domain.Domain)))
            {
                throw new UserServiceException(
                    UserServiceError.LastSuperAdmin,
                    "At least one active SUPER_ADMIN account is required.");
            }
        }
    }

    /// <summary>
    /// The department of a department role (Trưởng bộ phận, NICON N-05): required and must be an
    /// active department. Null for any other role, whose department follows its role group.
    /// </summary>
    private async Task<int?> HeadedDepartmentAsync(Role? role, int? departmentId)
    {
        if (role is not { GrantsByDepartment: true }) return null;
        if (departmentId is int id && await db.RoleGroups.AnyAsync(g => g.Id == id && g.IsActive)) return id;
        throw new UserServiceException(
            UserServiceError.DepartmentRequired,
            "departmentId is required for a department head: choose the active department this person leads, for example Procurement.");
    }

    /// <summary>Refuses a change that would make more than <see cref="MaxActiveSuperAdmins"/> active Super Admins.</summary>
    private async Task EnsureSuperAdminSeatAsync(int? excludeUserId, int? superAdminRoleId)
    {
        var active = db.Users.AsNoTracking().Where(u => u.IsActive && u.Id != excludeUserId);
        var count = superAdminRoleId.HasValue
            ? await active.CountAsync(u => u.RoleEntityId == superAdminRoleId.Value ||
                (u.RoleEntityId == null && u.Role == UserRole.SUPER_ADMIN))
            : await active.CountAsync(u => u.RoleEntityId == null && u.Role == UserRole.SUPER_ADMIN);
        if (count >= MaxActiveSuperAdmins)
            throw new UserServiceException(
                UserServiceError.TooManySuperAdmins,
                $"At most {MaxActiveSuperAdmins} active SUPER_ADMIN accounts are allowed. Change the role of another SUPER_ADMIN or lock that account first.");
    }

    private static bool IsSuperAdmin(int? roleEntityId, UserRole mirrorEnum, int? superAdminRoleId)
    {
        // Canonical source is the RBAC FK; fall back to the legacy enum when the
        // user has not been linked to a role row yet (test envs without RBAC seed).
        if (roleEntityId.HasValue && superAdminRoleId.HasValue)
        {
            return roleEntityId.Value == superAdminRoleId.Value;
        }
        return !roleEntityId.HasValue && mirrorEnum == UserRole.SUPER_ADMIN;
    }

    /// <summary>
    /// Resolves a role code (system or custom) against the RBAC <c>roles</c>
    /// table. Returns the matched entity and the legacy enum mirror to keep on
    /// <see cref="ApplicationUser.Role"/>. Custom roles always mirror as
    /// <see cref="UserRole.USER"/> so legacy queries (JWT role claim,
    /// NotificationService admin filter) don't implicitly grant elevated access
    /// to a custom-role user.
    /// </summary>
    private async Task<(Role? RoleEntity, UserRole MirrorEnum)> ResolveRoleAsync(string? roleCode)
    {
        if (string.IsNullOrWhiteSpace(roleCode))
        {
            throw new UserServiceException(UserServiceError.InvalidRole, "Invalid user role.");
        }

        var trimmed = roleCode.Trim();

        // Intentionally tracked (no AsNoTracking): callers assign the returned
        // entity to a tracked User.RoleEntity navigation; an untracked instance
        // with the same key as a previously Included one would cause EF's
        // identity-map conflict on SaveChanges. The Roles table is tiny and
        // looked up by indexed Code, so the tracking cost is negligible.
        var roleEntity = await db.Roles
            .Include(role => role.RoleGroup)
            .FirstOrDefaultAsync(r => r.Code == trimmed && r.IsActive);

        if (roleEntity != null)
        {
            var mirror = UserRoleCodeMapper.TryFromCode(trimmed, out var enumValue)
                ? enumValue
                : UserRole.USER;
            return (roleEntity, mirror);
        }

        // Backward-compatible fallback: in-memory test envs (and any flow before
        // the RBAC seeder has run) can still pass a known system code without a
        // matching Roles row. Persisting only the enum keeps the legacy path
        // working until RbacSeeder.BackfillUserRoleEntityIds runs at next boot.
        if (UserRoleCodeMapper.TryFromCode(trimmed, out var legacyEnum))
        {
            return (null, legacyEnum);
        }

        throw new UserServiceException(UserServiceError.InvalidRole, "Invalid user role.");
    }

    private async Task<UserDetailResponse> DetailAsync(ApplicationUser user)
    {
        var detail = MapDetail(user);
        await MarkRoleRequirementAsync([detail]);
        return detail;
    }

    private async Task MarkRoleRequirementAsync(IReadOnlyCollection<UserListItemResponse> items)
    {
        var byRole = await TwoFactorService.RoleRequiredAccountsAsync(db, items.Select(item => item.Id).ToList());
        foreach (var item in items.Where(item => item.TwoFactorFollowsRole))
            item.TwoFactorRequired = byRole.Contains(item.Id);
    }

    private static UserDetailResponse MapDetail(ApplicationUser user) => new()
    {
        Id = user.Id,
        PhoneNumber = user.PhoneNumber,
        FullName = user.FullName,
        Email = user.Email,
        Role = user.RoleEntity != null ? user.RoleEntity.Code : user.Role.ToString(),
        RoleId = user.RoleEntityId,
        RoleName = user.RoleEntity?.Name,
        RoleLabelKey = user.RoleEntity?.LabelKey,
        DepartmentId = user.Department is { IsActive: true } group ? group.Id : null,
        DepartmentLabelKey = user.Department is { IsActive: true } department ? department.LabelKey : null,
        IsActive = user.IsActive,
        TwoFactorEnabled = user.TotpSecret != null,
        TwoFactorRequired = user.TwoFactorRequiredByAdmin == true,
        TwoFactorFollowsRole = user.TwoFactorRequiredByAdmin == null,
        AvatarUrl = user.AvatarUrl,
        RefreshTokenCount = user.RefreshTokens?.Count ?? 0,
    };

    private static List<PermissionMatrixRowResponse> BuildPermissionMatrix() =>
    [
        Permission("adminUsers.permissions.dashboard", superAdmin: true, admin: true, user: false),
        Permission("adminUsers.permissions.content", superAdmin: true, admin: true, user: false),
        Permission("adminUsers.permissions.recruitment", superAdmin: true, admin: true, user: false),
        Permission("adminUsers.permissions.contacts", superAdmin: true, admin: true, user: false),
        Permission("adminUsers.permissions.settings", superAdmin: true, admin: true, user: false),
        Permission("adminUsers.permissions.users", superAdmin: true, admin: false, user: false),
        Permission("adminUsers.permissions.publicProfile", superAdmin: true, admin: true, user: true),
    ];

    private static PermissionMatrixRowResponse Permission(
        string moduleKey,
        bool superAdmin,
        bool admin,
        bool user)
    {
        return new PermissionMatrixRowResponse
        {
            ModuleKey = moduleKey,
            AccessByRole = new Dictionary<string, bool>
            {
                [UserRole.SUPER_ADMIN.ToString()] = superAdmin,
                [UserRole.ADMIN.ToString()] = admin,
                [UserRole.USER.ToString()] = user,
            },
        };
    }

    private static string? NormalizeOptional(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }
}
