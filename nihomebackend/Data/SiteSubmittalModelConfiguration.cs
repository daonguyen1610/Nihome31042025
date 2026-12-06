using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.Data;

internal static class SiteSubmittalModelConfiguration
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<SiteSubmittal>(b =>
        {
            b.ToTable("site_submittals");
            b.Property(x => x.WorkItem).HasMaxLength(300);
            b.Property(x => x.Note).HasMaxLength(1000);
            b.Property(x => x.CancelReason).HasMaxLength(1000);
            b.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            foreach (var date in new[] { nameof(SiteSubmittal.ContractStartDate), nameof(SiteSubmittal.PlannedSubmitDate),
                         nameof(SiteSubmittal.ActualSubmitDate), nameof(SiteSubmittal.ApprovalRequiredDate), nameof(SiteSubmittal.ActualApprovalDate) })
                b.Property(date).HasColumnType("date");
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasIndex(x => new { x.OperationalProjectId, x.Number }).IsUnique();
            b.HasIndex(x => new { x.OperationalProjectId, x.Status });
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.ResponsibleUser).WithMany().HasForeignKey(x => x.ResponsibleUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasMany(x => x.Submissions).WithOne(x => x.SiteSubmittal).HasForeignKey(x => x.SiteSubmittalId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<SiteSubmittalSubmission>(b =>
        {
            b.ToTable("site_submittal_submissions");
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Recipient).HasMaxLength(200);
            b.Property(x => x.FilePath).HasMaxLength(500);
            b.Property(x => x.FileName).HasMaxLength(260);
            b.Property(x => x.ContentType).HasMaxLength(200);
            b.Property(x => x.ReviewComment).HasMaxLength(2000);
            b.Property(x => x.ApprovedFilePath).HasMaxLength(500);
            b.Property(x => x.ApprovedFileName).HasMaxLength(260);
            b.Property(x => x.ApprovedContentType).HasMaxLength(200);
            b.Property(x => x.RecallReason).HasMaxLength(1000);
            b.Property(x => x.SubmittedDate).HasColumnType("date");
            b.Property(x => x.ReviewedAt).HasColumnType("date");
            b.HasIndex(x => new { x.SiteSubmittalId, x.Round }).IsUnique();
            b.HasOne(x => x.RecordedBy).WithMany().HasForeignKey(x => x.RecordedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasMany(x => x.Recipients).WithOne(x => x.Submission).HasForeignKey(x => x.SiteSubmittalSubmissionId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<SiteSubmittalRecipient>(b =>
        {
            b.ToTable("site_submittal_recipients");
            b.HasIndex(x => new { x.SiteSubmittalSubmissionId, x.UserId }).IsUnique();
            b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
        });
    }
}
