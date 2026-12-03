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
    [InlineData(null, PendingApprovalSources.DesignTask, false)]
    [InlineData("DesignReview", PendingApprovalSources.DesignReview, false)]
    public void Covers_OnlyDelegableSourcesInTheScope(string? sources, string source, bool expected) =>
        Assert.Equal(expected, ApprovalDelegationService.Covers(sources, source));

    [Theory]
    [InlineData(null, "Quote", true)]
    [InlineData("Quote,MaterialRequest", "MaterialRequest", true)]
    [InlineData("Quote", "VariationOrder", false)]
    [InlineData(null, null, true)]
    public void ScopesOverlap_WhenTheyShareASource(string? left, string? right, bool expected) =>
        Assert.Equal(expected, ApprovalDelegationService.ScopesOverlap(left, right));

    [Fact]
    public void StatusOf_CountsBothDaysAndRevokingWins()
    {
        Assert.Equal("Upcoming", ApprovalDelegationService.StatusOf(Monday, Monday.AddDays(2), null, Monday.AddDays(-1)));
        Assert.Equal("Active", ApprovalDelegationService.StatusOf(Monday, Monday.AddDays(2), null, Monday));
        Assert.Equal("Active", ApprovalDelegationService.StatusOf(Monday, Monday.AddDays(2), null, Monday.AddDays(2)));
        Assert.Equal("Ended", ApprovalDelegationService.StatusOf(Monday, Monday.AddDays(2), null, Monday.AddDays(3)));
        Assert.Equal("Revoked", ApprovalDelegationService.StatusOf(Monday, Monday.AddDays(2), DateTime.UtcNow, Monday));
    }
}
