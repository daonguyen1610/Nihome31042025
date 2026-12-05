using NihomeBackend.Models;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public class IfcApprovalRulesTests
{
    private const int Author = 1, Manager = 2, Pm = 3, Extra = 4;

    private static QuoteWorkflowStep Step(int order, string role, bool everyone = false) =>
        new(order, $"Bước {order}", role, 24, everyone);

    private static readonly QuoteWorkflowStep[] Default = [Step(1, "DESIGN_MANAGER"), Step(2, "PM")];
    private static readonly QuoteWorkflowStep[] WithExtra =
        [Step(1, "DESIGN_MANAGER"), Step(2, "DEPT_HEAD:DESIGN"), Step(3, "PM")];

    private static IfcChain Build(IReadOnlyList<QuoteWorkflowStep> flow, int? manager = Manager, int? pm = Pm,
        int[]? authors = null, int[]? chosen = null, bool holdsRole = true) =>
        ApprovalDecisionRules.IfcBuildChain(flow, manager, pm, authors ?? [Author], chosen ?? [], (_, _) => holdsRole);

    [Fact]
    public void Chain_DefaultFlow_ManagerThenPm()
    {
        var chain = Build(Default);

        Assert.Empty(chain.Problems);
        Assert.Equal(new int?[] { Manager, Pm }, chain.Steps.Select(step => step.ApproverUserId));
        Assert.DoesNotContain(chain.Steps, step => step.Skipped);
    }

    [Fact]
    public void Chain_ManagerWroteIt_SkipsTheirStepAndKeepsThePm()
    {
        var chain = Build(Default, authors: [Manager]);

        Assert.Empty(chain.Problems);
        Assert.Equal(new[] { true, false }, chain.Steps.Select(step => step.Skipped));
    }

    [Theory]
    [InlineData(Manager, Pm, new[] { Pm }, "IFC_AUTHOR_IS_APPROVER")]
    [InlineData(Pm, Pm, new[] { Author }, "IFC_APPROVERS_SAME_PERSON")]
    [InlineData(Pm, Pm, new[] { Pm }, "IFC_APPROVAL_CHAIN_EMPTY")]
    [InlineData(Manager, Pm, new[] { Manager, Pm }, "IFC_APPROVAL_CHAIN_EMPTY")]
    public void Chain_AuthorsAndSharedPeople_AreRefused(int manager, int pm, int[] authors, string code) =>
        Assert.Equal(code, Assert.Single(Build(Default, manager, pm, authors).Problems).Code);

    [Fact]
    public void Chain_PmOnlyFlowWrittenByThePm_IsEmpty() =>
        Assert.Equal("IFC_APPROVAL_CHAIN_EMPTY", Assert.Single(Build([Step(1, "PM")], authors: [Pm]).Problems).Code);

    [Fact]
    public void Chain_MissingPeople_NamesEachOne() =>
        Assert.Equal(new[] { "IFC_PM_MISSING", "IFC_DESIGN_MANAGER_MISSING" },
            Build(Default, manager: null, pm: null).Problems.Select(problem => problem.Code));

    [Fact]
    public void Chain_PmOnlyFlow_NeedsNoManager() => Assert.Empty(Build([Step(1, "PM")], manager: null).Problems);

    [Fact]
    public void Chain_NoFlow_IsRefused() =>
        Assert.Equal("IFC_APPROVAL_FLOW_MISSING", Assert.Single(Build([]).Problems).Code);

    [Fact]
    public void Chain_FlowWithoutPmLast_CoApproversOrEveryone_IsInvalid()
    {
        QuoteWorkflowStep[][] flows =
        [
            [Step(1, "PM"), Step(2, "DESIGN_MANAGER")],
            [Step(1, "DESIGN_MANAGER"), Step(1, "DEPT_HEAD:DESIGN"), Step(2, "PM")],
            [Step(1, "DESIGN_MANAGER", everyone: true), Step(2, "PM")],
        ];

        foreach (var flow in flows)
            Assert.Equal("IFC_APPROVAL_FLOW_INVALID", Assert.Single(Build(flow).Problems).Code);
    }

    [Theory]
    [InlineData(new int[0], true, "IFC_APPROVER_NOT_CHOSEN")]
    [InlineData(new[] { Extra }, false, "IFC_APPROVER_NOT_CHOSEN")]
    [InlineData(new[] { Extra, 9 }, true, "IFC_APPROVER_NOT_CHOSEN")]
    [InlineData(new[] { Author }, true, "IFC_AUTHOR_IS_APPROVER")]
    [InlineData(new[] { Manager }, true, "IFC_APPROVER_TWICE")]
    [InlineData(new[] { Pm }, true, "IFC_APPROVER_TWICE")]
    public void Chain_ChosenStep_NeedsSomeoneElseWhoHoldsTheRole(int[] chosen, bool holdsRole, string code) =>
        Assert.Equal(code, Assert.Single(Build(WithExtra, chosen: chosen, holdsRole: holdsRole).Problems).Code);

    [Fact]
    public void Chain_Preview_DoesNotAskForTheChosenPeopleYet() =>
        Assert.Empty(ApprovalDecisionRules.IfcBuildChain(WithExtra, Manager, Pm, [Author], null, (_, _) => true).Problems);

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
        Assert.Equal(IfcDecisionBlock.None, ApprovalDecisionRules.IfcDecisionBlockOf(Pm, Author, null, Pm));
        Assert.Equal(IfcDecisionBlock.NotYourTurn, ApprovalDecisionRules.IfcDecisionBlockOf(Pm, Author, null, Manager));
        Assert.Equal(IfcDecisionBlock.Author, ApprovalDecisionRules.IfcDecisionBlockOf(Pm, Pm, Author, Pm));
        Assert.Equal(IfcDecisionBlock.Author, ApprovalDecisionRules.IfcDecisionBlockOf(Pm, Author, Pm, Pm));
    }

    [Fact]
    public void OnePersonOneStep_CountsClickerAndPrincipalSinceTheLastSend()
    {
        static IfcReleaseDecision Row(int id, string action, int actor, int? onBehalfOf = null) =>
            new() { Id = id, Action = action, ActorUserId = actor, OnBehalfOfUserId = onBehalfOf };
        IfcReleaseDecision[] rows =
        [
            Row(1, IfcReleaseDecisionActions.Submit, Author),
            Row(2, IfcReleaseDecisionActions.Approve, Extra),
            Row(3, IfcReleaseDecisionActions.Return, Pm),
            Row(4, IfcReleaseDecisionActions.Submit, Author),
            Row(5, IfcReleaseDecisionActions.Approve, Manager, onBehalfOf: 8),
        ];

        Assert.True(ApprovalDecisionRules.IfcPersonAlreadyDecided(rows, Manager));
        Assert.True(ApprovalDecisionRules.IfcPersonAlreadyDecided(rows, Pm, 8));
        Assert.False(ApprovalDecisionRules.IfcPersonAlreadyDecided(rows, Extra));
        // The delegator counts too, so a delegate's inbox cannot offer a packet the server refuses.
        Assert.Equal([Manager, 8], ApprovalDecisionRules.IfcDecidersSinceLastSend(rows));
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
