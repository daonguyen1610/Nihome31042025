using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.Data;

internal static class MaterialSampleModelConfiguration
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<MaterialSample>(b =>
        {
            b.ToTable("material_samples");
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.Specification).HasMaxLength(1000);
            b.Property(x => x.Brand).HasMaxLength(200);
            b.Property(x => x.Origin).HasMaxLength(200);
            b.Property(x => x.Supplier).HasMaxLength(200);
            b.Property(x => x.UsageLocation).HasMaxLength(300);
            b.Property(x => x.CancelReason).HasMaxLength(500);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.ContractStartDate).HasColumnType("date");
            b.Property(x => x.PlannedSubmitDate).HasColumnType("date");
            b.Property(x => x.NeedByDate).HasColumnType("date");
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasIndex(x => new { x.OperationalProjectId, x.Number }).IsUnique();
            b.HasIndex(x => new { x.OperationalProjectId, x.Status });
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasMany(x => x.BoqLines).WithOne(x => x.MaterialSample).HasForeignKey(x => x.MaterialSampleId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(x => x.Rounds).WithOne(x => x.MaterialSample).HasForeignKey(x => x.MaterialSampleId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<MaterialSampleBoqLine>(b =>
        {
            b.ToTable("material_sample_boq_lines");
            b.HasIndex(x => new { x.MaterialSampleId, x.ProjectBoqLineId }).IsUnique();
            b.HasIndex(x => x.ProjectBoqLineId);
            b.HasOne(x => x.ProjectBoqLine).WithMany().HasForeignKey(x => x.ProjectBoqLineId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<MaterialSampleRound>(b =>
        {
            b.ToTable("material_sample_rounds");
            b.Property(x => x.Recipient).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Result).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.Specification).HasMaxLength(1000);
            b.Property(x => x.Brand).HasMaxLength(200);
            b.Property(x => x.Origin).HasMaxLength(200);
            b.Property(x => x.Supplier).HasMaxLength(200);
            b.Property(x => x.UsageLocation).HasMaxLength(300);
            b.Property(x => x.BoqItemCodes).HasMaxLength(4500);
            b.Property(x => x.ResultComment).HasMaxLength(2000);
            b.Property(x => x.ConfirmationFilePath).HasMaxLength(500);
            b.Property(x => x.ConfirmationFileName).HasMaxLength(260);
            b.Property(x => x.ConfirmationContentType).HasMaxLength(200);
            foreach (var date in new[] { nameof(MaterialSampleRound.SubmittedDate), nameof(MaterialSampleRound.NeedByDate),
                         nameof(MaterialSampleRound.ContractStartDate), nameof(MaterialSampleRound.PlannedSubmitDate),
                         nameof(MaterialSampleRound.ResultDate) })
                b.Property(date).HasColumnType("date");
            b.HasIndex(x => new { x.MaterialSampleId, x.Round }).IsUnique();
            b.HasOne(x => x.SubmittedBy).WithMany().HasForeignKey(x => x.SubmittedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.ResultRecordedBy).WithMany().HasForeignKey(x => x.ResultRecordedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasMany(x => x.Files).WithOne(x => x.Round).HasForeignKey(x => x.MaterialSampleRoundId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<MaterialSampleFile>(b =>
        {
            b.ToTable("material_sample_files");
            b.Property(x => x.FilePath).HasMaxLength(500);
            b.Property(x => x.FileName).HasMaxLength(260);
            b.Property(x => x.ContentType).HasMaxLength(200);
        });
    }
}
