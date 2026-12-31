using NihomeBackend.Models;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class LoanMathTests
{
    private static readonly DateOnly Today = new(2026, 6, 15);

    private static LoanDrawdown Drawdown(decimal opening = 0) => new()
    {
        Amount = 1000,
        OpeningPrincipalPaid = opening,
        MaturesOn = Today.AddDays(90),
        Schedule =
        [
            new() { DueOn = Today.AddDays(-30), Principal = 100, Interest = 10 },
            new() { DueOn = Today, Principal = 100, Interest = 10 },
            new() { DueOn = Today.AddDays(31), Principal = 100, Interest = 10 },
        ],
    };

    [Fact]
    public void APaymentSettlesTheOldestLineFirst_AndALineDueTodayIsNotLate()
    {
        var drawdown = Drawdown();
        drawdown.Repayments = [new() { Principal = 150, Interest = 4 }];

        var position = LoanMath.Position(drawdown, Today);

        Assert.Equal(850, position.Outstanding);
        Assert.Equal(0, position.OverduePrincipal);
        Assert.Equal(6, position.OverdueInterest);
        Assert.Equal(60, position.DueSoon);
        Assert.Equal(new LoanDue(Today, 50, 10), position.NextDue);
        Assert.Equal(700, position.Unscheduled);
    }

    [Fact]
    public void TheNextInstalmentAddsUpEverythingDueOnThatDay()
    {
        var drawdown = Drawdown();
        drawdown.MaturesOn = Today.AddDays(31);
        drawdown.Schedule.RemoveAll(line => line.DueOn <= Today);

        var position = LoanMath.Position(drawdown, Today);

        // The scheduled line and the principal left without a date both fall due on maturity.
        Assert.Equal(new LoanDue(Today.AddDays(31), 1000, 10), position.NextDue);
    }

    [Fact]
    public void PrincipalWithoutADueDateIsLateAfterMaturity_AndAReversedPaymentDoesNotCount()
    {
        var drawdown = Drawdown(opening: 200);
        drawdown.Repayments = [new() { Principal = 300, ReversedOn = Today }];

        var position = LoanMath.Position(drawdown, Today.AddDays(91));

        Assert.Equal(200, position.PrincipalPaid);
        Assert.Equal(800, position.OverduePrincipal);
        Assert.Equal(30, position.OverdueInterest);
        Assert.Null(position.NextDue);
    }

    [Theory]
    [InlineData(LoanMethod.PerDrawdown, 1000)]
    [InlineData(LoanMethod.CreditLine, 600)]
    public void RepaidPrincipalFreesACreditLineOnly(LoanMethod method, decimal used)
    {
        var drawdown = Drawdown();
        drawdown.Repayments = [new() { Principal = 400 }];
        var loan = new LoanContract { Method = method, Drawdowns = [drawdown, new() { Amount = 50, CancelledAt = DateTime.UtcNow }] };

        Assert.Equal(used, LoanMath.Used(loan));
    }
}
