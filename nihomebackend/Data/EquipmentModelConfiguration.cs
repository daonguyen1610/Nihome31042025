using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.Data;

internal static class EquipmentModelConfiguration
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<Equipment>(b =>
        {
            b.ToTable("equipment_items");
            b.Ignore(x => x.ServiceKind);
            b.Property(x => x.Code).HasMaxLength(EquipmentRules.MaxCodeLength);
            b.Property(x => x.Name).HasMaxLength(EquipmentRules.MaxNameLength);
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.SerialNumber).HasMaxLength(EquipmentRules.MaxSerialLength);
            b.Property(x => x.Condition).HasMaxLength(EquipmentRules.MaxNoteLength);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => new { x.CurrentProjectId, x.Status });
            b.HasIndex(x => x.NextServiceDueOn);
            b.HasOne(x => x.CurrentProject).WithMany().HasForeignKey(x => x.CurrentProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.Holder).WithMany().HasForeignKey(x => x.HolderUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
        });

        model.Entity<EquipmentReminder>(b =>
        {
            b.ToTable("equipment_reminders");
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            b.HasIndex(x => new { x.EquipmentId, x.DueOn, x.Kind }).IsUnique();
            b.HasOne(x => x.Equipment).WithMany().HasForeignKey(x => x.EquipmentId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<EquipmentTransfer>(b =>
        {
            b.ToTable("equipment_transfers");
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Note).HasMaxLength(EquipmentRules.MaxNoteLength);
            b.Property(x => x.ConditionOnReceipt).HasMaxLength(EquipmentRules.MaxNoteLength);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasIndex(x => new { x.EquipmentId, x.CreatedAt });
            b.HasIndex(x => new { x.ConfirmerUserId, x.Status });
            // One move waits at a time for each machine.
            b.HasIndex(x => x.EquipmentId).IsUnique().HasFilter("[Status] = 'Pending'");
            b.HasOne(x => x.Equipment).WithMany().HasForeignKey(x => x.EquipmentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.FromProject).WithMany().HasForeignKey(x => x.FromProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.ToProject).WithMany().HasForeignKey(x => x.ToProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.Confirmer).WithMany().HasForeignKey(x => x.ConfirmerUserId).OnDelete(DeleteBehavior.NoAction);
        });

        model.Entity<EquipmentServiceRequest>(b =>
        {
            b.ToTable("equipment_service_requests");
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Description).HasMaxLength(EquipmentRules.MaxDescriptionLength);
            b.Property(x => x.ConditionAfter).HasMaxLength(EquipmentRules.MaxNoteLength);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasIndex(x => new { x.EquipmentId, x.RequestedAt });
            b.HasIndex(x => new { x.Status, x.Kind });
            // One request is open at a time for each machine.
            b.HasIndex(x => x.EquipmentId).IsUnique().HasFilter("[Status] IN ('Open', 'InProgress')");
            b.HasOne(x => x.Equipment).WithMany().HasForeignKey(x => x.EquipmentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.RequestedBy).WithMany().HasForeignKey(x => x.RequestedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.Handler).WithMany().HasForeignKey(x => x.HandlerUserId).OnDelete(DeleteBehavior.NoAction);
        });

        model.Entity<EquipmentServiceLog>(b =>
        {
            b.ToTable("equipment_service_logs");
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Note).HasMaxLength(EquipmentRules.MaxNoteLength);
            b.HasIndex(x => new { x.EquipmentId, x.DoneOn });
            b.HasOne(x => x.Equipment).WithMany().HasForeignKey(x => x.EquipmentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.RecordedBy).WithMany().HasForeignKey(x => x.RecordedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<EquipmentServiceRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<EquipmentAttachment>(b =>
        {
            b.ToTable("equipment_attachments");
            b.Property(x => x.Path).HasMaxLength(500).IsRequired();
            b.Property(x => x.OriginalFileName).HasMaxLength(255).IsRequired();
            b.Property(x => x.ContentType).HasMaxLength(150).IsRequired();
            b.HasIndex(x => new { x.EquipmentId, x.DeletedAt });
            b.HasOne(x => x.Equipment).WithMany().HasForeignKey(x => x.EquipmentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.ToTable(table => table.HasCheckConstraint("CK_equipment_attachments_size", "[FileSize] > 0"));
        });
    }
}
