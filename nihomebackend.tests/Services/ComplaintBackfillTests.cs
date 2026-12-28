using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>001-projects FR-095 and FR-096: what the upgrade fills in for PH-12 tickets.</summary>
public sealed class ComplaintBackfillTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task NoDaysSetForEitherKind_BecomesFiveOnce_AndALaterZeroStays()
    {
        var settings = await SettingsAsync(complaint: 0, warranty: 0);

        ComplaintBackfill.RunOnce(_db);

        Assert.Equal((5, 5), (settings.ComplaintHandlingDays, settings.WarrantyHandlingDays));
        Assert.NotNull(settings.ComplaintDaysBackfilledAt);

        settings.ComplaintHandlingDays = settings.WarrantyHandlingDays = 0;
        await _db.SaveChangesAsync();
        ComplaintBackfill.RunOnce(_db);

        Assert.Equal((0, 0), (settings.ComplaintHandlingDays, settings.WarrantyHandlingDays));
    }

    [Theory]
    [InlineData(0, 8)]
    [InlineData(8, 0)]
    public async Task ADayCountAdminEntered_KeepsBoth(int complaint, int warranty)
    {
        var settings = await SettingsAsync(complaint, warranty);

        ComplaintBackfill.RunOnce(_db);

        Assert.Equal((complaint, warranty), (settings.ComplaintHandlingDays, settings.WarrantyHandlingDays));
        Assert.NotNull(settings.ComplaintDaysBackfilledAt);
    }

    [Theory]
    // 23:30 and 00:30 in Vietnam, one hour apart in UTC.
    [InlineData("2026-12-05T16:30:00Z", 2)]
    [InlineData("2026-12-05T17:30:00Z", 3)]
    // Never negative.
    [InlineData("2026-12-01T03:00:00Z", 0)]
    public async Task AnOlderTicket_CountsItsLateDaysOnTheCompanyCalendar_AndKeepsItsDeadline(string createdAt, int expected)
    {
        await SettingsAsync(complaint: 0, warranty: 0);
        var ticket = new ProjectComplaint
        {
            OperationalProjectId = 1,
            Number = 1,
            Content = "Khách báo thấm tường tầng 2.",
            ReceivedOn = new DateOnly(2026, 12, 3),
            CreatedByUserId = 1,
            CreatedAt = DateTimeOffset.Parse(createdAt).UtcDateTime,
        };
        _db.ProjectComplaints.Add(ticket);
        await _db.SaveChangesAsync();

        ComplaintBackfill.RunOnce(_db);

        Assert.Equal(expected, ticket.LateEntryDays);
        Assert.Null(ticket.DueOn);
    }

    private async Task<SiteSettings> SettingsAsync(int complaint, int warranty)
    {
        var settings = new SiteSettings { ComplaintHandlingDays = complaint, WarrantyHandlingDays = warranty };
        _db.SiteSettings.Add(settings);
        await _db.SaveChangesAsync();
        return settings;
    }
}
