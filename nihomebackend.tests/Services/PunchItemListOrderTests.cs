using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class PunchItemListOrderTests
{
    [Fact]
    public async Task ListAsync_PutsTheMostSevereDefectFirst()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=False");
        await connection.OpenAsync();
        await using var db = new RelationalContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        db.OperationalProjects.Add(new OperationalProject { Id = 9001, Code = "PJ-9001", Name = "Nhà xưởng" });
        foreach (var severity in new[] { PunchSeverity.Medium, PunchSeverity.Critical, PunchSeverity.Low, PunchSeverity.High })
            db.PunchItems.Add(new PunchItem
            {
                OperationalProjectId = 9001,
                PunchCode = $"P-{severity}",
                Title = severity.ToString(),
                Severity = severity,
            });
        await db.SaveChangesAsync();
        var service = new PunchItemService(db, NullLogger<PunchItemService>.Instance, Mock.Of<IProjectAccessService>());

        var list = await service.ListAsync(new PunchItemListParams { OperationalProjectId = 9001 });

        Assert.Equal(["Critical", "High", "Medium", "Low"], list.Items.Select(item => item.Severity));
    }
}
