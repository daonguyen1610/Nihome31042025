using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public partial class SiteDiaryService
{
    public async Task<SiteDiaryReportResponse> ReportAsync(int projectId, string period, DateOnly? anchor,
        bool showProgress, CancellationToken ct)
    {
        if (period is not ("week" or "month"))
            throw new SiteDiaryOperationException("Chọn báo cáo tuần hoặc tháng.", "SITE_DIARY_REPORT_PERIOD_INVALID");
        var today = await DisplaySettings.TodayAsync(db, ct);
        var date = anchor ?? today;
        var offset = ((int)date.DayOfWeek + 6) % 7;
        var start = period == "week" ? DateOnly.FromDayNumber(Math.Max(0, date.DayNumber - offset))
            : new DateOnly(date.Year, date.Month, 1);
        var end = period == "week"
            ? DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, start.DayNumber + 6))
            : new DateOnly(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));
        await using var transaction = await BeginSerializableAsync(ct);
        var diaries = await ActiveDiaries().AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.DiaryDate >= start && x.DiaryDate <= end)
            .ToDictionaryAsync(x => x.DiaryDate, ct);
        var confirmedIds = diaries.Values.Where(x => x.Status == SiteDiaryStatus.Confirmed).Select(x => x.Id).ToList();
        var photos = (await PhotoResponses(db.SiteDiaryPhotos.Where(x => confirmedIds.Contains(x.SiteDiaryId)))
            .ToListAsync(ct)).ToLookup(x => x.DiaryId, x => x.Photo);
        var days = new List<SiteDiaryReportDay>();
        for (var day = start.DayNumber; day <= end.DayNumber; day++)
        {
            var current = DateOnly.FromDayNumber(day);
            var entry = diaries.GetValueOrDefault(current);
            // A day that has not come yet is not missing its diary.
            if (entry is null && current > today) continue;
            SiteDiaryResponse? diary = null;
            if (entry?.Status == SiteDiaryStatus.Confirmed)
            {
                diary = Map(entry, new Dictionary<string, string>());
                diary.Note = null;
                diary.Photos = photos[entry.Id].ToList();
            }
            days.Add(new SiteDiaryReportDay(current, entry is null ? "Missing" : diary is null ? "Unconfirmed" : "Confirmed", diary));
        }
        var progress = showProgress ? await CmScheduleService.DiaryPeriodProgressAsync(db, projectId, end, ct) : null;
        if (transaction is not null) await transaction.CommitAsync(ct);
        return new SiteDiaryReportResponse(start, end, confirmedIds.Count, diaries.Count - confirmedIds.Count,
            days.Count - diaries.Count, progress, days);
    }
}
