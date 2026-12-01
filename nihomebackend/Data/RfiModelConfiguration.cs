using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.Data;

internal static class RfiModelConfiguration
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<Rfi>(b =>
        {
            b.ToTable("rfis");
            b.Property(x => x.IssuingUnit).HasMaxLength(200);
            b.Property(x => x.IssuerReference).HasMaxLength(100);
            b.Property(x => x.WorkItem).HasMaxLength(300);
            b.Property(x => x.Subject).HasMaxLength(300);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasIndex(x => new { x.OperationalProjectId, x.Number }).IsUnique();
            b.HasIndex(x => new { x.OperationalProjectId, x.Status, x.RequiredBy });
            b.HasIndex(x => new { x.AssignedToUserId, x.Status });
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.RequestedBy).WithMany().HasForeignKey(x => x.RequestedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.AssignedTo).WithMany().HasForeignKey(x => x.AssignedToUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasMany(x => x.Entries).WithOne(x => x.Rfi).HasForeignKey(x => x.RfiId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<RfiEntry>(b =>
        {
            b.ToTable("rfi_entries");
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Text).HasMaxLength(4000);
            b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
        });
    }
}
