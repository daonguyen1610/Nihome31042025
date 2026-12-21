using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Infrastructure;

// SQL Server owns the application lock; InMemory cannot prove this ordering.
public sealed class ScheduleFrameLockTests
{
    private const string Prefix = "NiconFrameLock_";

    [SqlEvidenceFact]
    public async Task TaskSaveDuringPublication_WaitsAndIsCheckedAgainstTheNewSchedule()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        {
            InitialCatalog = Prefix + Guid.NewGuid().ToString("N"),
            Pooling = false,
        };
        AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options);
        await using var publisher = Context();
        await publisher.Database.EnsureCreatedAsync();
        try
        {
            var user = new ApplicationUser { PhoneNumber = "0911000019", FullName = "Chỉ huy trưởng nhà máy Long An", IsActive = true };
            var customer = new Customer { Name = "Chủ đầu tư nhà máy Long An" };
            publisher.AddRange(user, customer);
            await publisher.SaveChangesAsync();
            var project = new OperationalProject { Code = "PJ-LOCK", Name = "Thi công móng nhà máy Long An", CustomerId = customer.Id, ProjectManagerUserId = user.Id };
            var design = new DesignProject { ProjectCode = "DP-LOCK", Name = "Hồ sơ kết cấu Long An", CustomerId = customer.Id, OperationalProject = project };
            var node = new ProjectScheduleNode { Id = Guid.NewGuid(), OperationalProject = project };
            var start = new DateOnly(2026, 3, 1);
            ProjectScheduleRevision Schedule(int version, DateOnly end) => new()
            {
                OperationalProject = project,
                Version = version,
                Status = ProjectScheduleRevisionStatus.Published,
                CreatedByUserId = user.Id,
                Items = [new ProjectScheduleItem { Node = node, WbsCode = "1.1", Title = "Thi công móng", PlannedStart = start, PlannedEnd = end }],
            };
            var task = new ConstructionTask
            {
                DesignProject = design,
                OperationalProject = project,
                ProjectScheduleNode = node,
                TaskCode = "TC-MONG",
                Name = "Thi công móng",
                PlannedStart = start,
                PlannedEnd = start.AddDays(3),
            };
            publisher.AddRange(task, Schedule(1, start.AddDays(10)));
            await publisher.SaveChangesAsync();

            await using var publication = await publisher.Database.BeginTransactionAsync();
            await ProjectScheduleFrame.LockAsync(publisher, project.Id, default);

            await using var saver = Context();
            var service = new ConstructionTaskService(saver, NullLogger<ConstructionTaskService>.Instance,
                new ProjectAccessService(saver, new PermissionService(saver)));
            // Fits version 1, ends after the item of version 2.
            var save = service.UpdateAsync(task.Id, new UpdateConstructionTaskRequest
            {
                Name = task.Name,
                ProjectScheduleNodeId = node.Id,
                PlannedStart = start,
                PlannedEnd = start.AddDays(8),
                Status = nameof(ConstructionTaskStatus.Planned),
            }, user.Id);
            (await Task.WhenAny(save, Task.Delay(TimeSpan.FromSeconds(2)))).Should().NotBe(save);

            publisher.Add(Schedule(2, start.AddDays(5)));
            await publisher.SaveChangesAsync();
            await publication.CommitAsync();

            // Construction work may not leave its item, so the refusal names the frame of version 2.
            var refused = await Assert.ThrowsAsync<ConstructionTaskOperationException>(() => save);
            refused.Message.Should().Contain("2026-03-06");
        }
        finally
        {
            await publisher.Database.EnsureDeletedAsync();
        }
    }
}
