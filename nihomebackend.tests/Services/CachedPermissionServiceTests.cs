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
    public async Task JoiningAProjectTeam_GrantsProjectViewAtOnce()
    {
        RbacSeeder.Seed(_db);
        var role = new Role { Code = "CACHE_TEST", Name = "Cache test", IsActive = true };
        _db.Roles.Add(role);
        var customer = new Customer { Name = "Công ty May An Phú", Type = CustomerType.Company };
        _db.Customers.Add(customer);
        _db.SaveChanges();
        var project = new OperationalProject { Code = "PJ-2026-0101", Name = "Nhà máy may An Phú", CustomerId = customer.Id };
        _db.OperationalProjects.Add(project);
        var user = AddUser(role.Id);
        var cached = new CachedPermissionService(new PermissionService(_db), _memory);
        Assert.False(await cached.HasAsync(user.Id, "operations.projects.view"));

        _db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = user.Id,
            Position = "QS công trường",
            StartedAt = DateTime.UtcNow.AddDays(-1),
        });
        _db.SaveChanges();

        Assert.True(await cached.HasAsync(user.Id, "operations.projects.view"));
    }

    [Fact]
    public async Task HasAsync_AnswersLikeThePlainService()
    {
        RbacSeeder.Seed(_db);
        var role = new Role { Code = "CACHE_TEST", Name = "Cache test", IsActive = true };
        _db.Roles.Add(role);
        _db.SaveChanges();
        _db.Grant(role, null, "crm.leads.view");
        var user = AddUser(role.Id);
        var plain = new PermissionService(_db);
        var cached = new CachedPermissionService(plain, _memory);

        foreach (var code in new[] { "crm.leads.view", " crm.leads.view ", "crm.leads.manage", "", "  " })
            Assert.Equal(await plain.HasAsync(user.Id, code), await cached.HasAsync(user.Id, code));
        Assert.Equal(await plain.HasAsync(0, "crm.leads.view"), await cached.HasAsync(0, "crm.leads.view"));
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
