namespace NihomeBackend.Models.DTOs.Responses;

public sealed class ApprovalDelegationUseResponse
{
    public string Source { get; set; } = string.Empty;
    public int RecordId { get; set; }
    public string? RecordCode { get; set; }
    public string? RecordTitle { get; set; }
    public string? LinkUrl { get; set; }
    public string Action { get; set; } = string.Empty;
    public DateTime DecidedAt { get; set; }
}

/// <summary>One on-behalf decision in a record's history: "<c>DelegateName</c> duyệt thay <c>DelegatorName</c>".</summary>
public sealed class ApprovalDelegationRecordUseResponse
{
    public string Action { get; set; } = string.Empty;
    public DateTime DecidedAt { get; set; }
    public string DelegateName { get; set; } = string.Empty;
    public string DelegatorName { get; set; } = string.Empty;
}

/// <summary>A record the caller decides today for someone else.</summary>
public sealed class ApprovalDelegationOnBehalfResponse
{
    public string Source { get; set; } = string.Empty;

    /// <summary>The id the decide endpoint names (the work package for a finance review).</summary>
    public int RecordId { get; set; }

    public int DelegatorUserId { get; set; }
    public string DelegatorName { get; set; } = string.Empty;
}

public sealed class ApprovalDelegationResponse
{
    public int Id { get; set; }
    public int DelegatorUserId { get; set; }
    public string DelegatorName { get; set; } = string.Empty;
    public int DelegateUserId { get; set; }
    public string DelegateName { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }

    /// <summary>Empty means every source that supports delegation.</summary>
    public List<string> Sources { get; set; } = new();

    public string Reason { get; set; } = string.Empty;
    public string CreatedByName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokedByName { get; set; }

    /// <summary>Upcoming, Active, Ended or Revoked, against today in the company time zone.</summary>
    public string Status { get; set; } = string.Empty;

    public bool CanRevoke { get; set; }
    public List<ApprovalDelegationUseResponse> Uses { get; set; } = new();
}

public sealed class ApprovalDelegationListResponse
{
    public DateOnly Today { get; set; }

    /// <summary>The caller sees and creates delegations for everyone (administrator).</summary>
    public bool CanManageAll { get; set; }

    /// <summary>The approval sources a delegation can cover.</summary>
    public List<string> Sources { get; set; } = new();

    public List<ApprovalDelegationResponse> Items { get; set; } = new();

    /// <summary>More delegations exist than the newest <c>ApprovalDelegationService.ListLimit</c> returned.</summary>
    public bool HasMore { get; set; }
}

public sealed class ApprovalDelegationPersonResponse
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? RoleLabelKey { get; set; }
    public string? RoleName { get; set; }
    public int? DepartmentId { get; set; }
    public string? DepartmentLabelKey { get; set; }

    /// <summary>Set on delegation candidates: which kinds of work this person can receive from the delegator.</summary>
    public bool CanApprove { get; set; }
    public bool CanHandleComplaints { get; set; }
}
