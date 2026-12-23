using NihomeBackend.Data;

namespace NihomeBackend.Services;

internal sealed record LateNotice(string Reason, int DaysLeft, int RequiredDays);

/// <summary>FR-052: a resource request sent with less notice than ADMIN asks for needs a reason.</summary>
internal static class LateResourceRequest
{
    public const string HistoryState = "LateNotice";
    public const string ReasonRequiredCode = "RESOURCE_REQUEST_LATE_REASON_REQUIRED";
    public const int MinReasonLength = 3;

    /// <summary>The calendar day a stored UTC instant falls on in the system time zone.</summary>
    public static async Task<DateOnly> LocalDateAsync(AppDbContext db, DateTime instantUtc, CancellationToken ct) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(instantUtc, DateTimeKind.Utc), await DisplaySettings.ZoneAsync(db, ct)));

    /// <summary>Null when the notice is long enough; otherwise what history keeps about a late request.</summary>
    public static async Task<LateNotice?> CheckAsync(
        AppDbContext db, DateOnly needDate, string? reason, DateTime sentAt, CancellationToken ct)
    {
        var daysLeft = needDate.DayNumber - (await LocalDateAsync(db, sentAt, ct)).DayNumber;
        if (daysLeft < 0) throw ProcurementService.NeedDateBehind();
        var required = await SiteSettingsService.GetResourceRequestLeadDaysAsync(db, ct);
        if (daysLeft >= required) return null;

        var trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length < MinReasonLength)
            throw new ProcurementOperationException(
                $"Ngày cần còn {daysLeft} ngày, ít hơn {required} ngày phải báo trước. Nhập lý do gửi gấp rồi gửi lại.",
                ReasonRequiredCode, new { days = daysLeft, required });
        return new(trimmed, daysLeft, required);
    }

    public static string Record(string? history, int actor, LateNotice notice, DateTime when) =>
        ResourceApprovalChain.Record(
            history, actor, HistoryState, notice.Reason, when, notice.DaysLeft, notice.RequiredDays);
}
