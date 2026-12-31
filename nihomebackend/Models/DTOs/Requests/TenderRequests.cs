using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public class CreateTenderRequest
{
    [Required]
    [StringLength(300, MinimumLength = 1)]
    public string Name { get; set; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int CustomerId { get; set; }
    public int? OperationalProjectId { get; set; }

    public DateTime? OpeningDate { get; set; }

    public DateTime? InvitationReceivedAt { get; set; }

    [StringLength(120)]
    public string? InvitationReference { get; set; }

    [StringLength(200)]
    public string? InvitationSource { get; set; }

    public int? InvitationReceivedByUserId { get; set; }

    [Url]
    [StringLength(1000)]
    public string? InvitationPortalUrl { get; set; }

    /// <summary>Submission deadline — must be strictly &gt; now on create.</summary>
    public DateTime? SubmissionDeadline { get; set; }

    /// <summary>Days before the deadline to remind (0 = on the day). Omit to keep the current value.</summary>
    [Range(0, ReminderDefaults.MaxDaysBefore)]
    public int? DeadlineReminderDays { get; set; }

    public int? PreparerUserId { get; set; }

    [StringLength(200)]
    public string? InfoSource { get; set; }

    [StringLength(4000)]
    public string? Note { get; set; }
}

/// <summary>
/// Rules per NIH-96: only Deadline / Preparer / Note may change while
/// Status = Preparing; other statuses accept Note only. The service
/// enforces those two lanes based on the tender's current status.
/// </summary>
public class UpdateTenderRequest
{
    private readonly HashSet<string> _specifiedFields = [];
    private string? _name;
    private int? _operationalProjectId;
    private DateTime? _openingDate;
    private DateTime? _invitationReceivedAt;
    private DateTime? _submissionDeadline;
    private int? _deadlineReminderDays;
    private int? _preparerUserId;
    private string? _note;

    public bool IsSpecified(string propertyName) => _specifiedFields.Contains(propertyName);
    public string? RowVersion { get; set; }

    [StringLength(300, MinimumLength = 1)]
    public string? Name
    {
        get => _name;
        set
        {
            _name = value;
            _specifiedFields.Add(nameof(Name));
        }
    }
    public int? OperationalProjectId
    {
        get => _operationalProjectId;
        set
        {
            _operationalProjectId = value;
            _specifiedFields.Add(nameof(OperationalProjectId));
        }
    }

    public DateTime? OpeningDate
    {
        get => _openingDate;
        set
        {
            _openingDate = value;
            _specifiedFields.Add(nameof(OpeningDate));
        }
    }

    public DateTime? InvitationReceivedAt
    {
        get => _invitationReceivedAt;
        set
        {
            _invitationReceivedAt = value;
            _specifiedFields.Add(nameof(InvitationReceivedAt));
        }
    }

    [StringLength(120)]
    public string? InvitationReference { get; set; }

    [StringLength(200)]
    public string? InvitationSource { get; set; }

    public int? InvitationReceivedByUserId { get; set; }

    [Url]
    [StringLength(1000)]
    public string? InvitationPortalUrl { get; set; }

    public DateTime? SubmissionDeadline
    {
        get => _submissionDeadline;
        set
        {
            _submissionDeadline = value;
            _specifiedFields.Add(nameof(SubmissionDeadline));
        }
    }

    /// <summary>Days before the deadline to remind (0 = on the day). Omit to keep the current value.</summary>
    [Range(0, ReminderDefaults.MaxDaysBefore)]
    public int? DeadlineReminderDays
    {
        get => _deadlineReminderDays;
        set
        {
            _deadlineReminderDays = value;
            _specifiedFields.Add(nameof(DeadlineReminderDays));
        }
    }

    public int? PreparerUserId
    {
        get => _preparerUserId;
        set
        {
            _preparerUserId = value;
            _specifiedFields.Add(nameof(PreparerUserId));
        }
    }

    [StringLength(200)]
    public string? InfoSource { get; set; }

    [StringLength(4000)]
    public string? Note
    {
        get => _note;
        set
        {
            _note = value;
            _specifiedFields.Add(nameof(Note));
        }
    }
}

public class SubmitTenderRequest
{
    [Required]
    [StringLength(80, MinimumLength = 1)]
    public string SubmissionChannel { get; set; } = string.Empty;

    [StringLength(200)]
    public string? ReceiptReference { get; set; }

    [StringLength(200)]
    public string? Note { get; set; }

    public string? RowVersion { get; set; }
}

public class TenderListParams : TenderStatisticsParams
{
    /// <summary>True lists the archived tenders; ignored in report mode.</summary>
    public bool Archived { get; set; }

    /// <summary>Multi-select status filter — comma-separated names, e.g. "Preparing,Submitted".</summary>
    public string? Status { get; set; }
    public bool SubmittedOnly { get; set; }

    /// <summary>Filter by month of <c>OpeningDate</c> — 1-12.</summary>
    public int? OpeningMonth { get; set; }
    public int? OpeningYear { get; set; }

    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

/// <summary>Asks one person to approve finishing the tender's current stage.</summary>
public class RequestTenderStageApprovalRequest
{
    [Range(1, int.MaxValue)]
    public int ApproverUserId { get; set; }

    [StringLength(1000)]
    public string? Note { get; set; }

    public string? RowVersion { get; set; }
}

/// <summary>The assigned approver's decision; a note is required to return the stage.</summary>
public class TenderStageDecisionRequest
{
    [StringLength(1000)]
    public string? Note { get; set; }

    public string? RowVersion { get; set; }
}
