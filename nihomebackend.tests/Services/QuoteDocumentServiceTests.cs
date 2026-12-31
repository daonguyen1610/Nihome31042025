using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class QuoteDocumentServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly string _contentRoot;
    private readonly QuoteDocumentService _sut;
    private readonly Mock<IProjectDocumentStagingService> _projectDocuments = new();
    private readonly int _quoteId;
    private readonly int _projectId;
    private readonly int _customerId;

    public QuoteDocumentServiceTests()
    {
        _db = DbContextFactory.Create();
        _contentRoot = Path.Combine(Path.GetTempPath(), $"nihome-quote-documents-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_contentRoot);

        var customer = new Customer { Name = "Customer", OwnerUserId = 100 };
        var opportunity = new Opportunity { Name = "Opportunity", Customer = customer, OwnerUserId = 100 };
        var project = new OperationalProject { Code = "OP-QUOTE", Name = "Quote project", Customer = customer };
        var quote = new Quote
        {
            Code = "QT-TEST",
            Opportunity = opportunity,
            Customer = opportunity.Customer,
            CustomerId = opportunity.CustomerId,
            OperationalProject = project,
            OwnerUserId = 100,
        };
        _db.Quotes.Add(quote);
        _db.SaveChanges();
        _quoteId = quote.Id;
        _projectId = project.Id;
        _customerId = customer.Id;

        _sut = new QuoteDocumentService(
            _db,
            Mock.Of<IWebHostEnvironment>(environment => environment.ContentRootPath == _contentRoot),
            NullLogger<QuoteDocumentService>.Instance,
            _projectDocuments.Object);
    }

    public void Dispose()
    {
        _db.Dispose();
        if (Directory.Exists(_contentRoot)) Directory.Delete(_contentRoot, recursive: true);
    }

    [Fact]
    public async Task Upload_ValidFile_PersistsMetadataAndManagedFile()
    {
        var result = await _sut.UploadAsync(
            _quoteId, CreateFile("quote.pdf"), "Signed quote", 100, canSeeAll: false);

        Assert.NotNull(result);
        Assert.Equal("quote.pdf", result!.OriginalFileName);
        Assert.Equal("Signed quote", result.Label);
        Assert.True(File.Exists(Path.Combine(
            _contentRoot,
            "wwwroot",
            "files",
            "quotes",
            _quoteId.ToString(),
            Path.GetFileName(result.FilePath))));
        Assert.Single(_db.QuoteDocuments);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileAsync(
            _projectId, ProjectDocumentCategory.CrmPreDesign, ProjectDocumentSourceModule.Crm,
            nameof(QuoteDocument), "file", result.Id, result.FilePath, "quote.pdf",
            _customerId, null, 100, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetContent_OtherOwnersQuote_ReturnsNull()
    {
        var uploaded = await _sut.UploadAsync(
            _quoteId, CreateFile("quote.pdf"), null, 100, canSeeAll: false);

        var result = await _sut.GetContentAsync(
            _quoteId, uploaded!.Id, callerUserId: 999, canSeeAll: false);

        Assert.Null(result);
    }

    [Fact]
    public async Task Upload_UnsupportedFile_ThrowsWithoutWritingMetadata()
    {
        await Assert.ThrowsAsync<QuoteDocumentException>(() =>
            _sut.UploadAsync(_quoteId, CreateFile("quote.exe"), null, 100, canSeeAll: false));

        Assert.Empty(_db.QuoteDocuments);
    }

    [Fact]
    public async Task List_OtherOwnersQuote_ReturnsNullWithoutViewAll()
    {
        var result = await _sut.ListAsync(_quoteId, callerUserId: 999, canSeeAll: false);

        Assert.Null(result);
    }

    [Fact]
    public async Task Delete_RemovesMetadataAndManagedFile()
    {
        var uploaded = await _sut.UploadAsync(
            _quoteId, CreateFile("quote.pdf"), null, 100, canSeeAll: false);
        var fullPath = Path.Combine(
            _contentRoot,
            "wwwroot",
            "files",
            "quotes",
            _quoteId.ToString(),
            Path.GetFileName(uploaded!.FilePath));

        var removed = await _sut.DeleteAsync(
            _quoteId, uploaded.Id, 100, canSeeAll: false);

        Assert.True(removed);
        Assert.Empty(_db.QuoteDocuments);
        Assert.False(File.Exists(fullPath));
        _projectDocuments.Verify(staging => staging.StageExistingManagedFileDeleteAsync(
            _projectId, ProjectDocumentSourceModule.Crm, nameof(QuoteDocument), "file",
            uploaded.Id, uploaded.FilePath, 100, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Upload_UnlinkedLegacyQuote_SkipsSidecarSafely()
    {
        var quote = await _db.Quotes.FindAsync(_quoteId);
        quote!.OperationalProjectId = null;
        await _db.SaveChangesAsync();

        Assert.NotNull(await _sut.UploadAsync(
            _quoteId, CreateFile("legacy.pdf"), null, 100, canSeeAll: false));

        _projectDocuments.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Upload_StagingFails_RemovesGeneratedMetadataAndFile()
    {
        _projectDocuments.Setup(staging => staging.StageExistingManagedFileAsync(
                It.IsAny<int>(), It.IsAny<ProjectDocumentCategory>(), It.IsAny<ProjectDocumentSourceModule>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("staging failed"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.UploadAsync(
            _quoteId, CreateFile("rollback.pdf"), null, 100, canSeeAll: false));

        Assert.Empty(_db.QuoteDocuments);
        Assert.Empty(Directory.GetFiles(Path.Combine(
            _contentRoot, "wwwroot", "files", "quotes", _quoteId.ToString())));
    }

    [Fact]
    public async Task DeleteQuoteFiles_RemovesQuoteDirectory()
    {
        var quoteDirectory = Path.Combine(
            _contentRoot, "wwwroot", "files", "quotes", _quoteId.ToString());
        Directory.CreateDirectory(quoteDirectory);
        await File.WriteAllTextAsync(Path.Combine(quoteDirectory, "quote.pdf"), "quote");

        _sut.DeleteQuoteFiles(_quoteId);

        Assert.False(Directory.Exists(quoteDirectory));
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task Delete_RespectsMostRecentSubmitTimestamp(int offsetSeconds, bool locked)
    {
        var submitAt = DateTime.UtcNow;
        var file = (await _sut.UploadAsync(_quoteId, CreateFile("file.pdf"), null, 100, false))!;
        (await _db.QuoteDocuments.FindAsync(file.Id))!.CreatedAt = submitAt.AddSeconds(offsetSeconds);
        _db.QuoteApprovalLogs.Add(new QuoteApprovalLog
        {
            QuoteId = _quoteId,
            Action = QuoteWorkflowAction.Submit,
            CreatedAt = submitAt,
        });
        await _db.SaveChangesAsync();

        if (locked)
        {
            var error = await Assert.ThrowsAsync<QuoteDocumentException>(() =>
                _sut.DeleteAsync(_quoteId, file.Id, 100, false));
            Assert.Equal("QUOTE_DOCUMENT_SUBMITTED_LOCKED", error.Code);
            Assert.NotNull(await _sut.GetContentAsync(_quoteId, file.Id, 100, false));
        }
        else
        {
            Assert.True(await _sut.DeleteAsync(_quoteId, file.Id, 100, false));
        }
    }

    [Theory]
    [InlineData(-1, QuoteWorkflowAction.Approve, false, false)]
    [InlineData(0, QuoteWorkflowAction.Approve, false, false)]
    [InlineData(1, QuoteWorkflowAction.Approve, false, true)]
    [InlineData(1, QuoteWorkflowAction.ApproveStep, false, false)]
    [InlineData(1, QuoteWorkflowAction.Approve, true, false)]
    public async Task List_LabelsOnlyAttachmentsAfterFinalApprovalOfLatestSubmit(int offsetSeconds,
        QuoteWorkflowAction decision, bool resubmitted, bool expected)
    {
        var decidedAt = DateTime.UtcNow.AddMinutes(-1);
        var file = (await _sut.UploadAsync(_quoteId, CreateFile("appendix.pdf"), null, 100, false))!;
        (await _db.QuoteDocuments.FindAsync(file.Id))!.CreatedAt = decidedAt.AddSeconds(offsetSeconds);
        _db.QuoteApprovalLogs.AddRange(
            new QuoteApprovalLog { QuoteId = _quoteId, Action = QuoteWorkflowAction.Submit, CreatedAt = decidedAt.AddMinutes(-1) },
            new QuoteApprovalLog { QuoteId = _quoteId, Action = decision, CreatedAt = decidedAt });
        if (resubmitted)
            _db.QuoteApprovalLogs.Add(new QuoteApprovalLog
            {
                QuoteId = _quoteId,
                Action = QuoteWorkflowAction.Submit,
                CreatedAt = decidedAt.AddMinutes(1),
            });
        await _db.SaveChangesAsync();

        Assert.Equal(expected, Assert.Single((await _sut.ListAsync(_quoteId, 100, false))!).AddedAfterApproval);
    }

    [Fact]
    public async Task ReplaceMain_ExpiredQuoteOpensDraftAndKeepsPriorFile()
    {
        var quote = (await _db.Quotes.FindAsync(_quoteId))!;
        quote.Method = QuoteMethod.File;
        await _db.SaveChangesAsync();
        var first = (await _sut.UploadAsync(_quoteId, CreateFile("first.pdf"), null, 100, false, isMain: true))!;
        quote.Status = QuoteStatus.Expired;
        _db.QuoteApprovalLogs.Add(new QuoteApprovalLog
        {
            QuoteId = _quoteId,
            Action = QuoteWorkflowAction.Submit,
            CreatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();

        var latest = (await _sut.UploadAsync(_quoteId, CreateFile("latest.pdf"), null, 100, false, isMain: true))!;

        Assert.True(latest.IsMain);
        Assert.False((await _db.QuoteDocuments.FindAsync(first.Id))!.IsMain);
        Assert.NotNull(await _sut.GetContentAsync(_quoteId, first.Id, 100, false));
        Assert.Equal(QuoteStatus.Draft, quote.Status);
        Assert.Equal(2, quote.Version);
    }

    [Theory]
    [InlineData(QuoteStatus.PendingApproval, true)]
    [InlineData(QuoteStatus.PendingApproval, false)]
    [InlineData(QuoteStatus.CustomerApproved, true)]
    [InlineData(QuoteStatus.Rejected, true)]
    [InlineData(QuoteStatus.Cancelled, true)]
    public async Task Upload_RejectsLockedFiles(QuoteStatus status, bool isMain)
    {
        var quote = (await _db.Quotes.FindAsync(_quoteId))!;
        quote.Method = QuoteMethod.File;
        quote.Status = status;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<QuoteDocumentException>(() =>
            _sut.UploadAsync(_quoteId, CreateFile("locked.pdf"), null, 100, false, isMain: isMain));
        Assert.Equal(status == QuoteStatus.PendingApproval ? "QUOTE_PENDING_LOCKED" : "QUOTE_FILE_EDIT_LOCKED", error.Code);
        Assert.Empty(_db.QuoteDocuments);
    }

    private static FormFile CreateFile(string fileName)
    {
        var stream = new MemoryStream("document"u8.ToArray());
        return new FormFile(stream, 0, stream.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/octet-stream",
        };
    }
}
