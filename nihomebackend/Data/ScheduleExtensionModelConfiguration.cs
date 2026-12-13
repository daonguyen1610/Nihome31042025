using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.Data;

internal static class ScheduleExtensionModelConfiguration
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<ScheduleExtensionRequest>(b =>
        {
            b.ToTable("schedule_extension_requests");
            b.Property(x => x.Explanation).HasMaxLength(4000);
            b.Property(x => x.DecisionNote).HasMaxLength(1000);
            b.Property(x => x.Cause).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasIndex(x => new { x.OperationalProjectId, x.Number }).IsUnique();
            b.HasIndex(x => new { x.OperationalProjectId, x.Status });
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.ConstructionTask).WithMany().HasForeignKey(x => x.ConstructionTaskId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.RequestedBy).WithMany().HasForeignKey(x => x.RequestedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.Approver).WithMany().HasForeignKey(x => x.ApproverUserId).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<CmScheduleBaseline>().HasOne<ScheduleExtensionRequest>().WithMany()
            .HasForeignKey(x => x.ScheduleExtensionRequestId).OnDelete(DeleteBehavior.NoAction);
    }
}
