using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public class IfcApprovalRulesTests
{
    private const int Author = 1, Checker = 2, Approver = 3;

    private static QuoteWorkflowStep Step(int order, string permission, bool everyone = false) =>
        new(order, $"Bước {order}", permission, 24, everyone);

    private static readonly QuoteWorkflowStep[] Default =
        [Step(1, ApprovalPermissions.IfcDesignCheck), Step(2, ApprovalPermissions.IfcProjectApprove)];

    private static IfcChain Build(IReadOnlyList<QuoteWorkflowStep> flow, int[]? chosen, bool holds = true) =>
        ApprovalDecisionRules.IfcBuildChain(flow, [Author], chosen, (_, _) => holds);

    [Fact]
    public void Chain_TakesThePersonTheSenderPickedForEachStep()
    {
        var chain = Build(Default, [Checker, Approver]);

        Assert.Empty(chain.Problems);
        Assert.Equal(new int?[] { Checker, Approver }, chain.Steps.Select(step => step.ApproverUserId));
    }

    [Theory]
    [InlineData(new int[0], true, "IFC_APPROVER_NOT_CHOSEN")]
    [InlineData(new[] { Checker }, true, "IFC_APPROVER_NOT_CHOSEN")]
    [InlineData(new[] { Checker, Approver }, false, "IFC_APPROVER_NOT_CHOSEN")]
    [InlineData(new[] { Checker, Approver, 9 }, true, "IFC_APPROVER_NOT_CHOSEN")]
    [InlineData(new[] { Author, Approver }, true, "IFC_AUTHOR_IS_APPROVER")]
    [InlineData(new[] { Checker, Checker }, true, "IFC_APPROVER_TWICE")]
    public void Chain_RefusesAPickThatCannotDecide(int[] chosen, bool holds, string code) =>
        Assert.Equal(code, Assert.Single(Build(Default, chosen, holds).Problems).Code);

    [Fact]
    public void Chain_Preview_DoesNotAskForThePickedPeopleYet() => Assert.Empty(Build(Default, null).Problems);

    [Fact]
    public void Chain_NoFlow_IsRefused() =>
        Assert.Equal("IFC_APPROVAL_FLOW_MISSING", Assert.Single(Build([], null).Problems).Code);

    [Fact]
    public void Chain_CoApproversOrEveryone_IsInvalid()
    {
        QuoteWorkflowStep[][] flows =
        [
            [Step(1, ApprovalPermissions.IfcDesignCheck), Step(1, ApprovalPermissions.IfcProjectApprove)],
            [Step(1, ApprovalPermissions.IfcDesignCheck, everyone: true)],
        ];

        foreach (var flow in flows)
            Assert.Equal("IFC_APPROVAL_FLOW_INVALID", Assert.Single(Build(flow, null).Problems).Code);
    }

    [Fact]
    public void Status_FollowsThePositionInTheChain()
    {
        Assert.Equal(IfcReleaseStatus.PendingCheck, ApprovalDecisionRules.IfcStatusAt(0, 2));
        Assert.Equal(IfcReleaseStatus.PendingApproval, ApprovalDecisionRules.IfcStatusAt(1, 2));
        Assert.Equal(IfcReleaseStatus.PendingApproval, ApprovalDecisionRules.IfcStatusAt(0, 1));
    }

    [Fact]
    public void Decision_OnlyTheHolderWhoIsNoAuthor()
    {
        Assert.Equal(IfcDecisionBlock.None, ApprovalDecisionRules.IfcDecisionBlockOf(Approver, Author, null, Approver));
        Assert.Equal(IfcDecisionBlock.NotYourTurn, ApprovalDecisionRules.IfcDecisionBlockOf(Approver, Author, null, Checker));
        Assert.Equal(IfcDecisionBlock.Author, ApprovalDecisionRules.IfcDecisionBlockOf(Approver, Approver, Author, Approver));
        Assert.Equal(IfcDecisionBlock.Author, ApprovalDecisionRules.IfcDecisionBlockOf(Approver, Author, Approver, Approver));
    }

    [Fact]
    public void OnePersonOneStep_CountsClickerAndPrincipalSinceTheLastSend()
    {
        static IfcReleaseDecision Row(int id, string action, int actor, int? onBehalfOf = null) =>
            new() { Id = id, Action = action, ActorUserId = actor, OnBehalfOfUserId = onBehalfOf };
        IfcReleaseDecision[] rows =
        [
            Row(1, IfcReleaseDecisionActions.Submit, Author),
            Row(2, IfcReleaseDecisionActions.Approve, 4),
            Row(3, IfcReleaseDecisionActions.Return, Approver),
            Row(4, IfcReleaseDecisionActions.Submit, Author),
            Row(5, IfcReleaseDecisionActions.Approve, Checker, onBehalfOf: 8),
        ];

        Assert.True(ApprovalDecisionRules.IfcPersonAlreadyDecided(rows, Checker));
        Assert.True(ApprovalDecisionRules.IfcPersonAlreadyDecided(rows, Approver, 8));
        Assert.False(ApprovalDecisionRules.IfcPersonAlreadyDecided(rows, 4));
        // The delegator counts too, so a delegate's inbox cannot offer a packet the server refuses.
        Assert.Equal([Checker, 8], ApprovalDecisionRules.IfcDecidersSinceLastSend(rows));
    }

    [Fact]
    public void Overdue_OnlyAfterTheSlaHasPassed()
    {
        var start = new DateTime(2026, 12, 5, 8, 0, 0, DateTimeKind.Utc);

        Assert.False(ApprovalDecisionRules.IfcIsOverdue(start, 24, start.AddHours(24)));
        Assert.True(ApprovalDecisionRules.IfcIsOverdue(start, 24, start.AddHours(24).AddSeconds(1)));
        Assert.False(ApprovalDecisionRules.IfcIsOverdue(null, 24, start.AddYears(1)));
    }
}
