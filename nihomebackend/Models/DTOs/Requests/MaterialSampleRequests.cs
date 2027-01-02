using Microsoft.AspNetCore.Mvc.ModelBinding;
namespace NihomeBackend.Models.DTOs.Requests;

/// <summary>
/// Creates or edits a material sample slip. Ids, dates and enums arrive as text and the service parses
/// them, so a bad value returns a stable <c>MATERIAL_SAMPLE_*</c> code instead of a model binding error.
/// </summary>
public sealed class MaterialSampleUpsertRequest : IConcurrencyRequest
{
    public List<MaterialSampleLineRequest>? Lines { get; set; }
    public int? SampleBuyerUserId { get; set; }
    public string? SampleNeededOn { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class MaterialSampleLineRequest
{
    public string? Id { get; set; }
    public string? MaterialCode { get; set; }
    public string? Name { get; set; }
    public string? Specification { get; set; }
    public string? Brand { get; set; }
    public string? Origin { get; set; }
    public string? Supplier { get; set; }
    public string? UsageLocation { get; set; }
    public string? Note { get; set; }
    public string? ContractStartDate { get; set; }
    public string? PlannedSubmitDate { get; set; }
    public List<string>? BoqLineIds { get; set; }
}

public sealed class MaterialSampleSubmitRequest : IConcurrencyRequest
{
    public string? SubmittedDate { get; set; }
    public string? Recipient { get; set; }
    public string? NeedByDate { get; set; }
    public List<IFormFile>? Files { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class MaterialSampleResultRequest : IConcurrencyRequest
{
    public List<MaterialSampleLineResultRequest>? Results { get; set; }

    // Set by the controller: model binding silently drops answers after a gap in the indices.
    [BindNever]
    public bool HasUnboundResults { get; set; }
    public string? ResultDate { get; set; }
    public IFormFile? Confirmation { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class MaterialSampleLineResultRequest
{
    public string? RoundLineId { get; set; }
    public string? Result { get; set; }
    public string? Comment { get; set; }
    public string? MaterialCode { get; set; }
}

public sealed class MaterialSampleCancelRequest : IConcurrencyRequest
{
    public string? Reason { get; set; }
    public string? RowVersion { get; set; }
}
