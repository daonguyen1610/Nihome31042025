using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class PaymentDemandServiceTests : IDisposable
{
    private const int ManagerId = 900;
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<INotificationService> _notifications = new();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly PaymentDemandService _service;
    private readonly ApplicationUser _sales;
    private readonly DateTime _today = DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone);

    public PaymentDemandServiceTests()
    {
        _sales = new ApplicationUser
        {
            PhoneNumber = "0900000881",
            FullName = "Sales",
            Email = "sales@test.local",
            PasswordHash = "test",
            IsActive = true,
        };
        _db.Add(_sales);
        _db.SaveChanges();
        _permissions.Setup(item => item.FilterByRolePermissionAsync(
                It.IsAny<IReadOnlyCollection<int>>(), "finance.payments.manage", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { ManagerId });
        _service = new PaymentDemandService(_db, new PaymentDemandTemplateService(_db), _notifications.Object,
            _permissions.Object, NullLogger<PaymentDemandService>.Instance);
    }

    [Fact]
    public async Task OneDayOverdue_CreatesOneNotice_AndTellsSalesAndPaymentManagers()
    {
        var milestone = Milestone(daysOverdue: 1);

        await _service.GenerateDueAsync();
        await _service.GenerateDueAsync();

        var document = Assert.Single(_db.PaymentDemandDocuments);
        Assert.Equal(PaymentDemandKind.Notice, document.Kind);
        var text = Text(document.Content);
        Assert.Contains(milestone.Contract.ContractNumber, text);
        Assert.Contains("400.000.000 VND", text);
        Assert.DoesNotContain("{{", text);
        _notifications.Verify(item => item.NotifyManyFromTemplateAsync(
            It.Is<IEnumerable<int>>(ids => ids.OrderBy(id => id).SequenceEqual(new[] { _sales.Id, ManagerId })),
            "crm.contract.payment-notice", It.IsAny<IDictionary<string, string>>(),
            nameof(ContractPaymentMilestone), milestone.Id,
            $"/admin/contracts/{milestone.ContractId}?tab=schedule", "vi"), Times.Once);
    }

    [Fact]
    public async Task FifteenDaysOverdue_AddsALetterListingEveryOverdueMilestone()
    {
        var first = Milestone(daysOverdue: 15);
        _db.Add(new ContractPaymentMilestone
        {
            ContractId = first.ContractId,
            Order = 2,
            Name = "Second instalment",
            PercentValue = 10m,
            DueDate = _today.AddDays(-3),
        });
        _db.SaveChanges();

        await _service.GenerateDueAsync();

        var letter = _db.PaymentDemandDocuments.Single(item => item.Kind == PaymentDemandKind.Letter);
        var text = Text(letter.Content);
        Assert.Contains("First instalment", text);
        Assert.Contains("Second instalment", text);
        Assert.DoesNotContain("{{", text);
        Assert.Equal(3, _db.PaymentDemandDocuments.Count());
    }

    [Theory]
    [InlineData(ContractStatus.Approved, PaymentMilestoneStatus.Pending, false)]
    [InlineData(ContractStatus.UnderReview, PaymentMilestoneStatus.Pending, false)]
    [InlineData(ContractStatus.Signed, PaymentMilestoneStatus.Paid, false)]
    [InlineData(ContractStatus.Signed, PaymentMilestoneStatus.Pending, true)]
    public async Task NoDocument_ForUnsignedContracts_PaidMilestones_OrUnopenedDesignStages(
        ContractStatus contractStatus, PaymentMilestoneStatus status, bool waitsForDesign)
    {
        var milestone = Milestone(daysOverdue: 30);
        milestone.Contract.Status = contractStatus;
        milestone.Status = status;
        if (waitsForDesign) milestone.OpensOnDesignStage = DesignReviewStage.Concept;
        _db.SaveChanges();

        await _service.GenerateDueAsync();

        Assert.Empty(_db.PaymentDemandDocuments);
    }

    [Fact]
    public void Render_FillsATokenSplitAcrossRuns_AndRejectsOtherFiles()
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(
                   stream, DocumentFormat.OpenXml.WordprocessingDocumentType.Document))
        {
            document.AddMainDocumentPart().Document = new Document(new Body(new Paragraph(
                new Run(new Text("Amount {{amo")), new Run(new Text("unt}} {{unknown}}")))));
        }

        var rendered = PaymentDemandRenderer.Render(stream.ToArray(),
            new Dictionary<string, string> { ["amount"] = "100.000" });

        Assert.Equal("Amount 100.000 {{unknown}}", Text(rendered));
        Assert.False(PaymentDemandRenderer.IsUsableTemplate([1, 2, 3]));
    }

    [Fact]
    public void Render_ReplacesOnlyTheToken_KeepingTheRunsAroundIt()
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(
                   stream, DocumentFormat.OpenXml.WordprocessingDocumentType.Document))
        {
            document.AddMainDocumentPart().Document = new Document(new Body(new Paragraph(
                new Run(new Text("No: ")), new Run(new TabChar()),
                new Run(new Text("{{number}} of {{da")), new Run(new Text("te}} end")))));
        }

        var rendered = PaymentDemandRenderer.Render(stream.ToArray(),
            new Dictionary<string, string> { ["number"] = "HD-1", ["date"] = "01/12/2026" });

        using var output = new MemoryStream(rendered);
        using var result = WordprocessingDocument.Open(output, false);
        var runs = result.MainDocumentPart!.Document.Body!.Descendants<Run>().Select(run => run.InnerText).ToList();
        Assert.Equal(["No: ", "", "HD-1 of 01/12/2026", " end"], runs);
    }

    private ContractPaymentMilestone Milestone(int daysOverdue)
    {
        var milestone = new ContractPaymentMilestone
        {
            Contract = new Contract
            {
                ContractNumber = "HD-DEMAND-1",
                Customer = new Customer { Name = "Demand Customer" },
                OwnerUserId = _sales.Id,
                Status = ContractStatus.Signed,
                Value = 1_000_000_000m,
                SignedDate = _today.AddDays(-60),
            },
            Order = 1,
            Name = "First instalment",
            PercentValue = 40m,
            DueDate = _today.AddDays(-daysOverdue),
        };
        _db.Add(milestone);
        _db.SaveChanges();
        return milestone;
    }

    private static string Text(byte[] content)
    {
        using var stream = new MemoryStream(content);
        using var document = WordprocessingDocument.Open(stream, false);
        return string.Join('\n', document.MainDocumentPart!.Document.Body!.Descendants<Paragraph>()
            .Select(paragraph => string.Concat(paragraph.Descendants<Text>().Select(text => text.Text))));
    }

    public void Dispose() => _db.Dispose();
}
