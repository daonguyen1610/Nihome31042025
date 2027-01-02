using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// Cancelling a project and the writes it blocks wait for each other here (001 FR-100, FR-101).
/// Take it first in the transaction, before any other lock, and read the project's state only after it.
/// </summary>
public static class ProjectMutationLock
{
    public static Task AcquireAsync(AppDbContext db, int projectId, CancellationToken ct) =>
        db.Database.IsSqlServer()
            ? AcquireResourceAsync(db, $"operational-project:mutation:{projectId}",
                "Dự án đang được cập nhật. Tải lại rồi thử lại.", ct)
            : Task.CompletedTask;

    /// <summary>Several projects are always locked from the lowest ID up, so two writers cannot deadlock.</summary>
    public static async Task AcquireAsync(AppDbContext db, IEnumerable<int?> projectIds, CancellationToken ct)
    {
        foreach (var projectId in projectIds.OfType<int>().Distinct().Order())
            await AcquireAsync(db, projectId, ct);
    }

    internal static async Task<IDbContextTransaction?> BeginAsync(AppDbContext db, int projectId, CancellationToken ct)
    {
        if (!db.Database.IsRelational()) return null;
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await AcquireAsync(db, projectId, ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    internal static async Task<IDbContextTransaction?> BeginForDesignAsync(AppDbContext db, int designId, CancellationToken ct)
    {
        var projectId = await db.DesignProjects.AsNoTracking().Where(item => item.Id == designId)
            .Select(item => item.OperationalProjectId).SingleOrDefaultAsync(ct);
        if (projectId is not { } id) return null;
        var transaction = db.Database.CurrentTransaction is null ? await BeginAsync(db, id, ct) : null;
        try
        {
            if (transaction is null) await AcquireAsync(db, id, ct);
            await EnsureNotCancelledAsync(db, id, ct);
            return transaction;
        }
        catch
        {
            if (transaction is not null) await transaction.DisposeAsync();
            throw;
        }
    }

    public static Task<string?> CancelledCodeAsync(AppDbContext db, int projectId, CancellationToken ct) =>
        db.OperationalProjects.AsNoTracking()
            .Where(project => project.Id == projectId && project.Status == OperationalProjectStatus.Cancelled)
            .Select(project => project.Code)
            .SingleOrDefaultAsync(ct);

    /// <summary>Refuses a record action on a cancelled project; its records are only read or closed out.</summary>
    public static async Task EnsureNotCancelledAsync(AppDbContext db, int projectId, CancellationToken ct)
    {
        if (await CancelledCodeAsync(db, projectId, ct) is { } code)
            throw ProjectCancelledException.RecordAction(code);
    }

    internal static async Task AcquireResourceAsync(
        AppDbContext db, string resource, string busyMessage, CancellationToken ct)
    {
        var result = new SqlParameter("@lockResult", SqlDbType.Int)
        {
            Direction = ParameterDirection.Output,
        };
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            EXEC {result} = sys.sp_getapplock
                @Resource = {resource},
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = 15000;
            """, ct);
        if ((int)result.Value < 0)
            throw new CrmConcurrencyException(busyMessage);
    }
}

public sealed class ProjectCancelledException(string message, string code, string projectCode) : Exception(message)
{
    public string Code => code;
    public IReadOnlyDictionary<string, object> Params { get; } =
        new Dictionary<string, object> { ["projectCode"] = projectCode };

    public static ProjectCancelledException RecordAction(string projectCode) => new(
        $"Dự án {projectCode} đã hủy. Hồ sơ chỉ còn xem hoặc kết thúc.",
        "PROJECT_CANCELLED_RECORD_ACTION", projectCode);

    public static ProjectCancelledException Contract(string projectCode) => new(
        $"Dự án {projectCode} đã hủy. Chọn Dự án khác để tạo hoặc chuyển hợp đồng.",
        "PROJECT_CANCELLED_CONTRACT", projectCode);
}
