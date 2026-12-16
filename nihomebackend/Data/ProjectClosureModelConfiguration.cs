using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.Data;

internal static class ProjectClosureModelConfiguration
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<ProjectClosureGate>(b =>
        {
            b.ToTable("project_closure_gates");
            b.Property(x => x.Gate).HasConversion<string>().HasMaxLength(30);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.SubmitNote).HasMaxLength(2000);
            b.Property(x => x.DecisionNote).HasMaxLength(2000);
            b.Property(x => x.LessonsLearned).HasMaxLength(4000);
            b.Property(x => x.EvidenceJson).HasColumnType("nvarchar(max)");
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasIndex(x => new { x.OperationalProjectId, x.Gate, x.SubmittedAt });
            b.HasIndex(x => new { x.ApproverUserId, x.Status });
            // One request waits at a time for each gate of a project.
            b.HasIndex(x => new { x.OperationalProjectId, x.Gate }).IsUnique()
                .HasFilter("[Status] = 'Pending'");
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.SubmittedBy).WithMany().HasForeignKey(x => x.SubmittedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.Approver).WithMany().HasForeignKey(x => x.ApproverUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.DecidedBy).WithMany().HasForeignKey(x => x.DecidedByUserId).OnDelete(DeleteBehavior.NoAction);
        });
    }
}
