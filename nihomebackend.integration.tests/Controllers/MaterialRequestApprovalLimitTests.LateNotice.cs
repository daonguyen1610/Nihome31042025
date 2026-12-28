using System.Net;
using System.Text.Json;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>#752 (FR-052): a request sent with less notice than ADMIN asks for needs a reason.</summary>
public sealed partial class MaterialRequestApprovalLimitTests
{
    private const string LateReasonCode = "RESOURCE_REQUEST_LATE_REASON_REQUIRED";

    [Fact]
    public async Task ARequestOnShortNotice_IsSentOnlyWithAReason_WhichTheApproverCanRead()
    {
        var fixture = await SeedProjectAsync();
        var draft = await DraftRequestAsync(fixture, 10m, days: 2);

        foreach (var reason in new[] { null, "  ab  " })
        {
            using var refused = await SubmitAsync(fixture, draft, reason);
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(refused);
            body.GetProperty("code").GetString().Should().Be(LateReasonCode);
            body.GetProperty("params").GetProperty("days").GetInt32().Should().Be(2);
            body.GetProperty("params").GetProperty("required").GetInt32().Should().Be(7);
        }
        (await StatusAsync(Id(draft))).Should().Be(MaterialRequestStatus.Draft);

        using var sent = await SubmitAsync(fixture, draft, "  Đổ bê tông sớm hơn kế hoạch  ");
        sent.StatusCode.Should().Be(HttpStatusCode.OK, await sent.Content.ReadAsStringAsync());
        AssertLateNotice(await ReadJsonAsync(sent));

        await LoginAsync("SITE_COMMANDER");
        var requests = $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests";
        var list = await ReadJsonAsync(await Client.GetAsync(requests));
        AssertLateNotice(list.GetProperty("items").EnumerateArray().Single());
        AssertLateNotice(await ReadJsonAsync(await Client.GetAsync($"{requests}/{Id(draft)}")));
    }

    [Theory]
    [InlineData(2_000, HttpStatusCode.OK)]
    [InlineData(2_001, HttpStatusCode.BadRequest)]
    public async Task TheReasonLimit_CountsTheTextWithoutItsOuterSpaces(int length, HttpStatusCode expected)
    {
        var fixture = await SeedProjectAsync();
        var draft = await DraftRequestAsync(fixture, 10m, days: 2);

        using var sent = await SubmitAsync(fixture, draft, $"  {new string('a', length)}  ");

        sent.StatusCode.Should().Be(expected, await sent.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AShortNoticeRequestOverTheBoq_IsRefusedBeforeItIsSplit()
    {
        (await AdminSetsLimitAsync(HighLimit)).StatusCode.Should().Be(HttpStatusCode.OK);
        var fixture = await SeedProjectAsync();
        var draft = await DraftRequestAsync(fixture, 1_200m, days: 2);

        using var refused = await SubmitExcessAsync(fixture, draft, 1_000m);

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be(LateReasonCode);
        (await ProjectRequestsAsync(fixture)).Should().ContainSingle()
            .Which.Lines.Single().RequestedQuantity.Should().Be(1_200m);
    }

    [Fact]
    public async Task ALateRequestOverTheBoq_ReturnedAtTheSite_NeedsAReasonAgain()
    {
        (await AdminSetsLimitAsync(HighLimit)).StatusCode.Should().Be(HttpStatusCode.OK);
        var fixture = await SeedProjectAsync();
        var draft = await DraftRequestAsync(fixture, 1_200m, days: 2);
        var path = $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{Id(draft)}";
        using var submitted = await SubmitExcessAsync(fixture, draft, 1_000m, reason: "Đổ bê tông sớm hơn kế hoạch");
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        var sent = await ReadJsonAsync(submitted);
        AssertLateNotice(sent);

        await LoginAsync("SITE_COMMANDER");
        using var returned = await PostAsync($"{path}/site-check",
            new { approved = false, reason = "Ghi rõ vị trí đổ", rowVersion = Version(sent) });
        returned.StatusCode.Should().Be(HttpStatusCode.OK, await returned.Content.ReadAsStringAsync());
        var back = await ReadJsonAsync(returned);

        await LoginAsync("PROCUREMENT");
        using var refused = await SubmitAsync(fixture, back);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be(LateReasonCode);

        using var again = await SubmitAsync(fixture, back, "Vẫn cần gấp");
        again.StatusCode.Should().Be(HttpStatusCode.OK, await again.Content.ReadAsStringAsync());
        (await ReadJsonAsync(again)).GetProperty("approvalHistory").EnumerateArray()
            .Count(x => x.GetProperty("state").GetString() == "LateNotice").Should().Be(2);
    }

    private static void AssertLateNotice(JsonElement request)
    {
        var note = request.GetProperty("approvalHistory").EnumerateArray()
            .Single(x => x.GetProperty("state").GetString() == "LateNotice");
        note.GetProperty("reason").GetString().Should().Be("Đổ bê tông sớm hơn kế hoạch");
        note.GetProperty("daysLeft").GetInt32().Should().Be(2);
        note.GetProperty("requiredDays").GetInt32().Should().Be(7);
    }
}
