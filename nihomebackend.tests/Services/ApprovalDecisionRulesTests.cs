using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class ApprovalDecisionRulesTests
{
    [Theory]
    [InlineData(0, null, true)]
    [InlineData(100, null, true)]
    [InlineData(0, 0, false)]
    [InlineData(1, 0, true)]
    [InlineData(99, 100, false)]
    [InlineData(100, 100, false)]
    [InlineData(101, 100, true)]
    public void RequiresBoardApproval_WhenTheLimitIsBlankOrExceeded(int amount, int? limit, bool expected) =>
        Assert.Equal(expected, ApprovalDecisionRules.RequiresBoardApproval(amount, limit));
}
