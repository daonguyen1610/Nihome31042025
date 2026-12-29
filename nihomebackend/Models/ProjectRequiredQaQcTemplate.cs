namespace NihomeBackend.Models;

/// <summary>A QA/QC template the Project needs an approved dossier of before handover (005 FR-024).</summary>
public sealed class ProjectRequiredQaQcTemplate : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    /// <summary>The template version that was chosen. A dossier of any version of <see cref="TemplateCode"/> counts.</summary>
    public int QaQcTemplateId { get; set; }
    public QaQcTemplate QaQcTemplate { get; set; } = null!;
    public string TemplateCode { get; set; } = string.Empty;
    public int SelectedByUserId { get; set; }
    public DateTime SelectedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Set when construction starts, or by a later approval. Only an approved row blocks handover.</summary>
    public int? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? NotApplicableReason { get; set; }
    public int? NotApplicableRequestedByUserId { get; set; }
    public DateTime? NotApplicableRequestedAt { get; set; }
    public int? NotApplicableApprovedByUserId { get; set; }
    public DateTime? NotApplicableApprovedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
