using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>The weekly payment run end to end (HD-03, #526): Kế toán locks it, the chosen BGĐ member decides.</summary>
public sealed class PaymentBatchesControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Root = "/api/finance/payment-batches";

    [Fact]
    public async Task Board_WithoutPermission_IsForbidden()
    {
        await LoginAsync("SALE");

        using var response = await Client.GetAsync(Root);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Run_IsLockedByAccountant_DecidedLineByLine_AndOnlyApprovedLinesArePaid()
    {
        var (accountantId, bgdId, approved, returned, late) = await SeedCheckedRequestsAsync();
        var projectId = await WithDbAsync(db => db.PaymentRequests.Where(x => x.Id == approved)
            .Select(x => x.Contract.OperationalProjectId!.Value).SingleAsync());
        Task SetProjectStatusAsync(OperationalProjectStatus status) => WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(x => x.Id == projectId);
            project.Status = status;
            await db.SaveChangesAsync();
        });

        await LoginAsync("ACCOUNTANT");
        var board = await GetAsync(Root);
        var openRun = board.GetProperty("openRun");
        openRun.GetProperty("canSubmit").GetBoolean().Should().BeTrue();
        openRun.GetProperty("laterCount").GetInt32().Should().Be(1);
        openRun.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("paymentRequestId").GetInt32())
            .Should().BeEquivalentTo([approved, returned]);
        // A supply contract needs no QS batch, so its lines say nothing about one (FR-052).
        openRun.GetProperty("items")[0].GetProperty("qs").ValueKind.Should().Be(JsonValueKind.Null);
        var approvers = (await GetAsync(Root + "/approvers")).EnumerateArray()
            .Select(x => x.GetProperty("id").GetInt32()).ToList();
        approvers.Should().Contain(bgdId).And.NotContain(accountantId);
        var cutoffDate = openRun.GetProperty("cutoffDate").GetString();

        // Nobody approves a payment request outside a run.
        await LoginAsync("BGD");
        using var outsideRun = await PostAsync($"/api/finance/payment-requests/{approved}/decision",
            new { approved = true, rowVersion = Line(openRun, approved).RowVersion });
        outsideRun.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(outsideRun)).GetProperty("code").GetString().Should().Be("PAYMENT_APPROVE_IN_BATCH_ONLY");
        await LoginAsync("ACCOUNTANT");
        using var selfChosen = await PostAsync(Root, new { cutoffDate, approverUserId = accountantId });
        selfChosen.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // A cancelled project is left out of the open run, so it cannot hold up other projects' payments.
        await SetProjectStatusAsync(OperationalProjectStatus.Cancelled);
        var cancelledRun = (await GetAsync(Root)).GetProperty("openRun");
        cancelledRun.GetProperty("items").GetArrayLength().Should().Be(0);
        cancelledRun.GetProperty("blockedByQs").GetArrayLength().Should().BeGreaterThan(0);
        // Its older requests no longer pull the run back to the passed cut-off.
        cancelledRun.GetProperty("cutoffDate").GetString().Should().NotBe(cutoffDate);
        using var blockedRun = await PostAsync(Root, new { cutoffDate, approverUserId = bgdId });
        blockedRun.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(blockedRun)).GetProperty("code").GetString().Should().Be("PAYMENT_BATCH_RUN_CHANGED");
        (await WithDbAsync(db => db.PaymentBatchItems.AnyAsync(x => x.PaymentRequestId == approved))).Should().BeFalse();
        await SetProjectStatusAsync(OperationalProjectStatus.Active);

        using var submit = await PostAsync(Root, new { cutoffDate, approverUserId = bgdId });
        submit.StatusCode.Should().Be(HttpStatusCode.OK, await submit.Content.ReadAsStringAsync());
        var batch = await ReadJsonAsync(submit);
        var batchId = batch.GetProperty("id").GetInt32();
        batch.GetProperty("totals")[0].GetProperty("amount").GetDecimal().Should().Be(3000m);

        // The approver is reviewing this line, so its contract cannot be deleted from under the run.
        var contractId = await WithDbAsync(db => db.PaymentRequests.AsNoTracking()
            .Where(x => x.Id == returned).Select(x => x.ContractId).SingleAsync());
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contractId}/deletion-impact"));
        var blocker = impact.GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("key").GetString() == "contract.financeCommittedPayments");
        blocker.GetProperty("action").GetString().Should().Be("Block");
        blocker.GetProperty("examples").EnumerateArray().Select(x => x.GetString()).Should().Contain(returned.ToString());

        await LoginAsync("BGD");
        batch = await GetAsync($"{Root}/{batchId}");
        using var noReason = await DecideAsync(batchId, Line(batch, returned), approved: false);
        noReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var approve = await DecideAsync(batchId, Line(batch, approved), approved: true);
        approve.StatusCode.Should().Be(HttpStatusCode.OK, await approve.Content.ReadAsStringAsync());

        // Legacy data can have an approved payment and a waiting line on a cancelled project.
        await SetProjectStatusAsync(OperationalProjectStatus.Cancelled);
        using var blockedApproval = await DecideAsync(batchId, Line(batch, returned), approved: true);
        blockedApproval.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(blockedApproval)).GetProperty("code").GetString().Should().Be("PROJECT_CANCELLED_RECORD_ACTION");
        using var sendBack = await DecideAsync(batchId, Line(batch, returned), approved: false, "Sai số tiền hóa đơn");
        sendBack.StatusCode.Should().Be(HttpStatusCode.OK, await sendBack.Content.ReadAsStringAsync());
        (await ReadJsonAsync(sendBack)).GetProperty("status").GetString().Should().Be("AwaitingPayment");

        var stored = await WithDbAsync(db => db.PaymentRequests.AsNoTracking()
            .Where(x => x.Id == approved || x.Id == returned || x.Id == late).ToDictionaryAsync(x => x.Id));
        stored[approved].Status.Should().Be(PaymentRequestStatus.Approved);
        stored[approved].ApprovedByUserId.Should().Be(bgdId);
        stored[returned].Status.Should().Be(PaymentRequestStatus.Rejected);
        stored[returned].DecisionReason.Should().Be("Sai số tiền hóa đơn");
        stored[late].Status.Should().Be(PaymentRequestStatus.ReadyForApproval);
        (await WithDbAsync(db => db.ApprovalEmails.CountAsync(x =>
                x.RefEntityType == nameof(PaymentBatch) && x.RefEntityId == batchId)))
            .Should().BeGreaterThanOrEqualTo(2);

        using var export = await Client.GetAsync($"{Root}/{batchId}/export");
        export.StatusCode.Should().Be(HttpStatusCode.OK);
        export.Content.Headers.ContentType!.MediaType.Should().Be(PaymentBatchWorkbook.ContentType);

        // The pay day depends on today's weekday, so both sides of it are set here.
        await LoginAsync("ACCOUNTANT");
        var today = await WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));
        await SetPayDateAsync(batchId, today.AddDays(1));
        using var early = await PayAsync(approved, stored[approved].RowVersion);
        early.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(early)).GetProperty("code").GetString().Should().Be("PAYMENT_BEFORE_PAY_DAY");
        await SetPayDateAsync(batchId, today);
        using var paid = await PayAsync(approved, stored[approved].RowVersion);
        paid.StatusCode.Should().Be(HttpStatusCode.OK, await paid.Content.ReadAsStringAsync());
        using var refused = await PayAsync(returned, stored[returned].RowVersion);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static (int ItemId, string RowVersion) Line(JsonElement batch, int paymentRequestId)
    {
        var item = batch.GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("paymentRequestId").GetInt32() == paymentRequestId);
        return (item.GetProperty("id").GetInt32(), item.GetProperty("paymentRowVersion").GetString()!);
    }

    private Task<HttpResponseMessage> DecideAsync(int batchId, (int ItemId, string RowVersion) line, bool approved,
        string? reason = null) => PostAsync($"{Root}/{batchId}/items/{line.ItemId}/decision",
        new { approved, reason, rowVersion = line.RowVersion });

    private Task<HttpResponseMessage> PayAsync(int paymentRequestId, byte[] rowVersion) => PostAsync(
        $"/api/finance/payment-requests/{paymentRequestId}/pay", new { rowVersion = Convert.ToBase64String(rowVersion) });

    private Task SetPayDateAsync(int batchId, DateOnly payDate) => WithDbAsync(async db =>
    {
        (await db.PaymentBatches.SingleAsync(x => x.Id == batchId)).PayDate = payDate;
        await db.SaveChangesAsync();
    });

    private Task LoginAsync(string role) =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));

    private async Task<JsonElement> GetAsync(string url)
    {
        using var response = await Client.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await ReadJsonAsync(response);
    }

    private async Task<HttpResponseMessage> PostAsync(string url, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    /// <summary>Two requests checked before the last cut-off (8 days ago) and one checked just now.</summary>
    private Task<(int AccountantId, int BgdId, int First, int Second, int Late)> SeedCheckedRequestsAsync() =>
        WithDbAsync(async db =>
        {
            var accountantId = await UserIdAsync(db, "ACCOUNTANT");
            var vendor = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = "V-RUN", CompanyName = "Run Vendor", VendorType = VendorType.Supplier };
            var customer = new Customer { Type = CustomerType.Company, Name = "Run Customer", SourceCode = "referral" };
            db.AddRange(vendor, customer);
            await db.SaveChangesAsync();
            var project = new OperationalProject
            {
                Code = "PJ-RUN",
                Name = "Run Project",
                CustomerId = customer.Id,
                ProjectManagerUserId = await UserIdAsync(db, "PM"),
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            var contract = new Contract
            {
                ContractNumber = "HD-RUN",
                CustomerId = customer.Id,
                VendorId = vendor.Id,
                OperationalProjectId = project.Id,
                Direction = ContractDirection.Downstream,
                Type = ContractType.Supply,
                Status = ContractStatus.InProgress,
                Value = 100_000m,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();

            var now = DateTime.UtcNow;
            var requests = new[] { (1000m, now.AddDays(-8)), (2000m, now.AddDays(-8)), (500m, now.AddMinutes(1)) }
                .Select((row, index) => new PaymentRequest
                {
                    Code = $"PAY-RUN-{index}",
                    ContractId = contract.Id,
                    VendorId = vendor.Id,
                    SupplierInvoiceNumber = $"INV-RUN-{index}",
                    InvoiceDate = new DateOnly(2026, 8, 1),
                    InvoiceAmount = row.Item1,
                    Status = PaymentRequestStatus.ReadyForApproval,
                    ReceivedAt = row.Item2,
                    ValidatedAt = row.Item2,
                    ValidatedByUserId = accountantId,
                    SubmittedByUserId = accountantId,
                    AssignedAccountantUserId = accountantId,
                    CreatedByUserId = accountantId,
                }).ToList();
            db.PaymentRequests.AddRange(requests);
            await db.SaveChangesAsync();
            return (accountantId, await UserIdAsync(db, "BGD"), requests[0].Id, requests[1].Id, requests[2].Id);
        });

    private static Task<int> UserIdAsync(AppDbContext db, string roleCode) => db.Users
        .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[roleCode])
        .Select(user => user.Id).SingleAsync();
}
