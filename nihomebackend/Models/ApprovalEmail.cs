using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models;

/// <summary>ADMIN-editable email of one approval event; Vietnamese is the source language and the only one sent.</summary>
public sealed class ApprovalEmailTemplate
{
    public int Id { get; set; }
    /// <summary>Equals the notification template code, for example contract.review-requested.</summary>
    [MaxLength(80)] public string Code { get; set; } = "";
    public bool Enabled { get; set; } = true;
    [MaxLength(200)] public string SubjectVi { get; set; } = "";
    [MaxLength(8000)] public string BodyVi { get; set; } = "";
    public byte[] RowVersion { get; set; } = [];
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? UpdatedByUserId { get; set; }
}

/// <summary>
/// The English, Chinese or Japanese text of an approval email template, written by ADMIN. A language with no row, or a row the
/// recipient's language does not match, sends the Vietnamese source text (issue #680).
/// </summary>
public sealed class ApprovalEmailTemplateTranslation
{
    public int Id { get; set; }
    [MaxLength(80)] public string TemplateCode { get; set; } = "";
    /// <summary>en, zh or ja; Vietnamese stays on <see cref="ApprovalEmailTemplate"/>.</summary>
    [MaxLength(5)] public string LanguageCode { get; set; } = "";
    [MaxLength(200)] public string Subject { get; set; } = "";
    [MaxLength(8000)] public string Body { get; set; } = "";
}

/// <summary>One queued approval email for one recipient, written in the same save as the approval step.</summary>
public sealed class ApprovalEmail
{
    public const string Pending = "Pending";
    public const string Sending = "Sending";
    public const string Sent = "Sent";
    public const string NeedsAction = "NeedsAction";
    /// <summary>History only: a row cancelled by an old outbox before the merge. Never sent or resent.</summary>
    public const string Cancelled = "Cancelled";
    public const string KindRequest = "Request";
    public const string KindResult = "Result";

    public long Id { get; set; }
    [MaxLength(80)] public string TemplateCode { get; set; } = "";
    /// <summary>The record by type and id; no foreign key, so hard delete lists these rows itself.</summary>
    [MaxLength(40)] public string RefEntityType { get; set; } = "";
    public int RefEntityId { get; set; }
    [MaxLength(20)] public string Kind { get; set; } = KindRequest;
    public int ToUserId { get; set; }
    [MaxLength(254)] public string ToEmail { get; set; } = "";
    /// <summary>Set on a delegate row; re-checked before sending.</summary>
    public int? DelegationId { get; set; }
    [MaxLength(20000)] public string CcEmailsJson { get; set; } = "[]";
    [MaxLength(2000)] public string SkippedCcJson { get; set; } = "[]";
    [MaxLength(200)] public string Subject { get; set; } = "";
    [MaxLength(32000)] public string Body { get; set; } = "";
    [MaxLength(20)] public string Status { get; set; } = Pending;
    public int AttemptCount { get; set; }
    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;
    [MaxLength(60)] public string? LastErrorCode { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? AttemptedAt { get; set; }
    public DateTime? SentAt { get; set; }
}
