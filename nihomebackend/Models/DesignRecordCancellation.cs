namespace NihomeBackend.Models;

/// <summary>Limits and error codes of cancelling a design record (N-03).</summary>
public static class DesignRecordCancellation
{
    public const int MaxReasonLength = 1000;

    public const string ReasonRequired = "DESIGN_CANCEL_REASON_REQUIRED";
    public const string ReasonTooLong = "DESIGN_CANCEL_REASON_TOO_LONG";
    public const string NotAllowed = "DESIGN_CANCEL_NOT_ALLOWED";
    public const string AlreadySent = "DESIGN_CANCEL_ALREADY_SENT";
    public const string SubmittedInternally = "DESIGN_CANCEL_SUBMITTED_INTERNAL";
    public const string AlreadyCancelled = "DESIGN_CANCEL_ALREADY_CANCELLED";
    public const string InIfcRelease = "DESIGN_CANCEL_IN_IFC";
    public const string StageLocked = "DESIGN_CANCEL_STAGE_LOCKED";
    public const string Conflict = "DESIGN_CANCEL_CONFLICT";
}
