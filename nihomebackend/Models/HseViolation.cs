namespace NihomeBackend.Models;

public sealed class HseViolation : IConcurrencyTracked, ISiteArchivableRecord
{
    public DateTime? ArchivedAt { get; set; }
    public int? ArchivedByUserId { get; set; }
    public string? ArchiveReason { get; set; }
    public DateTime? RestoreUntil { get; set; }

    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public string Code { get; set; } = string.Empty;
    public string OfflineClientId { get; set; } = string.Empty;
    public DateTime OccurredAt { get; set; }
    public string Location { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public HseViolationSeverity Severity { get; set; } = HseViolationSeverity.Low;
    public HseRecordType RecordType { get; set; }
    public HseIncidentKinds IncidentKinds { get; set; }
    public int? SeriouslyInjuredCount { get; set; }
    public string? IncidentCause { get; set; }
    public DateTime? AlertSentAt { get; set; }
    public int AlertRecipientCount { get; set; }
    public int AlertFailedCount { get; set; }
    /// <summary>An incident is serious once any kind is ticked; severity alone never makes it so.</summary>
    public bool IsSerious => IncidentKinds != HseIncidentKinds.None;
    public string Description { get; set; } = string.Empty;
    public string? RegulatoryReference { get; set; }
    public string EvidenceDocumentsJson { get; set; } = "[]";
    public int ResponsibleSiteUserId { get; set; }
    public ApplicationUser ResponsibleSiteUser { get; set; } = null!;
    public int? RemediationOwnerUserId { get; set; }
    public ApplicationUser? RemediationOwnerUser { get; set; }
    public DateTime? RemediationDeadline { get; set; }
    public string? RemediationNote { get; set; }
    public string? PenaltyReference { get; set; }
    public decimal? PenaltyAmount { get; set; }
    public HseViolationStatus Status { get; set; } = HseViolationStatus.Draft;
    /// <summary>Raised each time a fix is rejected, so proof from an earlier round does not count again.</summary>
    public int RemediationRound { get; set; }
    public DateTime? ReportedAt { get; set; }
    public int? ReportedByUserId { get; set; }
    public ApplicationUser? ReportedBy { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public int? ConfirmedByUserId { get; set; }
    public ApplicationUser? ConfirmedBy { get; set; }
    public DateTime? ClosedAt { get; set; }
    public int? ClosedByUserId { get; set; }
    public ApplicationUser? ClosedBy { get; set; }
    public string? DecisionReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
    public ApplicationUser CreatedBy { get; set; } = null!;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int UpdatedByUserId { get; set; }
    public ApplicationUser UpdatedBy { get; set; } = null!;
    public byte[] RowVersion { get; set; } = [];
    public List<HseViolationEvent> Events { get; set; } = [];
    public List<HseViolationEvidence> Evidences { get; set; } = [];
    public List<HseIncidentDeclaration> Declarations { get; set; } = [];
}

/// <summary>A declaration a serious incident owes, or why it owes none (FR-024a).</summary>
public sealed class HseIncidentDeclaration
{
    public int Id { get; set; }
    public int HseViolationId { get; set; }
    public HseViolation HseViolation { get; set; } = null!;
    public HseIncidentDuty Duty { get; set; }
    public string? DeclaredBy { get; set; }
    public string? ReceivingAgency { get; set; }
    public DateTime? DeclaredAt { get; set; }
    public string? ExemptionReason { get; set; }
    public int CreatedByUserId { get; set; }
    public ApplicationUser CreatedBy { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum HseRecordType
{
    Violation = 0,
    Incident = 1,
}

[Flags]
public enum HseIncidentKinds
{
    None = 0,
    Fatality = 1,
    SeriousInjury = 2,
    MachineryIncident = 4,
    StructureIncident = 8,
    FireExplosion = 16,
}

/// <summary>Each name matches the <see cref="HseEvidenceKind"/> that holds its files.</summary>
public enum HseIncidentDuty
{
    LabourDeclaration,
    MachineryDeclaration,
    StructureDeclaration,
    StructureWrittenReport,
    InvestigationMinutes,
}

public static class HseIncidentRules
{
    /// <summary>Law 84/2015/QH13 art. 34-35 and Decree 207/2026/ND-CP art. 45 and 50.</summary>
    public static IReadOnlyList<HseIncidentDuty> RequiredDuties(HseIncidentKinds kinds, int? seriouslyInjured)
    {
        var fatal = kinds.HasFlag(HseIncidentKinds.Fatality);
        var injured = kinds.HasFlag(HseIncidentKinds.SeriousInjury);
        var duties = new List<HseIncidentDuty>();
        // An unknown count may be two or more, so the employer declaration stays listed until it is known.
        if (fatal || (injured && seriouslyInjured is null or >= 2))
            duties.Add(HseIncidentDuty.LabourDeclaration);
        else if (kinds.HasFlag(HseIncidentKinds.MachineryIncident))
            duties.Add(HseIncidentDuty.MachineryDeclaration);
        if (kinds.HasFlag(HseIncidentKinds.StructureIncident))
        {
            duties.Add(HseIncidentDuty.StructureDeclaration);
            duties.Add(HseIncidentDuty.StructureWrittenReport);
        }
        if (fatal || injured) duties.Add(HseIncidentDuty.InvestigationMinutes);
        return duties;
    }

    /// <summary>A declaration counts once recorded or exempted; investigation minutes also count by their file.</summary>
    public static IReadOnlyList<HseIncidentDuty> PendingDuties(HseViolation record) =>
        RequiredDuties(record.IncidentKinds, record.SeriouslyInjuredCount)
            .Where(duty => !record.Declarations.Any(row => row.Duty == duty &&
                    (!string.IsNullOrWhiteSpace(row.ExemptionReason) || row.DeclaredAt >= record.OccurredAt)) &&
                !(duty == HseIncidentDuty.InvestigationMinutes &&
                    record.Evidences.Any(file => file.Kind == HseEvidenceKind.InvestigationMinutes)))
            .ToList();
}

public sealed class HseViolationEvent
{
    public int Id { get; set; }
    public int HseViolationId { get; set; }
    public HseViolation HseViolation { get; set; } = null!;
    public HseViolationEventType Type { get; set; }
    public HseViolationStatus? FromStatus { get; set; }
    public HseViolationStatus ToStatus { get; set; }
    public string? Reason { get; set; }
    public string SnapshotJson { get; set; } = "{}";
    public int CreatedByUserId { get; set; }
    public ApplicationUser CreatedBy { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class HseViolationEvidence
{
    public int Id { get; set; }
    public int HseViolationId { get; set; }
    public HseViolation HseViolation { get; set; } = null!;
    public long ProjectDocumentId { get; set; }
    public ProjectDocument ProjectDocument { get; set; } = null!;
    public string Sha256 { get; set; } = string.Empty;
    public HseEvidenceKind Kind { get; set; }
    public int Round { get; set; }
    public int CreatedByUserId { get; set; }
    public ApplicationUser CreatedBy { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum HseEvidenceKind
{
    Violation = 0,
    Remediation = 1,
    LabourDeclaration = 2,
    MachineryDeclaration = 3,
    StructureDeclaration = 4,
    StructureWrittenReport = 5,
    InvestigationMinutes = 6,
    FineDocument = 7,
}

public enum HseViolationStatus
{
    Draft = 0,
    Reported = 1,
    Confirmed = 2,
    Remediated = 3,
    Closed = 4,
    Rejected = 5,
    Cancelled = 6,
}

public enum HseViolationSeverity
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3,
}

public enum HseViolationEventType
{
    Created = 0,
    Transition = 1,
    Correction = 2,
    Declaration = 3,
}