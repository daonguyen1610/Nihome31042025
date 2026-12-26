namespace NihomeBackend.Models.DTOs.Responses;

public sealed record MaterialSampleResponse(
    int Id, int OperationalProjectId, int Number, string Code, string Name, string Specification, string Brand,
    string Origin, string Supplier, string UsageLocation, DateOnly? ContractStartDate, DateOnly? PlannedSubmitDate,
    DateOnly? NeedByDate, string Status, int LateDays, int? DaysUntilReply,
    string? CancelReason, DateTime? CancelledAt, int CreatedByUserId, string CreatedByName, DateTime CreatedAt,
    DateTime UpdatedAt, string RowVersion,
    IReadOnlyList<MaterialSampleBoqLineResponse> BoqLines, IReadOnlyList<MaterialSampleRoundResponse> Rounds);

public sealed record MaterialSampleBoqLineResponse(int ProjectBoqLineId, string ItemCode, string Description, string Unit);

public sealed record MaterialSampleRoundResponse(
    int Id, int Round, DateOnly SubmittedDate, string Recipient, DateOnly NeedByDate, string Name, string Specification,
    string Brand, string Origin, string Supplier, string UsageLocation, string BoqItemCodes, string? Result,
    DateOnly? ResultDate, string? ResultComment, string SubmittedByName, string? ResultRecordedByName,
    DateTime? ResultRecordedAt, IReadOnlyList<MaterialSampleFileResponse> Files, MaterialSampleConfirmationResponse? Confirmation);

public sealed record MaterialSampleFileResponse(int Id, string FileName, long FileSize, string? ContentType);

public sealed record MaterialSampleConfirmationResponse(string FileName, long FileSize, string? ContentType);

/// <summary>A line of the approved construction BOQ a slip can be linked to.</summary>
public sealed record MaterialSampleBoqLineOption(int Id, string ItemCode, string Description, string Unit);

/// <summary>Shown on a material request or resource request line whose BOQ item has a sample that is not approved yet.</summary>
public sealed record MaterialSampleWarning(int SampleId, string Code, string Name, string Status);
