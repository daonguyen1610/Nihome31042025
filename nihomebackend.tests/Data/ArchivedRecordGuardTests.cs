using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

/// <summary>002-crm-sales FR-047: an archived sales record is read only and takes no new link.</summary>
public class ArchivedRecordGuardTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Lead _lead = new() { Name = "Lead" };
    private readonly Opportunity _opportunity = new() { Name = "Cơ hội" };
    private readonly Quote _quote = new() { Code = "QT-1" };

    public ArchivedRecordGuardTests()
    {
        _db.Add(_lead);
        _db.Add(_opportunity);
        _db.Add(_quote);
        _quote.OpportunityId = _opportunity.Id;
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private async Task ArchiveAsync(params IArchivableRecord[] rows)
    {
        foreach (var row in rows) row.ArchivedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    private async Task AssertRefusedAsync()
    {
        var refused = await Assert.ThrowsAsync<RecordArchiveException>(() => _db.SaveChangesAsync());
        Assert.Equal(RecordArchiving.ArchivedCode, refused.Code);
        _db.ChangeTracker.Clear();
    }

    /// <summary>A deeper child is only guarded when the guard names its parent.</summary>
    [Fact]
    public void Every_grandchild_of_a_guarded_record_is_followed_to_it()
    {
        var types = _db.Model.GetEntityTypes().ToList();
        var children = types.Where(type => type.GetForeignKeys().Any(key => IsCascade(key)
            && typeof(IReadOnlyWhenArchived).IsAssignableFrom(key.PrincipalEntityType.ClrType))).ToList();

        var parentsOfGrandchildren = types.SelectMany(type => type.GetForeignKeys())
            .Where(key => IsCascade(key) && children.Contains(key.PrincipalEntityType))
            .Select(key => key.PrincipalEntityType.ClrType).Distinct();

        Assert.NotEmpty(children);
        Assert.All(parentsOfGrandchildren, parent => Assert.Contains(parent, ArchivedRecordGuard.GuardedTypes));

        static bool IsCascade(IReadOnlyForeignKey key) => key.DeleteBehavior == DeleteBehavior.Cascade;
    }

    [Fact]
    public void Every_archivable_type_has_a_check()
    {
        var archivable = _db.Model.GetEntityTypes().Select(type => type.ClrType)
            .Where(type => type.IsAssignableTo(typeof(IReadOnlyWhenArchived)));

        Assert.All(archivable, type => Assert.Contains(type, ArchivedRecordGuard.GuardedTypes));
    }

    [Fact]
    public async Task An_archived_tender_is_read_only_down_to_its_estimate_lines()
    {
        var tender = new Tender { Code = "TD-1" };
        var revision = new TenderEstimateRevision { Tender = tender };
        var line = new TenderEstimateLine { Revision = revision };
        _db.Add(line);
        await _db.SaveChangesAsync();
        await ArchiveAsync(tender);

        line.Quantity = 2;

        await AssertRefusedAsync();
    }

    [Fact]
    public async Task An_archived_tender_takes_no_new_link()
    {
        var tender = new Tender { Code = "TD-1" };
        _db.Add(tender);
        await _db.SaveChangesAsync();
        await ArchiveAsync(tender);

        _db.Add(new DepartmentWorkPackage { Code = "WP-1", SourceTenderId = tender.Id });
        await AssertRefusedAsync();

        var opportunity = await _db.Opportunities.SingleAsync();
        opportunity.WonTenderId = tender.Id;
        await AssertRefusedAsync();
    }

    [Fact]
    public async Task Only_unlinking_a_deleted_task_may_touch_an_archived_checklist()
    {
        var tender = new Tender { Code = "TD-1" };
        var item = new TenderChecklistItem { Tender = tender, Title = "BOQ", WorkTaskId = 7 };
        _db.Add(item);
        await _db.SaveChangesAsync();
        await ArchiveAsync(tender);

        item.WorkTaskId = null;
        await _db.SaveChangesAsync();

        item = await _db.TenderChecklistItems.SingleAsync();
        item.Title = "Khác";
        await AssertRefusedAsync();
    }

    [Fact]
    public async Task An_archived_record_cannot_be_edited()
    {
        await ArchiveAsync(_lead);

        _lead.Name = "Đổi tên";

        await AssertRefusedAsync();
    }

    [Fact]
    public async Task An_archived_record_takes_no_new_child()
    {
        await ArchiveAsync(_lead);

        _db.Add(new LeadActivity { LeadId = _lead.Id, Content = "Gọi lại" });

        await AssertRefusedAsync();
    }

    [Fact]
    public async Task An_archived_record_takes_no_new_link()
    {
        await ArchiveAsync(_opportunity);

        _db.Add(new Quote { Code = "QT-2", OpportunityId = _opportunity.Id });

        await AssertRefusedAsync();
    }

    [Fact]
    public async Task A_link_without_a_foreign_key_is_refused_too()
    {
        await ArchiveAsync(_opportunity);

        _lead.ConvertedOpportunityId = _opportunity.Id;

        await AssertRefusedAsync();
    }

    [Fact]
    public async Task An_existing_link_to_an_archived_record_does_not_freeze_its_owner()
    {
        await ArchiveAsync(_opportunity);

        _quote.Code = "QT-1b";

        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task A_new_record_with_its_own_children_is_saved()
    {
        var lead = new Lead { Name = "Mới" };
        lead.Activities.Add(new LeadActivity { Content = "Gọi" });
        _db.Add(lead);

        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Restore_and_purge_write_inside_an_explicit_exemption()
    {
        await ArchiveAsync(_lead);

        using (_db.AllowArchivedChanges())
        {
            _lead.ArchivedAt = null;
            await _db.SaveChangesAsync();
        }

        _lead.Name = "Đã khôi phục";
        await _db.SaveChangesAsync();
    }
}
