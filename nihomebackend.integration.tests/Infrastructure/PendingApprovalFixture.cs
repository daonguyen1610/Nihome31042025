using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Infrastructure;

public sealed record StandInUser(int Id, string Phone);

/// <summary>
/// Records waiting for a decision, set up directly in the database with the seeded business actors.
/// A test that is about who sees the record does not need the many steps that lead to it.
/// </summary>
public static class PendingApprovalFixture
{
    public static async Task<int> UserIdAsync(AppDbContext db, string roleReference)
    {
        var phone = TestDataSeeder.BusinessRolePhonesByCode[roleReference];
        return await db.Users.AsNoTracking().Where(user => user.PhoneNumber == phone).Select(user => user.Id).SingleAsync();
    }

    public static async Task<int> DepartmentIdAsync(AppDbContext db, string roleReference)
    {
        var phone = TestDataSeeder.BusinessRolePhonesByCode[roleReference];
        return await db.Users.AsNoTracking().Where(user => user.PhoneNumber == phone)
            .Select(user => user.DepartmentRoleGroupId!.Value).SingleAsync();
    }

    /// <summary>A new active colleague with the same role and department as the seeded holder of the role.</summary>
    public static async Task<StandInUser> StandInAsync(AppDbContext db, string roleReference)
    {
        var holderPhone = TestDataSeeder.BusinessRolePhonesByCode[roleReference];
        var holder = await db.Users.AsNoTracking().SingleAsync(user => user.PhoneNumber == holderPhone);
        var phone = "08" + Random.Shared.Next(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var user = new ApplicationUser
        {
            PhoneNumber = phone,
            FullName = "Người duyệt thay " + roleReference,
            Email = $"standin.{Guid.NewGuid():N}@nihome.test",
            Role = holder.Role,
            RoleEntityId = holder.RoleEntityId,
            DepartmentRoleGroupId = holder.DepartmentRoleGroupId,
            IsActive = true,
        };
        user.PasswordHash = new PasswordService().Hash(user, TestDataSeeder.DefaultPassword);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return new StandInUser(user.Id, phone);
    }

    public static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..Math.Min(28, prefix.Length + 9)];

    public static async Task<Customer> CustomerAsync(AppDbContext db)
    {
        var customer = new Customer { Name = $"Công ty Hưng Phát {Guid.NewGuid():N}"[..24], Type = CustomerType.Company, SourceCode = "marketing" };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        return customer;
    }

    /// <summary>A project whose PM is the given business role.</summary>
    public static async Task<OperationalProject> ProjectAsync(AppDbContext db, string projectManagerRole = "PM")
    {
        var customer = await CustomerAsync(db);
        var project = new OperationalProject
        {
            Code = Unique("PJ-PA"),
            Name = "Nhà xưởng Hưng Phát giai đoạn 1",
            CustomerId = customer.Id,
            ProjectManagerUserId = await UserIdAsync(db, projectManagerRole),
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        return project;
    }

    public static string RowVersion() => Convert.ToBase64String(new byte[8]);
}
