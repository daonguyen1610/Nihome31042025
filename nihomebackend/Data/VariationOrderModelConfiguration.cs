using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.Data;

internal static class VariationOrderModelConfiguration
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<SiteSettings>().Property(x => x.VariationOrderApprovalLimit).HasPrecision(18, 2);
        model.Entity<SiteSettings>().Property(x => x.ProcurementApprovalLimit).HasPrecision(18, 2);
        model.Entity<SiteSettings>().Property(x => x.QuoteMinMarginPercent).HasPrecision(5, 1);
        model.Entity<VariationOrder>(b =>
        {
            b.ToTable("variation_orders");
            b.Property(x => x.Title).HasMaxLength(300);
            b.Property(x => x.Reason).HasMaxLength(4000);
            b.Property(x => x.ReturnReason).HasMaxLength(1000);
            // VOs approved before this column always created an appendix.
            b.Property(x => x.ChangesContractPrice).HasDefaultValue(true);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.TotalAmount).HasPrecision(18, 2);
            b.Property(x => x.ApprovalLimit).HasPrecision(18, 2);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasIndex(x => new { x.OperationalProjectId, x.Number }).IsUnique();
            b.HasIndex(x => new { x.OperationalProjectId, x.Status });
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.Contract).WithMany().HasForeignKey(x => x.ContractId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.SourceBoqRevision).WithMany().HasForeignKey(x => x.SourceBoqRevisionId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.ResultBoqRevision).WithMany().HasForeignKey(x => x.ResultBoqRevisionId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.ContractAppendix).WithMany().HasForeignKey(x => x.ContractAppendixId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.PreparedBy).WithMany().HasForeignKey(x => x.PreparedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.CheckedBy).WithMany().HasForeignKey(x => x.CheckedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.ApprovedBy).WithMany().HasForeignKey(x => x.ApprovedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.ClientConfirmationDocument).WithMany().HasForeignKey(x => x.ClientConfirmationDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.ClientConfirmedBy).WithMany().HasForeignKey(x => x.ClientConfirmedByUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(x => x.Lines).WithOne(x => x.VariationOrder).HasForeignKey(x => x.VariationOrderId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<VariationOrderLine>(b =>
        {
            b.ToTable("variation_order_lines");
            b.Property(x => x.ItemCode).HasMaxLength(80);
            b.Property(x => x.Description).HasMaxLength(500);
            b.Property(x => x.Unit).HasMaxLength(50);
            b.Property(x => x.QuantityDelta).HasPrecision(18, 6);
            b.Property(x => x.UnitPrice).HasPrecision(18, 4);
            b.Property(x => x.Amount).HasPrecision(18, 2);
            b.HasOne(x => x.ProjectBoqLine).WithMany().HasForeignKey(x => x.ProjectBoqLineId).OnDelete(DeleteBehavior.NoAction);
        });
    }
}
