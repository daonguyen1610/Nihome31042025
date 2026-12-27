using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>Issue #841: "today" for business dates follows the display time zone, not UTC.</summary>
public class BusinessTodayTests
{
    [Fact]
    public async Task Overdue_days_count_from_the_display_time_zone_date()
    {
        using var db = DbContextFactory.Create();
        // One of these two zones is always on another calendar date than UTC.
        var zoneId = DateTime.UtcNow.Hour >= 10 ? "Etc/GMT-14" : "Etc/GMT+12";
        db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = zoneId });
        var today = DateOnly.FromDateTime(DisplaySettings.TodayIn(DisplaySettings.ResolveTimeZone(zoneId)));
        var project = new DesignProject { ProjectCode = "DP-841", Name = "Business today", Customer = new Customer { Name = "Khách 841" } };
        var operational = new OperationalProject { Code = "OP-841", Name = "Business today", Customer = project.Customer };
        var item = new PunchItem { DesignProject = project, OperationalProject = operational, PunchCode = "P-001", Title = "Gạch vỡ", Deadline = today.AddDays(-1) };
        db.Add(item);
        await db.SaveChangesAsync();
        var sut = new PunchItemService(db, NullLogger<PunchItemService>.Instance,
            new ProjectAccessService(db, new PermissionService(db)));

        var detail = await sut.GetAsync(item.Id);

        Assert.Equal(1, detail!.OverdueDays);
    }
}
