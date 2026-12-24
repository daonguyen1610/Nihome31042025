namespace NihomeBackend.Models.DTOs.Responses;

public sealed class LegalActivationPreviewResponse
{
    public int ContractId { get; set; }
    public int OperationalProjectId { get; set; }
    public string ProjectCode { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public int ProjectManagerUserId { get; set; }
    public bool Eligible { get; set; }
    public bool AlreadyActivated { get; set; }
    public int? ExistingWorkPackageId { get; set; }
    public string? WorkPackageRowVersion { get; set; }
    public int? ExistingLegalLeadUserId { get; set; }
    public DateTime? ExistingPlannedStart { get; set; }
    public DateTime? ExistingPlannedEnd { get; set; }
    public LegalChecklistTemplateResponse? AppliedTemplate { get; set; }
    public DateTime? TemplateAppliedAt { get; set; }
    public int? TemplateAppliedByUserId { get; set; }
    public List<LegalChecklistTemplateResponse> Templates { get; set; } = new();
    public string? ReasonCode { get; set; }
    public string? Message { get; set; }
    public List<LegalOptionResponse> ProjectTypes { get; set; } = new();
    public List<LegalOptionResponse> ScaleBands { get; set; } = new();
    public List<LegalPermitTypeOptionResponse> PermitTypes { get; set; } = new();
    public List<LegalProjectMemberOptionResponse> ProjectMembers { get; set; } = new();
}

public sealed record LegalOptionResponse(string Code, string Name);

public sealed record LegalChecklistOptionsResponse(
    List<LegalOptionResponse> ProjectTypes,
    List<LegalOptionResponse> ScaleBands,
    List<LegalPermitTypeOptionResponse> PermitTypes);

public sealed class LegalPermitTypeOptionResponse
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string EditVersion { get; set; } = string.Empty;
    public string? RequiredDocuments { get; set; }
    public string? RequiredDocumentsEn { get; set; }
    public string? RequiredDocumentsZh { get; set; }
    public string? RequiredDocumentsJa { get; set; }
    public int? ProcessingDays { get; set; }
    public bool AlreadyExists { get; set; }
    public bool RequiresSetup { get; set; }
}

public sealed class LegalProjectMemberOptionResponse
{
    public int UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public int RoleGroupId { get; set; }
    public string RoleGroupCode { get; set; } = string.Empty;
    public string RoleCode { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;
    public string? RoleLabelKey { get; set; }
    public string? DepartmentLabelKey { get; set; }
    public bool CanLeadLegal { get; set; }
}

public sealed class LegalActivationResultResponse
{
    public ContractResponse Contract { get; set; } = new();
    public int WorkPackageId { get; set; }
    public List<int> PermitIds { get; set; } = new();
    public bool ReusedExistingPackage { get; set; }
}
