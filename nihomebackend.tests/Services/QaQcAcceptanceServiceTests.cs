using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;
namespace nihomebackend.tests.Services;

public sealed class QaQcAcceptanceServiceTests : IDisposable
{
    private const int ProjectId = 41;
    private const int Author = 11, Site = 12, Cm = 13, Other = 14;
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly LockedPdfFixture _pdfs;
    private readonly QaQcAcceptanceService _sut;
    private int _dossierId;

    public QaQcAcceptanceServiceTests()
    {
        foreach (var id in new[] { Author, Site, Cm, Other })
            _db.Users.Add(new ApplicationUser { Id = id, PhoneNumber = $"090000000{id}", Email = $"u{id}@nicon.test", PasswordHash = "x", IsActive = true });
        _db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = ProjectId,
            UserId = Site,
            Position = "CHT",
            StartedAt = DateTime.UtcNow.AddYears(-1),
        });
        _db.SaveChanges();
        _pdfs = new LockedPdfFixture(_db);
        var operations = new ConstructionOperationsService(_db, Mock.Of<IProcurementService>(), new PermissionService(_db));
        _sut = new QaQcAcceptanceService(_db, operations, _pdfs.Service);
    }

    public void Dispose() => _db.Dispose();

    private void Baseline(int siteManager, string status = "Published", int version = 1) =>
        _db.CmScheduleBaselines.Add(new CmScheduleBaseline
        {
            OperationalProjectId = ProjectId,
            Version = version,
            Status = status,
            SiteManagerUserId = siteManager,
        });

    private async Task<int> DossierAsync(QaQcDossierStatus status, int createdBy = Author)
    {
        var template = new QaQcTemplate { Code = "T", NameVi = "T", Name = "T", NameZh = "T", NameJa = "T", IsPublished = true };
        var dossier = new QaQcDossier
        {
            OperationalProjectId = ProjectId,
            Code = "QA-1",
            QaQcTemplate = template,
            Title = "Hồ sơ",
            WbsCode = "1",
            Status = status,
            CreatedByUserId = createdBy,
            LastEditedByUserId = createdBy,
            CmReviewedAt = status >= QaQcDossierStatus.InternallyAccepted ? DateTime.UtcNow.AddDays(-2) : null,
            OwnerInvitedDate = status >= QaQcDossierStatus.PendingOwner ? DateTime.UtcNow.Date.AddDays(-1) : null,
        };
        _db.QaQcDossiers.Add(dossier);
        await _db.SaveChangesAsync();
        return _dossierId = dossier.Id;
    }

    private static async Task<QaQcAcceptanceException> Fails(Task task)
    {
        var error = await Assert.ThrowsAsync<QaQcAcceptanceException>(() => task);
        return error;
    }

    private QaQcDossier Stored() => _db.QaQcDossiers.Single(x => x.Id == _dossierId);
    private static string Day(int offset) => DateTime.UtcNow.AddDays(offset).ToString("yyyy-MM-dd");

    [Fact]
    public async Task Submit_without_a_site_manager_is_refused_with_a_clear_code()
    {
        var id = await DossierAsync(QaQcDossierStatus.Draft);
        var error = await Fails(_sut.SubmitAsync(ProjectId, id, "", Author, false, default));
        Assert.Equal(QaQcAcceptanceCodes.NoSiteManager, error.Code);
        Assert.Equal(QaQcDossierStatus.Draft, Stored().Status);
    }

    [Fact]
    public async Task Submit_goes_to_the_site_check_and_a_site_manager_off_the_team_does_not_count()
    {
        Baseline(Other);
        var id = await DossierAsync(QaQcDossierStatus.Draft);
        Assert.Equal(QaQcAcceptanceCodes.NoSiteManager, (await Fails(_sut.SubmitAsync(ProjectId, id, "", Author, false, default))).Code);
        _db.CmScheduleBaselines.Single().SiteManagerUserId = Site;
        await _db.SaveChangesAsync();
        var result = await _sut.SubmitAsync(ProjectId, id, "", Author, false, default);
        Assert.Equal(QaQcDossierStatus.PendingSiteCheck, result!.Status);
        Assert.Equal(QaQcReviewAction.Submitted, Assert.Single(result.Reviews!).Action);
    }

    [Fact]
    public async Task The_latest_published_baseline_decides_who_the_site_manager_is()
    {
        Baseline(Other, version: 1);
        Baseline(Site, version: 2);
        Baseline(Other, status: "Draft", version: 3);
        await _db.SaveChangesAsync();
        Assert.Equal(Site, await QaQcAcceptanceService.SiteManagerOfAsync(_db, ProjectId, default));
    }

    [Fact]
    public async Task A_dossier_the_site_manager_wrote_goes_straight_to_phong_cm()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.Draft, createdBy: Site);
        var result = await _sut.SubmitAsync(ProjectId, id, "", Site, false, default);
        Assert.Equal(QaQcDossierStatus.PendingCm, result!.Status);
    }

    [Fact]
    public async Task Only_the_preparer_or_a_supervisor_submits()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.Draft);
        Assert.Equal(QaQcAcceptanceCodes.NotPreparer, (await Fails(_sut.SubmitAsync(ProjectId, id, "", Other, false, default))).Code);
        Assert.Equal(QaQcDossierStatus.PendingSiteCheck, (await _sut.SubmitAsync(ProjectId, id, "", Other, true, default))!.Status);
    }

    [Fact]
    public async Task Site_check_passes_to_phong_cm_and_only_the_site_manager_can_do_it()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.PendingSiteCheck);
        var request = new QaQcSiteCheckRequest { Approved = true };
        Assert.Equal(QaQcAcceptanceCodes.NotSiteManager, (await Fails(_sut.SiteCheckAsync(ProjectId, id, request, Other, default))).Code);
        var result = await _sut.SiteCheckAsync(ProjectId, id, request, Site, default);
        Assert.Equal(QaQcDossierStatus.PendingCm, result!.Status);
    }

    [Fact]
    public async Task The_site_manager_cannot_check_a_dossier_they_wrote_or_last_edited()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.PendingSiteCheck, createdBy: Site);
        var error = await Fails(_sut.SiteCheckAsync(ProjectId, id, new QaQcSiteCheckRequest { Approved = true }, Site, default));
        Assert.Equal(QaQcAcceptanceCodes.SelfReview, error.Code);
    }

    [Fact]
    public async Task Site_return_needs_a_reason_and_sends_the_dossier_to_draft_with_history()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.PendingSiteCheck);
        var error = await Fails(_sut.SiteCheckAsync(ProjectId, id, new QaQcSiteCheckRequest { Approved = false, Reason = "  " }, Site, default));
        Assert.Equal(QaQcAcceptanceCodes.ReasonRequired, error.Code);
        var result = await _sut.SiteCheckAsync(ProjectId, id, new QaQcSiteCheckRequest { Approved = false, Reason = "Thiếu ảnh" }, Site, default);
        Assert.Equal(QaQcDossierStatus.Draft, result!.Status);
        Assert.Equal("Thiếu ảnh", result.Reviews!.Single(x => x.Action == QaQcReviewAction.SiteReturned).Comment);
    }

    [Fact]
    public async Task Phong_cm_cannot_decide_a_dossier_that_skipped_the_site_check()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.PendingSiteCheck);
        var error = await Fails(_sut.CmDecideAsync(ProjectId, id, new CmDecisionRequest { Approved = true, Reason = "OK" }, Cm, default));
        Assert.Equal(QaQcAcceptanceCodes.NotInStep, error.Code);
    }

    [Fact]
    public async Task Phong_cm_approves_to_internal_pass_but_never_its_own_dossier()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.PendingCm);
        var approve = new CmDecisionRequest { Approved = true, Reason = "Đạt" };
        Assert.Equal(QaQcAcceptanceCodes.SelfReview, (await Fails(_sut.CmDecideAsync(ProjectId, id, approve, Author, default))).Code);
        var result = await _sut.CmDecideAsync(ProjectId, id, approve, Cm, default);
        Assert.Equal(QaQcDossierStatus.InternallyAccepted, result!.Status);
        Assert.NotNull(Stored().CmReviewedAt);
    }

    [Fact]
    public async Task Phong_cm_return_goes_one_step_back_or_to_draft_for_a_dossier_that_had_no_site_check()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.PendingCm);
        _db.QaQcDossierReviews.AddRange(
            new QaQcDossierReview { QaQcDossierId = id, Action = QaQcReviewAction.Submitted, ActorUserId = Author, At = DateTime.UtcNow.AddHours(-3) },
            new QaQcDossierReview { QaQcDossierId = id, Action = QaQcReviewAction.SiteChecked, ActorUserId = Site, At = DateTime.UtcNow.AddHours(-2) });
        await _db.SaveChangesAsync();
        Assert.Equal(QaQcAcceptanceCodes.ReasonRequired,
            (await Fails(_sut.CmDecideAsync(ProjectId, id, new CmDecisionRequest { Approved = false, Reason = "" }, Cm, default))).Code);
        var back = new CmDecisionRequest { Approved = false, Reason = "Sai WBS" };
        Assert.Equal(QaQcDossierStatus.PendingSiteCheck, (await _sut.CmDecideAsync(ProjectId, id, back, Cm, default))!.Status);
        // A new round the site manager started himself has no site check, so the return ends in Nháp.
        _db.QaQcDossiers.Single().Status = QaQcDossierStatus.PendingCm;
        _db.QaQcDossierReviews.Add(new QaQcDossierReview { QaQcDossierId = id, Action = QaQcReviewAction.Submitted, ActorUserId = Site, At = DateTime.UtcNow.AddHours(-1) });
        await _db.SaveChangesAsync();
        Assert.Equal(QaQcDossierStatus.Draft, (await _sut.CmDecideAsync(ProjectId, id, back, Cm, default))!.Status);
    }

    [Fact]
    public async Task Phong_cm_return_ignores_who_is_site_manager_today()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.PendingCm);
        _db.QaQcDossierReviews.Add(new QaQcDossierReview { QaQcDossierId = id, Action = QaQcReviewAction.SiteChecked, ActorUserId = Site, At = DateTime.UtcNow.AddHours(-2) });
        Baseline(Cm, version: 2);
        await _db.SaveChangesAsync();
        var back = new CmDecisionRequest { Approved = false, Reason = "Sai WBS" };
        Assert.Equal(QaQcDossierStatus.PendingSiteCheck, (await _sut.CmDecideAsync(ProjectId, id, back, Other, default))!.Status);
    }

    [Fact]
    public async Task Whoever_did_the_site_check_cannot_also_approve_it_in_phong_cm()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.PendingCm);
        _db.QaQcDossierReviews.Add(new QaQcDossierReview { QaQcDossierId = id, Action = QaQcReviewAction.SiteChecked, ActorUserId = Cm, At = DateTime.UtcNow.AddHours(-2) });
        await _db.SaveChangesAsync();
        var error = await Fails(_sut.CmDecideAsync(ProjectId, id, new CmDecisionRequest { Approved = true, Reason = "OK" }, Cm, default));
        Assert.Equal(QaQcAcceptanceCodes.SelfReview, error.Code);
    }

    [Fact]
    public async Task A_returned_draft_with_history_cannot_be_deleted_but_a_new_draft_can()
    {
        var operations = new ConstructionOperationsService(_db, new Mock<IProcurementService>().Object, new PermissionService(_db));
        var id = await DossierAsync(QaQcDossierStatus.Draft);
        Assert.True((await operations.GetDossierDeletionImpactAsync(ProjectId, id, Author, false, default))!.CanDelete);
        _db.QaQcDossierReviews.Add(new QaQcDossierReview { QaQcDossierId = id, Action = QaQcReviewAction.SiteReturned, ActorUserId = Site, Comment = "Thiếu ảnh" });
        await _db.SaveChangesAsync();
        var impact = (await operations.GetDossierDeletionImpactAsync(ProjectId, id, Author, false, default))!;
        Assert.False(impact.CanDelete);
        Assert.Contains(impact.Items, x => x.Key == "construction.qaQcReviewHistory" && x.Action == DeletionImpactActions.Block);
    }

    [Fact]
    public async Task Invite_date_stays_between_the_internal_pass_and_today()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.InternallyAccepted);
        foreach (var bad in new[] { Day(-5), Day(5) })
            Assert.Equal(QaQcAcceptanceCodes.DateOutOfRange,
                (await Fails(_sut.InviteOwnerAsync(ProjectId, id, new QaQcOwnerInviteRequest { InvitedDate = bad }, Site, default))).Code);
        Assert.Equal(QaQcAcceptanceCodes.DateInvalid,
            (await Fails(_sut.InviteOwnerAsync(ProjectId, id, new QaQcOwnerInviteRequest { InvitedDate = "07/12/2026" }, Site, default))).Code);
        Assert.Equal(QaQcAcceptanceCodes.NotSiteManager,
            (await Fails(_sut.InviteOwnerAsync(ProjectId, id, new QaQcOwnerInviteRequest { InvitedDate = Day(-1) }, Other, default))).Code);
        var result = await _sut.InviteOwnerAsync(ProjectId, id, new QaQcOwnerInviteRequest { InvitedDate = Day(-1) }, Site, default);
        Assert.Equal(QaQcDossierStatus.PendingOwner, result!.Status);
    }

    [Fact]
    public async Task Invite_is_refused_before_the_internal_pass()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.PendingCm);
        var error = await Fails(_sut.InviteOwnerAsync(ProjectId, id, new QaQcOwnerInviteRequest { InvitedDate = Day(0) }, Site, default));
        Assert.Equal(QaQcAcceptanceCodes.NotInStep, error.Code);
    }

    [Fact]
    public async Task Owner_acceptance_needs_a_signed_scan_of_the_same_project()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.PendingOwner);
        _db.OperationalProjects.Add(new OperationalProject { Id = ProjectId, Code = "PJ", Name = "Tower" });
        Stored().QaQcTemplate.Code = "BB09-STEEL";
        Stored().TemplateSnapshotJson = """{"items":[{"code":"1","title":"Cốt thép","acceptanceCriteria":"Đúng bản vẽ"},{"code":"2","title":"Cốp pha"},{"code":"3","title":"Vệ sinh"}]}""";
        Stored().ChecklistResultsJson = """[{"code":"1","result":"Pass"},{"code":"2","result":"Fail","note":"Hở mạch"}]""";

        var other = new ProjectDocument { OperationalProjectId = 99, OriginalFileName = "x.pdf", LocalPath = "/x" };
        var scan = new ProjectDocument { OperationalProjectId = ProjectId, OriginalFileName = "bien-ban.pdf", LocalPath = "/b" };
        _db.ProjectDocuments.AddRange(other, scan);
        await _db.SaveChangesAsync();
        QaQcOwnerResultRequest Accept(long? doc) => new() { Accepted = true, ResultDate = Day(0), SignedDocumentId = doc };
        Assert.Equal(QaQcAcceptanceCodes.SignedScanRequired, (await Fails(_sut.RecordOwnerResultAsync(ProjectId, id, Accept(null), Site, default))).Code);
        Assert.Equal(QaQcAcceptanceCodes.SignedScanInvalid, (await Fails(_sut.RecordOwnerResultAsync(ProjectId, id, Accept(other.Id), Site, default))).Code);
        var result = await _sut.RecordOwnerResultAsync(ProjectId, id, Accept(scan.Id), Site, default);
        Assert.Equal(QaQcDossierStatus.OwnerAccepted, result!.Status);
        Assert.Contains(result.Evidence, x => x.ProjectDocumentId == scan.Id);
        _pdfs.AssertCopy<QaQcDossier>(id, "PJ_BB-09_QA-1_v1.pdf", ProjectDocumentCategory.ConstructionAcceptance);
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(Assert.Single(_pdfs.Files));
        var text = string.Concat(pdf.GetPages().Select(page => page.Text)).Replace(" ", string.Empty);
        // The history line carries the step name, after who did it and when.
        Assert.Contains(":Chủđầutưchấpnhận", text);
        Assert.Contains("1.Cốtthép(tiêuchíđạt:Đúngbảnvẽ):Đạt", text);
        Assert.Contains("2.Cốppha:Khôngđạt(Hởmạch)", text);
        Assert.Contains("3.Vệsinh:Chờ", text);
    }

    [Fact]
    public async Task Owner_rejection_needs_a_reason_returns_to_draft_and_keeps_the_history()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.PendingOwner);
        var reject = new QaQcOwnerResultRequest { Accepted = false, ResultDate = Day(0) };
        Assert.Equal(QaQcAcceptanceCodes.ReasonRequired, (await Fails(_sut.RecordOwnerResultAsync(ProjectId, id, reject, Site, default))).Code);
        reject.Comment = "Bê tông chưa đủ tuổi";
        var result = await _sut.RecordOwnerResultAsync(ProjectId, id, reject, Site, default);
        Assert.Equal(QaQcDossierStatus.Draft, result!.Status);
        Assert.Null(result.OwnerInvitedDate);
        Assert.Equal(QaQcReviewAction.OwnerRejected, Assert.Single(result.Reviews!).Action);
        Assert.Empty(_pdfs.Files);
    }

    [Fact]
    public async Task Owner_result_date_is_not_before_the_invite_and_a_locked_dossier_accepts_no_more_steps()
    {
        Baseline(Site);
        var id = await DossierAsync(QaQcDossierStatus.PendingOwner);
        var early = new QaQcOwnerResultRequest { Accepted = false, ResultDate = Day(-10), Comment = "x" };
        Assert.Equal(QaQcAcceptanceCodes.DateOutOfRange, (await Fails(_sut.RecordOwnerResultAsync(ProjectId, id, early, Site, default))).Code);
        _db.QaQcDossiers.Single().Status = QaQcDossierStatus.OwnerAccepted;
        await _db.SaveChangesAsync();
        var any = new QaQcOwnerResultRequest { Accepted = false, ResultDate = Day(0), Comment = "x" };
        Assert.Equal(QaQcAcceptanceCodes.NotInStep, (await Fails(_sut.RecordOwnerResultAsync(ProjectId, id, any, Site, default))).Code);
        Assert.Equal(QaQcAcceptanceCodes.NotInStep, (await Fails(_sut.SubmitAsync(ProjectId, id, "", Author, true, default))).Code);
    }
}
