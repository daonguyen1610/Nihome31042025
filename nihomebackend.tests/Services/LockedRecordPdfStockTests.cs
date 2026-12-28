using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;
using UglyToad.PdfPig;

namespace nihomebackend.tests.Services;

public sealed class LockedRecordPdfStockTests : IDisposable
{
    private readonly AppDbContext db = DbContextFactory.Create();
    private readonly OperationalProject site = new() { Code = "PJ-A", Name = "Tower" };
    private readonly OperationalProject other = new() { Code = "PJ-B", Name = "Depot" };
    private readonly ProjectBoqLine steel = new() { ItemCode = "ST-01", Description = "Steel", Unit = "kg" };
    private readonly LockedPdfFixture pdfs;

    public LockedRecordPdfStockTests()
    {
        db.OperationalProjects.AddRange(site, other);
        db.Set<ProjectBoqLine>().Add(steel);
        db.Users.AddRange(User(7, "Store keeper"), User(8, "Receiver"), User(9, "Delegate"));
        db.SaveChanges();
        pdfs = new LockedPdfFixture(db);
    }

    public void Dispose() => db.Dispose();

    private static ApplicationUser User(int id, string name) =>
        new() { Id = id, FullName = name, PhoneNumber = $"090000000{id}", PasswordHash = "x", IsActive = true };

    // Wrapping drops the space at a line break, so compare without spaces.
    private string Printed(int file = 0)
    {
        using var pdf = PdfDocument.Open(pdfs.Files[file]);
        return string.Concat(pdf.GetPages().Select(page => page.Text)).Replace(" ", string.Empty);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Only_an_approved_vendor_rating_is_filed(bool approved)
    {
        site.ProjectManagerUserId = 9;
        var vendor = new Vendor { CompanyName = "Acme" };
        var rating = new VendorRating
        {
            OperationalProjectId = site.Id,
            Contract = new Contract { ContractNumber = "HD-7", Vendor = vendor },
            Vendor = vendor,
            VersionNumber = 1,
            Status = VendorRatingStatus.Submitted,
            ProcurementOwnerUserId = 7,
            PreparedByUserId = 8,
            QualityScore = 80,
            OverallScore = 72.5m,
        };
        db.Add(rating);
        await db.SaveChangesAsync();
        var procurement = new ProcurementService(db, Mock.Of<INotificationService>(), Mock.Of<IMaterialAlertService>(),
            NullLogger<ProcurementService>.Instance, Mock.Of<IPermissionService>(), lockedPdfs: pdfs.Service);

        await procurement.DecideVendorRatingAsync(site.Id, rating.Id,
            new ProcurementDecisionRequest { Approved = approved, Reason = "Checked" }, 9);

        if (!approved)
        {
            Assert.Empty(pdfs.Files);
            return;
        }
        var code = $"DG-{TimeZoneInfo.ConvertTimeFromUtc(rating.ApprovedAt!.Value, await DisplaySettings.ZoneAsync(db, default)):yyyyMMdd}-{rating.Id}";
        pdfs.AssertCopy<VendorRating>(rating.Id, $"PJ-A_BB-10_{code}_v1.pdf", ProjectDocumentCategory.Procurement);
        var text = Printed();
        Assert.Contains("Đánhgiánhàcungcấp", text);
        Assert.Contains("Acme", text);
        Assert.Contains("HD-7", text);
        Assert.Contains("72.5", text);
        Assert.Contains("Delegate", text);
    }

    [Fact]
    public async Task A_receipt_prints_the_contract_vendor_and_quantity_without_a_price()
    {
        var requestLine = new MaterialRequestLine { ProjectBoqLine = steel };
        var contractLine = new ContractLine
        {
            ProjectBoqLine = steel,
            Contract = new Contract { ContractNumber = "HD-7", Vendor = new Vendor { CompanyName = "Acme" } },
            Quantity = 100,
            NegotiatedUnitPrice = 987_654,
        };
        db.AddRange(requestLine, contractLine);
        var receipt = new WarehouseReceipt
        {
            OperationalProjectId = site.Id,
            Code = "WR-1",
            ReceivedByUserId = 7,
            PostedByUserId = 7,
            Lines = [new() { MaterialRequestLine = requestLine, ContractLine = contractLine, ReceivedQuantity = 40 }],
        };
        db.WarehouseReceipts.Add(receipt);
        await db.SaveChangesAsync();

        using var staged = await pdfs.Service.StageAsync(receipt, 7, default);
        await db.SaveChangesAsync();
        staged.Keep();

        pdfs.AssertCopy<WarehouseReceipt>(receipt.Id, "PJ-A_BB-09_WR-1_v1.pdf", ProjectDocumentCategory.Procurement);
        var text = Printed();
        Assert.Contains("Phiếunhậpkho", text);
        Assert.Contains("HD-7", text);
        Assert.Contains("Acme", text);
        Assert.Contains("ST-01Steel:40kg(HD-7)", text);
        Assert.DoesNotContain("987,654", text);
    }

    [Fact]
    public async Task A_reversal_names_the_original_slip_and_the_reason()
    {
        var original = new WarehouseIssue { OperationalProjectId = site.Id, Code = "WI-1", IssuedByUserId = 7 };
        db.WarehouseIssues.Add(original);
        await db.SaveChangesAsync();
        var reversal = new WarehouseIssue
        {
            OperationalProjectId = site.Id,
            Code = "WI-2",
            ReversalOfIssueId = original.Id,
            ReversalReason = "Wrong item",
            IssuedByUserId = 7,
            Lines = [new() { ProjectBoqLineId = steel.Id, IssuedQuantity = 5 }],
        };
        db.WarehouseIssues.Add(reversal);
        await db.SaveChangesAsync();

        using var staged = await pdfs.Service.StageAsync(reversal, 7, default);

        var text = Printed();
        Assert.Contains("Phiếuđảoxuấtkho", text);
        Assert.Contains("WI-1", text);
        Assert.Contains("Wrongitem", text);
        Assert.Contains("ST-01Steel:5kg", text);
    }

    [Fact]
    public async Task A_transfer_between_two_projects_files_one_copy_in_each()
    {
        var transfer = await TransferAsync(site.Id, other.Id);

        using var staged = await pdfs.Service.StageAsync(transfer, 8, 9, default);
        await db.SaveChangesAsync();

        var copies = await db.ProjectDocuments.AsNoTracking().OrderBy(item => item.OperationalProjectId).ToListAsync();
        Assert.Equal(
            new[] { $"PJ-A_BB-09_DC-20260701-{transfer.Id}_v1.pdf", $"PJ-B_BB-09_DC-20260701-{transfer.Id}_v1.pdf" },
            copies.Select(item => item.OriginalFileName));
        Assert.Contains("Ngườixácnhậnthay:Delegate", Printed());
    }

    [Fact]
    public async Task A_transfer_out_of_the_company_warehouse_files_one_copy()
    {
        var transfer = await TransferAsync(null, other.Id);

        using var staged = await pdfs.Service.StageAsync(transfer, 8, 8, default);

        Assert.Equal(other.Id, Assert.Single(db.ProjectDocuments.Local).OperationalProjectId);
        var text = Printed();
        Assert.Contains("Khocôngty", text);
        Assert.DoesNotContain("Ngườixácnhậnthay", text);
    }

    [Fact]
    public async Task A_failed_second_copy_removes_the_first_file()
    {
        var transfer = await TransferAsync(site.Id, other.Id);
        var stored = 0;
        pdfs.Storage.Setup(s => s.StoreAsync(It.IsAny<IFormFile>(), BusinessDocumentArea.Construction, default))
            .Returns((IFormFile file, BusinessDocumentArea _, CancellationToken _) =>
            {
                if (++stored > 1) throw new IOException("Disk full");
                pdfs.Files.Add(new byte[file.Length]);
                return Task.FromResult(new NihomeBackend.Models.DTOs.Responses.BusinessDocumentUploadResponse
                {
                    Path = "/files/first.pdf",
                });
            });

        await Assert.ThrowsAsync<LockedRecordPdfException>(() => pdfs.Service.StageAsync(transfer, 8, 8, default));

        pdfs.Storage.Verify(s => s.Delete("/files/first.pdf", BusinessDocumentArea.Construction), Times.Once);
    }

    private async Task<EquipmentTransfer> TransferAsync(int? from, int? to)
    {
        var transfer = new EquipmentTransfer
        {
            Equipment = new Equipment { Code = "TB-1", Name = "Total station", HolderUserId = 7 },
            FromProjectId = from,
            ToProjectId = to,
            CreatedByUserId = 7,
            ConfirmerUserId = 8,
            Status = EquipmentTransferStatus.Confirmed,
            ConditionOnReceipt = "Good",
            ConfirmedAt = new DateTime(2026, 7, 1, 3, 0, 0, DateTimeKind.Utc),
        };
        db.EquipmentTransfers.Add(transfer);
        await db.SaveChangesAsync();
        return transfer;
    }
}
