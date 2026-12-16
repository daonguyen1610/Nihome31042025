namespace NihomeBackend.Services;

public sealed record ApprovalEmailPerson(int Id, string Name, string? Email, bool IsActive, string Language = "vi");

public sealed record ApprovalEmailRecipient(ApprovalEmailPerson To, int? DelegationId,
    IReadOnlyList<ApprovalEmailPerson> Cc, IReadOnlyList<ApprovalEmailPerson> SkippedCc);

/// <summary>Who gets an approval email (FR-037, FR-038). Pure, so the rules are tested without a database.</summary>
public static class ApprovalEmailRecipients
{
    public static bool HasEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) && ContactValidation.IsValidEmail(email);

    /// <summary>
    /// A request goes to the approver and to each delegate. Only the approver's row copies the submitter, so CC people
    /// get one copy. A delegate who authored the record never decides it, and one without a valid email cannot be reached; neither gets a row.
    /// <paramref name="flowCc"/> is the flow's own CC list (the CC members of a design task).
    /// </summary>
    public static List<ApprovalEmailRecipient> ForRequest(ApprovalEmailPerson approver, ApprovalEmailPerson submitter,
        IEnumerable<(int DelegationId, ApprovalEmailPerson Delegate)> delegates, IReadOnlySet<int> authorIds,
        IEnumerable<ApprovalEmailPerson>? flowCc = null)
    {
        var (cc, skipped) = Split(CcOf(submitter, flowCc ?? [], approver.Id));
        var rows = new List<ApprovalEmailRecipient> { new(approver, null, cc, skipped) };
        rows.AddRange(delegates
            .Where(d => d.Delegate.IsActive && HasEmail(d.Delegate.Email) && d.Delegate.Id != approver.Id && !authorIds.Contains(d.Delegate.Id))
            .DistinctBy(d => d.Delegate.Id)
            .Select(d => new ApprovalEmailRecipient(d.Delegate, d.DelegationId, [], [])));
        return rows;
    }

    /// <summary>A result goes to the submitter, copying the people who decided (the approver and a delegate who pressed the button) and the flow's own CC list.</summary>
    public static ApprovalEmailRecipient ForResult(ApprovalEmailPerson submitter, IEnumerable<ApprovalEmailPerson> deciders,
        IEnumerable<ApprovalEmailPerson>? flowCc = null)
    {
        var (cc, skipped) = Split(deciders.Concat(flowCc ?? []).Where(p => p.Id != submitter.Id).DistinctBy(p => p.Id));
        return new(submitter, null, cc, skipped);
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
