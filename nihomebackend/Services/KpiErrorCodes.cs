namespace NihomeBackend.Services;

/// <summary>Stable codes of refused KPI operations; the frontend maps each to a translated message.</summary>
public static class KpiErrorCodes
{
    public const string PeriodInvalid = "KPI_PERIOD_INVALID";
    public const string SettingsMissing = "KPI_SETTINGS_MISSING";
    public const string CalculationFailed = "KPI_CALCULATION_FAILED";
    public const string NoPosition = "KPI_NO_POSITION";
    public const string NoIndicators = "KPI_NO_INDICATORS";
    public const string PeriodLocked = "KPI_PERIOD_LOCKED";

    public const string ShareInvalid = "KPI_SHARE_INVALID";
    public const string FloorInvalid = "KPI_FLOOR_INVALID";
    public const string CapInvalid = "KPI_CAP_INVALID";
    public const string LockDayInvalid = "KPI_LOCK_DAY_INVALID";
    public const string PaymentRunDayInvalid = "KPI_PAYMENT_RUN_DAY_INVALID";
    public const string PaymentRunHourInvalid = "KPI_PAYMENT_RUN_HOUR_INVALID";
    public const string RevisionReasonUnknown = "KPI_REVISION_REASON_UNKNOWN";
    public const string RoleUnknown = "KPI_ROLE_UNKNOWN";
    public const string RoleMappedElsewhere = "KPI_ROLE_MAPPED_ELSEWHERE";
    public const string NameInvalid = "KPI_NAME_INVALID";
    public const string MetricUnknown = "KPI_METRIC_UNKNOWN";
    public const string CatalogueItemUnknown = "KPI_CATALOGUE_ITEM_UNKNOWN";
    public const string CriterionUnknown = "KPI_CRITERION_UNKNOWN";
    public const string IndicatorUnknown = "KPI_INDICATOR_UNKNOWN";
    public const string WeightInvalid = "KPI_WEIGHT_INVALID";
    public const string WeightTotalInvalid = "KPI_WEIGHT_TOTAL_INVALID";
    public const string TargetInvalid = "KPI_TARGET_INVALID";
    public const string ZeroScoreValueRequired = "KPI_ZERO_SCORE_VALUE_REQUIRED";
    public const string ZeroScoreValueInvalid = "KPI_ZERO_SCORE_VALUE_INVALID";
    public const string ThresholdInvalid = "KPI_THRESHOLD_INVALID";
    public const string CriteriaWeightTotalInvalid = "KPI_CRITERIA_WEIGHT_TOTAL_INVALID";
    public const string RowVersionRequired = "KPI_ROW_VERSION_REQUIRED";

    public const string ReviewNotAllowed = "KPI_REVIEW_NOT_ALLOWED";
    public const string ReviewSelf = "KPI_REVIEW_SELF";
    public const string ReviewScoreInvalid = "KPI_REVIEW_SCORE_INVALID";
    public const string ReviewCriteriaMismatch = "KPI_REVIEW_CRITERIA_MISMATCH";

    public const string ExclusionReasonUnknown = "KPI_EXCLUSION_REASON_UNKNOWN";
    public const string ExclusionRecordUnknown = "KPI_EXCLUSION_RECORD_UNKNOWN";
    public const string ExclusionDuplicate = "KPI_EXCLUSION_DUPLICATE";
    public const string ExclusionSelfDecision = "KPI_EXCLUSION_SELF_DECISION";
    public const string ExclusionNotAllowed = "KPI_EXCLUSION_NOT_ALLOWED";
    public const string ExclusionDecided = "KPI_EXCLUSION_DECIDED";
    public const string ComplaintWindowClosed = "KPI_COMPLAINT_WINDOW_CLOSED";
    public const string ComplaintNotAllowed = "KPI_COMPLAINT_NOT_ALLOWED";
    public const string ComplaintResolved = "KPI_COMPLAINT_RESOLVED";
    public const string ComplaintDaysInvalid = "KPI_COMPLAINT_DAYS_INVALID";
    public const string LockComplaintOpen = "KPI_LOCK_COMPLAINT_OPEN";
    public const string LockExclusionPending = "KPI_LOCK_EXCLUSION_PENDING";

    public const string LockNoteRequired = "KPI_LOCK_NOTE_REQUIRED";
    public const string NotCalculated = "KPI_NOT_CALCULATED";
    public const string LockMonthNotEnded = "KPI_LOCK_MONTH_NOT_ENDED";
    public const string LockRecalculate = "KPI_LOCK_RECALCULATE";
    public const string LockMissingConfiguration = "KPI_LOCK_MISSING_CONFIGURATION";
    public const string LockDataError = "KPI_LOCK_DATA_ERROR";
    public const string LockReviewMissing = "KPI_LOCK_REVIEW_MISSING";
    public const string LockNoQuantitativeData = "KPI_LOCK_NO_QUANTITATIVE_DATA";
}
