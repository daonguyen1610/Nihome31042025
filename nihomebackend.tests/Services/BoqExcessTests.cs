using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Tests.Services;

public sealed class BoqExcessTests
{
    [Theory]
    [InlineData(12, 10, 10, 2)]
    [InlineData(12, 0, 0, 12)]
    [InlineData(12, -3, 0, 12)]
    [InlineData(10, 10, 10, 0)]
    public void Split_sends_only_what_the_boq_still_allows(decimal requested, decimal remaining, decimal sent, decimal waiting) =>
        Assert.Equal((sent, waiting), BoqExcess.Split(requested, remaining));

    [Fact]
    public void Submit_needs_the_exact_split_the_server_computes()
    {
        List<BoqExcessRow> rows = [new(1, "VT-1", "m3", 12, 10, 2)];

        Assert.True(BoqExcess.NeedsConfirmation(rows, null));
        Assert.False(BoqExcess.NeedsConfirmation(rows, [new() { BoqLineId = 1, Sent = 10.0m }]));
        Assert.True(BoqExcess.NeedsConfirmation(rows, [new() { BoqLineId = 1, Sent = 4 }]));
        // A variation order freed the quantity after the preview: the old confirmation no longer applies.
        Assert.True(BoqExcess.NeedsConfirmation([], [new() { BoqLineId = 1, Sent = 10 }]));
        Assert.False(BoqExcess.NeedsConfirmation([], null));
    }

    [Fact]
    public void A_request_stops_waiting_once_it_is_sent()
    {
        var now = DateTime.UtcNow;
        var split = ResourceApprovalChain.Record(null, 1, BoqExcess.SplitState, "MR-2", now);
        var waiting = ResourceApprovalChain.Record(null, 1, BoqExcess.WaitingState, "MR-1", now);

        Assert.Null(BoqExcess.WaitingSource(null));
        Assert.Null(BoqExcess.WaitingSource(split));
        Assert.Equal("MR-1", BoqExcess.WaitingSource(waiting));
        Assert.Equal(string.Empty, BoqExcess.WaitingSource(
            ResourceApprovalChain.Record(null, 1, BoqExcess.WaitingState, null, now)));
        Assert.Null(BoqExcess.WaitingSource(ResourceApprovalChain.Record(waiting, 1, "PendingSiteCheck", null, now)));
        Assert.Null(BoqExcess.WaitingSource(ResourceApprovalChain.Record(waiting, 1, "PendingResourceSiteCheck", null, now)));
    }
}
