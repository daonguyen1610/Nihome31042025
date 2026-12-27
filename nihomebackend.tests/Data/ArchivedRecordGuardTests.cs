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

    /// <summary>The guard follows one level of cascade keys; a deeper child would slip past it.</summary>
    [Fact]
    public void No_record_hangs_two_cascades_below_a_guarded_one()
    {
        var types = _db.Model.GetEntityTypes().ToList();
        var children = types.Where(type => type.GetForeignKeys().Any(key => IsCascade(key)
            && typeof(IReadOnlyWhenArchived).IsAssignableFrom(key.PrincipalEntityType.ClrType))).ToList();

        var grandchildren = types.Where(type => type.GetForeignKeys()
                .Any(key => IsCascade(key) && children.Contains(key.PrincipalEntityType)))
            .Select(type => type.ClrType.Name);

        Assert.NotEmpty(children);
        Assert.Empty(grandchildren);

        static bool IsCascade(IReadOnlyForeignKey key) => key.DeleteBehavior == DeleteBehavior.Cascade;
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
