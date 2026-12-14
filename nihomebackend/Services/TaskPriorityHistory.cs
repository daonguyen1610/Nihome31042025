using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>The one rule for changing a priority: a reason, no approval, and a history row.</summary>
public static class TaskPriorityHistory
{
    public const string ReasonRequiredMessage = "Hãy nhập lý do đổi mức ưu tiên.";

    /// <summary>
    /// Returns the level to store. A real change needs a reason and adds a history row, saved by the caller's own
    /// SaveChanges; a blank or equal level changes nothing.
    /// </summary>
    public static async Task<TaskPriority> ChangeAsync(
        AppDbContext db, string source, int taskId, TaskPriority current, string? requested, string? reason,
        int userId, Func<string, Exception> refuse, CancellationToken ct)
    {
        if (!TaskPriorityRules.TryRead(requested, current, out var next)) throw refuse(TaskPriorityRules.InvalidMessage);
        if (next == current) return current;

        var why = reason?.Trim();
        if (string.IsNullOrEmpty(why)) throw refuse(ReasonRequiredMessage);
        if (why.Length > TaskPriorityRules.MaxReasonLength)
            throw refuse($"Lý do đổi mức ưu tiên tối đa {TaskPriorityRules.MaxReasonLength} ký tự.");

        var name = await db.Users.Where(user => user.Id == userId)
            .Select(user => user.FullName ?? user.Email).SingleOrDefaultAsync(ct);
        db.TaskPriorityChanges.Add(new TaskPriorityChange
        {
            Source = source,
            TaskId = taskId,
            FromPriority = current,
            ToPriority = next,
            Reason = why,
            ChangedByUserId = userId,
            ChangedByName = name ?? string.Empty,
            ChangedAt = DateTime.UtcNow,
        });
        return next;
    }

    /// <summary>Newest first. The caller checks that the user may see the task.</summary>
    public static async Task<IReadOnlyList<TaskPriorityChangeResponse>> ListAsync(
        AppDbContext db, string source, int taskId, CancellationToken ct)
    {
        var changes = await db.TaskPriorityChanges.AsNoTracking()
            .Where(change => change.Source == source && change.TaskId == taskId)
            .OrderByDescending(change => change.Id)
            .ToListAsync(ct);
        return changes.Select(change => new TaskPriorityChangeResponse
        {
            Id = change.Id,
            FromPriority = change.FromPriority.ToString(),
            ToPriority = change.ToPriority.ToString(),
            Reason = change.Reason,
            ChangedByName = change.ChangedByName,
            ChangedAt = change.ChangedAt,
        }).ToList();
    }
}
