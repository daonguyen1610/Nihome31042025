using NihomeBackend.Data;
using NihomeBackend.Models;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

/// <summary>
/// Verifies the sample-contract branch of <see cref="SampleCrmDataSeeder"/>:
/// seeds sample customers first (required FK), runs the top-level seeder and
/// asserts every ContractStatus branch has coverage and re-runs are no-ops.
/// </summary>
public class SampleContractSeederTests : IDisposable
{
    private readonly AppDbContext _db;

    public SampleContractSeederTests()
    {
        _db = DbContextFactory.Create();
        // The seeder resolves an owner via the SALE test user's phone; when
        // absent it falls back to any SUPER_ADMIN row. Seed the minimum.
        _db.Users.Add(new ApplicationUser
        {
            PhoneNumber = "0335240370",
            FullName = "Super Admin",
            Email = "superadmin@example.com",
            Role = UserRole.SUPER_ADMIN,
        });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public void Seed_InsertsSampleContractsCoveringMultipleStatuses()
    {
        DbSeeder.Seed(_db);
        SampleCrmDataSeeder.Seed(_db);

        var contracts = _db.Contracts.ToList();
        Assert.NotEmpty(contracts);

        // The seed list drives one row per status entry we authored — assert
        // the flagship statuses are covered so filters + badge have data.
        var statuses = contracts.Select(c => c.Status).Distinct().ToList();
        Assert.Contains(ContractStatus.Draft, statuses);
        Assert.Contains(ContractStatus.Signed, statuses);
        Assert.Contains(ContractStatus.InProgress, statuses);
        Assert.Contains(ContractStatus.OnHold, statuses);
        Assert.Contains(ContractStatus.Liquidated, statuses);
        Assert.Equal(8, contracts.Count);
        var downstreamContract = Assert.Single(contracts, contract =>
            contract.Direction == ContractDirection.Downstream);
        Assert.Equal(ContractType.Supply, downstreamContract.Type);
        Assert.Equal("NCC-ELECTRIC-01", _db.Vendors.Single(item => item.Id == downstreamContract.VendorId).VendorCode);
        var financeDemoProject = _db.OperationalProjects
            .Single(item => item.Id == downstreamContract.OperationalProjectId);
        Assert.Contains("An Phú", financeDemoProject.Name);
        // A supplier purchase order carries no customer pursuit, quote, design or VO.
        Assert.Null(downstreamContract.OpportunityId);
        Assert.Null(downstreamContract.QuoteId);
        Assert.DoesNotContain(_db.DesignProjects, project => project.ContractId == downstreamContract.Id);
        Assert.DoesNotContain(_db.ContractAppendices, item => item.ContractId == downstreamContract.Id);
        // Seeded workflow records must be ones the services would accept on the next save.
        Assert.All(_db.Quotes.Where(item => item.ApprovedByUserId != null), quote =>
        {
            Assert.Equal(quote.ApprovalApproverUserId, quote.ApprovedByUserId);
            Assert.NotEqual(quote.SubmittedByUserId, quote.ApprovedByUserId);
        });
        Assert.All(_db.ContractPaymentMilestones.Where(item => item.Status != PaymentMilestoneStatus.Pending), milestone =>
        {
            Assert.NotNull(milestone.ResponsibleAccountantUserId);
            if (milestone.Status == PaymentMilestoneStatus.Paid) Assert.NotNull(milestone.ActualPaymentDate);
        });
        // Nobody approves their own record: VOs, acceptances and as-built documents.
        Assert.All(_db.ContractAppendices.Where(item => item.DecidedByUserId != null), appendix =>
        {
            Assert.NotEqual(appendix.CreatedByUserId, appendix.DecidedByUserId);
            Assert.NotEqual(appendix.SubmittedByUserId, appendix.DecidedByUserId);
        });
        Assert.All(_db.AcceptanceRecords.Where(item => item.ApprovedByUserId != null), record =>
            Assert.NotEqual(record.SubmittedByUserId, record.ApprovedByUserId));
        Assert.All(_db.AsBuiltDocuments.Where(item => item.ApprovedByUserId != null), document =>
            Assert.NotEqual(document.SubmittedByUserId, document.ApprovedByUserId));
        // A customer contract that needs Legal is past Signed only through the activation step.
        var activeLegalContracts = contracts.Where(contract => contract.Direction == ContractDirection.Upstream &&
            contract.Status is ContractStatus.InProgress or ContractStatus.OnHold or ContractStatus.Liquidated &&
            ContractTypes.RequiringLegalActivation.Contains(contract.Type)).ToList();
        Assert.NotEmpty(activeLegalContracts);
        Assert.All(activeLegalContracts, contract =>
        {
            var activation = Assert.Single(_db.ContractLegalActivations, item => item.ContractId == contract.Id);
            Assert.Equal(WorkPackagePurpose.LegalPermitting,
                _db.DepartmentWorkPackages.Single(item => item.Id == activation.WorkPackageId).Purpose);
        });

        var upstreamContracts = contracts.Where(contract => contract.Direction == ContractDirection.Upstream &&
            contract.SourceContractId == null).ToList();
        Assert.Equal(upstreamContracts.Count, upstreamContracts.Select(contract => contract.QuoteId).Distinct().Count());
        var upstreamDesignBuild = Assert.Single(upstreamContracts, contract =>
            contract.OperationalProjectId == financeDemoProject.Id &&
            contract.Type == ContractType.DesignAndBuild);

        var financeContractIds = new[] { upstreamDesignBuild.Id, downstreamContract.Id };
        var financeMilestones = _db.ContractPaymentMilestones
            .Where(item => financeContractIds.Contains(item.ContractId))
            .ToList();
        Assert.Contains(financeMilestones, item => item.Status == PaymentMilestoneStatus.Paid);
        Assert.Contains(financeMilestones, item => item.Status != PaymentMilestoneStatus.Paid &&
            item.DueDate < DateTime.UtcNow.Date);
        Assert.Contains(financeMilestones, item => item.Status != PaymentMilestoneStatus.Paid &&
            item.DueDate >= DateTime.UtcNow.Date && item.DueDate <= DateTime.UtcNow.Date.AddDays(30));

        var financeAppendices = _db.ContractAppendices
            .Where(item => financeContractIds.Contains(item.ContractId))
            .ToList();
        Assert.Contains(financeAppendices, item => item.Status == ContractAppendixStatus.Approved);
        Assert.Contains(financeAppendices, item => item.Status != ContractAppendixStatus.Approved);

        Assert.NotEmpty(_db.Surveys);
        Assert.All(_db.Surveys, survey =>
        {
            Assert.True(survey.OperationalProjectId > 0);
            Assert.Contains(_db.OperationalProjects,
                project => project.Id == survey.OperationalProjectId);
        });

        Assert.All(upstreamContracts, contract =>
        {
            var opportunity = _db.Opportunities.Single(item => item.Id == contract.OpportunityId);
            Assert.Equal(opportunity.CustomerId, contract.CustomerId);
            Assert.NotNull(contract.OperationalProjectId);
            var operationalProject = _db.OperationalProjects.Single(item => item.Id == contract.OperationalProjectId);
            Assert.Equal(contract.CustomerId, operationalProject.CustomerId);
            Assert.NotNull(contract.QuoteId);
            var quote = _db.Quotes.Single(item => item.Id == contract.QuoteId.Value);
            Assert.Equal(opportunity.Id, quote.OpportunityId);
            Assert.Contains(quote.Status, new[] { QuoteStatus.Approved, QuoteStatus.SentToCustomer, QuoteStatus.CustomerApproved });
        });

        var completed = Assert.Single(contracts, contract => contract.Status == ContractStatus.Liquidated);
        // Closed per QT-06: final account incl. the approved VO, then liquidation, both with minutes.
        Assert.Equal(998_000_000m, completed.SettlementValue);
        Assert.True(completed.SettledDate < completed.LiquidatedDate);
        Assert.Contains(_db.ContractAttachments, a => a.ContractId == completed.Id && a.Kind == ContractAttachmentKind.SettlementMinutes);
        Assert.Contains(_db.ContractAttachments, a => a.ContractId == completed.Id && a.Kind == ContractAttachmentKind.LiquidationMinutes);
        var wonOpportunity = _db.Opportunities.Single(item => item.Id == completed.OpportunityId);
        Assert.Equal(OpportunityStage.Won, wonOpportunity.Stage);
        Assert.NotNull(wonOpportunity.WonQuoteId);
        var wonQuote = _db.Quotes.Single(item => item.Id == wonOpportunity.WonQuoteId);
        Assert.Equal(wonOpportunity.Id, wonQuote.OpportunityId);
        Assert.Equal(QuoteStatus.CustomerApproved, wonQuote.Status);
        Assert.Equal(wonOpportunity.Id, completed.OpportunityId);
        Assert.Equal(wonQuote.Id, completed.QuoteId);
        Assert.All(upstreamContracts.Where(item => item.Status != ContractStatus.Draft), contract =>
        {
            Assert.Equal(OpportunityStage.Won,
                _db.Opportunities.Single(item => item.Id == contract.OpportunityId).Stage);
            var approvedQuote = _db.Quotes.Single(item => item.Id == contract.QuoteId);
            Assert.Equal(QuoteStatus.CustomerApproved, approvedQuote.Status);
            Assert.True(approvedQuote.CreatedAt < approvedQuote.ClosedAt);
            Assert.True(approvedQuote.ClosedAt <= contract.SignedDate);
        });

        var convertedLead = _db.Leads.Single(lead => lead.Status == LeadStatus.Converted);
        Assert.NotNull(convertedLead.ConvertedAt);
        Assert.Equal(convertedLead.ConvertedCustomerId,
            _db.Opportunities.Single(opportunity => opportunity.Id == convertedLead.ConvertedOpportunityId).CustomerId);
    }

    [Fact]
    public void Seed_GeneratesUniqueContractNumbers()
    {
        SampleCrmDataSeeder.Seed(_db);

        var numbers = _db.Contracts.Select(c => c.ContractNumber).ToList();
        Assert.Equal(numbers.Count, numbers.Distinct().Count());
        Assert.All(numbers, n => Assert.StartsWith("HD-", n));
    }

    [Fact]
    public void Seed_ContractCareReflectsOwnerFollowUpWithoutChangingTerms()
    {
        SampleCrmDataSeeder.Seed(_db);
        var contract = _db.Contracts.Single(item => item.ContractNumber == "HD-SAMPLE-003");
        var entries = _db.ContractCareActivities.Where(item => item.ContractId == contract.Id).ToList();
        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, item => item.Type == CustomerActivityType.Call && item.Content.Contains("An Phú"));
        Assert.Contains(entries, item => item.Type == CustomerActivityType.Meeting && item.Content.Contains("VO"));
        Assert.All(entries, item => Assert.Equal(contract.OwnerUserId, item.CreatedByUserId));
        Assert.False(_db.ContractCareActivities.Any(item => item.Contract.Direction == ContractDirection.Downstream));
        var value = contract.Value;
        SampleCrmDataSeeder.Seed(_db);
        Assert.Equal(2, _db.ContractCareActivities.Count(item => item.ContractId == contract.Id));
        Assert.Equal(value, contract.Value);
    }

    [Fact]
    public void Seed_AsBuiltCategoriesHaveCompleteTranslations()
    {
        SampleCrmDataSeeder.Seed(_db);

        var categories = _db.AsBuiltDocumentCategories.OrderBy(item => item.SortOrder).ToList();
        Assert.Equal(
            [
                AsBuiltCategoryCodes.Drawing,
                AsBuiltCategoryCodes.AcceptanceMinute,
                AsBuiltCategoryCodes.TestReport,
                AsBuiltCategoryCodes.WarrantyCertificate,
                AsBuiltCategoryCodes.Other,
                AsBuiltCategoryCodes.OperationManual,
                AsBuiltCategoryCodes.LegalCompletion,
            ],
            categories.Select(item => item.Code));
        Assert.Equal(AsBuiltCategoryCodes.Required, categories.Where(item => item.IsRequired).Select(item => item.Code));
        Assert.All(categories, category =>
        {
            SampleCrmDataSeeder.Seed(_db);
            Assert.False(string.IsNullOrWhiteSpace(category.NameEn));
            Assert.False(string.IsNullOrWhiteSpace(category.NameZh));
            Assert.False(string.IsNullOrWhiteSpace(category.NameJa));
        });
    }

    [Fact]
    public void Seed_PreservesAdminEditedOperationalProjectRelationships()
    {
        SampleCrmDataSeeder.Seed(_db);
        var contract = _db.Contracts.OrderBy(item => item.Id).First();
        var opportunity = _db.Opportunities.Single(item => item.Id == contract.OpportunityId);
        var quote = _db.Quotes.Single(item => item.Id == contract.QuoteId);
        var mismatchedProject = _db.OperationalProjects.First(item => item.CustomerId != contract.CustomerId);
        contract.OperationalProjectId = mismatchedProject.Id;
        opportunity.OperationalProjectId = mismatchedProject.Id;
        quote.OperationalProjectId = mismatchedProject.Id;
        _db.SaveChanges();

        SampleCrmDataSeeder.Seed(_db);

        Assert.Equal(mismatchedProject.Id, contract.OperationalProjectId);
        Assert.Equal(mismatchedProject.Id, opportunity.OperationalProjectId);
        Assert.Equal(mismatchedProject.Id, quote.OperationalProjectId);
    }

    [Fact]
    public void Seed_IsIdempotent_AndPreservesAdminEdits()
    {
        SampleCrmDataSeeder.Seed(_db);
        var edited = _db.Contracts.First();
        var originalName = edited.ContractNumber;
        edited.Note = "[SAMPLE_CONTRACT] Custom admin note override";
        edited.Value = 999_999_999m;
        _db.SaveChanges();

        var countBefore = _db.Contracts.Count();
        SampleCrmDataSeeder.Seed(_db);
        var countAfter = _db.Contracts.Count();

        Assert.Equal(countBefore, countAfter);
        var reloaded = _db.Contracts.Single(c => c.ContractNumber == originalName);
        Assert.Equal("[SAMPLE_CONTRACT] Custom admin note override", reloaded.Note);
        Assert.Equal(999_999_999m, reloaded.Value);
    }

    [Fact]
    public void Seed_BasicDesignDocs_PartialExistingCodes_InsertsOnlyMissingRows()
    {
        SampleCrmDataSeeder.Seed(_db);
        var project = _db.DesignProjects
            .Where(item => item.Note != null && item.Note.StartsWith("[SAMPLE_DP]") &&
                item.CurrentStage == DesignProjectStage.BasicDesign)
            .OrderBy(item => item.Id)
            .First();
        var documents = _db.BasicDesignDocs
            .Where(item => item.DesignProjectId == project.Id &&
                item.Note != null && item.Note.StartsWith("[SAMPLE_BD]"))
            .ToList();
        var preserved = documents.Single(item => item.DocumentCode == "KT-BD-001");
        preserved.Note = "Administrator-owned document";
        _db.BasicDesignDocs.RemoveRange(documents.Where(item => item.Id != preserved.Id));
        _db.SaveChanges();

        SampleCrmDataSeeder.Seed(_db);

        var reseeded = _db.BasicDesignDocs
            .Where(item => item.DesignProjectId == project.Id)
            .ToList();
        Assert.Equal(4, reseeded.Count);
        Assert.Equal(4, reseeded.Select(item => item.DocumentCode).Distinct().Count());
        Assert.Equal("Administrator-owned document",
            reseeded.Single(item => item.DocumentCode == "KT-BD-001").Note);
        Assert.Equal(
            ["KC-BD-001", "KT-BD-001", "KT-BD-002", "MEP-BD-001"],
            reseeded.Select(item => item.DocumentCode).Order().ToArray());

        var idsByCode = reseeded.ToDictionary(item => item.DocumentCode, item => item.Id);
        SampleCrmDataSeeder.Seed(_db);

        var repeated = _db.BasicDesignDocs
            .Where(item => item.DesignProjectId == project.Id)
            .ToList();
        Assert.Equal(idsByCode, repeated.ToDictionary(item => item.DocumentCode, item => item.Id));
    }

    [Fact]
    public void Seed_OperationalDataTargetsOnlySampleProjects_AndIsIdempotent()
    {
        var userCustomer = new Customer
        {
            Name = "Khách hàng do người dùng tạo",
            SourceCode = "manual",
        };
        _db.Customers.Add(userCustomer);
        _db.SaveChanges();
        var userProject = new DesignProject
        {
            Name = "Dự án người dùng",
            CustomerId = userCustomer.Id,
            CurrentStage = DesignProjectStage.ShopDrawing,
            Status = DesignProjectStatus.Active,
            Note = "Ghi chú tùy chỉnh",
        };
        _db.DesignProjects.Add(userProject);
        _db.SaveChanges();

        DbSeeder.Seed(_db);
        SampleCrmDataSeeder.Seed(_db);

        var sampleProjectIds = _db.DesignProjects
            .Where(project => project.Note != null && project.Note.StartsWith("[SAMPLE_DP]"))
            .Select(project => project.Id)
            .ToHashSet();
        Assert.NotEmpty(sampleProjectIds);
        Assert.DoesNotContain(_db.PermitChecklistItems, item => item.DesignProjectId == userProject.Id);
        Assert.All(_db.PermitChecklistItems, item =>
        {
            Assert.True(item.DesignProjectId.HasValue);
            Assert.Contains(item.DesignProjectId!.Value, sampleProjectIds);
        });

        var linkedProject = _db.DesignProjects.First(project => sampleProjectIds.Contains(project.Id)
            && project.ContractId.HasValue);
        var linkedContract = _db.Contracts.Single(contract => contract.Id == linkedProject.ContractId);
        Assert.Equal(linkedContract.CustomerId, linkedProject.CustomerId);
        var designManagerRoleId = _db.Roles.Single(role => role.Code == "DESIGN_MANAGER").Id;
        // NICON N-05: the design lead is DEPT_HEAD of the Design department.
        var departmentHeadRoleId = _db.Roles.Single(role => role.Code == "DEPT_HEAD").Id;
        var designGroupId = _db.RoleGroups.Single(group => group.Code == "DESIGN").Id;
        Assert.All(_db.DesignProjects.Where(project => sampleProjectIds.Contains(project.Id)), project =>
        {
            Assert.Equal(designManagerRoleId,
                _db.Users.Single(user => user.Id == project.ProjectManagerUserId).RoleEntityId);
            var lead = _db.Users.Single(user => user.Id == project.DesignLeadUserId);
            Assert.Equal(departmentHeadRoleId, lead.RoleEntityId);
            Assert.Equal(designGroupId, lead.DepartmentRoleGroupId);
        });

        Assert.All(_db.ConceptOptions.Where(item => item.InternalNote == "Sample option — theo dõi demo."),
            item => Assert.Contains(item.DesignProjectId, sampleProjectIds));
        Assert.All(_db.BasicDesignDocs.Where(item => item.Note != null && item.Note.StartsWith("[SAMPLE_BD]")),
            item => Assert.Contains(item.DesignProjectId, sampleProjectIds));
        Assert.All(_db.ShopDrawings.Where(item => item.Note != null && item.Note.StartsWith("[SAMPLE_SD]")),
            item => Assert.Contains(item.DesignProjectId, sampleProjectIds));
        Assert.All(_db.IfcReleases.Where(item => item.Note != null && item.Note.StartsWith("[SAMPLE_IFC]")),
            item => Assert.Contains(item.DesignProjectId, sampleProjectIds));
        Assert.All(_db.ConstructionTasks.Where(item => item.Description != null && item.Description.StartsWith("[SAMPLE_CONSTR]")),
            item => Assert.Contains(item.DesignProjectId!.Value, sampleProjectIds));
        Assert.All(_db.SiteDiaries.Where(item => item.Note != null && item.Note.StartsWith("[SAMPLE_DIARY]")),
            item => Assert.Contains(item.DesignProjectId!.Value, sampleProjectIds));
        Assert.All(_db.PunchItems.Where(item => item.Note != null && item.Note.StartsWith("[SAMPLE_PUNCH]")),
            item => Assert.Contains(item.DesignProjectId!.Value, sampleProjectIds));
        Assert.All(_db.AcceptanceRecords.Where(item => item.Description != null && item.Description.StartsWith("[SAMPLE_ACCEPT]")),
            item => Assert.Contains(item.DesignProjectId!.Value, sampleProjectIds));
        Assert.All(_db.AsBuiltDocuments.Where(item => item.Note != null && item.Note.StartsWith("[SAMPLE_ASBUILT]")),
            item => Assert.Contains(item.DesignProjectId!.Value, sampleProjectIds));
        Assert.All(_db.HandoverRecords.Where(item => item.HandoverCode == "HO-SAMPLE-001"),
            item => Assert.Contains(item.DesignProjectId!.Value, sampleProjectIds));

        Assert.Contains(_db.CapabilityDocumentVersions, version => version.VersionNumber == 1);

        var showcaseProject = _db.DesignProjects.Single(project =>
            sampleProjectIds.Contains(project.Id)
            && project.CurrentStage == DesignProjectStage.ShopDrawing);
        Assert.Contains(_db.ConceptOptions, item => item.DesignProjectId == showcaseProject.Id
                                                && item.Status == ConceptOptionStatus.Finalized);
        Assert.Equal(3, _db.BasicDesignDocs.Count(item => item.DesignProjectId == showcaseProject.Id
                                                      && item.Note != null
                                                      && item.Note.StartsWith("[SAMPLE_BD_HISTORY]")));
        var showcaseDrawingIds = _db.ShopDrawings
            .Where(item => item.DesignProjectId == showcaseProject.Id)
            .Select(item => item.Id)
            .ToHashSet();
        Assert.NotEmpty(showcaseDrawingIds);
        Assert.Contains(_db.DrawingRevisions, revision =>
            revision.TargetType == DrawingRevisionTargetType.ShopDrawing
            && showcaseDrawingIds.Contains(revision.TargetId));
        Assert.Contains(_db.IfcReleases, release => release.DesignProjectId == showcaseProject.Id);

        var editedContract = _db.Contracts.First(contract =>
            contract.Note != null && contract.Note.StartsWith("[SAMPLE_CONTRACT]"));
        editedContract.Note = "[SAMPLE_CONTRACT] Nội dung quản trị đã chỉnh sửa";
        editedContract.Value = 123_456_789m;
        _db.SaveChanges();
        var countsBefore = RepresentativeCounts();

        DbSeeder.Seed(_db);

        Assert.Equal(countsBefore, RepresentativeCounts());
        Assert.Equal("[SAMPLE_CONTRACT] Nội dung quản trị đã chỉnh sửa", editedContract.Note);
        Assert.Equal(123_456_789m, editedContract.Value);
    }

    [Fact]
    public void Seed_DesignFilesAreValidSelfHealingAndPreserveCustomPaths()
    {
        var webRootPath = Path.Combine(Path.GetTempPath(), $"nihome-seed-{Guid.NewGuid():N}");
        try
        {
            SampleCrmDataSeeder.Seed(_db, webRootPath);

            var basicDocuments = _db.BasicDesignDocs
                .Where(item => item.Note != null && item.Note.StartsWith("[SAMPLE_BD]"))
                .OrderBy(item => item.Id)
                .ToList();
            var shopDrawings = _db.ShopDrawings
                .Where(item => item.Note != null && item.Note.StartsWith("[SAMPLE_SD]"))
                .OrderBy(item => item.Id)
                .ToList();
            Assert.NotEmpty(basicDocuments);
            Assert.NotEmpty(shopDrawings);

            foreach (var document in basicDocuments.Cast<object>().Concat(shopDrawings))
            {
                var metadata = document switch
                {
                    BasicDesignDoc basic => (basic.FilePath, basic.OriginalFileName, basic.FileSize, basic.ContentType),
                    ShopDrawing shop => (shop.FilePath, shop.OriginalFileName, shop.FileSize, shop.ContentType),
                    _ => throw new InvalidOperationException(),
                };
                Assert.StartsWith("/files/design/", metadata.FilePath);
                Assert.EndsWith(".pdf", metadata.OriginalFileName);
                Assert.True(metadata.FileSize > 0);
                Assert.Equal("application/pdf", metadata.ContentType);

                var fullPath = Path.Combine(webRootPath, metadata.FilePath!.TrimStart('/'));
                Assert.True(File.Exists(fullPath));
                Assert.StartsWith("%PDF", File.ReadAllText(fullPath));
            }

            var selfHealingDocument = basicDocuments[0];
            var selfHealingPath = Path.Combine(webRootPath, selfHealingDocument.FilePath!.TrimStart('/'));
            var expectedBytes = File.ReadAllBytes(selfHealingPath);
            File.Delete(selfHealingPath);

            var customizedDocument = basicDocuments[1];
            customizedDocument.FilePath = "/files/design/custom/admin-replacement.pdf";
            customizedDocument.OriginalFileName = "admin-replacement.pdf";
            customizedDocument.FileSize = 98765;
            customizedDocument.ContentType = "application/custom-pdf";
            _db.SaveChanges();

            SampleCrmDataSeeder.Seed(_db, webRootPath);

            Assert.Equal(expectedBytes, File.ReadAllBytes(selfHealingPath));
            Assert.Equal("/files/design/custom/admin-replacement.pdf", customizedDocument.FilePath);
            Assert.Equal("admin-replacement.pdf", customizedDocument.OriginalFileName);
            Assert.Equal(98765, customizedDocument.FileSize);
            Assert.Equal("application/custom-pdf", customizedDocument.ContentType);
        }
        finally
        {
            if (Directory.Exists(webRootPath)) Directory.Delete(webRootPath, recursive: true);
        }
    }

    [Fact]
    public void Seed_MigratesLegacyShopDrawingSampleNotes()
    {
        SampleCrmDataSeeder.Seed(_db);
        var drawing = _db.ShopDrawings.First(item =>
            item.Note != null && item.Note.StartsWith("[SAMPLE_SD]"));
        var release = _db.IfcReleases.First(item =>
            item.Note != null && item.Note.StartsWith("[SAMPLE_IFC]"));
        drawing.Note = "[SAMPLE_SD] Sample shop drawing.";
        release.Note = "[SAMPLE_IFC] Sample IFC packet — bundled the first approved shop drawings.";
        _db.SaveChanges();

        SampleCrmDataSeeder.Seed(_db);

        Assert.Equal("[SAMPLE_SD] Bản vẽ thiết kế chi tiết mẫu.", drawing.Note);
        Assert.Equal(
            "[SAMPLE_IFC] Gói IFC mẫu — gồm các bản vẽ thiết kế chi tiết đã duyệt đầu tiên.",
            release.Note);
    }

    private int[] RepresentativeCounts() =>
    [
        _db.Contracts.Count(),
        _db.ContractCareActivities.Count(),
        _db.DesignProjects.Count(),
        _db.PermitChecklistItems.Count(),
        _db.ConceptOptions.Count(),
        _db.BasicDesignDocs.Count(),
        _db.ShopDrawings.Count(),
        _db.ConstructionTasks.Count(),
        _db.AcceptanceRecords.Count(),
        _db.AsBuiltDocuments.Count(),
        _db.CapabilityDocumentVersions.Count(),
    ];

    [Fact]
    public void OperationalSamples_SitOnTheConstructionProject_AndNeverSelfApprove()
    {
        DbSeeder.Seed(_db);
        SampleCrmDataSeeder.Seed(_db);
        // Without a site commander the CM office would author and approve its own records.
        foreach (var commander in _db.Users.Where(user => user.RoleEntity != null &&
                     user.RoleEntity.Code == NihomeBackend.Models.Rbac.RbacRoleCodes.SiteCommander))
            commander.IsActive = false;
        _db.SaveChanges();

        DepartmentWorkPackageSampleSeeder.Seed(_db);
        ConstructionSampleSeeder.Seed(_db);

        // Materials for construction belong to the project under its construction contract.
        var supply = _db.DepartmentWorkPackages.Single(item => item.Code == "WP-DEMO-SUPPLY");
        Assert.Equal("PJ-SAMPLE-003", _db.OperationalProjects.Single(item => item.Id == supply.OperationalProjectId).Code);
        Assert.Empty(_db.QaQcDossiers);
        Assert.Empty(_db.ConstructionQsBatches);
    }

    // Drive sync clears LocalPath once a file is offloaded; the next start must not add it again (#891).
    [Fact]
    public void ConstructionSamples_SeededAgainAfterDriveOffload_AddNoDocumentOrQsEvidence()
    {
        DbSeeder.Seed(_db);
        SampleCrmDataSeeder.Seed(_db);
        DepartmentWorkPackageSampleSeeder.Seed(_db);
        ConstructionSampleSeeder.Seed(_db);
        var documents = _db.ProjectDocuments.Count();
        var evidence = _db.ConstructionQsBatches.SelectMany(batch => batch.Evidence).Count();
        Assert.True(evidence > 0);
        foreach (var document in _db.ProjectDocuments) document.LocalPath = string.Empty;
        _db.SaveChanges();

        ConstructionSampleSeeder.Seed(_db);

        Assert.Equal(documents, _db.ProjectDocuments.Count());
        Assert.Equal(evidence, _db.ConstructionQsBatches.SelectMany(batch => batch.Evidence).Count());
    }

    [Fact]
    public void Seed_RepairsSampleRecordsThatShowTheirAuthorApproving()
    {
        DbSeeder.Seed(_db);
        SampleCrmDataSeeder.Seed(_db);
        // A database seeded before the rule: the Sales author approved their own quote.
        var quote = _db.Quotes.First(item => item.Code.StartsWith("QT-SAMPLE-") && item.ApprovedByUserId != null);
        quote.ApprovedByUserId = quote.SubmittedByUserId;
        quote.ApprovalApproverUserId = null;
        var record = _db.AcceptanceRecords.First(item => item.ApprovedByUserId != null);
        record.SubmittedByUserId = record.ApprovedByUserId;
        _db.SaveChanges();

        SampleCrmDataSeeder.Seed(_db);

        Assert.NotEqual(quote.SubmittedByUserId, quote.ApprovedByUserId);
        Assert.Equal(quote.ApprovedByUserId, quote.ApprovalApproverUserId);
        Assert.NotEqual(record.SubmittedByUserId, record.ApprovedByUserId);
    }

    [Fact]
    public void ProductionSeed_LeavesSampleDataAndItsRepairsOut()
    {
        // Production startup runs the same pipeline without development samples.
        DbSeeder.Seed(_db);

        Assert.Empty(_db.Quotes);
        Assert.Empty(_db.Contracts);
        Assert.Empty(_db.ContractLegalActivations);
        Assert.Empty(_db.DepartmentWorkPackages);
        Assert.Empty(_db.AcceptanceRecords);
    }
}
