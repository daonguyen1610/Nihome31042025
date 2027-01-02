using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class ConstructionProcurementServiceTests
{
    [Fact]
    public async Task DocumentsAsync_ExcludesLockedPdfsAndKeepsDocumentsWithoutASlot()
    {
        using var db = DbContextFactory.Create();
        var ordinary = new ProjectDocument { OperationalProjectId = 1, SourceSlot = null };
        db.ProjectDocuments.AddRange(ordinary, new ProjectDocument { OperationalProjectId = 1, SourceSlot = "locked-pdf" },
            new ProjectDocument { OperationalProjectId = 1, Category = ProjectDocumentCategory.FinanceContracts },
            new ProjectDocument { OperationalProjectId = 1, Category = ProjectDocumentCategory.Finance });
        var fine = new ProjectDocument { OperationalProjectId = 1, Category = ProjectDocumentCategory.Hse };
        db.HseViolationEvidences.Add(new HseViolationEvidence { ProjectDocument = fine, Kind = HseEvidenceKind.FineDocument });
        await db.SaveChangesAsync();

        var documents = await new ConstructionProcurementService(db).DocumentsAsync(1, default);

        Assert.Equal(ordinary.Id, Assert.Single(documents).Id);
    }

    [Theory]
    [InlineData("locked-pdf", ProjectDocumentCategory.Survey)]
    [InlineData(null, ProjectDocumentCategory.FinanceContracts)]
    [InlineData(null, ProjectDocumentCategory.Finance)]
    public async Task ConfirmAsync_RefusesALockedPdfOrAFinanceFileAsSupplyEvidence(
        string? sourceSlot, ProjectDocumentCategory category)
    {
        using var db = DbContextFactory.Create();
        var copy = new ProjectDocument { OperationalProjectId = 1, SourceSlot = sourceSlot, Category = category };
        var item = new ConstructionResourceRequest
        {
            Lines = [new ConstructionResourceRequestLine { Quantity = 1m, Unit = "set" }],
            OperationalProjectId = 1,
            Type = ConstructionResourceType.Equipment,
            Status = ConstructionReviewStatus.ResourceApproved,
            RowVersion = new byte[8],
            ProcurementContract = new Contract
            {
                OperationalProjectId = 1,
                VendorId = 2,
                Direction = ContractDirection.Downstream,
                Type = ContractType.Supply,
                Status = ContractStatus.Signed,
            },
        };
        db.AddRange(copy, item);
        await db.SaveChangesAsync();
        var request = new ConfirmConstructionSupplyRequest
        {
            DocumentId = copy.Id,
            RowVersion = CrmConcurrency.Encode(item.RowVersion),
        };

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            new ConstructionProcurementService(db).ConfirmAsync(1, item.Id, request, 7, default));

        Assert.Contains("Supply evidence", error.Message);
        Assert.Null(item.SupplyDocumentId);
    }
}
