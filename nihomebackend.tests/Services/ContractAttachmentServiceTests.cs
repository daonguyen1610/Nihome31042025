using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class ContractAttachmentServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly ContractAttachmentService _sut;
    private readonly Mock<IProjectDocumentStagingService> _projectDocuments = new();
    private readonly Contract _contract;
    private readonly int _projectId;
    private readonly string _contentRoot = Path.Combine(
        Path.GetTempPath(), $"nihome-contract-attachments-{Guid.NewGuid():N}");

    public ContractAttachmentServiceTests()
    {
        _db = DbContextFactory.Create();
        _db.Customers.Add(new Customer { Name = "C", Type = CustomerType.Company });
        _db.Users.Add(new ApplicationUser
        {
            Id = 100,
            FullName = "Contract owner",
            PhoneNumber = "0900000100",
            Email = "attachment-owner@nihome.test",
            PasswordHash = "test",
        });
        _db.SaveChanges();
        var customerId = _db.Customers.Single().Id;
        var operationalProject = new OperationalProject
        {
            Code = "OP-CONTRACT-ATT",
            Name = "Contract attachment project",
            CustomerId = customerId,
        };
        _db.OperationalProjects.Add(operationalProject);
        _db.SaveChanges();

        _contract = new Contract
        {
            ContractNumber = "HD-TEST-0001",
            CustomerId = customerId,
            OwnerUserId = 100,
            Value = 1_000_000m,
            OperationalProjectId = operationalProject.Id,
        };
        _db.Contracts.Add(_contract);
        _db.SaveChanges();
        _projectId = operationalProject.Id;

        Directory.CreateDirectory(_contentRoot);
        var environment = Mock.Of<IWebHostEnvironment>(item => item.ContentRootPath == _contentRoot);
        _sut = new ContractAttachmentService(
            _db,
            environment,
            NullLogger<ContractAttachmentService>.Instance,
            _projectDocuments.Object);
    }

    public void Dispose()
    {
        _db.Dispose();
        if (Directory.Exists(_contentRoot)) Directory.Delete(_contentRoot, recursive: true);
    }

    private CreateContractAttachmentRequest Req(ContractAttachmentKind kind = ContractAttachmentKind.Supporting) =>
        new()
        {
            Kind = kind,
            FilePath = "/files/contracts/x.pdf",
            OriginalFileName = "x.pdf",
            FileSize = 1234,
            ContentType = "application/pdf",
            Label = "test",
        };

    [Fact]
    public async Task Create_PersistsAndReturnsMetadata()
    {
        var created = await _sut.CreateAsync(_contract.Id, Req(ContractAttachmentKind.SignedScan), 100, true);
        Assert.NotNull(created);
        Assert.Equal(ContractAttachmentKind.SignedScan, created!.Kind);
        Assert.Single(_db.ContractAttachments);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileAsync(
            _projectId, ProjectDocumentCategory.FinanceContracts, ProjectDocumentSourceModule.Crm,
            nameof(ContractAttachment), "file", created.Id, "/files/contracts/x.pdf", "x.pdf",
            _contract.CustomerId, _contract.Id, 100, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_KeepsAFileAnArchivedAppendixStillUses(bool archivedAppendixUsesIt)
    {
        var file = Path.Combine(_contentRoot, "wwwroot", "files", "contracts", "x.pdf");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "x");
        if (archivedAppendixUsesIt)
        {
            _db.ContractAppendices.Add(new ContractAppendix
            {
                ContractId = _contract.Id,
                VoNumber = 1,
                Title = "Archived",
                Reason = "Archived",
                Status = ContractAppendixStatus.Archived,
                FilePath = "/files/contracts/x.pdf",
            });
            await _db.SaveChangesAsync();
        }
        var created = (await _sut.CreateAsync(_contract.Id, Req(), 100, true))!;

        Assert.True(await _sut.DeleteAsync(_contract.Id, created.Id, 100, true));

        Assert.Equal(archivedAppendixUsesIt, File.Exists(file));
    }

    [Fact]
    public async Task List_OrdersSignedScanFirst()
    {
        await _sut.CreateAsync(_contract.Id, Req(ContractAttachmentKind.Supporting), 100, true);
        await _sut.CreateAsync(_contract.Id, Req(ContractAttachmentKind.SignedScan), 100, true);
        var rows = await _sut.ListAsync(_contract.Id, 100, true);
        Assert.NotNull(rows);
        Assert.Equal(2, rows!.Count);
        Assert.Equal(ContractAttachmentKind.SignedScan, rows[0].Kind);
    }

    [Theory]
    [InlineData(ContractStatus.Draft)]
    [InlineData(ContractStatus.UnderReview)]
    [InlineData(ContractStatus.Approved)]
    [InlineData(ContractStatus.Signed)]
    [InlineData(ContractStatus.InProgress)]
    [InlineData(ContractStatus.OnHold)]
    [InlineData(ContractStatus.Settled)]
    [InlineData(ContractStatus.Liquidated)]
    [InlineData(ContractStatus.Cancelled)]
    public async Task Create_AllowsSupportingFileForOwnerThroughoutLifecycle(ContractStatus status)
    {
        _contract.Status = status;
        await _db.SaveChangesAsync();

        Assert.Null(await _sut.CreateAsync(_contract.Id, Req(), callerUserId: 999, canSeeAll: false));
        var created = await _sut.CreateAsync(_contract.Id, Req(), callerUserId: 100, canSeeAll: false);
        Assert.NotNull(created);
        Assert.Equal(ContractAttachmentKind.Supporting, created.Kind);
        Assert.Single(_db.ContractAttachments);
    }

    [Fact]
    public async Task Delete_RemovesRow()
    {
        var directory = Path.Combine(_contentRoot, "wwwroot", "files", "contracts");
        Directory.CreateDirectory(directory);
        var fullPath = Path.Combine(directory, "x.pdf");
        await File.WriteAllTextAsync(fullPath, "contract");
        var created = await _sut.CreateAsync(_contract.Id, Req(), 100, true);
        Assert.True(await _sut.DeleteAsync(_contract.Id, created!.Id, 100, true));
        Assert.Empty(_db.ContractAttachments);
        Assert.False(File.Exists(fullPath));
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileDeleteAsync(
            _projectId, ProjectDocumentSourceModule.Crm, nameof(ContractAttachment), "file",
            created.Id, "/files/contracts/x.pdf", 100, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_StagingFails_RemovesGeneratedMetadataAndManagedFile()
    {
        var directory = Path.Combine(_contentRoot, "wwwroot", "files", "contracts");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "x.pdf"), "contract");
        _projectDocuments.Setup(staging => staging.StageExistingManagedFileAsync(
                It.IsAny<int>(), It.IsAny<ProjectDocumentCategory>(), It.IsAny<ProjectDocumentSourceModule>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("staging failed"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _sut.CreateAsync(_contract.Id, Req(), 100, true));

        Assert.Empty(_db.ContractAttachments);
        Assert.False(File.Exists(Path.Combine(directory, "x.pdf")));
    }

    [Fact]
    public async Task Delete_ReturnsFalseWhenSalesDoesNotOwn()
    {
        var created = await _sut.CreateAsync(_contract.Id, Req(), 100, true);
        Assert.False(await _sut.DeleteAsync(_contract.Id, created!.Id, callerUserId: 999, canSeeAll: false));
    }
}
