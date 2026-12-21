using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>A published master schedule with one item, for tests about work linked to it.</summary>
public static class ScheduleFrameFixture
{
    public static async Task<Guid> PublishAsync(
        AppDbContext db, int projectId, int authorUserId, DateOnly start, DateOnly end)
    {
        var nodeId = Guid.NewGuid();
        db.ProjectScheduleNodes.Add(new ProjectScheduleNode { Id = nodeId, OperationalProjectId = projectId });
        db.ProjectScheduleRevisions.Add(new ProjectScheduleRevision
        {
            OperationalProjectId = projectId,
            Version = 1,
            Status = ProjectScheduleRevisionStatus.Published,
            CreatedByUserId = authorUserId,
            SubmittedByUserId = authorUserId,
            Items =
            [
                new ProjectScheduleItem { NodeId = nodeId, WbsCode = "1.1", Title = "Ép cọc", PlannedStart = start, PlannedEnd = end },
            ],
        });
        await db.SaveChangesAsync();
        return nodeId;
    }
}
