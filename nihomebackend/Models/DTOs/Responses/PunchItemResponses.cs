namespace NihomeBackend.Models.DTOs.Responses;

public class PunchItemResponse
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public string? OperationalProjectCode { get; set; }
    public string? OperationalProjectName { get; set; }
    public int? DesignProjectId { get; set; }
    public string? DesignProjectCode { get; set; }
    public string? DesignProjectName { get; set; }

    public string PunchCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Location { get; set; }
    public string Severity { get; set; } = "Medium";
    public string Status { get; set; } = "Open";
    public string RootCause { get; set; } = "Unclassified";
    public int? ResponsibleDesignUserId { get; set; }
    public string? ResponsibleDesignUserName { get; set; }
    public string? RootCauseNote { get; set; }
    public DateTime? RootCauseConfirmedAt { get; set; }
    public int? RootCauseConfirmedByUserId { get; set; }
    public string? RootCauseConfirmedByName { get; set; }

    public int? AssigneeUserId { get; set; }
    public string? AssigneeName { get; set; }
    public DateOnly? Deadline { get; set; }

    public string? ResolutionNote { get; set; }
    public int ReopenCount { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public int? VerifiedByUserId { get; set; }
    public string? VerifiedByName { get; set; }

    public string? Note { get; set; }

    /// <summary>Server-computed: Deadline &lt; today &amp; not Verified/Cancelled.</summary>
    public bool IsOverdue => OverdueDays > 0;
    public int OverdueDays { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class PunchItemListResponse
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<PunchItemResponse> Items { get; set; } = new();
    public Dictionary<string, int> StatusCounts { get; set; } = new();
    public int OverdueCount { get; set; }
}

public class PunchItemBulkDeleteResponse
{
    public int Requested { get; set; }
    public int Deleted { get; set; }
    public List<PunchItemBulkDeleteFailure> Failures { get; set; } = new();
}

public class PunchItemBulkDeleteFailure
{
    public int Id { get; set; }
    public string PunchCode { get; set; } = string.Empty;
    /// <summary>Error code the screen translates; empty when only the message applies.</summary>
    public string? Code { get; set; }
    public string Message { get; set; } = string.Empty;
}

public class PunchEvidenceResponse
{
    public bool Locked { get; set; }
    public List<PunchEvidenceFileResponse> Files { get; set; } = [];
    public List<PunchPinResponse> Pins { get; set; } = [];
    /// <summary>Released drawings in force, the only ones a new pin may use.</summary>
    public List<ConstructionDrawingResponse> Drawings { get; set; } = [];
}

public class PunchEvidenceFileResponse
{
    public int Id { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long Size { get; set; }
    public int ReopenCycle { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedByName { get; set; }
    public string SyncStatus { get; set; } = string.Empty;
}

public class PunchPinResponse
{
    public int Id { get; set; }
    public int IfcReleaseItemId { get; set; }
    public int Page { get; set; }
    public decimal X { get; set; }
    public decimal Y { get; set; }
    public int ReopenCycle { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedByName { get; set; }
    /// <summary>Null when the caller may not see the drawing's design dossier.</summary>
    public ConstructionDrawingResponse? Drawing { get; set; }
}
