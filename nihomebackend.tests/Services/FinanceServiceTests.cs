using Moq;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class FinanceServiceTests
{
    private const int RecorderId = 1;
    private const int SubmitterId = 2;
    private const int AccountantId = 3;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pay_BatchPaymentStoresTheEnteredRateAndCompanyDate(bool relational)
    {
        await using var db = relational ? DbContextFactory.CreateRelational() : DbContextFactory.Create();
        var customer = new Customer { Name = "Customer" };
        var project = new OperationalProject { Code = "PJ-PAY", Name = "Project", Customer = customer };
        var vendor = new Vendor { VendorCode = "V-PAY", CompanyName = "Supplier" };
        var payment = new PaymentRequest
        {
            Code = "PAY-USD",
            Contract = new Contract
            {
                ContractNumber = "HD-PAY",
                Customer = customer,
                OperationalProject = project,
                Vendor = vendor,
                Direction = ContractDirection.Downstream,
                Currency = "USD",
                Value = 100m,
            },
            Vendor = vendor,
            AssignedAccountant = new ApplicationUser { Id = AccountantId, FullName = "Accountant" },
            SupplierInvoiceNumber = "INV-USD",
            InvoiceAmount = 10m,
            Currency = "USD",
            Status = PaymentRequestStatus.Approved,
        };
        var settings = new SiteSettings { UsdVndRate = 25_000m };
        db.SiteSettings.Add(settings);
        db.PaymentRequests.Add(payment);
        await db.SaveChangesAsync();
        var expectedDay = await DisplaySettings.TodayAsync(db, default);
        db.PaymentBatchItems.Add(new PaymentBatchItem
        {
            PaymentRequest = payment,
            RevisionNumber = payment.RevisionNumber,
            Decision = PaymentBatchDecision.Approved,
            PaymentBatch = new PaymentBatch { Code = "RUN-USD", PayDate = expectedDay.AddDays(-1) },
        });
        await db.SaveChangesAsync();
        var access = new Mock<IProjectAccessService>();
        access.Setup(x => x.GetAccessibleOperationalProjectIdsAsync(AccountantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { project.Id });
        var service = new FinanceService(db, access.Object, new PermissionService(db));

        var result = await service.PayPaymentRequestAsync(payment.Id,
            new FinanceTransitionRequest { ExchangeRateToVnd = 24_567.890123m }, AccountantId);

        Assert.Equal(24_567.890123m, result!.ExchangeRateToVnd);
        var paidAt = Assert.IsType<DateTime>(payment.PaidAt);
        Assert.Equal(CashRules.LocalDate(paidAt, DisplaySettings.VietnamTimeZone), payment.PaidOn);
    }

    [Fact]
    public async Task CreatePeriod_StartsAtMidnightOfTheDisplayTimeZone()
    {
        await using var db = DbContextFactory.Create();
        db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = "Etc/GMT" });
        await db.SaveChangesAsync();
        var service = new FinanceService(db, Mock.Of<IProjectAccessService>(), new PermissionService(db));

        var period = await service.CreatePeriodAsync(new AccountingPeriodCreateRequest { Year = 2027, Month = 1 });

        Assert.Equal(new DateTime(2027, 1, 1), period.PeriodStartUtc);
        Assert.Equal(new DateTime(2027, 2, 1), period.PeriodEndUtc);
    }

    [Theory]
    [InlineData(RecorderId)]
    [InlineData(SubmitterId)]
    [InlineData(AccountantId)]
    public async Task DecideCorrection_ByAnyoneWhoPreparedIt_IsRefused(int userId)
    {
        await using var db = DbContextFactory.Create();
        var correction = new AccountingCorrection
        {
            Code = "DC-1",
            SourceEntityType = nameof(Contract),
            ReasonCode = "AMOUNT_ERROR",
            Status = AccountingCorrectionStatus.Submitted,
            RecordedByUserId = RecorderId,
            SubmittedByUserId = SubmitterId,
            ResponsibleAccountantUserId = AccountantId,
        };
        db.AccountingCorrections.Add(correction);
        await db.SaveChangesAsync();
        var service = new FinanceService(db, Mock.Of<IProjectAccessService>(), new PermissionService(db));

        await Assert.ThrowsAsync<FinanceOperationException>(() =>
            service.DecideCorrectionAsync(correction.Id, new FinanceDecisionRequest { Approved = true }, userId));

        Assert.Equal(AccountingCorrectionStatus.Submitted, correction.Status);
    }
}
