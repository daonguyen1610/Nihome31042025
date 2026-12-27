namespace NihomeBackend.Models;

public enum DriveAccessStatus
{
    Granting = 0,
    Granted = 1,
    External = 2,
    Revoking = 3,
    StillEffective = 4,
    Failed = 5,
}

/// <summary>
/// One person's access to one project category folder on Drive. No foreign keys: the row
/// outlives its project or user until the Drive permission is gone.
/// </summary>
public class ProjectDriveAccessGrant : IConcurrencyTracked
{
    public long Id { get; set; }
    public int OperationalProjectId { get; set; }
    public string ProjectCode { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public ProjectDocumentCategory Category { get; set; }
    public string DriveFolderId { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? PermissionId { get; set; }
    /// <summary>Ids already on the folder before the first create, separated by spaces.</summary>
    public string? IdsBeforeGrant { get; set; }
    public DriveAccessStatus Status { get; set; }
    public string? Error { get; set; }
    public int Attempts { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
}
