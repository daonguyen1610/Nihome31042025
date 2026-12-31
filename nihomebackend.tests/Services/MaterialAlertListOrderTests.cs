using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class MaterialAlertListOrderTests
{
    [Theory]
    [InlineData("asc", "Warning", "Critical")]
    [InlineData("desc", "Critical", "Warning")]
    public async Task ListAsync_SortsBySeverityRankBeforePaging(string direction, string first, string second)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=False");
        await connection.OpenAsync();
        await using var db = new RelationalContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new OperationalProject
        {
            Code = "OP-ALERT",
            Name = "Warehouse",
            Customer = new Customer { Name = "Customer", Type = CustomerType.Company },
        };
        var assignee = new ApplicationUser
        {
            FullName = "Warehouse manager",
            Email = "warehouse@example.com",
            PhoneNumber = "0900000190",
            PasswordHash = "x",
        };
        foreach (var severity in new[] { MaterialAlertSeverity.Critical, MaterialAlertSeverity.Warning })
            db.MaterialAlerts.Add(new MaterialAlert
            {
                OperationalProject = project,
                AssignedToUser = assignee,
                Code = $"MA-{severity}",
                ItemCode = $"ITEM-{severity}",
                Severity = severity,
            });
        await db.SaveChangesAsync();
        var service = new MaterialAlertService(db, Mock.Of<INotificationService>(), Mock.Of<IAuditLogger>(),
            NullLogger<MaterialAlertService>.Instance, Mock.Of<IPermissionService>());
        var parameters = new MaterialAlertListParams { SortBy = "severity", SortDirection = direction, PageSize = 1 };

        var firstPage = await service.ListAsync(project.Id, parameters, assignee.Id);
        parameters.Page = 2;
        var secondPage = await service.ListAsync(project.Id, parameters, assignee.Id);

        Assert.Equal(first, Assert.Single(firstPage.Items).Severity);
        Assert.Equal(second, Assert.Single(secondPage.Items).Severity);
    }
}
