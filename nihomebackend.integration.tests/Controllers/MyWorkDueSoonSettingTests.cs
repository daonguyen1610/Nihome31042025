using System.Net;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// The "sắp đến hạn" window of Việc của tôi is an ADMIN setting (1 to 90 days), not a constant.
/// Admin changes it; the KTS who owns the task sees the effect.
/// </summary>
public sealed class MyWorkDueSoonSettingTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Url = "/api/site-settings/my-work-due-soon";

    private async Task<HttpResponseMessage> AdminSetsAsync(int days)
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        return await Client.PutAsJsonAsync(Url, new { days });
    }

    private async Task<(int DueSoonDays, bool IsDueSoon)> ArchitectSeesTaskAsync(int taskId)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, WorkTaskFixture.AssigneeRole));
        var body = await ReadJsonAsync(await Client.GetAsync("/api/my-work"));
        var item = body.GetProperty("items").EnumerateArray().Single(entry => entry.GetProperty("id").GetInt32() == taskId);
        return (body.GetProperty("dueSoonDays").GetInt32(), item.GetProperty("isDueSoon").GetBoolean());
    }

    [Fact]
    public async Task DefaultWindowIsThreeDays_AndAdminCanReadIt()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var body = await ReadJsonAsync(await Client.GetAsync(Url));

        body.GetProperty("days").GetInt32().Should().Be(ReminderDefaults.DaysBefore);
        body.GetProperty("min").GetInt32().Should().Be(1);
        body.GetProperty("max").GetInt32().Should().Be(90);
    }

    [Fact]
    public async Task ATaskDueInFiveDays_IsDueSoonWithSevenDays_AndNotWithThree()
    {
        var (_, taskId) = await WithDbAsync(db => WorkTaskFixture.AddAsync(db, startOffsetDays: 1, endOffsetDays: 5));

        (await AdminSetsAsync(7)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ArchitectSeesTaskAsync(taskId)).Should().Be((7, true));

        (await AdminSetsAsync(3)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ArchitectSeesTaskAsync(taskId)).Should().Be((3, false));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(90)]
    public async Task TheBoundariesAreAccepted(int days)
    {
        var response = await AdminSetsAsync(days);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(response)).GetProperty("days").GetInt32().Should().Be(days);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(91)]
    public async Task AValueOutsideOneToNinety_IsRefusedWithCode_AndTheSettingStays(int days)
    {
        (await AdminSetsAsync(5)).StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await AdminSetsAsync(days);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("code").GetString().Should().Be("MY_WORK_DUE_SOON_DAYS_INVALID");
        body.GetProperty("field").GetString().Should().Be("days");
        (await ReadJsonAsync(await Client.GetAsync(Url))).GetProperty("days").GetInt32().Should().Be(5);
    }

    [Fact]
    public async Task ABusinessRoleWithoutSettingsRights_CannotChangeIt()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, WorkTaskFixture.AssigneeRole));

        (await Client.PutAsJsonAsync(Url, new { days = 10 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
