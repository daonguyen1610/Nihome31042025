using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NihomeBackend.Models;

namespace NihomeBackend.Data;

internal static class MaterialSampleModelConfiguration
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<MaterialSample>(b =>
        {
            b.ToTable("material_samples");
            b.Property(x => x.CancelReason).HasMaxLength(500);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.NeedByDate).HasColumnType("date");
            b.Property(x => x.SampleNeededOn).HasColumnType("date");
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasIndex(x => new { x.OperationalProjectId, x.Number }).IsUnique();
            b.HasIndex(x => new { x.OperationalProjectId, x.Status });
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.SampleBuyer).WithMany().HasForeignKey(x => x.SampleBuyerUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(x => x.Lines).WithOne(x => x.MaterialSample).HasForeignKey(x => x.MaterialSampleId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(x => x.Rounds).WithOne(x => x.MaterialSample).HasForeignKey(x => x.MaterialSampleId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<MaterialSampleLine>(b =>
        {
            ConfigureLine(b, "material_sample_lines");
            b.Property(x => x.MaterialSampleId).HasColumnName("material_sample_id");
            b.HasIndex(x => new { x.MaterialSampleId, x.LineNumber }).IsUnique();
            b.HasMany(x => x.BoqLines).WithOne(x => x.MaterialSampleLine).HasForeignKey(x => x.MaterialSampleLineId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<MaterialSampleBoqLine>(b =>
        {
            b.ToTable("material_sample_boq_lines");
            b.Property(x => x.MaterialSampleLineId).HasColumnName("material_sample_line_id");
            b.Property(x => x.ProjectBoqLineId).HasColumnName("project_boq_line_id");
            b.HasIndex(x => new { x.MaterialSampleLineId, x.ProjectBoqLineId }).IsUnique();
            b.HasIndex(x => x.ProjectBoqLineId);
            b.HasOne(x => x.ProjectBoqLine).WithMany().HasForeignKey(x => x.ProjectBoqLineId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<MaterialSampleRound>(b =>
        {
            b.ToTable("material_sample_rounds");
            b.Property(x => x.Recipient).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Result).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.ConfirmationFilePath).HasMaxLength(500);
            b.Property(x => x.ConfirmationFileName).HasMaxLength(260);
            b.Property(x => x.ConfirmationContentType).HasMaxLength(200);
            foreach (var date in new[] { nameof(MaterialSampleRound.SubmittedDate), nameof(MaterialSampleRound.NeedByDate),
                         nameof(MaterialSampleRound.ResultDate) })
                b.Property(date).HasColumnType("date");
            b.HasIndex(x => new { x.MaterialSampleId, x.Round }).IsUnique();
            b.HasOne(x => x.SubmittedBy).WithMany().HasForeignKey(x => x.SubmittedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.ResultRecordedBy).WithMany().HasForeignKey(x => x.ResultRecordedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasMany(x => x.Lines).WithOne(x => x.Round).HasForeignKey(x => x.RoundId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(x => x.Files).WithOne(x => x.Round).HasForeignKey(x => x.MaterialSampleRoundId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<MaterialSampleRoundLine>(b =>
        {
            ConfigureLine(b, "material_sample_round_lines");
            b.Property(x => x.RoundId).HasColumnName("round_id");
            b.Property(x => x.BoqItemCodes).HasColumnName("boq_item_codes").HasMaxLength(4500);
            b.Property(x => x.Result).HasColumnName("result").HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.ResultComment).HasColumnName("result_comment").HasMaxLength(2000);
            b.HasIndex(x => new { x.RoundId, x.LineNumber }).IsUnique();
        });
        model.Entity<MaterialSampleFile>(b =>
        {
            b.ToTable("material_sample_files");
            b.Property(x => x.FilePath).HasMaxLength(500);
            b.Property(x => x.FileName).HasMaxLength(260);
            b.Property(x => x.ContentType).HasMaxLength(200);
        });
    }

    private static void ConfigureLine<T>(EntityTypeBuilder<T> b, string table) where T : MaterialSampleLineDetails
    {
        b.ToTable(table, t => t.HasCheckConstraint($"CK_{table}_line_number", "[line_number] BETWEEN 1 AND 50"));
        b.Property(x => x.Id).HasColumnName("id");
        b.Property(x => x.LineNumber).HasColumnName("line_number");
        b.Property(x => x.MaterialCode).HasColumnName("material_code").HasMaxLength(100);
        b.Property(x => x.Name).HasColumnName("name").HasMaxLength(200);
        b.Property(x => x.Specification).HasColumnName("specification").HasMaxLength(1000);
        b.Property(x => x.Brand).HasColumnName("brand").HasMaxLength(200);
        b.Property(x => x.Origin).HasColumnName("origin").HasMaxLength(200);
        b.Property(x => x.Supplier).HasColumnName("supplier").HasMaxLength(200);
        b.Property(x => x.UsageLocation).HasColumnName("usage_location").HasMaxLength(300);
        b.Property(x => x.Note).HasColumnName("note").HasMaxLength(1000);
        b.Property(x => x.ContractStartDate).HasColumnName("contract_start_date").HasColumnType("date");
        b.Property(x => x.PlannedSubmitDate).HasColumnName("planned_submit_date").HasColumnType("date");
    }
}
