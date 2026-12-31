using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using NihomeBackend.IntegrationTests.Infrastructure;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>Company loans with the default role grants (007 FR-075 to FR-078).</summary>
public sealed class LoansControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Url = "/api/finance/loans";

    private static DateOnly Day(int offset) => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(offset);

    [Fact]
    public async Task ALoanIsDrawnRepaidSettledAndReopenedByAReversal()
    {
        await LoginAsync("ACCOUNTANT");
        var loan = await CreateAsync("VAY-CL-01", "CreditLine", 1000);
        var id = loan.GetProperty("loan").GetProperty("id").GetInt32();
        var duplicate = await PostAsync(Url, LoanBody(" vay-cl-01 ", "CreditLine", 500));
        (await CodeAsync(duplicate)).Should().Be("LOAN_NUMBER_DUPLICATE");

        // The limit itself is allowed; one more đồng is not.
        var over = await DrawAsync(id, loan, "KU-1", 1001);
        (await CodeAsync(over)).Should().Be("LOAN_LIMIT_EXCEEDED");
        var drawn = await OkAsync(await DrawAsync(id, loan, "KU-1", 1000));
        var drawdownId = drawn.GetProperty("drawdowns")[0].GetProperty("id").GetInt32();

        // A write based on the version read before the drawdown is refused.
        (await DrawAsync(id, loan, "KU-2", 1)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var repayUrl = $"{Url}/{id}/drawdowns/{drawdownId}/repayments";
        var tooMuch = await PostAsync(repayUrl, Repayment(drawn, 1001));
        (await CodeAsync(tooMuch)).Should().Be("LOAN_REPAYMENT_EXCEEDS");
        var settleEarly = await PostAsync($"{Url}/{id}/settle", new { settledOn = Day(0), rowVersion = Version(drawn) });
        (await CodeAsync(settleEarly)).Should().Be("LOAN_NOT_SETTLEABLE");
        var repaid = (await OkAsync(await PostAsync(repayUrl, Repayment(drawn, 1000)))).GetProperty("loan");
        var repaymentId = repaid.GetProperty("drawdowns")[0].GetProperty("repayments")[0].GetProperty("id").GetInt32();
        var settled = await OkAsync(await PostAsync($"{Url}/{id}/settle",
            new { settledOn = Day(0), rowVersion = Version(repaid) }));
        settled.GetProperty("loan").GetProperty("status").GetString().Should().Be("Settled");

        var reversal = new { reversedOn = Day(0), reason = "Ghi nhầm khế ước", rowVersion = Version(settled) };
        (await PostAsync($"{Url}/repayments/{repaymentId}/reverse", reversal)).StatusCode
            .Should().Be(HttpStatusCode.Forbidden, "whoever records a repayment does not reverse it");

        await LoginAsync("BGD");
        var reopened = await OkAsync(await PostAsync($"{Url}/repayments/{repaymentId}/reverse", reversal));
        reopened.GetProperty("loan").GetProperty("status").GetString().Should().Be("Active");
        reopened.GetProperty("loan").GetProperty("outstanding").GetDecimal().Should().Be(1000);
        var history = await ReadJsonAsync(await Client.GetAsync($"{Url}/{id}/history"));
        history.EnumerateArray().Select(item => item.GetProperty("action").GetString())
            .Should().Contain(["Created", "DrawdownAdded", "Repaid", "Settled", "Reversed"]);
        var reverseEntry = history.EnumerateArray().Single(item => item.GetProperty("action").GetString() == "Reversed");
        using var reverseSnapshot = JsonDocument.Parse(reverseEntry.GetProperty("afterJson").GetString()!);
        reverseSnapshot.RootElement.GetProperty("Principal").GetDecimal().Should().Be(1000);
        reverseSnapshot.RootElement.GetProperty("ReversedOn").Deserialize<DateOnly>().Should().Be(reversal.reversedOn);
    }

    [Fact]
    public async Task OpeningPrincipalAboveZeroRequiresANoteWhenAddingOrEditingADrawdown()
    {
        await LoginAsync("ACCOUNTANT");
        var loan = await CreateAsync("VAY-GOC-01", "PerDrawdown", 1000);
        var id = loan.GetProperty("loan").GetProperty("id").GetInt32();
        var body = new
        {
            number = "KU-1",
            amount = 800,
            receivedOn = Day(-90),
            maturesOn = Day(180),
            openingPrincipalPaid = 100,
            openingNote = " ",
            rowVersion = Version(loan),
        };
        var url = $"{Url}/{id}/drawdowns";
        var missing = await PostAsync(url, body);
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodeAsync(missing)).Should().Be("LOAN_OPENING_NOTE_REQUIRED");

        var saved = await OkAsync(await PostAsync(url, body with { openingNote = "Bank statement" }));
        var drawdown = saved.GetProperty("drawdowns")[0];
        drawdown.GetProperty("openingNote").GetString().Should().Be("Bank statement");
        var refused = await Client.PutAsJsonAsync($"{url}/{drawdown.GetProperty("id").GetInt32()}",
            body with { rowVersion = Version(saved) });
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodeAsync(refused)).Should().Be("LOAN_OPENING_NOTE_REQUIRED");
    }

    [Fact]
    public async Task AClosedPeriodTakesNoRepayment()
    {
        var closed = Day(-70);
        await WithDbAsync(async db =>
        {
            db.AccountingPeriods.Add(new AccountingPeriod
            {
                Year = closed.Year,
                Month = closed.Month,
                Status = AccountingPeriodStatus.Closed,
            });
            await db.SaveChangesAsync();
        });
        await LoginAsync("ACCOUNTANT");
        var loan = await CreateAsync("VAY-KY-01", "PerDrawdown", 1000);
        var id = loan.GetProperty("loan").GetProperty("id").GetInt32();
        var drawn = await OkAsync(await DrawAsync(id, loan, "KU-1", 100));
        var drawdownId = drawn.GetProperty("drawdowns")[0].GetProperty("id").GetInt32();

        var refused = await PostAsync($"{Url}/{id}/drawdowns/{drawdownId}/repayments", new
        {
            paidOn = closed,
            principal = 10,
            interest = 0,
            bankReference = "UNC-1",
            rowVersion = Version(drawn),
        });

        (await CodeAsync(refused)).Should().Be("CASH_PERIOD_CLOSED");
    }

    [Fact]
    public async Task FilesOpenOnlyWithTheLoanRight()
    {
        await LoginAsync("ACCOUNTANT");
        var loan = await CreateAsync("VAY-TEP-01", "PerDrawdown", 1000);
        var id = loan.GetProperty("loan").GetProperty("id").GetInt32();
        using var form = new MultipartFormDataContent();
        var content = new ByteArrayContent([0x25, 0x50, 0x44, 0x46]);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(content, "file", "hop-dong-vay.pdf");
        form.Add(new StringContent(Version(loan)), "rowVersion");

        var added = await OkAsync(await Client.PostAsync($"{Url}/{id}/files", form));
        var fileId = added.GetProperty("files")[0].GetProperty("id").GetInt32();
        (await Client.GetAsync($"{Url}/{id}/files/{fileId}")).StatusCode.Should().Be(HttpStatusCode.OK);

        await LoginAsync("WAREHOUSE");
        (await Client.GetAsync($"{Url}/{id}/files/{fileId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task OnlySomeoneWhoSeesLoansCanFollowOne_AndHistoryNamesThem()
    {
        await LoginAsync("WAREHOUSE");
        var outsider = UserIdOf(Client);
        await LoginAsync("ACCOUNTANT");
        var follower = UserIdOf(Client);

        var refused = await PostAsync(Url, LoanBody("VAY-TD-01", "PerDrawdown", 1000, outsider));
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest, await refused.Content.ReadAsStringAsync());

        var loan = await OkAsync(await PostAsync(Url, LoanBody("VAY-TD-01", "PerDrawdown", 1000, follower)));
        var id = loan.GetProperty("loan").GetProperty("id").GetInt32();
        var history = await ReadJsonAsync(await Client.GetAsync($"{Url}/{id}/history"));
        using var after = JsonDocument.Parse(history[0].GetProperty("afterJson").GetString()!);
        after.RootElement.GetProperty("FollowerUserId").GetInt32().Should().Be(follower);
        history[0].GetProperty("afterFollowerName").GetString()
            .Should().NotBeNullOrWhiteSpace().And.Be(loan.GetProperty("loan").GetProperty("followerName").GetString());
    }

    private Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        return AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private static object LoanBody(string number, string method, decimal amount, int? followerUserId = null) => new
    {
        number,
        followerUserId,
        lender = "Ngân hàng Kiểm thử",
        signedOn = Day(-100),
        method,
        amount,
        currency = "VND",
        purpose = "Bổ sung vốn lưu động",
        expiresOn = Day(365),
    };

    private async Task<JsonElement> CreateAsync(string number, string method, decimal amount) =>
        await OkAsync(await PostAsync(Url, LoanBody(number, method, amount)));

    private Task<HttpResponseMessage> DrawAsync(int id, JsonElement loan, string number, decimal amount) =>
        PostAsync($"{Url}/{id}/drawdowns", new
        {
            number,
            amount,
            receivedOn = Day(-90),
            maturesOn = Day(180),
            rowVersion = Version(loan),
        });

    private static object Repayment(JsonElement loan, decimal principal) => new
    {
        paidOn = Day(0),
        principal,
        interest = 0,
        bankReference = "UNC-2026",
        rowVersion = Version(loan),
    };

    private async Task<HttpResponseMessage> PostAsync(string url, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return await Client.SendAsync(request);
    }

    private static string Version(JsonElement detail) => detail.GetProperty("rowVersion").GetString()!;

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
        return await ReadJsonAsync(response);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        return (await ReadJsonAsync(response)).GetProperty("code").GetString();
    }
}
