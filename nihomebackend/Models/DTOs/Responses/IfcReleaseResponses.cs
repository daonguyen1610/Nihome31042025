namespace NihomeBackend.Models.DTOs.Responses;

public class IfcReleaseResponse
{
    public int Id { get; set; }
    public int DesignProjectId { get; set; }
    public string? DesignProjectCode { get; set; }

    public string ReleaseNumber { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;

    public DateTime? ReleaseDate { get; set; }

    public int? IssuedByUserId { get; set; }
    public string? IssuedByName { get; set; }

    /// <summary>Enum name — Draft / PendingCheck / PendingApproval / Released / Cancelled.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>The reason given when the record was cancelled; null otherwise.</summary>
    public string? CancelReason { get; set; }

    public string? Note { get; set; }

    public List<IfcReleaseItemResponse> Items { get; set; } = new();
    public List<IfcReleaseRecipientResponse> Recipients { get; set; } = new();

    public string RowVersion { get; set; } = string.Empty;
    public IfcReleaseApprovalResponse Approval { get; set; } = new();
    public List<IfcReleaseDecisionResponse> Decisions { get; set; } = new();

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class IfcReleaseApprovalResponse
{
    public int? SubmittedByUserId { get; set; }
    public string? SubmittedByName { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public int? CurrentStepOrder { get; set; }
    public string? CurrentStepName { get; set; }
    public int? CurrentApproverUserId { get; set; }
    public string? CurrentApproverName { get; set; }
    public DateTime? DueAt { get; set; }
    public bool IsOverdue { get; set; }
    public List<IfcReleaseApprovalStepResponse> Steps { get; set; } = new();
    public bool CanSubmit { get; set; }
    public bool CanDecide { get; set; }
    public bool CanWithdraw { get; set; }
    public IfcReleaseWaitingBlockResponse? WaitingBlock { get; set; }
}

public class IfcReleaseApprovalStepResponse
{
    public int Order { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Approved / Current / Waiting.</summary>
    public string State { get; set; } = string.Empty;
    public int? ApproverUserId { get; set; }
    public string? ApproverName { get; set; }
    public DateTime? DecidedAt { get; set; }
}

public class IfcReleaseWaitingBlockResponse
{
    /// <summary>Missing / IsAuthor / AlreadyDecided / Inactive / NoPermission.</summary>
    public string Reason { get; set; } = string.Empty;
    public string StepName { get; set; } = string.Empty;
    public string? PersonName { get; set; }
}

public class IfcReleaseDecisionResponse
{
    public string Action { get; set; } = string.Empty;
    public int? StepOrder { get; set; }
    public string? StepName { get; set; }
    public int ActorUserId { get; set; }
    public string? ActorName { get; set; }
    public int? OnBehalfOfUserId { get; set; }
    public string? OnBehalfOfName { get; set; }
    public string? Reason { get; set; }
    public DateTime At { get; set; }
}

public class IfcReleaseApprovalChainResponse
{
    public List<IfcReleaseChainStepResponse> Steps { get; set; } = new();
    public List<IfcReleaseChainBlockerResponse> Blockers { get; set; } = new();
}

public class IfcReleaseChainStepResponse
{
    public int Order { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Permission { get; set; } = string.Empty;
    public int SlaHours { get; set; }
    public int? ApproverUserId { get; set; }
    public string? ApproverName { get; set; }
    public List<IfcReleaseChainCandidateResponse> Candidates { get; set; } = new();
}

public class IfcReleaseChainCandidateResponse
{
    public int UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? RoleLabelKey { get; set; }
    public string? RoleName { get; set; }
    public int? DepartmentId { get; set; }
    public string? DepartmentLabelKey { get; set; }
}

public class IfcReleaseChainBlockerResponse
{
    public string Code { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? StepName { get; set; }
    public string? PersonName { get; set; }
    /// <summary>For <c>APPROVAL_NO_HOLDER</c>: the translation key of the permission to grant.</summary>
    public string? Reason { get; set; }
}

public class IfcReleaseItemResponse
{
    public int Id { get; set; }
    public int ShopDrawingId { get; set; }
    public string? DrawingCode { get; set; }
    public string? Title { get; set; }
    public string? DisciplineCode { get; set; }
    public string? DisciplineLabel { get; set; }
    public string? Status { get; set; }
}

public class IfcReleaseRecipientResponse
{
    public int? RecipientUserId { get; set; }
    public int? AcknowledgedByUserId { get; set; }
    public string? AcknowledgedByName { get; set; }
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string RecipientTypeCode { get; set; } = string.Empty;
    public string? RecipientTypeLabel { get; set; }
    public DateTime? AcknowledgedAt { get; set; }
    public bool IsAcknowledged => AcknowledgedAt.HasValue;
    public string? AcknowledgementNote { get; set; }
}

public class IfcReleaseListResponse
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<IfcReleaseResponse> Items { get; set; } = new();
    public Dictionary<string, int> StatusCounts { get; set; } = new();
}
