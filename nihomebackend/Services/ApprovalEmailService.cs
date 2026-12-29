using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed class ApprovalEmailException(string code, string message, int status = 400) : Exception(message)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}

/// <summary>An approver has no valid email, so the step cannot be sent (FR-042). Carries who, so the screen can name them.</summary>
public sealed class ApprovalEmailMissingException(IReadOnlyList<(int UserId, string Name)> people)
    : ContractValidationException(
        $"Chưa gửi được vì {string.Join(", ", people.Select(p => p.Name))} chưa có email hợp lệ. Nhờ quản trị viên bổ sung email trong hồ sơ người dùng rồi thử lại.",
        "APPROVAL_EMAIL_MISSING")
{
    public IReadOnlyList<(int UserId, string Name)> People { get; } = people;
}

/// <summary>The person an email goes To is locked, so nothing is sent and the sender picks someone else (decision 21/12/2026).</summary>
public sealed class ApprovalRecipientLockedException(IReadOnlyList<(int UserId, string Name)> people)
    : ContractValidationException(
        $"Chưa gửi được vì tài khoản {string.Join(", ", people.Select(p => p.Name))} đã bị khoá. Hãy chọn người khác.",
        "APPROVAL_RECIPIENT_LOCKED")
{
    public IReadOnlyList<(int UserId, string Name)> People { get; } = people;
}

/// <summary>Nobody may decide the step, so it cannot be sent (FR-042, decision 10/12/2026). Names the missing role by its translation key.</summary>
public sealed class ApprovalNoDeciderException(string roleLabelKey, string roleName)
    : ContractValidationException(
        $"Chưa gửi được vì chưa có ai được duyệt bước này ({roleName}). Nhờ quản trị viên phân quyền rồi thử lại.",
        "APPROVAL_NO_DECIDER")
{
    public string RoleLabelKey { get; } = roleLabelKey;
}

/// <summary>The 400 body of a send blocked by the approval email rules, or null for any other error.</summary>
public static class ApprovalEmailErrors
{
    public static object? BodyOf(Exception exception) => exception switch
    {
        ApprovalEmailMissingException missing => new
        {
            code = missing.Code,
            message = missing.Message,
            people = missing.People.Select(person => new { userId = person.UserId, name = person.Name }),
        },
        ApprovalRecipientLockedException locked => new
        {
            code = locked.Code,
            message = locked.Message,
            people = locked.People.Select(person => new { userId = person.UserId, name = person.Name }),
        },
        ApprovalNoDeciderException none => new
        {
            code = none.Code,
            message = none.Message,
            @params = new { roleLabelKey = none.RoleLabelKey },
        },
        _ => null,
    };
}

/// <summary>
/// The shared durable approval email queue (issue #571). A flow calls Enqueue before its own save, so the step and its
/// emails commit together. The worker sends, retries and reports failures.
/// </summary>
public sealed class ApprovalEmailService(AppDbContext db, IEmailService email, INotificationService notifications,
    ILogger<ApprovalEmailService> logger, IPermissionService? permissions = null)
{
    public const int MaxAttempts = 5;
    public static readonly TimeSpan[] Backoff = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(60)];
    public static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(10);
    public const string NeedsActionTemplate = "approval-email.needs-action";
    private const int BatchSize = 50;

    public const string ErrMissing = "RECIPIENT_EMAIL_MISSING";
    public const string ErrChanged = "EMAIL_RECIPIENT_CHANGED";
    private const string ErrObsolete = "EMAIL_REQUEST_OBSOLETE";
    public const string ErrInvalid = "EMAIL_ADDRESS_INVALID";
    public const string ErrUnknown = "EMAIL_OUTCOME_UNKNOWN";
    public const string ErrFailed = "EMAIL_SEND_FAILED";

    /// <summary>People without a valid email among <paramref name="userIds"/>, so submit can name them.</summary>
    public async Task<List<(int UserId, string Name)>> WithoutEmailAsync(IEnumerable<int> userIds, CancellationToken ct)
    {
        var ids = userIds.Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Email }).ToListAsync(ct);
        return users.Where(u => !ApprovalEmailRecipients.HasEmail(u.Email)).Select(u => (u.Id, u.FullName ?? u.Email)).ToList();
    }

    /// <summary>Locked accounts among <paramref name="userIds"/>.</summary>
    public async Task<List<(int UserId, string Name)>> LockedAsync(IEnumerable<int> userIds, CancellationToken ct)
    {
        var ids = userIds.Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id) && !u.IsActive)
            .Select(u => new { u.Id, u.FullName, u.Email }).ToListAsync(ct);
        return users.Select(u => (u.Id, u.FullName ?? u.Email)).ToList();
    }

    /// <summary>Whether the email of <paramref name="code"/> is sent; a switched-off or missing template queues nothing.</summary>
    public Task<bool> IsEnabledAsync(string code, CancellationToken ct) =>
        db.ApprovalEmailTemplates.AsNoTracking().AnyAsync(t => t.Code == code && t.Enabled, ct);

    /// <summary>
    /// Stops a send when one of the people is locked or has no valid email, naming them (FR-042). An email ADMIN switched off
    /// is never sent, so it never blocks the step (decision 11/12/2026).
    /// </summary>
    public async Task EnsureReachableAsync(string code, IEnumerable<int> userIds, CancellationToken ct)
    {
        if (!await IsEnabledAsync(code, ct)) return;
        var people = userIds.ToList();
        var locked = await LockedAsync(people, ct);
        if (locked.Count > 0) throw new ApprovalRecipientLockedException(locked);
        var missing = await WithoutEmailAsync(people, ct);
        if (missing.Count > 0) throw new ApprovalEmailMissingException(missing);
    }

    /// <summary>Stops a send when nobody may decide the step, then when one of the deciders has no valid email.</summary>
    public async Task EnsureDecidersAsync(string code, IReadOnlyCollection<int> deciderIds, string roleLabelKey, string roleName,
        CancellationToken ct)
    {
        if (deciderIds.Count == 0) throw new ApprovalNoDeciderException(roleLabelKey, roleName);
        await EnsureReachableAsync(code, deciderIds, ct);
    }

    /// <summary>
    /// The delegates copied on <paramref name="approverId"/>'s request for this record, so a later "no longer needed"
    /// email reaches everyone who was asked (decision 11/12/2026).
    /// </summary>
    public async Task<List<int>> RequestDelegatesAsync(string requestCode, string refType, int refId, int approverId,
        CancellationToken ct)
    {
        var copied = (await db.ApprovalEmails.AsNoTracking()
                .Where(e => e.TemplateCode == requestCode && e.RefEntityType == refType && e.RefEntityId == refId &&
                    e.ToUserId == approverId)
                .Select(e => e.CcEmailsJson).ToListAsync(ct))
            .SelectMany(json => JsonSerializer.Deserialize<string[]>(json) ?? [])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var delegates = await db.ApprovalDelegations.AsNoTracking().Where(d => d.DelegatorUserId == approverId)
            .Select(d => new { d.DelegateUserId, d.DelegateUser.Email }).ToListAsync(ct);
        return delegates.Where(d => d.Email is not null && copied.Contains(d.Email.Trim()))
            .Select(d => d.DelegateUserId).Distinct().ToList();
    }

    public async Task<string> NameOfAsync(int userId, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.FullName ?? u.Email).FirstOrDefaultAsync(ct) ?? "";

    /// <summary>Adds the request row for an approver, copying the submitter and the approver's delegates. Saves nothing: the flow's own save commits it.</summary>
    public async Task EnqueueRequestAsync(string code, string refType, int refId, int approverId, int submitterId,
        IReadOnlySet<int> authorIds, Dictionary<string, string> values, string link, CancellationToken ct,
        IReadOnlyCollection<int>? flowCcIds = null)
    {
        if (await BuildRequestAsync(code, refType, refId, approverId, submitterId, authorIds, values, link, flowCcIds, ct) is { } row)
            db.ApprovalEmails.Add(row);
    }

    /// <summary>
    /// Adds one request row for several approvers (everyone who may decide the step): it goes to the first of them and
    /// copies the others, their delegates and the submitter. Saves nothing: the flow's own save commits it.
    /// </summary>
    public async Task EnqueueGroupRequestAsync(string code, string refType, int refId, IReadOnlyCollection<int> approverIds,
        int submitterId, IReadOnlySet<int> authorIds, Dictionary<string, string> values, string link, CancellationToken ct,
        IReadOnlyCollection<int>? flowCcIds = null, bool copySubmitter = true)
    {
        if (approverIds.Count == 0 || await LoadAsync(code, ct) is not { } loaded) return;
        var delegateIds = await DelegateIdsAsync(approverIds, loaded.Definition.Source, ct);
        var people = await PeopleAsync([submitterId, .. approverIds, .. delegateIds, .. flowCcIds ?? []], ct);
        var asked = approverIds.Select(id => people[id]).ToList();
        var recipient = ApprovalEmailRecipients.ForGroupRequest(people[submitterId], asked,
            delegateIds.Select(id => people[id]), authorIds, (flowCcIds ?? []).Select(id => people[id]), copySubmitter);
        values["recipientName"] = string.Join(", ", asked.Select(person => person.Name));
        db.ApprovalEmails.Add(Row(loaded, recipient, ApprovalEmailKinds.Request, refType, refId, values, link));
    }

    /// <summary>The approver's row exactly as <see cref="EnqueueRequestAsync"/> would queue it, for the send-time preview; null when the email is switched off.</summary>
    public Task<ApprovalEmail?> PreviewRequestAsync(string code, string refType, int refId, int approverId, int submitterId,
        IReadOnlySet<int> authorIds, Dictionary<string, string> values, string link, CancellationToken ct,
        IReadOnlyCollection<int>? flowCcIds = null) =>
        BuildRequestAsync(code, refType, refId, approverId, submitterId, authorIds, values, link, flowCcIds, ct);

    /// <summary>Adds the result row for the submitter, copying the people who decided.</summary>
    public async Task EnqueueResultAsync(string code, string refType, int refId, int submitterId,
        IReadOnlyCollection<int> deciderIds, Dictionary<string, string> values, string link, CancellationToken ct,
        IReadOnlyCollection<int>? flowCcIds = null)
    {
        if (await BuildResultAsync(code, refType, refId, submitterId, deciderIds, values, link, flowCcIds, ct) is { } row)
            db.ApprovalEmails.Add(row);
    }

    /// <summary>The result row exactly as <see cref="EnqueueResultAsync"/> would queue it; null when the email is switched off.</summary>
    public Task<ApprovalEmail?> PreviewResultAsync(string code, string refType, int refId, int submitterId,
        IReadOnlyCollection<int> deciderIds, Dictionary<string, string> values, string link, CancellationToken ct,
        IReadOnlyCollection<int>? flowCcIds = null) =>
        BuildResultAsync(code, refType, refId, submitterId, deciderIds, values, link, flowCcIds, ct);

    private async Task<ApprovalEmail?> BuildRequestAsync(string code, string refType, int refId, int approverId,
        int submitterId, IReadOnlySet<int> authorIds, Dictionary<string, string> values, string link,
        IReadOnlyCollection<int>? flowCcIds, CancellationToken ct)
    {
        if (await LoadAsync(code, ct) is not { } loaded) return null;
        var delegateIds = await DelegateIdsAsync([approverId], loaded.Definition.Source, ct);
        var people = await PeopleAsync([approverId, submitterId, .. delegateIds, .. flowCcIds ?? []], ct);
        var recipient = ApprovalEmailRecipients.ForRequest(people[approverId], people[submitterId],
            delegateIds.Select(id => people[id]), authorIds, (flowCcIds ?? []).Select(id => people[id]));
        return Row(loaded, recipient, ApprovalEmailKinds.Request, refType, refId, values, link);
    }

    /// <summary>The people holding an active delegation from any of <paramref name="approverIds"/> that covers <paramref name="source"/>.</summary>
    private async Task<List<int>> DelegateIdsAsync(IEnumerable<int> approverIds, string source, CancellationToken ct)
    {
        var today = await DisplaySettings.TodayAsync(db, ct);
        var ids = new List<int>();
        foreach (var approverId in approverIds.Distinct())
            ids.AddRange((await ApprovalDelegationRules.ActiveForDelegatorAsync(db, approverId, today, ct))
                .Where(d => ApprovalDelegationRules.Covers(d.Sources, source)).Select(d => d.DelegateUserId));
        if (source != PendingApprovalSources.MaterialRequest || ids.Count == 0) return ids.Distinct().ToList();

        var access = permissions ?? new PermissionService(db);
        var visible = new List<int>();
        foreach (var id in ids.Distinct())
            if (await ResourceApprovalChain.CanViewMaterialRequestAsync(access, id, ct))
                visible.Add(id);
        return visible;
    }

    private async Task<ApprovalEmail?> BuildResultAsync(string code, string refType, int refId, int submitterId,
        IReadOnlyCollection<int> deciderIds, Dictionary<string, string> values, string link,
        IReadOnlyCollection<int>? flowCcIds, CancellationToken ct)
    {
        if (await LoadAsync(code, ct) is not { } loaded) return null;
        var people = await PeopleAsync([submitterId, .. deciderIds, .. flowCcIds ?? []], ct);
        return Row(loaded, ApprovalEmailRecipients.ForResult(people[submitterId], deciderIds.Select(id => people[id]),
                (flowCcIds ?? []).Select(id => people[id])),
            ApprovalEmailKinds.Result, refType, refId, values, link);
    }

    private async Task<(ApprovalEmailDefinition Definition, ApprovalEmailText Text)?> LoadAsync(string code, CancellationToken ct)
    {
        var definition = ApprovalEmailCatalog.Find(code);
        var template = definition is null ? null
            : await db.ApprovalEmailTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Code == code, ct);
        if (definition is null || template is null)
        {
            logger.LogWarning("Approval email skipped: operation=enqueue outcome=no-template templateCode={Code}", code);
            return null;
        }
        return template.Enabled ? (definition, new ApprovalEmailText(template.SubjectVi, template.BodyVi)) : null;
    }

    private async Task<Dictionary<int, ApprovalEmailPerson>> PeopleAsync(IEnumerable<int> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToList();
        return (await db.Users.AsNoTracking().Where(u => wanted.Contains(u.Id))
                .Select(u => new { u.Id, u.FullName, u.Email, u.IsActive }).ToListAsync(ct))
            .ToDictionary(u => u.Id, u => new ApprovalEmailPerson(u.Id, u.FullName ?? u.Email, u.Email, u.IsActive));
    }

    // A flow that writes to a group sets its own "recipientName" in values; otherwise the greeting names the To person.
    private static ApprovalEmail Row((ApprovalEmailDefinition Definition, ApprovalEmailText Text) loaded,
        ApprovalEmailRecipient recipient, string kind, string refType, int refId, Dictionary<string, string> values, string link)
    {
        var greeting = values.GetValueOrDefault("recipientName") ?? recipient.To.Name;
        var message = ApprovalEmailTemplates.Render(loaded.Text,
            new Dictionary<string, string>(values) { ["recipientName"] = greeting, ["link"] = link });
        var hasEmail = ApprovalEmailRecipients.HasEmail(recipient.To.Email);
        return new ApprovalEmail
        {
            TemplateCode = loaded.Definition.Code,
            RefEntityType = refType,
            RefEntityId = refId,
            Kind = kind,
            ToUserId = recipient.To.Id,
            ToEmail = recipient.To.Email?.Trim() ?? "",
            CcEmailsJson = JsonSerializer.Serialize(recipient.Cc.Select(p => p.Email!.Trim())),
            SkippedCcJson = JsonSerializer.Serialize(recipient.SkippedCc.Select(p => new { userId = p.Id, name = p.Name })),
            Subject = message.Subject,
            Body = message.Body,
            Status = hasEmail ? ApprovalEmail.Pending : ApprovalEmail.NeedsAction,
            LastErrorCode = hasEmail ? null : ErrMissing,
        };
    }

    public async Task SendDueAsync(CancellationToken ct)
    {
        await SweepStuckAsync(ct);
        var ids = await db.ApprovalEmails.AsNoTracking()
            .Where(e => e.Status == ApprovalEmail.Pending && e.NextAttemptAt <= DateTime.UtcNow)
            .OrderBy(e => e.Id).Select(e => e.Id).Take(BatchSize).ToListAsync(ct);
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            ApprovalEmail? message;
            try
            {
                message = await MoveAsync(id, ApprovalEmail.Pending, ApprovalEmail.Sending, _ => true,
                    m => m.AttemptedAt = DateTime.UtcNow, ct);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                // A lost race (for example a database deadlock) skips this row; the next tick tries it again.
                logger.LogWarning("Approval email claim failed: operation=claim outcome=skipped emailId={EmailId} cause={Cause}", id, failure.GetType().Name);
                db.ChangeTracker.Clear();
                continue;
            }
            if (message is null) continue;
            var error = await RecheckAsync(message, ct);
            if (error is null)
            {
                message.AttemptCount++;
                try
                {
                    await email.SendEmailWithCcAsync(message.ToEmail,
                        JsonSerializer.Deserialize<string[]>(message.CcEmailsJson) ?? [], message.Subject, message.Body, ct);
                    message.Status = ApprovalEmail.Sent;
                    message.SentAt = DateTime.UtcNow;
                    logger.LogInformation("Approval email sent: operation=send outcome=sent emailId={EmailId} templateCode={Code}", id, message.TemplateCode);
                }
                catch (Exception failure) when (failure is not OperationCanceledException)
                {
                    var last = message.AttemptCount >= MaxAttempts;
                    message.Status = last ? ApprovalEmail.NeedsAction : ApprovalEmail.Pending;
                    message.LastErrorCode = ErrFailed;
                    message.NextAttemptAt = DateTime.UtcNow + Backoff[Math.Min(message.AttemptCount, Backoff.Length) - 1];
                    logger.LogError("Approval email failed: operation=send outcome=failed emailId={EmailId} templateCode={Code} errorCode={ErrorCode} attempt={Attempt} cause={Cause}",
                        id, message.TemplateCode, ErrFailed, message.AttemptCount, failure.GetType().Name);
                }
            }
            else if (error == ErrObsolete)
            {
                message.Status = ApprovalEmail.Cancelled;
                message.LastErrorCode = null;
            }
            else
            {
                message.Status = ApprovalEmail.NeedsAction;
                message.LastErrorCode = error;
            }
            await db.SaveChangesAsync(ct);
            if (message.Status == ApprovalEmail.NeedsAction) await NotifyAdminsAsync(message, ct);
        }
    }

    /// <summary>
    /// Moves a row from one status to another in a serializable transaction, so with several app instances only one wins.
    /// Returns null when the row is no longer in <paramref name="from"/> or fails <paramref name="stillApplies"/>.
    /// </summary>
    private async Task<ApprovalEmail?> MoveAsync(long id, string from, string to, Func<ApprovalEmail, bool> stillApplies,
        Action<ApprovalEmail> change, CancellationToken ct)
    {
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var message = await db.ApprovalEmails.SingleAsync(e => e.Id == id, ct);
        await db.Entry(message).ReloadAsync(ct);
        if (message.Status != from || !stillApplies(message)) return null;
        message.Status = to;
        change(message);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return message;
    }

    /// <summary>
    /// Before sending: the recipient is still active with the same address, and a delegate's delegation is still in
    /// force. A CC address no active user holds any more is dropped from the email and listed as skipped.
    /// </summary>
    private async Task<string?> RecheckAsync(ApprovalEmail message, CancellationToken ct)
    {
        if (message.RefEntityType == nameof(ContractAppendix) && message.Kind == ApprovalEmail.KindRequest &&
            !await db.ContractAppendices.AsNoTracking().AnyAsync(appendix =>
                appendix.Id == message.RefEntityId && appendix.Status == ContractAppendixStatus.Submitted &&
                // A request queued before a reject and resubmit is obsolete too.
                !(appendix.SubmittedAt > message.CreatedAt), ct))
            return ErrObsolete;

        if (!ApprovalEmailRecipients.HasEmail(message.ToEmail)) return ErrInvalid;
        var user = await db.Users.AsNoTracking().Where(u => u.Id == message.ToUserId)
            .Select(u => new { u.IsActive, u.Email }).FirstOrDefaultAsync(ct);
        if (user is null || !user.IsActive || !string.Equals(user.Email?.Trim(), message.ToEmail, StringComparison.OrdinalIgnoreCase))
            return ErrChanged;
        if (message.DelegationId is int delegationId)
        {
            var today = await DisplaySettings.TodayAsync(db, ct);
            if (!await db.ApprovalDelegations.AsNoTracking().AnyAsync(d => d.Id == delegationId && d.RevokedAt == null
                    && d.StartDate <= today && d.EndDate >= today && d.DelegateUserId == message.ToUserId, ct))
                return ErrChanged;
        }
        await DropStaleCcAsync(message, ct);
        return null;
    }

    private async Task DropStaleCcAsync(ApprovalEmail message, CancellationToken ct)
    {
        var copied = JsonSerializer.Deserialize<List<string>>(message.CcEmailsJson) ?? [];
        if (copied.Count == 0) return;
        var held = (await db.Users.AsNoTracking().Where(u => u.IsActive && u.Email != null && copied.Contains(u.Email.Trim()))
            .Select(u => u.Email!.Trim()).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stale = copied.Where(address => !held.Contains(address)).ToList();
        if (stale.Count == 0) return;

        // The queue screen shows the skipped names; an address nobody holds is shown as it is.
        var names = await db.Users.AsNoTracking().Where(u => u.Email != null && stale.Contains(u.Email.Trim()))
            .Select(u => new { userId = u.Id, name = u.FullName ?? u.Email!, email = u.Email!.Trim() }).ToListAsync(ct);
        var skipped = JsonSerializer.Deserialize<List<SkippedRecipient>>(message.SkippedCcJson) ?? [];
        skipped.AddRange(stale.Select(address => names.FirstOrDefault(n => string.Equals(n.email, address, StringComparison.OrdinalIgnoreCase)) is { } known
            ? new SkippedRecipient(known.userId, known.name)
            : new SkippedRecipient(0, address)));
        message.SkippedCcJson = JsonSerializer.Serialize(skipped);
        message.CcEmailsJson = JsonSerializer.Serialize(copied.Except(stale));
        logger.LogWarning("Approval email CC dropped: operation=recheck outcome=cc_skipped emailId={EmailId} count={Count}",
            message.Id, stale.Count);
    }

    private sealed record SkippedRecipient(
        [property: JsonPropertyName("userId")] int UserId, [property: JsonPropertyName("name")] string Name);

    /// <summary>A row left in Sending may or may not have been delivered, so it is not sent again without a person's choice.</summary>
    private async Task SweepStuckAsync(CancellationToken ct)
    {
        var cutoff = DateTime.UtcNow - StuckAfter;
        var ids = await db.ApprovalEmails.AsNoTracking()
            .Where(e => e.Status == ApprovalEmail.Sending && e.AttemptedAt < cutoff).Select(e => e.Id).ToListAsync(ct);
        foreach (var id in ids)
        {
            // Only the instance that wins the move tells the admins, so they get one notice per row.
            var message = await MoveAsync(id, ApprovalEmail.Sending, ApprovalEmail.NeedsAction,
                m => m.AttemptedAt < cutoff, m => m.LastErrorCode = ErrUnknown, ct);
            if (message is not null) await NotifyAdminsAsync(message, ct);
        }
    }

    /// <summary>Puts a NeedsAction row back in the queue once its recipient has a valid email.</summary>
    public async Task ResendAsync(long id, CancellationToken ct)
    {
        // Serializable: the record must not be archived between the check and the queue save.
        await using var transaction = await RecordArchiving.BeginSerializableAsync(db, ct);
        var message = await db.ApprovalEmails.FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new ApprovalEmailException("APPROVAL_EMAIL_NOT_FOUND", "Không tìm thấy email này.", 404);
        var current = await db.Users.AsNoTracking().Where(u => u.Id == message.ToUserId).Select(u => u.Email).FirstOrDefaultAsync(ct);
        if (message.Status != ApprovalEmail.NeedsAction || !ApprovalEmailRecipients.HasEmail(current))
            throw new ApprovalEmailException("APPROVAL_EMAIL_NOT_RESENDABLE",
                message.Status != ApprovalEmail.NeedsAction ? "Chỉ gửi lại được email đang ở trạng thái Cần xử lý."
                    : "Người nhận chưa có email hợp lệ. Nhờ quản trị viên bổ sung email trong hồ sơ người dùng rồi gửi lại.", 409);
        RecordArchiving.EnsureActive(message.RefEntityType switch
        {
            nameof(Quote) => await db.Quotes.Where(x => x.Id == message.RefEntityId).Select(x => x.ArchivedAt).FirstOrDefaultAsync(ct),
            nameof(Opportunity) => await db.Opportunities.Where(x => x.Id == message.RefEntityId).Select(x => x.ArchivedAt).FirstOrDefaultAsync(ct),
            EntityTypes.Tender => await db.Tenders.Where(x => x.Id == message.RefEntityId).Select(x => x.ArchivedAt).FirstOrDefaultAsync(ct),
            _ => null,
        });
        message.ToEmail = current!.Trim();
        message.Status = ApprovalEmail.Pending;
        message.AttemptCount = 0;
        message.NextAttemptAt = DateTime.UtcNow;
        message.LastErrorCode = null;
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    private async Task NotifyAdminsAsync(ApprovalEmail message, CancellationToken ct)
    {
        try
        {
            var adminIds = await db.Users.AsNoTracking()
                .Where(u => u.IsActive && (u.Role == UserRole.SUPER_ADMIN || u.Role == UserRole.ADMIN))
                .Select(u => u.Id).ToListAsync(ct);
            await notifications.NotifyManyFromTemplateAsync(adminIds, NeedsActionTemplate,
                new Dictionary<string, string> { ["templateCode"] = message.TemplateCode, ["errorCode"] = message.LastErrorCode ?? "" },
                "ApprovalEmail", (int)message.Id, "/admin/email-queue");
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            logger.LogWarning("Approval email notice failed: operation=notify emailId={EmailId} cause={Cause}", message.Id, failure.GetType().Name);
        }
    }
}
