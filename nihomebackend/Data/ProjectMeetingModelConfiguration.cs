using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.Data;

internal static class ProjectMeetingModelConfiguration
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<ProjectMeetingMinute>(b =>
        {
            b.ToTable("project_meeting_minutes");
            b.Property(x => x.Title).HasMaxLength(200).IsRequired();
            b.Property(x => x.Attendees).HasMaxLength(1000);
            b.Property(x => x.Content).HasMaxLength(4000);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasIndex(x => new { x.OperationalProjectId, x.MeetingDate });
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<ProjectMeetingConclusion>(b =>
        {
            b.ToTable("project_meeting_conclusions");
            b.Property(x => x.Text).HasMaxLength(300).IsRequired();
            b.HasOne(x => x.Minute).WithMany(x => x.Conclusions).HasForeignKey(x => x.MinuteId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<ProjectMeetingMinuteHistory>(b =>
        {
            b.ToTable("project_meeting_minute_history");
            b.Property(x => x.SnapshotJson).HasColumnType("nvarchar(max)").IsRequired();
            b.HasOne(x => x.Minute).WithMany(x => x.History).HasForeignKey(x => x.MinuteId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.ChangedByUser).WithMany().HasForeignKey(x => x.ChangedByUserId).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<ProjectWeeklySummarySend>(b =>
        {
            b.ToTable("project_weekly_summary_sends");
            b.HasIndex(x => new { x.OperationalProjectId, x.UserId, x.WeekStart }).IsUnique();
            b.HasOne<OperationalProject>().WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
