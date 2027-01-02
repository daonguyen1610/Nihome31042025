namespace NihomeBackend.Models.DTOs.Responses;

public sealed record MaterialSampleSummaryResponse(
    int Id, string Code, string Summary, int LineCount, string Brand, string Origin, string Status,
    DateOnly? NeedByDate, int? DaysUntilReply, int LateDays, string? Recipient, DateOnly? ResultDate, int? PassedCount,
    bool SampleOverdue = false);

public sealed record MaterialSampleResponse(
    int Id, int OperationalProjectId, int Number, string Code, string Summary,
    int LineCount, DateOnly? NeedByDate, string Status, int LateDays, int? DaysUntilReply,
    string? CancelReason,
    DateTime? CancelledAt, int CreatedByUserId, string CreatedByName, DateTime CreatedAt,
    DateTime UpdatedAt, string RowVersion, IReadOnlyList<MaterialSampleLineResponse> Lines,
    IReadOnlyList<MaterialSampleRoundResponse> Rounds,
    int? SampleBuyerUserId = null, string? SampleBuyerName = null, DateOnly? SampleNeededOn = null,
    bool SampleOverdue = false);

public sealed record MaterialSampleBuyerOption(int Id, string Name);

public sealed record MaterialSampleLineResponse(
    int Id, int LineNumber, string? MaterialCode, string Name,
    string Specification, string Brand, string Origin, string Supplier, string UsageLocation,
    string? Note, DateOnly? ContractStartDate, DateOnly? PlannedSubmitDate,
    IReadOnlyList<MaterialSampleBoqLineResponse> BoqLines, bool Passed);

public sealed record MaterialSampleRoundResponse(
    int Id, int Round, DateOnly SubmittedDate, string Recipient,
    DateOnly NeedByDate, string? Result, DateOnly? ResultDate, string SubmittedByName,
    string? ResultRecordedByName, DateTime? ResultRecordedAt,
    IReadOnlyList<MaterialSampleRoundLineResponse> Lines, IReadOnlyList<MaterialSampleFileResponse> Files,
    MaterialSampleConfirmationResponse? Confirmation);

public sealed record MaterialSampleRoundLineResponse(
    int Id, int LineNumber, string? MaterialCode, string Name,
    string Specification, string Brand, string Origin, string Supplier, string UsageLocation,
    string? Note, DateOnly? ContractStartDate, DateOnly? PlannedSubmitDate, string BoqItemCodes,
    string? Result, string? ResultComment);

public sealed record MaterialSampleWarning(
    int SampleId, string Code, string Status, int LineId, int LineNumber,
    string? MaterialCode, string Name, string? LatestResult);

public sealed record MaterialSampleBoqLineResponse(int ProjectBoqLineId, string ItemCode, string Description, string Unit);

public sealed record MaterialSampleBoqLineOption(int Id, string ItemCode, string Description, string Unit);

public sealed record MaterialSampleFileResponse(int Id, string FileName, long FileSize, string? ContentType);

public sealed record MaterialSampleConfirmationResponse(string FileName, long FileSize, string? ContentType);
