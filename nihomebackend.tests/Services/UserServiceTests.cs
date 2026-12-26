using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class UserServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly UserService _sut;
    private readonly RefreshTokenService _refreshTokenService;

    public UserServiceTests()
    {
        _db = DbContextFactory.Create();
        var jwtOptions = new JwtOptions
        {
            RefreshTokenDays = 7,
            AccessTokenMinutes = 30,
            Issuer = "test",
            Audience = "test",
            ActiveKeyId = "key1",
            Keys = new Dictionary<string, string> { { "key1", "test-secret-key-32-chars-minimum!" } }
        };
        _refreshTokenService = new RefreshTokenService(_db, Options.Create(jwtOptions));
        _sut = new UserService(_db, new PasswordService(), new NoOpNotificationService(), _refreshTokenService,
            new CompanyEmailRule(_db, new PermissionService(_db), new NoOpAuditLogger()));
    }

    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AccountDeactivation_KeepsTheQuorumCheckAndWriteInOneTransaction(bool systemFirst)
    {
        var capture = new CaptureDeactivationTransaction();
        await using var db = DbContextFactory.CreateRelational(capture);
        var first = new ApplicationUser { PhoneNumber = "0900770001", Email = "first@nicon.vn", Role = UserRole.SUPER_ADMIN, IsActive = true };
        var second = new ApplicationUser { PhoneNumber = "0900770002", Email = "second@nicon.vn", Role = UserRole.SUPER_ADMIN, IsActive = true };
        db.Users.AddRange(first, second);
        await db.SaveChangesAsync();
        var service = new UserService(db, new PasswordService(), new NoOpNotificationService(),
            new RefreshTokenService(db, Options.Create(new JwtOptions())),
            new CompanyEmailRule(db, new PermissionService(db), new NoOpAuditLogger()));

        if (systemFirst)
        {
            Assert.True(await service.DeactivateBySystemAsync(first.Id));
            var error = await Assert.ThrowsAsync<UserServiceException>(() =>
                service.UpdateAsync(second.Id, new UpdateUserRequest { IsActive = false }, currentUserId: -1));
            Assert.Equal(UserServiceError.LastSuperAdmin, error.Error);
        }
        else
        {
            await service.UpdateAsync(first.Id, new UpdateUserRequest { IsActive = false }, second.Id);
            Assert.False(await service.DeactivateBySystemAsync(second.Id));
        }

        Assert.Equal(IsolationLevel.Serializable, capture.Isolation);
        Assert.Equal(second.Id, await db.Users.Where(x => x.IsActive).Select(x => x.Id).SingleAsync());
    }

    private sealed class CaptureDeactivationTransaction : SaveChangesInterceptor
    {
        public IsolationLevel? Isolation { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var db = eventData.Context!;
            if (db.ChangeTracker.Entries<ApplicationUser>().Any(x => x.State == EntityState.Modified && !x.Entity.IsActive))
                Isolation = db.Database.CurrentTransaction?.GetDbTransaction().IsolationLevel;
            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task GetListAsync_FiltersBySearchAndRole()
    {
        await SeedUser("0900000001", "Alice Admin", UserRole.ADMIN, email: "alice@nicon.vn");
        await SeedUser("0900000002", "Regular User", UserRole.USER, email: "user@nicon.vn");

        var result = await _sut.GetListAsync(0, 20, "alice", "ADMIN");

        Assert.Single(result.Items);
        Assert.Equal("Alice Admin", result.Items[0].FullName);
        Assert.Equal(1, result.Total);
    }

    [Fact]
    public async Task CreateAsync_ThrowsDuplicatePhoneNumber_WhenPhoneExists()
    {
        await SeedUser("0900000001", "Existing", UserRole.ADMIN);

        var ex = await Assert.ThrowsAsync<UserServiceException>(() => _sut.CreateAsync(new CreateUserRequest
        {
            PhoneNumber = "0900000001",
            FullName = "Duplicate",
            Email = "newdup@nicon.vn",
            Password = "Secret123",
            Role = "USER",
        }));

        Assert.Equal(UserServiceError.DuplicatePhoneNumber, ex.Error);
    }

    [Fact]
    public async Task CreateAsync_ThrowsDuplicateEmail_WhenEmailExists_CaseInsensitive()
    {
        await SeedUser("0900000020", "Existing", UserRole.USER, email: "shared@nicon.vn");

        var ex = await Assert.ThrowsAsync<UserServiceException>(() => _sut.CreateAsync(new CreateUserRequest
        {
            PhoneNumber = "0900000021",
            FullName = "Other",
            Email = "SHARED@Nicon.VN",
            Password = "Secret123",
            Role = "USER",
        }));

        Assert.Equal(UserServiceError.DuplicateEmail, ex.Error);
    }

    [Fact]
    public async Task CreateAsync_ThrowsDuplicateEmail_WhenEmailMissing()
    {
        var ex = await Assert.ThrowsAsync<UserServiceException>(() => _sut.CreateAsync(new CreateUserRequest
        {
            PhoneNumber = "0900000022",
            FullName = "No Email",
            Email = "   ",
            Password = "Secret123",
            Role = "USER",
        }));

        Assert.Equal(UserServiceError.DuplicateEmail, ex.Error);
    }

    [Fact]
    public async Task UpdateAsync_ThrowsDuplicateEmail_WhenEmailBelongsToAnotherUser()
    {
        await SeedUser("0900000030", "Owner", UserRole.USER, email: "owner@nicon.vn");
        var target = await SeedUser("0900000031", "Target", UserRole.USER, email: "target@nicon.vn");

        var ex = await Assert.ThrowsAsync<UserServiceException>(() => _sut.UpdateAsync(
            target.Id,
            new UpdateUserRequest { Email = "owner@nicon.vn" },
            currentUserId: 999));

        Assert.Equal(UserServiceError.DuplicateEmail, ex.Error);
    }

    [Fact]
    public async Task CreateAsync_HashesPasswordAndReturnsDetail()
    {
        var result = await _sut.CreateAsync(new CreateUserRequest
        {
            PhoneNumber = "0900000003",
            FullName = "Created User",
            Email = "created@nicon.vn",
            Password = "Secret123",
            Role = "ADMIN",
        });

        var user = _db.Users.Single(u => u.Id == result.Id);
        Assert.Equal("ADMIN", result.Role);
        Assert.NotEqual("Secret123", user.PasswordHash);
        Assert.True(new PasswordService().Verify(user, "Secret123"));
    }

    [Fact]
    public async Task UpdateAsync_ThrowsInvalidRole_WhenRoleIsUnknown()
    {
        var user = await SeedUser("0900000004", "Target", UserRole.USER);

        var ex = await Assert.ThrowsAsync<UserServiceException>(() => _sut.UpdateAsync(
            user.Id,
            new UpdateUserRequest { Role = "OWNER" },
            currentUserId: 999));

        Assert.Equal(UserServiceError.InvalidRole, ex.Error);
    }

    [Fact]
    public async Task UpdateAsync_PreventsSelfRoleChange()
    {
        var user = await SeedUser("0900000005", "Self Admin", UserRole.ADMIN);

        var ex = await Assert.ThrowsAsync<UserServiceException>(() => _sut.UpdateAsync(
            user.Id,
            new UpdateUserRequest { Role = "USER" },
            currentUserId: user.Id));

        Assert.Equal(UserServiceError.SelfActionNotAllowed, ex.Error);
    }

    [Fact]
    public async Task DeleteAsync_SoftDeletesUser()
    {
        var actor = await SeedUser("0900000006", "Actor", UserRole.SUPER_ADMIN);
        var target = await SeedUser("0900000007", "Target", UserRole.USER);

        var deleted = await _sut.DeleteAsync(target.Id, actor.Id);

        Assert.True(deleted);
        Assert.False(_db.Users.Find(target.Id)!.IsActive);
    }

    [Fact]
    public async Task DeleteAsync_PreventsDeletingLastActiveSuperAdmin()
    {
        var superAdmin = await SeedUser("0900000008", "Only Super Admin", UserRole.SUPER_ADMIN);

        var ex = await Assert.ThrowsAsync<UserServiceException>(() => _sut.DeleteAsync(superAdmin.Id, currentUserId: 999));

        Assert.Equal(UserServiceError.LastSuperAdmin, ex.Error);
    }

    [Fact]
    public async Task DeleteAsync_BlockedSuperAdminCannotReplaceLastAllowedSuperAdmin()
    {
        var allowed = await SeedUser("0900000001", "Allowed", UserRole.SUPER_ADMIN, email: "manager@nicon.vn");
        await SeedUser("0900000002", "Blocked", UserRole.SUPER_ADMIN);
        var settings = new SiteSettings { RestrictToCompanyEmailDomain = true };
        _db.SiteSettings.Add(settings);
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<UserServiceException>(() => _sut.DeleteAsync(allowed.Id, currentUserId: 999));
        Assert.Equal(UserServiceError.LastSuperAdmin, ex.Error);
        Assert.True(allowed.IsActive);

        settings.RestrictToCompanyEmailDomain = false;
        await _db.SaveChangesAsync();
        Assert.True(await _sut.DeleteAsync(allowed.Id, currentUserId: 999));
    }

    [Fact]
    public async Task GetRoleCatalogAsync_ReturnsAllSystemRolesWithCounts()
    {
        await SeedUser("0900000009", "Super Admin", UserRole.SUPER_ADMIN);
        await SeedUser("0900000010", "Admin", UserRole.ADMIN);
        await SeedUser("0900000011", "User", UserRole.USER);

        var result = await _sut.GetRoleCatalogAsync();

        Assert.Equal(3, result.Roles.Count);
        Assert.Contains(result.Roles, r => r.Role == "SUPER_ADMIN" && r.UserCount == 1);
        Assert.Contains(result.Roles, r => r.Role == "ADMIN" && r.UserCount == 1);
        Assert.Contains(result.Roles, r => r.Role == "USER" && r.UserCount == 1);
        Assert.NotEmpty(result.PermissionMatrix);
    }

    // -------------------- RBAC role assignment --------------------

    [Fact]
    public async Task CreateAsync_WithSystemRoleCode_SetsRoleEntityIdAndMirrorEnum()
    {
        var adminRole = await SeedRole(SystemRoleCodes.Admin, "Quản trị viên", isSystem: true);

        var result = await _sut.CreateAsync(new CreateUserRequest
        {
            PhoneNumber = "0900001001",
            FullName = "Sys Admin",
            Email = "sysadmin@nicon.vn",
            Password = "Secret123",
            Role = SystemRoleCodes.Admin,
        });

        var user = _db.Users.Single(u => u.Id == result.Id);
        Assert.Equal(adminRole.Id, user.RoleEntityId);
        Assert.Equal(UserRole.ADMIN, user.Role);
        Assert.Equal(SystemRoleCodes.Admin, result.Role);
        Assert.Equal(adminRole.Id, result.RoleId);
        Assert.Equal("Quản trị viên", result.RoleName);
    }

    [Fact]
    public async Task CreateAsync_WithCustomRoleCode_SetsRoleEntityIdAndMirrorsAsUser()
    {
        var pmRole = await SeedRole("PROJECT_MANAGER", "Project Manager", isSystem: false);

        var result = await _sut.CreateAsync(new CreateUserRequest
        {
            PhoneNumber = "0900001002",
            FullName = "Custom Role User",
            Email = "pm@nicon.vn",
            Password = "Secret123",
            Role = "PROJECT_MANAGER",
        });

        var user = _db.Users.Single(u => u.Id == result.Id);
        Assert.Equal(pmRole.Id, user.RoleEntityId);
        // Mirror enum defaults to USER for custom roles so legacy queries
        // (NotificationService admin filter, JWT role claim) don't grant
        // accidental elevated access.
        Assert.Equal(UserRole.USER, user.Role);
        Assert.Equal("PROJECT_MANAGER", result.Role);
        Assert.Equal(pmRole.Id, result.RoleId);
        Assert.Equal("Project Manager", result.RoleName);
    }

    [Fact]
    public async Task CreateAsync_WithInactiveCustomRole_ThrowsInvalidRole()
    {
        await SeedRole("OPERATOR", "Operator", isSystem: false, isActive: false);

        var ex = await Assert.ThrowsAsync<UserServiceException>(() => _sut.CreateAsync(new CreateUserRequest
        {
            PhoneNumber = "0900001003",
            FullName = "Inactive Role User",
            Email = "op@nicon.vn",
            Password = "Secret123",
            Role = "OPERATOR",
        }));

        Assert.Equal(UserServiceError.InvalidRole, ex.Error);
    }

    [Fact]
    public async Task UpdateAsync_FromSystemToCustomRole_SwapsRoleEntityIdAndMirrors()
    {
        var adminRole = await SeedRole(SystemRoleCodes.Admin, "Admin");
        var pmRole = await SeedRole("PROJECT_MANAGER", "Project Manager", isSystem: false);
        var target = await SeedUser("0900001004", "Target", UserRole.ADMIN, roleEntityId: adminRole.Id);

        var result = await _sut.UpdateAsync(
            target.Id,
            new UpdateUserRequest { Role = "PROJECT_MANAGER" },
            currentUserId: 999);

        Assert.NotNull(result);
        var reloaded = _db.Users.AsNoTracking().Single(u => u.Id == target.Id);
        Assert.Equal(pmRole.Id, reloaded.RoleEntityId);
        Assert.Equal(UserRole.USER, reloaded.Role);
        Assert.Equal("PROJECT_MANAGER", result!.Role);
        Assert.Equal(pmRole.Id, result.RoleId);
    }

    [Fact]
    public async Task GetListAsync_FiltersByCustomRoleCode_MatchesRbacFkOnly()
    {
        var pmRole = await SeedRole("PROJECT_MANAGER", "Project Manager", isSystem: false);
        await SeedUser("0900001010", "PM User", UserRole.USER, roleEntityId: pmRole.Id);
        await SeedUser("0900001011", "Regular User", UserRole.USER); // no RoleEntityId

        var result = await _sut.GetListAsync(0, 20, search: null, role: "PROJECT_MANAGER");

        Assert.Equal(1, result.Total);
        Assert.Equal("PM User", result.Items[0].FullName);
        Assert.Equal(pmRole.Id, result.Items[0].RoleId);
        Assert.Equal("PROJECT_MANAGER", result.Items[0].Role);
    }

    [Fact]
    public async Task GetListAsync_FiltersBySystemRoleCode_MatchesBothRbacFkAndLegacyEnum()
    {
        var adminRole = await SeedRole(SystemRoleCodes.Admin, "Admin");
        await SeedUser("0900001020", "Backfilled Admin", UserRole.ADMIN, roleEntityId: adminRole.Id);
        await SeedUser("0900001021", "Legacy Admin", UserRole.ADMIN); // no RoleEntityId yet

        var result = await _sut.GetListAsync(0, 20, search: null, role: "ADMIN");

        Assert.Equal(2, result.Total);
    }

    [Fact]
    public async Task DeleteAsync_CountsLastSuperAdminAcrossLegacyAndRbacFk()
    {
        var saRole = await SeedRole(SystemRoleCodes.SuperAdmin, "Super Admin");
        // One via RBAC FK, one via legacy enum only — together they form the quorum.
        await SeedUser("0900001030", "Backfilled SA", UserRole.SUPER_ADMIN, roleEntityId: saRole.Id);
        var legacySa = await SeedUser("0900001031", "Legacy SA", UserRole.SUPER_ADMIN);

        // Deleting the legacy one is allowed because the backfilled one remains.
        var ok = await _sut.DeleteAsync(legacySa.Id, currentUserId: 999);
        Assert.True(ok);
    }

    // -------------------- Super Admin limit (NICON N-05) --------------------

    [Fact]
    public async Task CreateAsync_RefusesAThirdActiveSuperAdmin()
    {
        await SeedRole(SystemRoleCodes.SuperAdmin, "Super Admin");
        await SeedUser("0900003001", "Quản trị 1", UserRole.SUPER_ADMIN);
        await SeedUser("0900003002", "Quản trị 2", UserRole.SUPER_ADMIN);

        var ex = await Assert.ThrowsAsync<UserServiceException>(() => _sut.CreateAsync(new CreateUserRequest
        {
            PhoneNumber = "0900003003",
            FullName = "Quản trị 3",
            Email = "quantri3@nicon.vn",
            Password = "Admin@123",
            Role = SystemRoleCodes.SuperAdmin,
        }));

        Assert.Equal(UserServiceError.TooManySuperAdmins, ex.Error);
        Assert.False(_db.Users.Any(u => u.PhoneNumber == "0900003003"));
    }

    [Fact]
    public async Task UpdateAsync_AllowsASecondSuperAdmin_ButNotAThird()
    {
        var saRole = await SeedRole(SystemRoleCodes.SuperAdmin, "Super Admin");
        await SeedRole("USER", "User");
        var actor = await SeedUser("0900003011", "Quản trị 1", UserRole.SUPER_ADMIN, roleEntityId: saRole.Id);
        var second = await SeedUser("0900003012", "Kỹ sư IT", UserRole.USER);
        var third = await SeedUser("0900003013", "Nhân viên", UserRole.USER);

        var promoted = await _sut.UpdateAsync(second.Id, new UpdateUserRequest { Role = SystemRoleCodes.SuperAdmin }, actor.Id);
        var ex = await Assert.ThrowsAsync<UserServiceException>(() =>
            _sut.UpdateAsync(third.Id, new UpdateUserRequest { Role = SystemRoleCodes.SuperAdmin }, actor.Id));

        Assert.Equal(SystemRoleCodes.SuperAdmin, promoted!.Role);
        Assert.Equal(UserServiceError.TooManySuperAdmins, ex.Error);
    }

    [Fact]
    public async Task ToggleActiveAsync_RefusesToUnlockASuperAdminWhenTwoAreActive()
    {
        var saRole = await SeedRole(SystemRoleCodes.SuperAdmin, "Super Admin");
        var actor = await SeedUser("0900003021", "Quản trị 1", UserRole.SUPER_ADMIN, roleEntityId: saRole.Id);
        await SeedUser("0900003022", "Quản trị 2", UserRole.SUPER_ADMIN, roleEntityId: saRole.Id);
        var locked = await SeedUser("0900003023", "Quản trị cũ", UserRole.SUPER_ADMIN, isActive: false, roleEntityId: saRole.Id);

        var ex = await Assert.ThrowsAsync<UserServiceException>(() => _sut.ToggleActiveAsync(locked.Id, actor.Id));

        Assert.Equal(UserServiceError.TooManySuperAdmins, ex.Error);
        Assert.False(_db.Users.Single(u => u.Id == locked.Id).IsActive);
    }

    // -------------------- Hard Delete --------------------
    private async Task<bool> ConfirmedHardDeleteAsync(int id, int actorId)
    {
        var impact = (await _sut.GetHardDeleteImpactAsync(id, actorId))!;
        return await _sut.HardDeleteAsync(id, actorId, new ConfirmDeletionRequest
        {
            PlanToken = impact.PlanToken,
            Confirmation = impact.RequiredConfirmation,
        });
    }

    [Fact]
    public async Task GetHardDeleteImpactAsync_UserWithRecords_BlocksAndNamesThemByGroup()
    {
        var actor = await SeedUser("0900002101", "Actor", UserRole.SUPER_ADMIN);
        var target = await SeedUser("0900002102", "Target", UserRole.USER);
        _db.Vendors.Add(new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = "NCC-DO-NGUOI-NAY",
            CompanyName = "Nhà cung cấp do người này tạo",
            VendorType = VendorType.Supplier,
            CreatedByUserId = target.Id,
        });
        _db.Notifications.Add(new Notification { UserId = target.Id, Module = "User", Title = "Thông báo", Body = "Nội dung" });
        await _db.SaveChangesAsync();

        var impact = await _sut.GetHardDeleteImpactAsync(target.Id, actor.Id);

        Assert.NotNull(impact);
        Assert.False(impact!.CanDelete);
        var records = Assert.Single(impact.Items, item => item.Key == "user.records.procurementFinance");
        Assert.Equal(DeletionImpactActions.Block, records.Action);
        Assert.Equal(1, records.Count);
        Assert.Contains("NCC-DO-NGUOI-NAY", records.Examples);
        Assert.Equal(DeletionImpactActions.Delete,
            Assert.Single(impact.Items, item => item.Key == "user.personalData").Action);
    }

    [Fact]
    public async Task HardDeleteAsync_UserStillOwnsRecords_IsRefusedAndKeepsTheAccount()
    {
        var actor = await SeedUser("0900002103", "Actor", UserRole.SUPER_ADMIN);
        var target = await SeedUser("0900002104", "Target", UserRole.USER);
        _db.Vendors.Add(new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = "NCC-GIU-TAI-KHOAN",
            CompanyName = "Nhà cung cấp",
            VendorType = VendorType.Supplier,
            CreatedByUserId = target.Id,
        });
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<UserServiceException>(() => ConfirmedHardDeleteAsync(target.Id, actor.Id));

        Assert.Equal(UserServiceError.DeletionBlocked, error.Error);
        Assert.NotNull(_db.Users.Find(target.Id));
    }

    [Fact]
    public async Task HardDeleteAsync_WrongConfirmation_IsRefused()
    {
        var actor = await SeedUser("0900002105", "Actor", UserRole.SUPER_ADMIN);
        var target = await SeedUser("0900002106", "Target", UserRole.USER);
        var impact = (await _sut.GetHardDeleteImpactAsync(target.Id, actor.Id))!;

        var error = await Assert.ThrowsAsync<UserServiceException>(() => _sut.HardDeleteAsync(
            target.Id, actor.Id, new ConfirmDeletionRequest { PlanToken = impact.PlanToken, Confirmation = "sai" }));

        Assert.Equal(UserServiceError.DeletionConfirmationMismatch, error.Error);
        Assert.NotNull(_db.Users.Find(target.Id));
    }

    [Fact]
    public async Task HardDeleteAsync_DataChangedAfterThePreview_IsRefused()
    {
        var actor = await SeedUser("0900002107", "Actor", UserRole.SUPER_ADMIN);
        var target = await SeedUser("0900002108", "Target", UserRole.USER);
        var impact = (await _sut.GetHardDeleteImpactAsync(target.Id, actor.Id))!;
        _db.Notifications.Add(new Notification { UserId = target.Id, Module = "User", Title = "Mới", Body = "Mới" });
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<UserServiceException>(() => _sut.HardDeleteAsync(
            target.Id, actor.Id,
            new ConfirmDeletionRequest { PlanToken = impact.PlanToken, Confirmation = impact.RequiredConfirmation }));

        Assert.Equal(UserServiceError.DeletionPlanChanged, error.Error);
        Assert.NotNull(_db.Users.Find(target.Id));
    }

    [Fact]
    public async Task GetHardDeleteImpactAsync_YourOwnAccount_IsBlockedWithTheReason()
    {
        var actor = await SeedUser("0900002109", "Actor", UserRole.SUPER_ADMIN);

        var impact = await _sut.GetHardDeleteImpactAsync(actor.Id, actor.Id);

        Assert.False(impact!.CanDelete);
        Assert.Contains(impact.Items, item => item.Key == "user.protected" && item.Action == DeletionImpactActions.Block);
    }


    [Fact]
    public async Task HardDeleteAsync_RemovesUserFromDatabase()
    {
        var actor = await SeedUser("0900002001", "Actor", UserRole.SUPER_ADMIN);
        var target = await SeedUser("0900002002", "Target", UserRole.USER);

        var deleted = await ConfirmedHardDeleteAsync(target.Id, actor.Id);

        Assert.True(deleted);
        Assert.Null(_db.Users.Find(target.Id));
    }

    [Fact]
    public async Task HardDeleteAsync_RemovesRelatedDataIncludingRefreshTokensAndNotifications()
    {
        var actor = await SeedUser("0900002003", "Actor", UserRole.SUPER_ADMIN);
        var target = await SeedUser("0900002004", "Target", UserRole.USER);

        // Add related data
        _db.RefreshTokens.Add(new RefreshToken
        {
            Token = "test-token",
            UserId = target.Id,
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            CreatedAt = DateTime.UtcNow,
        });
        _db.Notifications.Add(new Notification
        {
            UserId = target.Id,
            RefEntityType = "Test",
            Title = "Test notification",
            Body = "Test body",
            CreatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();

        var deleted = await ConfirmedHardDeleteAsync(target.Id, actor.Id);

        Assert.True(deleted);
        Assert.Null(_db.Users.Find(target.Id));
        Assert.Empty(_db.RefreshTokens.Where(t => t.UserId == target.Id));
        Assert.Empty(_db.Notifications.Where(n => n.UserId == target.Id));
    }

    [Fact]
    public async Task HardDeleteAsync_ReturnsFalseForNonexistentUser()
    {
        var deleted = await _sut.HardDeleteAsync(999999, currentUserId: 1, new ConfirmDeletionRequest());
        Assert.False(deleted);
    }

    [Fact]
    public async Task HardDeleteAsync_PreventsDeletingLastActiveSuperAdmin()
    {
        var superAdmin = await SeedUser("0900002005", "Only Super Admin", UserRole.SUPER_ADMIN);

        var ex = await Assert.ThrowsAsync<UserServiceException>(() =>
            _sut.HardDeleteAsync(superAdmin.Id, currentUserId: 999, new ConfirmDeletionRequest()));

        Assert.Equal(UserServiceError.LastSuperAdmin, ex.Error);
    }

    [Fact]
    public async Task HardDeleteAsync_PreventsSelfDeletion()
    {
        var user = await SeedUser("0900002006", "Self", UserRole.ADMIN);

        var ex = await Assert.ThrowsAsync<UserServiceException>(() =>
            _sut.HardDeleteAsync(user.Id, currentUserId: user.Id, new ConfirmDeletionRequest()));

        Assert.Equal(UserServiceError.SelfActionNotAllowed, ex.Error);
    }

    private async Task<Role> SeedRole(string code, string name, bool isSystem = true, bool isActive = true)
    {
        var role = new Role
        {
            Code = code,
            Name = name,
            IsSystem = isSystem,
            IsActive = isActive,
        };
        _db.Roles.Add(role);
        await _db.SaveChangesAsync();
        return role;
    }

    private async Task<ApplicationUser> SeedUser(
        string phone,
        string name,
        UserRole role,
        bool isActive = true,
        string? email = null,
        int? roleEntityId = null)
    {
        var user = new ApplicationUser
        {
            PhoneNumber = phone,
            FullName = name,
            Email = email ?? $"seed-{phone}@test.com",
            Role = role,
            RoleEntityId = roleEntityId,
            IsActive = isActive,
            PasswordHash = "hashed",
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user;
    }
}
