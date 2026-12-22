using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using Xunit;

namespace nihomebackend.tests.Services;

/// <summary>The pure rules of approval delegation: scope, overlap and status by date.</summary>
public class ApprovalDelegationRulesTests
{
    private static readonly DateOnly Monday = new(2026, 12, 7);

    [Theory]
    [InlineData(null, PendingApprovalSources.MaterialRequest, true)]
    [InlineData("MaterialRequest,VariationOrder", PendingApprovalSources.VariationOrder, true)]
    [InlineData("MaterialRequest", PendingApprovalSources.Quote, false)]
    [InlineData(null, PendingApprovalSources.DesignTask, true)]
    [InlineData(null, PendingApprovalSources.DesignReview, false)]
    [InlineData("DesignReview", PendingApprovalSources.DesignReview, false)]
    [InlineData(null, PendingApprovalSources.Complaint, false)]
    [InlineData("Quote,Complaint", PendingApprovalSources.Complaint, true)]
    public void Covers_OnlyDelegableSourcesInTheScope(string? sources, string source, bool expected) =>
        Assert.Equal(expected, ApprovalDelegationRules.Covers(sources, source));

    [Theory]
    [InlineData(null, "Quote", true)]
    [InlineData("Quote,MaterialRequest", "MaterialRequest", true)]
    [InlineData("Quote", "VariationOrder", false)]
    [InlineData(null, null, true)]
    [InlineData("Quote,CmSchedule", "VariationOrder,CmSchedule", true)]
    [InlineData(null, "Complaint", false)]
    public void ScopesOverlap_WhenTheyShareASource(string? left, string? right, bool expected) =>
        Assert.Equal(expected, ApprovalDelegationRules.ScopesOverlap(left, right));

    [Fact]
    public void StatusOf_CountsBothDaysAndRevokingWins()
    {
        Assert.Equal("Upcoming", ApprovalDelegationRules.StatusOf(Monday, Monday.AddDays(2), null, Monday.AddDays(-1)));
        Assert.Equal("Active", ApprovalDelegationRules.StatusOf(Monday, Monday.AddDays(2), null, Monday));
        Assert.Equal("Active", ApprovalDelegationRules.StatusOf(Monday, Monday.AddDays(2), null, Monday.AddDays(2)));
        Assert.Equal("Ended", ApprovalDelegationRules.StatusOf(Monday, Monday.AddDays(2), null, Monday.AddDays(3)));
        Assert.Equal("Revoked", ApprovalDelegationRules.StatusOf(Monday, Monday.AddDays(2), DateTime.UtcNow, Monday));
    }

    [Fact]
    public void EveryDelegableSourceHasAViewPermission() =>
        Assert.All(ApprovalDelegationRules.DelegableSources, source => Assert.NotNull(ApprovalDelegationRules.ViewPermissionOf(source)));

    [Theory]
    [InlineData("Approve", "approve")]
    [InlineData("approve", "approve")]
    [InlineData("Reject", "reject")]
    [InlineData(null, "reject")]
    public void Actions_NameTheDecision(string? decision, string expected) =>
        Assert.Equal(expected, ApprovalDelegationActions.Of(decision));
}
