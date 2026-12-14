using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.Data;

internal static class ProjectComplaintModelConfiguration
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<ProjectComplaint>(b =>
        {
            b.ToTable("project_complaints");
            b.Property(x => x.Content).HasMaxLength(4000);
            b.Property(x => x.ResolutionNote).HasMaxLength(4000);
            b.Property(x => x.CustomerConfirmationNote).HasMaxLength(2000);
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.ResolutionMode).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasIndex(x => new { x.OperationalProjectId, x.Number }).IsUnique();
            b.HasIndex(x => new { x.OperationalProjectId, x.Status });
            b.HasIndex(x => x.CreatedByUserId);
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.Assignee).WithMany().HasForeignKey(x => x.AssigneeUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.Improvement).WithOne(x => x.Complaint).HasForeignKey<ProjectComplaintImprovement>(x => x.ComplaintId);
        });
        model.Entity<ProjectComplaintFile>(b =>
        {
            b.ToTable("project_complaint_files");
            b.Property(x => x.Path).HasMaxLength(500);
            b.Property(x => x.OriginalFileName).HasMaxLength(255);
            b.Property(x => x.ContentType).HasMaxLength(150);
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(30);
            b.HasOne(x => x.Complaint).WithMany(x => x.Files).HasForeignKey(x => x.ComplaintId);
        });
        model.Entity<ProjectComplaintEvent>(b =>
        {
            b.ToTable("project_complaint_events");
            b.Property(x => x.Note).HasMaxLength(2000);
            b.Property(x => x.FromStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.ToStatus).HasConversion<string>().HasMaxLength(20);
            b.HasOne(x => x.Complaint).WithMany(x => x.Events).HasForeignKey(x => x.ComplaintId);
            b.HasOne(x => x.Actor).WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<ProjectComplaintImprovement>(b =>
        {
            b.ToTable("project_complaint_improvements");
            b.Property(x => x.Cause).HasMaxLength(2000);
            b.Property(x => x.Prevention).HasMaxLength(2000);
            b.Property(x => x.EffectivenessNote).HasMaxLength(2000);
            b.HasIndex(x => x.ComplaintId).IsUnique();
            b.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.NoAction);
        });
    }
}
