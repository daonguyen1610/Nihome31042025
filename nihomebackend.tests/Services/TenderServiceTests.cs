using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using NihomeBackend.Services.HardDelete;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class TenderServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly Mock<INotificationService> _notifications;
    private readonly TenderService _sut;
    private readonly ICrmHardDeletePlanService _hardDeletePlans;
    private readonly int _customerId;
    private readonly int _projectId;
    private readonly int _userId;

    public TenderServiceTests()
    {
        _db = DbContextFactory.Create();
        _notifications = new Mock<INotificationService>();
        var hardDelete = HardDeleteTestServices.Create(
            _db, Mock.Of<IProjectDocumentStagingService>());
        _hardDeletePlans = hardDelete.CrmPlans;
        _sut = new TenderService(
            _db,
            _notifications.Object,
            NullLogger<TenderService>.Instance,
            hardDelete.CrmPlans,
            hardDelete.Operations,
            new TenderStageEmails(
                new ApprovalEmailService(_db, Mock.Of<IEmailService>(), _notifications.Object,
                    NullLogger<ApprovalEmailService>.Instance),
                Mock.Of<Microsoft.AspNetCore.Http.IHttpContextAccessor>(a => a.HttpContext == RequestWithOrigin()),
                NullLogger<TenderStageEmails>.Instance),
            new PermissionService(_db));

        // Seed a bare-minimum user + customer + master-data checklist so
        // the create-path can succeed without touching production seeders.
        var tenderPermission = new Permission { Module = "crm.tenders", Action = "manage" };
        var tenderRole = new Role { Code = "TENDER_TEST", Name = "Tender Test", IsActive = true };
        tenderRole.RolePermissions.Add(new RolePermission
        {
            Role = tenderRole,
            Permission = tenderPermission,
        });
        foreach (var code in new[] { "crm.tenders.view", "work.packages.progress" })
        {
            var separator = code.LastIndexOf('.');
            tenderRole.RolePermissions.Add(new RolePermission
            {
                Role = tenderRole,
                Permission = new Permission { Module = code[..separator], Action = code[(separator + 1)..] },
            });
        }
        var user = new ApplicationUser
        {
            PhoneNumber = "0900000000",
            FullName = "Sale Tester",
            Email = "sale.test@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
            RoleEntity = tenderRole,
        };
        _db.Users.Add(user);
        var customer = new Customer { Name = "ACME Corp", Type = CustomerType.Company, SourceCode = "referral" };
        _db.Customers.Add(customer);
        _db.MasterDataOptions.AddRange(
            new MasterDataOption { Category = "tender_plan_section", Code = "TECHNICAL", Name = "Technical", IsActive = true },
            new MasterDataOption { Category = "tender_checklist_default", Code = "capability", Name = "Hồ sơ năng lực", IsActive = true, SortOrder = 1 },
            new MasterDataOption { Category = "tender_checklist_default", Code = "legal", Name = "Hồ sơ pháp nhân", IsActive = true, SortOrder = 2 },
            new MasterDataOption { Category = "tender_checklist_default", Code = "boq", Name = "BOQ", IsActive = true, SortOrder = 3 },
            new MasterDataOption { Category = "tender_checklist_default", Code = "inactive", Name = "Skipped", IsActive = false, SortOrder = 9 }
        );
        _db.SaveChanges();
        _customerId = customer.Id;
        var project = new OperationalProject
        {
            Code = "PJ-TENDER-TEST",
            Name = "Dự án kiểm thử đấu thầu",
            CustomerId = customer.Id,
            Status = OperationalProjectStatus.Planning,
        };
        _db.OperationalProjects.Add(project);
        _db.SaveChanges();
        _projectId = project.Id;
        _userId = user.Id;
    }

    public void Dispose() => _db.Dispose();

    private CreateTenderRequest ValidCreate(DateTime? deadline = null) => new()
    {
        Name = "Gói thầu số 1",
        CustomerId = _customerId,
        OperationalProjectId = _projectId,
        OpeningDate = DateTime.UtcNow.AddDays(7),
        InvitationReceivedAt = DateTime.UtcNow.AddDays(-1),
        InvitationSource = "Cổng đấu thầu quốc gia",
        InvitationReceivedByUserId = _userId,
        SubmissionDeadline = deadline ?? DateTime.UtcNow.AddDays(14),
        PreparerUserId = _userId,
        InfoSource = "Website",
        Note = "Ghi chú",
    };

    [Fact]
    public async Task Update_ChecksProjectScopeOnlyWhenProjectChanges()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var scopeChecks = 0;
        Task<bool> CannotSeeProject(int _)
        {
            scopeChecks++;
            return Task.FromResult(false);
        }

        var updated = await _sut.UpdateAsync(created.Id,
            new() { OperationalProjectId = _projectId, Note = "Keep existing project" },
            _userId, canViewNewProject: CannotSeeProject);
        Assert.Equal("Keep existing project", updated!.Note);
        Assert.Equal(0, scopeChecks);

        Assert.Null(await _sut.UpdateAsync(created.Id, new() { OperationalProjectId = _projectId + 1 },
            _userId, canViewNewProject: CannotSeeProject));
        Assert.Equal(1, scopeChecks);
    }

    // ---------------- Create ----------------

    [Fact]
    public async Task Statistics_PeriodUsesTheDisplayTimeZone()
    {
        _db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = "Etc/GMT+12" });
        // 08:00 on 31 August at UTC-12, already 1 September in Vietnam.
        _db.TenderSubmissions.Add(new TenderSubmission
        {
            TenderId = 1,
            Sequence = 1,
            SubmittedAt = new DateTime(2026, 8, 31, 20, 0, 0, DateTimeKind.Utc),
        });
        _db.Tenders.Add(new Tender { Id = 1, Status = TenderStatus.Won });
        await _db.SaveChangesAsync();

        var august = await _sut.StatisticsAsync(new TenderStatisticsParams
        {
            FromDate = new DateOnly(2026, 8, 1),
            ToDate = new DateOnly(2026, 8, 31),
        });

        Assert.Equal(1, august.SubmittedCount);
    }

    [Fact]
    public async Task CreateAsync_HappyPath_AllocatesCodeAndDefaultChecklist()
    {
        var resp = await _sut.CreateAsync(ValidCreate(), _userId);

        Assert.StartsWith($"TD-{DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).Year}-", resp.Code);
        Assert.EndsWith("-0001", resp.Code);
        Assert.Equal("Preparing", resp.Status);
        // Should have 3 checklist items (only active master-data rows).
        Assert.Equal(3, resp.ChecklistItems.Count);
        Assert.Equal(0, resp.ChecklistCompletionPercent);
        Assert.False(resp.IsDeadlineImminent); // 14 days out
    }

    [Fact]
    public async Task CreateAsync_DeadlineInPast_Throws()
    {
        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.CreateAsync(ValidCreate(deadline: DateTime.UtcNow.AddDays(-1)), _userId));
    }

    [Fact]
    public async Task CreateAsync_UnknownCustomer_Throws()
    {
        var req = ValidCreate();
        req.CustomerId = 9999;
        await Assert.ThrowsAsync<TenderOperationException>(() => _sut.CreateAsync(req, _userId));
    }

    [Fact]
    public async Task CreateAsync_WithOnlyCustomerAndNameLeavesOptionalFieldsEmpty()
    {
        var created = await _sut.CreateAsync(new CreateTenderRequest { CustomerId = _customerId, Name = "Tender" }, _userId);

        Assert.Null(created.OperationalProjectId);
        Assert.Null(created.SubmissionDeadline);
        Assert.Null(created.InvitationReceivedAt);
        Assert.Null(created.InvitationReceivedByUserId);
        Assert.Null(created.PreparerUserId);
        Assert.False(created.IsDeadlineImminent);
    }

    [Fact]
    public async Task CreateAsync_ProjectForDifferentCustomer_ThrowsAndCreatesNothing()
    {
        var otherProject = new OperationalProject
        {
            Code = "PJ-OTHER-001",
            Name = "Dự án khách hàng khác",
            Customer = new Customer { Name = "Khách hàng khác", Type = CustomerType.Company },
            Status = OperationalProjectStatus.Planning,
        };
        _db.OperationalProjects.Add(otherProject);
        await _db.SaveChangesAsync();
        var req = ValidCreate();
        req.OperationalProjectId = otherProject.Id;

        var error = await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.CreateAsync(req, _userId));

        Assert.Contains("không thuộc khách hàng", error.Message);
        Assert.Empty(await _db.Tenders.ToListAsync());
    }

    [Fact]
    public async Task UpdateAsync_UnknownPreparer_Throws()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.UpdateAsync(created.Id, new UpdateTenderRequest { PreparerUserId = 9999 }, _userId));
    }

    [Fact]
    public async Task CreateAsync_AllocatesSequentialCodesPerYear()
    {
        var a = await _sut.CreateAsync(ValidCreate(), _userId);
        var b = await _sut.CreateAsync(ValidCreate(), _userId);
        Assert.EndsWith("-0001", a.Code);
        Assert.EndsWith("-0002", b.Code);
    }

    [Fact]
    public async Task CreateAsync_AfterADeletedTender_ContinuesFromHighestCode()
    {
        // The demo database held TD-0001..0005 and TD-0007..0010: counting rows
        // produced TD-0010 again and every new tender was rejected.
        var created = new List<TenderResponse>();
        for (var i = 0; i < 10; i++) created.Add(await _sut.CreateAsync(ValidCreate(), _userId));
        var sixth = await _db.Tenders.SingleAsync(t => t.Id == created[5].Id);
        _db.Tenders.Remove(sixth);
        await _db.SaveChangesAsync();

        var next = await _sut.CreateAsync(ValidCreate(), _userId);

        Assert.Equal($"TD-{DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).Year}-0011", next.Code);
        Assert.Equal(10, await _db.Tenders.CountAsync());
    }

    [Fact]
    public async Task CreateAsync_DoesNotNotifyAnUnassignedPreparer()
    {
        await _sut.CreateAsync(new CreateTenderRequest { CustomerId = _customerId, Name = "Tender" }, _userId);
        _notifications.Verify(n => n.CreateAsync(It.IsAny<int>(), "crm.tenders.assigned",
            It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task AssignPreparer_NotificationGivesTheDeadlineInTheDisplayZone()
    {
        var deadline = DateTime.UtcNow.Date.AddDays(14).AddHours(23);

        var created = await _sut.CreateAsync(ValidCreate(deadline: deadline), _userId);
        await _sut.UpdateAsync(created.Id, new UpdateTenderRequest { PreparerUserId = _userId }, _userId);

        // The default display zone is Vietnam, seven hours ahead of the stored instant (issue #841).
        _notifications.Verify(n => n.CreateAsync(_userId, "crm.tenders.assigned", It.IsAny<string>(),
            It.Is<string?>(body => body!.Contains($"{deadline.AddHours(7):dd/MM/yyyy HH:mm}")),
            It.IsAny<string?>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_ImmimentDeadlineFlagged()
    {
        var resp = await _sut.CreateAsync(ValidCreate(deadline: DateTime.UtcNow.AddDays(2)), _userId);
        Assert.True(resp.IsDeadlineImminent);
    }

    [Fact]
    public async Task GetAsync_ASubmittedTender_HasNoDeadlineWarning()
    {
        // Issue #846: the file is in, so the deadline can no longer be missed.
        var created = await _sut.CreateAsync(ValidCreate(deadline: DateTime.UtcNow.AddDays(2)), _userId);
        await SetTenderStatusAsync(created.Id, TenderStatus.Submitted);

        var tender = await _sut.GetAsync(created.Id);

        Assert.False(tender!.IsDeadlineImminent);
    }

    // ---------------- Update ----------------

    [Fact]
    public async Task UpdateAsync_WhilePreparing_UpdatesAllEditableFields()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var newDeadline = DateTime.UtcNow.AddDays(30);
        var updated = await _sut.UpdateAsync(created.Id, new UpdateTenderRequest
        {
            Name = "Gói thầu số 1 - v2",
            OpeningDate = DateTime.UtcNow.AddDays(21),
            SubmissionDeadline = newDeadline,
            PreparerUserId = _userId,
            InfoSource = "Referral",
            Note = "Updated note",
        }, _userId);

        Assert.NotNull(updated);
        Assert.Equal("Gói thầu số 1 - v2", updated!.Name);
        Assert.Equal("Updated note", updated.Note);
        Assert.Equal(newDeadline, updated.SubmissionDeadline!.Value, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task UpdateAsync_WhilePreparing_RejectsBlankNameAndPreservesTender()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);

        await Assert.ThrowsAsync<TenderOperationException>(() => _sut.UpdateAsync(created.Id, new UpdateTenderRequest
        {
            Name = "   ",
            SubmissionDeadline = DateTime.UtcNow.AddDays(30),
            PreparerUserId = _userId,
        }, _userId));

        var saved = await _db.Tenders.AsNoTracking().SingleAsync(tender => tender.Id == created.Id);
        Assert.Equal(created.Name, saved.Name);
        Assert.Equal(created.SubmissionDeadline, saved.SubmissionDeadline);
    }

    [Fact]
    public async Task UpdateAsync_AfterSubmitted_OnlyNoteChanges()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        // Simulate a submitted tender.
        var raw = await _db.Tenders.FirstAsync(t => t.Id == created.Id);
        raw.Status = TenderStatus.Submitted;
        await _db.SaveChangesAsync();

        var futureDeadline = DateTime.UtcNow.AddDays(30);
        var updated = await _sut.UpdateAsync(created.Id, new UpdateTenderRequest
        {
            Name = "Bị bỏ qua",
            SubmissionDeadline = futureDeadline,
            PreparerUserId = null,
            InfoSource = "Bị bỏ qua",
            Note = "Only this changes",
        }, _userId);

        Assert.NotNull(updated);
        Assert.Equal(created.Name, updated!.Name);                        // name unchanged
        Assert.Equal(created.SubmissionDeadline, updated.SubmissionDeadline); // deadline unchanged
        Assert.Equal(created.PreparerUserId, updated.PreparerUserId);
        Assert.Equal(created.InfoSource, updated.InfoSource);
        Assert.Equal("Only this changes", updated.Note);
    }

    [Fact]
    public async Task UpdateAsync_ReassigningPreparer_FiresNotification()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        _notifications.Invocations.Clear();

        // Create a second user to reassign to.
        var newUser = new ApplicationUser
        {
            PhoneNumber = "0900000001",
            FullName = "Other Sale",
            Email = "other.sale@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(newUser);
        await _db.SaveChangesAsync();

        await _sut.UpdateAsync(created.Id, new UpdateTenderRequest
        {
            Name = created.Name,
            SubmissionDeadline = created.SubmissionDeadline,
            PreparerUserId = newUser.Id,
            Note = created.Note,
        }, _userId);

        _notifications.Verify(n => n.CreateAsync(newUser.Id, "crm.tenders.assigned",
            It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_UnknownId_ReturnsNull()
    {
        var updated = await _sut.UpdateAsync(999, new UpdateTenderRequest
        {
            Name = "x",
            SubmissionDeadline = DateTime.UtcNow.AddDays(5),
        }, _userId);
        Assert.Null(updated);
    }

    // ---------------- Delete ----------------

    [Fact]
    public async Task DeleteAsync_Preparing_RemovesOwnedGraphAndUnlinksOpportunity()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var revision = new TenderEstimateRevision
        {
            TenderId = created.Id,
            VersionNumber = 1,
            SourceFileName = "estimate.csv",
            SourceSha256 = new string('a', 64),
            ImportedByUserId = _userId,
            ImportedAt = DateTime.UtcNow,
        };
        revision.Lines.Add(new TenderEstimateLine
        {
            ItemCode = "A-1",
            Description = "Owned line",
            Unit = "item",
            Quantity = 1,
        });
        var preservedTarget = new Opportunity
        {
            Name = "Tender outbound target",
            CustomerId = _customerId,
            OperationalProjectId = _projectId,
            OwnerUserId = _userId,
        };
        var unlinkedOpportunity = new Opportunity
        {
            Name = "Inbound tender reference",
            CustomerId = _customerId,
            OwnerUserId = _userId,
            WonTenderId = created.Id,
        };
        _db.TenderEstimateRevisions.Add(revision);
        _db.Opportunities.AddRange(preservedTarget, unlinkedOpportunity);
        await _db.SaveChangesAsync();
        var tender = await _db.Tenders.SingleAsync(item => item.Id == created.Id);
        tender.WonOpportunityId = preservedTarget.Id;
        await _db.SaveChangesAsync();
        await ArchiveAsync(created.Id);
        var impact = await _sut.GetDeletionImpactAsync(created.Id);

        var result = await _sut.DeleteAsync(created.Id, Confirm(impact!), _userId);

        Assert.True(result!.IsComplete);
        Assert.False(await _db.Tenders.AnyAsync(t => t.Id == created.Id));
        Assert.False(await _db.TenderChecklistItems.AnyAsync(i => i.TenderId == created.Id));
        Assert.False(await _db.TenderEstimateRevisions.AnyAsync(i => i.TenderId == created.Id));
        Assert.False(await _db.TenderEstimateLines.AnyAsync(i => i.RevisionId == revision.Id));
        Assert.Null((await _db.Opportunities.AsNoTracking()
            .SingleAsync(item => item.Id == unlinkedOpportunity.Id)).WonTenderId);
        Assert.True(await _db.Opportunities.AnyAsync(item => item.Id == preservedTarget.Id));
        Assert.True(await _db.Customers.AnyAsync(c => c.Id == _customerId));
        Assert.True(await _db.Users.AnyAsync(u => u.Id == _userId));
    }

    [Fact]
    public async Task DeleteAsync_SeededTenderCodeRecordsExactDeletionTombstone()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var tender = await _db.Tenders.SingleAsync(item => item.Id == created.Id);
        tender.Code = "TD-SAMPLE-999";
        await _db.SaveChangesAsync();
        await ArchiveAsync(created.Id);
        var impact = await _sut.GetDeletionImpactAsync(created.Id);

        var result = await _sut.DeleteAsync(created.Id, Confirm(impact!), _userId);

        Assert.True(result!.IsComplete);
        var tombstone = await _db.SeededRootDeletions.SingleAsync(item =>
            item.ResourceType == EntityTypes.Tender && item.ResourceKey == "TD-SAMPLE-999");
        Assert.Equal(_userId, tombstone.DeletedByUserId);
    }

    [Fact]
    public async Task DeletionImpact_IncludesOwnedIdsLocalFileAndReferenceOnlyCapability()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var capability = new CapabilityDocument
        {
            Name = "Shared capability",
            TagCode = "capability",
            FilePath = "/files/capability/shared.pdf",
            OriginalFileName = "shared.pdf",
            FileSize = 100,
            ContentType = "application/pdf",
        };
        _db.CapabilityDocuments.Add(capability);
        await _db.SaveChangesAsync();
        var checklist = await _db.TenderChecklistItems
            .Where(item => item.TenderId == created.Id)
            .OrderBy(item => item.Id)
            .Take(2)
            .ToListAsync();
        checklist[0].FilePath = "/files/tenders/owned.pdf";
        checklist[0].OriginalFileName = "owned.pdf";
        checklist[1].FilePath = capability.FilePath;
        checklist[1].OriginalFileName = capability.OriginalFileName;
        checklist[1].CapabilityDocumentId = capability.Id;
        await _db.SaveChangesAsync();

        var plan = await _hardDeletePlans.ForTenderAsync(created.Id);

        Assert.NotNull(plan);
        Assert.Contains(plan!.Items, item => item.Kind == HardDeleteItemKind.LocalFile &&
            item.ActionIdentifier == "/files/tenders/owned.pdf");
        Assert.DoesNotContain(plan.Items, item => item.ActionIdentifier == capability.FilePath);
        Assert.Contains(plan.Impact.Items, item => item.Key == "tender.capabilityDocuments" &&
            item.Action == "Unlink" && item.Examples.Contains(capability.Id.ToString()));
    }

    [Fact]
    public async Task ForTenderAsync_ImpactLinksToTenderCapabilityQueryAndOpportunityDetails()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var capability = new CapabilityDocument
        {
            Name = "Linked capability",
            TagCode = "capability",
            FilePath = "/files/capability/linked.pdf",
            OriginalFileName = "linked.pdf",
            FileSize = 100,
            ContentType = "application/pdf",
        };
        var opportunity = new Opportunity
        {
            Name = "Winning opportunity",
            CustomerId = _customerId,
            WonTenderId = created.Id,
        };
        _db.AddRange(capability, opportunity);
        await _db.SaveChangesAsync();
        var checklist = await _db.TenderChecklistItems.FirstAsync(item => item.TenderId == created.Id);
        checklist.CapabilityDocumentId = capability.Id;
        checklist.FilePath = capability.FilePath;
        created.WonOpportunityId = opportunity.Id;
        await _db.SaveChangesAsync();

        var plan = (await _hardDeletePlans.ForTenderAsync(created.Id))!;

        var checklistItem = Assert.Single(plan.Impact.Items, item => item.Key == "tender.checklistItems");
        Assert.Equal($"/admin/tenders/{created.Id}", checklistItem.ResolutionUrl);
        Assert.Contains(checklistItem.ResolutionLinks, link => link.Url == $"/admin/tenders/{created.Id}");
        var capabilityItem = Assert.Single(plan.Impact.Items, item => item.Key == "tender.capabilityDocuments");
        Assert.Equal(DeletionImpactActions.Unlink, capabilityItem.Action);
        Assert.Contains(capabilityItem.ResolutionLinks, link =>
            link.Label == capability.Name &&
            link.Url == $"/admin/capability-documents?documentId={capability.Id}");
        var opportunityItem = Assert.Single(plan.Impact.Items, item => item.Key == "tender.winningOpportunities");
        Assert.Equal(DeletionImpactActions.Unlink, opportunityItem.Action);
        Assert.Contains(opportunityItem.ResolutionLinks, link =>
            link.Label == opportunity.Name && link.Url == $"/admin/opportunities/{opportunity.Id}");
    }

    [Fact]
    public async Task DeleteAsync_UnmanagedChecklistFile_BlocksAndPreservesTender()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var checklistItem = await _db.TenderChecklistItems
            .FirstAsync(item => item.TenderId == created.Id);
        checklistItem.FilePath = "/files/contracts/unmanaged-tender.pdf";
        checklistItem.OriginalFileName = "unmanaged-tender.pdf";
        await _db.SaveChangesAsync();

        await ArchiveAsync(created.Id);
        var impact = await _sut.GetDeletionImpactAsync(created.Id);

        Assert.NotNull(impact);
        Assert.False(impact!.CanDelete);
        Assert.Contains(impact.Items, item => item.Key == "tender.fileBlockers" &&
            item.Action == "Block" &&
            item.Examples.Contains($"{checklistItem.Id}:{checklistItem.FilePath}"));
        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.DeleteAsync(created.Id, Confirm(impact), _userId));
        Assert.True(await _db.Tenders.AnyAsync(item => item.Id == created.Id));
        Assert.True(await _db.TenderChecklistItems.AnyAsync(item => item.Id == checklistItem.Id));
        Assert.False(await _db.HardDeleteOperations.AnyAsync(item =>
            item.ResourceType == EntityTypes.Tender && item.ResourceId == created.Id.ToString()));
    }

    [Fact]
    public async Task DeleteAsync_WhenPlanChanges_RejectsAndPreservesTender()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await ArchiveAsync(created.Id);
        var impact = await _sut.GetDeletionImpactAsync(created.Id);
        using (_db.AllowArchivedChanges())
        {
            _db.TenderChecklistItems.Add(new TenderChecklistItem
            {
                TenderId = created.Id,
                Title = "Added after preview",
                SortOrder = 99,
            });
            await _db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<DeletionPlanChangedException>(() =>
            _sut.DeleteAsync(created.Id, Confirm(impact!), _userId));

        Assert.True(await _db.Tenders.AnyAsync(item => item.Id == created.Id));
        Assert.Equal(4, await _db.TenderChecklistItems.CountAsync(item => item.TenderId == created.Id));
    }

    [Fact]
    public async Task DeleteAsync_InvalidConfirmation_RejectsAndPreservesTender()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await ArchiveAsync(created.Id);
        var impact = await _sut.GetDeletionImpactAsync(created.Id);
        var request = Confirm(impact!);
        request.Confirmation = "WRONG";

        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.DeleteAsync(created.Id, request, _userId));

        Assert.True(await _db.Tenders.AnyAsync(item => item.Id == created.Id));
        Assert.True(await _db.TenderChecklistItems.AnyAsync(item => item.TenderId == created.Id));
    }

    [Fact]
    public async Task DeleteAsync_ConfirmationWithSurroundingWhitespace_RejectsAndPreservesTender()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await ArchiveAsync(created.Id);
        var impact = await _sut.GetDeletionImpactAsync(created.Id);
        var request = Confirm(impact!);
        request.Confirmation = $" {request.Confirmation} ";

        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.DeleteAsync(created.Id, request, _userId));

        Assert.True(await _db.Tenders.AnyAsync(item => item.Id == created.Id));
        Assert.True(await _db.TenderChecklistItems.AnyAsync(item => item.TenderId == created.Id));
    }

    [Theory]
    [InlineData(TenderStatus.Submitted)]
    [InlineData(TenderStatus.Won)]
    [InlineData(TenderStatus.Lost)]
    [InlineData(TenderStatus.Cancelled)]
    public async Task DeleteAsync_NonPreparing_IsRejectedAndPreservesData(TenderStatus status)
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var raw = await _db.Tenders.FirstAsync(t => t.Id == created.Id);
        raw.Status = status;
        var opportunity = new Opportunity
        {
            Name = "Preserved winning opportunity",
            CustomerId = _customerId,
            OwnerUserId = _userId,
            WonTenderId = created.Id,
        };
        _db.Opportunities.Add(opportunity);
        await _db.SaveChangesAsync();

        await ArchiveAsync(created.Id);
        var impact = await _sut.GetDeletionImpactAsync(created.Id);
        Assert.False(impact!.CanDelete);
        Assert.Contains(impact.Items, item => item.Key == "tender.status" && item.Action == "Block");

        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.DeleteAsync(created.Id, Confirm(impact), _userId));
        Assert.True(await _db.Tenders.AnyAsync(t => t.Id == created.Id));
        Assert.True(await _db.TenderChecklistItems.AnyAsync(i => i.TenderId == created.Id));
        Assert.True(await _db.Opportunities.AnyAsync(item => item.Id == opportunity.Id));
        Assert.Equal(created.Id, (await _db.Opportunities.FindAsync(opportunity.Id))!.WonTenderId);
        Assert.True(await _db.Customers.AnyAsync(c => c.Id == _customerId));
        Assert.True(await _db.Users.AnyAsync(u => u.Id == _userId));
    }

    [Fact]
    public async Task DeleteAsync_UnknownId_ReturnsNull()
    {
        Assert.Null(await _sut.DeleteAsync(999, new ConfirmDeletionRequest
        {
            PlanToken = new string('a', 64),
            Confirmation = "TD-404",
        }, _userId));
    }

    private static ConfirmDeletionRequest Confirm(NihomeBackend.Models.DTOs.Responses.DeletionImpactResponse impact) =>
        new()
        {
            PlanToken = impact.PlanToken,
            Confirmation = impact.RequiredConfirmation,
        };

    // ---------------- List ----------------

    [Fact]
    public async Task ListAsync_DefaultsToDeadlineAscending()
    {
        var a = await _sut.CreateAsync(ValidCreate(deadline: DateTime.UtcNow.AddDays(20)), _userId);
        var b = await _sut.CreateAsync(ValidCreate(deadline: DateTime.UtcNow.AddDays(5)), _userId);

        var list = await _sut.ListAsync(new TenderListParams { PageSize = 50 });
        Assert.Equal(2, list.Total);
        Assert.Equal(b.Id, list.Items[0].Id); // shorter deadline first
        Assert.Equal(a.Id, list.Items[1].Id);
    }

    [Fact]
    public async Task ListAsync_FiltersByStatusAndSearch()
    {
        await _sut.CreateAsync(ValidCreate(), _userId);
        var deadline = DateTime.UtcNow.AddDays(30);
        await _sut.CreateAsync(new CreateTenderRequest
        {
            Name = "Nhà máy Alpha",
            CustomerId = _customerId,
            OperationalProjectId = _projectId,
            InvitationReceivedAt = DateTime.UtcNow.AddDays(-1),
            InvitationSource = "Email khách hàng",
            InvitationReceivedByUserId = _userId,
            PreparerUserId = _userId,
            SubmissionDeadline = deadline,
        }, _userId);

        var searched = await _sut.ListAsync(new TenderListParams { Search = "Alpha" });
        Assert.Single(searched.Items);
        Assert.Contains("Alpha", searched.Items[0].Name);

        var preparing = await _sut.ListAsync(new TenderListParams { Status = "Preparing" });
        Assert.Equal(2, preparing.Total);

        var submitted = await _sut.ListAsync(new TenderListParams { Status = "Submitted" });
        Assert.Equal(0, submitted.Total);
    }

    // ---------------- NIH-97 Checklist inline-edit ----------------

    [Fact]
    public async Task UpdateChecklistItemAsync_ChangesStatus()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var itemId = created.ChecklistItems.Single(item => item.TemplateCode == "boq").Id;
        var stored = await _db.TenderChecklistItems.SingleAsync(item => item.Id == itemId);
        stored.FilePath = "/files/tenders/project-boq.xlsx";
        stored.OriginalFileName = "project-boq.xlsx";
        await _db.SaveChangesAsync();

        var updated = await _sut.UpdateChecklistItemAsync(created.Id, itemId, new UpdateTenderChecklistItemRequest
        {
            Status = "Done",
        }, _userId);

        Assert.NotNull(updated);
        var it = updated!.ChecklistItems.First(i => i.Id == itemId);
        Assert.Equal("Done", it.Status);
        // 1 of 3 done → 33%
        Assert.Equal(33, updated.ChecklistCompletionPercent);
    }

    [Fact]
    public async Task UpdateChecklistItemAsync_CompletedWithoutRequiredEvidence_Throws()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var itemId = created.ChecklistItems.Single(item => item.TemplateCode == "boq").Id;

        var error = await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.UpdateChecklistItemAsync(created.Id, itemId,
                new UpdateTenderChecklistItemRequest { Status = "Done" }, _userId));

        Assert.Contains("file tải riêng", error.Message);
        var stored = await _db.TenderChecklistItems.AsNoTracking().SingleAsync(item => item.Id == itemId);
        Assert.Equal(TenderChecklistItemStatus.NotStarted, stored.Status);
    }

    [Fact]
    public async Task UpdateChecklistItemAsync_ClearsOwnerOnDemand()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var itemId = created.ChecklistItems[0].Id;

        await _sut.UpdateChecklistItemAsync(created.Id, itemId, new UpdateTenderChecklistItemRequest
        {
            OwnerUserId = _userId,
        }, _userId);

        var afterClear = await _sut.UpdateChecklistItemAsync(created.Id, itemId, new UpdateTenderChecklistItemRequest
        {
            ClearOwner = true,
        }, _userId);
        Assert.Null(afterClear!.ChecklistItems.First(i => i.Id == itemId).OwnerUserId);
    }

    [Fact]
    public async Task UpdateChecklistItemAsync_AssignsEligibleOwnerAndNotifiesOnce()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var itemId = created.ChecklistItems[0].Id;

        var updated = await _sut.UpdateChecklistItemAsync(created.Id, itemId,
            new UpdateTenderChecklistItemRequest { OwnerUserId = _userId }, _userId);
        await _sut.UpdateChecklistItemAsync(created.Id, itemId,
            new UpdateTenderChecklistItemRequest { OwnerUserId = _userId }, _userId);

        Assert.Equal(_userId, updated!.ChecklistItems.Single(item => item.Id == itemId).OwnerUserId);
        _notifications.Verify(service => service.NotifyFromTemplateAsync(
            _userId,
            "tender.checklist.assigned",
            It.Is<IDictionary<string, string>>(data =>
                data["tenderCode"] == created.Code && data["itemTitle"] == created.ChecklistItems[0].Title),
            EntityTypes.Tender,
            created.Id,
            $"/admin/tenders/{created.Id}",
            "vi"), Times.Once);
    }

    [Fact]
    public async Task UpdateChecklistItemAsync_RejectsIneligibleOwnerWithoutChangingItem()
    {
        var inactive = new ApplicationUser
        {
            PhoneNumber = "0900000001",
            FullName = "Inactive Tender User",
            Email = "inactive.tender@example.com",
            Role = UserRole.USER,
            IsActive = false,
            PasswordHash = "x",
        };
        _db.Users.Add(inactive);
        await _db.SaveChangesAsync();
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var itemId = created.ChecklistItems[0].Id;

        await Assert.ThrowsAsync<TenderOperationException>(() => _sut.UpdateChecklistItemAsync(
            created.Id, itemId, new UpdateTenderChecklistItemRequest { OwnerUserId = inactive.Id }, _userId));

        Assert.Null((await _db.TenderChecklistItems.AsNoTracking().SingleAsync(item => item.Id == itemId)).OwnerUserId);
        _notifications.Verify(service => service.NotifyFromTemplateAsync(
            It.IsAny<int>(), It.IsAny<string>(), It.IsAny<IDictionary<string, string>?>(),
            It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateChecklistItemAsync_ValidatesInternalDeadlineBoundaries()
    {
        var created = await _sut.CreateAsync(ValidCreate(DateTime.UtcNow.Date.AddDays(14)), _userId);
        var itemId = created.ChecklistItems[0].Id;
        var sameSubmissionDay = DateTime.Parse(created.SubmissionDeadline!.Value.ToString("yyyy-MM-dd"));

        var accepted = await _sut.UpdateChecklistItemAsync(created.Id, itemId,
            new UpdateTenderChecklistItemRequest { InternalDeadline = sameSubmissionDay }, _userId);
        Assert.Equal(sameSubmissionDay, accepted!.ChecklistItems.Single(item => item.Id == itemId).InternalDeadline);

        await Assert.ThrowsAsync<TenderOperationException>(() => _sut.UpdateChecklistItemAsync(
            created.Id, itemId,
            new UpdateTenderChecklistItemRequest { InternalDeadline = sameSubmissionDay.AddDays(1) }, _userId));
        await Assert.ThrowsAsync<TenderOperationException>(() => _sut.UpdateChecklistItemAsync(
            created.Id, itemId,
            new UpdateTenderChecklistItemRequest { InternalDeadline = DateTime.UtcNow.Date.AddDays(-1) }, _userId));

        Assert.Equal(sameSubmissionDay,
            (await _db.TenderChecklistItems.AsNoTracking().SingleAsync(item => item.Id == itemId)).InternalDeadline);
    }

    [Fact]
    public async Task ListAssigneeOptionsAsync_ReturnsOnlyActiveTenderManagers()
    {
        var options = await _sut.ListAssigneeOptionsAsync();

        var option = Assert.Single(options);
        Assert.Equal(_userId, option.Id);
        Assert.Equal("Sale Tester", option.FullName);
    }

    [Fact]
    public async Task UpdateChecklistItemAsync_UnknownItem_ReturnsNull()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var res = await _sut.UpdateChecklistItemAsync(created.Id, 999_999,
            new UpdateTenderChecklistItemRequest { Status = "Done" }, _userId);
        Assert.Null(res);
    }

    [Fact]
    public async Task UpdateChecklistItemAsync_InvalidStatus_Throws()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var itemId = created.ChecklistItems[0].Id;
        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.UpdateChecklistItemAsync(created.Id, itemId,
                new UpdateTenderChecklistItemRequest { Status = "Whatever" }, _userId));
    }

    [Fact]
    public async Task ChecklistDeadline_MayFallOnTheSubmissionDayOfTheDisplayZone()
    {
        // 23:00 UTC on the deadline day is 06:00 of the next day in Vietnam (issue #841).
        var day = DateTime.UtcNow.Date.AddDays(10);
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        (await _db.Tenders.SingleAsync(x => x.Id == created.Id)).SubmissionDeadline = day.AddHours(23);
        await _db.SaveChangesAsync();

        var saved = await _sut.CreateChecklistItemAsync(created.Id,
            new CreateTenderChecklistItemRequest
            {
                SectionCode = "TECHNICAL",
                Title = "Thư bảo lãnh",
                InternalDeadline = day.AddDays(1)
            }, _userId);

        Assert.Contains(saved!.ChecklistItems, item => item.Title == "Thư bảo lãnh");
    }

    [Fact]
    public async Task CustomOptionalChecklist_CanBeMarkedNotApplicableAndDeleted()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var withCustom = await _sut.CreateChecklistItemAsync(created.Id,
            new CreateTenderChecklistItemRequest
            {
                SectionCode = "TECHNICAL",
                Title = "Bản vẽ phối cảnh theo yêu cầu HSMT",
                IsRequired = false,
            }, _userId);
        var custom = withCustom!.ChecklistItems.Single(item => item.TemplateCode is null);

        await Assert.ThrowsAsync<TenderOperationException>(() => _sut.UpdateChecklistItemAsync(
            created.Id, custom.Id,
            new UpdateTenderChecklistItemRequest { Status = "NotApplicable" }, _userId));

        var notApplicable = await _sut.UpdateChecklistItemAsync(created.Id, custom.Id,
            new UpdateTenderChecklistItemRequest
            {
                Status = "NotApplicable",
                NotApplicableReason = "HSMT không yêu cầu bản vẽ phối cảnh.",
            }, _userId);
        Assert.Equal("NotApplicable", notApplicable!.ChecklistItems.Single(item => item.Id == custom.Id).Status);

        var afterDelete = await _sut.DeleteChecklistItemAsync(created.Id, custom.Id, _userId);
        Assert.DoesNotContain(afterDelete!.ChecklistItems, item => item.Id == custom.Id);
        await Assert.ThrowsAsync<TenderOperationException>(() => _sut.DeleteChecklistItemAsync(
            created.Id, created.ChecklistItems[0].Id, _userId));
    }

    [Fact]
    public async Task AttachChecklistFileAsync_AutoCompletesUnfinishedRow()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var itemId = created.ChecklistItems.Single(item => item.TemplateCode == "boq").Id;
        var storedItem = await _db.TenderChecklistItems.SingleAsync(item => item.Id == itemId);
        storedItem.CapabilityDocumentId = 123;

        var updated = await _sut.AttachChecklistFileAsync(created.Id, itemId,
            "/files/tenders/cl-abc.pdf", "hs-nang-luc.pdf", _userId);

        Assert.NotNull(updated);
        var it = updated!.ChecklistItems.First(i => i.Id == itemId);
        Assert.Equal("/files/tenders/cl-abc.pdf", it.FilePath);
        Assert.Equal("hs-nang-luc.pdf", it.OriginalFileName);
        Assert.Equal("Done", it.Status);
        Assert.Null((await _db.TenderChecklistItems.AsNoTracking()
            .SingleAsync(item => item.Id == itemId)).CapabilityDocumentId);
    }

    [Fact]
    public async Task ChecklistEvidence_NewUploadCreatesRevisionAndRequiresIndependentVerification()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var itemId = created.ChecklistItems.Single(item => item.TemplateCode == "boq").Id;
        await _sut.AttachChecklistFileAsync(created.Id, itemId,
            "/files/tenders/rev-1.pdf", "rev-1.pdf", 100, "application/pdf",
            new string('a', 64), _userId);

        var selfVerify = await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.UpdateChecklistItemAsync(created.Id, itemId,
                new UpdateTenderChecklistItemRequest { Status = "Submitted" }, _userId));
        Assert.Equal("TENDER_CHECKLIST_SELF_VERIFY", selfVerify.Code);

        var verifier = new ApplicationUser
        {
            PhoneNumber = "0900000002",
            FullName = "Tender Verifier",
            Email = "tender.verifier@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
            RoleEntityId = _db.Users.Find(_userId)!.RoleEntityId,
        };
        _db.Users.Add(verifier);
        await _db.SaveChangesAsync();
        var verified = await _sut.UpdateChecklistItemAsync(created.Id, itemId,
            new UpdateTenderChecklistItemRequest { Status = "Submitted" }, verifier.Id);
        Assert.Equal(verifier.Id, verified!.ChecklistItems.Single(item => item.Id == itemId).VerifiedByUserId);

        var completedAt = verified.ChecklistItems.Single(item => item.Id == itemId).CompletedAt;
        await _sut.AttachChecklistFileAsync(created.Id, itemId,
            "/files/tenders/rev-2.pdf", "rev-2.pdf", 120, "application/pdf",
            new string('b', 64), verifier.Id);
        foreach (var invalid in new[] { _userId, verifier.Id })
        {
            var rejected = await Assert.ThrowsAsync<TenderOperationException>(() =>
                _sut.UpdateChecklistItemAsync(created.Id, itemId,
                    new UpdateTenderChecklistItemRequest { Status = "Submitted" }, invalid));
            Assert.Equal("TENDER_CHECKLIST_SELF_VERIFY", rejected.Code);
        }
        var evidence = await _db.TenderChecklistEvidence.AsNoTracking()
            .Where(item => item.ChecklistItemId == itemId).OrderBy(item => item.Revision).ToListAsync();
        Assert.Equal([1, 2], evidence.Select(item => item.Revision));
        Assert.Equal("/files/tenders/rev-1.pdf", evidence[0].FilePath);
        var current = await _db.TenderChecklistItems.AsNoTracking().SingleAsync(item => item.Id == itemId);
        Assert.Equal(TenderChecklistItemStatus.Done, current.Status);
        Assert.Null(current.VerifiedAt);
        Assert.Equal(completedAt, current.CompletedAt);
        Assert.Equal(evidence[1].Id, current.CurrentEvidenceId);
    }

    [Fact]
    public async Task AttachChecklistFileAsync_CapabilityItemRequiresSharedLibrary()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var itemId = created.ChecklistItems.Single(item => item.TemplateCode == "capability").Id;

        var error = await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.AttachChecklistFileAsync(created.Id, itemId,
                "/files/tenders/private-capability.pdf", "private-capability.pdf", _userId));

        Assert.Contains("thư viện dùng chung", error.Message);
        var item = await _db.TenderChecklistItems.AsNoTracking().SingleAsync(row => row.Id == itemId);
        Assert.Null(item.FilePath);
        Assert.Null(item.CapabilityDocumentId);
    }

    [Fact]
    public async Task AttachChecklistFromLibraryAsync_HappyPath()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var doc = new CapabilityDocument
        {
            Name = "ISO 9001",
            TagCode = "capability",
            FilePath = "/files/capability/abc.pdf",
            OriginalFileName = "iso-9001.pdf",
            FileSize = 1000,
            ContentType = "application/pdf",
            CurrentVersion = 1,
        };
        _db.CapabilityDocuments.Add(doc);
        _db.SaveChanges();

        var updated = await _sut.AttachChecklistFromLibraryAsync(created.Id,
            new AttachTenderChecklistFromLibraryRequest
            {
                Items =
                [
                    new AttachTenderChecklistFromLibraryItem
                    {
                        ChecklistItemId = created.ChecklistItems.Single(item => item.TemplateCode == "capability").Id,
                        CapabilityDocumentId = doc.Id,
                    }
                ],
            }, _userId);

        Assert.NotNull(updated);
        var capabilityItemId = created.ChecklistItems.Single(item => item.TemplateCode == "capability").Id;
        var it = updated!.ChecklistItems.First(i => i.Id == capabilityItemId);
        Assert.Equal("/files/capability/abc.pdf", it.FilePath);
        Assert.Equal("iso-9001.pdf", it.OriginalFileName);
        Assert.Equal("Done", it.Status);
        Assert.Equal(doc.Id, (await _db.TenderChecklistItems.AsNoTracking()
            .SingleAsync(item => item.Id == it.Id)).CapabilityDocumentId);
    }

    [Fact]
    public async Task AttachChecklistFromLibraryAsync_ProjectSpecificItem_Throws()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var boqItemId = created.ChecklistItems.Single(item => item.TemplateCode == "boq").Id;
        var doc = new CapabilityDocument
        {
            Name = "Hồ sơ năng lực dùng chung",
            TagCode = "capability",
            FilePath = "/files/capability/shared.pdf",
            OriginalFileName = "shared.pdf",
            FileSize = 1000,
            ContentType = "application/pdf",
            CurrentVersion = 1,
        };
        _db.CapabilityDocuments.Add(doc);
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.AttachChecklistFromLibraryAsync(created.Id,
                new AttachTenderChecklistFromLibraryRequest
                {
                    Items =
                    [
                        new AttachTenderChecklistFromLibraryItem
                        {
                            ChecklistItemId = boqItemId,
                            CapabilityDocumentId = doc.Id,
                        }
                    ],
                }, _userId));

        Assert.Contains("file riêng", error.Message);
        var item = await _db.TenderChecklistItems.AsNoTracking().SingleAsync(row => row.Id == boqItemId);
        Assert.Null(item.FilePath);
        Assert.Null(item.CapabilityDocumentId);
    }

    [Fact]
    public async Task AttachChecklistFromLibraryAsync_UnknownDoc_Throws()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.AttachChecklistFromLibraryAsync(created.Id, new AttachTenderChecklistFromLibraryRequest
            {
                Items =
                [
                    new AttachTenderChecklistFromLibraryItem
                    {
                        ChecklistItemId = created.ChecklistItems[0].Id,
                        CapabilityDocumentId = 9999,
                    }
                ],
            }, _userId));
    }

    [Fact]
    public async Task AttachChecklistFromLibraryAsync_ItemFromOtherTender_Throws()
    {
        var a = await _sut.CreateAsync(ValidCreate(), _userId);
        var b = await _sut.CreateAsync(ValidCreate(), _userId);
        var doc = new CapabilityDocument
        {
            Name = "X",
            TagCode = "capability",
            FilePath = "/files/capability/x.pdf",
            OriginalFileName = "x.pdf",
            FileSize = 1,
            ContentType = "application/pdf",
        };
        _db.CapabilityDocuments.Add(doc);
        _db.SaveChanges();

        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.AttachChecklistFromLibraryAsync(a.Id, new AttachTenderChecklistFromLibraryRequest
            {
                Items =
                [
                    new AttachTenderChecklistFromLibraryItem
                    {
                        ChecklistItemId = b.ChecklistItems[0].Id, // wrong tender
                        CapabilityDocumentId = doc.Id,
                    }
                ],
            }, _userId));
    }

    public static IEnumerable<object[]> TerminalChecklistMutations()
    {
        var statuses = new[] { TenderStatus.Won, TenderStatus.Lost, TenderStatus.Cancelled };
        var operations = new[] { "patch", "upload", "library" };
        return statuses.SelectMany(status => operations.Select(operation => new object[] { status, operation }));
    }

    [Theory]
    [MemberData(nameof(TerminalChecklistMutations))]
    public async Task ChecklistMutation_TerminalTender_ThrowsAndPreservesItem(
        TenderStatus status, string operation)
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var itemId = created.ChecklistItems[0].Id;
        var tender = await _db.Tenders.FirstAsync(item => item.Id == created.Id);
        tender.Status = status;

        var doc = new CapabilityDocument
        {
            Name = "Terminal test document",
            TagCode = "capability",
            FilePath = "/files/capability/terminal.pdf",
            OriginalFileName = "terminal.pdf",
            FileSize = 1,
            ContentType = "application/pdf",
        };
        _db.CapabilityDocuments.Add(doc);
        await _db.SaveChangesAsync();

        Task Act() => operation switch
        {
            "patch" => _sut.UpdateChecklistItemAsync(created.Id, itemId,
                new UpdateTenderChecklistItemRequest { Status = "Done" }, _userId),
            "upload" => _sut.AttachChecklistFileAsync(created.Id, itemId,
                "/files/tenders/blocked.pdf", "blocked.pdf", _userId),
            "library" => _sut.AttachChecklistFromLibraryAsync(created.Id,
                new AttachTenderChecklistFromLibraryRequest
                {
                    Items =
                    [
                        new AttachTenderChecklistFromLibraryItem
                        {
                            ChecklistItemId = itemId,
                            CapabilityDocumentId = doc.Id,
                        }
                    ],
                }, _userId),
            _ => throw new InvalidOperationException($"Unknown operation {operation}"),
        };

        await Assert.ThrowsAsync<TenderOperationException>(Act);

        var unchanged = await _db.TenderChecklistItems.AsNoTracking()
            .SingleAsync(item => item.Id == itemId);
        Assert.Equal(TenderChecklistItemStatus.NotStarted, unchanged.Status);
        Assert.Null(unchanged.FilePath);
        Assert.Null(unchanged.OriginalFileName);
    }

    [Fact]
    public async Task GetChecklistFileAsync_RequiresMatchingTenderAndItem()
    {
        var first = await _sut.CreateAsync(ValidCreate(), _userId);
        var second = await _sut.CreateAsync(ValidCreate(), _userId);
        var itemId = first.ChecklistItems.Single(item => item.TemplateCode == "boq").Id;
        await _sut.AttachChecklistFileAsync(first.Id, itemId,
            "/files/tenders/cl-owned.pdf", "owned.pdf", _userId);

        var file = await _sut.GetChecklistFileAsync(first.Id, itemId);

        Assert.NotNull(file);
        Assert.Equal("/files/tenders/cl-owned.pdf", file!.FilePath);
        Assert.Equal("owned.pdf", file.OriginalFileName);
        Assert.True(await _sut.IsChecklistFileAttachedAsync(
            first.Id, itemId, "/files/tenders/cl-owned.pdf"));
        Assert.False(await _sut.IsChecklistFileAttachedAsync(
            first.Id, itemId, "/files/tenders/other.pdf"));
        Assert.Null(await _sut.GetChecklistFileAsync(second.Id, itemId));
        Assert.Null(await _sut.GetChecklistFileAsync(first.Id, 999_999));
    }

    [Theory]
    [InlineData(false, "DOSSIER_REQUIRED")]
    [InlineData(true, "TENDER_SUBMISSION_DEADLINE_REQUIRED")]
    public async Task GateTwoAndSubmitUseTheSameRequiredDossierAndDeadlineRules(bool missingDeadline, string code)
    {
        var ready = await SeedReadyTenderAsync();
        var tender = await _db.Tenders.SingleAsync(item => item.Id == ready.Created.Id);
        if (missingDeadline) tender.SubmissionDeadline = null;
        else
            foreach (var item in await _db.TenderChecklistItems.Where(item => item.TenderId == tender.Id).ToListAsync())
                item.IsRequired = false;
        await _db.SaveChangesAsync();
        var approvers = await SeedGateTwoApproversAsync();

        var gate = await Assert.ThrowsAsync<TenderOperationException>(() => RequestGateTwoAsync(tender.Id, approvers.DeptHeadId));
        var submit = await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.SubmitAsync(tender.Id, new SubmitTenderRequest { SubmissionChannel = "Email" }, _userId));
        Assert.Equal(code, gate.Code);
        Assert.Equal(code, submit.Code);
    }

    [Theory]
    [InlineData(WorkPackageStatus.Cancelled)]
    [InlineData(WorkPackageStatus.Completed)]
    public async Task Submit_SnapshotsOptionalUnfinishedRowsAndAllowsNoOpenDepartmentPackages(WorkPackageStatus planStatus)
    {
        var ready = await SeedReadyTenderAsync();
        var tenderId = ready.Created.Id;
        var plan = await _db.DepartmentWorkPackages.SingleAsync(item => item.SourceTenderId == tenderId &&
            item.Purpose == WorkPackagePurpose.TenderPlanning);
        plan.Status = planStatus;
        var optional = await _db.TenderChecklistItems.FirstAsync(item => item.TenderId == tenderId && !item.IsRequired);
        optional.Status = TenderChecklistItemStatus.Preparing;
        optional.SectionCode = "TECHNICAL";
        optional.Note = "Optional but useful";
        optional.OwnerUserId = _userId;
        await _db.SaveChangesAsync();
        await PassGateTwoAsync(tenderId, await SeedGateTwoApproversAsync());

        var readiness = await _sut.GetReadinessAsync(tenderId, _userId);
        Assert.True(readiness!.CanSubmit);
        Assert.Contains(readiness.Warnings, item => item.ChecklistItemId == optional.Id);
        var response = await _sut.SubmitAsync(tenderId, new SubmitTenderRequest { SubmissionChannel = "Email" }, _userId);
        var captured = Assert.Single(response!.Submissions).Items.Single(row => row.ChecklistItemId == optional.Id);
        Assert.Equal("Preparing", captured.Status);
        Assert.Equal(optional.SectionCode, captured.SectionCode);
        Assert.Equal(optional.Note, captured.Note);
        Assert.Equal("Sale Tester", captured.OwnerName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequiredEditIsLockedWhileWaitingOrBetweenGateSteps(bool betweenSteps)
    {
        var ready = await SeedReadyTenderAsync();
        var tenderId = ready.Created.Id;
        var itemId = ready.Created.ChecklistItems.First(item => item.IsRequired).Id;
        var approvers = await SeedGateTwoApproversAsync();
        await RequestGateTwoAsync(tenderId, approvers.DeptHeadId);
        if (betweenSteps) await ApproveGateTwoAsync(tenderId, approvers.DeptHeadId);

        var error = await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.UpdateChecklistItemAsync(tenderId, itemId, new UpdateTenderChecklistItemRequest { IsRequired = false }, _userId));
        Assert.Equal("TENDER_GATE_TWO_CHECKLIST_LOCKED", error.Code);
        Assert.Empty(_db.AuditLogs.Where(row => row.Action == "tender.gate-two.reset"));
    }

    [Fact]
    public async Task RequiredEditAfterApprovalResetsBothStepsAndBlocksSubmission()
    {
        var ready = await SeedReadyTenderAsync();
        var tenderId = ready.Created.Id;
        var itemId = ready.Created.ChecklistItems.First(item => item.IsRequired).Id;
        await PassGateTwoAsync(tenderId, await SeedGateTwoApproversAsync());

        var updated = await _sut.UpdateChecklistItemAsync(tenderId, itemId,
            new UpdateTenderChecklistItemRequest { Note = "Updated required item" }, _userId);

        var tender = await _db.Tenders.SingleAsync(item => item.Id == tenderId);
        Assert.Null(tender.GateTwoCheckedAt);
        Assert.Null(tender.GateTwoCheckedByUserId);
        Assert.Null(tender.GateTwoApprovedAt);
        Assert.Null(tender.GateTwoApprovedByUserId);
        Assert.Equal("Updated required item", updated!.ChecklistItems.Single(item => item.Id == itemId).Note);
        Assert.Single(_db.AuditLogs.Where(row => row.Action == "tender.gate-two.reset"));
        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.SubmitAsync(tenderId, new SubmitTenderRequest { SubmissionChannel = "Email" }, _userId));
    }

    private sealed record ReadyTender(
        TenderResponse Created, DepartmentWorkTask TenderTask, DepartmentWorkTask Predecessor,
        DepartmentWorkPackage Finance, ApplicationUser Verifier);

    /// <summary>A tender at Nộp thầu with every submit condition met except the Cổng 2 approval.</summary>
    private async Task<ReadyTender> SeedReadyTenderAsync()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await _sut.CreateChecklistItemAsync(
            created.Id,
            new CreateTenderChecklistItemRequest
            {
                SectionCode = "TECHNICAL",
                Title = "Bản vẽ dự thầu kiến trúc",
                IsRequired = false,
            },
            _userId);
        var verifier = new ApplicationUser
        {
            PhoneNumber = "0900000001",
            FullName = "Independent Verifier",
            Email = "verifier@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(verifier);
        await _db.SaveChangesAsync();
        var checklist = await _db.TenderChecklistItems.Where(item => item.TenderId == created.Id).ToListAsync();
        foreach (var item in checklist)
        {
            item.Status = TenderChecklistItemStatus.Submitted;
            item.OwnerUserId = _userId;
            item.InternalDeadline = DateTime.UtcNow.Date.AddDays(2);
            item.FilePath = item.TemplateCode == "capability"
                ? "/files/capability/shared.pdf"
                : $"/files/tenders/{item.TemplateCode}.pdf";
            item.OriginalFileName = $"{item.TemplateCode}.pdf";
            if (item.TemplateCode == "capability") item.CapabilityDocumentId = 101;
            item.CompletedAt = DateTime.UtcNow.AddMinutes(-5);
            item.CompletedByUserId = _userId;
            item.VerifiedAt = DateTime.UtcNow;
            item.VerifiedByUserId = verifier.Id;
            var evidence = new TenderChecklistEvidence
            {
                ChecklistItem = item,
                Revision = 1,
                Source = item.TemplateCode == "capability"
                    ? TenderEvidenceSource.CapabilityLibrary : TenderEvidenceSource.DirectUpload,
                FilePath = item.FilePath,
                OriginalFileName = item.OriginalFileName,
                ContentType = "application/pdf",
                CapabilityDocumentId = item.CapabilityDocumentId,
                CapabilityDocumentVersion = item.CapabilityDocumentId.HasValue ? 1 : null,
                CreatedByUserId = _userId,
            };
            _db.TenderChecklistEvidence.Add(evidence);
            item.CurrentEvidence = evidence;
        }
        var group = new RoleGroup { Code = "TENDERING", LabelKey = "rbac.group.tendering", IsActive = true };
        var plan = new DepartmentWorkPackage
        {
            Code = "WP-TENDER-READY",
            Kind = WorkPackageKind.Project,
            Purpose = WorkPackagePurpose.TenderPlanning,
            Name = "Kế hoạch hồ sơ dự thầu",
            OperationalProjectId = _projectId,
            SourceTenderId = created.Id,
            DepartmentRoleGroup = group,
            LeadUserId = _userId,
            Status = WorkPackageStatus.Completed,
            PlannedStart = DateTime.UtcNow.Date,
            PlannedEnd = DateTime.UtcNow.Date.AddDays(7),
            CreatedByUserId = _userId,
            UpdatedByUserId = _userId,
        };
        var finance = new DepartmentWorkPackage
        {
            Code = "WP-TENDER-FINANCE",
            Kind = WorkPackageKind.Project,
            Purpose = WorkPackagePurpose.FinanceTenderReview,
            Name = "Rà soát tài chính dự thầu",
            OperationalProjectId = _projectId,
            SourceTenderId = created.Id,
            DepartmentRoleGroup = group,
            LeadUserId = _userId,
            Status = WorkPackageStatus.Active,
            CreatedByUserId = _userId,
            UpdatedByUserId = _userId,
            FinanceReview = new DepartmentFinanceReview
            {
                Status = FinanceReviewStatus.Approved,
                FinancialDossierReviewed = true,
                GuaranteesReviewed = true,
                CreatedByUserId = _userId,
                UpdatedByUserId = _userId,
            },
        };
        var tenderTask = new DepartmentWorkTask
        {
            WbsCode = "1.1",
            Title = "Hoàn thiện bản vẽ dự thầu NICON",
            Description = "Bản vẽ nhà xưởng được xác nhận trước khi nộp",
            DepartmentRoleGroup = group,
            AssigneeUserId = _userId,
            ApproverUserId = verifier.Id,
            PlannedStart = plan.PlannedStart!.Value,
            PlannedEnd = plan.PlannedEnd!.Value,
            Status = WorkTaskStatus.Verified,
            ProgressPercent = 100,
            CompletedAt = DateTime.UtcNow,
            VerifiedByUserId = verifier.Id,
            VerifiedAt = DateTime.UtcNow,
            CreatedByUserId = _userId,
            UpdatedByUserId = _userId,
        };
        var predecessor = new DepartmentWorkTask
        {
            WbsCode = "1.0",
            Title = "Đối chiếu yêu cầu bản vẽ HSMT NICON",
            DepartmentRoleGroup = group,
            AssigneeUserId = _userId,
            ApproverUserId = verifier.Id,
            PlannedStart = plan.PlannedStart.Value,
            PlannedEnd = plan.PlannedEnd.Value,
            Status = WorkTaskStatus.Verified,
            ProgressPercent = 100,
            CompletedAt = DateTime.UtcNow,
            VerifiedByUserId = verifier.Id,
            VerifiedAt = DateTime.UtcNow,
            CreatedByUserId = _userId,
            UpdatedByUserId = _userId,
        };
        tenderTask.CcUsers.Add(new DepartmentWorkTaskCc { UserId = verifier.Id });
        tenderTask.Predecessors.Add(new DepartmentWorkTaskDependency { PredecessorTask = predecessor });
        plan.Tasks.Add(predecessor);
        plan.Tasks.Add(tenderTask);
        finance.FinanceReview!.Findings = "Đã đối chiếu bảo lãnh dự thầu NICON";
        finance.FinanceReview.DecisionReason = "Đủ điều kiện nộp";
        _db.DepartmentWorkPackages.AddRange(plan, finance);
        _db.TenderEstimateRevisions.Add(new TenderEstimateRevision
        {
            TenderId = created.Id,
            VersionNumber = 1,
            Status = TenderEstimateRevisionStatus.Approved,
            SourceFileName = "tender-ready.csv",
            SourceSha256 = new string('c', 64),
            ImportedByUserId = _userId,
            ImportedAt = DateTime.UtcNow,
        });
        // Readiness also needs the stage approvals up to Nộp thầu.
        (await _db.Tenders.SingleAsync(t => t.Id == created.Id)).Stage = TenderStage.Submission;
        await _db.SaveChangesAsync();
        return new ReadyTender(created, tenderTask, predecessor, finance, verifier);
    }

    /// <summary>The two Cổng 2 approvers of the shipped `tenders/submit` flow: Trưởng phòng KD, then Ban Giám đốc.</summary>
    private async Task<(int DeptHeadId, int DirectorId)> SeedGateTwoApproversAsync()
    {
        var tenders = new Permission { Module = "crm.tenders", Action = "view" };
        var crm = new RoleGroup { Code = "CRM", LabelKey = "rbac.group.crm", IsActive = true };
        ApplicationUser Approver(string roleCode, string phone, RoleGroup? department)
        {
            var role = new Role { Code = roleCode, Name = roleCode, IsActive = true };
            role.RolePermissions.Add(new RolePermission { Role = role, Permission = tenders });
            return new ApplicationUser
            {
                PhoneNumber = phone,
                FullName = roleCode,
                Email = $"{phone}@example.com",
                Role = UserRole.USER,
                IsActive = true,
                PasswordHash = "x",
                RoleEntity = role,
                Department = department,
            };
        }
        var deptHead = Approver("DEPT_HEAD", "0900000101", crm);
        var director = Approver("BGD", "0900000102", null);
        _db.Users.AddRange(deptHead, director);
        _db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = "tenders",
            Action = "submit",
            Name = "Nộp hồ sơ dự thầu",
            StepsJson = """
                [{"order":1,"name":"Trưởng phòng Kinh doanh kiểm tra","approverRoles":["DEPT_HEAD:CRM"],"slaHours":24},
                 {"order":2,"name":"Ban Giám đốc phê duyệt","approverRoles":["BGD"],"slaHours":48}]
                """,
        });
        await _db.SaveChangesAsync();
        return (deptHead.Id, director.Id);
    }

    private async Task<string> RowVersionAsync(int tenderId) => (await _sut.GetAsync(tenderId))!.RowVersion;

    private async Task RequestGateTwoAsync(int tenderId, int approverId) =>
        await _sut.RequestStageApprovalAsync(tenderId, new RequestTenderStageApprovalRequest
        {
            ApproverUserId = approverId,
            RowVersion = await RowVersionAsync(tenderId),
        }, _userId);

    private async Task ApproveGateTwoAsync(int tenderId, int approverId) =>
        await _sut.ApproveStageAsync(tenderId, new TenderStageDecisionRequest
        {
            RowVersion = await RowVersionAsync(tenderId),
        }, approverId);

    /// <summary>Runs the two Cổng 2 steps (Trưởng phòng KD, then Ban Giám đốc) through the service.</summary>
    private async Task PassGateTwoAsync(int tenderId, (int DeptHeadId, int DirectorId) approvers)
    {
        await RequestGateTwoAsync(tenderId, approvers.DeptHeadId);
        await ApproveGateTwoAsync(tenderId, approvers.DeptHeadId);
        await RequestGateTwoAsync(tenderId, approvers.DirectorId);
        await ApproveGateTwoAsync(tenderId, approvers.DirectorId);
    }

    [Fact]
    public async Task Submit_WithVerifiedPlanAndRequiredApprovals_Succeeds()
    {
        var (created, tenderTask, predecessor, finance, verifier) = await SeedReadyTenderAsync();
        await PassGateTwoAsync(created.Id, await SeedGateTwoApproversAsync());

        var submitted = await _sut.SubmitAsync(created.Id, new SubmitTenderRequest
        {
            SubmissionChannel = "Cổng đấu thầu quốc gia",
            RowVersion = created.RowVersion,
        }, _userId);

        Assert.Equal("Submitted", submitted!.Status);
        Assert.Equal("Result", submitted.Stage);
        Assert.NotNull(submitted.SubmittedAt);
        var snapshot = Assert.Single(submitted.Submissions);
        Assert.Equal(_userId, snapshot.SubmittedByUserId);
        Assert.Equal(4, snapshot.Items.Count);
        Assert.Contains(snapshot.Items, item => item.Title == "Bản vẽ dự thầu kiến trúc" && !item.IsRequired);
        var persisted = await _db.TenderSubmissions.SingleAsync(item => item.TenderId == created.Id);
        var planningJson = persisted.PlanningSnapshotJson;
        var financeJson = persisted.FinanceReviewSnapshotJson;
        using var planning = System.Text.Json.JsonDocument.Parse(planningJson);
        var retainedTask = planning.RootElement[0].GetProperty("Tasks").EnumerateArray()
            .Single(item => item.GetProperty("Id").GetInt32() == tenderTask.Id);
        Assert.Equal(tenderTask.Title, retainedTask.GetProperty("Title").GetString());
        Assert.Equal(verifier.Id, retainedTask.GetProperty("ApproverUserId").GetInt32());
        Assert.Equal(tenderTask.PlannedEnd, retainedTask.GetProperty("PlannedEnd").GetDateTime());
        Assert.Equal(verifier.Id, retainedTask.GetProperty("CcUserIds")[0].GetInt32());
        Assert.Equal(predecessor.Id, retainedTask.GetProperty("PredecessorIds")[0].GetInt32());
        using var retainedFinance = System.Text.Json.JsonDocument.Parse(financeJson);
        Assert.Equal(finance.FinanceReview!.Findings, retainedFinance.RootElement.GetProperty("Findings").GetString());
        Assert.True(retainedFinance.RootElement.GetProperty("FinancialDossierReviewed").GetBoolean());
        tenderTask.Title = "Nội dung chỉnh sửa sau khi nộp";
        tenderTask.PlannedEnd = tenderTask.PlannedEnd.AddDays(1);
        finance.FinanceReview.Findings = "Ghi chú nguồn đã thay đổi";
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        var unchanged = await _db.TenderSubmissions.AsNoTracking().SingleAsync(item => item.TenderId == created.Id);
        Assert.Equal(planningJson, unchanged.PlanningSnapshotJson);
        Assert.Equal(financeJson, unchanged.FinanceReviewSnapshotJson);
    }

    [Fact]
    public async Task GetReadiness_OfAnArchivedTender_RecordsNothing()
    {
        var ready = await SeedReadyTenderAsync();
        (await _db.Tenders.SingleAsync(item => item.Id == ready.Created.Id)).ArchivedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        var recorded = await _db.TenderMilestones.CountAsync();

        Assert.NotNull(await _sut.GetReadinessAsync(ready.Created.Id, _userId));

        Assert.Equal(recorded, await _db.TenderMilestones.CountAsync());
    }

    [Fact]
    public async Task GetReadiness_ArchivedBeforeMilestoneSave_ReturnsReadinessWithoutRecordingMilestones()
    {
        var (created, _, _, _, _) = await SeedReadyTenderAsync();
        (await _db.Tenders.SingleAsync(tender => tender.Id == created.Id)).GateTwoApprovedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Tracked += (_, args) =>
        {
            if (args.Entry.Entity is TenderMilestone { Kind: TenderMilestoneKind.PlanningReady })
                ArchiveTenderFromAnotherContext(created.Id);
        };

        var readiness = Assert.IsType<TenderReadinessResponse>(await _sut.GetReadinessAsync(created.Id, _userId));

        Assert.Empty(readiness.Blockers);
        Assert.False(readiness.CanSubmit);
        Assert.Empty(readiness.Milestones);
        Assert.Empty(await _db.TenderMilestones.ToListAsync());
        Assert.Empty(_db.ChangeTracker.Entries<TenderMilestone>());
    }

    [Fact]
    public async Task GateTwo_RequestArchivedAfterMilestoneSave_ReturnsArchiveConflict()
    {
        var ready = await SeedReadyTenderAsync();
        ready.Finance.FinanceReview!.Status = FinanceReviewStatus.Draft;
        var approvers = await SeedGateTwoApproversAsync();
        _db.SavedChanges += (_, _) => ArchiveTenderFromAnotherContext(ready.Created.Id);

        var refused = await Assert.ThrowsAsync<RecordArchiveException>(() =>
            RequestGateTwoAsync(ready.Created.Id, approvers.DeptHeadId));

        Assert.Equal(StatusCodes.Status409Conflict, refused.Status);
        Assert.Equal(RecordArchiving.ArchivedCode, refused.Code);
    }

    private void ArchiveTenderFromAnotherContext(int tenderId)
    {
        using var archiveDb = new AppDbContext((DbContextOptions<AppDbContext>)_db.GetService<IDbContextOptions>());
        archiveDb.Tenders.Single(tender => tender.Id == tenderId).ArchivedAt = DateTime.UtcNow;
        using (archiveDb.AllowArchivedChanges()) archiveDb.SaveChanges();
    }

    [Fact]
    public async Task UpdateAsync_OfAnArchivedFinishedTender_SaysArchived_NotFinished()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var raw = await _db.Tenders.FirstAsync(t => t.Id == created.Id);
        raw.Status = TenderStatus.Lost;
        raw.ArchivedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var refused = await Assert.ThrowsAsync<RecordArchiveException>(() =>
            _sut.UpdateAsync(created.Id, new UpdateTenderRequest { Name = "Đổi tên" }, _userId));

        Assert.Equal(RecordArchiving.ArchivedCode, refused.Code);
    }

    [Fact]
    public async Task Submit_WithoutGateTwoApproval_IsRefusedAndNamesTheGate()
    {
        var ready = await SeedReadyTenderAsync();

        var readiness = await _sut.GetReadinessAsync(ready.Created.Id, _userId);

        Assert.False(readiness!.CanSubmit);
        Assert.Equal(["GATE2_APPROVAL_REQUIRED"], readiness.Blockers.Select(item => item.Code));
        var error = await Assert.ThrowsAsync<TenderOperationException>(() => _sut.SubmitAsync(
            ready.Created.Id, new SubmitTenderRequest { SubmissionChannel = "Cổng đấu thầu quốc gia", RowVersion = ready.Created.RowVersion },
            _userId));
        Assert.Contains("Cổng 2", error.Message);
        Assert.Empty(_db.TenderSubmissions);
    }

    [Fact]
    public async Task GateTwo_DeptHeadChecksThenDirectorApproves_OpensSubmission()
    {
        var ready = await SeedReadyTenderAsync();
        var approvers = await SeedGateTwoApproversAsync();

        var first = await _sut.ListStageApproverOptionsAsync(ready.Created.Id, _userId);
        Assert.Equal(TenderStageFlow.GateTwoCheckLabel, first!.StepName);
        Assert.Equal([approvers.DeptHeadId], first.Candidates.Select(item => item.Id));

        await RequestGateTwoAsync(ready.Created.Id, approvers.DeptHeadId);
        await ApproveGateTwoAsync(ready.Created.Id, approvers.DeptHeadId);
        var checkedTender = await _sut.GetAsync(ready.Created.Id);
        Assert.Equal("Submission", checkedTender!.Stage);
        Assert.NotNull(checkedTender.GateTwoCheckedAt);
        Assert.Null(checkedTender.GateTwoApprovedAt);
        Assert.False((await _sut.GetReadinessAsync(ready.Created.Id, _userId))!.CanSubmit);

        var second = await _sut.ListStageApproverOptionsAsync(ready.Created.Id, _userId);
        Assert.Equal(TenderStageFlow.GateTwoApproveLabel, second!.StepName);
        Assert.Equal([approvers.DirectorId], second.Candidates.Select(item => item.Id));
        await RequestGateTwoAsync(ready.Created.Id, approvers.DirectorId);
        await ApproveGateTwoAsync(ready.Created.Id, approvers.DirectorId);

        var approved = await _sut.GetAsync(ready.Created.Id);
        Assert.Equal("Submission", approved!.Stage);
        Assert.NotNull(approved.GateTwoApprovedAt);
        Assert.True((await _sut.GetReadinessAsync(ready.Created.Id, _userId))!.CanSubmit);

        (await _db.Tenders.FindAsync(ready.Created.Id))!.ArchivedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        Assert.False((await _sut.GetReadinessAsync(ready.Created.Id, _userId))!.CanSubmit);
    }

    [Fact]
    public async Task GateTwo_DirectorCannotApproveBeforeTheDeptHeadChecked()
    {
        var ready = await SeedReadyTenderAsync();
        var approvers = await SeedGateTwoApproversAsync();

        var error = await Assert.ThrowsAsync<TenderOperationException>(() =>
            RequestGateTwoAsync(ready.Created.Id, approvers.DirectorId));

        Assert.Contains("vai trò duyệt", error.Message);
        Assert.Null((await _sut.GetAsync(ready.Created.Id))!.StageApproverUserId);
    }

    [Fact]
    public async Task GateTwo_ReturnedByDirector_RestartsFromTheDeptHeadWithAReason()
    {
        var ready = await SeedReadyTenderAsync();
        var approvers = await SeedGateTwoApproversAsync();
        await RequestGateTwoAsync(ready.Created.Id, approvers.DeptHeadId);
        await ApproveGateTwoAsync(ready.Created.Id, approvers.DeptHeadId);
        await RequestGateTwoAsync(ready.Created.Id, approvers.DirectorId);

        var rowVersion = await RowVersionAsync(ready.Created.Id);
        await Assert.ThrowsAsync<TenderOperationException>(() => _sut.ReturnStageAsync(
            ready.Created.Id, new TenderStageDecisionRequest { RowVersion = rowVersion }, approvers.DirectorId));
        await _sut.ReturnStageAsync(ready.Created.Id, new TenderStageDecisionRequest
        {
            Note = "Biên lợi nhuận chưa đạt kỳ vọng",
            RowVersion = await RowVersionAsync(ready.Created.Id),
        }, approvers.DirectorId);

        var returned = await _sut.GetAsync(ready.Created.Id);
        Assert.Equal("Submission", returned!.Stage);
        Assert.Null(returned.StageApproverUserId);
        Assert.Null(returned.GateTwoCheckedAt);
        Assert.Null(returned.GateTwoApprovedAt);
        Assert.Equal(TenderStageFlow.GateTwoCheckLabel,
            (await _sut.ListStageApproverOptionsAsync(ready.Created.Id, _userId))!.StepName);
    }

    [Fact]
    public async Task GateTwo_Request_IsRefusedWhileOtherSubmitConditionsAreMissing()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        (await _db.Tenders.SingleAsync(t => t.Id == created.Id)).Stage = TenderStage.Submission;
        await _db.SaveChangesAsync();
        var approvers = await SeedGateTwoApproversAsync();

        var error = await Assert.ThrowsAsync<TenderOperationException>(() =>
            RequestGateTwoAsync(created.Id, approvers.DeptHeadId));

        Assert.Contains("chưa có bằng chứng hợp lệ", error.Message);
        Assert.DoesNotContain("nhóm việc kế hoạch", error.Message);
        Assert.Null((await _sut.GetAsync(created.Id))!.StageApproverUserId);
    }

    [Fact]
    public async Task GateTwo_MarginBelowTheThreshold_BlocksUntilItIsMet()
    {
        var ready = await SeedReadyTenderAsync();
        var estimate = await _db.TenderEstimateRevisions.SingleAsync(item => item.TenderId == ready.Created.Id);
        estimate.CostSubtotal = 900m;
        estimate.BidSubtotal = 1000m;
        _db.SiteSettings.Add(new SiteSettings { QuoteMinMarginPercent = 15m });
        await _db.SaveChangesAsync();

        var blocked = await _sut.GetReadinessAsync(ready.Created.Id, _userId);

        Assert.Contains(blocked!.Blockers, item => item.Code == "TENDER_MARGIN_BELOW_THRESHOLD" &&
            item.Message.Contains("10.0%") && item.Message.Contains("15%"));
        var approvers = await SeedGateTwoApproversAsync();
        await Assert.ThrowsAsync<TenderOperationException>(() => RequestGateTwoAsync(ready.Created.Id, approvers.DeptHeadId));

        estimate.BidSubtotal = 1100m;
        await _db.SaveChangesAsync();
        var met = await _sut.GetReadinessAsync(ready.Created.Id, _userId);
        Assert.DoesNotContain(met!.Blockers, item => item.Code == "TENDER_MARGIN_BELOW_THRESHOLD");
    }

    [Fact]
    public async Task Submit_ChecklistStatusWithoutFile_RejectsAndPreservesState()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        var checklist = await _db.TenderChecklistItems.Where(item => item.TenderId == created.Id).ToListAsync();
        foreach (var item in checklist) item.Status = TenderChecklistItemStatus.Done;
        var capability = checklist.Single(item => item.TemplateCode == "capability");
        capability.CapabilityDocumentId = 101;
        capability.FilePath = "/files/capability/shared.pdf";
        capability.OriginalFileName = "shared.pdf";
        var group = new RoleGroup { Code = "TENDER-EVIDENCE", LabelKey = "rbac.group.tendering", IsActive = true };
        _db.DepartmentWorkPackages.AddRange(
            new DepartmentWorkPackage
            {
                Code = "WP-TENDER-EVIDENCE",
                Kind = WorkPackageKind.Project,
                Purpose = WorkPackagePurpose.TenderPlanning,
                Name = "Kế hoạch hồ sơ dự thầu",
                OperationalProjectId = _projectId,
                SourceTenderId = created.Id,
                DepartmentRoleGroup = group,
                LeadUserId = _userId,
                Status = WorkPackageStatus.Completed,
                CreatedByUserId = _userId,
                UpdatedByUserId = _userId,
            },
            new DepartmentWorkPackage
            {
                Code = "WP-TENDER-EVIDENCE-FIN",
                Kind = WorkPackageKind.Project,
                Purpose = WorkPackagePurpose.FinanceTenderReview,
                Name = "Rà soát tài chính",
                OperationalProjectId = _projectId,
                SourceTenderId = created.Id,
                DepartmentRoleGroup = group,
                LeadUserId = _userId,
                Status = WorkPackageStatus.Active,
                CreatedByUserId = _userId,
                UpdatedByUserId = _userId,
                FinanceReview = new DepartmentFinanceReview
                {
                    Status = FinanceReviewStatus.Approved,
                    CreatedByUserId = _userId,
                    UpdatedByUserId = _userId,
                },
            });
        _db.TenderEstimateRevisions.Add(new TenderEstimateRevision
        {
            TenderId = created.Id,
            VersionNumber = 1,
            Status = TenderEstimateRevisionStatus.Approved,
            SourceFileName = "approved.csv",
            SourceSha256 = new string('e', 64),
            ImportedByUserId = _userId,
            ImportedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<TenderOperationException>(() => _sut.SubmitAsync(
            created.Id, new SubmitTenderRequest
            {
                SubmissionChannel = "Cổng đấu thầu quốc gia",
                RowVersion = created.RowVersion,
            }, _userId));

        Assert.Contains("bằng chứng hợp lệ", error.Message);
        Assert.Equal("Preparing", (await _sut.GetAsync(created.Id))!.Status);
    }

    [Fact]
    public async Task Submit_NewTender_RejectsAndPreservesState()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);

        var error = await Assert.ThrowsAsync<TenderOperationException>(() => _sut.SubmitAsync(
            created.Id, new SubmitTenderRequest
            {
                SubmissionChannel = "Cổng đấu thầu quốc gia",
                RowVersion = created.RowVersion,
            }, _userId));

        Assert.Contains("cần được duyệt chuyển tới bước Nộp thầu", error.Message);
        Assert.Equal("Preparing", (await _sut.GetAsync(created.Id))!.Status);
    }

    [Fact]
    public async Task TransitionSubmitted_RequiresDedicatedSubmitMethod()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);

        var error = await Assert.ThrowsAsync<TenderOperationException>(() => _sut.TransitionAsync(
            created.Id, new TransitionTenderRequest { Status = "Submitted" }, _userId));

        Assert.Contains("/submit", error.Message);
        Assert.Equal("Preparing", (await _sut.GetAsync(created.Id))!.Status);
        Assert.Empty((await _sut.GetAsync(created.Id))!.Submissions);
    }

    // ---------------- NIH-97 Mark Won / Lost ----------------

    private int SeedOpportunity(int? projectId = null, OpportunityStage stage = OpportunityStage.Prospecting)
    {
        var opp = new Opportunity
        {
            CustomerId = _customerId,
            OperationalProjectId = projectId ?? _projectId,
            Name = "Opp",
            EstimatedValue = 0,
            WinProbability = 10,
            Stage = stage,
        };
        _db.Opportunities.Add(opp);
        _db.SaveChanges();
        return opp.Id;
    }

    [Fact]
    public async Task MarkWonAsync_HappyPath_SetsStatusAndOpportunity()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await SetTenderStatusAsync(created.Id, TenderStatus.Submitted);
        var oppId = SeedOpportunity();

        var updated = await _sut.MarkWonAsync(created.Id, new MarkTenderWonRequest
        {
            OpportunityId = oppId,
            Note = "Trúng chính thức",
        }, _userId);

        Assert.NotNull(updated);
        Assert.Equal("Won", updated!.Status);
        Assert.Equal(oppId, updated.WonOpportunityId);
        Assert.Equal(OpportunityStage.Negotiation, (await _db.Opportunities.FindAsync(oppId))!.Stage);
        Assert.NotNull(updated.ClosedAt);
        Assert.Equal("Trúng chính thức", updated.Note);
    }

    [Fact]
    public async Task MarkWonAsync_CreateOpportunity_UsesTenderProjectForNegotiation()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await SetTenderStatusAsync(created.Id, TenderStatus.Submitted);
        _db.TenderEstimateRevisions.AddRange(
            new TenderEstimateRevision
            {
                TenderId = created.Id,
                VersionNumber = 1,
                Status = TenderEstimateRevisionStatus.Approved,
                GrandBidTotal = 1_000_000_000m,
                SourceFileName = "r1.csv",
                SourceSha256 = new string('a', 64),
                ImportedByUserId = _userId,
                ImportedAt = DateTime.UtcNow,
            },
            new TenderEstimateRevision
            {
                TenderId = created.Id,
                VersionNumber = 2,
                Status = TenderEstimateRevisionStatus.Approved,
                GrandBidTotal = 1_161_000_000m,
                SourceFileName = "r2.csv",
                SourceSha256 = new string('b', 64),
                ImportedByUserId = _userId,
                ImportedAt = DateTime.UtcNow,
            });
        await _db.SaveChangesAsync();

        var updated = await _sut.MarkWonAsync(created.Id, new MarkTenderWonRequest
        {
            CreateOpportunity = true,
            Note = "Chủ đầu tư thông báo trúng thầu",
        }, _userId);

        Assert.Equal("Won", updated!.Status);
        var opportunity = await _db.Opportunities.Include(o => o.OperationalProject)
            .SingleAsync(o => o.Id == updated.WonOpportunityId);
        Assert.Equal(created.Name, opportunity.Name);
        Assert.Equal(_customerId, opportunity.CustomerId);
        Assert.Equal(OpportunityStage.Negotiation, opportunity.Stage);
        Assert.Equal(1_161_000_000m, opportunity.EstimatedValue);
        Assert.Contains(created.Code, opportunity.Note);
        Assert.NotNull(opportunity.OperationalProject);
        Assert.Equal(_projectId, opportunity.OperationalProjectId);
        Assert.Equal(_customerId, opportunity.OperationalProject!.CustomerId);
        Assert.Equal(OperationalProjectStatus.Planning, opportunity.OperationalProject.Status);
        Assert.Equal(1, await _db.OperationalProjects.CountAsync());
    }

    [Fact]
    public async Task MarkWonAsync_RequiresExactlyOneWayToContinue()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await SetTenderStatusAsync(created.Id, TenderStatus.Submitted);
        var oppId = SeedOpportunity();

        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.MarkWonAsync(created.Id, new MarkTenderWonRequest(), _userId));
        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.MarkWonAsync(created.Id, new MarkTenderWonRequest { OpportunityId = oppId, CreateOpportunity = true }, _userId));

        Assert.Equal("Submitted", (await _sut.GetAsync(created.Id))!.Status);
        Assert.Single(_db.Opportunities);
        Assert.Equal(1, _db.OperationalProjects.Count());
    }

    [Fact]
    public async Task MarkWonAsync_CreateOpportunity_OnPreparingTender_CreatesNothing()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);

        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.MarkWonAsync(created.Id, new MarkTenderWonRequest { CreateOpportunity = true }, _userId));

        Assert.Empty(_db.Opportunities);
        Assert.Equal(1, _db.OperationalProjects.Count());
    }

    [Fact]
    public async Task MarkWonAsync_UnknownOpportunity_Throws()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await SetTenderStatusAsync(created.Id, TenderStatus.Submitted);
        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.MarkWonAsync(created.Id, new MarkTenderWonRequest { OpportunityId = 9999 }, _userId));
    }

    [Fact]
    public async Task MarkWonAsync_OpportunityForDifferentCustomer_Throws()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await SetTenderStatusAsync(created.Id, TenderStatus.Submitted);
        var otherCustomer = new Customer
        {
            Name = "Other customer",
            Type = CustomerType.Company,
            SourceCode = "referral",
        };
        _db.Customers.Add(otherCustomer);
        await _db.SaveChangesAsync();
        var opportunity = new Opportunity
        {
            CustomerId = otherCustomer.Id,
            Name = "Other customer opportunity",
            Stage = OpportunityStage.Prospecting,
        };
        _db.Opportunities.Add(opportunity);
        await _db.SaveChangesAsync();

        var exception = await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.MarkWonAsync(created.Id, new MarkTenderWonRequest
            {
                OpportunityId = opportunity.Id,
            }, _userId));

        Assert.Contains("đúng khách hàng, Dự án", exception.Message);
        Assert.Equal("Submitted", (await _sut.GetAsync(created.Id))!.Status);
    }

    [Fact]
    public async Task MarkWonAsync_OpportunityForDifferentProject_ThrowsAndPreservesState()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await SetTenderStatusAsync(created.Id, TenderStatus.Submitted);
        var otherProject = new OperationalProject
        {
            Code = "PJ-TENDER-OTHER",
            Name = "Dự án khác của cùng khách hàng",
            CustomerId = _customerId,
            Status = OperationalProjectStatus.Planning,
        };
        _db.OperationalProjects.Add(otherProject);
        await _db.SaveChangesAsync();
        var opportunityId = SeedOpportunity(otherProject.Id);

        await Assert.ThrowsAsync<TenderOperationException>(() => _sut.MarkWonAsync(created.Id,
            new MarkTenderWonRequest { OpportunityId = opportunityId }, _userId));

        Assert.Equal("Submitted", (await _sut.GetAsync(created.Id))!.Status);
        Assert.Equal(OpportunityStage.Prospecting, (await _db.Opportunities.FindAsync(opportunityId))!.Stage);
    }

    [Fact]
    public async Task MarkWonAsync_TerminalOpportunity_ThrowsAndPreservesState()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await SetTenderStatusAsync(created.Id, TenderStatus.Submitted);
        var opportunityId = SeedOpportunity(stage: OpportunityStage.Lost);

        await Assert.ThrowsAsync<TenderOperationException>(() => _sut.MarkWonAsync(created.Id,
            new MarkTenderWonRequest { OpportunityId = opportunityId }, _userId));

        Assert.Equal("Submitted", (await _sut.GetAsync(created.Id))!.Status);
        Assert.Equal(OpportunityStage.Lost, (await _db.Opportunities.FindAsync(opportunityId))!.Stage);
    }

    [Fact]
    public async Task MarkWonAsync_AlreadyClosed_Throws()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await SetTenderStatusAsync(created.Id, TenderStatus.Submitted);
        var oppId = SeedOpportunity();
        await _sut.MarkWonAsync(created.Id, new MarkTenderWonRequest { OpportunityId = oppId }, _userId);

        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.MarkWonAsync(created.Id, new MarkTenderWonRequest { OpportunityId = oppId }, _userId));
    }

    [Fact]
    public async Task MarkLostAsync_HappyPath()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await SetTenderStatusAsync(created.Id, TenderStatus.Submitted);
        _db.MasterDataOptions.Add(new MasterDataOption
        {
            Category = "opportunity_lost_reason",
            Code = "price",
            Name = "Giá quá cao",
            IsActive = true,
        });
        _db.SaveChanges();

        var updated = await _sut.MarkLostAsync(created.Id, new MarkTenderLostRequest
        {
            ReasonCode = "price",
            Note = "Cạnh tranh giá",
        }, _userId);

        Assert.NotNull(updated);
        Assert.Equal("Lost", updated!.Status);
        Assert.Equal("price", updated.LostReasonCode);
        Assert.Equal("Cạnh tranh giá", updated.LostNote);
        Assert.NotNull(updated.ClosedAt);
    }

    [Fact]
    public async Task MarkLostAsync_UnknownReason_Throws()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await SetTenderStatusAsync(created.Id, TenderStatus.Submitted);
        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.MarkLostAsync(created.Id, new MarkTenderLostRequest { ReasonCode = "no-such-reason" }, _userId));
    }

    // Only an archived tender can be purged (002-crm-sales FR-052).
    private async Task ArchiveAsync(int tenderId)
    {
        var tender = await _db.Tenders.SingleAsync(item => item.Id == tenderId);
        tender.ArchivedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task DeleteAsync_ActiveTender_IsRefused()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);

        var refused = await Assert.ThrowsAsync<RecordArchiveException>(() => _sut.GetDeletionImpactAsync(created.Id));

        Assert.Equal(RecordArchiving.NotArchivedCode, refused.Code);
        Assert.True(await _db.Tenders.AnyAsync(item => item.Id == created.Id));
    }

    private async Task SetTenderStatusAsync(int tenderId, TenderStatus status)
    {
        var tender = await _db.Tenders.SingleAsync(item => item.Id == tenderId);
        tender.Status = status;
        await _db.SaveChangesAsync();
    }

    // ---------------- Timeline ----------------

    [Fact]
    public async Task GetTimelineAsync_ReturnsNullWhenTenderMissing()
    {
        var events = await _sut.GetTimelineAsync(9999, 50);
        Assert.Null(events);
    }

    [Fact]
    public async Task GetTimelineAsync_ReturnsSeededAuditRowsNewestFirst()
    {
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        _db.AuditLogs.AddRange(
            new AuditLog
            {
                AuditId = Guid.NewGuid().ToString("N"),
                CreatedAt = DateTime.UtcNow.AddMinutes(-10),
                Action = "tender.checklist.update",
                ResourceType = "Tender",
                ResourceId = created.Id.ToString(),
                Message = "older",
            },
            new AuditLog
            {
                AuditId = Guid.NewGuid().ToString("N"),
                CreatedAt = DateTime.UtcNow,
                Action = "tender.checklist.upload",
                ResourceType = "Tender",
                ResourceId = created.Id.ToString(),
                Message = "newer",
            });
        _db.SaveChanges();

        var events = await _sut.GetTimelineAsync(created.Id, 50);
        Assert.NotNull(events);
        Assert.Equal(2, events!.Count);
        Assert.Equal("newer", events[0].Message);
        Assert.Equal("older", events[1].Message);
    }

    // ---------------- Stage approval (NICON feedback rows 10–11) ----------------

    private ApplicationUser AddStageUser(string name, string roleReference, bool canView = true)
    {
        var (roleCode, departmentCode) = RoleReference.Parse(roleReference);
        var role = _db.Roles.FirstOrDefault(r => r.Code == roleCode)
            ?? new Role { Code = roleCode, Name = roleCode, IsActive = true, GrantsByDepartment = departmentCode != null };
        var department = departmentCode is null ? null
            : _db.RoleGroups.FirstOrDefault(g => g.Code == departmentCode)
                ?? new RoleGroup { Code = departmentCode, LabelKey = $"rbac.group.{departmentCode.ToLowerInvariant()}", IsActive = true };
        if (canView)
        {
            var view = _db.Permissions.FirstOrDefault(x => x.Module == "crm.tenders" && x.Action == "view")
                ?? new Permission { Module = "crm.tenders", Action = "view" };
            role.RolePermissions.Add(new RolePermission { Role = role, Permission = view, RoleGroup = department });
        }
        var user = new ApplicationUser
        {
            PhoneNumber = $"09{Random.Shared.Next(10000000, 99999999)}",
            FullName = name,
            Email = $"{Guid.NewGuid():N}@nicon.vn",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
            RoleEntity = role,
            Department = department,
        };
        _db.Users.Add(user);
        _db.SaveChanges();
        return user;
    }

    private void ConfigureStageFlow(string roleCode)
    {
        _db.WorkflowConfigs.Add(new WorkflowConfig
        {
            Module = TenderStageFlow.Module,
            Action = TenderStageFlow.Action,
            Name = "Duyệt chuyển bước gói thầu",
            StepsJson = System.Text.Json.JsonSerializer.Serialize(
                Enumerable.Range(1, 4).Select(order => new WorkflowStepResponse
                {
                    Order = order,
                    Name = $"Bước {order}",
                    ApproverRoles = [roleCode],
                    SlaHours = 24,
                }), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)),
        });
        _db.SaveChanges();
    }

    [Fact]
    public async Task StageApproval_AssignedApproverAdvancesStageAndNotifiesNextActor()
    {
        ConfigureStageFlow("DEPT_HEAD:CRM");
        var approver = AddStageUser("Trần Quốc Huy, Trưởng bộ phận Kinh doanh", "DEPT_HEAD:CRM");
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        Assert.Equal("Received", created.Stage);

        var options = await _sut.ListStageApproverOptionsAsync(created.Id, _userId);
        Assert.Equal(approver.Id, Assert.Single(options!.Candidates).Id);

        var pending = await _sut.RequestStageApprovalAsync(created.Id,
            new RequestTenderStageApprovalRequest { ApproverUserId = approver.Id, Note = "Đã nhận HSMT" }, _userId);
        Assert.Equal(approver.Id, pending!.StageApproverUserId);
        Assert.Equal("Received", pending.Stage);
        await Assert.ThrowsAsync<TenderOperationException>(() => _sut.RequestStageApprovalAsync(created.Id,
            new RequestTenderStageApprovalRequest { ApproverUserId = approver.Id }, _userId));

        var advanced = await _sut.ApproveStageAsync(created.Id, new TenderStageDecisionRequest(), approver.Id);

        Assert.Equal("Planning", advanced!.Stage);
        Assert.Null(advanced.StageApproverUserId);
        Assert.Null(advanced.StageRequestNote);
        _notifications.Verify(n => n.NotifyFromTemplateAsync(approver.Id, "tender.stage.approval-requested",
            It.IsAny<IDictionary<string, string>>(), EntityTypes.Tender, created.Id, It.IsAny<string>(), "vi"), Times.Once);
        _notifications.Verify(n => n.NotifyFromTemplateAsync(_userId, "tender.stage.advanced",
            It.Is<IDictionary<string, string>>(d => d["stage"] == "Lập kế hoạch đấu thầu"),
            EntityTypes.Tender, created.Id, It.IsAny<string>(), "vi"), Times.Once);
    }

    private static Microsoft.AspNetCore.Http.DefaultHttpContext RequestWithOrigin()
    {
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new Microsoft.AspNetCore.Http.HostString("nihome.test");
        return http;
    }

    [Fact]
    public async Task StageApproval_EmailsTheApproverThenTheRequester_AndBlocksAnApproverWithoutEmail()
    {
        ConfigureStageFlow("DEPT_HEAD:CRM");
        _db.ApprovalEmailTemplates.AddRange(ApprovalEmailCatalog.All.Select(d => new ApprovalEmailTemplate
        {
            Code = d.Code,
            SubjectVi = d.DefaultSubject,
            BodyVi = d.DefaultBody,
        }));
        var approver = AddStageUser("Trần Quốc Huy, Trưởng bộ phận Kinh doanh", "DEPT_HEAD:CRM");
        var created = await _sut.CreateAsync(ValidCreate(), _userId);

        var email = approver.Email;
        approver.Email = "";
        await _db.SaveChangesAsync();
        var blocked = await Assert.ThrowsAsync<ApprovalEmailMissingException>(() => _sut.RequestStageApprovalAsync(
            created.Id, new RequestTenderStageApprovalRequest { ApproverUserId = approver.Id }, _userId));
        Assert.Contains("Trần Quốc Huy", blocked.Message);
        Assert.Empty(_db.ApprovalEmails);
        approver.Email = email;
        await _db.SaveChangesAsync();

        await _sut.RequestStageApprovalAsync(created.Id,
            new RequestTenderStageApprovalRequest { ApproverUserId = approver.Id }, _userId);
        await _sut.ApproveStageAsync(created.Id, new TenderStageDecisionRequest(), approver.Id);

        var rows = _db.ApprovalEmails.AsNoTracking().OrderBy(e => e.Id).ToList();
        Assert.Equal([(approver.Id, TenderStageEmails.Requested), (_userId, TenderStageEmails.Approved)],
            rows.Select(e => (e.ToUserId, e.TemplateCode)));
        Assert.Contains($"https://nihome.test/admin/tenders/{created.Id}", rows[0].Body);
    }

    [Fact]
    public async Task StageApproval_RejectsSelfApprovalWrongRoleWrongDepartmentAndOtherDeciders()
    {
        ConfigureStageFlow("DEPT_HEAD:CRM");
        var approver = AddStageUser("Trưởng bộ phận Kinh doanh", "DEPT_HEAD:CRM");
        var qs = AddStageUser("Kỹ sư đấu thầu", "TENDER_QS");
        // Same role, other department: the head of Thiết kế does not approve Kinh doanh's step.
        var designHead = AddStageUser("Trưởng bộ phận Thiết kế", "DEPT_HEAD:DESIGN");
        // A head whose department set has no right to see tenders.
        var noView = AddStageUser("Trưởng bộ phận Hành chính nhân sự", "DEPT_HEAD:HR", canView: false);
        var created = await _sut.CreateAsync(ValidCreate(), _userId);

        // The preparer/requester cannot approve, nor can someone outside the role, the department,
        // or the right to view tenders.
        foreach (var candidate in new[] { _userId, qs.Id, designHead.Id, noView.Id })
            await Assert.ThrowsAsync<TenderOperationException>(() => _sut.RequestStageApprovalAsync(created.Id,
                new RequestTenderStageApprovalRequest { ApproverUserId = candidate }, _userId));

        await _sut.RequestStageApprovalAsync(created.Id,
            new RequestTenderStageApprovalRequest { ApproverUserId = approver.Id }, _userId);
        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.ApproveStageAsync(created.Id, new TenderStageDecisionRequest(), qs.Id));

        // Preparer handed to the approver after the request: approving would be self-approval.
        var tender = await _db.Tenders.SingleAsync(t => t.Id == created.Id);
        tender.PreparerUserId = approver.Id;
        await _db.SaveChangesAsync();
        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.ApproveStageAsync(created.Id, new TenderStageDecisionRequest(), approver.Id));

        Assert.Equal(TenderStage.Received, (await _db.Tenders.AsNoTracking().SingleAsync(t => t.Id == created.Id)).Stage);
    }

    [Fact]
    public async Task StageApproval_CreatorCannotBeSelectedButCanReturnOldRequest()
    {
        ConfigureStageFlow("DEPT_HEAD:CRM");
        var creator = AddStageUser("Creator", "DEPT_HEAD:CRM");
        var created = await _sut.CreateAsync(new CreateTenderRequest { CustomerId = _customerId, Name = "Tender" }, creator.Id);
        var options = await _sut.ListStageApproverOptionsAsync(created.Id, _userId);
        Assert.DoesNotContain(options!.Candidates, candidate => candidate.Id == creator.Id);

        var tender = await _db.Tenders.SingleAsync(row => row.Id == created.Id);
        tender.StageApproverUserId = creator.Id;
        tender.StageRequestedByUserId = _userId;
        await _db.SaveChangesAsync();
        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.ApproveStageAsync(tender.Id, new TenderStageDecisionRequest(), creator.Id));
        var returned = await _sut.ReturnStageAsync(tender.Id, new TenderStageDecisionRequest { Note = "Choose another approver." }, creator.Id);
        Assert.Null(returned!.StageApproverUserId);
    }

    [Fact]
    public async Task StageApproval_ApproverWhoMovedDepartmentCannotApproveButCanReturn()
    {
        ConfigureStageFlow("DEPT_HEAD:CRM");
        var approver = AddStageUser("Trưởng bộ phận Kinh doanh", "DEPT_HEAD:CRM");
        var designHead = AddStageUser("Trưởng bộ phận Thiết kế", "DEPT_HEAD:DESIGN");
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await _sut.RequestStageApprovalAsync(created.Id,
            new RequestTenderStageApprovalRequest { ApproverUserId = approver.Id }, _userId);

        // Still a department head, now of Thiết kế: the Kinh doanh step is no longer theirs.
        var moved = await _db.Users.SingleAsync(u => u.Id == approver.Id);
        moved.DepartmentRoleGroupId = (await _db.Users.AsNoTracking().SingleAsync(u => u.Id == designHead.Id)).DepartmentRoleGroupId;
        _db.Entry(moved).Property(u => u.DepartmentRoleGroupId).IsModified = true;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.ApproveStageAsync(created.Id, new TenderStageDecisionRequest(), approver.Id));
        var returned = await _sut.ReturnStageAsync(created.Id,
            new TenderStageDecisionRequest { Note = "Đã chuyển phòng" }, approver.Id);
        Assert.Equal("Received", returned!.Stage);
        Assert.Null(returned.StageApproverUserId);
    }

    [Fact]
    public async Task StageApproval_ReturnNeedsReasonAndKeepsStage()
    {
        ConfigureStageFlow("DEPT_HEAD:CRM");
        var approver = AddStageUser("Trưởng bộ phận Kinh doanh", "DEPT_HEAD:CRM");
        var created = await _sut.CreateAsync(ValidCreate(), _userId);
        await _sut.RequestStageApprovalAsync(created.Id,
            new RequestTenderStageApprovalRequest { ApproverUserId = approver.Id }, _userId);

        await Assert.ThrowsAsync<TenderOperationException>(() =>
            _sut.ReturnStageAsync(created.Id, new TenderStageDecisionRequest { Note = "  " }, approver.Id));
        var returned = await _sut.ReturnStageAsync(created.Id,
            new TenderStageDecisionRequest { Note = "Thiếu HSMT bản gốc" }, approver.Id);

        Assert.Equal("Received", returned!.Stage);
        Assert.Null(returned.StageApproverUserId);
        _notifications.Verify(n => n.NotifyFromTemplateAsync(_userId, "tender.stage.returned",
            It.Is<IDictionary<string, string>>(d => d["reason"] == "Thiếu HSMT bản gốc"),
            EntityTypes.Tender, created.Id, It.IsAny<string>(), "vi"), Times.Once);
    }

    [Fact]
    public async Task StageApproval_WithoutConfiguredFlow_ExplainsAndSubmitStaysBlocked()
    {
        var approver = AddStageUser("Trưởng bộ phận Kinh doanh", "DEPT_HEAD:CRM");
        var created = await _sut.CreateAsync(ValidCreate(), _userId);

        var error = await Assert.ThrowsAsync<TenderOperationException>(() => _sut.RequestStageApprovalAsync(
            created.Id, new RequestTenderStageApprovalRequest { ApproverUserId = approver.Id }, _userId));
        Assert.Contains("Luồng duyệt", error.Message);
        var readiness = await _sut.GetReadinessAsync(created.Id, _userId);
        Assert.Contains(readiness!.Blockers, b => b.Code == "STAGE_APPROVAL_REQUIRED");
        Assert.False(readiness.CanSubmit);
    }
}
