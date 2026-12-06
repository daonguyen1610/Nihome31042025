namespace NihomeBackend.Models.DTOs.Requests;

/// <summary>
/// Creates or edits a material sample slip. Dates and enums arrive as text and the service parses
/// them, so a bad value returns a stable <c>MATERIAL_SAMPLE_*</c> code instead of a model binding error.
/// </summary>
public sealed class MaterialSampleUpsertRequest : IConcurrencyRequest
{
    public string? Name { get; set; }
    public string? Specification { get; set; }
    public string? Brand { get; set; }
    public string? Origin { get; set; }
    public string? Supplier { get; set; }
    public string? UsageLocation { get; set; }
    /// <summary>yyyy-MM-dd. Optional until the slip is submitted.</summary>
    public string? NeedByDate { get; set; }
    public List<int>? BoqLineIds { get; set; }
    public string? RowVersion { get; set; }
}

/// <summary>Submits a Draft or Failed slip to the owner or consultant. Multipart.</summary>
public sealed class MaterialSampleSubmitRequest : IConcurrencyRequest
{
    public string? SubmittedDate { get; set; }
    /// <summary>Owner or Consultant.</summary>
    public string? Recipient { get; set; }
    public string? NeedByDate { get; set; }
    public List<IFormFile>? Files { get; set; }
    public string? RowVersion { get; set; }
}

/// <summary>Records the answer of the owner or consultant with their confirmation file. Multipart.</summary>
public sealed class MaterialSampleResultRequest : IConcurrencyRequest
{
    /// <summary>Passed, PassedWithComments or Failed.</summary>
    public string? Result { get; set; }
    public string? ResultDate { get; set; }
    public string? Comment { get; set; }
    public IFormFile? Confirmation { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class MaterialSampleCancelRequest : IConcurrencyRequest
{
    public string? Reason { get; set; }
    public string? RowVersion { get; set; }
}
