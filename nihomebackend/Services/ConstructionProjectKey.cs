using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>A design dossier that is not attached to a Project cannot own construction records (Q-16).</summary>
public sealed class DesignProjectWithoutProjectException() : Exception(
    "Hồ sơ thiết kế này chưa gắn Dự án. Mở Hồ sơ thiết kế, chọn Dự án cho hồ sơ rồi lập lại hồ sơ thi công.")
{
    public const string ErrorCode = "DESIGN_PROJECT_WITHOUT_PROJECT";
}

public static class ConstructionProjectKey
{
    /// <summary>The Project that a new construction record belongs to, taken from its design dossier.</summary>
    public static int Require(DesignProject dossier) =>
        dossier.OperationalProjectId ?? throw new DesignProjectWithoutProjectException();
}
