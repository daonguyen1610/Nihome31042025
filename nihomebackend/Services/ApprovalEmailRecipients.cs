namespace NihomeBackend.Services;

public sealed record ApprovalEmailPerson(int Id, string Name, string? Email, bool IsActive);

public sealed record ApprovalEmailRecipient(ApprovalEmailPerson To,
    IReadOnlyList<ApprovalEmailPerson> Cc, IReadOnlyList<ApprovalEmailPerson> SkippedCc);

/// <summary>Who gets an approval email (FR-037, FR-038). Pure, so the rules are tested without a database.</summary>
public static class ApprovalEmailRecipients
{
    public static bool HasEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) && ContactValidation.IsValidEmail(email);

    /// <summary>
    /// One email per request: it goes to the approver, and the CC copies the submitter, the flow's own CC list and each
    /// delegate. A delegate who authored the record never decides it, and one without a valid email cannot be reached; neither is copied.
    /// <paramref name="flowCc"/> is the flow's own CC list (the CC members of a design task).
    /// </summary>
    public static ApprovalEmailRecipient ForRequest(ApprovalEmailPerson approver, ApprovalEmailPerson submitter,
        IEnumerable<ApprovalEmailPerson> delegates, IReadOnlySet<int> authorIds, IEnumerable<ApprovalEmailPerson>? flowCc = null)
    {
        var copied = CcOf(submitter, flowCc ?? [], approver.Id)
            .Concat(MayDecide(delegates, authorIds).Where(d => d.Id != approver.Id));
        var (cc, skipped) = Split(copied.DistinctBy(p => p.Id));
        return new(approver, cc, skipped);
    }

    /// <summary>
    /// One email when several people may decide (everyone who holds the step's permission, or the recipients of a design
    /// review): it goes to the submitter and the CC copies every approver, their delegates and the flow's own CC list.
    /// A submitter without a valid email cannot receive it, so the first approver who has one takes the To line instead.
    /// </summary>
    public static ApprovalEmailRecipient ForGroupRequest(ApprovalEmailPerson submitter, IEnumerable<ApprovalEmailPerson> approvers,
        IEnumerable<ApprovalEmailPerson> delegates, IReadOnlySet<int> authorIds, IEnumerable<ApprovalEmailPerson>? flowCc = null)
    {
        var asked = approvers.DistinctBy(p => p.Id).ToList();
        var to = HasEmail(submitter.Email) ? submitter : asked.FirstOrDefault(p => HasEmail(p.Email)) ?? submitter;
        var copied = asked.Concat(MayDecide(delegates, authorIds)).Concat(flowCc ?? []).Append(submitter)
            .Where(p => p.Id != to.Id).DistinctBy(p => p.Id);
        var (cc, skipped) = Split(copied);
        return new(to, cc, skipped);
    }

    private static IEnumerable<ApprovalEmailPerson> MayDecide(IEnumerable<ApprovalEmailPerson> delegates, IReadOnlySet<int> authorIds) =>
        delegates.Where(d => d.IsActive && HasEmail(d.Email) && !authorIds.Contains(d.Id));

    /// <summary>A result goes to the submitter, copying the people who decided (the approver and a delegate who pressed the button) and the flow's own CC list.</summary>
    public static ApprovalEmailRecipient ForResult(ApprovalEmailPerson submitter, IEnumerable<ApprovalEmailPerson> deciders,
        IEnumerable<ApprovalEmailPerson>? flowCc = null)
    {
        var (cc, skipped) = Split(deciders.Concat(flowCc ?? []).Where(p => p.Id != submitter.Id).DistinctBy(p => p.Id));
        return new(submitter, cc, skipped);
    }
    // The submitter stays in CC even when they are also the approver, as before the flow CC list existed.
    private static IEnumerable<ApprovalEmailPerson> CcOf(ApprovalEmailPerson submitter, IEnumerable<ApprovalEmailPerson> flowCc,
        int approverId) => flowCc.Prepend(submitter).Where(p => p.Id == submitter.Id || p.Id != approverId).DistinctBy(p => p.Id);

    private static (List<ApprovalEmailPerson> Kept, List<ApprovalEmailPerson> Skipped) Split(IEnumerable<ApprovalEmailPerson> people)
    {
        var all = people.ToList();
        return (all.Where(p => HasEmail(p.Email)).ToList(), all.Where(p => !HasEmail(p.Email)).ToList());
    }
}
