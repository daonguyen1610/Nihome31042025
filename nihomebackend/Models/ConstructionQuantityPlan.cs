namespace NihomeBackend.Models;

public enum QuantityPlanStatus { Draft, PendingApproval, Published, Discarded }

public sealed class ConstructionQuantityPlan : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    // Comparison table key. Zero identifies a project-wide BOQ without an owner contract.
    public int ContractId { get; set; }
    public int Version { get; set; }
    public QuantityPlanStatus Status { get; set; }
    public string? Reason { get; set; }
    public string? DecisionNote { get; set; }
    public DateOnly? LockedBeforeMonth { get; set; }
    public int CreatedByUserId { get; set; }
    public string EditorUserIds { get; set; } = string.Empty;
    public int? SubmittedByUserId { get; set; }
    public int? DecidedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SubmittedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<ConstructionQuantityPlanLine> Lines { get; set; } = [];
}

public sealed class ConstructionQuantityPlanLine
{
    public int Id { get; set; }
    public int ConstructionQuantityPlanId { get; set; }
    public ConstructionQuantityPlan ConstructionQuantityPlan { get; set; } = null!;
    public string ItemCode { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public DateOnly Month { get; set; }
    public decimal Quantity { get; set; }
}
