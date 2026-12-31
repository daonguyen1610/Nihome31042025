using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>A construction record cannot be placed on a Project (Q-16); the code and field tell the screen what to fix.</summary>
public class ConstructionProjectKeyException(string code, string field, string message) : Exception(message)
{
    public string Code { get; } = code;
    public string Field { get; } = field;
}

/// <summary>A design dossier that is not attached to a Project cannot own construction records (Q-16).</summary>
public sealed class DesignProjectWithoutProjectException() : ConstructionProjectKeyException(ErrorCode, "designProjectId",
    "Hồ sơ thiết kế này chưa gắn Dự án. Mở Hồ sơ thiết kế, chọn Dự án cho hồ sơ rồi lập lại hồ sơ thi công.")
{
    public const string ErrorCode = "DESIGN_PROJECT_WITHOUT_PROJECT";
}

public static class ConstructionProjectKey
{
    public const string OtherProjectCode = "DESIGN_PROJECT_OTHER_PROJECT";
    public const string ProjectRequiredCode = "CONSTRUCTION_PROJECT_REQUIRED";
    public const string AssigneeOutsideProjectCode = "CONSTRUCTION_ASSIGNEE_OUTSIDE_PROJECT";
    public const string AssigneeWithoutTaskViewCode = "CONSTRUCTION_ASSIGNEE_NO_TASK_VIEW";
    public const string TasksView = "construction.tasks.view";
    public const string DossierForbiddenCode = "DESIGN_PROJECT_NOT_VIEWABLE";
    public const string RecordLockedCode = "CONSTRUCTION_RECORD_LOCKED";
    public const string DossierNotFoundCode = "DESIGN_PROJECT_NOT_FOUND";
    public const string NotOnTeamCode = "CONSTRUCTION_PROJECT_NOT_ON_TEAM";
    public const string ProjectsViewAll = "operations.projects.view.all";
    public const string AcceptanceViewAll = "construction.acceptance.view.all";
    public const string HandoverViewAll = "construction.handover.view.all";
    public const string HandoverManageAll = "construction.handover.manage.all";

    /// <summary>
    /// The permission that sees records of every Project: each module keeps its own for acceptance (also used by
    /// as-built) and handover; the other construction records use the Project one (owner decision 2026-12-08).
    /// </summary>
    public static string ViewAllPermission(ConstructionRecordType recordType) => recordType switch
    {
        ConstructionRecordType.AcceptanceRecord or ConstructionRecordType.AsBuiltDocument => AcceptanceViewAll,
        ConstructionRecordType.HandoverRecord => HandoverViewAll,
        _ => ProjectsViewAll,
    };

    public const string DossierForbiddenMessage =
        "Bạn không xem được hồ sơ thiết kế này nên không gắn được. Chọn hồ sơ khác, bỏ trống, hoặc nhờ Chủ nhiệm thiết kế cấp quyền xem.";

    /// <summary>The person given a construction record must be an active account that can see its Project (team or view-all role).</summary>
    public static async Task RequireAssigneeAsync(IProjectAccessService access, int? userId, int operationalProjectId,
        string field, CancellationToken ct, string? viewAllPermission = null)
    {
        if (userId is { } id &&
            !(await access.GetConstructionAssigneeIdsAsync(operationalProjectId, ct, viewAllPermission)).Contains(id))
            throw new ConstructionProjectKeyException(AssigneeOutsideProjectCode, field,
                "Người này không thuộc đội Dự án nên không xem được hồ sơ. Thêm vào đội ở trang Dự án, hoặc chọn người khác.");
    }

    /// <summary>
    /// Customer and contract a staged file of a construction record carries: the Project's customer, and the source
    /// dossier's contract when the record has a dossier.
    /// </summary>
    public static async Task<(int CustomerId, int? ContractId)> DocumentOwnersAsync(AppDbContext db,
        int operationalProjectId, int? designProjectId, CancellationToken ct)
    {
        var customerId = await db.OperationalProjects.AsNoTracking().Where(project => project.Id == operationalProjectId)
            .Select(project => project.CustomerId).SingleAsync(ct);
        var contractId = designProjectId is { } dossierId
            ? await db.DesignProjects.AsNoTracking().Where(dossier => dossier.Id == dossierId)
                .Select(dossier => dossier.ContractId).SingleOrDefaultAsync(ct)
            : null;
        return (customerId, contractId);
    }

    /// <summary>Only the Project team creates records there, unless the caller sees every Project.</summary>
    public static async Task RequireTeamMemberAsync(AppDbContext db, int userId, int operationalProjectId, bool canSeeAll,
        CancellationToken ct)
    {
        if (!canSeeAll && !await ProjectAccessService.TeamProjects(db, userId).AnyAsync(project => project.Id == operationalProjectId, ct))
            throw new ConstructionProjectKeyException(NotOnTeamCode, "operationalProjectId",
                "Bạn không thuộc đội của Dự án đã chọn. Chọn Dự án có bạn trong đội, hoặc nhờ PM thêm bạn vào đội.");
    }

    /// <summary>The source dossier a new construction record names, or null when it names none.</summary>
    public static async Task<DesignProject?> FindDossierAsync(AppDbContext db, int? designProjectId, CancellationToken ct) =>
        designProjectId is not { } dossierId ? null
            : await db.DesignProjects.FirstOrDefaultAsync(dossier => dossier.Id == dossierId, ct)
              ?? throw new ConstructionProjectKeyException(DossierNotFoundCode, "designProjectId",
                  "Không tìm thấy hồ sơ thiết kế này. Tải lại trang rồi chọn hồ sơ khác, hoặc bỏ trống.");

    /// <summary>The Project that a new construction record belongs to, taken from its design dossier.</summary>
    public static int Require(DesignProject dossier) =>
        dossier.OperationalProjectId ?? throw new DesignProjectWithoutProjectException();

    /// <summary>
    /// The Project of a new construction record: the one asked for, or the source dossier's when only a dossier is
    /// given (the route used before Q-16). A source dossier must belong to that Project.
    /// </summary>
    public static async Task<int> ResolveAsync(AppDbContext db, int? operationalProjectId, DesignProject? dossier,
        CancellationToken ct)
    {
        if (dossier is not null)
        {
            var dossierProjectId = Require(dossier);
            if (operationalProjectId.HasValue && operationalProjectId.Value != dossierProjectId)
                throw new ConstructionProjectKeyException(OtherProjectCode, "designProjectId",
                    "Hồ sơ thiết kế nguồn thuộc Dự án khác. Chọn hồ sơ thiết kế của Dự án này, hoặc bỏ trống.");
            return dossierProjectId;
        }
        if (operationalProjectId is { } projectId &&
            await db.OperationalProjects.AnyAsync(project => project.Id == projectId, ct))
            return projectId;
        throw new ConstructionProjectKeyException(ProjectRequiredCode, "operationalProjectId",
            "Chọn Dự án cho hồ sơ thi công (ví dụ PJ-2026-0001).");
    }
}

/// <summary>Two people created a record in the same Project at once and got the same automatic code; sending again gets the next code.</summary>
public sealed class ConstructionCodeConflictException() : Exception(
    "Mã này vừa được người khác dùng trong cùng Dự án. Gửi lại để nhận mã tiếp theo.")
{
    public const string ErrorCode = "CONSTRUCTION_CODE_CONFLICT";
}

/// <summary>Where the app opens one site task.</summary>
public static class ConstructionTaskLinks
{
    public static string Of(int operationalProjectId, int taskId) =>
        $"/admin/construction/cm/schedule?tab=tasks&projectId={operationalProjectId}&taskId={taskId}";
}
