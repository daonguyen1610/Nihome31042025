using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;

using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class PermitDesignTaskRelationalTests
{
    /// <summary>InMemory evaluates any query in C#, so only a relational provider shows one that has no SQL.</summary>
    [Fact]
    public async Task AddAsync_WithAChosenDesigner_QueriesTheTeamInSql()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=False");
        await connection.OpenAsync();
        await using var db = new RelationalContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var design = await db.RoleGroups.FirstOrDefaultAsync(x => x.Code == RoleGroupCodes.Design)
            ?? db.RoleGroups.Add(new RoleGroup { Code = RoleGroupCodes.Design, LabelKey = "rbac.group.design" }).Entity;
        var headRole = await db.Roles.FirstOrDefaultAsync(x => x.Code == RbacRoleCodes.DepartmentHead)
            ?? db.Roles.Add(new Role { Code = RbacRoleCodes.DepartmentHead, Name = "Trưởng bộ phận", GrantsByDepartment = true }).Entity;
        await db.SaveChangesAsync();
        db.Grant(headRole, design.Id, "construction.rfis.assign", "construction.rfis.answer");
        db.Users.Add(new ApplicationUser
        {
            PhoneNumber = "0900000031",
            FullName = "Trưởng phòng TK",
            IsActive = true,
            RoleEntityId = headRole.Id,
            DepartmentRoleGroupId = design.Id,
        });
        await db.SaveChangesAsync();

        var service = new PermitDesignTaskService(
            db, Mock.Of<INotificationService>(), Mock.Of<IProjectAccessService>(), Mock.Of<IProjectTeamService>(),
            new PermissionService(db), NullLogger<PermitDesignTaskService>.Instance);
        var permit = new PermitChecklistItem { OperationalProjectId = 1, OwnerUserId = 999, PermitTypeCode = "gpxd" };

        var error = await Assert.ThrowsAsync<PermitChecklistOperationException>(() => service.AddAsync(
            permit, "Bổ sung mặt bằng", DateTime.UtcNow.Date.AddDays(5), designerUserId: 12345, callerUserId: 999, default));

        Assert.Contains("đội dự án", error.Message);
    }

    private sealed class RelationalContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties()))
            {
                property.SetColumnType(null);
                if (property.IsConcurrencyToken && property.ClrType == typeof(byte[]))
                    property.ValueGenerated = ValueGenerated.Never;
            }
        }
    }
}
