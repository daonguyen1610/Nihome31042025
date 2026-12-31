using System.Globalization;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Services;

public sealed record PersonalTaskResponse(int Id, int WorkPackageId, string Code, string RowVersion);

/// <summary>
/// Tasks a person adds for themselves (009-reports-kpi FR-032). They sit in the person's own internal work
/// package, one per department, so progress, KPI and history work as for any other task.
/// </summary>
public interface IPersonalTaskService
{
    Task<PersonalTaskResponse> CreateAsync(PersonalTaskRequest request, int userId, CancellationToken ct);
    Task<PersonalTaskResponse?> UpdateAsync(int taskId, UpdatePersonalTaskRequest request, int userId, CancellationToken ct);
}

public sealed class PersonalTaskService(
    AppDbContext db,
    IDepartmentWorkPackageService packages,
    ILogger<PersonalTaskService> logger) : IPersonalTaskService
{
    public const string PackageName = "Việc cá nhân";
    public const string PriorityReason = "Người lập tự đổi";
    private const string TaskCodePrefix = "CN-";
    private const int CreateAttempts = 3;
    private const string CodeRoot = "PERSONAL-";

    private static string OwnerPrefix(int userId) => $"{CodeRoot}{userId}-";

    /// <summary>A package this service made; only these may be closed with no open task left (FR-032).</summary>
    public static bool IsPersonal(string packageCode) => packageCode.StartsWith(CodeRoot, StringComparison.Ordinal);

    /// <summary>The same test inside a database query.</summary>
    public static readonly Expression<Func<DepartmentWorkPackage, bool>> NotPersonal =
        package => !package.Code.StartsWith(CodeRoot);

    public static bool IsPersonalOf(string packageCode, int userId) =>
        packageCode.StartsWith(OwnerPrefix(userId), StringComparison.Ordinal);

    public async Task<PersonalTaskResponse> CreateAsync(PersonalTaskRequest request, int userId, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await InsertAsync(request, userId, ct);
            }
            // Two creates race for the package code, the task number or the package row; the loser reads again.
            catch (DbUpdateException error) when (attempt < CreateAttempts &&
                (error is DbUpdateConcurrencyException || SequentialCodes.IsUniqueViolation(error)))
            {
                logger.LogWarning(error, "Personal task of user {UserId} hit a concurrent create.", userId);
                db.ChangeTracker.Clear();
            }
        }
    }

    public async Task<PersonalTaskResponse?> UpdateAsync(int taskId, UpdatePersonalTaskRequest request, int userId,
        CancellationToken ct)
    {
        var prefix = OwnerPrefix(userId);
        var task = await db.DepartmentWorkTasks.Include(item => item.WorkPackage)
            .SingleOrDefaultAsync(item => item.Id == taskId && item.CreatedByUserId == userId &&
                item.AssigneeUserId == userId && item.WorkPackage.Code.StartsWith(prefix), ct);
        if (task is null) return null;
        if (task.WorkPackage.Status != WorkPackageStatus.Active ||
            task.Status is not (WorkTaskStatus.Planned or WorkTaskStatus.InProgress))
            throw Refused("Việc này đã kết thúc và không sửa được nữa.", "PERSONAL_TASK_CLOSED");

        var (start, end) = Dates(request);
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        CrmConcurrency.Apply(db, task, request.RowVersion);
        task.Title = Title(request);
        task.Description = Note(request);
        task.PlannedStart = start;
        task.PlannedEnd = end;
        task.Priority = await TaskPriorityHistory.ChangeAsync(db, TaskPrioritySources.WorkTask, task.Id, task.Priority,
            request.Priority, PriorityReason, userId, message => Refused(message), ct);
        var now = DateTime.UtcNow;
        task.UpdatedAt = now;
        task.UpdatedByUserId = userId;
        task.WorkPackage.UpdatedAt = now;
        task.WorkPackage.UpdatedByUserId = userId;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await packages.RecordTaskUpdateAsync(task.WorkPackageId, task.Id, userId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Map(task);
    }

    private async Task<PersonalTaskResponse> InsertAsync(PersonalTaskRequest request, int userId, CancellationToken ct)
    {
        var groupId = await packages.RoleGroupIdAsync(userId, ct) ?? throw Refused(
            "Tài khoản của bạn chưa thuộc phòng nào. Hãy nhờ quản trị viên gán phòng rồi thêm việc.",
            "PERSONAL_TASK_NO_DEPARTMENT");
        var (start, end) = Dates(request);
        if (!TaskPriorityRules.TryRead(request.Priority, TaskPriority.Medium, out var priority))
            throw Refused(TaskPriorityRules.InvalidMessage);

        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        var now = DateTime.UtcNow;
        var prefix = $"{OwnerPrefix(userId)}{groupId}-";
        var own = await db.DepartmentWorkPackages.Where(item => item.Code.StartsWith(prefix)).ToListAsync(ct);
        var package = own.Where(item => item.Status == WorkPackageStatus.Active && item.LeadUserId == userId)
            .MaxBy(item => item.Id);
        var isNew = package is null;
        if (package is null)
        {
            package = new DepartmentWorkPackage
            {
                Code = prefix + NextNumber(own.Select(item => item.Code), prefix),
                Kind = WorkPackageKind.Internal,
                Purpose = WorkPackagePurpose.General,
                Name = PackageName,
                DepartmentRoleGroupId = groupId,
                ParticipantGroups = [new DepartmentWorkPackageParticipantGroup { RoleGroupId = groupId }],
                LeadUserId = userId,
                // Progress only works in an Active package.
                Status = WorkPackageStatus.Active,
                CreatedAt = now,
                CreatedByUserId = userId,
            };
            db.DepartmentWorkPackages.Add(package);
        }

        var codes = isNew
            ? []
            : await db.DepartmentWorkTasks.Where(item => item.WorkPackageId == package.Id)
                .Select(item => item.WbsCode).ToListAsync(ct);
        var task = new DepartmentWorkTask
        {
            WorkPackage = package,
            WbsCode = TaskCodePrefix + NextNumber(codes, TaskCodePrefix),
            Title = Title(request),
            Description = Note(request),
            DepartmentRoleGroupId = groupId,
            AssigneeUserId = userId,
            Priority = priority,
            PlannedStart = start,
            PlannedEnd = end,
            CreatedAt = now,
            CreatedByUserId = userId,
            UpdatedAt = now,
            UpdatedByUserId = userId,
        };
        package.UpdatedAt = now;
        package.UpdatedByUserId = userId;
        db.DepartmentWorkTasks.Add(task);
        await db.SaveChangesAsync(ct);
        await packages.RecordCreationAsync(package.Id, isNew, task.Id, userId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        // No assignment notice: the person gave the task to themselves.
        return Map(task);
    }

    private static int NextNumber(IEnumerable<string> codes, string prefix) =>
        codes.Where(code => code.StartsWith(prefix, StringComparison.Ordinal))
            .Select(code => int.TryParse(code.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture,
                out var number) ? number : 0)
            .DefaultIfEmpty().Max() + 1;

    private static (DateTime Start, DateTime End) Dates(PersonalTaskRequest request)
    {
        // [Required] on the request guarantees both dates.
        var start = request.PlannedStart!.Value;
        var end = request.PlannedEnd!.Value;
        if (end < start) throw Refused("Hạn hoàn thành phải từ ngày bắt đầu trở đi.", "PERSONAL_TASK_DATES");
        return (start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), end.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
    }

    /// <summary>The request's length rule counts spaces at the ends; the saved name must not.</summary>
    private static string Title(PersonalTaskRequest request)
    {
        var title = request.Name.Trim();
        return title.Length >= 2 ? title : throw Refused("Tên việc từ 2 đến 300 ký tự.");
    }

    private static string? Note(PersonalTaskRequest request) =>
        string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

    private static DepartmentWorkPackageOperationException Refused(string message, string? code = null) =>
        new(message, code);

    private static PersonalTaskResponse Map(DepartmentWorkTask task) =>
        new(task.Id, task.WorkPackageId, task.WbsCode, Convert.ToBase64String(task.RowVersion ?? []));
}
