using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class PaymentBatchServiceTests
{
    private const int AccountantId = 1;
    private const int BoardId = 2;
    private const int OtherBoardId = 3;
    private static readonly byte[] Version = [0, 0, 0, 0, 0, 0, 0, 1];
    private static readonly string Token = Convert.ToBase64String(Version);

    [Fact]
    public async Task Submit_TakesOnlyRequestsCheckedBeforeTheCutoff()
    {
        await using var db = DbContextFactory.Create();
        var early = await SeedAsync(db, 1, DateTime.UtcNow.AddDays(-8));
        await SeedAsync(db, 2, DateTime.UtcNow.AddMinutes(1));

        var batch = await SubmitAsync(Service(db));

        Assert.Equal(early.Id, Assert.Single(batch.Items).PaymentRequestId);
    }

    [Fact]
    public async Task Submit_LeavesACancelledProjectOutAndStillLocksTheOthers()
    {
        await using var db = DbContextFactory.Create();
        var held = await SeedAsync(db, 1, DateTime.UtcNow.AddDays(-8));
        var payable = await SeedAsync(db, 2, DateTime.UtcNow.AddDays(-8));
        held.Contract.OperationalProject!.Status = OperationalProjectStatus.Cancelled;
        await db.SaveChangesAsync();

        var batch = await SubmitAsync(Service(db));

        Assert.Equal(payable.Id, Assert.Single(batch.Items).PaymentRequestId);
    }

    [Theory]
    [InlineData(AccountantId)]
    [InlineData(99)]
    public async Task Submit_ToSomeoneWhoPreparedItOrLacksTheRight_IsRefused(int approverId)
    {
        await using var db = DbContextFactory.Create();
        await SeedAsync(db, 1, DateTime.UtcNow.AddDays(-8));

        var error = await Assert.ThrowsAsync<FinanceOperationException>(() => SubmitAsync(Service(db), approverId));

        Assert.Equal("PAYMENT_BATCH_APPROVER_INVALID", error.Code);
        Assert.Empty(db.PaymentBatches);
    }

    [Fact]
    public async Task Decide_ApprovesOneLineAndReturnsAnother_EachOnItsOwn()
    {
        await using var db = DbContextFactory.Create();
        var first = await SeedAsync(db, 1, DateTime.UtcNow.AddDays(-8));
        var second = await SeedAsync(db, 2, DateTime.UtcNow.AddDays(-8));
        var service = Service(db);
        var batch = await SubmitAsync(service);
        int Line(PaymentRequest request) => batch.Items.Single(x => x.PaymentRequestId == request.Id).Id;

        var noReason = await Assert.ThrowsAsync<FinanceOperationException>(() =>
            service.DecideAsync(batch.Id, Line(second), Decision(false), BoardId, BoardId));
        await service.DecideAsync(batch.Id, Line(first), Decision(true), BoardId, BoardId);
        await service.DecideAsync(batch.Id, Line(second), Decision(false, "Sai số tiền"), BoardId, BoardId);

        Assert.Equal("PAYMENT_BATCH_REASON_REQUIRED", noReason.Code);
        Assert.Equal(PaymentRequestStatus.Approved, first.Status);
        Assert.Equal(PaymentRequestStatus.Rejected, second.Status);
        Assert.Equal("Sai số tiền", second.DecisionReason);
    }

    [Fact]
    public async Task Decide_ByAHolderWhoWasNotChosen_IsRefused()
    {
        await using var db = DbContextFactory.Create();
        var request = await SeedAsync(db, 1, DateTime.UtcNow.AddDays(-8));
        var service = Service(db);
        var batch = await SubmitAsync(service);

        var error = await Assert.ThrowsAsync<FinanceOperationException>(() => service.DecideAsync(
            batch.Id, batch.Items.Single().Id, Decision(true), OtherBoardId, OtherBoardId));

        Assert.Equal("PAYMENT_BATCH_NOT_APPROVER", error.Code);
        Assert.Equal(PaymentRequestStatus.ReadyForApproval, request.Status);
    }

    [Fact]
    public async Task ALineReplacedByANewerRevision_DoesNotBorrowItsStatus()
    {
        await using var db = DbContextFactory.Create();
        var request = await SeedAsync(db, 1, DateTime.UtcNow.AddDays(-8));
        var service = Service(db);
        var batch = await SubmitAsync(service);
        request.RevisionNumber++;
        request.Status = PaymentRequestStatus.Paid;
        await db.SaveChangesAsync();

        var shown = await service.GetAsync(batch.Id, BoardId);

        Assert.Equal("Superseded", Assert.Single(shown!.Items).PaymentStatus);
    }

    private static PaymentBatchDecisionRequest Decision(bool approved, string? reason = null) =>
        new() { Approved = approved, Reason = reason, RowVersion = Token };

    private static async Task<NihomeBackend.Models.DTOs.Responses.PaymentBatchResponse> SubmitAsync(
        PaymentBatchService service, int approverId = BoardId)
    {
        var board = await service.GetBoardAsync(AccountantId);
        return await service.SubmitAsync(
            new PaymentBatchSubmitRequest { CutoffDate = board.OpenRun.CutoffDate, ApproverUserId = approverId },
            AccountantId);
    }

    private static PaymentBatchService Service(AppDbContext db)
    {
        Grant(db, AccountantId, PaymentBatchService.SubmitPermission);
        Grant(db, BoardId, PaymentBatchService.ApprovePermission);
        Grant(db, OtherBoardId, PaymentBatchService.ApprovePermission);
        var request = new DefaultHttpContext();
        request.Request.Scheme = "https";
        request.Request.Host = new HostString("nihome.test");
        var emails = new PaymentBatchEmails(
            new ApprovalEmailService(db, Mock.Of<IEmailService>(), Mock.Of<INotificationService>(),
                NullLogger<ApprovalEmailService>.Instance),
            new HttpContextAccessor { HttpContext = request },
            NullLogger<PaymentBatchEmails>.Instance);
        return new PaymentBatchService(db, new PermissionService(db), Mock.Of<IProjectAccessService>(), emails);
    }

    private static void Grant(AppDbContext db, int userId, string permission)
    {
        var role = new Role { Code = $"TEST_{userId}", Name = $"Test {userId}", IsActive = true };
        db.Users.Add(new ApplicationUser
        {
            Id = userId,
            FullName = $"User {userId}",
            PhoneNumber = $"09000000{userId:00}",
            IsActive = true,
            RoleEntity = role,
        });
        db.Grant(role, null, permission);
    }

    /// <summary>A request the accountant prepared and checked at <paramref name="checkedAt"/>.</summary>
    private static async Task<PaymentRequest> SeedAsync(AppDbContext db, int index, DateTime checkedAt)
    {
        var request = new PaymentRequest
        {
            Code = $"PAY-{index}",
            Contract = new Contract
            {
                ContractNumber = $"HD-{index}",
                Direction = ContractDirection.Downstream,
                Value = 1_000_000m,
                OperationalProject = new OperationalProject { Code = $"PJ-{index}", Name = $"Project {index}" },
            },
            Vendor = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = $"V-{index}", CompanyName = $"Vendor {index}" },
            SupplierInvoiceNumber = $"INV-{index}",
            InvoiceDate = new DateOnly(2026, 8, 1),
            InvoiceAmount = 1000m * index,
            Status = PaymentRequestStatus.ReadyForApproval,
            ReceivedAt = checkedAt,
            ValidatedAt = checkedAt,
            ValidatedByUserId = AccountantId,
            AssignedAccountantUserId = AccountantId,
            CreatedByUserId = AccountantId,
            RowVersion = Version,
        };
        db.PaymentRequests.Add(request);
        await db.SaveChangesAsync();
        return request;
    }
}
