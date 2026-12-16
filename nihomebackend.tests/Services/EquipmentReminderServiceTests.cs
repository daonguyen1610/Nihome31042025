using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>The reminders before a machine is due for maintenance or calibration (#524): days from the ADMIN setting, once per due day.</summary>
public sealed class EquipmentReminderServiceTests : IDisposable
{
    private const int Holder = 1, Buyer = 2, Bystander = 3;
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly EquipmentReminderService _sut;
    private Equipment _machine = null!;
    private DateOnly _today;

    public EquipmentReminderServiceTests()
    {
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(x => x.FilterByRolePermissionAsync(
                It.IsAny<IReadOnlyCollection<int>>(), EquipmentRules.HandlePermission, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string _, CancellationToken _) => (IReadOnlySet<int>)ids.Where(id => id == Buyer).ToHashSet());
        _sut = new EquipmentReminderService(_db, permissions.Object);
        Seed();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Inside_the_default_7_days_the_holder_and_the_handler_get_one_notice_each()
    {
        SetDue(_today.AddDays(7));

        Assert.Equal(1, await _sut.NotifyDueAsync(default));

        var notices = _db.Notifications.ToList();
        Assert.Equal([Holder, Buyer], notices.Select(x => x.UserId).Order());
        Assert.All(notices, x => Assert.Equal(EquipmentReminderService.DueSoonTitleKey, x.Title));
        Assert.DoesNotContain(notices, x => x.UserId == Bystander);
    }

    [Fact]
    public async Task Each_due_day_is_reminded_once_and_a_day_further_away_waits()
    {
        SetDue(_today.AddDays(8));
        Assert.Equal(0, await _sut.NotifyDueAsync(default));

        SetDue(_today.AddDays(3));
        Assert.Equal(1, await _sut.NotifyDueAsync(default));
        Assert.Equal(0, await _sut.NotifyDueAsync(default));
        Assert.Equal(2, _db.Notifications.Count());
    }

    [Fact]
    public async Task Past_the_due_day_one_overdue_notice_follows_and_a_new_due_day_arms_the_reminder_again()
    {
        SetDue(_today.AddDays(2));
        await _sut.NotifyDueAsync(default);

        SetDue(_today.AddDays(-1), keepReminders: true);
        Assert.Equal(1, await _sut.NotifyDueAsync(default));
        Assert.Equal(0, await _sut.NotifyDueAsync(default));
        Assert.Equal(2, _db.Notifications.Count(x => x.Title == EquipmentReminderService.OverdueTitleKey));

        SetDue(_today.AddDays(4), keepReminders: true);
        Assert.Equal(1, await _sut.NotifyDueAsync(default));
    }

    [Fact]
    public async Task A_reminder_nobody_can_receive_is_not_recorded_as_sent()
    {
        SetDue(_today.AddDays(1));
        var nobody = new Mock<IPermissionService>();
        nobody.Setup(x => x.FilterByRolePermissionAsync(
                It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlySet<int>)new HashSet<int>());
        _db.Users.Single(x => x.Id == Holder).IsActive = false;
        await _db.SaveChangesAsync();

        Assert.Equal(0, await new EquipmentReminderService(_db, nobody.Object).NotifyDueAsync(default));
        Assert.Empty(_db.EquipmentReminders);

        // Once someone holds the right, the same due day is still reminded.
        Assert.Equal(1, await _sut.NotifyDueAsync(default));
    }

    [Fact]
    public async Task A_retired_machine_and_a_machine_without_a_schedule_get_nothing()
    {
        SetDue(_today.AddDays(1));
        _machine.Status = EquipmentStatus.Retired;
        await _db.SaveChangesAsync();
        Assert.Equal(0, await _sut.NotifyDueAsync(default));

        _machine.Status = EquipmentStatus.Active;
        _machine.NextServiceDueOn = null;
        _machine.ServiceCycleMonths = null;
        await _db.SaveChangesAsync();
        Assert.Equal(0, await _sut.NotifyDueAsync(default));
    }

    [Fact]
    public async Task The_admin_setting_moves_the_window_without_a_code_change()
    {
        SetDue(_today.AddDays(20));
        _db.SiteSettings.Single().EquipmentReminderDays = 30;
        await _db.SaveChangesAsync();

        Assert.Equal(1, await _sut.NotifyDueAsync(default));
    }

    [Fact]
    public async Task A_holder_who_left_is_skipped_but_the_handlers_are_still_told()
    {
        SetDue(_today.AddDays(1));
        _db.Users.Single(x => x.Id == Holder).IsActive = false;
        await _db.SaveChangesAsync();

        await _sut.NotifyDueAsync(default);

        Assert.Equal([Buyer], _db.Notifications.Select(x => x.UserId));
    }

    [Fact]
    public async Task Without_a_settings_row_the_default_days_apply()
    {
        _db.SiteSettings.RemoveRange(_db.SiteSettings);
        await _db.SaveChangesAsync();

        Assert.Equal(SiteSettings.DefaultEquipmentReminderDays, await new SiteSettingsService(_db).GetEquipmentReminderDaysAsync(default));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public async Task The_setting_refuses_days_outside_1_to_365(int days)
    {
        var error = await Assert.ThrowsAsync<SiteSettingsValidationException>(() =>
            new SiteSettingsService(_db).UpdateEquipmentReminderDaysAsync(days, default));

        Assert.Contains("EQUIPMENT_REMINDER_DAYS_INVALID", System.Text.Json.JsonSerializer.Serialize(error.ToResponse()));
        Assert.Equal(SiteSettings.DefaultEquipmentReminderDays, _db.SiteSettings.Single().EquipmentReminderDays);
    }

    private void SetDue(DateOnly dueOn, bool keepReminders = false)
    {
        _machine.NextServiceDueOn = dueOn;
        if (!keepReminders) _db.EquipmentReminders.RemoveRange(_db.EquipmentReminders);
        _db.SaveChanges();
    }

    private void Seed()
    {
        if (!_db.SiteSettings.Any()) _db.SiteSettings.Add(new SiteSettings());
        foreach (var id in new[] { Holder, Buyer, Bystander })
            _db.Users.Add(new ApplicationUser
            {
                Id = id,
                PhoneNumber = $"090000000{id}",
                FullName = $"User {id}",
                IsActive = true,
                Email = $"user{id}@nicon.vn",
            });
        _db.SaveChanges();
        _today = DisplaySettings.TodayAsync(_db, default).GetAwaiter().GetResult();
        _machine = new Equipment
        {
            Code = "TD-01",
            Name = "Máy toàn đạc",
            Kind = EquipmentKind.Surveying,
            HolderUserId = Holder,
            CreatedByUserId = Holder,
            ServiceCycleMonths = 12,
            NextServiceDueOn = _today.AddDays(100),
        };
        _db.Equipment.Add(_machine);
        _db.SaveChanges();
    }
}
