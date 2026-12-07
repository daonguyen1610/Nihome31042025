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
    public const string DossierForbiddenCode = "DESIGN_PROJECT_NOT_VIEWABLE";
    public const string DossierForbiddenMessage =
        "Bạn không xem được hồ sơ thiết kế này nên không gắn được. Chọn hồ sơ khác, bỏ trống, hoặc nhờ Chủ nhiệm thiết kế cấp quyền xem.";

    /// <summary>The person given a construction record must be an active account that can see its Project (team or view-all role).</summary>
    public static async Task RequireAssigneeAsync(IProjectAccessService access, int? userId, int operationalProjectId,
        string field, CancellationToken ct)
    {
        if (userId is { } id && !(await access.GetConstructionAssigneeIdsAsync(operationalProjectId, ct)).Contains(id))
            throw new ConstructionProjectKeyException(AssigneeOutsideProjectCode, field,
                "Người này không thuộc đội Dự án nên không xem được hồ sơ. Thêm vào đội ở trang Dự án, hoặc chọn người khác.");
    }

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
