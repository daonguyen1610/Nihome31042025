using Moq;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

// 002-crm-sales FR-046 to FR-051: the rules of surveys, tenders and capability documents.
public sealed class PreContractRecordArchiveTests : IDisposable
{
    private const int Surveyor = 1;
    private const int Stranger = 2;
    private const string Reason = "Nhập trùng";
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly SalesRecordArchiveService _sut;
    private readonly Opportunity _opportunity = new() { Name = "Nhà xưởng B" };
    private readonly Survey _survey = new() { Code = "SV-1", SurveyorUserId = Surveyor, OperationalProject = new() { Code = "PJ-1" } };
    private readonly Tender _tender = new() { Code = "TD-1" };
    private readonly CapabilityDocument _capability = new() { Name = "ISO 9001" };

    public PreContractRecordArchiveTests()
    {
        _db.Add(_opportunity);
        _db.SaveChanges();
        _survey.LinkedOpportunityId = _opportunity.Id;
        _db.AddRange(_survey, _tender, _capability);
        _db.SaveChanges();
        _sut = new SalesRecordArchiveService(_db, _permissions.Object, new NoOpAuditLogger(),
            [new OpportunityArchivePolicy(_db), new SurveyArchivePolicy(_db), new TenderArchivePolicy(_db),
                new CapabilityArchivePolicy(_db)]);
    }

    public void Dispose() => _db.Dispose();

    private static string? RecordsOf(RecordArchiveException refused) =>
        refused.Parameters?.GetType().GetProperty("records")?.GetValue(refused.Parameters) as string;

    private async Task<RecordArchiveException> RefusedAsync(Func<Task<bool>> move) =>
        await Assert.ThrowsAsync<RecordArchiveException>(move);

    private async Task SaveAsync(params object[] rows)
    {
        _db.AddRange(rows);
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task A_survey_keeps_the_scope_of_its_delete()
    {
        Assert.False(await _sut.ArchiveAsync<Survey>(_survey.Id, Stranger, Reason, default));

        _permissions.Setup(x => x.HasAsync(Stranger, "crm.surveys.manage.all", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        Assert.True(await _sut.ArchiveAsync<Survey>(_survey.Id, Stranger, Reason, default));
        Assert.True(await _sut.RestoreAsync<Survey>(_survey.Id, Surveyor, default));
    }

    [Fact]
    public async Task A_survey_behind_a_pending_gate_one_stays()
    {
        await SaveAsync(new OpportunityAssessment
        {
            OpportunityId = _opportunity.Id,
            Status = OpportunityAssessmentStatus.PendingApproval,
        });

        var refused = await RefusedAsync(() => _sut.ArchiveAsync<Survey>(_survey.Id, Surveyor, Reason, default));

        Assert.Equal(SalesRecordArchiveService.InApprovalCode, refused.Code);
    }

    [Theory]
    [InlineData(SurveyMediaSyncStatus.Pending, true)]
    [InlineData(SurveyMediaSyncStatus.Processing, false)]
    public async Task Only_a_file_being_uploaded_holds_a_survey(SurveyMediaSyncStatus status, bool movable)
    {
        await SaveAsync(new SurveyMedia { SurveyId = _survey.Id, OriginalFileName = "a.jpg", SyncStatus = status });

        if (movable)
        {
            Assert.True(await _sut.ArchiveAsync<Survey>(_survey.Id, Surveyor, Reason, default));
            return;
        }

        var refused = await RefusedAsync(() => _sut.ArchiveAsync<Survey>(_survey.Id, Surveyor, Reason, default));
        Assert.Equal(SalesRecordArchiveService.FileSyncingCode, refused.Code);
    }

    [Fact]
    public async Task A_survey_waits_for_its_opportunity_to_come_back()
    {
        await _sut.ArchiveAsync<Survey>(_survey.Id, Surveyor, Reason, default);
        _permissions.Setup(x => x.HasAsync(Surveyor, "crm.opportunities.view.all", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        // The archived survey no longer holds its opportunity (FR-049).
        Assert.True(await _sut.ArchiveAsync<Opportunity>(_opportunity.Id, Surveyor, Reason, default));

        var refused = await RefusedAsync(() => _sut.RestoreAsync<Survey>(_survey.Id, Surveyor, default));

        Assert.Equal(SalesRecordArchiveService.ParentArchivedCode, refused.Code);
    }

    [Fact]
    public async Task A_survey_stays_archived_while_its_project_is_being_purged()
    {
        await _sut.ArchiveAsync<Survey>(_survey.Id, Surveyor, Reason, default);
        await SaveAsync(new HardDeleteOperation
        {
            ResourceType = EntityTypes.OperationalProject,
            ResourceId = _survey.OperationalProjectId.ToString(),
            Status = HardDeleteOperationStatus.Processing,
        });

        var refused = await RefusedAsync(() => _sut.RestoreAsync<Survey>(_survey.Id, Surveyor, default));

        Assert.Equal(SalesRecordArchiveService.PurgeInProgressCode, refused.Code);
    }

    [Theory]
    [InlineData(TenderStatus.Preparing, null)]
    [InlineData(TenderStatus.Submitted, "crm.tenders.mark-result")]
    [InlineData(TenderStatus.Cancelled, "crm.tenders.mark-result")]
    public void A_tender_past_preparation_needs_the_result_permission(TenderStatus status, string? permission)
    {
        Assert.Equal(permission, new TenderArchivePolicy(_db).ApprovalPermission(new Tender { Status = status }));
    }

    [Fact]
    public async Task A_tender_with_open_work_stays_and_names_it()
    {
        await SaveAsync(new DepartmentWorkPackage { Code = "WP-1", SourceTenderId = _tender.Id });

        var refused = await RefusedAsync(() => _sut.ArchiveAsync<Tender>(_tender.Id, Stranger, Reason, default));

        Assert.Equal((SalesRecordArchiveService.BlockedCode, "WP-1"), (refused.Code, RecordsOf(refused)));
    }

    [Fact]
    public async Task A_tender_waiting_for_a_stage_approval_stays()
    {
        _tender.StageApproverUserId = Stranger;
        await _db.SaveChangesAsync();

        var refused = await RefusedAsync(() => _sut.ArchiveAsync<Tender>(_tender.Id, Stranger, Reason, default));

        Assert.Equal(SalesRecordArchiveService.InApprovalCode, refused.Code);
    }

    [Fact]
    public async Task A_capability_document_chosen_by_a_preparing_tender_stays()
    {
        await SaveAsync(new TenderChecklistItem { TenderId = _tender.Id, Title = "ISO", CapabilityDocumentId = _capability.Id });

        var refused = await RefusedAsync(() => _sut.ArchiveAsync<CapabilityDocument>(_capability.Id, Stranger, Reason, default));
        Assert.Equal("TD-1", RecordsOf(refused));

        Assert.True(await _sut.ArchiveAsync<Tender>(_tender.Id, Stranger, Reason, default));
        Assert.True(await _sut.ArchiveAsync<CapabilityDocument>(_capability.Id, Stranger, Reason, default));
    }
}
