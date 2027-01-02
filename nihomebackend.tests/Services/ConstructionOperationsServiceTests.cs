using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class ConstructionOperationsServiceTests : IDisposable
{
    private const int ProjectId = 41;
    private const int BchUserId = 101;
    private const int CmUserId = 202;
    private const int PmUserId = 303;
    private static readonly Guid WbsNodeId = Guid.Parse("a4c18d9a-f7ab-4e6f-9ca2-019b71000041");

    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IProcurementService> _procurement = new();
    private readonly ConstructionOperationsService _sut;

    public ConstructionOperationsServiceTests()
    {
        _db.ProjectScheduleNodes.Add(new ProjectScheduleNode
        {
            Id = WbsNodeId,
            OperationalProjectId = ProjectId,
        });
        _db.ProjectScheduleRevisions.Add(new ProjectScheduleRevision
        {
            OperationalProjectId = ProjectId,
            Version = 1,
            Status = ProjectScheduleRevisionStatus.Published,
            Items =
            [
                new ProjectScheduleItem
                {
                    NodeId = WbsNodeId,
                    WbsCode = "1.2.1",
                    Title = "Thi công móng",
                    PlannedStart = new DateOnly(2026, 1, 1),
                    PlannedEnd = new DateOnly(2027, 1, 1),
                },
            ],
        });
        _db.SaveChanges();
        _sut = new ConstructionOperationsService(_db, _procurement.Object, new PermissionService(_db),
            ProjectDocumentsFake.Readable());
    }

    [Fact]
    public async Task Readiness_requires_structured_published_cm_baseline()
    {
        var node = Guid.NewGuid();
        var task = new ConstructionTask { Id = 61, OperationalProjectId = ProjectId, DesignProject = new DesignProject { Id = 51, OperationalProjectId = ProjectId }, ProjectScheduleNodeId = node, Wbs = "1.1", TaskCode = "TC-1", Name = "Thi công móng" };
        _db.ConstructionTasks.Add(task);
        _db.ConstructionPreparations.Add(new ConstructionPreparation { OperationalProjectId = ProjectId, Version = 1 });
        var crm = _db.ProjectScheduleRevisions.Single();
        await _db.SaveChangesAsync();
        var missing = await _sut.GetPreparationAsync(ProjectId, default);
        Assert.Contains("published CM schedule baseline", missing!.MissingConditions);
        _db.CmScheduleBaselines.Add(new CmScheduleBaseline { OperationalProjectId = ProjectId, CrmRevisionId = crm.Id, Version = 1, Status = "Draft", ItemsJson = JsonSerializer.Serialize(new[] { new CmScheduleLine(task.Id, task.DesignProjectId, node, "1.1", task.Name, new(2026, 11, 1), new(2026, 11, 10), new(2026, 11, 1), new(2026, 11, 10), 1, true, []) }) });
        await _db.SaveChangesAsync();
        Assert.Contains("published CM schedule baseline", (await _sut.GetPreparationAsync(ProjectId, default))!.MissingConditions);
        _db.CmScheduleBaselines.Single().Status = "Published";
        await _db.SaveChangesAsync();
        Assert.DoesNotContain("published CM schedule baseline", (await _sut.GetPreparationAsync(ProjectId, default))!.MissingConditions);
        task.ProjectScheduleNodeId = Guid.NewGuid();
        await _db.SaveChangesAsync();
        Assert.Contains("published CM schedule baseline", (await _sut.GetPreparationAsync(ProjectId, default))!.MissingConditions);
        task.ProjectScheduleNodeId = node;
        _db.ProjectScheduleRevisions.Add(new ProjectScheduleRevision { OperationalProjectId = ProjectId, Version = 2, Status = ProjectScheduleRevisionStatus.Published });
        await _db.SaveChangesAsync();
        Assert.Contains("published CM schedule baseline", (await _sut.GetPreparationAsync(ProjectId, default))!.MissingConditions);
    }

    [Fact]
    public async Task Method_statement_and_hse_plan_stay_optional_but_bb03_and_bb04_are_always_required()
    {
        _db.ConstructionPreparations.Add(new ConstructionPreparation
        {
            OperationalProjectId = ProjectId,
            Version = 1,
            SiteHandoverRequired = false,
            MethodStatementRequired = false,
            HsePlanRequired = false,
        });
        await _db.SaveChangesAsync();

        var response = await _sut.GetPreparationAsync(ProjectId, default);

        Assert.NotNull(response);
        Assert.DoesNotContain("approved project ISO conditional-requirements profile", response.MissingConditions);
        Assert.Contains("quality plan evidence", response.MissingConditions);
        Assert.Contains("site handover evidence", response.MissingConditions);
        Assert.DoesNotContain("approved method statement evidence", response.MissingConditions);
        Assert.DoesNotContain("approved HSE plan evidence", response.MissingConditions);
    }

    [Fact]
    public async Task Bb03_and_bb04_evidence_clears_their_blockers_but_not_the_optional_ones()
    {
        _db.ProjectDocuments.AddRange(Enumerable.Range(1, 2).Select(index => new ProjectDocument
        {
            Id = index,
            OperationalProjectId = ProjectId,
            Category = ProjectDocumentCategory.ConstructionAcceptance,
            LocalPath = $"/files/project-documents/start-{index}.pdf",
            OriginalFileName = $"start-{index}.pdf",
            Sha256 = new string('a', 64),
        }));
        _db.ConstructionPreparations.Add(new ConstructionPreparation
        {
            OperationalProjectId = ProjectId,
            Version = 1,
            QualityPlanDocumentId = 1,
            SiteHandoverDocumentId = 2,
            MethodStatementRequired = false,
            HsePlanRequired = false,
        });
        await _db.SaveChangesAsync();

        var response = await _sut.GetPreparationAsync(ProjectId, default);

        Assert.NotNull(response);
        Assert.DoesNotContain("quality plan evidence", response.MissingConditions);
        Assert.DoesNotContain("site handover evidence", response.MissingConditions);
        Assert.DoesNotContain("approved project ISO conditional-requirements profile", response.MissingConditions);
        Assert.DoesNotContain("approved method statement evidence", response.MissingConditions);
        Assert.DoesNotContain("approved HSE plan evidence", response.MissingConditions);
    }

    [Fact]
    public async Task Resource_request_requires_independent_cm_reviewer()
    {
        var created = await _sut.CreateResourceAsync(ProjectId, EquipmentRequest(), BchUserId, default);
        var submitted = await _sut.SubmitResourceAsync(
            ProjectId, created.Id, created.RowVersion, BchUserId, default);

        var action = () => _sut.DecideResourceAsync(
            ProjectId,
            created.Id,
            new CmDecisionRequest
            {
                Approved = true,
                Reason = "Approved against the current resource plan.",
                RowVersion = submitted!.RowVersion,
            },
            BchUserId,
            default);

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(action);
        Assert.Contains("không được tự thực hiện bước duyệt CM độc lập", error.Message, StringComparison.OrdinalIgnoreCase);

        var stored = await _db.ConstructionResourceRequests.FindAsync(created.Id);
        Assert.Equal(ConstructionReviewStatus.PendingCmReview, stored!.Status);
        Assert.Equal(ConstructionHandoffStatus.NotReady, stored.HandoffStatus);
    }

    [Fact]
    public async Task Resource_request_rejects_wbs_removed_from_latest_published_revision()
    {
        _db.ProjectScheduleRevisions.Add(new ProjectScheduleRevision
        {
            OperationalProjectId = ProjectId,
            Version = 2,
            Status = ProjectScheduleRevisionStatus.Published,
        });
        await _db.SaveChangesAsync();

        var action = () => _sut.CreateResourceAsync(ProjectId, EquipmentRequest(), BchUserId, default);

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(action);
        Assert.Contains("đang có hiệu lực", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_db.ConstructionResourceRequests);
    }

    [Fact]
    public async Task Approved_equipment_request_creates_stable_handoff_without_procurement_mr()
    {
        var created = await _sut.CreateResourceAsync(ProjectId, EquipmentRequest(), BchUserId, default);
        var submitted = await _sut.SubmitResourceAsync(
            ProjectId, created.Id, created.RowVersion, BchUserId, default);

        var approved = await _sut.DecideResourceAsync(
            ProjectId,
            created.Id,
            new CmDecisionRequest
            {
                Approved = true,
                Reason = "CM verified the need and delivery date.",
                RowVersion = submitted!.RowVersion,
            },
            CmUserId,
            default);

        Assert.Equal(ConstructionReviewStatus.CmApproved, approved!.Status);
        Assert.Equal(ConstructionHandoffStatus.ReadyForProcurementAndFinance, approved.HandoffStatus);
        Assert.Equal("ConstructionResourceRequest", approved.HandoffEntityType);
        Assert.Equal(created.Id, approved.HandoffEntityId);
        // A CM decision takes the project lock first; it must call nothing else.
        _procurement.Verify(x => x.LockBoqReservationsAsync(ProjectId, It.IsAny<CancellationToken>()), Times.Once);
        _procurement.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Approved_material_request_is_needed_from_the_start_of_its_day_in_the_company_zone()
    {
        // Issue #846: a date stored as 00:00 UTC read as 07:00 on the material request.
        var lineId = await SeedMaterialReferencesAsync(100m);
        var needBy = DateTime.UtcNow.Date.AddDays(7);
        var input = MaterialRequest(lineId, 40m);
        input.NeedByDate = needBy;
        MaterialRequestUpsertRequest? sent = null;
        _procurement.Setup(x => x.CreateHandoffMaterialRequestAsync(ProjectId, It.IsAny<MaterialRequestUpsertRequest>(), BchUserId, It.IsAny<CancellationToken>()))
            .Callback<int, MaterialRequestUpsertRequest, int, CancellationToken>((_, request, _, _) => sent = request)
            .ReturnsAsync(new MaterialRequestResponse { Id = 1 });
        var created = await _sut.CreateResourceAsync(ProjectId, input, BchUserId, default);
        var submitted = await _sut.SubmitResourceAsync(ProjectId, created.Id, created.RowVersion, BchUserId, default);

        await _sut.DecideResourceAsync(ProjectId, created.Id,
            new CmDecisionRequest { Approved = true, Reason = "Needed for the pour.", RowVersion = submitted!.RowVersion },
            CmUserId, default);

        // Vietnam is seven hours ahead: the day starts at 17:00 UTC the day before.
        Assert.Equal(needBy.AddHours(-7), sent!.RequiredAt);
    }

    [Fact]
    public async Task Rejected_request_preserves_downstream_state()
    {
        var created = await _sut.CreateResourceAsync(ProjectId, EquipmentRequest(), BchUserId, default);
        var submitted = await _sut.SubmitResourceAsync(
            ProjectId, created.Id, created.RowVersion, BchUserId, default);

        var rejected = await _sut.DecideResourceAsync(
            ProjectId,
            created.Id,
            new CmDecisionRequest
            {
                Approved = false,
                Reason = "The request is outside the approved resource plan.",
                RowVersion = submitted!.RowVersion,
            },
            CmUserId,
            default);

        Assert.Equal(ConstructionReviewStatus.CmRejected, rejected!.Status);
        Assert.Equal(ConstructionHandoffStatus.NotReady, rejected.HandoffStatus);
        Assert.Null(rejected.HandoffEntityId);
        // A CM decision takes the project lock first; it must call nothing else.
        _procurement.Verify(x => x.LockBoqReservationsAsync(ProjectId, It.IsAny<CancellationToken>()), Times.Once);
        _procurement.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Qa_qc_template_requires_business_friendly_checklist_rows()
    {
        var request = new CreateQaQcTemplateRequest
        {
            Code = "ISO-QA-UX",
            NameVi = "Kiểm tra cốp pha",
            Name = "Formwork inspection",
            NameZh = "模板检查",
            NameJa = "型枠検査",
            SchemaJson = """{"schemaVersion":1,"items":[{"code":"C1","title":"Cao độ cốp pha"}]}""",
        };

        var action = () => _sut.CreateTemplateAsync(request, CmUserId, default);

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(action);
        Assert.Contains("tiêu chí đạt", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_db.QaQcTemplates);
    }

    [Fact]
    public async Task Qa_qc_template_uses_vietnamese_source_name_for_other_languages()
    {
        var request = new CreateQaQcTemplateRequest
        {
            Code = "ISO-QA-SRC",
            NameVi = "  Kiểm tra cốp pha  ",
            SchemaJson = """{"schemaVersion":1,"items":[{"code":"C1","title":"Cao độ cốp pha","acceptanceCriteria":"Sai số ±5 mm"}]}""",
        };

        var created = await _sut.CreateTemplateAsync(request, CmUserId, default);

        Assert.Equal("Kiểm tra cốp pha", created.NameVi);
        var stored = Assert.Single(_db.QaQcTemplates);
        Assert.Equal("Kiểm tra cốp pha", stored.Name);
        Assert.Equal("Kiểm tra cốp pha", stored.NameZh);
        Assert.Equal("Kiểm tra cốp pha", stored.NameJa);
    }

    [Fact]
    public async Task Qa_qc_dossier_requires_released_ifc_reference()
    {
        var template = new QaQcTemplate
        {
            Code = "ISO-QA",
            Version = 1,
            NameVi = "Hồ sơ chất lượng",
            Name = "Quality dossier",
            NameZh = "质量档案",
            NameJa = "品質記録",
            SchemaJson = """{"schemaVersion":1,"items":[{"code":"C1","title":"Cao độ móng","acceptanceCriteria":"Đúng bản vẽ IFC"}]}""",
            IsPublished = true,
            CreatedByUserId = CmUserId,
        };
        _db.QaQcTemplates.Add(template);
        await _db.SaveChangesAsync();

        var action = () => _sut.CreateDossierAsync(
            ProjectId,
            new CreateQaQcDossierRequest
            {
                TemplateId = template.Id,
                ProjectScheduleNodeId = WbsNodeId,
                WbsCode = "1.2.1",
                Title = "Foundation concrete inspection",
                ChecklistResultsJson = """[{"code":"C1","result":"Pending","note":""}]""",
            },
            BchUserId,
            default);

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(action);
        Assert.Contains("IFC đã phát hành", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_db.QaQcDossiers);
    }

    [Fact]
    public async Task Qa_qc_dossier_rejects_result_not_defined_by_selected_template()
    {
        var templateId = await SeedQaQcReferencesAsync();
        var request = QaQcRequest(templateId);
        request.ChecklistResultsJson = """[{"code":"UNKNOWN","result":"Pass","note":""}]""";

        var action = () => _sut.CreateDossierAsync(ProjectId, request, BchUserId, default);

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(action);
        Assert.Contains("không thuộc mẫu", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_db.QaQcDossiers);
    }

    [Fact]
    public async Task Qa_qc_dossier_preserves_each_evidence_type_and_legacy_ids()
    {
        var templateId = await SeedQaQcReferencesAsync();
        var typed = QaQcRequest(templateId);
        typed.Evidence =
        [
            new QaQcEvidenceRequest { ProjectDocumentId = 901, EvidenceType = QaQcEvidenceType.LaboratoryResult },
            new QaQcEvidenceRequest { ProjectDocumentId = 902, EvidenceType = QaQcEvidenceType.MaterialCertificate },
        ];

        var created = await _sut.CreateDossierAsync(ProjectId, typed, BchUserId, default);
        var loaded = await _sut.GetDossierAsync(ProjectId, created.Id, default);

        Assert.NotNull(loaded);
        Assert.Contains(loaded.Evidence, item => item.ProjectDocumentId == 901 &&
            item.EvidenceType == QaQcEvidenceType.LaboratoryResult);
        Assert.Contains(loaded.Evidence, item => item.ProjectDocumentId == 902 &&
            item.EvidenceType == QaQcEvidenceType.MaterialCertificate);
        Assert.Equal(2, loaded.EvidenceDocumentIds.Count);

        var legacyUpdate = QaQcRequest(templateId);
        legacyUpdate.EvidenceDocumentIds = [901, 902];
        var updated = await _sut.UpdateDossierAsync(ProjectId, created.Id, legacyUpdate,
            created.RowVersion, BchUserId, default);
        Assert.Contains(updated!.Evidence, item => item.ProjectDocumentId == 901 &&
            item.EvidenceType == QaQcEvidenceType.LaboratoryResult);
        Assert.Contains(updated.Evidence, item => item.ProjectDocumentId == 902 &&
            item.EvidenceType == QaQcEvidenceType.MaterialCertificate);

        var legacy = QaQcRequest(templateId);
        legacy.EvidenceDocumentIds = [903];
        var legacyCreated = await _sut.CreateDossierAsync(ProjectId, legacy, BchUserId, default);
        Assert.Equal(QaQcEvidenceType.General, Assert.Single(legacyCreated.Evidence).EvidenceType);
    }

    [Fact]
    public async Task Evidence_the_author_cannot_read_is_refused_but_attached_files_stay_on_update()
    {
        var templateId = await SeedQaQcReferencesAsync();
        var documents = new Mock<IProjectDocumentService>();
        var readable = new List<ProjectDocumentResponse> { new() { Id = 901 } };
        documents.Setup(x => x.ListAsync(ProjectId, BchUserId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => readable);
        var sut = new ConstructionOperationsService(_db, _procurement.Object, new PermissionService(_db), documents.Object);
        var request = QaQcRequest(templateId);
        request.EvidenceDocumentIds = [902];
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            sut.CreateDossierAsync(ProjectId, request, BchUserId, default));

        request.EvidenceDocumentIds = [901];
        var created = await sut.CreateDossierAsync(ProjectId, request, BchUserId, default);
        readable.Clear();

        var updated = await sut.UpdateDossierAsync(ProjectId, created.Id, request, created.RowVersion, BchUserId, default);
        Assert.Equal(901, Assert.Single(updated!.EvidenceDocumentIds));

        await SeedDownstreamContractAsync();
        var qs = QsRequest();
        qs.EvidenceDocumentIds = [901];
        var refused = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            sut.CreateQsAsync(ProjectId, qs, BchUserId, default));
        Assert.Equal(ProjectDocumentReadability.Code, refused.Code);
    }

    [Fact]
    public async Task Qa_qc_dossier_rejects_mixed_duplicate_and_unknown_evidence()
    {
        var templateId = await SeedQaQcReferencesAsync();
        var request = QaQcRequest(templateId);
        request.Evidence = [new QaQcEvidenceRequest { ProjectDocumentId = 901, EvidenceType = QaQcEvidenceType.Sample }];
        request.EvidenceDocumentIds = [902];
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.CreateDossierAsync(ProjectId, request, BchUserId, default));

        request.EvidenceDocumentIds = [];
        request.Evidence.Add(new QaQcEvidenceRequest { ProjectDocumentId = 901, EvidenceType = QaQcEvidenceType.Sample });
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.CreateDossierAsync(ProjectId, request, BchUserId, default));

        request.Evidence.RemoveAt(1);
        request.Evidence[0].EvidenceType = (QaQcEvidenceType)999;
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.CreateDossierAsync(ProjectId, request, BchUserId, default));
        Assert.Empty(_db.QaQcDossiers);
    }

    [Fact]
    public async Task Preparation_get_recomputes_zero_permit_blocker_from_persisted_evidence()
    {
        await SeedPreparationWithoutPermitsAsync();

        var response = await _sut.GetPreparationAsync(ProjectId, default);

        Assert.NotNull(response);
        Assert.Contains("valid required permits", response.MissingConditions);
        Assert.DoesNotContain("published WBS baseline evidence", response.MissingConditions);
        Assert.Empty(response.BlockingPermits);
    }

    [Theory]
    [InlineData(PermitStatus.NotStarted, null, "NotIssued")]
    [InlineData(PermitStatus.Issued, -1, "Expired")]
    [InlineData(PermitStatus.Expired, null, "Expired")]
    [InlineData(PermitStatus.Issued, 0, null)]
    [InlineData(PermitStatus.Issued, null, null)]
    public async Task Only_required_permits_block_the_start(PermitStatus status, int? expiresInDays, string? reason)
    {
        await SeedPreparationWithoutPermitsAsync();
        await SeedPermitAsync("construction", required: true, status, expiresInDays);
        await SeedPermitAsync("completion", required: false, PermitStatus.NotStarted);

        var response = await _sut.GetPreparationAsync(ProjectId, default);

        Assert.Equal(reason is not null, response!.MissingConditions.Contains("valid required permits"));
        Assert.Equal(reason is null ? [] : new[] { ("construction", reason) },
            response.BlockingPermits.Select(x => (x.PermitTypeCode, x.Reason)));
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(30, false)]
    public async Task An_expired_permit_shows_a_date_only_once_it_has_passed(int expiresInDays, bool dated)
    {
        await SeedPreparationWithoutPermitsAsync();
        await SeedPermitAsync("construction", required: true, PermitStatus.Expired, expiresInDays);

        var response = await _sut.GetPreparationAsync(ProjectId, default);

        Assert.Equal(dated, Assert.Single(response!.BlockingPermits).ExpiresAt is not null);
    }

    [Fact]
    public async Task Without_a_required_permit_every_permit_must_be_valid()
    {
        await SeedPreparationWithoutPermitsAsync();
        await SeedPermitAsync("construction", required: false, PermitStatus.Issued);
        await SeedPermitAsync("completion", required: false, PermitStatus.NotStarted);

        var response = await _sut.GetPreparationAsync(ProjectId, default);

        Assert.Contains("valid required permits", response!.MissingConditions);
        Assert.Equal("completion", Assert.Single(response.BlockingPermits).PermitTypeCode);
    }

    [Fact]
    public async Task A_complete_project_starts_only_while_its_required_permit_is_valid()
    {
        var preparation = await SeedPreparationWithoutPermitsAsync();
        preparation.RowVersion = new byte[8];
        _db.CmScheduleBaselines.Add(new CmScheduleBaseline
        {
            OperationalProjectId = ProjectId,
            CrmRevisionId = _db.ProjectScheduleRevisions.Single().Id,
            Version = 1,
            Status = "Published",
            ItemsJson = "[]",
        });
        await SeedPermitAsync("construction", required: true, PermitStatus.Issued, 30);
        await SeedPermitAsync("completion", required: false, PermitStatus.NotStarted);
        var ready = await _sut.EvaluateReadinessAsync(
            ProjectId, CrmConcurrency.Encode(new byte[8]), CmUserId, default);
        Assert.Empty(ready.MissingConditions);
        var permit = _db.PermitChecklistItems.Single(x => x.IsRequired);
        permit.ExpiresAt = DateTime.UtcNow.Date.AddDays(-2);
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.StartAsync(ProjectId, ready.RowVersion, CmUserId, default));

        Assert.Equal("CONSTRUCTION_START_BLOCKED", error.Code);
        Assert.Equal(1, error.Values!["count"]);
        Assert.Equal(ConstructionPreparationStatus.ReadyToStart, _db.ConstructionPreparations.Single().Status);

        permit.ExpiresAt = DateTime.UtcNow.Date.AddDays(30);
        await _db.SaveChangesAsync();
        await _sut.StartAsync(ProjectId, ready.RowVersion, CmUserId, default);

        Assert.Equal(ConstructionPreparationStatus.InConstruction, _db.ConstructionPreparations.Single().Status);
    }

    [Theory]
    [InlineData(PermitExemptionStatus.Pending, true)]
    [InlineData(PermitExemptionStatus.Rejected, false)]
    [InlineData(PermitExemptionStatus.Revoked, false)]
    [InlineData(PermitExemptionStatus.Superseded, false)]
    public async Task Only_pending_exemptions_flag_a_blocker(PermitExemptionStatus status, bool pending)
    {
        await SeedPreparationWithoutPermitsAsync();
        await SeedPermitAsync("construction", true, PermitStatus.NotStarted);
        _db.PermitExemptions.Add(new PermitExemption
        {
            PermitChecklistItemId = _db.PermitChecklistItems.Single().Id,
            Status = status,
            Reason = "Không áp dụng",
            RequestedByUserId = BchUserId,
        });
        await _db.SaveChangesAsync();

        var response = await _sut.GetPreparationAsync(ProjectId, default);

        Assert.Contains("valid required permits", response!.MissingConditions);
        Assert.Equal(pending, Assert.Single(response.BlockingPermits).ExemptionPending);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task All_gated_permits_can_be_exempted_and_revoking_one_blocks_again(bool required)
    {
        var preparation = await SeedPreparationWithoutPermitsAsync();
        preparation.RowVersion = new byte[8];
        await SeedPermitAsync("construction", required, PermitStatus.NotStarted);
        await SeedPermitAsync("fire", required, PermitStatus.Issued, -1);
        foreach (var permit in _db.PermitChecklistItems.ToList())
            _db.PermitExemptions.Add(new PermitExemption
            {
                PermitChecklistItemId = permit.Id,
                Status = PermitExemptionStatus.Approved,
                Reason = "Không áp dụng",
                RequestedByUserId = BchUserId,
                DecidedByUserId = CmUserId,
                DecidedAt = DateTime.UtcNow,
            });
        await _db.SaveChangesAsync();

        var evaluated = await _sut.EvaluateReadinessAsync(ProjectId, CrmConcurrency.Encode(new byte[8]), CmUserId, default);

        Assert.Empty(evaluated.BlockingPermits);
        Assert.DoesNotContain("valid required permits", evaluated.MissingConditions);
        using var snapshot = JsonDocument.Parse(evaluated.ReadinessSnapshotJson!);
        var exemptions = snapshot.RootElement.GetProperty("exemptions");
        Assert.Equal(2, exemptions.GetArrayLength());
        Assert.All(exemptions.EnumerateArray(), x =>
        {
            Assert.Equal("Không áp dụng", x.GetProperty("Reason").GetString());
            Assert.Equal(BchUserId, x.GetProperty("RequestedByUserId").GetInt32());
            Assert.Equal(CmUserId, x.GetProperty("DecidedByUserId").GetInt32());
            Assert.True(x.GetProperty("RequestedAt").GetDateTime() <= x.GetProperty("DecidedAt").GetDateTime());
        });
        var revoked = _db.PermitExemptions.First();
        revoked.Status = PermitExemptionStatus.Revoked;
        await _db.SaveChangesAsync();
        var blocked = await _sut.GetPreparationAsync(ProjectId, default);
        Assert.Equal(revoked.PermitChecklistItemId, Assert.Single(blocked!.BlockingPermits).Id);
    }

    [Fact]
    public async Task Readiness_snapshot_records_permit_type_and_whether_it_was_required()
    {
        var preparation = await SeedPreparationWithoutPermitsAsync();
        preparation.RowVersion = new byte[8];
        await SeedPermitAsync("construction", required: true, PermitStatus.Issued);

        var response = await _sut.EvaluateReadinessAsync(ProjectId, CrmConcurrency.Encode(new byte[8]), CmUserId, default);

        Assert.Contains("\"PermitTypeCode\":\"construction\"", response.ReadinessSnapshotJson);
        Assert.Contains("\"IsRequired\":true", response.ReadinessSnapshotJson);
    }

    [Fact]
    public async Task Construction_already_started_lists_no_blocking_permit()
    {
        var preparation = await SeedPreparationWithoutPermitsAsync();
        preparation.Status = ConstructionPreparationStatus.InConstruction;
        await SeedPermitAsync("construction", required: true, PermitStatus.Issued, -1);

        var response = await _sut.GetPreparationAsync(ProjectId, default);

        Assert.Empty(response!.BlockingPermits);
        Assert.DoesNotContain("valid required permits", response.MissingConditions);
    }

    private async Task SeedPermitAsync(
        string type, bool required, PermitStatus status, int? expiresInDays = null)
    {
        var today = await DisplaySettings.TodayAsync(_db, default);
        _db.PermitChecklistItems.Add(new PermitChecklistItem
        {
            OperationalProjectId = ProjectId,
            PermitTypeCode = type,
            IsRequired = required,
            Status = status,
            ExpiresAt = expiresInDays is { } days
                ? today.AddDays(days).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
                : null,
        });
        await _db.SaveChangesAsync();
    }

    private async Task<ConstructionPreparation> SeedPreparationWithoutPermitsAsync()
    {
        var documents = Enumerable.Range(1, 10).Select(index => new ProjectDocument
        {
            Id = index,
            OperationalProjectId = ProjectId,
            Category = ProjectDocumentCategory.ConstructionAcceptance,
            LocalPath = $"/files/project-documents/readiness-{index}.pdf",
            OriginalFileName = $"readiness-{index}.pdf",
            Sha256 = new string('a', 64),
        }).ToList();
        _db.ProjectDocuments.AddRange(documents);
        _db.Contracts.Add(new Contract
        {
            Id = 601,
            OperationalProjectId = ProjectId,
            ContractNumber = "HD-READY-001",
            Direction = ContractDirection.Upstream,
            Type = ContractType.Construction,
            Status = ContractStatus.Signed,
            SignedDate = DateTime.UtcNow.Date,
        });
        _db.DesignProjects.Add(new DesignProject
        {
            Id = 701,
            OperationalProjectId = ProjectId,
            ProjectCode = "DP-READY-001",
            Name = "Readiness test project",
        });
        _db.IfcReleases.Add(new IfcRelease
        {
            Id = 801,
            DesignProjectId = 701,
            ReleaseNumber = "IFC-READY-001",
            Title = "Start package",
            Status = IfcReleaseStatus.Released,
        });
        _db.ConstructionPreparations.Add(new ConstructionPreparation
        {
            Id = 901,
            OperationalProjectId = ProjectId,
            WbsBaselineDocumentId = 1,
            ScheduleBaselineDocumentId = 2,
            SCurveBaselineDocumentId = 3,
            BchOrganizationDocumentId = 4,
            ResourcePlanDocumentId = 5,
            BudgetBaselineDocumentId = 6,
            SiteHandoverRequired = true,
            SiteHandoverDocumentId = 7,
            MethodStatementRequired = true,
            MethodStatementDocumentId = 8,
            HsePlanRequired = true,
            HsePlanDocumentId = 9,
            QualityPlanDocumentId = 10,
            CreatedByUserId = CmUserId,
            UpdatedByUserId = CmUserId,
        });
        await _db.SaveChangesAsync();
        return _db.ConstructionPreparations.Single();
    }

    [Theory]
    [InlineData(ProjectDocumentCategory.Handover)]
    [InlineData(ProjectDocumentCategory.ConstructionPreparation)]
    public async Task Preparation_evidence_may_come_from_another_construction_folder(ProjectDocumentCategory category)
    {
        _db.ProjectDocuments.AddRange(Enumerable.Range(1, 9).Select(index => new ProjectDocument
        {
            Id = index,
            OperationalProjectId = ProjectId,
            Category = index == 1 ? category : ProjectDocumentCategory.ConstructionAcceptance,
            LocalPath = $"/files/project-documents/readiness-{index}.pdf",
            OriginalFileName = $"readiness-{index}.pdf",
            Sha256 = new string('a', 64),
        }));
        _db.ConstructionPreparations.Add(new ConstructionPreparation
        {
            Id = 901,
            OperationalProjectId = ProjectId,
            WbsBaselineDocumentId = 1,
            ScheduleBaselineDocumentId = 2,
            SCurveBaselineDocumentId = 3,
            BchOrganizationDocumentId = 4,
            ResourcePlanDocumentId = 5,
            BudgetBaselineDocumentId = 6,
            CreatedByUserId = CmUserId,
            UpdatedByUserId = CmUserId,
        });
        await _db.SaveChangesAsync();

        var response = await _sut.GetPreparationAsync(ProjectId, default);

        Assert.NotNull(response);
        Assert.DoesNotContain("published WBS baseline evidence", response.MissingConditions);
    }

    [Fact]
    public async Task Qs_reversal_must_exactly_mirror_active_approved_predecessor()
    {
        await SeedDownstreamContractAsync();
        var predecessor = ApprovedQsBatch();
        _db.ConstructionQsBatches.Add(predecessor);
        await _db.SaveChangesAsync();

        var request = QsRequest();
        request.ReversesBatchId = predecessor.Id;
        request.CertifiedAmount = 900m;
        request.Lines[0].Quantity = 9m;

        var action = () => _sut.CreateQsAsync(ProjectId, request, BchUserId, default);

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(action);
        Assert.Contains("phản chiếu chính xác", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Qs_predecessor_allows_only_one_active_successor()
    {
        await SeedDownstreamContractAsync();
        var predecessor = ApprovedQsBatch();
        _db.ConstructionQsBatches.Add(predecessor);
        await _db.SaveChangesAsync();
        _db.ConstructionQsBatches.Add(new ConstructionQsBatch
        {
            OperationalProjectId = ProjectId,
            Code = "QS-0041-0002",
            Direction = ConstructionQsDirection.Downstream,
            Status = ConstructionReviewStatus.PendingCmReview,
            ContractId = 501,
            WbsCode = "1.2.1",
            PeriodFrom = DateTime.UtcNow.Date,
            PeriodTo = DateTime.UtcNow.Date,
            CertifiedAmount = 1000m,
            Description = "First correction",
            CreatedByUserId = BchUserId,
            SupersedesBatchId = predecessor.Id,
            AdjustmentKind = ConstructionQsAdjustmentKind.SupersedingCorrection,
            IsActiveLineage = true,
        });
        await _db.SaveChangesAsync();
        var request = QsRequest();
        request.SupersedesBatchId = predecessor.Id;

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(
            () => _sut.CreateQsAsync(ProjectId, request, BchUserId, default));

        Assert.Contains("lô kế nhiệm đang hiệu lực", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Qs_draft_correction_can_be_edited_before_approval()
    {
        await SeedDownstreamContractAsync();
        var predecessor = ApprovedQsBatch();
        _db.ConstructionQsBatches.Add(predecessor);
        await _db.SaveChangesAsync();
        var createRequest = QsRequest();
        createRequest.SupersedesBatchId = predecessor.Id;

        var created = await _sut.CreateQsAsync(ProjectId, createRequest, BchUserId, default);
        var updateRequest = QsRequest();
        updateRequest.SupersedesBatchId = predecessor.Id;
        updateRequest.Description = "Corrected draft quantities";

        var updated = await _sut.UpdateQsAsync(
            ProjectId,
            created.Id,
            updateRequest,
            created.RowVersion,
            BchUserId,
            default);

        Assert.NotNull(updated);
        Assert.Equal("Corrected draft quantities", updated.Description);
        Assert.Equal(ConstructionQsAdjustmentKind.SupersedingCorrection, updated.AdjustmentKind);
        Assert.Equal(ConstructionQsRecordState.Active, updated.RecordState);
        Assert.False((await _db.ConstructionQsBatches.FindAsync(created.Id))!.IsActiveLineage);
    }

    [Fact]
    public async Task Qs_reference_data_is_project_scoped_and_filters_approved_records()
    {
        await SeedDownstreamContractAsync();
        _db.ContractAppendices.AddRange(
            new ContractAppendix { ContractId = 501, VoNumber = 1, Title = "Approved VO", Reason = "Scope", Status = ContractAppendixStatus.Approved },
            new ContractAppendix { ContractId = 501, VoNumber = 2, Title = "Draft VO", Reason = "Draft", Status = ContractAppendixStatus.Draft });
        _db.ProjectBoqRevisions.AddRange(
            new ProjectBoqRevision { OperationalProjectId = ProjectId, RevisionNumber = 1, Status = ProjectBoqRevisionStatus.Approved, PreparedByUserId = CmUserId },
            new ProjectBoqRevision { OperationalProjectId = ProjectId, RevisionNumber = 2, Status = ProjectBoqRevisionStatus.Draft, PreparedByUserId = CmUserId },
            new ProjectBoqRevision { OperationalProjectId = 999, RevisionNumber = 1, Status = ProjectBoqRevisionStatus.Approved, PreparedByUserId = CmUserId });
        await _db.SaveChangesAsync();

        var result = await _sut.GetQsReferencesAsync(ProjectId, default);

        var contract = Assert.Single(result.Contracts);
        Assert.Equal(501, contract.Id);
        Assert.Single(contract.ApprovedAppendices);
        Assert.Single(result.ApprovedBoqRevisions);
        Assert.Equal(ProjectId, (await _db.ProjectBoqRevisions.FindAsync(result.ApprovedBoqRevisions[0].Id))!.OperationalProjectId);
    }

    [Fact]
    public async Task Qs_rejects_unapproved_contract_appendix_from_direct_api_request()
    {
        await SeedDownstreamContractAsync();
        var appendix = new ContractAppendix
        {
            ContractId = 501,
            VoNumber = 2,
            Title = "Unapproved scope change",
            Reason = "Awaiting CM decision",
            Status = ContractAppendixStatus.Draft,
        };
        _db.ContractAppendices.Add(appendix);
        await _db.SaveChangesAsync();
        var request = QsRequest();
        request.ContractAppendixId = appendix.Id;

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(
            () => _sut.CreateQsAsync(ProjectId, request, BchUserId, default));

        Assert.Contains("VO/phụ lục phải được duyệt", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_db.ConstructionQsBatches);
    }

    [Fact]
    public async Task Material_resource_with_a_boq_line_without_unit_cannot_be_sent()
    {
        var lineId = await SeedMaterialReferencesAsync(100m);
        var created = await _sut.CreateResourceAsync(ProjectId, MaterialRequest(lineId, 40m), BchUserId, default);
        var line = await _db.ProjectBoqLines.FindAsync(lineId);
        line!.Unit = "";
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ProcurementOperationException>(() =>
            _sut.SubmitResourceForSiteCheckAsync(
                ProjectId, created.Id, new() { RowVersion = created.RowVersion }, BchUserId, default));

        Assert.Equal("BOQ_LINE_UNIT_MISSING", error.Code);
    }

    [Fact]
    public async Task Material_resource_requires_handoff_assignees_before_submit()
    {
        var request = EquipmentRequest();
        request.Type = ConstructionResourceType.Material;
        request.Lines[0].ProjectBoqLineId = 77;

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(
            () => _sut.CreateResourceAsync(ProjectId, request, BchUserId, default));

        Assert.Contains("người phụ trách tại công trường", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_db.ConstructionResourceRequests);
    }

    [Fact]
    public async Task Resource_reference_data_returns_project_users_and_current_boq_allowance()
    {
        await SeedMaterialReferencesAsync(1000m);

        var result = await _sut.GetResourceReferencesAsync(ProjectId, default);

        var line = Assert.Single(result.BoqLines);
        Assert.Equal(1000m, line.RemainingQuantity);
        Assert.Contains(result.SiteUsers, user => user.UserId == BchUserId);
        Assert.Equal(ProcurementUserId, Assert.Single(result.ProcurementUsers).UserId);
    }

    [Theory]
    [InlineData(84.99, BoqUsageLevel.Normal)]
    [InlineData(85, BoqUsageLevel.Yellow)]
    [InlineData(94.99, BoqUsageLevel.Yellow)]
    [InlineData(95, BoqUsageLevel.Orange)]
    [InlineData(99.99, BoqUsageLevel.Orange)]
    [InlineData(100, BoqUsageLevel.Orange)]
    [InlineData(100.01, BoqUsageLevel.Red)]
    [InlineData(120, BoqUsageLevel.Red)]
    public void Boq_usage_level_follows_85_95_100_thresholds(decimal used, BoqUsageLevel expected) =>
        Assert.Equal(expected, BoqLimitRules.Classify(100m, used));

    [Fact]
    public async Task Material_resource_request_up_to_boq_limit_is_saved_and_marked_orange()
    {
        var lineId = await SeedMaterialReferencesAsync(100m);
        SeedMaterialRequest(lineId, 60m);

        await _sut.CreateResourceAsync(ProjectId, MaterialRequest(lineId, 40m), BchUserId, default);

        var row = Assert.Single(await _sut.ListResourcesAsync(ProjectId, default));
        Assert.Equal(BoqUsageLevel.Orange, row.BoqUsageLevel);
    }

    [Fact]
    public async Task An_archived_material_request_shows_no_live_BOQ_level()
    {
        var lineId = await SeedMaterialReferencesAsync(100m);
        var draft = await _sut.CreateResourceAsync(ProjectId, MaterialRequest(lineId, 40m), BchUserId, default);
        (await _db.ConstructionResourceRequests.SingleAsync(x => x.Id == draft.Id)).ArchivedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var rows = await _sut.ListResourcesAsync(ProjectId, default, page: new ConstructionProjectPage { Archived = true, Number = 1 });

        Assert.Null(Assert.Single(rows).BoqUsageLevel);
    }

    [Fact]
    public async Task Material_resource_request_beyond_remaining_boq_is_saved_with_the_excess_shown()
    {
        var lineId = await SeedMaterialReferencesAsync(100m);
        SeedMaterialRequest(lineId, 60m);

        var draft = await _sut.CreateResourceAsync(ProjectId, MaterialRequest(lineId, 40.5m), BchUserId, default);

        var excess = Assert.Single((await _sut.GetResourceBoqExcessAsync(ProjectId, draft.Id, BchUserId, default))!);
        Assert.Equal((40m, 0.5m), (excess.Sent, excess.Waiting));
        // The older CM review flow does not split: it still refuses the whole request.
        var error = await Assert.ThrowsAsync<ConstructionOperationException>(
            () => _sut.SubmitResourceAsync(ProjectId, draft.Id, draft.RowVersion, BchUserId, default));
        Assert.Contains("vượt hạn mức BOQ", error.Message);
    }

    [Fact]
    public async Task Submit_rechecks_boq_limit_after_other_requests_were_approved()
    {
        var lineId = await SeedMaterialReferencesAsync(100m);
        var created = await _sut.CreateResourceAsync(ProjectId, MaterialRequest(lineId, 95m), BchUserId, default);
        Assert.Equal(BoqUsageLevel.Orange, Assert.Single(await _sut.ListResourcesAsync(ProjectId, default)).BoqUsageLevel);
        SeedMaterialRequest(lineId, 10m);
        Assert.Equal(BoqUsageLevel.Red, Assert.Single(await _sut.ListResourcesAsync(ProjectId, default)).BoqUsageLevel);

        await Assert.ThrowsAsync<ConstructionOperationException>(
            () => _sut.SubmitResourceAsync(ProjectId, created.Id, created.RowVersion, BchUserId, default));

        Assert.Equal(ConstructionReviewStatus.Draft, _db.ConstructionResourceRequests.Single().Status);
    }

    [Fact]
    public async Task Pending_requests_count_against_the_boq_line_once()
    {
        var lineId = await SeedMaterialReferencesAsync(100m);
        var first = await _sut.CreateResourceAsync(ProjectId, MaterialRequest(lineId, 60m), BchUserId, default);
        await _sut.SubmitResourceAsync(ProjectId, first.Id, first.RowVersion, BchUserId, default);

        // NICON answer 9: the pending 60 counts, so 41 more would pass 100%.
        var over = await _sut.CreateResourceAsync(ProjectId, MaterialRequest(lineId, 41m), BchUserId, default);
        await Assert.ThrowsAsync<ConstructionOperationException>(
            () => _sut.SubmitResourceAsync(ProjectId, over.Id, over.RowVersion, BchUserId, default));
        await _sut.CreateResourceAsync(ProjectId, MaterialRequest(lineId, 30m), BchUserId, default);

        var levels = (await _sut.ListResourcesAsync(ProjectId, default)).ToDictionary(x => x.Lines.Single().Quantity, x => x.BoqUsageLevel);
        Assert.Equal(BoqUsageLevel.Normal, levels[60m]); // its own 60, not 120
        Assert.Equal(BoqUsageLevel.Yellow, levels[30m]); // 60 pending + 30 draft = 90%
    }

    [Theory]
    [InlineData(MaterialRequestStatus.Approved, BoqUsageLevel.Orange)]
    [InlineData(MaterialRequestStatus.Rejected, BoqUsageLevel.Normal)]
    [InlineData(MaterialRequestStatus.Cancelled, BoqUsageLevel.Normal)]
    public async Task Pending_site_request_tracks_direct_mr_status_once(MaterialRequestStatus next, BoqUsageLevel expected)
    {
        var lineId = await SeedMaterialReferencesAsync(100m);
        SeedMaterialRequest(lineId, 60m, MaterialRequestStatus.Submitted);
        var site = await _sut.CreateResourceAsync(ProjectId, MaterialRequest(lineId, 40m), BchUserId, default);
        await _sut.SubmitResourceAsync(ProjectId, site.Id, site.RowVersion, BchUserId, default);
        // Retry the same submission after a lost response.
        await _sut.SubmitResourceAsync(ProjectId, site.Id, site.RowVersion, BchUserId, default);

        // The direct MR and pending site request together use exactly 100%.
        Assert.Equal(BoqUsageLevel.Orange, Assert.Single(await _sut.ListResourcesAsync(ProjectId, default)).BoqUsageLevel);
        var over = await _sut.CreateResourceAsync(ProjectId, MaterialRequest(lineId, 1m), BchUserId, default);
        await Assert.ThrowsAsync<ConstructionOperationException>(
            () => _sut.SubmitResourceAsync(ProjectId, over.Id, over.RowVersion, BchUserId, default));

        _db.MaterialRequests.Single().Status = next;
        await _db.SaveChangesAsync();
        Assert.Equal(expected,
            (await _sut.ListResourcesAsync(ProjectId, default)).Single(x => x.Id == site.Id).BoqUsageLevel);
    }

    [Fact]
    public async Task Material_unit_must_match_boq_on_create_update_and_submit()
    {
        var lineId = await SeedMaterialReferencesAsync(100m);
        var request = MaterialRequest(lineId, 10m);
        request.Lines[0].Unit = "m2";
        await Assert.ThrowsAsync<ConstructionOperationException>(
            () => _sut.CreateResourceAsync(ProjectId, request, BchUserId, default));
        Assert.Empty(_db.ConstructionResourceRequests);

        var created = await _sut.CreateResourceAsync(ProjectId, MaterialRequest(lineId, 10m), BchUserId, default);
        request.RowVersion = created.RowVersion;
        await Assert.ThrowsAsync<ConstructionOperationException>(
            () => _sut.UpdateResourceAsync(ProjectId, created.Id, request, BchUserId, default));
        var draft = Assert.Single(_db.ConstructionResourceRequests);
        Assert.Equal("kg", draft.Lines.Single().Unit);

        // A draft saved by an older client must be corrected before submission.
        draft.Lines.Single().Unit = "m2";
        await _db.SaveChangesAsync();
        await Assert.ThrowsAsync<ConstructionOperationException>(
            () => _sut.SubmitResourceAsync(ProjectId, created.Id, created.RowVersion, BchUserId, default));
        Assert.Equal(ConstructionReviewStatus.Draft, draft.Status);
    }

    [Theory]
    [InlineData(24.99, BoqUsageLevel.Normal)]
    [InlineData(25, BoqUsageLevel.Yellow)]
    [InlineData(35, BoqUsageLevel.Orange)]
    [InlineData(40, BoqUsageLevel.Orange)]
    [InlineData(40.01, BoqUsageLevel.Red)]
    public async Task Mr_picker_counts_pending_site_and_direct_requests_without_reducing_approved_balance(
        decimal submitted, BoqUsageLevel expected)
    {
        var id = await SeedMaterialReferencesAsync(100m);
        SeedMaterialRequest(id, 50m);
        var site = await _sut.CreateResourceAsync(ProjectId, MaterialRequest(id, 10m), BchUserId, default);
        await _sut.SubmitResourceAsync(ProjectId, site.Id, site.RowVersion, BchUserId, default);
        await _sut.SubmitResourceAsync(ProjectId, site.Id, site.RowVersion, BchUserId, default);
        SeedMaterialRequest(id, submitted, MaterialRequestStatus.Submitted);
        SeedMaterialRequest(id, 60m, MaterialRequestStatus.Rejected);
        SeedMaterialRequest(id, 70m, MaterialRequestStatus.Cancelled);
        SeedMaterialRequest(id, 80m, MaterialRequestStatus.Draft);

        var procurement = new ProcurementService(_db, Mock.Of<INotificationService>(), Mock.Of<IMaterialAlertService>(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ProcurementService>.Instance, Mock.Of<IPermissionService>());
        // Filtering the MR list must not filter the commitments used by the picker.
        var list = await procurement.ListMaterialRequestsAsync(ProjectId,
            new MaterialRequestListParams { Status = MaterialRequestStatus.Fulfilled });
        var option = Assert.Single(list.CurrentApprovedBoq!.Lines);
        Assert.Equal(expected, option.BoqUsageLevel);
        Assert.Equal(50m, option.RemainingQuantity);
        var saved = await procurement.ListMaterialRequestsAsync(ProjectId,
            new MaterialRequestListParams { Status = MaterialRequestStatus.Approved });
        var line = Assert.Single(Assert.Single(saved.Items).Lines);
        Assert.Equal(expected, line.BoqUsageLevel);
        Assert.Equal(50m, line.BoqRemainingQuantity);
    }

    private const int ProcurementUserId = 303;

    private async Task<int> SeedMaterialReferencesAsync(decimal approvedQuantity)
    {
        var pmRole = new NihomeBackend.Models.Rbac.Role { Code = "PM", Name = "Project Manager" };
        var procurementRole = new NihomeBackend.Models.Rbac.Role { Code = "PROCUREMENT", Name = "Procurement" };
        _db.Roles.AddRange(pmRole, procurementRole);
        _db.Grant(procurementRole, null, "proc.purchasing.be-buyer");
        var siteUser = new ApplicationUser
        {
            Id = BchUserId,
            PhoneNumber = "0900000101",
            Email = "site@nicon.test",
            PasswordHash = "test",
            FullName = "NICON Site Engineer",
            RoleEntity = pmRole,
        };
        var procurementUser = new ApplicationUser
        {
            Id = ProcurementUserId,
            PhoneNumber = "0900000303",
            Email = "procurement@nicon.test",
            PasswordHash = "test",
            FullName = "NICON Procurement Owner",
            RoleEntity = procurementRole,
        };
        _db.Users.AddRange(siteUser, procurementUser);
        _db.OperationalProjects.Add(new OperationalProject
        {
            Id = ProjectId,
            Code = "NICON-M4-041",
            Name = "NICON Riverside Office",
            ProjectManagerUserId = BchUserId,
        });
        _db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = ProjectId,
            UserId = procurementUser.Id,
            Position = "Procurement",
            StartedAt = DateTime.UtcNow.Date,
            CreatedByUserId = CmUserId,
            UpdatedByUserId = CmUserId,
        });
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = ProjectId,
            RevisionNumber = 2,
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = DateTime.UtcNow,
            PreparedByUserId = CmUserId,
            Lines =
            [
                new ProjectBoqLine
                {
                    ItemCode = "MAT-STEEL-01",
                    Description = "Reinforcement steel",
                    Unit = "kg",
                    ApprovedQuantity = approvedQuantity,
                    SortOrder = 0,
                },
            ],
        };
        _db.ProjectBoqRevisions.Add(revision);
        await _db.SaveChangesAsync();
        return revision.Lines[0].Id;
    }

    private void SeedMaterialRequest(int boqLineId, decimal quantity, MaterialRequestStatus status = MaterialRequestStatus.Approved)
    {
        _db.MaterialRequests.Add(new MaterialRequest
        {
            OperationalProjectId = ProjectId,
            Code = $"MR-{quantity}",
            Status = status,
            SiteRequesterUserId = BchUserId,
            ResponsibleSiteUserId = BchUserId,
            AssignedProcurementUserId = ProcurementUserId,
            Lines = [new MaterialRequestLine { ProjectBoqLineId = boqLineId, RequestedQuantity = quantity }],
        });
        _db.SaveChanges();
    }

    [Theory]
    [InlineData(50, 50, 300, 2000, true)]
    [InlineData(51, 50, 300, 2000, false)]
    [InlineData(1, 51, 300, 2000, false)]
    [InlineData(1, 50, 301, 2000, false)]
    [InlineData(1, 50, 300, 2001, false)]
    public async Task Material_draft_validates_line_count_and_field_lengths(
        int count, int unitLength, int locationLength, int noteLength, bool valid)
    {
        var request = MaterialRequest(await SeedMaterialReferencesAsync(100m), 1m);
        request.Lines = Enumerable.Range(0, count).Select(index => new ConstructionResourceLineRequest
        {
            Quantity = 1m,
            Unit = new string('u', unitLength),
            Location = new string('l', locationLength),
            Note = new string('n', noteLength),
            SortOrder = index,
        }).ToList();

        if (valid)
        {
            var created = await _sut.CreateResourceAsync(ProjectId, request, BchUserId, default);
            Assert.Equal(count, created.Lines.Count);
            Assert.Equal(Enumerable.Range(0, count), created.Lines.Select(x => x.SortOrder));
        }
        else
        {
            var error = await Assert.ThrowsAsync<ConstructionOperationException>(
                () => _sut.CreateResourceAsync(ProjectId, request, BchUserId, default));
            Assert.Equal("construction.resource.invalidLines", error.Message);
            Assert.Empty(_db.ConstructionResourceRequests);
        }
    }

    [Fact]
    public async Task Material_draft_rejects_the_same_boq_line_twice()
    {
        var boqId = await SeedMaterialReferencesAsync(100m);
        var request = MaterialRequest(boqId, 2m);
        request.Lines.Add(new ConstructionResourceLineRequest { ProjectBoqLineId = boqId, Quantity = 1m, Unit = "kg" });

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(
            () => _sut.CreateResourceAsync(ProjectId, request, BchUserId, default));

        Assert.Equal("construction.resource.duplicateBoq", error.Message);
        Assert.Empty(_db.ConstructionResourceRequests);
    }

    private static UpsertConstructionResourceRequest MaterialRequest(int boqLineId, decimal quantity) => new()
    {
        Lines = [new ConstructionResourceLineRequest { ProjectBoqLineId = boqLineId, Quantity = quantity, Unit = "kg" }],
        Type = ConstructionResourceType.Material,
        ProjectScheduleNodeId = WbsNodeId,
        WbsCode = "1.2.1",
        NeedByDate = DateTime.UtcNow.AddDays(7),
        Reason = "Reinforcement steel for the foundation pour.",
        ResponsibleSiteUserId = BchUserId,
        AssignedProcurementUserId = ProcurementUserId,
    };

    private static UpsertConstructionResourceRequest EquipmentRequest() => new()
    {
        Lines = [new ConstructionResourceLineRequest { Quantity = 2, Unit = "machine" }],
        Type = ConstructionResourceType.Equipment,
        ProjectScheduleNodeId = WbsNodeId,
        WbsCode = "1.2.1",
        NeedByDate = DateTime.UtcNow.AddDays(7),
        Reason = "Two excavators are required for the approved earthwork sequence.",
    };

    [Fact]
    public async Task Qa_qc_new_dossier_must_use_the_latest_published_template_version()
    {
        var oldId = await SeedQaQcReferencesAsync();
        var pinned = await _sut.CreateDossierAsync(ProjectId, QaQcRequest(oldId), BchUserId, default);
        var old = await _db.QaQcTemplates.SingleAsync(x => x.Id == oldId);
        var next = new QaQcTemplate
        {
            Code = old.Code,
            Version = old.Version + 1,
            NameVi = old.NameVi,
            Name = old.Name,
            NameZh = old.NameZh,
            NameJa = old.NameJa,
            SchemaJson = old.SchemaJson,
        };
        _db.QaQcTemplates.Add(next);
        await _db.SaveChangesAsync();
        await _sut.CreateDossierAsync(ProjectId, QaQcRequest(oldId), BchUserId, default);

        next.IsPublished = true;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.CreateDossierAsync(ProjectId, QaQcRequest(oldId), BchUserId, default));
        Assert.Contains($"phiên bản {next.Version}", error.Message);
        await _sut.CreateDossierAsync(ProjectId, QaQcRequest(next.Id), BchUserId, default);
        var updated = await _sut.UpdateDossierAsync(
            ProjectId, pinned.Id, QaQcRequest(oldId), pinned.RowVersion, BchUserId, default);
        Assert.Equal(old.Version, updated!.TemplateVersion);

        // Moving a dossier to another template still requires the version in force.
        var moved = await _sut.CreateDossierAsync(ProjectId, QaQcRequest(next.Id), BchUserId, default);
        await Assert.ThrowsAsync<ConstructionOperationException>(() => _sut.UpdateDossierAsync(
            ProjectId, moved.Id, QaQcRequest(oldId), moved.RowVersion, BchUserId, default));
    }

    private async Task<int> SeedQaQcReferencesAsync()
    {
        var template = new QaQcTemplate
        {
            Code = "ISO-QA-01",
            Version = 1,
            NameVi = "Hồ sơ chất lượng vật liệu",
            Name = "Material quality dossier",
            NameZh = "材料质量档案",
            NameJa = "材料品質記録",
            SchemaJson = """{"schemaVersion":1,"items":[{"code":"C1","title":"Chất lượng vật liệu","acceptanceCriteria":"Đúng hồ sơ được duyệt"}]}""",
            IsPublished = true,
            CreatedByUserId = CmUserId,
        };
        _db.QaQcTemplates.Add(template);
        _db.DesignProjects.Add(new DesignProject
        {
            Id = 701,
            OperationalProjectId = ProjectId,
            ProjectCode = "DP-QA-041",
            Name = "NICON quality control test project",
        });
        _db.IfcReleases.Add(new IfcRelease
        {
            Id = 801,
            DesignProjectId = 701,
            ReleaseNumber = "IFC-QA-041",
            Title = "Foundation works",
            Status = IfcReleaseStatus.Released,
        });
        _db.ProjectDocuments.AddRange(Enumerable.Range(901, 3).Select(id => new ProjectDocument
        {
            Id = id,
            OperationalProjectId = ProjectId,
            Category = ProjectDocumentCategory.ConstructionAcceptance,
            LocalPath = $"/files/project-documents/quality-{id}.pdf",
            OriginalFileName = $"quality-{id}.pdf",
            Sha256 = new string('a', 64),
        }));
        await _db.SaveChangesAsync();
        return template.Id;
    }

    [Fact]
    public async Task CreateResource_AfterAnEarlierOneIsDeleted_GetsANewCode()
    {
        var first = await _sut.CreateResourceAsync(ProjectId, EquipmentRequest(), BchUserId, default);
        var second = await _sut.CreateResourceAsync(ProjectId, EquipmentRequest(), BchUserId, default);
        _db.ConstructionResourceRequests.Remove(_db.ConstructionResourceRequests.Single(x => x.Id == first.Id));
        await _db.SaveChangesAsync();

        var third = await _sut.CreateResourceAsync(ProjectId, EquipmentRequest(), BchUserId, default);

        Assert.NotEqual(second.Code, third.Code);
    }

    private static CreateQaQcDossierRequest QaQcRequest(int templateId) => new()
    {
        TemplateId = templateId,
        ProjectScheduleNodeId = WbsNodeId,
        WbsCode = "1.2.1",
        Title = "Kiểm tra chất lượng bê tông móng",
        IfcReleaseId = 801,
        ChecklistResultsJson = """[{"code":"C1","result":"Pending","note":""}]""",
    };

    [Fact]
    public async Task Qs_upstream_bills_only_the_contract_BOQ_quantity_and_keeps_the_excess_waiting_for_a_VO()
    {
        await SeedUpstreamBoqAsync();

        var batch = await _sut.CreateQsAsync(ProjectId, UpstreamQsRequest(600m), BchUserId, default);

        var line = Assert.Single(batch.Lines);
        Assert.Equal(500m, line.Quantity);
        Assert.Equal(100m, line.PendingVoQuantity);
        Assert.Equal(500m * 10m, batch.CertifiedAmount);
        Assert.True(batch.BoqCheckAvailable);
    }

    [Fact]
    public async Task Qs_upstream_opens_VO_quantity_only_after_the_client_confirms_it()
    {
        await SeedUpstreamBoqAsync();
        var order = new VariationOrder
        {
            OperationalProjectId = ProjectId,
            ContractId = 502,
            Status = VariationOrderStatus.Approved,
            ApprovedAt = DateTime.UtcNow,
            Lines = [new VariationOrderLine { ItemCode = "STEEL", Unit = "tấn", QuantityDelta = 100m }],
        };
        _db.VariationOrders.Add(order);
        await _db.SaveChangesAsync();
        var draft = await _sut.CreateQsAsync(ProjectId, UpstreamQsRequest(600m), BchUserId, default);
        Assert.Equal(100m, draft.Lines[0].PendingVoQuantity);

        order.ClientConfirmedOn = DateOnly.FromDateTime(DateTime.UtcNow);
        await _db.SaveChangesAsync();
        var saved = await _sut.UpdateQsAsync(ProjectId, draft.Id, UpstreamQsRequest(600m), draft.RowVersion, BchUserId, default);

        Assert.Equal(600m, saved!.Lines[0].Quantity);
        Assert.Equal(0m, saved.Lines[0].PendingVoQuantity);
    }

    [Fact]
    public async Task Qs_upstream_submit_rechecks_the_quantity_left_and_refuses_a_batch_with_nothing_to_bill()
    {
        await SeedQsApprovalAsync();
        await SeedUpstreamBoqAsync();
        var first = await _sut.CreateQsAsync(ProjectId, UpstreamQsRequest(500m), BchUserId, default);
        var second = await _sut.CreateQsAsync(ProjectId, UpstreamQsRequest(500m), BchUserId, default);
        await _sut.SubmitQsAsync(ProjectId, first.Id, QsSubmission(first), BchUserId, default);

        var over = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.SubmitQsAsync(ProjectId, second.Id, QsSubmission(second), BchUserId, default));
        Assert.Equal("QS_OVER_BOQ", over.Code);

        var empty = await _sut.CreateQsAsync(ProjectId, UpstreamQsRequest(1m), BchUserId, default);
        Assert.Equal(0m, empty.CertifiedAmount);
        var nothing = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.SubmitQsAsync(ProjectId, empty.Id, QsSubmission(empty), BchUserId, default));
        Assert.Equal("QS_ALL_PENDING_VO", nothing.Code);
    }

    [Fact]
    public async Task Qs_upstream_refuses_a_unit_that_differs_from_the_BOQ_and_names_the_expected_one()
    {
        await SeedUpstreamBoqAsync();
        var request = UpstreamQsRequest(10m);
        request.Lines[0].Unit = "kg";

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.CreateQsAsync(ProjectId, request, BchUserId, default));

        Assert.Equal("QS_UNIT_MISMATCH", error.Code);
        Assert.Equal("tấn", error.Values!["expected"]);
    }

    [Fact]
    public async Task Qs_upstream_keeps_the_BOQ_in_force_when_the_first_batch_was_sent()
    {
        await SeedQsApprovalAsync();
        await SeedUpstreamBoqAsync();
        var first = await _sut.CreateQsAsync(ProjectId, UpstreamQsRequest(100m), BchUserId, default);
        await _sut.SubmitQsAsync(ProjectId, first.Id, QsSubmission(first), BchUserId, default);
        _db.ProjectBoqRevisions.Add(SteelBoq(2, 900m, DateTime.UtcNow.AddMinutes(1)));
        await _db.SaveChangesAsync();

        var next = await _sut.CreateQsAsync(ProjectId, UpstreamQsRequest(600m), BchUserId, default);

        Assert.Equal(400m, next.Lines[0].Quantity);
    }

    [Fact]
    public async Task Qs_reversal_mirrors_only_the_billed_lines()
    {
        await SeedDownstreamContractAsync();
        var predecessor = ApprovedQsBatch();
        predecessor.Lines.Add(new ConstructionQsBatchLine { ItemCode = "QS-02", Description = "Waiting", Unit = "m2", PendingVoQuantity = 5m });
        _db.ConstructionQsBatches.Add(predecessor);
        await _db.SaveChangesAsync();
        var request = QsRequest();
        request.ReversesBatchId = predecessor.Id;

        var reversal = await _sut.CreateQsAsync(ProjectId, request, BchUserId, default);

        Assert.Single(reversal.Lines);
    }

    [Fact]
    public async Task Qs_upstream_counts_a_batch_and_its_pending_replacement_only_once()
    {
        await SeedUpstreamBoqAsync();
        var approved = await _sut.CreateQsAsync(ProjectId, UpstreamQsRequest(200m), BchUserId, default);
        var replacement = await _sut.CreateQsAsync(ProjectId, UpstreamQsRequest(200m), BchUserId, default);
        (await _db.ConstructionQsBatches.SingleAsync(x => x.Id == approved.Id)).Status = ConstructionReviewStatus.CmApproved;
        var pending = await _db.ConstructionQsBatches.SingleAsync(x => x.Id == replacement.Id);
        pending.Status = ConstructionReviewStatus.PendingCmReview;
        pending.SupersedesBatchId = approved.Id;
        await _db.SaveChangesAsync();

        var left = await QsBoqAllowance.LoadAsync(_db, ProjectId, 502, [], default);

        Assert.Equal(300m, left!["STEEL"].Remaining);
    }

    [Fact]
    public async Task Qs_upstream_never_opens_quantity_for_a_VO_that_keeps_the_contract_price()
    {
        await SeedUpstreamBoqAsync();
        var order = await AddSteelVariationAsync(100m);
        order.ChangesContractPrice = false;
        order.ClientConfirmedOn = DateOnly.FromDateTime(DateTime.UtcNow);
        await _db.SaveChangesAsync();

        var draft = await _sut.CreateQsAsync(ProjectId, UpstreamQsRequest(600m), BchUserId, default);

        Assert.Equal(100m, draft.Lines[0].PendingVoQuantity);
    }

    [Fact]
    public async Task Qs_upstream_CM_approval_is_refused_after_the_VO_confirmation_is_withdrawn()
    {
        await SeedQsApprovalAsync();
        await SeedUpstreamBoqAsync();
        var order = await AddSteelVariationAsync(100m);
        order.ClientConfirmedOn = DateOnly.FromDateTime(DateTime.UtcNow);
        await _db.SaveChangesAsync();
        var draft = await _sut.CreateQsAsync(ProjectId, UpstreamQsRequest(600m), BchUserId, default);
        var sent = await _sut.SubmitQsAsync(ProjectId, draft.Id, QsSubmission(draft), BchUserId, default);
        order.ClientConfirmedOn = null;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(() => _sut.DecideQsAsync(
            ProjectId, draft.Id,
            new CmDecisionRequest { Approved = true, Reason = "Đạt", RowVersion = sent!.RowVersion },
            CmUserId, default));

        Assert.Equal("QS_OVER_BOQ", error.Code);
    }

    [Fact]
    public async Task Qs_upstream_keeps_contracts_with_their_own_BOQ_apart()
    {
        await SeedQsApprovalAsync();
        await SeedUpstreamBoqAsync();
        await SeedSecondSaleContractBoqAsync();
        var billed = await _sut.CreateQsAsync(ProjectId, UpstreamQsRequest(500m), BchUserId, default);
        await _sut.SubmitQsAsync(ProjectId, billed.Id, QsSubmission(billed), BchUserId, default);
        var order = await AddSteelVariationAsync(100m);
        order.ClientConfirmedOn = DateOnly.FromDateTime(DateTime.UtcNow);
        await _db.SaveChangesAsync();

        var left = await QsBoqAllowance.LoadAsync(_db, ProjectId, 503, [], default);

        Assert.Equal(300m, left!["STEEL"].Remaining);
    }

    [Fact]
    public async Task Qs_upstream_still_counts_what_a_cancelled_contract_billed_when_its_BOQ_moves_on()
    {
        await SeedQsApprovalAsync();
        await SeedUpstreamBoqAsync();
        var billed = await _sut.CreateQsAsync(ProjectId, UpstreamQsRequest(500m), BchUserId, default);
        await _sut.SubmitQsAsync(ProjectId, billed.Id, QsSubmission(billed), BchUserId, default);
        (await _db.ProjectBoqRevisions.SingleAsync()).UpstreamContractId = 503;
        await _db.SaveChangesAsync();

        var left = await QsBoqAllowance.LoadAsync(_db, ProjectId, 503, [], default);

        Assert.Equal(0m, left!["STEEL"].Remaining);
    }

    private async Task SeedSecondSaleContractBoqAsync()
    {
        (await _db.ProjectBoqRevisions.SingleAsync()).UpstreamContractId = 502;
        var second = SteelBoq(2, 300m, DateTime.UtcNow.AddDays(-1));
        second.UpstreamContractId = 503;
        _db.ProjectBoqRevisions.Add(second);
        await _db.SaveChangesAsync();
    }

    private async Task<VariationOrder> AddSteelVariationAsync(decimal quantityDelta)
    {
        var order = new VariationOrder
        {
            OperationalProjectId = ProjectId,
            ContractId = 502,
            Status = VariationOrderStatus.Approved,
            ApprovedAt = DateTime.UtcNow,
            Lines = [new VariationOrderLine { ItemCode = "STEEL", Unit = "tấn", QuantityDelta = quantityDelta }],
        };
        _db.VariationOrders.Add(order);
        await _db.SaveChangesAsync();
        return order;
    }

    private async Task SeedUpstreamBoqAsync()
    {
        _db.Contracts.Add(new Contract
        {
            Id = 502,
            OperationalProjectId = ProjectId,
            ContractNumber = "HD-UP-001",
            Direction = ContractDirection.Upstream,
            Type = ContractType.Construction,
            Status = ContractStatus.Signed,
            Value = 10_000m,
        });
        _db.ContractPaymentMilestones.Add(new ContractPaymentMilestone { Id = 601, ContractId = 502, Order = 1, Name = "Đợt 1" });
        _db.ProjectBoqRevisions.Add(SteelBoq(1, 500m, DateTime.UtcNow.AddDays(-1)));
        await _db.SaveChangesAsync();
    }

    private static ProjectBoqRevision SteelBoq(int number, decimal quantity, DateTime approvedAt) => new()
    {
        OperationalProjectId = ProjectId,
        RevisionNumber = number,
        Status = ProjectBoqRevisionStatus.Approved,
        ApprovedAt = approvedAt,
        Lines = [new ProjectBoqLine { ItemCode = "STEEL", Unit = "tấn", ApprovedQuantity = quantity }],
    };

    private static CreateConstructionQsBatchRequest UpstreamQsRequest(decimal quantity)
    {
        var request = QsRequest();
        request.Direction = ConstructionQsDirection.Upstream;
        request.ContractId = 502;
        request.ContractPaymentMilestoneId = 601;
        request.CertifiedAmount = quantity * 10m;
        request.Lines = [new ConstructionQsBatchLineRequest { ItemCode = "steel ", Description = "Thép", Unit = "Tấn", Quantity = quantity, UnitPrice = 10m }];
        return request;
    }

    [Fact]
    public async Task Qs_waiting_under_the_old_flow_can_be_corrected_then_sent_again()
    {
        await SeedQsApprovalAsync();
        await SeedDownstreamContractAsync();
        var draft = await _sut.CreateQsAsync(ProjectId, QsRequest(), BchUserId, default);
        var row = (await _db.ConstructionQsBatches.FindAsync(draft.Id))!;
        row.Status = ConstructionReviewStatus.PendingCmReview;
        await _db.SaveChangesAsync();
        var request = QsRequest();
        request.Description = "Corrected before sending again";

        var updated = await _sut.UpdateQsAsync(ProjectId, draft.Id, request, draft.RowVersion, BchUserId, default);
        var sent = await _sut.SubmitQsAsync(ProjectId, draft.Id, QsSubmission(updated!), BchUserId, default);

        Assert.Equal("Corrected before sending again", sent!.Description);
        var blocked = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.UpdateQsAsync(ProjectId, draft.Id, request, sent.RowVersion, BchUserId, default));
        Assert.Equal("QS_EDIT_NOT_ALLOWED", blocked.Code);
    }

    [Fact]
    public async Task Qs_files_one_copy_only_on_PM_approval()
    {
        await SeedQsApprovalAsync();
        await SeedDownstreamContractAsync();
        var pdfs = new LockedPdfFixture(_db);
        var service = new ConstructionOperationsService(_db, _procurement.Object, new PermissionService(_db),
            ProjectDocumentsFake.Readable(),
            lockedPdfs: pdfs.Service);
        var draft = await service.CreateQsAsync(ProjectId, QsRequest(), BchUserId, default);
        var sent = await service.SubmitQsAsync(ProjectId, draft.Id, QsSubmission(draft), BchUserId, default);
        Assert.Empty(pdfs.Files);

        var checkedBatch = await service.DecideQsAsync(ProjectId, draft.Id,
            new CmDecisionRequest { Approved = true, Reason = "Checked", RowVersion = sent!.RowVersion }, CmUserId, default);
        Assert.Equal(ConstructionReviewStatus.PendingQsPmApproval, checkedBatch!.Status);
        Assert.Empty(pdfs.Files);
        Assert.False(await FinanceService.IsPaymentQsValidAsync(_db, draft.Id, draft.ContractId, default));

        var approved = await ApproveQsAsPmAsync(service, checkedBatch);
        Assert.Equal(ConstructionReviewStatus.CmApproved, approved!.Status);
        Assert.True(await FinanceService.IsPaymentQsValidAsync(_db, draft.Id, draft.ContractId, default));
        Assert.Collection(approved.ApprovalHistory!,
            step => Assert.Equal(BchUserId, step.UserId),
            step => Assert.Equal("QsSubmitted", step.State),
            step => Assert.Equal((CmUserId, "Checked"), (step.UserId, step.Reason)),
            step => Assert.Equal((PmUserId, "Approved"), (step.UserId, step.Reason)));

        pdfs.AssertCopy<ConstructionQsBatch>(draft.Id, $"PJ_BB-11_{draft.Code}_v1.pdf", ProjectDocumentCategory.QuantitySurvey);
    }

    [Fact]
    public async Task Qs_downstream_over_its_purchase_contract_is_still_approved_with_a_warning()
    {
        await SeedQsApprovalAsync();
        await SeedDownstreamContractAsync();
        var atCeiling = QsRequest();
        atCeiling.CertifiedAmount = 10_000m;
        atCeiling.Lines[0].UnitPrice = 1000m;
        var over = QsRequest();

        var first = await _sut.CreateQsAsync(ProjectId, atCeiling, BchUserId, default);
        Assert.Null(first.ContractExcess);
        var submitted = await _sut.SubmitQsAsync(ProjectId, first.Id, QsSubmission(first), BchUserId, default);
        var firstChecked = await _sut.DecideQsAsync(ProjectId, first.Id, new CmDecisionRequest { Approved = true, Reason = "Đạt", RowVersion = submitted!.RowVersion }, CmUserId, default);
        await ApproveQsAsPmAsync(_sut, firstChecked!);
        var second = await _sut.CreateQsAsync(ProjectId, over, BchUserId, default);
        submitted = await _sut.SubmitQsAsync(ProjectId, second.Id, QsSubmission(second), BchUserId, default);
        var checkedBatch = await _sut.DecideQsAsync(ProjectId, second.Id, new CmDecisionRequest { Approved = true, Reason = "Đạt", RowVersion = submitted!.RowVersion }, CmUserId, default);

        var approved = await ApproveQsAsPmAsync(_sut, checkedBatch!);
        Assert.Equal(ConstructionReviewStatus.CmApproved, approved!.Status);
        Assert.Equal(1000m, approved.ContractExcess!.Amount);
    }

    [Fact]
    public async Task Qs_creator_withdraws_a_waiting_batch_and_picks_people_again()
    {
        var sent = await SendDownstreamQsAsync();
        var checkedBatch = await _sut.DecideQsAsync(ProjectId, sent.Id,
            new CmDecisionRequest { Approved = true, Reason = "Đạt", RowVersion = sent.RowVersion }, CmUserId, default);
        Assert.False(checkedBatch!.CanWithdraw);
        var refused = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.WithdrawQsAsync(ProjectId, sent.Id, QsReason(checkedBatch), CmUserId, default));
        Assert.Equal("QS_WITHDRAW_NOT_ALLOWED", refused.Code);

        var withdrawn = await _sut.WithdrawQsAsync(ProjectId, sent.Id, QsReason(checkedBatch), BchUserId, default);

        Assert.Equal(ConstructionReviewStatus.Draft, withdrawn!.Status);
        Assert.Null(withdrawn.CurrentApproverName);
        Assert.Null(withdrawn.CmDecisionReason);
        Assert.Equal("QsWithdrawn", withdrawn.ApprovalHistory![^1].State);
        var again = await _sut.SubmitQsAsync(ProjectId, sent.Id, QsSubmission(withdrawn), BchUserId, default);
        Assert.Equal(ConstructionReviewStatus.PendingCmReview, again!.Status);
    }

    [Fact]
    public async Task Qs_manager_withdraws_only_when_a_picked_person_cannot_act()
    {
        var sent = await SendDownstreamQsAsync();
        await AddQsActorAsync(14, "QS_TEST_MANAGER", "construction.qs.manage");
        var early = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.WithdrawQsAsync(ProjectId, sent.Id, QsReason(sent), 14, default));
        Assert.Equal("QS_WITHDRAW_NOT_ALLOWED", early.Code);

        // The picked project manager is replaced while the batch still waits for the check.
        (await _db.OperationalProjects.FindAsync(ProjectId))!.ProjectManagerUserId = 14;
        await _db.SaveChangesAsync();
        var withdrawn = await _sut.WithdrawQsAsync(ProjectId, sent.Id, QsReason(sent), 14, default);

        Assert.Equal(ConstructionReviewStatus.Draft, withdrawn!.Status);
    }

    [Fact]
    public async Task Qs_replaced_project_manager_cannot_give_the_final_approval()
    {
        var sent = await SendDownstreamQsAsync();
        var checkedBatch = await _sut.DecideQsAsync(ProjectId, sent.Id,
            new CmDecisionRequest { Approved = true, Reason = "Đạt", RowVersion = sent.RowVersion }, CmUserId, default);
        (await _db.OperationalProjects.FindAsync(ProjectId))!.ProjectManagerUserId = null;
        await _db.SaveChangesAsync();

        var refused = await Assert.ThrowsAsync<ConstructionOperationException>(() => ApproveQsAsPmAsync(_sut, checkedBatch!));

        Assert.Equal("QS_NOT_ASSIGNED", refused.Code);
        var inbox = new PendingApprovalService(_db, new PermissionService(_db), null!, null!, null!);
        Assert.Empty(await inbox.WaitingForAsync(PmUserId, [PendingApprovalSources.QsBatch], default));
    }

    [Fact]
    public async Task Qs_batch_of_a_creator_who_left_is_taken_over_and_the_old_creator_stays_barred()
    {
        await SeedQsApprovalAsync();
        await SeedDownstreamContractAsync();
        var draft = await _sut.CreateQsAsync(ProjectId, QsRequest(), BchUserId, default);
        await AddQsActorAsync(15, "QS_TEST_SUCCESSOR", "construction.qs.create");
        var whileActive = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.TakeOverQsAsync(ProjectId, draft.Id, QsReason(draft), 15, default));
        Assert.Equal("QS_TAKEOVER_NOT_ALLOWED", whileActive.Code);

        // A batch saved before history was kept must still remember its first creator.
        (await _db.ConstructionQsBatches.FindAsync(draft.Id))!.ApprovalHistoryJson = null;
        (await _db.Users.FindAsync(BchUserId))!.IsActive = false;
        await _db.SaveChangesAsync();
        var taken = await _sut.TakeOverQsAsync(ProjectId, draft.Id, QsReason(draft), 15, default);

        Assert.Equal(15, taken!.CreatedByUserId);
        var row = (await _db.ConstructionQsBatches.FindAsync(draft.Id))!;
        Assert.Equal([BchUserId, 15], ConstructionOperationsService.QsAuthors(row));

        // Back at work with the checker's role, the first creator still cannot be picked.
        var former = (await _db.Users.FindAsync(BchUserId))!;
        former.IsActive = true;
        former.RoleEntity = await _db.Roles.SingleAsync(x => x.Code == "QS_TEST_CHECKER");
        former.RoleEntityId = former.RoleEntity.Id;
        await _db.SaveChangesAsync();
        var candidates = await _sut.QsApprovalCandidatesAsync(ProjectId, draft.Id, 15, default);
        Assert.Equal([CmUserId], candidates![0].Candidates.Select(x => x.Id));
    }

    [Fact]
    public async Task Qs_batch_leaves_the_queue_of_a_picked_person_who_lost_the_step_role()
    {
        await SendDownstreamQsAsync();
        var inbox = new PendingApprovalService(_db, new PermissionService(_db), null!, null!, null!);
        Assert.Single(await inbox.WaitingForAsync(CmUserId, [PendingApprovalSources.QsBatch], default));

        // Same permissions, different role.
        await AddQsActorAsync(16, "QS_TEST_OTHER", "construction.qs.cm-review");
        var checker = (await _db.Users.FindAsync(CmUserId))!;
        checker.RoleEntity = await _db.Roles.SingleAsync(x => x.Code == "QS_TEST_OTHER");
        checker.RoleEntityId = checker.RoleEntity.Id;
        await _db.SaveChangesAsync();

        Assert.Empty(await inbox.WaitingForAsync(CmUserId, [PendingApprovalSources.QsBatch], default));
    }

    [Fact]
    public async Task Qs_project_manager_cannot_take_over_a_batch()
    {
        await SeedQsApprovalAsync();
        await SeedDownstreamContractAsync();
        var draft = await _sut.CreateQsAsync(ProjectId, QsRequest(), BchUserId, default);
        _db.Grant((await _db.Roles.SingleAsync(x => x.Code == "PM")), null, "construction.qs.create");
        (await _db.Users.FindAsync(BchUserId))!.IsActive = false;
        await _db.SaveChangesAsync();

        var refused = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.TakeOverQsAsync(ProjectId, draft.Id, QsReason(draft), PmUserId, default));

        Assert.Equal("QS_TAKEOVER_NOT_ALLOWED", refused.Code);
    }

    private static QsReasonRequest QsReason(ConstructionQsBatchResponse batch) =>
        new() { RowVersion = batch.RowVersion, Reason = "Người được chọn đã nghỉ việc" };

    [Fact]
    public async Task Qs_waiting_batch_from_the_old_flow_is_taken_over_once_and_sent_again()
    {
        var sent = await SendDownstreamQsAsync();
        await AddQsActorAsync(15, "QS_TEST_SUCCESSOR", "construction.qs.create");
        await AddQsActorAsync(16, "QS_TEST_LATECOMER", "construction.qs.create");
        (await _db.ConstructionQsBatches.FindAsync(sent.Id))!.ApprovalStepsJson = null;
        (await _db.Users.FindAsync(BchUserId))!.IsActive = false;
        await _db.SaveChangesAsync();

        var taken = await _sut.TakeOverQsAsync(ProjectId, sent.Id, QsReason(sent), 15, default);

        var late = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.TakeOverQsAsync(ProjectId, sent.Id, QsReason(sent), 16, default));
        Assert.Equal("QS_TAKEOVER_NOT_ALLOWED", late.Code);
        var again = await _sut.SubmitQsAsync(ProjectId, sent.Id, QsSubmission(taken!), 15, default);
        Assert.Equal(ConstructionReviewStatus.PendingCmReview, again!.Status);
    }

    [Fact]
    public async Task Qs_withdraw_tells_the_waiting_approver_and_the_checker_but_not_the_actor()
    {
        var sent = await SendDownstreamQsAsync();
        var checkedBatch = await _sut.DecideQsAsync(ProjectId, sent.Id,
            new CmDecisionRequest { Approved = true, Reason = "Đạt", RowVersion = sent.RowVersion }, CmUserId, default);
        var notifications = new Mock<INotificationService>();
        var service = new ConstructionOperationsService(_db, _procurement.Object, new PermissionService(_db),
            ProjectDocumentsFake.Readable(),
            notifications.Object);

        await service.WithdrawQsAsync(ProjectId, sent.Id, QsReason(checkedBatch!), BchUserId, default);

        var told = notifications.Invocations
            .Where(call => (string)call.Arguments[1] == "construction.qs-batch.withdrawn")
            .Select(call => (int)call.Arguments[0]);
        Assert.Equal([CmUserId, PmUserId], told.Order());
    }

    private async Task<ConstructionQsBatchResponse> SendDownstreamQsAsync()
    {
        await SeedQsApprovalAsync();
        await SeedDownstreamContractAsync();
        var draft = await _sut.CreateQsAsync(ProjectId, QsRequest(), BchUserId, default);
        return (await _sut.SubmitQsAsync(ProjectId, draft.Id, QsSubmission(draft), BchUserId, default))!;
    }

    private async Task AddQsActorAsync(int id, string code, string action)
    {
        var role = new NihomeBackend.Models.Rbac.Role { Code = code, Name = code };
        _db.Roles.Add(role);
        _db.Grant(role, null, "operations.projects.view", "operations.projects.view.all", "construction.qs.view", action);
        _db.Users.Add(new ApplicationUser
        {
            Id = id,
            PhoneNumber = $"0900000{id}",
            Email = $"{id}@nicon.test",
            PasswordHash = "test",
            RoleEntity = role,
        });
        await _db.SaveChangesAsync();
    }

    private static SubmitConstructionQsRequest QsSubmission(ConstructionQsBatchResponse batch) =>
        new() { RowVersion = batch.RowVersion, ApproverUserIds = [CmUserId, PmUserId] };

    private static Task<ConstructionQsBatchResponse?> ApproveQsAsPmAsync(
        ConstructionOperationsService service, ConstructionQsBatchResponse batch) =>
        service.DecideQsAsync(ProjectId, batch.Id,
            new CmDecisionRequest { Approved = true, Reason = "Approved", RowVersion = batch.RowVersion },
            PmUserId, default, pm: true);

    private async Task SeedQsApprovalAsync()
    {
        _db.OperationalProjects.Add(new OperationalProject { Id = ProjectId, Code = "PJ", Name = "Tower", ProjectManagerUserId = PmUserId });
        AddActor(BchUserId, "SITE_QS", "construction.qs.create");
        AddActor(CmUserId, "QS_TEST_CHECKER", "construction.qs.cm-review");
        AddActor(PmUserId, "PM", "construction.qs.approve");
        _db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = "construction.qs",
            Action = "approve",
            Name = "QS check and approval",
            IsActive = true,
            StepsJson = """
                [{"order":1,"name":"CM check","approverRoles":["QS_TEST_CHECKER"]},
                 {"order":2,"name":"PM approval","approverRoles":["PM"]}]
                """,
        });
        await _db.SaveChangesAsync();

        void AddActor(int id, string code, string action)
        {
            var role = new NihomeBackend.Models.Rbac.Role { Code = code, Name = code };
            _db.Roles.Add(role);
            _db.Grant(role, null, "operations.projects.view", "operations.projects.view.all", "construction.qs.view", action);
            _db.Users.Add(new ApplicationUser
            {
                Id = id,
                PhoneNumber = $"0900000{id}",
                Email = $"{id}@nicon.test",
                PasswordHash = "test",
                RoleEntity = role,
            });
        }
    }

    [Theory]
    [InlineData(BchUserId, false)]
    [InlineData(CmUserId, false)]
    [InlineData(PmUserId, true)]
    public void Qs_approval_requires_a_person_independent_of_the_author_and_checker(int actor, bool expected)
    {
        Assert.Equal(expected, ApprovalDecisionRules.QsActorIsIndependent(
            BchUserId, BchUserId, CmUserId, actor));
    }

    private async Task SeedDownstreamContractAsync()
    {
        _db.Contracts.Add(new Contract
        {
            Id = 501,
            OperationalProjectId = ProjectId,
            ContractNumber = "HD-DOWN-001",
            Direction = ContractDirection.Downstream,
            Type = ContractType.Subcontract,
            Status = ContractStatus.Signed,
            Value = 10_000m,
        });
        await _db.SaveChangesAsync();
    }

    private static ConstructionQsBatch ApprovedQsBatch() => new()
    {
        OperationalProjectId = ProjectId,
        Code = "QS-0041-0001",
        Direction = ConstructionQsDirection.Downstream,
        Status = ConstructionReviewStatus.CmApproved,
        ContractId = 501,
        WbsCode = "1.2.1",
        PeriodFrom = DateTime.UtcNow.Date,
        PeriodTo = DateTime.UtcNow.Date,
        CertifiedAmount = 1000m,
        Description = "Approved quantities",
        CreatedByUserId = BchUserId,
        RecordState = ConstructionQsRecordState.Active,
        Lines = [new ConstructionQsBatchLine { ItemCode = "QS-01", Description = "Work", Unit = "m2", Quantity = 10m, UnitPrice = 100m, Amount = 1000m }],
    };

    private static CreateConstructionQsBatchRequest QsRequest() => new()
    {
        Direction = ConstructionQsDirection.Downstream,
        ContractId = 501,
        ProjectScheduleNodeId = WbsNodeId,
        WbsCode = "1.2.1",
        PeriodFrom = DateTime.UtcNow.Date,
        PeriodTo = DateTime.UtcNow.Date,
        CertifiedAmount = 1000m,
        Description = "QS adjustment",
        Lines = [new ConstructionQsBatchLineRequest { ItemCode = "QS-01", Description = "Work", Unit = "m2", Quantity = 10m, UnitPrice = 100m }],
    };

    public void Dispose() => _db.Dispose();
}
