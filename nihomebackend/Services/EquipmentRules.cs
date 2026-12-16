using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Infrastructure;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>A business-rule refusal with a stable code; the controller maps the code to an HTTP status.</summary>
public sealed class EquipmentException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>Limits and small rules of equipment management (M-12), kept in one place for the services and the model.</summary>
public static class EquipmentRules
{
    public const string Module = "proc.equipment";
    public const string ViewPermission = Module + ".view";
    public const string ManagePermission = Module + ".manage";
    public const string TransferPermission = Module + ".transfer";
    public const string ConfirmPermission = Module + ".confirm";
    public const string RequestPermission = Module + ".request";
    public const string HandlePermission = Module + ".handle";

    public const int MinCodeLength = 2;
    public const int MaxCodeLength = 30;
    public const int MaxNameLength = 200;
    public const int MaxSerialLength = 100;
    public const int MaxNoteLength = 500;
    public const int MaxDescriptionLength = 1000;
    public static readonly DateOnly MinDate = new(2000, 1, 1);
    public const int MinCycleMonths = 1;
    public const int MaxCycleMonths = 120;

    /// <summary>The next service day after a service done on <paramref name="doneOn"/> (FR-027).</summary>
    public static DateOnly NextDue(DateOnly doneOn, int cycleMonths) => doneOn.AddMonths(cycleMonths);

    public static bool IsOverdue(EquipmentStatus status, DateOnly? dueOn, DateOnly today) =>
        status != EquipmentStatus.Retired && dueOn is { } due && due < today;

    public static string PersonName(ApplicationUser user) => user.FullName ?? user.PhoneNumber;

    /// <summary>Who can be picked to confirm a receipt: they hold the right and can open the equipment page.</summary>
    public static async Task<IReadOnlySet<int>> ConfirmersAsync(AppDbContext db, IPermissionService permissions, CancellationToken ct)
    {
        var confirmers = (await permissions.ActiveHoldersAsync(db, ConfirmPermission, ct)).ToHashSet();
        confirmers.IntersectWith(await permissions.ActiveHoldersAsync(db, ViewPermission, ct));
        return confirmers;
    }

    private static readonly OperationalProjectStatus[] OpenProjectStatuses =
        [OperationalProjectStatus.Planning, OperationalProjectStatus.Active, OperationalProjectStatus.OnHold];

    public static IQueryable<OperationalProject> OpenProjects(AppDbContext db) =>
        db.OperationalProjects.AsNoTracking().Where(x => OpenProjectStatuses.Contains(x.Status));

    /// <summary>Staff who can hold a machine: active users, not the public-website accounts.</summary>
    public static IQueryable<ApplicationUser> ActiveStaff(AppDbContext db)
    {
        var websiteRole = SystemRoleCodes.User;
        return db.Users.AsNoTracking().Where(user => user.IsActive
            && (user.RoleEntity != null ? user.RoleEntity.Code != websiteRole : user.Role != UserRole.USER));
    }

    private static readonly EquipmentRequestStatus[] OpenRequestStatuses = [EquipmentRequestStatus.Open, EquipmentRequestStatus.InProgress];

    /// <summary>Requests still waiting or being worked on.</summary>
    public static IQueryable<EquipmentServiceRequest> OpenRequests(AppDbContext db) =>
        db.EquipmentServiceRequests.Where(x => OpenRequestStatuses.Contains(x.Status));

    /// <summary>
    /// Saves, and turns a clash on a unique index (one waiting transfer, one open request or one code) into the refusal
    /// the person can act on, so two people at once get the same answer as one after the other.
    /// </summary>
    public static async Task SaveAsync(AppDbContext db, string codeOnClash, string messageOnClash, CancellationToken ct)
    {
        try { await CrmConcurrency.SaveChangesAsync(db, ct); }
        catch (DbUpdateException ex) when (GlobalExceptionHandler.IsUniqueConstraintViolation(ex)) { throw Error(codeOnClash, messageOnClash); }
    }

    /// <summary>The place must be the company warehouse (no project) or a project that is not completed or cancelled.</summary>
    public static async Task EnsureOpenPlaceAsync(AppDbContext db, int? projectId, CancellationToken ct)
    {
        if (projectId is null) return;
        if (!await OpenProjects(db).AnyAsync(x => x.Id == projectId, ct))
            throw Error("EQUIPMENT_PLACE_INVALID", "Chọn kho công ty hoặc một dự án chưa hoàn thành, chưa hủy.");
    }

    public static EquipmentException Error(string code, string message) => new(code, message);

    public static void AddNotice(AppDbContext db, int recipientUserId, string titleKey, Equipment equipment, string refType, int refId, string? detail = null) =>
        db.Notifications.Add(new Notification
        {
            UserId = recipientUserId,
            Module = Module,
            Title = titleKey,
            Body = $"{equipment.Code} · {equipment.Name}{detail}",
            LinkUrl = $"/admin/equipment?id={equipment.Id}",
            RefEntityType = refType,
            RefEntityId = refId,
        });
}
