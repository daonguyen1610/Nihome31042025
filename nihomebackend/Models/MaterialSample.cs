namespace NihomeBackend.Models;

/// <summary>
/// A slip asking the owner or the supervision consultant to approve the sample of one material
/// (NICON PH-06, form TC-M06) before it is bought. Each round of a slip keeps its own files, result
/// and a snapshot of the material data, so editing a failed slip never rewrites an earlier round.
/// </summary>
public sealed class MaterialSample : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    /// <summary>NICON sequence within the project (1, 2, 3…), shown as MV-01.</summary>
    public int Number { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Specification { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public string Origin { get; set; } = string.Empty;
    public string Supplier { get; set; } = string.Empty;
    public string UsageLocation { get; set; } = string.Empty;
    public DateTime? ContractStartDate { get; set; }
    public DateTime? PlannedSubmitDate { get; set; }
    /// <summary>Ngày cần có ý kiến. Empty while Draft; copied into each round when submitted.</summary>
    public DateTime? NeedByDate { get; set; }
    public MaterialSampleStatus Status { get; set; } = MaterialSampleStatus.Draft;
    public string? CancelReason { get; set; }
    public DateTime? CancelledAt { get; set; }
    public int? CancelledByUserId { get; set; }
    public int CreatedByUserId { get; set; }
    public ApplicationUser CreatedBy { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
    public List<MaterialSampleBoqLine> BoqLines { get; set; } = [];
    public List<MaterialSampleRound> Rounds { get; set; } = [];
}

/// <summary>A line of the approved construction BOQ the sample is for.</summary>
public sealed class MaterialSampleBoqLine
{
    public int Id { get; set; }
    public int MaterialSampleId { get; set; }
    public MaterialSample MaterialSample { get; set; } = null!;
    public int ProjectBoqLineId { get; set; }
    public ProjectBoqLine ProjectBoqLine { get; set; } = null!;
}

/// <summary>One submission to the owner or consultant, with its result once they answer.</summary>
public sealed class MaterialSampleRound
{
    public int Id { get; set; }
    public int MaterialSampleId { get; set; }
    public MaterialSample MaterialSample { get; set; } = null!;
    /// <summary>1, 2, 3… within the slip.</summary>
    public int Round { get; set; }
    public DateTime SubmittedDate { get; set; }
    public MaterialSampleRecipient Recipient { get; set; }
    public DateTime? ContractStartDate { get; set; }
    public DateTime? PlannedSubmitDate { get; set; }
    public DateTime NeedByDate { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Specification { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public string Origin { get; set; } = string.Empty;
    public string Supplier { get; set; } = string.Empty;
    public string UsageLocation { get; set; } = string.Empty;
    /// <summary>BOQ item codes linked when this round was submitted, comma separated.</summary>
    public string BoqItemCodes { get; set; } = string.Empty;
    public MaterialSampleResult? Result { get; set; }
    public DateTime? ResultDate { get; set; }
    public string? ResultComment { get; set; }
    public string? ConfirmationFilePath { get; set; }
    public string? ConfirmationFileName { get; set; }
    public long? ConfirmationFileSize { get; set; }
    public string? ConfirmationContentType { get; set; }
    public int SubmittedByUserId { get; set; }
    public ApplicationUser SubmittedBy { get; set; } = null!;
    public int? ResultRecordedByUserId { get; set; }
    public ApplicationUser? ResultRecordedBy { get; set; }
    public DateTime? ResultRecordedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<MaterialSampleFile> Files { get; set; } = [];
}

/// <summary>A photo or certificate sent with a round.</summary>
public sealed class MaterialSampleFile
{
    public int Id { get; set; }
    public int MaterialSampleRoundId { get; set; }
    public MaterialSampleRound Round { get; set; } = null!;
    public string FilePath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public string? ContentType { get; set; }
}

public enum MaterialSampleStatus
{
    Draft = 0,
    Submitted = 1,
    Passed = 2,
    PassedWithComments = 3,
    Failed = 4,
    Cancelled = 5,
}

public enum MaterialSampleRecipient
{
    Owner = 0,
    Consultant = 1,
}

public enum MaterialSampleResult
{
    Passed = 0,
    PassedWithComments = 1,
    Failed = 2,
}
