using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using NihomeBackend.Services.HardDelete;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>Receipts, project cash flow and the one-time backfill (#753).</summary>
public sealed class CashFlowTests
{
    private const int Accountant = 7;
    private const int Manager = 5;

    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly Contract _sale;
    private readonly OperationalProject _project;

    public CashFlowTests()
    {
        _permissions.Setup(x => x.HasAsync(Accountant, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var customer = new Customer { Name = "Công ty Tân Phúc" };
        _project = new OperationalProject { Code = "PJ-2026-0001", Name = "Nhà xưởng", Customer = customer, ProjectManagerUserId = Manager };
        _sale = new Contract
        {
            ContractNumber = "HD-2026-0001",
            Customer = customer,
            OperationalProject = _project,
            Direction = ContractDirection.Upstream,
            Status = ContractStatus.Signed,
            Value = 1_000_000m,
            Currency = "VND",
        };
        _db.Contracts.Add(_sale);
        _db.SaveChanges();
        _db.ContractPaymentMilestones.AddRange(
            new ContractPaymentMilestone { ContractId = _sale.Id, Order = 1, Name = "Tạm ứng", PercentValue = 40m, ResponsibleAccountantUserId = Accountant },
            new ContractPaymentMilestone { ContractId = _sale.Id, Order = 2, Name = "Bàn giao", PercentValue = 60m, ResponsibleAccountantUserId = Accountant });
        _db.SaveChanges();
    }

    private ContractReceiptService Receipts => new(_db, _permissions.Object);
    private CashFlowService CashFlow => new(_db, _permissions.Object);
    private ContractPaymentMilestone First => _db.ContractPaymentMilestones.Single(x => x.ContractId == _sale.Id && x.Order == 1);

    private static Task<bool> Allow(CancellationToken _) => Task.FromResult(true);

    private RecordReceiptRequest Money(decimal amount, int month = 8) =>
        new(First.Id, amount, new DateOnly(2026, month, 10), "PT-001");

    [Fact]
    public async Task SeparateFineCollections_AreReceipts_AndOnlyDatedOnesReachTheBooks()
    {
        var fine = new HseFine
        {
            Contract = new Contract
            {
                ContractNumber = "HD-TP-01",
                Customer = _sale.Customer,
                OperationalProject = _project,
                Direction = ContractDirection.Downstream,
                Vendor = new Vendor { CompanyName = "Thầu phụ Minh An", TaxCode = "0312345678" },
                Currency = "VND",
            },
            HseViolation = new HseViolation { OperationalProjectId = _project.Id, Code = "HSE-01" },
            Currency = "VND",
            Events =
            [
                new() { Action = HseFineAction.Collect, DocumentId = 1, Amount = 5_000_000m, Reference = "BC-01",
                    BookedOn = new DateOnly(2026, 3, 10), ExchangeRateToVnd = 1m },
                new() { Action = HseFineAction.Reverse, DocumentId = 1, Amount = -5_000_000m, Reference = "BC-01",
                    BookedOn = new DateOnly(2026, 4, 2), ExchangeRateToVnd = 1m },
                new() { Action = HseFineAction.Collect, DocumentId = 2, Amount = 1_000_000m,
                    CreatedAt = new DateTime(2026, 5, 5, 3, 0, 0, DateTimeKind.Utc) },
            ],
        };
        _db.HseFines.Add(fine);
        await _db.SaveChangesAsync();

        var report = await CashFlow.GetAsync(_project.Id, 2026, Accountant, default);

        Assert.Equal(["ReceiptFine", "ReceiptFineReversal", "ReceiptFine"], report!.Transactions.Select(x => x.Kind));
        Assert.All(report.Transactions, x => Assert.Equal(fine.HseViolationId, x.SourceId));
        Assert.Equal(5_000_000m, report.Months[2].Totals.In);
        Assert.Equal(-5_000_000m, report.Months[3].Totals.In);
        Assert.Equal(1_000_000m, report.Months[4].Totals.UnverifiedIn);

        var vouchers = await CashFlow.VouchersAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 30), Accountant, default);

        Assert.Equal(["BC-01", "BC-01-DAO"], vouchers.Select(x => x.VoucherNumber));
        Assert.All(vouchers, x => Assert.True(x.IsReceipt));
        Assert.All(vouchers, x => Assert.Equal("0312345678", x.TaxCode));
    }

    [Fact]
    public async Task Record_PartThenRest_MarksTheInstalmentPaid_AndReversalReopensIt()
    {
        await Receipts.RecordAsync(_sale.Id, Money(150_000m), Accountant, Allow, default);
        Assert.Equal(PaymentMilestoneStatus.Pending, First.Status);

        var rest = await Receipts.RecordAsync(_sale.Id, Money(250_000m, 9), Accountant, Allow, default);
        Assert.Equal(PaymentMilestoneStatus.Paid, First.Status);
        Assert.Equal(new DateTime(2026, 9, 10), First.ActualPaymentDate);

        await Receipts.ReverseAsync(_sale.Id, rest!.Id,
            new CashReversalRequest(new DateOnly(2026, 10, 1), "Ngân hàng hoàn lại", null), Accountant, Allow, default);
        Assert.Equal(PaymentMilestoneStatus.Requested, First.Status);
        Assert.Null(First.ActualPaymentDate);
    }

    [Fact]
    public async Task Record_MoreThanTheContractStillOwes_IsRefused()
    {
        var error = await Assert.ThrowsAsync<FinanceOperationException>(
            () => Receipts.RecordAsync(_sale.Id, Money(1_000_001m), Accountant, Allow, default));

        Assert.Equal("RECEIPT_EXCEEDS_CONTRACT", error.Code);
        Assert.Empty(_db.ContractReceipts);
    }

    [Fact]
    public async Task Record_CollectingTheWholeContract_ClosesEveryInstalment()
    {
        _sale.Value = 1_234_567_891m;
        foreach (var item in _db.ContractPaymentMilestones) item.PercentValue = 50m;
        await _db.SaveChangesAsync();
        var second = _db.ContractPaymentMilestones.Single(x => x.ContractId == _sale.Id && x.Order == 2);

        // Both halves round up, so the second one can only ever reach one dong less than its share.
        await Receipts.RecordAsync(_sale.Id, Money(617_283_946m), Accountant, Allow, default);
        await Receipts.RecordAsync(_sale.Id,
            new RecordReceiptRequest(second.Id, 617_283_945m, new DateOnly(2026, 8, 11), "PT-002"), Accountant, Allow, default);

        Assert.All(_db.ContractPaymentMilestones, x => Assert.Equal(PaymentMilestoneStatus.Paid, x.Status));
    }

    [Fact]
    public async Task Record_ChecksCurrentScopeInsideTheSqliteTransaction()
    {
        await using var db = DbContextFactory.CreateRelational();
        var receipts = new ContractReceiptService(db, _permissions.Object);
        var checkedScope = false;

        var result = await receipts.RecordAsync(_sale.Id, Money(100m), Accountant, _ =>
        {
            Assert.NotNull(db.Database.CurrentTransaction);
            checkedScope = true;
            return Task.FromResult(false);
        }, default);

        Assert.True(checkedScope);
        Assert.Null(result);
        Assert.Empty(await db.ContractReceipts.ToListAsync());
    }

    [Fact]
    public async Task Sqlite_ProgressAndProjectSummaries_SumOnlyActiveDecimalReceipts()
    {
        await using var db = DbContextFactory.CreateRelational();
        var customer = new Customer { Name = "Customer" };
        var project = new OperationalProject { Code = "PJ-SQLITE", Name = "Project", Customer = customer };
        var contract = new Contract
        {
            Customer = customer,
            OperationalProject = project,
            ContractNumber = "HD-SQLITE",
            Currency = "USD",
            Direction = ContractDirection.Upstream,
            Value = 100m,
        };
        var milestone = new ContractPaymentMilestone { Contract = contract, Order = 1, Name = "First", PercentValue = 100m };
        db.ContractPaymentMilestones.Add(milestone);
        ContractReceipt Receipt(decimal amount, DateOnly? reversedOn = null) => new()
        {
            Milestone = milestone,
            Amount = amount,
            Currency = "USD",
            ExchangeRateToVnd = 25_000m,
            ReceivedOn = new DateOnly(2026, 4, 1),
            ReversedOn = reversedOn,
            Reference = "PT-SQLITE",
        };
        db.ContractReceipts.AddRange(Receipt(10.01m), Receipt(5.02m), Receipt(20m, new DateOnly(2026, 4, 2)));
        await db.SaveChangesAsync();

        // The contract list and detail queries need SQL APPLY, which SQLite lacks; integration tests cover them.
        var detail = new ContractResponse
        {
            Id = contract.Id,
            Direction = contract.Direction,
            Value = contract.Value,
            Currency = contract.Currency,
            OperationalProjectId = project.Id,
        };
        var progress = new ContractExecutionProgressService(db, Mock.Of<IDepartmentWorkPackageService>(),
            _permissions.Object, Mock.Of<IProjectAccessService>());
        Assert.Equal(15.03m, (await progress.GetAsync(detail, Accountant, default)).Payment.PaidScheduledAmount);
        var projects = new OperationalProjectService(db, Mock.Of<ILegacyProjectTeamSyncService>(),
            NullLogger<OperationalProjectService>.Instance, Mock.Of<IProjectHardDeletePlanService>(),
            Mock.Of<IHardDeleteOperationService>(), permissions: _permissions.Object);
        var projectDetail = await projects.GetAsync(project.Id, Accountant, true);
        Assert.Equal(15.03m, Assert.Single(projectDetail!.Contracts).PaidPaymentAmount);
    }

    [Fact]
    public void Outstanding_NeverAsksForMoreThanTheContractStillOwes()
    {
        Assert.Equal([0m, 40m], CashRules.Allocate(40m, [0m, 60m]));
        Assert.Equal([0m, 8m], CashRules.Allocate(8m, [-5m, 10m]));
    }

    [Fact]
    public async Task Record_InAClosedMonth_IsRefused()
    {
        _db.AccountingPeriods.Add(new AccountingPeriod { Year = 2026, Month = 8, Status = AccountingPeriodStatus.Closed });
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<FinanceOperationException>(
            () => Receipts.RecordAsync(_sale.Id, Money(1_000m), Accountant, Allow, default));

        Assert.Equal("CASH_PERIOD_CLOSED", error.Code);
    }

    [Fact]
    public async Task Report_StartsAtTheOpeningFigure_AndShowsAReversalInItsOwnMonth()
    {
        await Receipts.RecordAsync(_sale.Id, Money(100_000m, 6), Accountant, Allow, default);
        var received = await Receipts.RecordAsync(_sale.Id, Money(200_000m, 8), Accountant, Allow, default);
        await Receipts.ReverseAsync(_sale.Id, received!.Id,
            new CashReversalRequest(new DateOnly(2026, 9, 1), "Ghi nhầm hợp đồng", null), Accountant, Allow, default);
        var vendor = new Vendor { VendorCode = "V-1", CompanyName = "Thép Việt" };
        var purchase = new Contract
        {
            ContractNumber = "HD-M-1",
            CustomerId = _sale.CustomerId,
            OperationalProjectId = _project.Id,
            Direction = ContractDirection.Downstream,
            Vendor = vendor,
            Currency = "USD",
        };
        _db.PaymentRequests.Add(new PaymentRequest
        {
            Code = "PAY-1",
            Contract = purchase,
            Vendor = vendor,
            SupplierInvoiceNumber = "INV-1",
            InvoiceAmount = 2m,
            Currency = "USD",
            ExchangeRateToVnd = 25_000m,
            Status = PaymentRequestStatus.Paid,
            PaidAt = new DateTime(2026, 8, 15, 3, 0, 0, DateTimeKind.Utc),
        });
        await _db.SaveChangesAsync();
        await CashFlow.SaveOpeningAsync(_project.Id,
            new CashOpeningRequest(new DateOnly(2026, 7, 1), 500_000m, "Số dư theo sổ quỹ"), Accountant, default);

        var report = (await CashFlow.GetAsync(_project.Id, 2026, Accountant, default))!;

        Assert.Null(report.Months[5].Totals.Opening);
        Assert.Equal(500_000m, report.Months[6].Totals.Opening);
        Assert.Equal(200_000m, report.Months[7].Totals.In);
        Assert.Equal(50_000m, report.Months[7].Totals.Out);
        Assert.Equal(650_000m, report.Months[7].Totals.Closing);
        Assert.Equal(-200_000m, report.Months[8].Totals.In);
        Assert.Equal(450_000m, report.Months[8].Totals.Closing);
        // June is inside the opening figure: listed, not added again.
        Assert.False(report.Transactions.Single(x => x.Date.Month == 6).CountedInBalance);
    }

    [Fact]
    public async Task Report_WithoutViewAll_ShowsOnlyTheManagedProjects()
    {
        _db.OperationalProjects.Add(new OperationalProject
        {
            Code = "PJ-2026-0002",
            Name = "Dự án khác",
            CustomerId = _sale.CustomerId,
            ProjectManagerUserId = Accountant,
        });
        await _db.SaveChangesAsync();

        var own = await CashFlow.ListAsync(2026, Manager, default);

        Assert.Equal("PJ-2026-0001", Assert.Single(own).ProjectCode);
        Assert.False(own[0].Totals.HasTransactions);
        Assert.Equal(2, (await CashFlow.ListAsync(2026, Accountant, default)).Count);
    }

    [Fact]
    public async Task Backfill_ConcurrentStartsWithStaleSettings_CreateOneReceipt()
    {
        var path = Path.GetTempFileName();
        try
        {
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = path,
                ForeignKeys = false,
                Pooling = false,
            }.ToString();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connectionString).Options;
            await using var first = new SqliteAppDbContext(options);
            await using var second = new SqliteAppDbContext(options);
            await first.Database.EnsureCreatedAsync();
            first.SiteSettings.Add(new SiteSettings());
            first.ContractPaymentMilestones.Add(new ContractPaymentMilestone
            {
                Order = 1,
                Name = "Legacy",
                PercentValue = 100m,
                Status = PaymentMilestoneStatus.Paid,
                Contract = new Contract
                {
                    ContractNumber = "HD-LEGACY",
                    Customer = new Customer { Name = "Legacy" },
                    Direction = ContractDirection.Upstream,
                    Currency = "VND",
                    Value = 100m,
                },
            });
            await first.SaveChangesAsync();
            Assert.Null((await second.SiteSettings.SingleAsync()).CashReceiptsBackfilledAt);

            await Task.WhenAll(
                Task.Run(() => CashReceiptBackfill.RunOnce(first)),
                Task.Run(() => CashReceiptBackfill.RunOnce(second)));

            var receipt = Assert.Single(await first.ContractReceipts.AsNoTracking().ToListAsync());
            Assert.True(receipt.IsUnverified);
            Assert.NotNull((await first.SiteSettings.AsNoTracking().SingleAsync()).CashReceiptsBackfilledAt);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Backfill_FreezesAnExistingPaymentAcrossATimeZoneChange()
    {
        var settings = new SiteSettings { CashReceiptsBackfilledAt = DateTime.UtcNow };
        var vendor = new Vendor { VendorCode = "V-1", CompanyName = "Supplier" };
        var payment = new PaymentRequest
        {
            Code = "PAY-LEGACY",
            Contract = new Contract
            {
                ContractNumber = "HD-LEGACY",
                CustomerId = _sale.CustomerId,
                OperationalProjectId = _project.Id,
                Direction = ContractDirection.Downstream,
                Vendor = vendor,
            },
            Vendor = vendor,
            SupplierInvoiceNumber = "INV-LEGACY",
            Currency = "VND",
            InvoiceAmount = 10m,
            Status = PaymentRequestStatus.Paid,
            PaidAt = new DateTime(2026, 3, 31, 17, 30, 0, DateTimeKind.Utc),
        };
        _db.SiteSettings.Add(settings);
        _db.PaymentRequests.Add(payment);
        _db.AccountingPeriods.Add(new AccountingPeriod { Year = 2026, Month = 3, Status = AccountingPeriodStatus.Closed });
        await _db.SaveChangesAsync();
        CashReceiptBackfill.RunOnce(_db);

        settings.DisplayTimeZoneId = "UTC";
        await _db.SaveChangesAsync();
        CashReceiptBackfill.RunOnce(_db);
        var report = (await CashFlow.GetAsync(_project.Id, 2026, Accountant, default))!;

        Assert.Equal(new DateOnly(2026, 4, 1), payment.PaidOn);
        Assert.Equal(0m, report.Months[2].Totals.Out);
        Assert.Equal(10m, report.Months[3].Totals.Out);
    }

    [Fact]
    public async Task Backfill_GivesAPaidInstalmentOneUnverifiedReceipt_Once()
    {
        _db.SiteSettings.Add(new SiteSettings());
        First.Status = PaymentMilestoneStatus.Paid;
        First.ActualPaymentDate = new DateTime(2026, 5, 2);
        await _db.SaveChangesAsync();

        CashReceiptBackfill.RunOnce(_db);
        CashReceiptBackfill.RunOnce(_db);

        var receipt = Assert.Single(await _db.ContractReceipts.ToListAsync());
        Assert.True(receipt.IsUnverified);
        Assert.Equal(400_000m, receipt.Amount);
        Assert.Equal(new DateOnly(2026, 5, 2), receipt.ReceivedOn);
    }
}
