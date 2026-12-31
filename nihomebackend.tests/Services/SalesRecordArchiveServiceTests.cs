using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

// 002-crm-sales FR-046 to FR-051: the rules of leads, opportunities and quotes.
public sealed class SalesRecordArchiveServiceTests : IDisposable
{
    private const int Owner = 1;
    private const int Colleague = 2;
    private const string Reason = "Nhập trùng";
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly SalesRecordArchiveService _sut;
    private readonly QuoteSendGate _sendGate = new();
    private readonly Lead _lead = new() { Name = "Lead A", OwnerUserId = Owner };
    private readonly Opportunity _opportunity = new() { Name = "Nhà xưởng B", OwnerUserId = Owner };
    private readonly Quote _quote = new() { Code = "QT-1", OwnerUserId = Owner };

    public SalesRecordArchiveServiceTests()
    {
        _db.Add(_lead);
        _db.Add(_opportunity);
        _db.SaveChanges();
        _quote.OpportunityId = _opportunity.Id;
        _db.Add(_quote);
        _db.SaveChanges();
        _sut = new SalesRecordArchiveService(_db, _permissions.Object, new NoOpAuditLogger(),
            [new CustomerArchivePolicy(_db, _permissions.Object, Mock.Of<IDepartmentWorkPackageService>(), _sendGate),
                new LeadArchivePolicy(_db), new OpportunityArchivePolicy(_db), new QuoteArchivePolicy(_db, _sendGate)]);
    }

    public void Dispose() => _db.Dispose();

    private async Task<RecordArchiveException> RefusedAsync(Func<Task<bool>> move) =>
        await Assert.ThrowsAsync<RecordArchiveException>(move);

    private static string? RecordsOf(RecordArchiveException refused) =>
        refused.Parameters?.GetType().GetProperty("records")?.GetValue(refused.Parameters) as string;

    private async Task SaveAsync(params object[] rows)
    {
        _db.AddRange(rows);
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Customer_is_not_archived_while_a_related_record_is_being_purged()
    {
        var customer = new Customer { Name = "Khách đang dọn", OwnerUserId = Owner };
        await SaveAsync(customer);
        _opportunity.CustomerId = customer.Id;
        await SaveAsync(new HardDeleteOperation
        {
            Id = Guid.NewGuid(),
            ResourceType = "Opportunity",
            ResourceId = _opportunity.Id.ToString(),
            Status = HardDeleteOperationStatus.Processing,
        });

        var refused = await RefusedAsync(() => _sut.ArchiveAsync<Customer>(customer.Id, Owner, Reason, default));

        Assert.Equal(CustomerArchivePolicy.RelatedPurgeCode, refused.Code);
        Assert.Null((await _db.Customers.AsNoTracking().SingleAsync()).ArchivedAt);
    }

    [Fact]
    public async Task Customer_is_not_archived_while_one_of_its_quotes_is_being_emailed()
    {
        var customer = new Customer { Name = "Khách đang nhận báo giá", OwnerUserId = Owner };
        await SaveAsync(customer);
        using var lease = _sendGate.TryEnter(1)!;
        lease.ForCustomer(customer.Id);

        var refused = await RefusedAsync(() => _sut.ArchiveAsync<Customer>(customer.Id, Owner, Reason, default));

        Assert.Equal(SalesRecordArchiveService.SendingCode, refused.Code);
        Assert.Null((await _db.Customers.AsNoTracking().SingleAsync()).ArchivedAt);
    }

    [Fact]
    public async Task Customer_restores_after_the_configured_retention_period()
    {
        var settings = new SiteSettings { ArchiveRetentionDays = 10 };
        var customer = new Customer { Name = "Khách đã ngưng", OwnerUserId = Owner, RelationshipStatus = CustomerRelationshipStatus.Suspended };
        await SaveAsync(settings, customer);

        Assert.True(await _sut.ArchiveAsync<Customer>(customer.Id, Owner, Reason, default));
        var archived = await _db.Customers.SingleAsync();
        Assert.Null(archived.RestoreUntil);
        using (_db.AllowArchivedChanges())
        {
            archived.ArchivedAt = DateTime.UtcNow.AddDays(-settings.ArchiveRetentionDays - 1);
            await _db.SaveChangesAsync();
        }
        _db.ChangeTracker.Clear();

        Assert.True(await _sut.RestoreAsync<Customer>(customer.Id, Owner, default));
        var restored = await _db.Customers.AsNoTracking().SingleAsync();
        Assert.Null(restored.ArchivedAt);
        Assert.Equal(CustomerRelationshipStatus.Suspended, restored.RelationshipStatus);
        Assert.Equal(Owner, restored.OwnerUserId);
        Assert.Equal(2, await _db.AuditLogs.CountAsync(x => x.ResourceType == nameof(Customer)));
    }

    [Fact]
    public async Task Lead_with_a_passed_deadline_cannot_restore()
    {
        var lead = await _db.Leads.SingleAsync();
        lead.ArchivedAt = DateTime.UtcNow.AddDays(-SiteSettings.DefaultArchiveRetentionDays - 1);
        lead.RestoreUntil = lead.ArchivedAt.Value.AddDays(SiteSettings.DefaultArchiveRetentionDays);
        await _db.SaveChangesAsync();

        var refused = await RefusedAsync(() => _sut.RestoreAsync<Lead>(lead.Id, Owner, default));

        Assert.Equal(RecordArchiving.RestoreExpiredCode, refused.Code);
        Assert.NotNull((await _db.Leads.AsNoTracking().SingleAsync()).ArchivedAt);
    }

    [Fact]
    public async Task Archiving_keeps_the_record_with_its_reason_and_restore_window()
    {
        Assert.True(await _sut.ArchiveAsync<Lead>(_lead.Id, Owner, $"  {Reason}  ", default));

        var saved = await _db.Leads.AsNoTracking().SingleAsync();
        Assert.Equal((Owner, Reason), (saved.ArchivedByUserId, saved.ArchiveReason));
        Assert.True(saved.RestoreUntil > saved.ArchivedAt);

        Assert.True(await _sut.RestoreAsync<Lead>(_lead.Id, Owner, default));
        Assert.Null((await _db.Leads.AsNoTracking().SingleAsync()).ArchivedAt);
    }

    [Fact]
    public async Task Only_the_owner_or_a_view_all_holder_reaches_a_record()
    {
        Assert.False(await _sut.ArchiveAsync<Lead>(_lead.Id, Colleague, Reason, default));

        _permissions.Setup(x => x.HasAsync(Colleague, "crm.leads.view.all", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        Assert.True(await _sut.ArchiveAsync<Lead>(_lead.Id, Colleague, Reason, default));
    }

    [Fact]
    public async Task An_opportunity_names_every_record_to_clear_first()
    {
        await SaveAsync(
            new Survey { Code = "SV-1", LinkedOpportunityId = _opportunity.Id },
            new Tender { Code = "TD-1", WonOpportunityId = _opportunity.Id },
            new Contract { ContractNumber = "HD-1", OpportunityId = _opportunity.Id },
            new DepartmentWorkPackage { Code = "WP-1", SourceOpportunityId = _opportunity.Id },
            new DepartmentWorkPackage { Code = "WP-DONE", SourceOpportunityId = _opportunity.Id, Status = WorkPackageStatus.Completed });

        var refused = await RefusedAsync(() => _sut.ArchiveAsync<Opportunity>(_opportunity.Id, Owner, Reason, default));

        Assert.Equal(SalesRecordArchiveService.BlockedCode, refused.Code);
        Assert.Equal("QT-1, SV-1, TD-1, HD-1, WP-1", RecordsOf(refused));
    }

    [Fact]
    public async Task An_opportunity_follows_its_quote_into_the_archive_and_leads_it_out()
    {
        await _sut.ArchiveAsync<Quote>(_quote.Id, Owner, Reason, default);
        Assert.True(await _sut.ArchiveAsync<Opportunity>(_opportunity.Id, Owner, Reason, default));

        var refused = await RefusedAsync(() => _sut.RestoreAsync<Quote>(_quote.Id, Owner, default));
        Assert.Equal(SalesRecordArchiveService.ParentArchivedCode, refused.Code);
        Assert.Equal(_opportunity.Name, RecordsOf(refused));

        await _sut.RestoreAsync<Opportunity>(_opportunity.Id, Owner, default);
        Assert.True(await _sut.RestoreAsync<Quote>(_quote.Id, Owner, default));
    }

    [Fact]
    public async Task A_quote_under_a_contract_stays()
    {
        await SaveAsync(new Contract { ContractNumber = "HD-9", QuoteId = _quote.Id });

        var refused = await RefusedAsync(() => _sut.ArchiveAsync<Quote>(_quote.Id, Owner, Reason, default));

        Assert.Equal((SalesRecordArchiveService.BlockedCode, "HD-9"), (refused.Code, RecordsOf(refused)));
    }

    [Fact]
    public async Task A_quote_with_open_department_work_stays()
    {
        await SaveAsync(
            new DepartmentWorkPackage { Code = "WP-REVIEW", SourceQuoteId = _quote.Id, Status = WorkPackageStatus.Active },
            new DepartmentWorkPackage { Code = "WP-DONE", SourceQuoteId = _quote.Id, Status = WorkPackageStatus.Completed });

        var refused = await RefusedAsync(() => _sut.ArchiveAsync<Quote>(_quote.Id, Owner, Reason, default));

        Assert.Equal((SalesRecordArchiveService.BlockedCode, "WP-REVIEW"), (refused.Code, RecordsOf(refused)));
    }

    [Theory]
    [InlineData("quote-status")]
    [InlineData("assessment")]
    [InlineData("email")]
    public async Task A_record_waiting_for_a_decision_stays(string waiting)
    {
        var isQuote = waiting == "quote-status";
        if (isQuote) _quote.Status = QuoteStatus.PendingApproval;
        else await _sut.ArchiveAsync<Quote>(_quote.Id, Owner, Reason, default);
        if (waiting == "assessment")
            _db.Add(new OpportunityAssessment { OpportunityId = _opportunity.Id, Status = OpportunityAssessmentStatus.PendingApproval });
        if (waiting == "email")
            _db.Add(new ApprovalEmail { RefEntityType = "Opportunity", RefEntityId = _opportunity.Id });
        await _db.SaveChangesAsync();

        var refused = await RefusedAsync(() => isQuote
            ? _sut.ArchiveAsync<Quote>(_quote.Id, Owner, Reason, default)
            : _sut.ArchiveAsync<Opportunity>(_opportunity.Id, Owner, Reason, default));

        Assert.Equal(waiting == "email"
            ? SalesRecordArchiveService.EmailPendingCode : SalesRecordArchiveService.InApprovalCode, refused.Code);
    }

    [Theory]
    [InlineData(QuoteStatus.Draft, false)]
    [InlineData(QuoteStatus.Cancelled, false)]
    [InlineData(QuoteStatus.Approved, true)]
    [InlineData(QuoteStatus.SentToCustomer, true)]
    [InlineData(QuoteStatus.CustomerApproved, true)]
    [InlineData(QuoteStatus.Rejected, true)]
    [InlineData(QuoteStatus.Expired, true)]
    public async Task A_quote_that_passed_approval_also_needs_the_approve_permission(QuoteStatus status, bool needsApprove)
    {
        _quote.Status = status;
        await _db.SaveChangesAsync();

        if (needsApprove)
        {
            var refused = await RefusedAsync(() => _sut.ArchiveAsync<Quote>(_quote.Id, Owner, Reason, default));
            Assert.Equal(RecordArchiving.LockedCode, refused.Code);
            _permissions.Setup(x => x.HasAsync(Owner, "crm.quotes.approve", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        }

        Assert.True(await _sut.ArchiveAsync<Quote>(_quote.Id, Owner, Reason, default));
    }

    [Fact]
    public async Task A_record_being_purged_is_not_restored()
    {
        await _sut.ArchiveAsync<Lead>(_lead.Id, Owner, Reason, default);
        await SaveAsync(new HardDeleteOperation
        {
            Id = Guid.NewGuid(),
            ResourceType = "Lead",
            ResourceId = _lead.Id.ToString(),
            Status = HardDeleteOperationStatus.Processing,
        });

        var refused = await RefusedAsync(() => _sut.RestoreAsync<Lead>(_lead.Id, Owner, default));

        Assert.Equal(SalesRecordArchiveService.PurgeInProgressCode, refused.Code);
    }

    [Fact]
    public async Task A_record_whose_files_a_failed_purge_still_holds_is_not_restored()
    {
        await _sut.ArchiveAsync<Lead>(_lead.Id, Owner, Reason, default);
        await SaveAsync(new HardDeleteOperation
        {
            Id = Guid.NewGuid(),
            ResourceType = "Lead",
            ResourceId = _lead.Id.ToString(),
            Status = HardDeleteOperationStatus.ManualActionRequired,
            Items = [new HardDeleteItem { Kind = HardDeleteItemKind.LocalFile, Status = HardDeleteItemStatus.Quarantined }],
        });

        var refused = await RefusedAsync(() => _sut.RestoreAsync<Lead>(_lead.Id, Owner, default));

        Assert.Equal(SalesRecordArchiveService.PurgeInProgressCode, refused.Code);
    }

    [Fact]
    public async Task Restore_ends_with_the_window()
    {
        await _sut.ArchiveAsync<Lead>(_lead.Id, Owner, Reason, default);
        using (_db.AllowArchivedChanges())
        {
            var lead = await _db.Leads.SingleAsync();
            lead.RestoreUntil = DateTime.UtcNow.AddMinutes(-1);
            await _db.SaveChangesAsync();
        }

        var refused = await RefusedAsync(() => _sut.RestoreAsync<Lead>(_lead.Id, Owner, default));

        Assert.Equal(RecordArchiving.RestoreExpiredCode, refused.Code);
    }

    [Fact]
    public async Task A_quote_being_sent_cannot_be_archived()
    {
        using var lease = _sendGate.TryEnter(_quote.Id);

        var refused = await Assert.ThrowsAsync<RecordArchiveException>(() =>
            _sut.ArchiveAsync<Quote>(_quote.Id, _quote.OwnerUserId!.Value, "Nhập nhầm", CancellationToken.None));

        Assert.Equal(SalesRecordArchiveService.SendingCode, refused.Code);
        Assert.Null(_quote.ArchivedAt);
    }
}
