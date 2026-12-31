using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed record LoanDue(DateOnly DueOn, decimal Principal, decimal Interest);

public sealed record LoanPosition(decimal PrincipalPaid, decimal InterestPaid, decimal Outstanding,
    decimal Unscheduled, decimal ScheduledInterest, decimal OverduePrincipal, decimal OverdueInterest,
    decimal DueSoon, LoanDue? NextDue)
{
    public decimal Overdue => OverduePrincipal + OverdueInterest;
}

/// <summary>007-finance FR-077: what a drawdown owes on a day. No interest is ever computed.</summary>
public static class LoanMath
{
    public const int DueSoonDays = 30;

    public static LoanPosition Position(LoanDrawdown drawdown, DateOnly today)
    {
        var repaid = drawdown.Repayments.Where(item => item.ReversedOn is null).ToList();
        var repaidPrincipal = repaid.Sum(item => item.Principal);
        var repaidInterest = repaid.Sum(item => item.Interest);
        var tracked = drawdown.Amount - drawdown.OpeningPrincipalPaid;
        var unscheduled = Math.Max(0, tracked - drawdown.Schedule.Sum(item => item.Principal));

        var lines = drawdown.Schedule.Select(item => new LoanDue(item.DueOn, item.Principal, item.Interest));
        // Principal without a due date falls due on the maturity date.
        if (unscheduled > 0) lines = lines.Append(new LoanDue(drawdown.MaturesOn, unscheduled, 0));

        // Money paid settles the earliest line first, principal and interest apart.
        decimal principalLeft = repaidPrincipal, interestLeft = repaidInterest;
        var open = new List<LoanDue>();
        foreach (var line in lines.OrderBy(item => item.DueOn))
        {
            var principal = Math.Min(principalLeft, line.Principal);
            var interest = Math.Min(interestLeft, line.Interest);
            principalLeft -= principal;
            interestLeft -= interest;
            if (line.Principal > principal || line.Interest > interest)
                open.Add(new LoanDue(line.DueOn, line.Principal - principal, line.Interest - interest));
        }

        var late = open.Where(item => item.DueOn < today).ToList();
        var soon = open.Where(item => item.DueOn >= today && item.DueOn <= today.AddDays(DueSoonDays));
        return new LoanPosition(
            drawdown.OpeningPrincipalPaid + repaidPrincipal,
            repaidInterest,
            Math.Max(0, tracked - repaidPrincipal),
            unscheduled,
            drawdown.Schedule.Sum(item => item.Interest),
            late.Sum(item => item.Principal),
            late.Sum(item => item.Interest),
            soon.Sum(item => item.Principal + item.Interest),
            // Everything owed on the earliest coming date is one instalment.
            open.Where(item => item.DueOn >= today).GroupBy(item => item.DueOn)
                .Select(day => new LoanDue(day.Key, day.Sum(item => item.Principal), day.Sum(item => item.Interest)))
                .FirstOrDefault());
    }

    /// <summary>FR-076: what the live drawdowns take from the amount or limit of the contract.</summary>
    public static decimal Used(LoanContract loan) => loan.Drawdowns.Where(item => item.CancelledAt is null)
        .Sum(item => loan.Method == LoanMethod.CreditLine ? Outstanding(item) : item.Amount);

    private static decimal Outstanding(LoanDrawdown drawdown) => Math.Max(0,
        drawdown.Amount - drawdown.OpeningPrincipalPaid -
        drawdown.Repayments.Where(item => item.ReversedOn is null).Sum(item => item.Principal));
}
