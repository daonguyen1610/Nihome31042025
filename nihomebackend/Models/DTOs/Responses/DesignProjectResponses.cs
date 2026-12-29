namespace NihomeBackend.Models.DTOs.Responses;

/// <summary>Detail-page shape for a <see cref="Models.DesignProject"/>.</summary>
public class DesignProjectResponse
{
    public int Id { get; set; }
    public int? OperationalProjectId { get; set; }
    public string ProjectCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    public int CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public bool CustomerArchived { get; set; }

    public int? ContractId { get; set; }
    public string? ContractNumber { get; set; }

    public int? DesignManagerUserId { get; set; }
    public string? DesignManagerName { get; set; }
    public int? ProjectManagerUserId { get; set; }
    public string? ProjectManagerName { get; set; }

    public int? DesignLeadUserId { get; set; }
    public string? DesignLeadName { get; set; }

    public DateTime? StartDate { get; set; }
    public DateTime? Deadline { get; set; }
    /// <summary>Days the deadline lies after the project's contract end (M-04); null when it does not. A warning only.</summary>
    public int? DeadlineDaysPastContract { get; set; }

    /// <summary>Enum name — Concept / BasicDesign / ShopDrawing / Completed.</summary>
    public string CurrentStage { get; set; } = string.Empty;
    /// <summary>Enum name — Active / OnHold / Completed / Cancelled.</summary>
    public string Status { get; set; } = string.Empty;
    public string? ClosedReason { get; set; }
    public DateTime? ClosedAt { get; set; }

    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>
    /// Effective dossier rights of the caller on this project (per-member
    /// matrix). Only populated on the detail endpoint.
    /// </summary>
    public DesignProjectMemberPermissionsResponse? EffectivePermissions { get; set; }

    /// <summary>Detail read only: the caller holds a team right to create review files on the whole dossier.</summary>
    public bool? CanSubmitReviews { get; set; }

    /// <summary>Detail read only: false when the caller works on some disciplines only, so IFC releases are hidden.</summary>
    public bool? SeesWholeDossier { get; set; }
}

/// <summary>Slimmed-down row used by the NIH-113 list view.</summary>
public class DesignProjectListItemResponse
{
    public int Id { get; set; }
    public int? OperationalProjectId { get; set; }
    public string ProjectCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    public int CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public bool CustomerArchived { get; set; }

    public int? ContractId { get; set; }
    public string? ContractNumber { get; set; }

    public int? DesignManagerUserId { get; set; }
    public string? DesignManagerName { get; set; }
    public int? ProjectManagerUserId { get; set; }
    public string? ProjectManagerName { get; set; }

    public int? DesignLeadUserId { get; set; }
    public string? DesignLeadName { get; set; }

    public DateTime? StartDate { get; set; }
    public DateTime? Deadline { get; set; }

    public string CurrentStage { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;

    public DateTime UpdatedAt { get; set; }
}

public class DesignProjectListResponse
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<DesignProjectListItemResponse> Items { get; set; } = new();
}

public sealed record EnsureDesignProjectResult(
    DesignProjectResponse DesignProject,
    bool Created);
