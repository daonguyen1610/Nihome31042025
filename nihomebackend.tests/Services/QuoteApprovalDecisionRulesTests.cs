using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public class QuoteApprovalDecisionRulesTests
{
    private const int Approver = 5;

    [Theory]
    [InlineData(1, 2, 3, true)]
    [InlineData(Approver, 2, 3, false)] // sent it
    [InlineData(1, Approver, 3, false)] // owns it
    [InlineData(1, 2, Approver, false)] // made it
    public void TheChosenApprover_DecidesOnlyAQuoteTheyHadNoHandIn(int sender, int owner, int creator, bool may) =>
        Assert.Equal(may, ApprovalDecisionRules.QuoteApproverMayDecide(Approver, sender, owner, creator, Approver));

    [Fact]
    public void SomeoneElse_DoesNotDecide() =>
        Assert.False(ApprovalDecisionRules.QuoteApproverMayDecide(Approver, 1, 2, 3, 9));
}
