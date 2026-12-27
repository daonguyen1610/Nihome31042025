using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

// 005-construction FR-076 to FR-080: the rules of each site record type.
public sealed class SiteRecordArchiveServiceTests : IDisposable
{
    private const int ProjectId = 739;
    private const int UserId = 1;
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly SiteRecordArchiveService _sut;

    public SiteRecordArchiveServiceTests()
    {
        var procurement = new Mock<IProcurementService>().Object;
        ISiteArchivePolicy[] policies =
        [
            new ConstructionTaskArchivePolicy(_db), new PunchItemArchivePolicy(_db), new HseViolationArchivePolicy(_db),
            new QaQcDossierArchivePolicy(_db), new ResourceRequestArchivePolicy(_db, procurement),
            new QsBatchArchivePolicy(_db, new ConstructionOperationsService(_db, procurement, _permissions.Object)),
        ];
        _sut = new SiteRecordArchiveService(_db, _permissions.Object, new NoOpAuditLogger(), policies);
        _policies = policies;
    }

    private readonly ISiteArchivePolicy[] _policies;

    public void Dispose() => _db.Dispose();

    public static TheoryData<ISiteArchivableRecord, string?, bool> Rules() => new()
    {
        { Task(ConstructionTaskStatus.Planned), null, true },
        { Task(ConstructionTaskStatus.OnHold), null, true },
        { Task(ConstructionTaskStatus.Completed), null, false },
        { Task(ConstructionTaskStatus.Cancelled), null, false },
        { new PunchItem { Status = PunchStatus.Open }, null, true },
        { new PunchItem { Status = PunchStatus.Open, ReopenCount = 1 }, "construction.punch.verify", true },
        { new PunchItem { Status = PunchStatus.Fixed }, "construction.punch.verify", true },
        { new PunchItem { Status = PunchStatus.Verified }, "construction.punch.verify", true },
        { new PunchItem { Status = PunchStatus.Cancelled }, null, false },
        { new HseViolation { Status = HseViolationStatus.Draft }, null, false },
        { new HseViolation { Status = HseViolationStatus.Draft, ReportedAt = DateTime.UtcNow }, "construction.hse.confirm", false },
        { new HseViolation { Status = HseViolationStatus.Closed }, "construction.hse.confirm", false },
        { new QaQcDossier { Status = QaQcDossierStatus.Draft }, null, false },
        { new QaQcDossier { Status = QaQcDossierStatus.Draft, SubmittedAt = DateTime.UtcNow }, "construction.qa-qc.cm-review", false },
        { new QaQcDossier { Status = QaQcDossierStatus.InternallyAccepted }, "construction.qa-qc.cm-review", true },
        { Resource(ConstructionReviewStatus.Draft), null, false },
        { Resource(ConstructionReviewStatus.PendingCmReview), "construction.resource-request.cm-review", false },
        { Resource(ConstructionReviewStatus.CmApproved), "construction.resource-request.cm-review", false },
        { Resource(ConstructionReviewStatus.PendingResourceSiteCheck), "construction.resource-request.approve", false },
        { Resource(ConstructionReviewStatus.MaterialRequestSubmitted), "construction.resource-request.approve", false },
        { Resource(ConstructionReviewStatus.ResourceReturned), null, false },
        { new ConstructionQsBatch { Status = ConstructionReviewStatus.PendingCmReview }, "construction.qs.cm-review", false },
        { new ConstructionQsBatch { Status = ConstructionReviewStatus.CmApproved }, "construction.qs.cm-review", true },
    };

    [Theory]
    [MemberData(nameof(Rules))]
    public async Task Each_status_asks_for_the_right_review_permission_and_gate_check(
        ISiteArchivableRecord row, string? permission, bool gateEvidence)
    {
        _db.Add(row);
        _db.Entry(row).Property(nameof(ISiteArchivableRecord.OperationalProjectId)).CurrentValue = ProjectId;
        _db.HandoverRecords.Add(new HandoverRecord { OperationalProjectId = ProjectId, Status = HandoverStatus.HandedOver });
        await _db.SaveChangesAsync();

        // Without the review permission the refusal names it; with it, only gate evidence is still refused.
        _permissions.Setup(x => x.HasAsync(UserId, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        if (permission is not null)
        {
            Assert.Equal(RecordArchiving.LockedCode, (await Refused(row)).Code);
            _permissions.Setup(x => x.HasAsync(UserId, permission, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        }

        if (gateEvidence) Assert.Equal(RecordArchiving.GateEvidenceCode, (await Refused(row)).Code);
        else Assert.True(await Archive(row));
    }

    [Fact]
    public async Task Bulk_archive_takes_a_whole_task_chain_and_names_what_stays_blocked()
    {
        var first = Task(ConstructionTaskStatus.Planned, "T-001");
        var second = Task(ConstructionTaskStatus.Planned, "T-002");
        var held = Task(ConstructionTaskStatus.Planned, "T-003");
        _db.ConstructionTasks.AddRange(first, second, held);
        await _db.SaveChangesAsync();
        _db.ConstructionTaskDependencies.Add(new ConstructionTaskDependency { TaskId = second.Id, PredecessorTaskId = first.Id });
        _db.ScheduleExtensionRequests.Add(new ScheduleExtensionRequest { ConstructionTaskId = held.Id, Number = 4 });
        await _db.SaveChangesAsync();

        var response = await _sut.BulkArchiveAsync<ConstructionTask>(UserId,
            new BulkArchiveRecordsRequest { Ids = [first.Id, second.Id, held.Id, 999], Reason = "Nhập trùng" }, default);

        Assert.Equal([second.Id, first.Id], response.ArchivedIds);
        Assert.Equal("RECORD_NOT_FOUND", response.Failures.Single(x => x.Id == 999).Code);
        var blocked = response.Failures.Single(x => x.Id == held.Id);
        Assert.Equal(RecordArchiving.SiteBlockedCode, blocked.Code);
        Assert.Contains("GH-04", blocked.Message);
    }

    [Fact]
    public async Task A_task_comes_back_only_after_its_predecessor()
    {
        var first = Task(ConstructionTaskStatus.Planned, "T-001");
        var second = Task(ConstructionTaskStatus.Planned, "T-002");
        _db.ConstructionTasks.AddRange(first, second);
        await _db.SaveChangesAsync();
        _db.ConstructionTaskDependencies.Add(new ConstructionTaskDependency { TaskId = second.Id, PredecessorTaskId = first.Id });
        await _db.SaveChangesAsync();
        Assert.True(await Archive(second));
        Assert.True(await Archive(first));

        var refused = await Assert.ThrowsAsync<RecordArchiveException>(
            () => _sut.RestoreAsync<ConstructionTask>(ProjectId, second.Id, UserId, default));
        Assert.Equal(RecordArchiving.PredecessorCode, refused.Code);
        Assert.True(await _sut.RestoreAsync<ConstructionTask>(ProjectId, first.Id, UserId, default));
        Assert.True(await _sut.RestoreAsync<ConstructionTask>(ProjectId, second.Id, UserId, default));
    }

    [Theory]
    [InlineData("ConstructionResourceRequest", false)]
    [InlineData("MaterialRequest", true)]
    public async Task Only_a_material_request_handoff_holds_a_resource_request(string handoffType, bool held)
    {
        var row = Resource(ConstructionReviewStatus.Draft);
        row.HandoffEntityType = handoffType;
        row.HandoffEntityId = 7;
        _db.ConstructionResourceRequests.Add(row);
        await _db.SaveChangesAsync();

        if (held) Assert.Equal(RecordArchiving.SiteBlockedCode, (await Refused(row)).Code);
        else Assert.True(await Archive(row));
    }

    [Theory]
    [InlineData(ConstructionQsDirection.Upstream, true, false)]
    [InlineData(ConstructionQsDirection.Upstream, false, true)]
    [InlineData(ConstructionQsDirection.Downstream, true, true)]
    public async Task An_owner_QS_batch_once_sent_is_never_purged(ConstructionQsDirection direction, bool sent, bool purgeable)
    {
        var row = new ConstructionQsBatch
        {
            OperationalProjectId = ProjectId,
            Code = "QS-739",
            Direction = direction,
            SubmittedAt = sent ? DateTime.UtcNow : null,
        };
        _db.ConstructionQsBatches.Add(row);
        await _db.SaveChangesAsync();
        Assert.True(await Archive(row));

        var impact = (await _sut.ImpactAsync<ConstructionQsBatch>(ProjectId, row.Id, default))!;
        Assert.Equal(purgeable, impact.CanDelete);
        Assert.Equal(!purgeable, impact.Items.Any(x => x.Key == "construction.siteArchive.sentUpstream"
            && x.Action == DeletionImpactActions.Block));
    }

    [Fact]
    public async Task A_rejected_correction_neither_locks_its_original_nor_is_locked_by_it()
    {
        AllowEverything();
        var original = new ConstructionQsBatch
        {
            OperationalProjectId = ProjectId,
            Code = "QS-001",
            Status = ConstructionReviewStatus.CmApproved,
        };
        _db.ConstructionQsBatches.Add(original);
        await _db.SaveChangesAsync();
        var correction = new ConstructionQsBatch
        {
            OperationalProjectId = ProjectId,
            Code = "QS-002",
            Status = ConstructionReviewStatus.Draft,
            AdjustmentKind = ConstructionQsAdjustmentKind.SupersedingCorrection,
            SupersedesBatchId = original.Id,
        };
        _db.ConstructionQsBatches.Add(correction);
        await _db.SaveChangesAsync();
        Assert.Equal(RecordArchiving.SiteBlockedCode, (await Refused(original)).Code);

        correction.Status = ConstructionReviewStatus.CmRejected;
        await _db.SaveChangesAsync();
        Assert.True(await Archive(original));
        var impact = (await _sut.ImpactAsync<ConstructionQsBatch>(ProjectId, original.Id, default))!;
        Assert.False(impact.CanDelete);
        Assert.True(await Archive(correction));
    }

    [Fact]
    public async Task A_punch_item_with_a_photo_can_be_archived_but_never_purged()
    {
        var row = new PunchItem { OperationalProjectId = ProjectId, PunchCode = "P-739", Status = PunchStatus.Cancelled };
        _db.PunchItems.Add(row);
        await _db.SaveChangesAsync();
        _db.ProjectDocuments.Add(new ProjectDocument { Id = 739, OperationalProjectId = ProjectId, OriginalFileName = "vet-nut.jpg" });
        _db.PunchEvidence.Add(new PunchEvidence { PunchItemId = row.Id, ProjectDocumentId = 739, Sha256 = new string('a', 64) });
        await _db.SaveChangesAsync();
        Assert.True(await Archive(row));

        var impact = (await _sut.ImpactAsync<PunchItem>(ProjectId, row.Id, default))!;

        Assert.False(impact.CanDelete);
        Assert.Contains(impact.Items, x => x.Key == "construction.siteArchive.evidence" && x.Count == 1);
    }

    [Fact]
    public async Task A_handed_over_project_keeps_open_site_records_where_they_are()
    {
        var open = new PunchItem { OperationalProjectId = ProjectId, PunchCode = "P-001", Status = PunchStatus.Open };
        var archived = new PunchItem { OperationalProjectId = ProjectId, PunchCode = "P-002", Status = PunchStatus.Open };
        _db.PunchItems.AddRange(open, archived);
        await _db.SaveChangesAsync();
        Assert.True(await Archive(archived));
        _db.HandoverRecords.Add(new HandoverRecord { OperationalProjectId = ProjectId, Status = HandoverStatus.HandedOver });
        await _db.SaveChangesAsync();

        Assert.Equal(RecordArchiving.GateEvidenceCode, (await Refused(open)).Code);
        var restore = await Assert.ThrowsAsync<RecordArchiveException>(
            () => _sut.RestoreAsync<PunchItem>(ProjectId, archived.Id, UserId, default));
        Assert.Equal(RecordArchiving.GateEvidenceCode, restore.Code);
    }

    [Fact]
    public async Task A_contract_or_a_live_payment_request_holds_the_record()
    {
        AllowEverything();
        var contract = new Contract { OperationalProjectId = ProjectId, ContractNumber = "HD-739" };
        _db.Contracts.Add(contract);
        await _db.SaveChangesAsync();
        var linked = Resource(ConstructionReviewStatus.ResourceApproved);
        linked.ProcurementContractId = contract.Id;
        // An approved labour request hands off to itself and nothing else: it may be archived.
        var free = Resource(ConstructionReviewStatus.ResourceApproved);
        free.Code = "RR-740";
        free.HandoffEntityType = nameof(ConstructionResourceRequest);
        var batch = new ConstructionQsBatch { OperationalProjectId = ProjectId, Code = "QS-001" };
        _db.AddRange(linked, free, batch);
        await _db.SaveChangesAsync();
        var payment = new PaymentRequest { Code = "TT-739", ConstructionQsBatchId = batch.Id, Status = PaymentRequestStatus.UnderValidation };
        _db.PaymentRequests.Add(payment);
        await _db.SaveChangesAsync();

        Assert.Contains("HD-739", (await Refused(linked)).Message);
        Assert.True(await Archive(free));
        Assert.Contains("TT-739", (await Refused(batch)).Message);
        // A rejected payment is still revised, and a revision needs a batch that is not archived.
        payment.Status = PaymentRequestStatus.Rejected;
        await _db.SaveChangesAsync();
        Assert.Contains("TT-739", (await Refused(batch)).Message);
        payment.Status = PaymentRequestStatus.Cancelled;
        await _db.SaveChangesAsync();
        Assert.True(await Archive(batch));
        // A cancelled payment still points at the batch, so the batch can be archived but never purged.
        Assert.False((await _sut.ImpactAsync<ConstructionQsBatch>(ProjectId, batch.Id, default))!.CanDelete);

        // A revision that moved off the batch still names it in the payment's history.
        payment.ConstructionQsBatchId = null;
        payment.RevisionHistoryJson = System.Text.Json.JsonSerializer.Serialize(
            new[] { new PaymentRequestRevisionResponse { ConstructionQsBatchId = batch.Id } });
        await _db.SaveChangesAsync();
        var impact = (await _sut.ImpactAsync<ConstructionQsBatch>(ProjectId, batch.Id, default))!;
        Assert.False(impact.CanDelete);
    }

    [Fact]
    public async Task A_resource_request_comes_back_only_while_the_BOQ_still_has_room()
    {
        AllowEverything();
        var revision = new ProjectBoqRevision { OperationalProjectId = ProjectId, RevisionNumber = 1, Status = ProjectBoqRevisionStatus.Approved };
        var line = new ProjectBoqLine { ProjectBoqRevision = revision, ItemCode = "THEP", Unit = "tan", ApprovedQuantity = 10 };
        _db.ProjectBoqLines.Add(line);
        await _db.SaveChangesAsync();
        var archived = Resource(ConstructionReviewStatus.ResourceApproved);
        // Equipment keeps its reservation once approved; a material proposal hands it to the material request.
        (archived.Type, archived.ProjectBoqLineId, archived.Unit, archived.Quantity) =
            (ConstructionResourceType.Equipment, line.Id, "tan", 8);
        _db.Add(archived);
        await _db.SaveChangesAsync();
        Assert.True(await Archive(archived));
        var later = Resource(ConstructionReviewStatus.ResourceApproved);
        (later.Type, later.Code, later.ProjectBoqLineId, later.Unit, later.Quantity) =
            (ConstructionResourceType.Equipment, "RR-741", line.Id, "tan", 5);
        _db.Add(later);
        await _db.SaveChangesAsync();

        var refused = await Assert.ThrowsAsync<RecordArchiveException>(
            () => _sut.RestoreAsync<ConstructionResourceRequest>(ProjectId, archived.Id, UserId, default));
        Assert.Equal("RECORD_RESTORE_BOQ_EXCEEDED", refused.Code);
        later.Quantity = 2;
        await _db.SaveChangesAsync();
        Assert.True(await _sut.RestoreAsync<ConstructionResourceRequest>(ProjectId, archived.Id, UserId, default));
    }

    [Fact]
    public async Task A_cancelled_task_on_a_removed_WBS_item_is_restored()
    {
        var task = new ConstructionTask
        {
            OperationalProjectId = ProjectId,
            TaskCode = "CT-1",
            Name = "Móng",
            Status = ConstructionTaskStatus.Cancelled,
            ProjectScheduleNodeId = Guid.NewGuid(),
            ArchivedAt = DateTime.UtcNow,
            RestoreUntil = DateTime.UtcNow.AddDays(1),
        };
        _db.Add(task);
        _db.Add(new ProjectScheduleRevision
        {
            OperationalProjectId = ProjectId,
            Version = 2,
            Status = ProjectScheduleRevisionStatus.Published,
        });
        await _db.SaveChangesAsync();

        Assert.True(await _sut.RestoreAsync<ConstructionTask>(ProjectId, task.Id, UserId, default));
    }

    [Theory]
    [InlineData(ConstructionQsRecordState.Active)]
    [InlineData(null)]
    public async Task A_record_on_a_WBS_item_that_left_the_schedule_is_not_restored(ConstructionQsRecordState? state)
    {
        var node = Guid.NewGuid();
        ISiteArchivableRecord row = state is null
            ? new QaQcDossier { OperationalProjectId = ProjectId, ProjectScheduleNodeId = node }
            : new ConstructionQsBatch { OperationalProjectId = ProjectId, ProjectScheduleNodeId = node, RecordState = state.Value };
        var revision = new ProjectScheduleRevision
        {
            OperationalProjectId = ProjectId,
            Version = 2,
            Status = ProjectScheduleRevisionStatus.Published,
        };
        _db.Add(row);
        _db.Add(revision);
        row.ArchivedAt = DateTime.UtcNow;
        row.RestoreUntil = DateTime.UtcNow.AddDays(1);
        await _db.SaveChangesAsync();
        _permissions.Setup(x => x.HasAsync(UserId, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        Task<bool> Restore() => row is QaQcDossier
            ? _sut.RestoreAsync<QaQcDossier>(ProjectId, row.Id, UserId, default)
            : _sut.RestoreAsync<ConstructionQsBatch>(ProjectId, row.Id, UserId, default);

        var refused = await Assert.ThrowsAsync<RecordArchiveException>(Restore);
        Assert.Equal("RECORD_RESTORE_WBS_REMOVED", refused.Code);

        _db.Add(new ProjectScheduleItem { RevisionId = revision.Id, NodeId = node, WbsCode = "1", Title = "Móng" });
        await _db.SaveChangesAsync();
        Assert.True(await Restore());
    }

    [Fact]
    public async Task A_purge_preview_counts_each_HSE_evidence_file()
    {
        AllowEverything();
        var row = new HseViolation
        {
            OperationalProjectId = ProjectId,
            Code = "HSE-1",
            EvidenceDocumentsJson = """["/files/a.jpg","/files/b.jpg"]""",
            ArchivedAt = DateTime.UtcNow,
        };
        _db.Add(row);
        await _db.SaveChangesAsync();

        var impact = (await _sut.ImpactAsync<HseViolation>(ProjectId, row.Id, default))!;

        Assert.Equal(2, impact.Items.Single(x => x.Key == "construction.hseEvidenceLinks").Count);
    }

    [Fact]
    public async Task A_purge_needs_the_current_preview_and_the_record_code()
    {
        var row = Task(ConstructionTaskStatus.Completed);
        _db.ConstructionTasks.Add(row);
        await _db.SaveChangesAsync();
        Assert.True(await Archive(row));
        var seen = (await _sut.ImpactAsync<ConstructionTask>(ProjectId, row.Id, default))!;
        _db.AcceptanceRecords.Add(new AcceptanceRecord { OperationalProjectId = ProjectId, AcceptanceCode = "NT-1", ConstructionTaskId = row.Id });
        await _db.SaveChangesAsync();

        Task<bool> Purge(string token, string confirmation) => _sut.PurgeAsync<ConstructionTask>(ProjectId, row.Id, UserId,
            new ConfirmDeletionRequest { PlanToken = token, Confirmation = confirmation }, default);
        var stale = await Assert.ThrowsAsync<RecordArchiveException>(() => Purge(seen.PlanToken, seen.RequiredConfirmation));
        Assert.Equal(RecordArchiving.PlanChangedCode, stale.Code);
        var current = (await _sut.ImpactAsync<ConstructionTask>(ProjectId, row.Id, default))!;
        var mistyped = await Assert.ThrowsAsync<RecordArchiveException>(() => Purge(current.PlanToken, "T-000"));
        Assert.Equal("RECORD_CONFIRMATION_MISMATCH", mistyped.Code);
        Assert.True(await Purge(current.PlanToken, current.RequiredConfirmation));
        Assert.Empty(_db.ConstructionTasks);
        Assert.Null(_db.AcceptanceRecords.Single().ConstructionTaskId);
    }

    [Fact]
    public async Task The_safety_KPI_still_counts_an_archived_confirmed_violation()
    {
        AllowEverything();
        var month = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
        var row = new HseViolation
        {
            OperationalProjectId = ProjectId,
            Code = "HSE-739",
            Category = "PPE",
            ResponsibleSiteUserId = UserId,
            Status = HseViolationStatus.Confirmed,
            ReportedAt = month,
            ConfirmedAt = month,
        };
        _db.HseViolations.Add(row);
        await _db.SaveChangesAsync();
        Assert.True(await Archive(row));

        var source = await KpiMetrics.All["HseViolationCount"].Load!(new KpiMetricContext(_db, UserId, 1,
            new KpiPeriod
            {
                UserId = UserId,
                Year = 2026,
                Month = 12,
                PeriodStartUtc = new DateTime(2026, 12, 1),
                PeriodEndUtc = new DateTime(2027, 1, 1),
            }, new KpiSettings(), TimeZoneInfo.Utc, default));

        Assert.Equal("HSE-739", Assert.Single(source.Records).Code);
    }

    [Theory]
    [InlineData("PunchAverageResolutionDays")]
    [InlineData("DesignSiteErrorCount")]
    public async Task Punch_KPIs_still_count_an_archived_verified_item(string metric)
    {
        AllowEverything();
        var month = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
        var row = new PunchItem
        {
            OperationalProjectId = ProjectId,
            PunchCode = "P-739",
            Status = PunchStatus.Verified,
            AssigneeUserId = UserId,
            RootCause = PunchRootCause.Design,
            ResponsibleDesignUserId = UserId,
            RootCauseConfirmedAt = month,
            CreatedAt = month.AddDays(-2),
            VerifiedAt = month,
        };
        _db.PunchItems.Add(row);
        await _db.SaveChangesAsync();
        Assert.True(await Archive(row));

        var source = await KpiMetrics.All[metric].Load!(new KpiMetricContext(_db, UserId, 1,
            new KpiPeriod
            {
                UserId = UserId,
                Year = 2026,
                Month = 12,
                PeriodStartUtc = new DateTime(2026, 12, 1),
                PeriodEndUtc = new DateTime(2027, 1, 1),
            }, new KpiSettings(), TimeZoneInfo.Utc, default));

        Assert.Equal("P-739", Assert.Single(source.Records).Code);
    }

    [Fact]
    public async Task Purge_deletes_the_locked_PDF_copy_and_names_it_first()
    {
        AllowEverything();
        var row = new HseViolation
        {
            OperationalProjectId = ProjectId,
            Code = "HSE-840",
            Category = "PPE",
            ResponsibleSiteUserId = UserId,
            Status = HseViolationStatus.Closed,
        };
        _db.HseViolations.Add(row);
        await _db.SaveChangesAsync();
        var pdf = new ProjectDocument
        {
            OperationalProjectId = ProjectId,
            SourceEntityType = nameof(HseViolation),
            SourceRecordId = row.Id,
            SourceSlot = LockedRecordPdfs.Slot,
            LocalPath = "/files/construction/hse-840.pdf",
            OriginalFileName = "PJ_BB-08_HSE-840_v1.pdf",
        };
        _db.ProjectDocuments.Add(pdf);
        await _db.SaveChangesAsync();
        var removed = 0;
        var pdfs = new Mock<ILockedRecordPdfService>();
        pdfs.Setup(x => x.StageDeleteAsync(nameof(HseViolation), row.Id, UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => removed++);
        var sut = new SiteRecordArchiveService(_db, _permissions.Object, new NoOpAuditLogger(), _policies, pdfs.Object);
        Assert.True(await Archive(row));

        var impact = (await sut.ImpactAsync<HseViolation>(ProjectId, row.Id, default))!;
        var files = Assert.Single(impact.Items, x => x.Key == "construction.record.files");
        Assert.Equal("PJ_BB-08_HSE-840_v1.pdf", Assert.Single(files.Examples));
        Assert.DoesNotContain(impact.Items, x => x.Key == "construction.siteArchive.documents");

        Assert.True(await sut.PurgeAsync<HseViolation>(ProjectId, row.Id, UserId,
            new ConfirmDeletionRequest { PlanToken = impact.PlanToken, Confirmation = "HSE-840" }, default));
        Assert.Equal(1, removed);
        Assert.Equal(nameof(HseViolation), pdf.SourceEntityType);
    }

    // FR-021: preparation evidence and the owner's signed scan both accept a locked record's PDF.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_locked_PDF_used_as_evidence_elsewhere_blocks_the_purge(bool preparation)
    {
        AllowEverything();
        var row = new HseViolation
        {
            OperationalProjectId = ProjectId,
            Code = "HSE-841",
            Category = "PPE",
            ResponsibleSiteUserId = UserId,
            Status = HseViolationStatus.Closed,
        };
        _db.HseViolations.Add(row);
        await _db.SaveChangesAsync();
        var pdf = new ProjectDocument
        {
            OperationalProjectId = ProjectId,
            SourceEntityType = nameof(HseViolation),
            SourceRecordId = row.Id,
            SourceSlot = LockedRecordPdfs.Slot,
            LocalPath = "/files/construction/hse-841.pdf",
            OriginalFileName = "PJ_BB-08_HSE-841_v1.pdf",
        };
        _db.ProjectDocuments.Add(pdf);
        await _db.SaveChangesAsync();
        if (preparation)
            _db.ConstructionPreparations.Add(new ConstructionPreparation
            {
                OperationalProjectId = ProjectId,
                QualityPlanDocumentId = pdf.Id,
            });
        else
            _db.QaQcDossierReviews.Add(new QaQcDossierReview { SignedDocumentId = pdf.Id });
        await _db.SaveChangesAsync();
        Assert.True(await Archive(row));

        var impact = (await _sut.ImpactAsync<HseViolation>(ProjectId, row.Id, default))!;

        Assert.False(impact.CanDelete);
        Assert.Single(impact.Items, x => x.Key == "construction.record.fileBlockers");
    }

    private void AllowEverything() => _permissions
        .Setup(x => x.HasAsync(UserId, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

    private static ConstructionTask Task(ConstructionTaskStatus status, string code = "T-739") =>
        new() { OperationalProjectId = ProjectId, TaskCode = code, Name = code, Status = status };

    private static ConstructionResourceRequest Resource(ConstructionReviewStatus status) =>
        new() { OperationalProjectId = ProjectId, Code = "RR-739", Status = status };

    private Task<bool> Archive(ISiteArchivableRecord row) => row switch
    {
        ConstructionTask => _sut.ArchiveAsync<ConstructionTask>(ProjectId, row.Id, UserId, "Nhập nhầm", default),
        PunchItem => _sut.ArchiveAsync<PunchItem>(ProjectId, row.Id, UserId, "Nhập nhầm", default),
        HseViolation => _sut.ArchiveAsync<HseViolation>(ProjectId, row.Id, UserId, "Nhập nhầm", default),
        QaQcDossier => _sut.ArchiveAsync<QaQcDossier>(ProjectId, row.Id, UserId, "Nhập nhầm", default),
        ConstructionResourceRequest => _sut.ArchiveAsync<ConstructionResourceRequest>(ProjectId, row.Id, UserId, "Nhập nhầm", default),
        _ => _sut.ArchiveAsync<ConstructionQsBatch>(ProjectId, row.Id, UserId, "Nhập nhầm", default),
    };

    private Task<RecordArchiveException> Refused(ISiteArchivableRecord row) =>
        Assert.ThrowsAsync<RecordArchiveException>(() => Archive(row));
}
