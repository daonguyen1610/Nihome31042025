using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class LateResourceRequestTests
{
    private readonly AppDbContext _db = DbContextFactory.Create();

    private async Task<DateOnly> InDaysAsync(int days) =>
        (await DisplaySettings.TodayAsync(_db, default)).AddDays(days);

    private async Task SetLeadDaysAsync(int days)
    {
        _db.SiteSettings.Add(new SiteSettings { ResourceRequestLeadDays = days });
        await _db.SaveChangesAsync();
    }

    [Theory]
    [InlineData(7)]
    [InlineData(8)]
    public async Task A_request_with_enough_notice_needs_no_reason(int days)
    {
        var notice = await LateResourceRequest.CheckAsync(_db, await InDaysAsync(days), null, DateTime.UtcNow, default);

        Assert.Null(notice);
    }

    [Theory]
    [InlineData(6, null)]
    [InlineData(6, "  ab ")]
    [InlineData(0, "   ")]
    public async Task A_late_request_without_a_real_reason_is_refused(int days, string? reason)
    {
        var needDate = await InDaysAsync(days);

        var error = await Assert.ThrowsAsync<ProcurementOperationException>(() =>
            LateResourceRequest.CheckAsync(_db, needDate, reason, DateTime.UtcNow, default));

        Assert.Equal("RESOURCE_REQUEST_LATE_REASON_REQUIRED", error.Code);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(0)]
    public async Task A_late_request_keeps_the_trimmed_reason_and_the_numbers_at_sending(int days)
    {
        var notice = await LateResourceRequest.CheckAsync(_db, await InDaysAsync(days), "  gấp ", DateTime.UtcNow, default);

        Assert.Equal(new LateNotice("gấp", days, 7), notice);
    }

    [Fact]
    public async Task The_ADMIN_value_decides_what_is_late()
    {
        await SetLeadDaysAsync(10);

        Assert.Null(await LateResourceRequest.CheckAsync(_db, await InDaysAsync(10), null, DateTime.UtcNow, default));
        var needDate = await InDaysAsync(9);
        await Assert.ThrowsAsync<ProcurementOperationException>(() =>
            LateResourceRequest.CheckAsync(_db, needDate, null, DateTime.UtcNow, default));
    }

    [Fact]
    public async Task A_need_date_already_past_is_refused_even_with_a_reason()
    {
        var needDate = await InDaysAsync(-1);

        var error = await Assert.ThrowsAsync<ProcurementOperationException>(() =>
            LateResourceRequest.CheckAsync(_db, needDate, "Công trường cần gấp", DateTime.UtcNow, default));

        Assert.Equal("MATERIAL_REQUEST_NEED_DATE_PAST", error.Code);
    }

    [Fact]
    public async Task A_stored_instant_counts_as_the_day_the_system_time_zone_shows()
    {
        var day = await LateResourceRequest.LocalDateAsync(_db, new DateTime(2026, 1, 1, 17, 30, 0), default);

        Assert.Equal(new DateOnly(2026, 1, 2), day);
    }

    [Theory]
    [InlineData(9, null)]
    [InlineData(8, 6)]
    public async Task Notice_is_counted_from_the_local_day_of_sending(int needDay, int? lateDaysLeft)
    {
        // 17:30 UTC on 1 January is already 2 January in the system time zone.
        var sentAt = new DateTime(2026, 1, 1, 17, 30, 0, DateTimeKind.Utc);

        var notice = await LateResourceRequest.CheckAsync(
            _db, new DateOnly(2026, 1, needDay), "Công trường cần gấp", sentAt, default);

        Assert.Equal(lateDaysLeft, notice?.DaysLeft);
    }

    [Theory]
    [InlineData(7, true)]
    [InlineData(90, true)]
    [InlineData(0, false)]
    [InlineData(6, false)]
    [InlineData(91, false)]
    public async Task ADMIN_saves_a_lead_time_from_7_to_90_days(int days, bool accepted)
    {
        await SetLeadDaysAsync(8);
        var settings = new SiteSettingsService(_db);

        if (accepted) await settings.UpdateResourceRequestLeadDaysAsync(days, default);
        else await Assert.ThrowsAsync<SiteSettingsValidationException>(() =>
            settings.UpdateResourceRequestLeadDaysAsync(days, default));

        Assert.Equal(accepted ? days : 8, await settings.GetResourceRequestLeadDaysAsync(default));
    }
}
