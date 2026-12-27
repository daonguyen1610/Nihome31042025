using Moq;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class CmScheduleZoneTests
{
    [Fact]
    public async Task Workspace_reports_the_display_time_zone_date()
    {
        using var db = DbContextFactory.Create();
        var (zoneId, today, _) = OtherDayZone.Pick();
        db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = zoneId });
        var project = new OperationalProject { Code = "OP-CM", Name = "CM zone", Customer = new Customer { Name = "Khách CM" } };
        db.Add(project);
        await db.SaveChangesAsync();
        var sut = new CmScheduleService(db, Mock.Of<IConstructionTaskService>(), new PermissionService(db), null!);

        var workspace = await sut.WorkspaceAsync(project.Id, actor: 1, CancellationToken.None);

        Assert.Equal(DateOnly.FromDateTime(today), workspace.GetType().GetProperty("asOfDate")!.GetValue(workspace));
    }
}
