using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>Issue #846: a date field counts in the month written on it, in every company time zone.</summary>
public sealed class KpiCalendarDateTests : IDisposable
{
    private const int UserId = 7;
    private readonly AppDbContext _db = DbContextFactory.Create();
    private static readonly TimeZoneInfo NewYork = DisplaySettings.ResolveTimeZone("America/New_York");

    public void Dispose() => _db.Dispose();

    private async Task<KpiSource> March(string metric) =>
        await KpiMetrics.All[metric].Load!(new KpiMetricContext(_db, UserId, 1,
            new KpiPeriod
            {
                Year = 2026,
                Month = 3,
                PeriodStartUtc = DisplaySettings.UtcStartOf(new DateOnly(2026, 3, 1), NewYork),
                PeriodEndUtc = DisplaySettings.UtcStartOf(new DateOnly(2026, 4, 1), NewYork),
            },
            new KpiSettings(), NewYork, default));

    [Fact]
    public async Task Contracts_signed_on_the_first_day_count_and_the_next_months_do_not()
    {
        var customer = new Customer { Name = "Customer" };
        _db.Contracts.AddRange(Signed("HD-1", new DateTime(2026, 3, 1)), Signed("HD-2", new DateTime(2026, 4, 1)));
        await _db.SaveChangesAsync();

        var source = await March("SalesNewContractRevenue");

        Assert.Equal("HD-1", Assert.Single(source.Records).Code);

        Contract Signed(string number, DateTime date) => new()
        {
            ContractNumber = number,
            Customer = customer,
            Direction = ContractDirection.Upstream,
            SignedDate = date,
            OwnerUserId = UserId,
        };
    }

    [Fact]
    public async Task A_payment_due_and_paid_on_the_first_day_is_on_time()
    {
        _db.ContractPaymentMilestones.Add(new ContractPaymentMilestone
        {
            Contract = new Contract { ContractNumber = "HD-1", Customer = new Customer { Name = "Customer" }, Direction = ContractDirection.Upstream },
            Name = "Đợt 1",
            ResponsibleAccountantUserId = UserId,
            Status = PaymentMilestoneStatus.Paid,
            DueDate = new DateTime(2026, 3, 1),
            ActualPaymentDate = new DateTime(2026, 3, 1),
        });
        await _db.SaveChangesAsync();

        var source = await March("ReceivableOnTimeRate");

        Assert.Equal(1m, Assert.Single(source.Records).Value);
    }

    [Fact]
    public async Task A_checklist_item_due_on_the_first_day_is_on_time_when_done_that_day()
    {
        var tender = new Tender { Code = "TD-1", PreparerUserId = UserId };
        _db.TenderChecklistItems.Add(new TenderChecklistItem
        {
            Tender = tender,
            Title = "BOQ",
            IsRequired = true,
            OwnerUserId = UserId,
            InternalDeadline = new DateTime(2026, 3, 1),
            CompletedAt = new DateTime(2026, 3, 1, 15, 0, 0),
        });
        await _db.SaveChangesAsync();

        var source = await March("TenderOnTimePreparationRate");

        Assert.Equal(1m, Assert.Single(source.Records).Value);
    }
}
