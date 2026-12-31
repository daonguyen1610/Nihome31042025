using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;
using UglyToad.PdfPig;

namespace nihomebackend.tests.Services;

public sealed class LockedRecordPdfServiceTests : IDisposable
{
    private readonly AppDbContext db = DbContextFactory.Create();
    private readonly OperationalProject project = new() { Code = "PJ", Name = "Tower", ProjectManagerUserId = 7 };
    private readonly LockedPdfFixture pdfs;

    public LockedRecordPdfServiceTests()
    {
        db.OperationalProjects.Add(project);
        db.SaveChanges();
        pdfs = new LockedPdfFixture(db);
    }

    public void Dispose() => db.Dispose();

    private SiteDiary Diary() => new() { Id = 5, OperationalProjectId = project.Id, DiaryDate = new(2026, 7, 1) };

    [Fact]
    public async Task Storage_can_read_the_generated_file_content_type()
    {
        using var staged = await pdfs.Service.StageAsync(Diary(), 7, default);

        var upload = Assert.IsAssignableFrom<IFormFile>(Assert.Single(pdfs.Storage.Invocations).Arguments[0]);
        Assert.NotNull(upload.Headers);
        Assert.Equal("application/pdf", upload.ContentType);
    }

    [Fact]
    public async Task Storage_failure_leaves_no_document_to_save()
    {
        var failure = new IOException("Disk full");
        pdfs.Storage.Setup(s => s.StoreAsync(It.IsAny<IFormFile>(), BusinessDocumentArea.Construction, default))
            .ThrowsAsync(failure);

        var error = await Assert.ThrowsAsync<LockedRecordPdfException>(() => pdfs.Service.StageAsync(Diary(), 7, default));

        Assert.Same(failure, error.InnerException);
        Assert.Empty(db.ProjectDocuments.Local);
        Assert.Empty(db.ProjectDocuments);
    }

    [Fact]
    public async Task StageDeleteAsync_Queues_a_synced_copy_for_the_worker()
    {
        var diary = Diary();
        using var staged = await pdfs.Service.StageAsync(diary, 7, default);
        var copy = Assert.Single(db.ProjectDocuments.Local);
        copy.DriveFileId = "drive-copy";
        copy.SyncStatus = ProjectDocumentSyncStatus.Synced;
        copy.DesiredOperation = ProjectDocumentDesiredOperation.None;
        await db.SaveChangesAsync();
        staged.Keep();

        var cleanup = await pdfs.Service.StageDeleteAsync(nameof(SiteDiary), diary.Id, 7, default);
        await db.SaveChangesAsync();
        cleanup();

        var queued = Assert.Single(db.ProjectDocuments.AsNoTracking());
        Assert.Equal(ProjectDocumentSyncStatus.Pending, queued.SyncStatus);
        Assert.Equal(ProjectDocumentDesiredOperation.Delete, queued.DesiredOperation);
        Assert.Equal("drive-copy", queued.DriveFileId);
    }

    [Fact]
    public async Task Disposing_an_uncommitted_copy_deletes_its_file()
    {
        using (await pdfs.Service.StageAsync(Diary(), 7, default))
        {
            pdfs.Storage.Verify(s => s.Delete(It.IsAny<string>(), BusinessDocumentArea.Construction), Times.Never);
        }

        var copy = Assert.Single(db.ProjectDocuments.Local);
        pdfs.Storage.Verify(s => s.Delete(copy.LocalPath, BusinessDocumentArea.Construction), Times.Once);
    }

    [Fact]
    public async Task Closing_prints_the_close_event_and_correction_after_project_rename_adds_v2()
    {
        db.Users.Add(new ApplicationUser
        {
            Id = 7,
            FullName = "Site manager",
            PhoneNumber = "0900000007",
            PasswordHash = "x",
            IsActive = true,
        });
        var violation = new HseViolation
        {
            OperationalProjectId = project.Id,
            Code = "HSE-1",
            OfflineClientId = "site-1",
            ResponsibleSiteUserId = 7,
            OccurredAt = DateTime.UtcNow.AddDays(-1),
            Status = HseViolationStatus.Remediated,
            RemediationOwnerUserId = 8,
            RemediationNote = "Guardrail fixed",
            PenaltyAmount = 5_000_000,
            PenaltyReference = "QD-PHAT-7",
        };
        db.HseViolations.Add(violation);
        await db.SaveChangesAsync();
        var service = new HseViolationService(db, pdfs.Service);

        await service.TransitionAsync(project.Id, violation.Id, HseViolationStatus.Closed,
            new TransitionHseViolationRequest { NoEvidenceReason = "Guardrail checked" }, 7);

        // A repeated close answers success and files nothing more.
        Assert.NotNull(await service.TransitionAsync(project.Id, violation.Id, HseViolationStatus.Closed,
            new TransitionHseViolationRequest { NoEvidenceReason = "Guardrail checked" }, 7));

        var first = pdfs.AssertCopy<HseViolation>(violation.Id, "PJ_BB-08_HSE-1_v1.pdf", ProjectDocumentCategory.Hse);
        using var pdf = PdfDocument.Open(pdfs.Files.Single());
        Assert.Contains("Guardrail checked", pdf.GetPage(1).Text);
        var printed = string.Concat(pdf.GetPages().Select(page => page.Text));
        Assert.DoesNotContain("5,000,000", printed);
        Assert.DoesNotContain("QD-PHAT-7", printed);

        project.Code = "PJ2";
        await db.SaveChangesAsync();
        await service.CorrectAsync(project.Id, violation.Id, new CorrectHseViolationRequest
        {
            OfflineClientId = violation.OfflineClientId,
            OccurredAt = violation.OccurredAt,
            ResponsibleSiteUserId = 7,
            Location = "Roof",
            Category = "PPE",
            RemediationOwnerUserId = 7,
            RemediationNote = "Guardrail fixed",
            Reason = "Correct floor",
        }, 7);

        Assert.Equal(2, pdfs.Files.Count);
        using var corrected = PdfDocument.Open(pdfs.Files[1]);
        Assert.Contains("Đính chính", string.Concat(corrected.GetPages().Select(page => page.Text)));
        var copies = await db.ProjectDocuments.AsNoTracking().OrderBy(d => d.Id).ToListAsync();
        Assert.Collection(copies,
            original => Assert.Equal(first.OriginalFileName, original.OriginalFileName),
            correction => Assert.Equal("PJ2_BB-08_HSE-1_v2.pdf", correction.OriginalFileName));
        pdfs.Storage.Verify(s => s.Delete(It.IsAny<string>(), It.IsAny<BusinessDocumentArea>()), Times.Never);
    }

    [Fact]
    public async Task A_replacement_prints_the_pending_vo_quantity_the_old_batch_and_the_cumulative_quantity()
    {
        var earlier = Batch("QS-1", 10);
        var replaced = Batch("QS-2", 5);
        var archived = Batch("QS-0", 100);
        archived.ArchivedAt = DateTime.UtcNow;
        db.ConstructionQsBatches.AddRange(earlier, replaced, archived);
        await db.SaveChangesAsync();
        var correction = Batch("QS-3", 7, pending: 3);
        correction.AdjustmentKind = ConstructionQsAdjustmentKind.SupersedingCorrection;
        correction.SupersedesBatchId = replaced.Id;
        db.ConstructionQsBatches.Add(correction);
        await db.SaveChangesAsync();

        using var staged = await pdfs.Service.StageAsync(correction, 7, default);
        using var pdf = PdfDocument.Open(Assert.Single(pdfs.Files));
        // Wrapping drops the space at a line break, so compare without spaces.
        var text = string.Concat(pdf.GetPages().Select(page => page.Text)).Replace(" ", string.Empty);

        Assert.Contains("QS-2", text);
        Assert.Contains("Đãduyệttheoluồngcũ", text); // approved before the PM step existed
        Assert.Contains("đođược10,chờVO3", text);
        Assert.Contains("lũykếđượcduyệt17m3", text); // 10 earlier plus 7 here; the replaced 5 no longer counts.
    }

    [Fact]
    public async Task The_handover_copy_leaves_out_archived_punch_items()
    {
        db.PunchItems.AddRange(
            new PunchItem { OperationalProjectId = project.Id, PunchCode = "PUNCH-LIVE", Title = "Open joint" },
            new PunchItem
            {
                OperationalProjectId = project.Id,
                PunchCode = "PUNCH-ARCHIVED",
                Title = "Entered by mistake",
                ArchivedAt = DateTime.UtcNow,
            });
        var record = new HandoverRecord { OperationalProjectId = project.Id, HandoverCode = "BG-1", Title = "Block A" };
        db.HandoverRecords.Add(record);
        await db.SaveChangesAsync();

        using var staged = await pdfs.Service.StageAsync(record, 7, default);
        using var pdf = PdfDocument.Open(Assert.Single(pdfs.Files));
        var text = string.Concat(pdf.GetPages().Select(page => page.Text));

        Assert.Contains("PUNCH-LIVE", text);
        Assert.DoesNotContain("PUNCH-ARCHIVED", text);
    }

    private ConstructionQsBatch Batch(string code, decimal quantity, decimal pending = 0) => new()
    {
        OperationalProjectId = project.Id,
        Code = code,
        ContractId = 1,
        Status = ConstructionReviewStatus.CmApproved,
        RecordState = ConstructionQsRecordState.Active,
        Lines = [new() { ItemCode = "BT-01", Description = "Concrete", Unit = "m3", Quantity = quantity, PendingVoQuantity = pending }],
    };

    [Fact]
    public async Task The_copy_identifies_the_project_by_name_and_code()
    {
        using var staged = await pdfs.Service.StageAsync(Diary(), 7, default);
        using var pdf = PdfDocument.Open(Assert.Single(pdfs.Files));

        var text = pdf.GetPage(1).Text;
        Assert.Contains(project.Code, text);
        Assert.Contains(project.Name, text);
    }
}
