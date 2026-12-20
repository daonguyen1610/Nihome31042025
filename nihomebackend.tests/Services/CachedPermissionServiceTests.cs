using Microsoft.Extensions.Caching.Memory;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class CachedPermissionServiceTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly MemoryCache _memory = new(new MemoryCacheOptions());

    public void Dispose()
    {
        _db.Dispose();
        _memory.Dispose();
    }

    [Fact]
    public async Task SecondCall_ForTheSameUser_DoesNotReachTheInnerService()
    {
        var inner = new Mock<IPermissionService>();
        inner.Setup(service => service.GetForUserAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<string> { "crm.leads.view" });
        // The stamp is shared by every test; a fixed token keeps another test's save from evicting this entry.
        var cached = new CachedPermissionService(inner.Object, _memory, () => CancellationToken.None);

        await cached.GetForUserAsync(7);
        var again = await cached.GetForUserAsync(7);

        Assert.Contains("crm.leads.view", again);
        inner.Verify(service => service.GetForUserAsync(7, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AGrantSavedAfterTheFirstCall_ShowsOnTheNextCall()
    {
        RbacSeeder.Seed(_db);
        var role = new Role { Code = "CACHE_TEST", Name = "Cache test", IsActive = true };
        _db.Roles.Add(role);
        _db.SaveChanges();
        var user = AddUser(role.Id);
        var cached = new CachedPermissionService(new PermissionService(_db), _memory);

        Assert.DoesNotContain("crm.leads.view", await cached.GetForUserAsync(user.Id));
        _db.Grant(role, null, "crm.leads.view");

        Assert.Contains("crm.leads.view", await cached.GetForUserAsync(user.Id));
    }

    [Fact]
    public async Task DeactivatingTheUser_RemovesTheirPermissionsAtOnce()
    {
        RbacSeeder.Seed(_db);
        var role = new Role { Code = "CACHE_TEST", Name = "Cache test", IsActive = true };
        _db.Roles.Add(role);
        _db.SaveChanges();
        _db.Grant(role, null, "crm.leads.view");
        var user = AddUser(role.Id);
        var cached = new CachedPermissionService(new PermissionService(_db), _memory);
        Assert.True(await cached.HasAsync(user.Id, "crm.leads.view"));

        user.IsActive = false;
        _db.SaveChanges();

        Assert.False(await cached.HasAsync(user.Id, "crm.leads.view"));
    }

    [Fact]
    public void AnEditThatCannotChangePermissions_LeavesTheCacheAlone()
    {
        RbacSeeder.Seed(_db);
        var role = new Role { Code = "CACHE_TEST", Name = "Cache test", IsActive = true };
        _db.Roles.Add(role);
        _db.SaveChanges();
        var user = AddUser(role.Id);

        user.FullName = "Another name";

        Assert.False(PermissionCacheStamp.IsAffectedBy(_db.ChangeTracker));
    }

    private ApplicationUser AddUser(int roleId)
    {
        var user = new ApplicationUser
        {
            PhoneNumber = "0911000099",
            FullName = "Cache Tester",
            Email = "0911000099@nicon.vn",
            PasswordHash = "x",
            Role = UserRole.USER,
            RoleEntityId = roleId,
            IsActive = true,
        };
        _db.Users.Add(user);
        _db.SaveChanges();
        return user;
    }
}
