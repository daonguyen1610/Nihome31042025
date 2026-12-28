using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>#743: the client's confirmation of a price-changing VO (007-finance FR-038).</summary>
public sealed class VariationOrderConfirmationServiceTests : IDisposable
{
    private const int ProjectId = 1, UserId = 7;
    private const long DocumentId = 55;
    private static readonly string RowVersion = Convert.ToBase64String(new byte[8]);
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IProjectDocumentService> _documents = new();
    private readonly Mock<IProjectDocumentStorageService> _storage = new();
    private readonly VariationOrderConfirmationService _sut;

    public VariationOrderConfirmationServiceTests()
    {
        _documents.Setup(x => x.UploadAsync(ProjectId, It.IsAny<ProjectDocumentUploadRequest>(), UserId, true,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                // A second upload of the same test reuses the row.
                if (_db.ProjectDocuments.Find(DocumentId) is null) _db.ProjectDocuments.Add(new ProjectDocument
                {
                    Id = DocumentId,
                    OperationalProjectId = ProjectId,
                    LocalPath = "/files/project-documents/1/vo.pdf",
                });
                return new ProjectDocumentResponse { Id = DocumentId };
            });
        _sut = new VariationOrderConfirmationService(_db, new Mock<IVariationOrderService>().Object, _documents.Object,
            _storage.Object, new SiteSettingsService(_db));
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task RecordThenWithdraw_SetsAndClearsTheConfirmation_WithAnAuditRowEach()
    {
        var order = await AddOrderAsync();

        await _sut.RecordAsync(ProjectId, order.Id, Signed(), Yesterday(), RowVersion, UserId, default);

        Assert.Equal(Yesterday(), order.ClientConfirmedOn);
        Assert.Equal(DocumentId, order.ClientConfirmationDocumentId);
        Assert.Equal(UserId, order.ClientConfirmedByUserId);

        await _sut.WithdrawAsync(ProjectId, order.Id, RowVersion, "Ghi nhầm VO", UserId, default);

        Assert.Null(order.ClientConfirmedOn);
        Assert.Null(order.ClientConfirmationDocumentId);
        var actions = await _db.AuditLogs.OrderBy(x => x.Id).Select(x => x.Action).ToListAsync();
        Assert.Equal(["variation_order.client_confirmation.recorded", "variation_order.client_confirmation.withdrawn"], actions);
    }

    [Theory]
    [InlineData(VariationOrderStatus.Checked, true)]
    [InlineData(VariationOrderStatus.Approved, false)]
    public async Task Record_IsRefused_ForAVoThatIsNotApprovedOrDoesNotChangeThePrice(VariationOrderStatus status, bool changesPrice)
    {
        var order = await AddOrderAsync(status, changesPrice);

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.RecordAsync(ProjectId, order.Id, Signed(), Yesterday(), RowVersion, UserId, default));

        Assert.Equal("VO_CONFIRMATION_NOT_ALLOWED", error.Code);
    }

    [Fact]
    public async Task Record_RefusesAFutureDate_AMissingFile_AndAnExecutable()
    {
        var order = await AddOrderAsync();

        async Task<string?> CodeOf(IFormFile? file, DateOnly date) => (await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.RecordAsync(ProjectId, order.Id, file, date, RowVersion, UserId, default))).Code;

        Assert.Equal("VO_CONFIRMATION_DATE_INVALID", await CodeOf(Signed(), Yesterday().AddDays(5)));
        Assert.Equal("VO_CONFIRMATION_FILE_REQUIRED", await CodeOf(null, Yesterday()));
        Assert.Equal("VO_CONFIRMATION_FILE_TYPE", await CodeOf(Signed("run.exe"), Yesterday()));
    }

    [Fact]
    public async Task Withdraw_NeedsAReason()
    {
        var order = await AddOrderAsync();
        await _sut.RecordAsync(ProjectId, order.Id, Signed(), Yesterday(), RowVersion, UserId, default);

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.WithdrawAsync(ProjectId, order.Id, RowVersion, " ab ", UserId, default));

        Assert.Equal("VO_CONFIRMATION_REASON_REQUIRED", error.Code);
        Assert.NotNull(order.ClientConfirmedOn);
    }

    [Fact]
    public async Task RecordingAgain_ReplacesTheDate_AndKeepsBothAuditRows()
    {
        var order = await AddOrderAsync();
        await _sut.RecordAsync(ProjectId, order.Id, Signed(), Yesterday().AddDays(-3), RowVersion, UserId, default);

        await _sut.RecordAsync(ProjectId, order.Id, Signed(), Yesterday(), RowVersion, UserId, default);

        Assert.Equal(Yesterday(), order.ClientConfirmedOn);
        Assert.Equal(2, await _db.AuditLogs.CountAsync());
    }

    [Fact]
    public async Task Record_IsRefused_OnACancelledProject()
    {
        var order = await AddOrderAsync();
        _db.OperationalProjects.Add(new OperationalProject
        {
            Id = ProjectId,
            Code = "PJ-17",
            Status = OperationalProjectStatus.Cancelled,
        });
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ProjectCancelledException>(() =>
            _sut.RecordAsync(ProjectId, order.Id, Signed(), Yesterday(), RowVersion, UserId, default));

        Assert.Equal("PROJECT_CANCELLED_RECORD_ACTION", error.Code);
        Assert.Null(order.ClientConfirmedOn);
    }

    [Fact]
    public async Task Record_IsRefused_OnACompletedProject()
    {
        var order = await AddOrderAsync();
        _db.OperationalProjects.Add(new OperationalProject { Id = ProjectId, Status = OperationalProjectStatus.Completed });
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.RecordAsync(ProjectId, order.Id, Signed(), Yesterday(), RowVersion, UserId, default));

        Assert.Equal("VO_CONFIRMATION_PROJECT_CLOSED", error.Code);
        Assert.Null(order.ClientConfirmedOn);
    }

    private async Task<VariationOrder> AddOrderAsync(
        VariationOrderStatus status = VariationOrderStatus.Approved, bool changesPrice = true)
    {
        var order = new VariationOrder
        {
            OperationalProjectId = ProjectId,
            Number = 1,
            ContractId = 1,
            Status = status,
            ChangesContractPrice = changesPrice,
            RowVersion = new byte[8],
        };
        _db.VariationOrders.Add(order);
        await _db.SaveChangesAsync();
        return order;
    }

    // Yesterday (UTC) is never in the future in any configured time zone.
    private static DateOnly Yesterday() => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);

    private static FormFile Signed(string name = "vo-signed.pdf") => new(new MemoryStream([1, 2, 3]), 0, 3, "file", name);
}
