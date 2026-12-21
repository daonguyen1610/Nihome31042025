using NihomeBackend.Models;

namespace NihomeBackend.Services;

internal sealed record ProjectScheduleLinkedTask(
    string Source,
    string Reference,
    Guid NodeId,
    DateOnly? PlannedStart,
    DateOnly? PlannedEnd,
    string? SourceCode = null,
    int TaskId = 0,
    bool IsOpen = false);

internal static class ProjectSchedulePublicationValidator
{
    public static void Validate(ProjectScheduleRevision revision, IEnumerable<ProjectScheduleLinkedTask> tasks)
    {
        var items = revision.Items.ToDictionary(item => item.NodeId);
        foreach (var task in tasks)
        {
            if (!items.TryGetValue(task.NodeId, out var item))
            {
                throw new ProjectScheduleOperationException(
                    $"Không thể phát hành: {task.Source} {task.Reference} đang liên kết một hạng mục đã bị gỡ khỏi phiên bản tiến độ. Hãy giữ hạng mục hoặc sửa liên kết công việc.",
                    409);
            }

        }
    }
}
