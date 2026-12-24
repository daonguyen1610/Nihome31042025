namespace NihomeBackend.Models.DTOs.Responses;

/// <summary>Detail shape for a single permit checklist row.</summary>
public class PermitChecklistItemResponse
{
    public int Id { get; set; }

    public int OperationalProjectId { get; set; }
    public string? OperationalProjectCode { get; set; }
    public string? OperationalProjectName { get; set; }
    public int? DesignProjectId { get; set; }
    public string? DesignProjectCode { get; set; }
    public string? DesignProjectName { get; set; }

    public string PermitTypeCode { get; set; } = string.Empty;
    public string? ExemptionStatus { get; set; }
    public bool IsRequired { get; set; }
    public bool CanRemove { get; set; }
    /// <summary>Localised label resolved from master data (VD "Giấy phép xây dựng (GPXD)").</summary>
    public string? PermitTypeLabel { get; set; }

    public string? IssuingAgency { get; set; }

    public int? OwnerUserId { get; set; }
    public string? OwnerName { get; set; }

    public int? WorkTaskId { get; set; }
    public int? WorkPackageId { get; set; }
    public int? ApproverUserId { get; set; }
    public string? ApproverName { get; set; }
    public int ProgressPercent { get; set; }
    public string? WorkTaskStatus { get; set; }
    public string? WorkTaskRowVersion { get; set; }

    public DateTime? TargetDeadline { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? IssuedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }

    public string? SubmittedFilePath { get; set; }
    public string? IssuedFilePath { get; set; }

    public string Status { get; set; } = string.Empty;
    /// <summary>The current status and every status it may move to.</summary>
    public List<string> AllowedStatuses { get; set; } = new();

    public string? Note { get; set; }

    // ---- Derived risk hints (server-computed so the FE doesn't have to) ----

    /// <summary>True when <c>TargetDeadline &lt; now</c> and status is not Issued.</summary>
    public bool IsOverdue { get; set; }

    /// <summary>True when <c>TargetDeadline</c> is within 7 days and status is not Issued.</summary>
    public bool IsDueSoon { get; set; }

    /// <summary>True when the permit is Issued and <c>ExpiresAt</c> is within 30 days.</summary>
    public bool IsExpiringSoon { get; set; }

    /// <summary>Times the authority sent the permit back: moves to Bổ sung hồ sơ or Bị từ chối.</summary>
    public int ReturnCount { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class PermitChecklistListResponse
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<PermitChecklistItemResponse> Items { get; set; } = new();

    // Convenience aggregate for the BGD risk-overview card. Server computes
    // these across the *unfiltered* base so the FE always knows the true
    // company-wide risk regardless of what filter is currently active.
    public PermitChecklistRiskSummary Risk { get; set; } = new();
}

public class PermitChecklistRiskSummary
{
    public int Overdue { get; set; }
    public int DueSoon { get; set; }
    public int ExpiringSoon { get; set; }
    public int TotalOpen { get; set; }
}

public sealed class PermitChecklistHistoryResponse
{
    public long Id { get; set; }
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string SnapshotJson { get; set; } = string.Empty;
    public DateTime ChangedAt { get; set; }
    public int ChangedByUserId { get; set; }
    public string ChangedByName { get; set; } = string.Empty;
}

public sealed record PermitExemptionResponse(
    PermitExemptionDetail? Exemption, bool CanRequest, bool CanApprove, bool CanRevoke, bool GatesStart);

public sealed record PermitExemptionDetail(
    int Id, string Status, string Reason, string RequestedByName, DateTime RequestedAt,
    string? DecidedByName, DateTime? DecidedAt, string? DecisionNote,
    string? RevokedByName, DateTime? RevokedAt, string? RevokeNote);
