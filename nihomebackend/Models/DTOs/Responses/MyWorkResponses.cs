namespace NihomeBackend.Models.DTOs.Responses;

public sealed class MyWorkResponse
{
    /// <summary>Today in the configured display time zone; the groups are computed against it.</summary>
    public DateOnly Today { get; set; }
    public int DueSoonDays { get; set; }
    public List<MyWorkItemResponse> Items { get; set; } = new();
}

public sealed class MyWorkItemResponse
{
    /// <summary>WorkTask, DesignTask or PunchItem (see <c>MyWorkSources</c>).</summary>
    public string Source { get; set; } = string.Empty;
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    /// <summary>The work package, design dossier or project the work belongs to.</summary>
    public string? ContainerCode { get; set; }
    public string? ContainerName { get; set; }
    /// <summary>Id of the work package for a work task; the status endpoints take it. Null for other sources.</summary>
    public int? ContainerId { get; set; }
    /// <summary>Base64 row version of a work task, for the status endpoints. Null for other sources.</summary>
    public string? RowVersion { get; set; }
    /// <summary>True for a work task that is not done until its assigner confirms it (Chờ xác nhận).</summary>
    public bool RequiresVerification { get; set; }
    /// <summary>True when the caller is the person who confirms or returns this task (the chosen approver or the package lead).</summary>
    public bool CanVerify { get; set; }
    public bool IsInternal { get; set; }
    /// <summary>Assigned (I do it), Created (I gave it to someone else) or Related (see <c>MyWorkRelations</c>).</summary>
    public string Relation { get; set; } = string.Empty;
    public string? AssigneeName { get; set; }
    public string Status { get; set; } = string.Empty;
    public bool IsOpen { get; set; }
    public int ProgressPercent { get; set; }
    public DateOnly? PlannedStart { get; set; }
    public DateOnly? PlannedEnd { get; set; }
    public bool IsToday { get; set; }
    /// <summary>Open and due today, the "Hôm nay" filter of My work (009-reports-kpi FR-031).</summary>
    public bool IsDueToday { get; set; }
    /// <summary>Open, not late and ahead of the plan for today (009-reports-kpi FR-030).</summary>
    public bool IsEarly { get; set; }
    /// <summary>A task the caller added for themselves, which they may edit (009-reports-kpi FR-032).</summary>
    public bool IsPersonal { get; set; }
    /// <summary>The note of a personal task; empty for other rows.</summary>
    public string? Note { get; set; }
    public bool IsDueSoon { get; set; }
    public bool IsOverdue { get; set; }
    public int? OverdueDays { get; set; }
    public string Priority { get; set; } = string.Empty;
    public bool IsPriority { get; set; }
    public string LinkUrl { get; set; } = string.Empty;
}

public sealed class DailyWorkReportResponse
{
    /// <summary>0 for a draft that has not been submitted yet.</summary>
    public int Id { get; set; }
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public DateOnly ReportDate { get; set; }
    public string? Proposals { get; set; }
    public string TomorrowPlan { get; set; } = string.Empty;
    public DateTime? SubmittedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? ReviewComment { get; set; }
    public string? ReviewedByName { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public bool CanEdit { get; set; }
    public bool CanReview { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    public List<DailyWorkReportItemResponse> Items { get; set; } = new();
}

public sealed class DailyWorkReportItemResponse
{
    public string? SourceType { get; set; }
    public int? SourceId { get; set; }
    public string Title { get; set; } = string.Empty;
    public int ProgressPercent { get; set; }
    public string? Note { get; set; }
}

public sealed class DepartmentDailyReportsResponse
{
    public DateOnly ReportDate { get; set; }
    public int DepartmentRoleGroupId { get; set; }
    public string DepartmentLabelKey { get; set; } = string.Empty;
    public List<DailyWorkReportResponse> Reports { get; set; } = new();
    /// <summary>Department members who have not reported for the day.</summary>
    public List<DailyReportMemberResponse> MissingMembers { get; set; } = new();
}

public sealed class DailyReportMemberResponse
{
    public int UserId { get; set; }
    public string Name { get; set; } = string.Empty;
}

/// <summary>Where a record waiting for the caller's decision comes from. The client labels each one.</summary>
public static class PendingApprovalSources
{
    public const string Quote = "Quote";
    public const string ContractReview = "ContractReview";
    public const string OpportunityAssessment = "OpportunityAssessment";
    public const string ContractAppendix = "ContractAppendix";
    public const string TenderStage = "TenderStage";
    public const string InputPriceOffer = "InputPriceOffer";
    public const string FinanceReview = "FinanceReview";
    public const string WorkPackageBoq = "WorkPackageBoq";
    public const string TaskConfirmation = "TaskConfirmation";
    public const string BoqRevision = "BoqRevision";
    public const string MaterialRequest = "MaterialRequest";
    public const string RfqSelection = "RfqSelection";
    public const string MaterialRequestSiteCheck = "MaterialRequestSiteCheck";
    public const string ResourceRequestSiteCheck = "ResourceRequestSiteCheck";
    public const string ResourceRequestApproval = "ResourceRequestApproval";
    public const string VariationOrderCheck = "VariationOrderCheck";
    public const string VariationOrder = "VariationOrder";
    public const string ScheduleExtension = "ScheduleExtension";
    public const string QaQcSiteCheck = "QaQcSiteCheck";
    public const string QaQcCmReview = "QaQcCmReview";
    public const string DesignTask = "DesignTask";
    public const string DesignReview = "DesignReview";
    public const string QuantityPlan = "QuantityPlan";
    public const string QsBatch = "QsBatch";
    public const string CmPreparationChange = "CmPreparationChange";
    public const string HseFine = "HseFine";
    public const string CmSchedule = "CmSchedule";
    public const string ProjectSchedule = "ProjectSchedule";
    public const string PermitExemption = "PermitExemption";
    public const string IfcRelease = "IfcRelease";
    public const string HrRequest = "HrRequest";
    public const string ProjectClosure = "ProjectClosure";
    public const string PaymentBatch = "PaymentBatch";
    public const string EquipmentTransfer = "EquipmentTransfer";
    /// <summary>Handling a PH-12 ticket for its handler (#748): a delegation source, never an approval that waits.</summary>
    public const string Complaint = "Complaint";
}

/// <summary>One record that waits for the caller to decide it now.</summary>
public sealed class PendingApprovalItemResponse
{
    public string Source { get; set; } = string.Empty;
    /// <summary>Id of the record in its own table (a work task for a confirmation).</summary>
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? ProjectCode { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public string? SubmittedByName { get; set; }
    /// <summary>Name of the step the caller decides, when the flow has named steps.</summary>
    public string? StepName { get; set; }
    /// <summary>Translation key of the step, for a flow whose steps are fixed in the product (tender stages).</summary>
    public string? StepNameKey { get; set; }
    /// <summary>True for a task the assigner confirms, which is not an approval flow ("Chờ tôi xác nhận").</summary>
    public bool IsConfirmation { get; set; }
    /// <summary>Set when the caller decides it as a delegate: the approver they act for ("Duyệt thay ...").</summary>
    public string? OnBehalfOfUserName { get; set; }
    public string LinkUrl { get; set; } = string.Empty;
}

public sealed class PendingApprovalsResponse
{
    public List<PendingApprovalItemResponse> Items { get; set; } = new();
}
