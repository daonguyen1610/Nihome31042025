using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>The reminder before a warranty ends (#529): the days come from the ADMIN setting, and it is sent once.</summary>
public sealed class WarrantyReminderServiceTests : IDisposable
{
    private const int Pm = 3, Owner = 5;
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly WarrantyReminderService _sut;
    private ProjectClosureGate _gate = null!;
    private DateOnly _today;

    public WarrantyReminderServiceTests()
    {
        _sut = new WarrantyReminderService(_db, NullLogger<WarrantyReminderService>.Instance);
        Seed();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Inside_the_default_30_days_the_manager_and_the_contract_owner_get_one_notice_each()
    {
        SetEnd(_today.AddDays(30));

        Assert.Equal(1, await _sut.NotifyDueAsync(default));

        Assert.Equal([Pm, Owner], _db.Notifications.Where(x => x.Title == WarrantyReminderService.NoticeTitleKey).Select(x => x.UserId).ToList().Order());
        Assert.NotNull(_db.ProjectClosureGates.Single().WarrantyReminderSentAt);
    }

    [Fact]
    public async Task No_recipient_leaves_the_gate_due_until_a_manager_is_assigned()
    {
        var project = _db.OperationalProjects.Single();
        project.ProjectManagerUserId = null;
        _db.Contracts.Single().OwnerUserId = null;
        await _db.SaveChangesAsync();

        Assert.Equal(0, await _sut.NotifyDueAsync(default));
        Assert.Null(_gate.WarrantyReminderSentAt);
        Assert.Empty(_db.Notifications);

        project.ProjectManagerUserId = Pm;
        await _db.SaveChangesAsync();
        Assert.Equal(1, await _sut.NotifyDueAsync(default));
        Assert.Equal(Pm, Assert.Single(_db.Notifications).UserId);
        Assert.NotNull(_gate.WarrantyReminderSentAt);
    }

    [Fact]
    public async Task It_is_sent_only_once()
    {
        SetEnd(_today.AddDays(10));
        await _sut.NotifyDueAsync(default);

        Assert.Equal(0, await _sut.NotifyDueAsync(default));

        Assert.Equal(2, _db.Notifications.Count());
    }

    [Fact]
    public async Task A_warranty_further_away_than_the_setting_gets_nothing_until_the_window_opens()
    {
        SetEnd(_today.AddDays(31));

        Assert.Equal(0, await _sut.NotifyDueAsync(default));
        Assert.Empty(_db.Notifications);
    }

    [Fact]
    public async Task The_admin_setting_moves_the_window_without_a_code_change()
    {
        SetEnd(_today.AddDays(60));
        _db.SiteSettings.Single().WarrantyReminderDays = 90;
        await _db.SaveChangesAsync();

        Assert.Equal(1, await _sut.NotifyDueAsync(default));
    }

    [Fact]
    public async Task A_warranty_that_already_ended_or_a_completed_project_gets_nothing()
    {
        SetEnd(_today.AddDays(-1));
        Assert.Equal(0, await _sut.NotifyDueAsync(default));

        SetEnd(_today.AddDays(5));
        _db.OperationalProjects.Single().Status = OperationalProjectStatus.Completed;
        await _db.SaveChangesAsync();
        Assert.Equal(0, await _sut.NotifyDueAsync(default));
    }

    [Fact]
    public async Task Each_project_notifies_only_its_own_contract_owner()
    {
        const int OtherPm = 7, OtherOwner = 8;
        SetEnd(_today.AddDays(5));
        var customer = _db.Customers.Single();
        var other = new OperationalProject
        {
            Code = "PJ-BH2",
            Name = "Kho lạnh",
            Customer = customer,
            ProjectManagerUserId = OtherPm,
            Status = OperationalProjectStatus.Active,
        };
        _db.OperationalProjects.Add(other);
        await _db.SaveChangesAsync();
        _db.Contracts.Add(new Contract
        {
            ContractNumber = "HD-02",
            Direction = ContractDirection.Upstream,
            Type = ContractType.Construction,
            Status = ContractStatus.Settled,
            OwnerUserId = OtherOwner,
            OperationalProjectId = other.Id,
            CustomerId = customer.Id,
        });
        _db.ProjectClosureGates.Add(new ProjectClosureGate
        {
            OperationalProjectId = other.Id,
            Gate = ProjectClosureGateKind.HandoverSettlement,
            Status = ProjectClosureGateStatus.Approved,
            SubmittedByUserId = OtherPm,
            ApproverUserId = 2,
            WarrantyEndsOn = _today.AddDays(9),
        });
        await _db.SaveChangesAsync();

        Assert.Equal(2, await _sut.NotifyDueAsync(default));

        var notified = _db.Notifications.Where(x => x.Title == WarrantyReminderService.NoticeTitleKey)
            .Select(x => new { x.UserId, x.Body }).ToList();
        Assert.Equal(4, notified.Count);
        Assert.All(notified.Where(x => x.UserId is Pm or Owner), x => Assert.StartsWith("PJ-BH ", x.Body));
        Assert.All(notified.Where(x => x.UserId is OtherPm or OtherOwner), x => Assert.StartsWith("PJ-BH2 ", x.Body));
    }

    [Fact]
    public async Task Without_a_settings_row_the_default_days_apply()
    {
        _db.SiteSettings.RemoveRange(_db.SiteSettings);
        await _db.SaveChangesAsync();

        Assert.Equal(SiteSettings.DefaultWarrantyReminderDays, await new SiteSettingsService(_db).GetWarrantyReminderDaysAsync(default));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public async Task The_setting_refuses_days_outside_1_to_365(int days)
    {
        var settings = new SiteSettingsService(_db);

        var error = await Assert.ThrowsAsync<SiteSettingsValidationException>(() => settings.UpdateWarrantyReminderDaysAsync(days, default));

        Assert.Contains("WARRANTY_REMINDER_DAYS_INVALID", System.Text.Json.JsonSerializer.Serialize(error.ToResponse()));
        Assert.Equal(30, _db.SiteSettings.Single().WarrantyReminderDays);
    }

    private void SetEnd(DateOnly endsOn)
    {
        _gate.WarrantyEndsOn = endsOn;
        _gate.WarrantyReminderSentAt = null;
        _db.SaveChanges();
    }

    private void Seed()
    {
        if (!_db.SiteSettings.Any()) _db.SiteSettings.Add(new SiteSettings());
        var customer = new Customer { Name = "Cơ khí Hòa Bình", Type = CustomerType.Company, SourceCode = "referral" };
        var project = new OperationalProject
        {
            Code = "PJ-BH",
            Name = "Nhà xưởng",
            Customer = customer,
            ProjectManagerUserId = Pm,
            Status = OperationalProjectStatus.Active,
        };
        _db.OperationalProjects.Add(project);
        _db.SaveChanges();
        _today = DisplaySettings.TodayAsync(_db, default).GetAwaiter().GetResult();
        _db.Contracts.Add(new Contract
        {
            ContractNumber = "HD-01",
            Direction = ContractDirection.Upstream,
            Type = ContractType.Construction,
            Status = ContractStatus.Settled,
            OwnerUserId = Owner,
            OperationalProjectId = project.Id,
            CustomerId = customer.Id,
        });
        _gate = new ProjectClosureGate
        {
            OperationalProjectId = project.Id,
            Gate = ProjectClosureGateKind.HandoverSettlement,
            Status = ProjectClosureGateStatus.Approved,
            SubmittedByUserId = Pm,
            ApproverUserId = 2,
            WarrantyEndsOn = _today.AddDays(30),
        };
        _db.ProjectClosureGates.Add(_gate);
        _db.SaveChanges();
    }
}
