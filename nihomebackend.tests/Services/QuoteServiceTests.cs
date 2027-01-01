using Microsoft.EntityFrameworkCore;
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

public class QuoteServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly Mock<INotificationService> _notifications;
    private readonly Mock<IEmailService> _email;
    private readonly Mock<IQuoteApprovalEmailService> _approvalEmails;
    private readonly Mock<IQuoteSpreadsheetService> _quoteSpreadsheet;
    private readonly QuoteService _sut;
    private readonly QuoteSendGate _sendGate = new();
    private readonly ICrmHardDeletePlanService _hardDeletePlans;
    private readonly int _rateCatalogId;
    private readonly DateOnly _pricingDate = new(2026, 9, 1);

    public QuoteServiceTests()
    {
        _db = DbContextFactory.Create();
        _notifications = new Mock<INotificationService>();
        _email = new Mock<IEmailService>();
        _approvalEmails = new Mock<IQuoteApprovalEmailService>();
        _approvalEmails.Setup(service => service.QueueAsync(
                It.IsAny<int>(), It.IsAny<IReadOnlyList<int>>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .Returns<int, IReadOnlyList<int>, string?, string?, int, bool, CancellationToken>((id, approvers, version, preview, caller, scope, ct) =>
            {
                _db.Quotes.Single(q => q.Id == id).ApprovalApproverUserId = caller + 1;
                return Task.CompletedTask;
            });
        // As the real service, minus the permission lookup: every active user holds the step's permission.
        _approvalEmails.Setup(service => service.CanDecideAsync(
                It.IsAny<IReadOnlyCollection<(int UserId, string RoleCode)>>(), It.IsAny<CancellationToken>()))
            .Returns<IReadOnlyCollection<(int UserId, string RoleCode)>, CancellationToken>(async (approvers, ct) =>
            {
                var holding = new HashSet<(int UserId, string RoleCode)>();
                foreach (var approver in approvers)
                {
                    if (await _db.Users.AnyAsync(user => user.Id == approver.UserId && user.IsActive, ct))
                        holding.Add(approver);
                }
                return holding;
            });
        _quoteSpreadsheet = new Mock<IQuoteSpreadsheetService>();
        _quoteSpreadsheet
            .Setup(service => service.CreateAsync(
                It.IsAny<QuoteResponse>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("xlsx-content"u8.ToArray());
        var hardDelete = HardDeleteTestServices.Create(
            _db, Mock.Of<IProjectDocumentStagingService>());
        _hardDeletePlans = hardDelete.CrmPlans;
        _sut = new QuoteService(
            _db,
            _notifications.Object,
            _quoteSpreadsheet.Object,
            _email.Object,
            _approvalEmails.Object,
            NullLogger<QuoteService>.Instance,
            hardDelete.CrmPlans,
            hardDelete.Operations,
            _sendGate);
        var catalog = new MaterialRateCatalog
        {
            Code = "RATE-TEST",
            Name = "Test rate",
            CreatedByUserId = 1,
            UpdatedByUserId = 1,
        };
        var revision = new MaterialRateRevision
        {
            Catalog = catalog,
            Version = 1,
            Status = MaterialRateRevisionStatus.Approved,
            EffectiveFrom = new DateOnly(2026, 1, 1),
            CreatedByUserId = 1,
            UpdatedByUserId = 1,
            Lines =
            [
                new MaterialRateLine
                {
                    MaterialCode = "PACKAGE",
                    MaterialName = "Gói tiêu chuẩn",
                    Unit = "m2",
                    AmountPerSqm = 10_000_000m,
                },
            ],
        };
        _db.MaterialRateCatalogs.Add(catalog);
        _db.MaterialRateRevisions.Add(revision);
        _db.SaveChanges();
        _rateCatalogId = catalog.Id;
    }

    public void Dispose() => _db.Dispose();

    // ---------------- Create ----------------

    [Fact]
    public async Task CreationOptions_CanIncludeReadableCustomersWithoutOpportunitiesButOmitsArchivedCustomers()
    {
        var (user, eligible) = await SeedOpportunityAsync();
        var (_, foreignOpportunity) = await SeedOpportunityAsync();
        var newCustomer = new Customer { Name = "New customer", OwnerUserId = user.Id, SourceCode = "marketing" };
        var archivedCustomer = new Customer
        {
            Name = "Archived customer",
            OwnerUserId = user.Id,
            SourceCode = "marketing",
            ArchivedAt = DateTime.UtcNow,
        };
        _db.Customers.AddRange(newCustomer, archivedCustomer);
        await _db.SaveChangesAsync();

        Task<QuoteCreationOptions> Lookup(bool canViewCustomers, bool canManageOpportunities, int? customerId = null) =>
            _sut.GetCreationOptionsAsync(user.Id, false, canViewCustomers, false, canManageOpportunities,
                customerId, null, null, (_, _) => Task.FromResult(false), null, default);

        Assert.Equal(eligible.CustomerId, Assert.Single((await Lookup(false, false)).Customers).Id);
        var readable = await Lookup(true, false);
        Assert.Equal(new[] { eligible.CustomerId, newCustomer.Id }.Order(), readable.Customers.Select(c => c.Id).Order());
        var found = await _sut.GetCreationOptionsAsync(user.Id, false, true, false, false,
            null, null, null, (_, _) => Task.FromResult(false), " New cust ", default);
        Assert.Equal(newCustomer.Id, Assert.Single(found.Customers).Id);
        Assert.Equal("scope", (await Lookup(true, true, foreignOpportunity.CustomerId)).EmptyReason);
        Assert.Equal("scope", (await Lookup(true, true, archivedCustomer.Id)).EmptyReason);
        var empty = await Lookup(true, false, newCustomer.Id);
        Assert.Equal("noOpportunity", empty.EmptyReason);
        Assert.False(empty.CanCreateOpportunity);
        Assert.True((await Lookup(true, true, newCustomer.Id)).CanCreateOpportunity);
    }

    [Fact]
    public async Task CreationOptions_UsesQuoteScopeAndReturnsOnlyLinksTheCallerCanOpen()
    {
        var (user, eligible) = await SeedOpportunityAsync();
        var pendingProject = new OperationalProject { Code = "P-PENDING", Name = "Pending project", CustomerId = eligible.CustomerId };
        var pending = new Opportunity
        {
            Name = "Pending gate",
            CustomerId = eligible.CustomerId,
            OperationalProject = pendingProject,
            OwnerUserId = user.Id,
            Stage = OpportunityStage.Prospecting,
        };
        var unlinked = new Opportunity
        {
            Name = "Missing project",
            CustomerId = eligible.CustomerId,
            OwnerUserId = user.Id,
            Stage = OpportunityStage.Proposal,
        };
        _db.Opportunities.AddRange(pending, unlinked);
        await _db.SaveChangesAsync();

        async Task<QuoteCreationOptions> Lookup(int? projectId, bool canOpen) =>
            await _sut.GetCreationOptionsAsync(user.Id, false, false, false, false,
                eligible.CustomerId, projectId, null, (_, _) => Task.FromResult(canOpen), null, default);

        var options = await Lookup(null, false);
        Assert.Equal(eligible.Id, Assert.Single(options.Opportunities).Id);
        Assert.Equal(2, options.Projects.Count);

        var gated = await Lookup(pendingProject.Id, true);
        Assert.Empty(gated.Opportunities);
        Assert.Equal("gateRequired", gated.EmptyReason);
        Assert.Equal(pending.Id, Assert.Single(gated.Blockers!).Id);
        Assert.Equal("scope", (await Lookup(pendingProject.Id, false)).EmptyReason);

        eligible.Stage = OpportunityStage.Lost;
        await _db.SaveChangesAsync();
        Assert.Equal("gateRequired", (await Lookup(null, true)).EmptyReason);
        pending.Stage = OpportunityStage.Lost;
        await _db.SaveChangesAsync();
        var missing = await Lookup(null, true);
        Assert.Equal("projectRequired", missing.EmptyReason);
        Assert.Equal(unlinked.Id, Assert.Single(missing.Blockers!).Id);
    }

    [Fact]
    public async Task BasicDraft_WaitsForApprovedInputPriceBeforeOutputPricing()
    {
        var (user, opportunity) = await SeedOpportunityAsync();
        var created = await _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opportunity.Id,
            DraftOnly = true,
            Note = "Chờ Cung ứng báo giá vật tư cho dự án NICON",
        }, user.Id, canManage: true);

        Assert.Equal("Draft", created.Status);
        Assert.Equal(0, created.GrandTotal);
        Assert.Null(created.InputPriceOfferId);
        Assert.Null(created.RateOverrideReason);

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.UpdateAsync(
            created.Id, new UpdateQuoteRequest
            {
                RowVersion = created.RowVersion,
                Method = QuoteMethod.Boq,
                AreaSqm = 100,
                UnitPricePerSqm = 10_000_000,
                MaterialRateCatalogId = _rateCatalogId,
                PricingEffectiveDate = _pricingDate,
            }, user.Id, canManage: true, canSeeAll: true));

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.SubmitAsync(
            created.Id, new QuoteWorkflowRequest { RowVersion = created.RowVersion },
            user.Id, canManage: true, canSeeAll: true));
        Assert.Equal(QuoteStatus.Draft, (await _db.Quotes.SingleAsync(q => q.Id == created.Id)).Status);
    }

    // 13/11/2026: the BOQ approved in the input-price work package is approved input pricing.
    [Fact]
    public async Task BasicDraft_PricesFromTheApprovedProjectBoqWithoutASupplierOffer()
    {
        var (user, opportunity) = await SeedOpportunityAsync();
        var draft = await _sut.CreateAsync(new CreateQuoteRequest { OpportunityId = opportunity.Id, DraftOnly = true },
            user.Id, canManage: true);

        // Without an approved project BOQ the method still waits for input pricing.
        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.UpdateAsync(draft.Id, new UpdateQuoteRequest
        {
            RowVersion = draft.RowVersion,
            Method = QuoteMethod.Boq,
        }, user.Id, canManage: true, canSeeAll: true));

        var boq = await SeedApprovedProjectBoqAsync(opportunity.OperationalProjectId!.Value, user.Id,
            ("Đầu báo khói", "cái", 50m, 420_000m));
        var priced = await _sut.UpdateAsync(draft.Id, new UpdateQuoteRequest
        {
            RowVersion = draft.RowVersion,
            Method = QuoteMethod.Boq,
            ProjectBoqRevisionId = boq.Id,
            VatPercent = 8m,
        }, user.Id, canManage: true, canSeeAll: true);

        Assert.Null(priced!.InputPriceOfferId);
        Assert.Equal(("Boq", boq.Id, 21_000_000m), (priced.Method, priced.ProjectBoqRevisionId, priced.Subtotal));
    }

    [Fact]
    public async Task BasicDraft_RejectsPricingInCreatePayload()
    {
        var (user, opportunity) = await SeedOpportunityAsync();

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.CreateAsync(
            new CreateQuoteRequest
            {
                OpportunityId = opportunity.Id,
                DraftOnly = true,
                AreaSqm = 100,
            }, user.Id, canManage: true));

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.CreateAsync(
            new CreateQuoteRequest
            {
                OpportunityId = opportunity.Id,
                DraftOnly = true,
                Method = QuoteMethod.Boq,
            }, user.Id, canManage: true));

        Assert.Empty(_db.Quotes);
    }

    [Fact]
    public async Task Create_CapturesTheActiveCurrency_AndKeepsItWhenTheSettingChanges()
    {
        _db.SiteSettings.Add(new SiteSettings { CurrencyCode = "USD", UsdVndRate = 25_000m });
        await _db.SaveChangesAsync();
        var (user, opportunity) = await SeedOpportunityAsync();

        var created = await _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opportunity.Id,
            DraftOnly = true,
        }, user.Id, canManage: true);

        Assert.Equal("USD", created.Currency);
        var stored = await _db.Quotes.SingleAsync(quote => quote.Id == created.Id);
        Assert.Equal("USD", stored.Currency);

        var settings = await _db.SiteSettings.SingleAsync();
        settings.CurrencyCode = "VND";
        await _db.SaveChangesAsync();

        var detail = await _sut.GetAsync(created.Id, user.Id, canSeeAll: true);
        Assert.Equal("USD", detail!.Currency);
    }

    [Fact]
    public async Task Create_UsesThePricingCatalogCurrency()
    {
        _db.SiteSettings.Add(new SiteSettings { CurrencyCode = "USD", UsdVndRate = 25_000m });
        await _db.SaveChangesAsync();
        var (user, opportunity) = await SeedOpportunityAsync();

        var created = await _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opportunity.Id,
            Method = QuoteMethod.UnitCost,
            AreaSqm = 100m,
            MaterialRateCatalogId = _rateCatalogId,
            PricingEffectiveDate = _pricingDate,
            VatPercent = 0m,
        }, user.Id, canManage: true);

        Assert.Equal("VND", created.Currency);
        Assert.Equal(10_000_000m, created.UnitPricePerSqm);
        Assert.Equal(1_000_000_000m, created.GrandTotal);
    }

    [Fact]
    public async Task Update_AdoptsTheCurrencyOfTheAppliedPricingCatalog()
    {
        var (user, opportunity) = await SeedOpportunityAsync();
        var created = await _sut.CreateAsync(
            NewUnitCostRequest(opportunity.Id), user.Id, canManage: true);
        Assert.Equal("VND", created.Currency);

        var (usdCatalog, _) = await SeedApprovedRateRevisionAsync(
            MaterialRateCatalogType.InvestmentRate, currency: "USD");
        var updated = await _sut.UpdateAsync(created.Id, new UpdateQuoteRequest
        {
            RowVersion = created.RowVersion,
            Method = QuoteMethod.UnitCost,
            AreaSqm = 100m,
            MaterialRateCatalogId = usdCatalog.Id,
            PricingEffectiveDate = _pricingDate,
            VatPercent = 8m,
        }, user.Id, canManage: true, canSeeAll: true);

        Assert.Equal("USD", updated!.Currency);
        Assert.Equal(10_000_000m, updated.UnitPricePerSqm);
    }

    [Fact]
    public async Task BasicDraft_SelectsOutputMethodAfterApprovedProcurementOffer()
    {
        var (owner, opportunity) = await SeedOpportunityAsync();
        var draft = await _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opportunity.Id,
            DraftOnly = true,
        }, owner.Id, canManage: true);
        var otherDraft = await _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opportunity.Id,
            DraftOnly = true,
        }, owner.Id, canManage: true);
        var procurementLead = await SeedUserAsync();
        var group = new RoleGroup { Code = "PROCUREMENT", LabelKey = "rbac.group.procurement" };
        var vendor = new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = "NICON-SUPPLIER-01",
            CompanyName = "Công ty Vật liệu Xây dựng NICON",
            VendorType = VendorType.Supplier,
            CreatedByUserId = procurementLead.Id,
        };
        var package = new DepartmentWorkPackage
        {
            Code = "WP-NICON-INPUT-01",
            Kind = WorkPackageKind.Project,
            Purpose = WorkPackagePurpose.ProcurementInputPricing,
            Name = "Giá đầu vào vật tư dự án NICON",
            OperationalProjectId = opportunity.OperationalProjectId,
            SourceOpportunityId = opportunity.Id,
            SourceQuoteId = draft.Id,
            DepartmentRoleGroup = group,
            LeadUserId = procurementLead.Id,
            Status = WorkPackageStatus.Active,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
        };
        var offer = new ProcurementInputPriceOffer
        {
            WorkPackage = package,
            Vendor = vendor,
            SupplierReference = "BG-NICON-INPUT-01",
            ValidUntil = DateTime.UtcNow.AddDays(30),
            Status = InputPriceOfferStatus.Approved,
            CreatedByUserId = procurementLead.Id,
            UpdatedByUserId = procurementLead.Id,
            ApprovedByUserId = owner.Id,
            Lines =
            [
                new ProcurementInputPriceLine
                {
                    ItemCode = "THEP-01",
                    Description = "Thép kết cấu",
                    Unit = "kg",
                    Quantity = 100,
                    UnitPrice = 25_000,
                    Amount = 2_500_000,
                    SortOrder = 1,
                },
            ],
        };
        _db.ProcurementInputPriceOffers.Add(offer);
        await _db.SaveChangesAsync();
        var boq = await SeedApprovedProjectBoqAsync(opportunity.OperationalProjectId!.Value, owner.Id,
            ("Thép kết cấu", "kg", 100m, 30_000m));

        var wrongQuote = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.UpdateAsync(
            otherDraft.Id, new UpdateQuoteRequest
            {
                RowVersion = otherDraft.RowVersion,
                Method = QuoteMethod.Boq,
                InputPriceOfferId = offer.Id,
                ProjectBoqRevisionId = boq.Id,
            }, owner.Id, canManage: true, canSeeAll: true));
        Assert.Contains("Báo giá khác", wrongQuote.Message);
        Assert.Null((await _db.Quotes.SingleAsync(item => item.Id == otherDraft.Id)).InputPriceOfferId);
        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.UpdateAsync(draft.Id,
            new UpdateQuoteRequest
            {
                RowVersion = draft.RowVersion,
                InputPriceOfferId = offer.Id,
                ProjectBoqRevisionId = boq.Id,
            }, owner.Id, canManage: true, canSeeAll: true));
        var priced = await _sut.UpdateAsync(draft.Id, new UpdateQuoteRequest
        {
            RowVersion = draft.RowVersion,
            Method = QuoteMethod.Boq,
            InputPriceOfferId = offer.Id,
            ProjectBoqRevisionId = boq.Id,
        }, owner.Id, canManage: true, canSeeAll: true);

        Assert.Equal(offer.Id, priced!.InputPriceOfferId);
        Assert.Equal("Boq", priced.Method);
        Assert.Equal(3_240_000, priced.GrandTotal);
        Assert.Contains("BG-NICON-INPUT-01", priced.InputPriceSnapshotJson);

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.UpdateAsync(draft.Id,
            new UpdateQuoteRequest
            {
                RowVersion = priced.RowVersion,
                Method = QuoteMethod.UnitCost,
                InputPriceOfferId = offer.Id,
                AreaSqm = 100,
                UnitPricePerSqm = 10_000_000,
            }, owner.Id, canManage: true, canSeeAll: true));
    }

    [Fact]
    public async Task CreateAsync_RejectsQuoteOnLostOpportunity()
    {
        var (user, opp) = await SeedOpportunityAsync(OpportunityStage.Lost);

        var ex = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.CreateAsync(
            NewUnitCostRequest(opp.Id), user.Id, canManage: true));

        Assert.Contains("đã Thua", ex.Message);
        Assert.DoesNotContain("Lost", ex.Message);
        Assert.Empty(_db.Quotes);
    }

    [Theory]
    [InlineData(OpportunityStage.Prospecting)]
    [InlineData(OpportunityStage.Qualification)]
    public async Task CreateAsync_BeforeGate1_IsRejectedUntilAssessmentApproved(OpportunityStage stage)
    {
        var (user, opp) = await SeedOpportunityAsync(stage);

        var ex = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.CreateAsync(
            NewUnitCostRequest(opp.Id), user.Id, canManage: true));

        Assert.Equal(OpportunityAssessmentService.GateRequiredCode, ex.Code);
        Assert.Empty(_db.Quotes);

        _db.OpportunityAssessments.Add(new OpportunityAssessment
        {
            OpportunityId = opp.Id,
            Status = OpportunityAssessmentStatus.Approved,
        });
        await _db.SaveChangesAsync();

        await _sut.CreateAsync(NewUnitCostRequest(opp.Id), user.Id, canManage: true);

        Assert.Single(_db.Quotes);
    }

    [Fact]
    public async Task CreateAsync_OnWonOpportunity_CreatesAndLinksWinningQuote()
    {
        var (user, opp) = await SeedOpportunityAsync(OpportunityStage.Won);

        var created = await _sut.CreateAsync(
            NewUnitCostRequest(opp.Id), user.Id, canManage: true);

        Assert.Single(_db.Quotes);
        var savedOpportunity = await _db.Opportunities.SingleAsync(o => o.Id == opp.Id);
        Assert.Equal(created.Id, savedOpportunity.WonQuoteId);
        Assert.Equal(opp.CustomerId, created.CustomerId);
        Assert.Equal(opp.OwnerUserId, created.OwnerUserId);
    }

    [Fact]
    public async Task CreateAsync_OnWonOpportunityWithWinningQuote_RejectsDuplicate()
    {
        var (user, opp) = await SeedOpportunityAsync(OpportunityStage.Won);
        var created = await _sut.CreateAsync(
            NewUnitCostRequest(opp.Id), user.Id, canManage: true);

        var ex = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.CreateAsync(
            NewUnitCostRequest(opp.Id), user.Id, canManage: true));

        Assert.Contains(created.Id.ToString(), ex.Message);
        Assert.Single(_db.Quotes);
    }

    [Fact]
    public async Task SubmitAsync_RejectsWhenOpportunityWentLostAfterQuoteWasDrafted()
    {
        var (user, opp) = await SeedOpportunityAsync();
        var quote = await _sut.CreateAsync(NewUnitCostRequest(opp.Id), user.Id, canManage: true);

        var tracked = await _db.Opportunities.SingleAsync(o => o.Id == opp.Id);
        tracked.Stage = OpportunityStage.Lost;
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.SubmitAsync(
            quote.Id, new QuoteWorkflowRequest(), user.Id, canManage: true, canSeeAll: true));

        Assert.Contains("đã Thua", ex.Message);

        var saved = await _db.Quotes.SingleAsync(q => q.Id == quote.Id);
        Assert.Equal(QuoteStatus.Draft, saved.Status);
    }

    [Fact]
    public async Task SubmitAsync_WinningQuoteOfWonOpportunity_GoesThroughApproval()
    {
        // NC-03: an opportunity marked Won before any quote still needs its quote approved for the contract.
        var (user, opp) = await SeedOpportunityAsync(OpportunityStage.Won);
        var quote = await _sut.CreateAsync(NewUnitCostRequest(opp.Id), user.Id, canManage: true);

        var submitted = await _sut.SubmitAsync(
            quote.Id, new QuoteWorkflowRequest(), user.Id, canManage: true, canSeeAll: true);

        Assert.Equal("PendingApproval", submitted!.Status);
    }

    [Fact]
    public async Task SubmitAsync_OtherQuoteOfWonOpportunity_StaysClosed()
    {
        var (user, opp) = await SeedOpportunityAsync();
        var losing = await _sut.CreateAsync(NewUnitCostRequest(opp.Id), user.Id, canManage: true);
        var winning = await _sut.CreateAsync(NewUnitCostRequest(opp.Id), user.Id, canManage: true);
        var tracked = await _db.Opportunities.SingleAsync(o => o.Id == opp.Id);
        tracked.Stage = OpportunityStage.Won;
        tracked.WonQuoteId = winning.Id;
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.SubmitAsync(
            losing.Id, new QuoteWorkflowRequest(), user.Id, canManage: true, canSeeAll: true));

        Assert.Contains("đã Thắng với báo giá khác", ex.Message);
        Assert.Equal(QuoteStatus.Draft, (await _db.Quotes.SingleAsync(q => q.Id == losing.Id)).Status);
    }

    [Fact]
    public async Task SubmitAsync_ReportsPermissionFailure_BeforeOpportunityStage()
    {
        var (user, opp) = await SeedOpportunityAsync();
        var quote = await _sut.CreateAsync(NewUnitCostRequest(opp.Id), user.Id, canManage: true);

        var tracked = await _db.Opportunities.SingleAsync(o => o.Id == opp.Id);
        tracked.Stage = OpportunityStage.Lost;
        await _db.SaveChangesAsync();

        // Without the permission the caller must hear about the permission, not
        // about the opportunity — otherwise the stage of a record they may not even
        // be allowed to see leaks out.
        var ex = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.SubmitAsync(
            quote.Id, new QuoteWorkflowRequest(), user.Id, canManage: false, canSeeAll: true));

        Assert.DoesNotContain("Lost", ex.Message);
    }

    [Fact]
    public async Task CreateAsync_WithoutManagePermission_Throws()
    {
        var (user, opp) = await SeedOpportunityAsync();

        var ex = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.CreateAsync(
            NewUnitCostRequest(opp.Id), user.Id, canManage: false));
        Assert.Contains("quyền", ex.Message);
    }

    [Fact]
    public async Task CreateAsync_OrdinarySalesCannotAssignAnotherOwner()
    {
        var (user, opportunity) = await SeedOpportunityAsync();
        var other = new ApplicationUser
        {
            PhoneNumber = Guid.NewGuid().ToString("N")[..12],
            FullName = "Other owner",
            Email = $"other-{Guid.NewGuid():N}@nihome.test",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(other);
        await _db.SaveChangesAsync();
        var request = NewUnitCostRequest(opportunity.Id);
        request.OwnerUserId = other.Id;

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.CreateAsync(
            request, user.Id, canManage: true, canSeeAll: false));

        Assert.Empty(_db.Quotes);
    }

    [Fact]
    public async Task CreateAsync_RejectsUnknownOwnerEvenWithFullScope()
    {
        var (user, opportunity) = await SeedOpportunityAsync();
        var request = NewUnitCostRequest(opportunity.Id);
        request.OwnerUserId = int.MaxValue;

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.CreateAsync(
            request, user.Id, canManage: true, canSeeAll: true));

        Assert.Empty(_db.Quotes);
    }

    [Fact]
    public async Task CreateAsync_UnitCost_ComputesTotalsAndAssignsCode()
    {
        var (user, opp) = await SeedOpportunityAsync();

        var resp = await _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opp.Id,
            Method = QuoteMethod.UnitCost,
            AreaSqm = 100m,
            UnitPricePerSqm = 10_000_000m,
            MaterialRateCatalogId = _rateCatalogId,
            PricingEffectiveDate = _pricingDate,
            DiscountPercent = 10m,
            VatPercent = 8m,
        }, user.Id, canManage: true);

        Assert.Equal("QT-" + DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).Year + "-0001", resp.Code);
        Assert.Equal(1_000_000_000m, resp.Subtotal);            // 100 × 10,000,000
        // afterDiscount = 900,000,000 ; vat 8% = 72,000,000 → grand 972,000,000
        Assert.Equal(972_000_000m, resp.GrandTotal);
        Assert.Equal("Draft", resp.Status);
        Assert.Equal(1, resp.Version);
        Assert.False(string.IsNullOrWhiteSpace(resp.GrandTotalInWords));
    }

    [Fact]
    public async Task CreateAsync_Boq_CopiesTheApprovedProjectBoqLinesAndSumsThem()
    {
        var (user, opp) = await SeedOpportunityAsync();
        var boq = await SeedApprovedProjectBoqAsync(opp.OperationalProjectId!.Value, user.Id,
            ("Bê tông", "m3", 12m, 1_200_000m), ("Cốt thép", "kg", 850m, 25_000m));

        var resp = await _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opp.Id,
            Method = QuoteMethod.Boq,
            ProjectBoqRevisionId = boq.Id,
            DiscountPercent = 0m,
            VatPercent = 10m,
        }, user.Id, canManage: true);

        // 12 × 1.2M = 14.4M ; 850 × 25k = 21.25M ; subtotal = 35.65M ; vat 10% → grand 39.215M
        Assert.Equal(boq.Id, resp.ProjectBoqRevisionId);
        Assert.Equal(1, resp.ProjectBoqRevisionNumber);
        Assert.Equal(35_650_000m, resp.Subtotal);
        Assert.Equal(39_215_000m, resp.GrandTotal);
        Assert.Equal(["S01-R0016", "S01-R0017"], resp.Items.Select(item => item.ItemCode));
        Assert.Equal(("Bê tông", "m3", 12m, 14_400_000m), (resp.Items[0].Name, resp.Items[0].Unit, resp.Items[0].Quantity, resp.Items[0].Amount));
    }

    // Owner decision 2026-12-09 (spec 006 FR-004b): a kept-file BOQ ("Mẫu BOQ khác") has no lines, so it does
    // not block the BOQ quote; Sales types the quote value from the file instead.
    [Fact]
    public async Task CreateAsync_Boq_FromAKeptFileBoq_NeedsTheTypedValueAndPricesFromIt()
    {
        var (user, opp) = await SeedOpportunityAsync();
        var boq = await SeedApprovedProjectBoqAsync(opp.OperationalProjectId!.Value, user.Id);
        boq.TemplateCode = ProjectBoqTemplateCatalog.OtherCode;
        boq.SourceFileName = "BOQ-C-hawk.xlsx";
        await _db.SaveChangesAsync();
        CreateQuoteRequest Request(decimal? typed) => new()
        {
            OpportunityId = opp.Id,
            Method = QuoteMethod.Boq,
            ProjectBoqRevisionId = boq.Id,
            BoqManualSubtotal = typed,
            DiscountPercent = 0m,
            VatPercent = 10m,
        };

        var missing = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.CreateAsync(Request(null), user.Id, canManage: true));
        var resp = await _sut.CreateAsync(Request(1_250_000_000m), user.Id, canManage: true);

        Assert.Equal("QUOTE_BOQ_MANUAL_SUBTOTAL_REQUIRED", missing.Code);
        Assert.Equal(1_250_000_000m, resp.Subtotal);
        Assert.Equal(1_375_000_000m, resp.GrandTotal);
        Assert.Equal(("BOQ-C-hawk.xlsx", 1m, 1_250_000_000m), (resp.Items.Single().Name, resp.Items[0].Quantity, resp.Items[0].Amount));
    }

    [Fact]
    public async Task UpdateAsync_Boq_KeptFileValue_RepricesOnlyWhenChangedAndStillLatest()
    {
        var (user, opp) = await SeedOpportunityAsync();
        var boq = await SeedApprovedProjectBoqAsync(opp.OperationalProjectId!.Value, user.Id);
        boq.TemplateCode = ProjectBoqTemplateCatalog.OtherCode;
        boq.SourceFileName = "BOQ-C-hawk.xlsx";
        await _db.SaveChangesAsync();
        var quote = await _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opp.Id,
            Method = QuoteMethod.Boq,
            ProjectBoqRevisionId = boq.Id,
            BoqManualSubtotal = 1_000_000_000m,
        }, user.Id, canManage: true);
        UpdateQuoteRequest Request(string rowVersion, decimal typed, string? note = null) => new()
        {
            RowVersion = rowVersion,
            Method = QuoteMethod.Boq,
            ProjectBoqRevisionId = boq.Id,
            BoqManualSubtotal = typed,
            Note = note,
        };

        // A note alone keeps the line; a negative value gets the coded error, not a generic one.
        var noted = await _sut.UpdateAsync(quote.Id, Request(quote.RowVersion, 1_000_000_000m, "Gửi bản giấy"),
            user.Id, canManage: true, canSeeAll: true) ?? throw new InvalidOperationException();
        var negative = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.UpdateAsync(quote.Id,
            Request(noted.RowVersion, -5m), user.Id, canManage: true, canSeeAll: true));
        Assert.Equal(quote.Items.Single().Id, noted.Items.Single().Id);
        Assert.Equal("QUOTE_BOQ_MANUAL_SUBTOTAL_REQUIRED", negative.Code);

        // Once a newer BOQ is approved, the old kept file cannot be re-priced.
        await SeedApprovedProjectBoqAsync(opp.OperationalProjectId!.Value, user.Id, ("Đầu báo khói", "cái", 1m, 1m));
        var stale = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.UpdateAsync(quote.Id,
            Request(noted.RowVersion, 1_100_000_000m), user.Id, canManage: true, canSeeAll: true));
        Assert.Contains("mới nhất", stale.Message);
        Assert.Equal(1_000_000_000m, (await _db.Quotes.AsNoTracking().SingleAsync(x => x.Id == quote.Id)).Subtotal);
    }

    [Fact]
    public async Task CreateAsync_Boq_WithoutProjectBoq_Throws()
    {
        var (user, opp) = await SeedOpportunityAsync();

        var exception = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opp.Id,
            Method = QuoteMethod.Boq,
        }, user.Id, canManage: true));

        Assert.Contains("BOQ dự án đã duyệt", exception.Message);
        Assert.Empty(_db.Quotes);
    }

    [Fact]
    public async Task CreateAsync_UnitCost_RejectsBoqCatalog()
    {
        var (user, opportunity) = await SeedOpportunityAsync();
        var (catalog, _) = await SeedApprovedRateRevisionAsync(MaterialRateCatalogType.Boq);

        var exception = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opportunity.Id,
            Method = QuoteMethod.UnitCost,
            AreaSqm = 100m,
            MaterialRateCatalogId = catalog.Id,
            PricingEffectiveDate = _pricingDate,
        }, user.Id, canManage: true));

        Assert.Contains("đã duyệt có hiệu lực", exception.Message);
        Assert.Empty(_db.Quotes);
    }

    [Theory]
    [InlineData("catalog")]
    [InlineData("lines")]
    [InlineData("draftBoq")]
    [InlineData("olderRevision")]
    [InlineData("otherProject")]
    public async Task CreateAsync_Boq_AcceptsOnlyTheLatestApprovedBoqOfItsProject(string scenario)
    {
        var (user, opportunity) = await SeedOpportunityAsync();
        var projectId = opportunity.OperationalProjectId!.Value;
        var (catalog, _) = await SeedApprovedRateRevisionAsync(MaterialRateCatalogType.Boq);
        var older = await SeedApprovedProjectBoqAsync(projectId, user.Id, ("Bê tông", "m3", 10m, 1_000_000m));
        var latest = await SeedApprovedProjectBoqAsync(projectId, user.Id, ("Bê tông", "m3", 12m, 1_000_000m));
        var draft = await SeedApprovedProjectBoqAsync(projectId, user.Id, ("Bê tông", "m3", 14m, 1_000_000m));
        draft.Status = ProjectBoqRevisionStatus.Draft;
        var (_, otherOpportunity) = await SeedOpportunityAsync();
        var other = await SeedApprovedProjectBoqAsync(otherOpportunity.OperationalProjectId!.Value, user.Id, ("Thép", "kg", 1m, 1m));
        await _db.SaveChangesAsync();

        var exception = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opportunity.Id,
            Method = QuoteMethod.Boq,
            ProjectBoqRevisionId = scenario switch
            {
                "draftBoq" => draft.Id,
                "olderRevision" => older.Id,
                "otherProject" => other.Id,
                _ => latest.Id,
            },
            MaterialRateCatalogId = scenario == "catalog" ? catalog.Id : null,
            PricingEffectiveDate = scenario == "catalog" ? _pricingDate : null,
            Items = scenario == "lines"
                ? [new QuoteItemInput { Name = "Bê tông", Unit = "m3", Quantity = 1m, UnitPrice = 1m }]
                : [],
        }, user.Id, canManage: true));

        Assert.Contains(scenario switch
        {
            "catalog" => "không dùng danh mục",
            "lines" => "không nhập tay",
            _ => "mới nhất (R2)",
        }, exception.Message);
        Assert.Empty(_db.Quotes);
    }

    [Fact]
    public async Task CreateAsync_BoqRoundsMidpointAwayFromZeroUsingPersistedValues()
    {
        var (user, opportunity) = await SeedOpportunityAsync();
        var boq = await SeedApprovedProjectBoqAsync(opportunity.OperationalProjectId!.Value, user.Id,
            ("Hạng mục làm tròn", "m2", 1.005m, 1m));

        var result = await _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opportunity.Id,
            Method = QuoteMethod.Boq,
            ProjectBoqRevisionId = boq.Id,
            DiscountPercent = 0m,
            VatPercent = 0m,
        }, user.Id, canManage: true);

        var item = Assert.Single(result.Items);
        Assert.Equal(1.005m, item.Quantity);
        Assert.Equal(1m, item.UnitPrice);
        Assert.Equal(1.01m, item.Amount);
        Assert.Equal(1.01m, result.Subtotal);
        Assert.Equal(1.01m, result.GrandTotal);
    }

    [Theory]
    [InlineData("area")]
    [InlineData("unitPrice")]
    [InlineData("discount")]
    [InlineData("vat")]
    public async Task CreateAsync_RejectsFixedScaleValuesThatSqlWouldRound(string field)
    {
        var (user, opportunity) = await SeedOpportunityAsync();

        var exception = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opportunity.Id,
            Method = QuoteMethod.UnitCost,
            MaterialRateCatalogId = _rateCatalogId,
            PricingEffectiveDate = _pricingDate,
            AreaSqm = field == "area" ? 100.001m : 100m,
            UnitPricePerSqm = field == "unitPrice" ? 10_000_000.001m : 10_000_000m,
            RateOverrideReason = "Điều chỉnh đơn giá kiểm thử",
            DiscountPercent = field == "discount" ? 1.001m : 0m,
            VatPercent = field == "vat" ? 1.001m : 0m,
        }, user.Id, canManage: true, canOverrideRate: true));

        Assert.Contains("tối đa 2 số lẻ", exception.Message);
        Assert.Empty(_db.Quotes);
    }

    // ---------------- Workflow state machine ----------------

    [Fact]
    public async Task Submit_FromDraft_MovesToPendingApproval()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();

        var resp = await _sut.SubmitAsync(quote.Id, new(), user.Id, canManage: true, canSeeAll: true);

        Assert.NotNull(resp);
        Assert.Equal("PendingApproval", resp!.Status);
        Assert.NotNull(resp.SubmittedAt);
    }

    [Fact]
    public async Task Submit_FromNonDraft_Throws()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);

        await Assert.ThrowsAsync<QuoteOperationException>(() =>
            _sut.SubmitAsync(quote.Id, new(), user.Id, true, true));
    }

    // ---------------- Quote type, expected cost and margin (M-02) ----------------

    [Theory]
    [InlineData(1_000_000_000, 10, 720_000_000, 20.0)]
    [InlineData(1_000_000_000, 0, 1_100_000_000, -10.0)]
    public void ExpectedMarginPercent_IsPriceAfterDiscountMinusCostOverPrice(
        decimal subtotal, decimal discount, decimal cost, decimal expected)
    {
        Assert.Equal(expected, QuoteService.ExpectedMarginPercent(subtotal, discount, cost));
    }

    [Fact]
    public void ExpectedMarginPercent_IsNullWithoutCostOrWithZeroPrice()
    {
        Assert.Null(QuoteService.ExpectedMarginPercent(1_000_000_000m, 0m, null));
        Assert.Null(QuoteService.ExpectedMarginPercent(0m, 0m, 100m));
    }

    private async Task<(ApplicationUser User, QuoteResponse Quote)> CreateMarginQuoteAsync()
    {
        var (user, opp) = await SeedOpportunityAsync();
        var request = NewUnitCostRequest(opp.Id);
        request.DiscountPercent = 10m;
        request.ExpectedCost = 720_000_000m;
        return (user, await _sut.CreateAsync(request, user.Id, canManage: true));
    }

    [Fact]
    public async Task Create_ReportsTypeCostAndMargin()
    {
        var (_, quote) = await CreateMarginQuoteAsync();

        Assert.Equal("Construction", quote.Type);
        Assert.Equal(720_000_000m, quote.ExpectedCost);
        Assert.Equal(20.0m, quote.ExpectedMarginPercent);
    }

    [Fact]
    public async Task Submit_MarginBelowThreshold_IsBlockedWithBothNumbers_AndPassesOnceCleared()
    {
        var (user, quote) = await CreateMarginQuoteAsync();
        _db.SiteSettings.Add(new SiteSettings { QuoteMinMarginPercent = 25m });
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<QuoteOperationException>(() =>
            _sut.SubmitAsync(quote.Id, new(), user.Id, true, true));

        Assert.Equal("QUOTE_MARGIN_BELOW_THRESHOLD", error.Code);
        Assert.Contains("20.0", error.Message);
        Assert.Contains("25", error.Message);
        Assert.Equal(QuoteStatus.Draft, (await _db.Quotes.SingleAsync(q => q.Id == quote.Id)).Status);

        (await _db.SiteSettings.SingleAsync()).QuoteMinMarginPercent = null;
        await _db.SaveChangesAsync();

        var submitted = await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        Assert.Equal("PendingApproval", submitted!.Status);
    }

    [Fact]
    public async Task Submit_WithoutTypeOrExpectedCost_IsBlocked()
    {
        var (user, opp) = await SeedOpportunityAsync();
        var request = NewUnitCostRequest(opp.Id);
        request.Type = null;
        var withoutType = await _sut.CreateAsync(request, user.Id, canManage: true);
        request.Type = ContractType.Design;
        request.ExpectedCost = null;
        var withoutCost = await _sut.CreateAsync(request, user.Id, canManage: true);

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.SubmitAsync(withoutType.Id, new(), user.Id, true, true));
        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.SubmitAsync(withoutCost.Id, new(), user.Id, true, true));
    }

    [Fact]
    public async Task Create_RejectsATypeOutsideDesignConstructionAndDesignAndBuild()
    {
        var (user, opp) = await SeedOpportunityAsync();
        var request = NewUnitCostRequest(opp.Id);
        request.Type = ContractType.Supply;

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.CreateAsync(request, user.Id, canManage: true));
    }

    [Fact]
    public async Task Update_ChangingTheCostOfAnApprovedQuote_SpawnsADraftVersionThatKeepsTheOldCost()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        quote.Type = ContractType.Construction;
        quote.ExpectedCost = 500_000_000m;
        quote.Status = QuoteStatus.Approved;
        await _db.SaveChangesAsync();

        var updated = await _sut.UpdateAsync(quote.Id, new UpdateQuoteRequest
        {
            AreaSqm = quote.AreaSqm,
            UnitPricePerSqm = quote.UnitPricePerSqm,
            DiscountPercent = quote.DiscountPercent,
            VatPercent = quote.VatPercent,
            ExpectedCost = 600_000_000m,
        }, user.Id, canManage: true, canSeeAll: true);

        Assert.Equal(2, updated!.Version);
        Assert.Equal("Draft", updated.Status);
        Assert.Equal(600_000_000m, updated.ExpectedCost);
        var versions = await _sut.GetVersionsAsync(quote.Id, user.Id, canSeeAll: true);
        Assert.Equal(500_000_000m, versions!.Versions.Single(v => v.Version == 1).ExpectedCost);
        Assert.Equal("Construction", versions.Versions.Single(v => v.Version == 1).Type);
    }

    [Fact]
    public async Task EmailPreview_DoesNotShowTheExpectedCostOrMargin()
    {
        var (user, quote) = await CreateMarginQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        await _sut.ApproveAsync(quote.Id, new(), user.Id + 1, canApprove: true);

        var preview = (await _sut.GetEmailPreviewAsync(quote.Id, user.Id, true, true))!;

        Assert.DoesNotContain("720,000,000", preview.Body);
        Assert.DoesNotContain("720000000", preview.Body);
        Assert.DoesNotContain("20,0", preview.Body);
    }

    // Regression: Submit for a BOQ quote must load Items in the transition
    // guard, otherwise the "BOQ needs ≥ 1 item" check triggers false-positive.
    [Fact]
    public async Task Submit_BoqWithItems_Succeeds()
    {
        var (user, opp) = await SeedOpportunityAsync();
        var boq = await SeedApprovedProjectBoqAsync(opp.OperationalProjectId!.Value, user.Id, ("Bê tông", "m3", 10m, 1_000_000m));
        var created = await _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opp.Id,
            Method = QuoteMethod.Boq,
            Type = ContractType.Construction,
            ExpectedCost = 0m,
            ProjectBoqRevisionId = boq.Id,
            DiscountPercent = 0m,
            VatPercent = 10m,
        }, user.Id, canManage: true);

        var resp = await _sut.SubmitAsync(created.Id, new(), user.Id, true, true);
        Assert.NotNull(resp);
        Assert.Equal("PendingApproval", resp!.Status);
    }

    [Fact]
    public async Task Submit_BoqAfterANewerProjectBoqIsApproved_IsRejectedBeforeAnyEmail()
    {
        var (user, opp) = await SeedOpportunityAsync();
        var projectId = opp.OperationalProjectId!.Value;
        var boq = await SeedApprovedProjectBoqAsync(projectId, user.Id, ("Bê tông", "m3", 10m, 1_000_000m));
        var created = await _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opp.Id,
            Method = QuoteMethod.Boq,
            ProjectBoqRevisionId = boq.Id,
        }, user.Id, canManage: true);
        await SeedApprovedProjectBoqAsync(projectId, user.Id, ("Bê tông", "m3", 11m, 1_000_000m));

        var exception = await Assert.ThrowsAsync<QuoteOperationException>(() =>
            _sut.SubmitAsync(created.Id, new(), user.Id, true, true));

        Assert.Contains("bản duyệt mới hơn (R2)", exception.Message);
        Assert.Equal(QuoteStatus.Draft, (await _db.Quotes.SingleAsync(q => q.Id == created.Id)).Status);
        _approvalEmails.Verify(service => service.QueueAsync(
            It.IsAny<int>(), It.IsAny<IReadOnlyList<int>>(), It.IsAny<string?>(), It.IsAny<string?>(),
            It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Submit_LegacyBoqQuoteWithoutProjectBoq_IsRejected()
    {
        var (user, created) = await SeedApprovedBoqQuoteAsync();
        var tracked = await _db.Quotes.SingleAsync(q => q.Id == created.Id);
        tracked.Status = QuoteStatus.Draft;
        tracked.ProjectBoqRevisionId = null;
        await _db.SaveChangesAsync();

        var exception = await Assert.ThrowsAsync<QuoteOperationException>(() =>
            _sut.SubmitAsync(created.Id, new(), user.Id, true, true));

        Assert.Contains("Hãy áp dụng BOQ dự án", exception.Message);
    }

    [Fact]
    public async Task Submit_NotifiesTheChosenApproverInAppWithALinkToTheQuote()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();

        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);

        // The chosen approver (set by the approval email step) is told in-app as
        // well as by email, and the notice opens the quote directly.
        var approverId = user.Id + 1;
        _notifications.Verify(service => service.NotifyFromTemplateAsync(
            approverId, "quote.approval-requested",
            It.Is<IDictionary<string, string>>(data => data["quoteCode"] == quote.Code),
            "Quote", quote.Id, $"/admin/quotes/{quote.Id}", It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Approve_WithoutApprovePermission_Throws()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);

        await Assert.ThrowsAsync<QuoteOperationException>(() =>
            _sut.ApproveAsync(quote.Id, new(), user.Id, canApprove: false));
    }

    [Fact]
    public async Task Approve_MissingQuote_ReturnsNullWithoutQueueingDecisionEmail()
    {
        var (user, _) = await SeedApprovedReadyQuoteAsync();

        var result = await _sut.ApproveAsync(999_999, new(), user.Id + 1, canApprove: true);

        Assert.Null(result);
        _approvalEmails.Verify(service => service.QueueDecisionAsync(
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<string?>(),
            It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Approve_QueuesDecisionEmailBeforeTheQuoteLeavesPendingApproval()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        string? statusWhenQueued = null;
        _approvalEmails.Setup(service => service.QueueDecisionAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<string?>(),
                It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .Callback<int, int, bool, string?, int?, CancellationToken>((id, _, _, _, _, _) =>
                statusWhenQueued = _db.Quotes.Single(item => item.Id == id).Status.ToString())
            .Returns(Task.CompletedTask);

        await _sut.ApproveAsync(quote.Id, new() { Note = "Đồng ý" }, user.Id + 1, canApprove: true);

        Assert.Equal("PendingApproval", statusWhenQueued);
        _approvalEmails.Verify(service => service.QueueDecisionAsync(
            quote.Id, user.Id + 1, true, "Đồng ý", It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Reject_QueuesDecisionEmailWhileSubmitterIsStillRecorded()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        int? submitterWhenQueued = null;
        _approvalEmails.Setup(service => service.QueueDecisionAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<string?>(),
                It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .Callback<int, int, bool, string?, int?, CancellationToken>((id, _, _, _, _, _) =>
                submitterWhenQueued = _db.Quotes.Single(item => item.Id == id).SubmittedByUserId)
            .Returns(Task.CompletedTask);

        await _sut.RejectInternalAsync(quote.Id, new() { Note = "Thiếu giá" }, user.Id + 1, canApprove: true);

        Assert.Equal(user.Id, submitterWhenQueued);
        _approvalEmails.Verify(service => service.QueueDecisionAsync(
            quote.Id, user.Id + 1, false, "Thiếu giá", It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(QuoteStatus.Draft, (await _db.Quotes.SingleAsync(item => item.Id == quote.Id)).Status);
    }

    [Theory]
    [InlineData("approve")]
    [InlineData("return")]
    public async Task Decide_ByTheQuoteOwner_IsRefusedEvenWhenChosenBefore(string decision)
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        // The chosen approver became the owner while the quote waits.
        (await _db.Quotes.SingleAsync(item => item.Id == quote.Id)).OwnerUserId = user.Id + 1;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<QuoteOperationException>(() => decision == "approve"
            ? _sut.ApproveAsync(quote.Id, new(), user.Id + 1, canApprove: true)
            : _sut.RejectInternalAsync(quote.Id, new() { Note = "Thiếu giá" }, user.Id + 1, canApprove: true));

        Assert.Equal("QUOTE_APPROVAL_AUTHOR", error.Code);
        var saved = await _db.Quotes.AsNoTracking().SingleAsync(item => item.Id == quote.Id);
        Assert.Equal(QuoteStatus.PendingApproval, saved.Status);
        Assert.Equal(user.Id + 1, saved.ApprovalApproverUserId);
        _notifications.Verify(service => service.NotifyFromTemplateAsync(
            It.IsAny<int>(), "quote.returned", It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Approve_BySenderChosenAsApprover_IsRefusedWithTheAuthorCode()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        (await _db.Quotes.SingleAsync(item => item.Id == quote.Id)).SubmittedByUserId = user.Id + 1;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<QuoteOperationException>(() =>
            _sut.ApproveAsync(quote.Id, new(), user.Id + 1, canApprove: true));

        Assert.Equal("QUOTE_APPROVAL_AUTHOR", error.Code);
        Assert.Equal(QuoteStatus.PendingApproval, (await _db.Quotes.AsNoTracking().SingleAsync(item => item.Id == quote.Id)).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Return_WithoutAReason_IsRefusedAndChangesNothing(string? note)
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);

        var error = await Assert.ThrowsAsync<QuoteOperationException>(() =>
            _sut.RejectInternalAsync(quote.Id, new() { Note = note }, user.Id + 1, canApprove: true));

        Assert.Equal("QUOTE_RETURN_REASON_REQUIRED", error.Code);
        var saved = await _db.Quotes.AsNoTracking().SingleAsync(item => item.Id == quote.Id);
        Assert.Equal(QuoteStatus.PendingApproval, saved.Status);
        Assert.Equal(user.Id, saved.SubmittedByUserId);
        Assert.False(await _db.QuoteApprovalLogs.AnyAsync(log => log.QuoteId == quote.Id &&
            log.Action == QuoteWorkflowAction.RejectInternal));
        _approvalEmails.Verify(service => service.QueueDecisionAsync(
            It.IsAny<int>(), It.IsAny<int>(), false, It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
        _notifications.Verify(service => service.NotifyFromTemplateAsync(
            It.IsAny<int>(), "quote.returned", It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Return_WithAReason_TellsOnlyTheSenderOnceAndLogsTheReason()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);

        var returned = await _sut.RejectInternalAsync(quote.Id, new() { Note = "  Thiếu điều khoản thanh toán.  " },
            user.Id + 1, canApprove: true);

        Assert.Equal("Draft", returned!.Status);
        Assert.Equal("Thiếu điều khoản thanh toán.", (await _db.QuoteApprovalLogs
            .SingleAsync(log => log.QuoteId == quote.Id && log.Action == QuoteWorkflowAction.RejectInternal)).Note);
        // The sender is read before the return clears it; the notice carries the code, the returner and the reason.
        _notifications.Verify(service => service.NotifyFromTemplateAsync(
            user.Id, "quote.returned",
            It.Is<IDictionary<string, string>>(data => data["quoteCode"] == quote.Code &&
                data["approverName"] == "Head of Procurement" && data["reason"] == "Thiếu điều khoản thanh toán."),
            "Quote", quote.Id, $"/admin/quotes/{quote.Id}", It.IsAny<string>()), Times.Once);
        _notifications.Verify(service => service.NotifyFromTemplateAsync(
            It.IsAny<int>(), "quote.returned", It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Withdraw_DoesNotTellAnyoneTheQuoteWasReturned()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        // The chosen approver can no longer decide, so Sales may take the quote back.
        var pending = await _db.Quotes.SingleAsync(item => item.Id == quote.Id);
        (await _db.Users.SingleAsync(item => item.Id == pending.ApprovalApproverUserId)).IsActive = false;
        // InMemory issues no rowversion, and a withdrawal needs the one the sender saw.
        pending.RowVersion = BitConverter.GetBytes(1L);
        await _db.SaveChangesAsync();

        await _sut.WithdrawApprovalAsync(quote.Id, new() { RowVersion = Convert.ToBase64String(pending.RowVersion) },
            user.Id, canManage: true, canSeeAll: true);

        Assert.Equal(QuoteStatus.Draft, (await _db.Quotes.AsNoTracking().SingleAsync(item => item.Id == quote.Id)).Status);
        _notifications.Verify(service => service.NotifyFromTemplateAsync(
            It.IsAny<int>(), "quote.returned", It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void WorkflowNote_KeepsItsTwoThousandCharacterLimit() =>
        Assert.Equal(2000, typeof(QuoteWorkflowRequest).GetProperty(nameof(QuoteWorkflowRequest.Note))!
            .GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.StringLengthAttribute), false)
            .Cast<System.ComponentModel.DataAnnotations.StringLengthAttribute>().Single().MaximumLength);

    [Fact]
    public async Task FullHappyPath_DraftToUnsuccessful()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();

        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        await _sut.ApproveAsync(quote.Id, new(), user.Id + 1, canApprove: true);
        var preview = await _sut.GetEmailPreviewAsync(quote.Id, user.Id, canSeeAll: true, canEdit: true);
        Assert.NotNull(preview);
        Assert.Contains("Tổng giá trị:", preview!.Body);
        Assert.Equal($"{quote.Code}.xlsx", preview.AttachmentFileName);
        Assert.Equal(QuoteSpreadsheetService.ContentType, preview.AttachmentContentType);
        var rowVersion = (await _sut.GetAsync(quote.Id, user.Id, true))!.RowVersion;
        await _sut.SendToCustomerAsync(quote.Id, new SendQuoteEmailRequest
        {
            RowVersion = rowVersion,
            ToEmail = "khachhang@example.com",
            Subject = preview.Subject,
            Body = preview.Body,
        }, user.Id, canSend: true, canSeeAll: true, canEdit: true);
        var final = await _sut.MarkCustomerRejectedAsync(quote.Id, new() { Note = "Customer chose another supplier." }, user.Id, true, true);

        Assert.NotNull(final);
        Assert.Equal("Rejected", final!.Status);
        _email.Verify(email => email.SendEmailWithAttachmentAsync(
            "khachhang@example.com",
            preview.Subject,
            It.Is<string>(body => body.Contains("1,080,000,000") && !body.Contains("<script")),
            It.Is<EmailAttachment>(attachment => attachment.FileName == $"{quote.Code}.xlsx" &&
                attachment.ContentType == QuoteSpreadsheetService.ContentType &&
                System.Text.Encoding.UTF8.GetString(attachment.Content) == "xlsx-content"),
            It.IsAny<CancellationToken>()), Times.Once);
        Assert.NotNull(final.ClosedAt);
        // Approval log has at least 5 entries: create + submit + approve + send + customer-reject.
        Assert.True(final.ApprovalLogs.Count >= 5);
    }

    [Fact]
    public async Task SendToCustomer_RequiresApprovedCommercialFinanceReview()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        _db.DepartmentWorkPackages.RemoveRange(_db.DepartmentWorkPackages.Where(item => item.SourceQuoteId == quote.Id));
        await _db.SaveChangesAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        await _sut.ApproveAsync(quote.Id, new(), user.Id + 1, true);
        var preview = (await _sut.GetEmailPreviewAsync(quote.Id, user.Id, true, true))!;
        var rowVersion = (await _sut.GetAsync(quote.Id, user.Id, true))!.RowVersion;

        var error = await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.SendToCustomerAsync(
            quote.Id,
            new SendQuoteEmailRequest { RowVersion = rowVersion, ToEmail = "khach@example.com", Subject = preview.Subject, Body = preview.Body },
            user.Id, true, true, true));

        Assert.Contains("Tài chính", error.Message);
        Assert.Equal(QuoteStatus.Approved, (await _db.Quotes.SingleAsync(item => item.Id == quote.Id)).Status);
    }

    [Fact]
    public async Task EmailPreview_LongBoq_ListsFirstLinesAndStaysSendable()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        await _sut.ApproveAsync(quote.Id, new(), user.Id + 1, true);
        var tracked = await _db.Quotes.SingleAsync(q => q.Id == quote.Id);
        tracked.Method = QuoteMethod.Boq;
        _db.QuoteItems.AddRange(Enumerable.Range(1, 60).Select(index => new QuoteItem
        {
            QuoteId = quote.Id,
            // 500-char names full of letters HTML-encoding expands (à → &#224;).
            Name = $"Hạng mục thi công số {index:00} " + new string('à', 470),
            Unit = "m2",
            Quantity = 125.5m,
            UnitPrice = index == 2 ? 0m : 1_250_000m,
            Amount = index == 2 ? 0m : 156_875_000m,
            PriceMissing = index == 2,
            SortOrder = index,
        }));
        await _db.SaveChangesAsync();

        var preview = (await _sut.GetEmailPreviewAsync(quote.Id, user.Id, true, true))!;

        Assert.Contains("số 05", preview.Body);
        Assert.DoesNotContain("số 06", preview.Body);
        Assert.Contains($"… và 55 hạng mục khác. Chi tiết đầy đủ 60 hạng mục trong file {quote.Code}.xlsx",
            System.Net.WebUtility.HtmlDecode(preview.Body));
        Assert.Contains("125.50 m2, chưa có đơn giá", System.Net.WebUtility.HtmlDecode(preview.Body));
        Assert.True(preview.Body.Length <= 8000, $"Body is {preview.Body.Length} characters.");
        var rowVersion = (await _sut.GetAsync(quote.Id, user.Id, true))!.RowVersion;
        await _sut.SendToCustomerAsync(quote.Id, new SendQuoteEmailRequest
        {
            RowVersion = rowVersion,
            ToEmail = "khach@example.com",
            Subject = preview.Subject,
            Body = preview.Body,
        }, user.Id, canSend: true, canSeeAll: true, canEdit: true);
        Assert.Equal(QuoteStatus.SentToCustomer, (await _db.Quotes.SingleAsync(q => q.Id == quote.Id)).Status);
    }

    [Fact]
    public async Task SendToCustomer_OfAnArchivedQuote_SendsNothing()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        await _sut.ApproveAsync(quote.Id, new(), user.Id + 1, true);
        var preview = (await _sut.GetEmailPreviewAsync(quote.Id, user.Id, true, true))!;
        (await _db.Quotes.SingleAsync(q => q.Id == quote.Id)).ArchivedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        var rowVersion = (await _sut.GetAsync(quote.Id, user.Id, true))!.RowVersion;
        _email.Invocations.Clear();

        var refused = await Assert.ThrowsAsync<RecordArchiveException>(() => _sut.SendToCustomerAsync(quote.Id,
            new SendQuoteEmailRequest
            {
                RowVersion = rowVersion,
                ToEmail = "khach@example.com",
                Subject = preview.Subject,
                Body = preview.Body,
            }, user.Id, canSend: true, canSeeAll: true, canEdit: true));

        Assert.Equal(RecordArchiving.ArchivedCode, refused.Code);
        Assert.Empty(_email.Invocations);
    }

    [Theory]
    [InlineData(0, QuoteStatus.SentToCustomer)]
    [InlineData(-1, QuoteStatus.Approved)]
    public async Task SendToCustomer_IsAllowedThroughTheWholeValidityDay(int daysFromToday, QuoteStatus expected)
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        await _sut.ApproveAsync(quote.Id, new(), user.Id + 1, true);
        var preview = (await _sut.GetEmailPreviewAsync(quote.Id, user.Id, true, true))!;
        var rowVersion = (await _sut.GetAsync(quote.Id, user.Id, true))!.RowVersion;
        // Midnight of the day: the earliest stored clock time the whole-day rule must still accept.
        (await _db.Quotes.SingleAsync(item => item.Id == quote.Id)).ValidUntil =
            DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).AddDays(daysFromToday);
        await _db.SaveChangesAsync();
        var request = new SendQuoteEmailRequest
        {
            RowVersion = rowVersion,
            ToEmail = "khach@example.com",
            Subject = preview.Subject,
            Body = preview.Body,
        };

        var error = await Record.ExceptionAsync(() => _sut.SendToCustomerAsync(quote.Id, request, user.Id, true, true, true));

        Assert.Equal(expected == QuoteStatus.Approved, error is QuoteOperationException);
        Assert.Equal(expected, (await _db.Quotes.SingleAsync(item => item.Id == quote.Id)).Status);
    }

    [Fact]
    public async Task EmailPreview_UsesSavedQuoteTemplateAndActualQuoteValues()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        _db.SiteSettings.Add(new SiteSettings
        {
            SiteName = "NICON",
            QuoteEmailSubjectTemplate = "NICON {{quoteCode}} cho {{customerName}}",
            QuoteEmailBodyTemplate = "<div>Kính gửi {{customerName}}<p>{{quoteLines}}</p><strong>Tổng cộng {{grandTotal}} VND</strong></div>",
        });
        await _db.SaveChangesAsync();

        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        await _sut.ApproveAsync(quote.Id, new(), user.Id + 1, true);

        var preview = await _sut.GetEmailPreviewAsync(quote.Id, user.Id, true, false);

        Assert.NotNull(preview);
        Assert.Contains(quote.Code, preview!.Subject);
        Assert.DoesNotContain("{{", preview.Subject);
        Assert.Contains("1,080,000,000", preview.Body);
        Assert.Contains("Tổng cộng", preview.Body);
        Assert.DoesNotContain("{{", preview.Body);
        var rowVersion = (await _sut.GetAsync(quote.Id, user.Id, true))!.RowVersion;
        await _sut.SendToCustomerAsync(quote.Id, new SendQuoteEmailRequest
        {
            RowVersion = rowVersion,
            ToEmail = "khachhang@example.com",
            Subject = preview.Subject,
            Body = preview.Body,
        }, user.Id, true, true, false);
        _email.Verify(email => email.SendEmailWithAttachmentAsync(
            "khachhang@example.com",
            preview.Subject,
            It.Is<string>(body => body.Contains("Tổng cộng") && body.Contains("1,080,000,000")),
            It.Is<EmailAttachment>(attachment => attachment.FileName == $"{quote.Code}.xlsx"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SendToCustomer_RejectsInvalidEmailAndUnauthorizedEdits()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        await _sut.ApproveAsync(quote.Id, new(), user.Id + 1, true);
        var preview = (await _sut.GetEmailPreviewAsync(quote.Id, user.Id, true, false))!;
        var rowVersion = (await _sut.GetAsync(quote.Id, user.Id, true))!.RowVersion;
        Assert.False(preview.CanEdit);
        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.SendToCustomerAsync(
            quote.Id, new SendQuoteEmailRequest { RowVersion = rowVersion, ToEmail = "bad@domain", Subject = preview.Subject, Body = preview.Body },
            user.Id, true, true, false));
        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.SendToCustomerAsync(
            quote.Id, new SendQuoteEmailRequest { RowVersion = rowVersion, ToEmail = "khach@example.com", Subject = "Changed", Body = preview.Body },
            user.Id, true, true, false));
        Assert.Equal(QuoteStatus.Approved, (await _db.Quotes.SingleAsync(q => q.Id == quote.Id)).Status);
        _email.Verify(email => email.SendEmailWithAttachmentAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<EmailAttachment>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendToCustomer_RejectsUnsafeEditedHtmlWithoutSendingOrTransitioning()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        await _sut.ApproveAsync(quote.Id, new(), user.Id + 1, true);
        var preview = (await _sut.GetEmailPreviewAsync(quote.Id, user.Id, true, true))!;
        var rowVersion = (await _sut.GetAsync(quote.Id, user.Id, true))!.RowVersion;

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.SendToCustomerAsync(
            quote.Id, new SendQuoteEmailRequest
            {
                RowVersion = rowVersion,
                ToEmail = "khach@example.com",
                Subject = preview.Subject,
                Body = "<div onclick=\"alert(1)\">Unsafe</div>",
            }, user.Id, true, true, true));

        Assert.Equal(QuoteStatus.Approved, (await _db.Quotes.SingleAsync(q => q.Id == quote.Id)).Status);
        _email.Verify(email => email.SendEmailWithAttachmentAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<EmailAttachment>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendToCustomer_EmailFailure_DoesNotMarkQuoteAsSent()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        await _sut.ApproveAsync(quote.Id, new(), user.Id + 1, true);
        var preview = (await _sut.GetEmailPreviewAsync(quote.Id, user.Id, true, true))!;
        var rowVersion = (await _sut.GetAsync(quote.Id, user.Id, true))!.RowVersion;
        _email.Setup(email => email.SendEmailWithAttachmentAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<EmailAttachment>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("SMTP unavailable"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.SendToCustomerAsync(
            quote.Id, new SendQuoteEmailRequest { RowVersion = rowVersion, ToEmail = "khach@example.com", Subject = preview.Subject, Body = preview.Body },
            user.Id, true, true, true));
        Assert.Equal(QuoteStatus.Approved, (await _db.Quotes.SingleAsync(q => q.Id == quote.Id)).Status);
    }

    // ---------------- Versioning ----------------

    [Fact]
    public async Task UpdateAsync_AfterApproved_BumpsVersionAndSnapshotsPrevious()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        await _sut.SubmitAsync(quote.Id, new(), user.Id, true, true);
        await _sut.ApproveAsync(quote.Id, new(), user.Id + 1, canApprove: true);

        var updated = await _sut.UpdateAsync(quote.Id, new UpdateQuoteRequest
        {
            AreaSqm = 200m,
            UnitPricePerSqm = 10_000_000m,
            DiscountPercent = 0m,
            VatPercent = 8m,
        }, user.Id, canManage: true, canSeeAll: true);

        Assert.NotNull(updated);
        Assert.Equal(2, updated!.Version);
        Assert.Equal("Draft", updated.Status);

        var versions = await _sut.GetVersionsAsync(quote.Id, user.Id, canSeeAll: true);
        Assert.NotNull(versions);
        Assert.Equal(2, versions!.Versions.Count);
        Assert.True(versions.Versions.Single(v => v.Version == 1).IsCurrent == false);
        Assert.True(versions.Versions.Single(v => v.Version == 2).IsCurrent);
    }

    [Theory]
    [InlineData(QuoteStatus.Approved)]
    [InlineData(QuoteStatus.SentToCustomer)]
    [InlineData(QuoteStatus.Expired)]
    public async Task UpdateAsync_AfterApproval_LogsActualSourceStatus(QuoteStatus sourceStatus)
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        quote.Status = sourceStatus;
        await _db.SaveChangesAsync();

        await _sut.UpdateAsync(quote.Id, new UpdateQuoteRequest
        {
            AreaSqm = 120m,
            UnitPricePerSqm = 10_000_000m,
            DiscountPercent = 0m,
            VatPercent = 8m,
        }, user.Id, canManage: true, canSeeAll: true);

        var log = await _db.QuoteApprovalLogs
            .SingleAsync(entry => entry.Action == QuoteWorkflowAction.NewVersion);
        Assert.Equal(sourceStatus, log.FromStatus);
        Assert.Equal(QuoteStatus.Draft, log.ToStatus);
    }

    // ---------------- Ownership scoping ----------------

    [Fact]
    public async Task GetAsync_Sales_CannotSeeOtherSalesQuote()
    {
        var (owner, quote) = await SeedApprovedReadyQuoteAsync();
        var stranger = await SeedUserAsync();

        var mine = await _sut.GetAsync(quote.Id, owner.Id, canSeeAll: false);
        var theirs = await _sut.GetAsync(quote.Id, stranger.Id, canSeeAll: false);

        Assert.NotNull(mine);
        Assert.Null(theirs);
    }

    [Theory]
    [InlineData(ContractStatus.Draft, true)]
    [InlineData(ContractStatus.Signed, true)]
    [InlineData(ContractStatus.Cancelled, false)]
    public async Task GetAsync_ReportsTheContractAlreadyRaisedFromTheQuote(ContractStatus status, bool expected)
    {
        var (owner, quote) = await SeedApprovedReadyQuoteAsync();
        _db.Contracts.Add(new Contract
        {
            ContractNumber = "HD-2026-0900",
            CustomerId = (await _db.Opportunities.FindAsync(quote.OpportunityId))!.CustomerId,
            QuoteId = quote.Id,
            Status = status,
            Type = ContractType.Design,
        });
        await _db.SaveChangesAsync();

        var response = await _sut.GetAsync(quote.Id, owner.Id, canSeeAll: false);

        Assert.Equal(expected ? "HD-2026-0900" : null, response!.ContractNumber);
        Assert.Equal(expected, response.ContractId.HasValue);
    }

    [Fact]
    public async Task GetAsync_ReportsFinanceReviewApprovedForCurrentQuoteVersionOnly()
    {
        var (owner, quote) = await SeedApprovedReadyQuoteAsync();
        var seededPackages = await _db.DepartmentWorkPackages
            .Where(p => p.SourceQuoteId == quote.Id)
            .ToListAsync();
        _db.DepartmentWorkPackages.RemoveRange(seededPackages);
        quote.Status = QuoteStatus.Approved;
        await _db.SaveChangesAsync();

        var before = await _sut.GetAsync(quote.Id, owner.Id, canSeeAll: false);
        Assert.False(before!.FinanceReviewApproved);

        await SeedApprovedFinanceReviewAsync(quote, owner.Id);
        var current = await _sut.GetAsync(quote.Id, owner.Id, canSeeAll: false);
        Assert.True(current!.FinanceReviewApproved);

        quote.Version += 1;
        await _db.SaveChangesAsync();
        var stale = await _sut.GetAsync(quote.Id, owner.Id, canSeeAll: false);
        Assert.False(stale!.FinanceReviewApproved);
    }

    [Theory]
    [InlineData(QuoteStatus.Draft)]
    [InlineData(QuoteStatus.PendingApproval)]
    [InlineData(QuoteStatus.Approved)]
    [InlineData(QuoteStatus.SentToCustomer)]
    [InlineData(QuoteStatus.CustomerApproved)]
    [InlineData(QuoteStatus.Rejected)]
    [InlineData(QuoteStatus.Expired)]
    [InlineData(QuoteStatus.Cancelled)]
    public async Task DeleteAsync_AnyStatus_RemovesAggregateAndPreservesPrincipals(QuoteStatus status)
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        quote.Status = status;
        _db.QuoteItems.Add(new QuoteItem
        {
            QuoteId = quote.Id,
            Name = "Owned item",
            Unit = "item",
            Quantity = 1,
            UnitPrice = 1,
            Amount = 1,
        });
        _db.QuoteVersionSnapshots.Add(new QuoteVersionSnapshot
        {
            QuoteId = quote.Id,
            VersionNumber = 1,
        });
        await _db.SaveChangesAsync();
        var opportunityId = quote.OpportunityId;
        var opportunity = (await _db.Opportunities.FindAsync(opportunityId))!;
        opportunity.WonQuoteId = quote.Id;
        quote.RowVersion = BitConverter.GetBytes(100L + (int)status);
        await _db.SaveChangesAsync();
        var customerId = opportunity.CustomerId;
        var materialRevisionId = quote.MaterialRateRevisionId;
        await ArchiveAsync(quote);
        var plan = (await _hardDeletePlans.ForQuoteAsync(quote.Id))!;

        var result = await _sut.DeleteAsync(quote.Id, new ConfirmDeletionRequest
        {
            PlanToken = plan.Impact.PlanToken,
            Confirmation = quote.Code,
            RowVersion = Convert.ToBase64String(quote.RowVersion),
        }, user.Id, canPurge: true, canSeeAll: true);

        Assert.True(result!.IsComplete);
        Assert.Empty(_db.Quotes);
        Assert.Empty(_db.QuoteItems);
        Assert.Empty(_db.QuoteApprovalLogs);
        Assert.Empty(_db.QuoteVersionSnapshots);
        Assert.True(await _db.Opportunities.AnyAsync(o => o.Id == opportunityId));
        Assert.Null((await _db.Opportunities.FindAsync(opportunityId))!.WonQuoteId);
        Assert.True(await _db.Customers.AnyAsync(c => c.Id == customerId));
        Assert.True(await _db.Users.AnyAsync(u => u.Id == user.Id));
        if (materialRevisionId.HasValue)
            Assert.True(await _db.MaterialRateRevisions.AnyAsync(item => item.Id == materialRevisionId));
    }

    /// <summary>Permanent deletion starts from an archived record.</summary>
    private async Task ArchiveAsync(Quote quote)
    {
        quote.ArchivedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task DeleteAsync_MissingId_ReturnsNull()
    {
        var user = await SeedUserAsync();
        Assert.Null(await _sut.DeleteAsync(99999, new ConfirmDeletionRequest(),
            user.Id, canPurge: true, canSeeAll: true));
    }

    [Fact]
    public async Task DeleteAsync_OtherOwnersQuote_ReturnsNull()
    {
        var (_, quote) = await SeedApprovedReadyQuoteAsync();
        var stranger = await SeedUserAsync();

        Assert.Null(await _sut.DeleteAsync(quote.Id, new ConfirmDeletionRequest(),
            stranger.Id, canPurge: true, canSeeAll: false));
        Assert.Single(_db.Quotes);
    }

    [Fact]
    public async Task ForQuoteAsync_GraphChangeChangesTokenAndCountsOwnedAndInboundRows()
    {
        var (_, quote) = await SeedApprovedReadyQuoteAsync();
        quote.RowVersion = BitConverter.GetBytes(123L);
        _db.QuoteDocuments.Add(new QuoteDocument
        {
            QuoteId = quote.Id,
            FilePath = $"/files/quotes/{quote.Id}/proposal.pdf",
            OriginalFileName = "proposal.pdf",
        });
        await _db.SaveChangesAsync();

        var before = (await _hardDeletePlans.ForQuoteAsync(quote.Id))!;
        _db.QuoteItems.Add(new QuoteItem
        {
            QuoteId = quote.Id,
            Name = "Changed graph",
            Unit = "item",
            Quantity = 1,
            UnitPrice = 1,
            Amount = 1,
        });
        await _db.SaveChangesAsync();
        var after = (await _hardDeletePlans.ForQuoteAsync(quote.Id))!;

        Assert.True(before.Impact.CanDelete);
        Assert.NotEqual(before.Impact.PlanToken, after.Impact.PlanToken);
        Assert.Equal(before.Impact.TotalAffected + 1, after.Impact.TotalAffected);
        Assert.Contains(before.Items, item => item.Kind == HardDeleteItemKind.LocalFile &&
            item.ActionIdentifier == $"/files/quotes/{quote.Id}/proposal.pdf");
    }

    [Fact]
    public async Task ForQuoteAsync_ImpactLinksToQuoteOpportunityAndContractDetails()
    {
        var (_, quote) = await SeedApprovedReadyQuoteAsync();
        var opportunity = (await _db.Opportunities.FindAsync(quote.OpportunityId))!;
        opportunity.WonQuoteId = quote.Id;
        _db.QuoteItems.Add(new QuoteItem
        {
            QuoteId = quote.Id,
            Name = "Linked item",
            Unit = "item",
            Quantity = 1,
            UnitPrice = 1,
            Amount = 1,
        });
        var contract = new Contract
        {
            ContractNumber = "HD-QUOTE-LINKS",
            CustomerId = opportunity.CustomerId,
            OpportunityId = opportunity.Id,
            QuoteId = quote.Id,
        };
        _db.Contracts.Add(contract);
        await _db.SaveChangesAsync();

        var plan = (await _hardDeletePlans.ForQuoteAsync(quote.Id))!;

        var ownedItem = Assert.Single(plan.Impact.Items, item => item.Key == "quote.items");
        Assert.Equal($"/admin/quotes/{quote.Id}", ownedItem.ResolutionUrl);
        Assert.Contains(ownedItem.ResolutionLinks, link =>
            link.Label == quote.Code && link.Url == $"/admin/quotes/{quote.Id}");
        var opportunityItem = Assert.Single(plan.Impact.Items, item => item.Key == "quote.winningOpportunities");
        Assert.Equal(DeletionImpactActions.Unlink, opportunityItem.Action);
        Assert.Contains(opportunityItem.ResolutionLinks, link =>
            link.Label == opportunity.Name && link.Url == $"/admin/opportunities/{opportunity.Id}");
        var contractItem = Assert.Single(plan.Impact.Items, item => item.Key == "quote.contracts");
        Assert.Equal(DeletionImpactActions.Block, contractItem.Action);
        Assert.Contains(contractItem.ResolutionLinks, link =>
            link.Label == contract.ContractNumber && link.Url == $"/admin/contracts/{contract.Id}");
    }

    [Theory]
    [InlineData(" /files/quotes/1/invalid.pdf")]
    [InlineData("/files/contracts/outside.pdf")]
    public async Task DeleteAsync_InvalidOrOutsideFilePathBlocksWithoutOperation(string filePath)
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        quote.RowVersion = BitConverter.GetBytes(124L);
        _db.QuoteDocuments.Add(new QuoteDocument
        {
            QuoteId = quote.Id,
            FilePath = filePath,
            OriginalFileName = "unsafe.pdf",
        });
        await _db.SaveChangesAsync();
        await ArchiveAsync(quote);
        var plan = (await _hardDeletePlans.ForQuoteAsync(quote.Id))!;

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.DeleteAsync(quote.Id,
            new ConfirmDeletionRequest
            {
                PlanToken = plan.Impact.PlanToken,
                Confirmation = quote.Code,
                RowVersion = Convert.ToBase64String(quote.RowVersion),
            }, user.Id, canPurge: true, canSeeAll: true));

        Assert.False(plan.Impact.CanDelete);
        Assert.Empty(_db.HardDeleteOperations);
        Assert.True(await _db.Quotes.AnyAsync(item => item.Id == quote.Id));
    }

    [Fact]
    public async Task DeleteAsync_DuplicatePathBlocksWithoutOperation()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        quote.RowVersion = BitConverter.GetBytes(125L);
        var path = $"/files/quotes/{quote.Id}/duplicate.pdf";
        _db.QuoteDocuments.AddRange(
            new QuoteDocument { QuoteId = quote.Id, FilePath = path, OriginalFileName = "a.pdf" },
            new QuoteDocument { QuoteId = quote.Id, FilePath = path, OriginalFileName = "b.pdf" });
        await _db.SaveChangesAsync();
        await ArchiveAsync(quote);
        var plan = (await _hardDeletePlans.ForQuoteAsync(quote.Id))!;

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.DeleteAsync(quote.Id,
            new ConfirmDeletionRequest
            {
                PlanToken = plan.Impact.PlanToken,
                Confirmation = quote.Code,
                RowVersion = Convert.ToBase64String(quote.RowVersion),
            }, user.Id, canPurge: true, canSeeAll: true));

        Assert.False(plan.Impact.CanDelete);
        Assert.Empty(_db.HardDeleteOperations);
        Assert.Equal(2, await _db.QuoteDocuments.CountAsync(item => item.QuoteId == quote.Id));
    }

    [Fact]
    public async Task DeleteAsync_RejectsWhitespaceConfirmationAndMissingOrStaleRowVersionWithoutOperation()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        quote.RowVersion = BitConverter.GetBytes(126L);
        await _db.SaveChangesAsync();
        await ArchiveAsync(quote);
        var plan = (await _hardDeletePlans.ForQuoteAsync(quote.Id))!;

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.DeleteAsync(quote.Id,
            new ConfirmDeletionRequest
            {
                PlanToken = plan.Impact.PlanToken,
                Confirmation = $" {quote.Code} ",
                RowVersion = Convert.ToBase64String(quote.RowVersion),
            }, user.Id, true, true));
        await Assert.ThrowsAsync<CrmConcurrencyTokenException>(() => _sut.DeleteAsync(quote.Id,
            new ConfirmDeletionRequest { PlanToken = plan.Impact.PlanToken, Confirmation = quote.Code },
            user.Id, true, true));
        await Assert.ThrowsAsync<CrmConcurrencyException>(() => _sut.DeleteAsync(quote.Id,
            new ConfirmDeletionRequest
            {
                PlanToken = plan.Impact.PlanToken,
                Confirmation = quote.Code,
                RowVersion = Convert.ToBase64String(BitConverter.GetBytes(999L)),
            }, user.Id, true, true));

        Assert.Empty(_db.HardDeleteOperations);
        Assert.True(await _db.Quotes.AnyAsync(item => item.Id == quote.Id));
    }

    [Fact]
    public async Task ForQuoteAsync_StableSyncedNiconSidecarCreatesOwnedDriveDefinition()
    {
        var (_, quote) = await SeedApprovedReadyQuoteAsync();
        quote.OperationalProjectId = 1;
        quote.RowVersion = BitConverter.GetBytes(127L);
        var document = new QuoteDocument
        {
            QuoteId = quote.Id,
            FilePath = $"/files/quotes/{quote.Id}/project.pdf",
            OriginalFileName = "project.pdf",
        };
        _db.QuoteDocuments.Add(document);
        await _db.SaveChangesAsync();
        var sidecar = new ProjectDocument
        {
            OperationalProjectId = 1,
            SourceModule = ProjectDocumentSourceModule.Crm,
            SourceType = ProjectDocumentSourceType.ExistingManagedFile,
            SourceEntityType = nameof(QuoteDocument),
            SourceSlot = "file",
            SourceRecordId = document.Id,
            LocalPath = document.FilePath,
            OriginalFileName = document.OriginalFileName,
            Sha256 = "hash",
            DesiredOperation = ProjectDocumentDesiredOperation.None,
            SyncStatus = ProjectDocumentSyncStatus.Synced,
            DriveFileId = "drive-file",
            DriveFolderId = "drive-folder",
            Generation = 7,
        };
        _db.ProjectDocuments.Add(sidecar);
        await _db.SaveChangesAsync();

        var plan = (await _hardDeletePlans.ForQuoteAsync(quote.Id))!;

        Assert.Contains(plan.Impact.Items, item =>
            item.Key == "quote.driveFiles" && item.Action == DeletionImpactActions.Delete && item.Count == 1);
        Assert.Contains(plan.Impact.Items, item =>
            item.Key == "quote.projectDocumentSidecars" && item.Action == DeletionImpactActions.Unlink && item.Count == 1);
        var drive = Assert.Single(plan.Items, item => item.Kind == HardDeleteItemKind.DriveFile);
        Assert.Equal("drive-file", drive.ActionIdentifier);
        Assert.Equal("drive-folder", drive.ExpectedParentId);
        Assert.Equal(3, drive.ExpectedAppProperties!.Count);
        Assert.Equal("unit-test", drive.ExpectedAppProperties["niconInstance"]);
        Assert.Equal($"project-document:{sidecar.Id}", drive.ExpectedAppProperties["niconReplicaKey"]);
        Assert.Equal("7", drive.ExpectedAppProperties["niconGeneration"]);
        Assert.Single(plan.Items, item => item.Kind == HardDeleteItemKind.LocalFile &&
            item.ActionIdentifier == document.FilePath);
    }

    [Theory]
    [InlineData("imported")]
    [InlineData("shared")]
    [InlineData("conflicted")]
    [InlineData("pending")]
    [InlineData("pending-operation")]
    [InlineData("failed")]
    [InlineData("mismatched-path")]
    [InlineData("missing-file-id")]
    [InlineData("missing-folder-id")]
    [InlineData("missing-generation")]
    [InlineData("active-claim")]
    [InlineData("expired-claim")]
    [InlineData("claim-expiry-only")]
    [InlineData("wrong-project")]
    [InlineData("wrong-source-slot")]
    [InlineData("conflict-link")]
    [InlineData("conflict-observation")]
    [InlineData("compound-identity-mismatch")]
    public async Task ForQuoteAsync_UnsafeProjectDocumentSidecarBlocks(string unsafeState)
    {
        var (_, quote) = await SeedApprovedReadyQuoteAsync();
        quote.OperationalProjectId = 1;
        var document = new QuoteDocument
        {
            QuoteId = quote.Id,
            FilePath = $"/files/quotes/{quote.Id}/{unsafeState}.pdf",
            OriginalFileName = $"{unsafeState}.pdf",
        };
        _db.QuoteDocuments.Add(document);
        await _db.SaveChangesAsync();
        var sidecar = CreateQuoteSidecar(document, $"drive-{unsafeState}");
        switch (unsafeState)
        {
            case "imported":
                sidecar.SourceType = ProjectDocumentSourceType.GoogleDriveImport;
                break;
            case "shared":
                sidecar.Origin = ProjectDocumentOrigin.GoogleDrive;
                break;
            case "conflicted":
                sidecar.ConflictState = ProjectDocumentConflictState.PendingConfirmation;
                break;
            case "pending":
                sidecar.SyncStatus = ProjectDocumentSyncStatus.Pending;
                break;
            case "pending-operation":
                sidecar.DesiredOperation = ProjectDocumentDesiredOperation.Upsert;
                break;
            case "failed":
                sidecar.SyncStatus = ProjectDocumentSyncStatus.Failed;
                break;
            case "mismatched-path":
                sidecar.LocalPath += ".other";
                break;
            case "missing-file-id":
                sidecar.DriveFileId = null;
                break;
            case "missing-folder-id":
                sidecar.DriveFolderId = null;
                break;
            case "missing-generation":
                sidecar.Generation = 0;
                break;
            case "active-claim":
                sidecar.ClaimToken = Guid.NewGuid();
                sidecar.ClaimExpiresAt = DateTime.UtcNow.AddMinutes(5);
                break;
            case "expired-claim":
                sidecar.ClaimToken = Guid.NewGuid();
                sidecar.ClaimExpiresAt = DateTime.UtcNow.AddMinutes(-5);
                break;
            case "claim-expiry-only":
                sidecar.ClaimExpiresAt = DateTime.UtcNow.AddMinutes(-5);
                break;
            case "wrong-project":
                sidecar.OperationalProjectId = 2;
                break;
            case "wrong-source-slot":
                sidecar.SourceSlot = "other";
                break;
            case "conflict-link":
                sidecar.ConflictWithDocumentId = 123;
                break;
            case "conflict-observation":
                sidecar.ConflictObservedDriveFileId = "observed-drive";
                sidecar.ConflictObservedDriveVersion = "observed-version";
                break;
            case "compound-identity-mismatch":
                sidecar.SourceModule = ProjectDocumentSourceModule.Design;
                sidecar.SourceSlot = "other";
                sidecar.LocalPath += ".other";
                break;
        }
        _db.ProjectDocuments.Add(sidecar);
        await _db.SaveChangesAsync();
        var plan = (await _hardDeletePlans.ForQuoteAsync(quote.Id))!;

        Assert.False(plan.Impact.CanDelete);
        Assert.Contains(plan.Impact.Items, item =>
            item.Key == "quote.projectDocumentSidecarBlockers" &&
            item.Action == DeletionImpactActions.Block && item.Count == 1);
        Assert.DoesNotContain(plan.Items, item => item.Kind == HardDeleteItemKind.DriveFile);
    }

    [Fact]
    public async Task ForQuoteAsync_TerminalDeletedSidecarWithoutDriveFileIsPreservedWithoutBlocker()
    {
        var (_, quote) = await SeedApprovedReadyQuoteAsync();
        quote.OperationalProjectId = 1;
        var document = new QuoteDocument
        {
            QuoteId = quote.Id,
            FilePath = $"/files/quotes/{quote.Id}/already-deleted.pdf",
            OriginalFileName = "already-deleted.pdf",
        };
        _db.QuoteDocuments.Add(document);
        await _db.SaveChangesAsync();
        var sidecar = CreateQuoteSidecar(document, null);
        sidecar.DesiredOperation = ProjectDocumentDesiredOperation.None;
        sidecar.SyncStatus = ProjectDocumentSyncStatus.Deleted;
        _db.ProjectDocuments.Add(sidecar);
        await _db.SaveChangesAsync();

        var plan = (await _hardDeletePlans.ForQuoteAsync(quote.Id))!;

        Assert.Contains(plan.Impact.Items, item =>
            item.Key == "quote.projectDocumentSidecars" && item.Action == DeletionImpactActions.Unlink);
        Assert.DoesNotContain(plan.Items, item => item.Kind == HardDeleteItemKind.DriveFile);
    }

    [Fact]
    public async Task ForQuoteAsync_DuplicateDriveIdsBlockAllAmbiguousSidecars()
    {
        var (_, quote) = await SeedApprovedReadyQuoteAsync();
        quote.OperationalProjectId = 1;
        var first = new QuoteDocument
        {
            QuoteId = quote.Id,
            FilePath = $"/files/quotes/{quote.Id}/first.pdf",
            OriginalFileName = "first.pdf",
        };
        var second = new QuoteDocument
        {
            QuoteId = quote.Id,
            FilePath = $"/files/quotes/{quote.Id}/second.pdf",
            OriginalFileName = "second.pdf",
        };
        _db.QuoteDocuments.AddRange(first, second);
        await _db.SaveChangesAsync();
        _db.ProjectDocuments.AddRange(
            CreateQuoteSidecar(first, "duplicate-drive"),
            CreateQuoteSidecar(second, "duplicate-drive"));
        await _db.SaveChangesAsync();

        var plan = (await _hardDeletePlans.ForQuoteAsync(quote.Id))!;

        Assert.Contains(plan.Impact.Items, item =>
            item.Key == "quote.projectDocumentSidecarBlockers" && item.Count == 2);
        Assert.DoesNotContain(plan.Items, item => item.Kind == HardDeleteItemKind.DriveFile);
    }

    [Fact]
    public async Task DeleteAsync_VerifiedDriveDeletionTerminalizesAndPreservesSidecar()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        quote.OperationalProjectId = 1;
        quote.RowVersion = BitConverter.GetBytes(129L);
        var document = new QuoteDocument
        {
            QuoteId = quote.Id,
            FilePath = $"/files/quotes/{quote.Id}/terminalize.pdf",
            OriginalFileName = "terminalize.pdf",
        };
        _db.QuoteDocuments.Add(document);
        await _db.SaveChangesAsync();
        var sidecar = CreateQuoteSidecar(document, "drive-terminalize");
        sidecar.DriveWebViewLink = "https://drive.test/file";
        sidecar.DriveVersion = "3";
        sidecar.DriveModifiedAt = DateTime.UtcNow.AddDays(-1);
        sidecar.SyncAttemptCount = 2;
        sidecar.SyncError = "old error";
        sidecar.NextSyncAttemptAt = DateTime.UtcNow.AddMinutes(1);
        sidecar.LastSyncAttemptAt = DateTime.UtcNow.AddMinutes(-1);
        _db.ProjectDocuments.Add(sidecar);
        await _db.SaveChangesAsync();
        await ArchiveAsync(quote);
        var plan = (await _hardDeletePlans.ForQuoteAsync(quote.Id))!;

        var result = await _sut.DeleteAsync(quote.Id, new ConfirmDeletionRequest
        {
            PlanToken = plan.Impact.PlanToken,
            Confirmation = quote.Code,
            RowVersion = Convert.ToBase64String(quote.RowVersion),
        }, user.Id, canPurge: true, canSeeAll: true);

        Assert.True(result!.IsComplete);
        var preserved = await _db.ProjectDocuments.SingleAsync(item => item.Id == sidecar.Id);
        Assert.Equal(ProjectDocumentDesiredOperation.None, preserved.DesiredOperation);
        Assert.Equal(ProjectDocumentSyncStatus.Deleted, preserved.SyncStatus);
        Assert.Null(preserved.DriveFileId);
        Assert.Null(preserved.DriveWebViewLink);
        Assert.Null(preserved.DriveVersion);
        Assert.Null(preserved.DriveModifiedAt);
        Assert.Equal(0, preserved.SyncAttemptCount);
        Assert.Null(preserved.SyncError);
        Assert.Null(preserved.NextSyncAttemptAt);
        Assert.Null(preserved.LastSyncAttemptAt);
        Assert.Null(preserved.ClaimToken);
        Assert.Null(preserved.ClaimExpiresAt);
        Assert.NotNull(preserved.DeletedAt);
        Assert.Equal(user.Id, preserved.DeletedByUserId);
        Assert.Equal(user.Id, preserved.UpdatedByUserId);
        Assert.False(await _db.Quotes.AnyAsync(item => item.Id == quote.Id));
        Assert.False(await _db.QuoteDocuments.AnyAsync(item => item.Id == document.Id));
        Assert.Single(_db.AuditLogs, auditLog =>
            auditLog.Action == "quote.delete" && auditLog.ResourceId == quote.Id.ToString());
    }

    [Fact]
    public async Task QuoteHandler_MissingRootBeforeFinalization_RequiresCurrentAuthorization()
    {
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(item => item.HasAsync(
                It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var handler = new QuoteHardDeleteHandler(_db, _hardDeletePlans, permissions.Object);
        var operationId = Guid.NewGuid();
        var context = new HardDeleteResourceContext(
            operationId, EntityTypes.Quote, "987654", "plan", "1", "delete-quote-aggregate", true);

        var exception = await Assert.ThrowsAsync<HardDeleteAuthorizationException>(
            () => handler.AuthorizeAsync(context));

        Assert.Equal("hard_delete_authorization_changed", exception.Code);
        Assert.DoesNotContain(_db.AuditLogs, auditLog =>
            auditLog.AuditId == operationId.ToString("N"));
    }

    [Fact]
    public async Task DeleteAsync_SeededQuoteCodeRecordsDeletionTombstone()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        quote.Code = "QT-SAMPLE-999";
        quote.RowVersion = BitConverter.GetBytes(128L);
        await _db.SaveChangesAsync();
        await ArchiveAsync(quote);
        var plan = (await _hardDeletePlans.ForQuoteAsync(quote.Id))!;

        var result = await _sut.DeleteAsync(quote.Id, new ConfirmDeletionRequest
        {
            PlanToken = plan.Impact.PlanToken,
            Confirmation = quote.Code,
            RowVersion = Convert.ToBase64String(quote.RowVersion),
        }, user.Id, canPurge: true, canSeeAll: true);

        Assert.True(result!.IsComplete);
        var tombstone = await _db.SeededRootDeletions.SingleAsync(item =>
            item.ResourceType == EntityTypes.Quote && item.ResourceKey == quote.Code);
        Assert.Equal(user.Id, tombstone.DeletedByUserId);
    }

    // =========================== Helpers ===========================

    private CreateQuoteRequest NewUnitCostRequest(int oppId) => new()
    {
        OpportunityId = oppId,
        Method = QuoteMethod.UnitCost,
        Type = ContractType.Construction,
        ExpectedCost = 0m,
        AreaSqm = 100m,
        UnitPricePerSqm = 10_000_000m,
        MaterialRateCatalogId = _rateCatalogId,
        PricingEffectiveDate = _pricingDate,
        VatPercent = 8m,
    };

    private static ProjectDocument CreateQuoteSidecar(QuoteDocument document, string? driveFileId) => new()
    {
        OperationalProjectId = 1,
        SourceModule = ProjectDocumentSourceModule.Crm,
        SourceType = ProjectDocumentSourceType.ExistingManagedFile,
        SourceEntityType = nameof(QuoteDocument),
        SourceSlot = "file",
        SourceRecordId = document.Id,
        LocalPath = document.FilePath,
        OriginalFileName = document.OriginalFileName,
        Sha256 = "hash",
        Origin = ProjectDocumentOrigin.Nicon,
        Generation = 1,
        DesiredOperation = ProjectDocumentDesiredOperation.None,
        SyncStatus = ProjectDocumentSyncStatus.Synced,
        DriveFileId = driveFileId,
        DriveFolderId = "drive-folder",
    };

    // ---------------- Dirty check on update ----------------

    [Fact]
    public async Task UpdateAsync_NoOp_KeepsVersionStatusLogsAndItemIds()
    {
        var (user, created) = await SeedApprovedBoqQuoteAsync();

        var itemIdsBefore = await _db.QuoteItems
            .Where(i => i.QuoteId == created.Id)
            .OrderBy(i => i.Id)
            .Select(i => i.Id)
            .ToListAsync();
        var logCountBefore = await _db.QuoteApprovalLogs.CountAsync(l => l.QuoteId == created.Id);

        // Send back exactly what is already stored.
        await _sut.UpdateAsync(created.Id, new UpdateQuoteRequest
        {
            DiscountPercent = created.DiscountPercent,
            VatPercent = created.VatPercent,
            ValidUntil = created.ValidUntil,
            Note = created.Note,
            ProjectBoqRevisionId = created.ProjectBoqRevisionId,
        }, user.Id, canManage: true, canSeeAll: true);

        var after = await _db.Quotes.SingleAsync(q => q.Id == created.Id);
        Assert.Equal(1, after.Version);
        Assert.Equal(QuoteStatus.Approved, after.Status);

        Assert.Equal(logCountBefore, await _db.QuoteApprovalLogs.CountAsync(l => l.QuoteId == created.Id));

        var itemIdsAfter = await _db.QuoteItems
            .Where(i => i.QuoteId == created.Id)
            .OrderBy(i => i.Id)
            .Select(i => i.Id)
            .ToListAsync();
        Assert.Equal(itemIdsBefore, itemIdsAfter);
    }

    [Fact]
    public async Task UpdateAsync_NoteOnly_LogsUpdateWithoutBumpingVersion()
    {
        var (user, created) = await SeedApprovedUnitCostQuoteAsync();

        await _sut.UpdateAsync(created.Id, new UpdateQuoteRequest
        {
            AreaSqm = created.AreaSqm,
            UnitPricePerSqm = created.UnitPricePerSqm,
            DiscountPercent = created.DiscountPercent,
            VatPercent = created.VatPercent,
            ValidUntil = created.ValidUntil,
            Note = "Ghi chú nội bộ mới",
        }, user.Id, canManage: true, canSeeAll: true);

        var after = await _db.Quotes.SingleAsync(q => q.Id == created.Id);
        Assert.Equal(1, after.Version);
        Assert.Equal(QuoteStatus.Approved, after.Status);

        var logs = await _db.QuoteApprovalLogs.Where(l => l.QuoteId == created.Id).ToListAsync();
        Assert.Contains(logs, l => l.Action == QuoteWorkflowAction.Update);
        Assert.DoesNotContain(logs, l => l.Action == QuoteWorkflowAction.NewVersion);
    }

    [Fact]
    public async Task UpdateAsync_DiscountChange_BumpsVersionAndReturnsToDraft()
    {
        var (user, created) = await SeedApprovedUnitCostQuoteAsync();

        await _sut.UpdateAsync(created.Id, new UpdateQuoteRequest
        {
            AreaSqm = created.AreaSqm,
            UnitPricePerSqm = created.UnitPricePerSqm,
            DiscountPercent = created.DiscountPercent + 5m,
            VatPercent = created.VatPercent,
            ValidUntil = created.ValidUntil,
            Note = created.Note,
        }, user.Id, canManage: true, canSeeAll: true);

        var after = await _db.Quotes.SingleAsync(q => q.Id == created.Id);
        Assert.Equal(2, after.Version);
        Assert.Equal(QuoteStatus.Draft, after.Status);

        var logs = await _db.QuoteApprovalLogs.Where(l => l.QuoteId == created.Id).ToListAsync();
        Assert.Contains(logs, l => l.Action == QuoteWorkflowAction.NewVersion);
    }

    [Fact]
    public async Task UpdateAsync_ApplyingANewerProjectBoq_BumpsVersionAndReplacesLines()
    {
        var (user, created) = await SeedApprovedBoqQuoteAsync();
        var projectId = (await _db.Quotes.SingleAsync(q => q.Id == created.Id)).OperationalProjectId!.Value;
        var newer = await SeedApprovedProjectBoqAsync(projectId, user.Id,
            ("Bê tông", "m3", 10m, 1_500_000m), ("Thép", "kg", 500m, 20_000m), ("Gạch", "viên", 2000m, 3_000m));

        var updated = await _sut.UpdateAsync(created.Id, new UpdateQuoteRequest
        {
            DiscountPercent = created.DiscountPercent,
            VatPercent = created.VatPercent,
            ValidUntil = created.ValidUntil,
            Note = created.Note,
            ProjectBoqRevisionId = newer.Id,
        }, user.Id, canManage: true, canSeeAll: true);

        var after = await _db.Quotes.SingleAsync(q => q.Id == created.Id);
        Assert.Equal(2, after.Version);
        Assert.Equal(newer.Id, after.ProjectBoqRevisionId);
        Assert.Equal(3, await _db.QuoteItems.CountAsync(i => i.QuoteId == created.Id));
        Assert.Equal(31_000_000m, updated!.Subtotal);
        var snapshot = await _db.QuoteVersionSnapshots.SingleAsync(item => item.QuoteId == created.Id);
        Assert.Equal(created.ProjectBoqRevisionId, snapshot.ProjectBoqRevisionId);
    }

    [Fact]
    public async Task ListAsync_CountsEveryStatusUnderTheOtherFilters()
    {
        var (owner, opp) = await SeedOpportunityAsync();
        Quote Row(string code, QuoteStatus status) => new()
        {
            Code = code,
            CustomerId = opp.CustomerId,
            OpportunityId = opp.Id,
            OwnerUserId = owner.Id,
            Status = status,
            ValidUntil = DateTime.UtcNow.AddDays(30),
        };
        _db.Quotes.AddRange(Row("Q-A1", QuoteStatus.Draft), Row("Q-A2", QuoteStatus.Approved), Row("Q-B1", QuoteStatus.Approved));
        await _db.SaveChangesAsync();

        var list = await _sut.ListAsync(owner.Id, canSeeAll: true, status: QuoteStatus.Draft, search: "Q-A");

        Assert.Equal(1, list.Total);
        Assert.Equal(1, list.StatusCounts["Draft"]);
        Assert.Equal(1, list.StatusCounts["Approved"]);
    }

    private async Task<ApplicationUser> SeedUserAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var user = new ApplicationUser
        {
            PhoneNumber = suffix,
            PasswordHash = "hash",
            Role = UserRole.USER,
            IsActive = true,
            Email = $"user-{suffix}@nihome.test",
            FullName = $"User {suffix[..4]}",
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user;
    }

    private async Task<(ApplicationUser owner, Opportunity opp)> SeedOpportunityAsync(
        OpportunityStage stage = OpportunityStage.Proposal)
    {
        var user = await SeedUserAsync();
        // NICON N-05: the head of Cung ứng is DEPT_HEAD of the PROCUREMENT department.
        var managerRole = await _db.Roles.SingleOrDefaultAsync(role => role.Code == "DEPT_HEAD");
        if (managerRole is null)
        {
            managerRole = new Role { Code = "DEPT_HEAD", Name = "Trưởng bộ phận", IsActive = true, GrantsByDepartment = true };
            _db.Roles.Add(managerRole);
            await _db.SaveChangesAsync();
        }
        var procurement = await _db.RoleGroups.FirstOrDefaultAsync(group => group.Code == "PROCUREMENT");
        if (procurement is null)
        {
            procurement = new RoleGroup { Code = "PROCUREMENT", LabelKey = "rbac.group.procurement" };
            _db.RoleGroups.Add(procurement);
            await _db.SaveChangesAsync();
        }
        var manager = new ApplicationUser
        {
            PhoneNumber = Guid.NewGuid().ToString("N")[..12],
            PasswordHash = "hash",
            Role = UserRole.USER,
            RoleEntityId = managerRole.Id,
            DepartmentRoleGroupId = procurement.Id,
            IsActive = true,
            Email = $"procurement-manager-{Guid.NewGuid():N}@nihome.test",
            FullName = "Head of Procurement",
        };
        _db.Users.Add(manager);
        await _db.SaveChangesAsync();
        Assert.Equal(user.Id + 1, manager.Id);
        var cust = new Customer
        {
            Name = "Test KH " + Guid.NewGuid().ToString("N")[..6],
            Type = CustomerType.Individual,
            SourceCode = "marketing",
            OwnerUserId = user.Id,
            CreatedByUserId = user.Id,
        };
        _db.Customers.Add(cust);
        await _db.SaveChangesAsync();

        var project = new OperationalProject
        {
            Code = $"DB-2026-{Guid.NewGuid():N}"[..18],
            Name = "Dự án báo giá NICON",
            CustomerId = cust.Id,
            ProjectManagerUserId = user.Id,
        };
        _db.OperationalProjects.Add(project);
        await _db.SaveChangesAsync();

        var opp = new Opportunity
        {
            Name = "Opp " + Guid.NewGuid().ToString("N")[..6],
            CustomerId = cust.Id,
            OperationalProjectId = project.Id,
            OwnerUserId = user.Id,
            EstimatedValue = 1_000_000_000m,
            WinProbability = 30,
            Stage = stage,
            CreatedByUserId = user.Id,
            UpdatedByUserId = user.Id,
        };
        _db.Opportunities.Add(opp);
        await _db.SaveChangesAsync();
        return (user, opp);
    }

    private async Task<(MaterialRateCatalog Catalog, MaterialRateRevision Revision)> SeedApprovedRateRevisionAsync(
        MaterialRateCatalogType catalogType, string currency = "VND")
    {
        var catalog = new MaterialRateCatalog
        {
            CatalogType = catalogType,
            Code = $"{catalogType.ToString().ToUpperInvariant()}-{Guid.NewGuid():N}"[..30],
            Name = $"{catalogType} test catalog",
            Currency = currency,
            IsActive = true,
            CreatedByUserId = 1,
            UpdatedByUserId = 1,
        };
        var revision = new MaterialRateRevision
        {
            Catalog = catalog,
            Version = 1,
            Status = MaterialRateRevisionStatus.Approved,
            EffectiveFrom = new DateOnly(2026, 1, 1),
            EffectiveTo = new DateOnly(2026, 12, 31),
            CreatedByUserId = 1,
            UpdatedByUserId = 1,
            Lines =
            [
                new MaterialRateLine
                {
                    MaterialCode = "PACKAGE",
                    MaterialName = "Gói tiêu chuẩn",
                    Unit = "m2",
                    Quantity = catalogType == MaterialRateCatalogType.Boq ? 10m : 0m,
                    AmountPerSqm = catalogType == MaterialRateCatalogType.Boq ? 15_000_000m : 10_000_000m,
                },
            ],
        };
        _db.MaterialRateRevisions.Add(revision);
        await _db.SaveChangesAsync();
        return (catalog, revision);
    }

    /// <summary>Unit-cost quote pushed straight to Approved, the state where the
    /// version-bump bug lived.</summary>
    private async Task<(ApplicationUser owner, QuoteResponse quote)> SeedApprovedUnitCostQuoteAsync()
    {
        var (user, opp) = await SeedOpportunityAsync();
        var created = await _sut.CreateAsync(NewUnitCostRequest(opp.Id), user.Id, canManage: true);
        var tracked = await _db.Quotes.SingleAsync(q => q.Id == created.Id);
        tracked.Status = QuoteStatus.Approved;
        await _db.SaveChangesAsync();
        return (user, created);
    }

    [Fact]
    public async Task UpdateAsync_SameValidityDayWithAnotherTime_KeepsTheApproval()
    {
        var (user, quote) = await SeedApprovedUnitCostQuoteAsync();
        var sent = NewUnitCostRequest(1);

        var updated = await _sut.UpdateAsync(quote.Id, new UpdateQuoteRequest
        {
            RowVersion = quote.RowVersion,
            Method = sent.Method,
            Type = sent.Type,
            ExpectedCost = sent.ExpectedCost,
            AreaSqm = sent.AreaSqm,
            UnitPricePerSqm = quote.UnitPricePerSqm,
            MaterialRateCatalogId = sent.MaterialRateCatalogId,
            PricingEffectiveDate = sent.PricingEffectiveDate,
            VatPercent = sent.VatPercent,
            ValidUntil = quote.ValidUntil!.Value.Date.AddDays(1).AddSeconds(-1),
        }, user.Id, canManage: true, canSeeAll: true);

        Assert.Equal(QuoteStatus.Approved.ToString(), updated!.Status);
    }

    /// <summary>BOQ quote at Approved with two lines — two are needed so the
    /// reorder test has something to reorder.</summary>
    private async Task<(ApplicationUser owner, QuoteResponse quote)> SeedApprovedBoqQuoteAsync()
    {
        var (user, opp) = await SeedOpportunityAsync();
        var boq = await SeedApprovedProjectBoqAsync(opp.OperationalProjectId!.Value, user.Id,
            ("Bê tông", "m3", 10m, 1_500_000m), ("Thép", "kg", 500m, 20_000m));
        var created = await _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opp.Id,
            Method = QuoteMethod.Boq,
            Type = ContractType.Construction,
            ExpectedCost = 0m,
            ProjectBoqRevisionId = boq.Id,
            DiscountPercent = 0m,
            VatPercent = 8m,
        }, user.Id, canManage: true);

        var tracked = await _db.Quotes.SingleAsync(q => q.Id == created.Id);
        tracked.Status = QuoteStatus.Approved;
        await _db.SaveChangesAsync();
        return (user, created);
    }

    // An approved tender BOQ of the project; each call adds the next revision number.
    private async Task<ProjectBoqRevision> SeedApprovedProjectBoqAsync(
        int projectId, int userId, params (string Name, string Unit, decimal Quantity, decimal UnitPrice)[] lines)
    {
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = projectId,
            RevisionNumber = await _db.ProjectBoqRevisions.CountAsync(item => item.OperationalProjectId == projectId) + 1,
            Status = ProjectBoqRevisionStatus.TenderApproved,
            PreparedByUserId = userId,
            ApprovedByUserId = userId,
            ApprovedAt = DateTime.UtcNow,
            Lines = lines.Select((line, index) => new ProjectBoqLine
            {
                ItemCode = $"S01-R{index + 16:0000}",
                Description = line.Name,
                Unit = line.Unit,
                ApprovedQuantity = line.Quantity,
                BudgetUnitPrice = line.UnitPrice,
                Amount = decimal.Round(line.Quantity * line.UnitPrice, 4, MidpointRounding.AwayFromZero),
                SortOrder = index + 1,
            }).ToList(),
        };
        revision.CostTotal = revision.Lines.Sum(line => line.Amount);
        _db.ProjectBoqRevisions.Add(revision);
        await _db.SaveChangesAsync();
        return revision;
    }

    [Fact]
    public async Task Quote_is_valid_through_its_last_day_in_the_display_zone()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        // The default validity is a day, not an instant.
        Assert.Equal(TimeSpan.Zero, quote.ValidUntil!.Value.TimeOfDay);
        // UTC-12: the start of this zone's day is always behind the current UTC instant (issue #841).
        _db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = "Etc/GMT+12" });
        quote.ValidUntil = DisplaySettings.TodayIn(DisplaySettings.ResolveTimeZone("Etc/GMT+12"));
        await _db.SaveChangesAsync();

        var shown = await _sut.GetAsync(quote.Id, user.Id, canSeeAll: true);

        Assert.False(shown!.IsExpired);
        var listed = Assert.Single((await _sut.ListAsync(user.Id, canSeeAll: true)).Items);
        Assert.True(listed.IsExpiringSoon);

        quote.ValidUntil = quote.ValidUntil!.Value.AddDays(-1);
        await _db.SaveChangesAsync();

        listed = Assert.Single((await _sut.ListAsync(user.Id, canSeeAll: true)).Items);
        Assert.False(listed.IsExpiringSoon);
    }

    [Fact]
    public async Task ExtendValidity_MovesTheDateLaterAndRecordsBothDates()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        quote.Status = QuoteStatus.Approved;
        quote.ValidUntil = new DateTime(2099, 3, 31);
        await _db.SaveChangesAsync();

        await _sut.ExtendValidityAsync(
            quote.Id, new() { NewValidUntil = new DateTime(2099, 4, 30), Note = "Khách xin thêm" }, user.Id, canApprove: true);

        var log = _db.QuoteApprovalLogs.Single(item => item.Action == QuoteWorkflowAction.ExtendValidity);
        Assert.Equal("31/03/2099 → 30/04/2099: Khách xin thêm", log.Note);
    }

    [Fact]
    public async Task ExtendValidity_RefusesADateThatDoesNotMoveTheExpiryLater()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        quote.Status = QuoteStatus.SentToCustomer;
        quote.ValidUntil = new DateTime(2099, 3, 31);
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.ExtendValidityAsync(
            quote.Id, new() { NewValidUntil = new DateTime(2099, 3, 31) }, user.Id, canApprove: true));
    }

    [Fact]
    public async Task ExtendValidity_OfAnArchivedQuote_IsRefused()
    {
        var (user, quote) = await SeedApprovedReadyQuoteAsync();
        quote.Status = QuoteStatus.Approved;
        quote.ValidUntil = new DateTime(2099, 3, 31);
        await ArchiveAsync(quote);

        await Assert.ThrowsAsync<RecordArchiveException>(() => _sut.ExtendValidityAsync(
            quote.Id, new() { NewValidUntil = new DateTime(2099, 4, 30) }, user.Id, canApprove: true));
    }

    [Theory]
    [InlineData("{}", 8)]
    [InlineData("""{"VatPercent":null}""", 0)]
    [InlineData("""{"VatPercent":10}""", 10)]
    public async Task FileUpdate_TracksVatPresenceAndRecomputesAfterTax(string json, int expectedVat)
    {
        var (owner, quote) = await SeedApprovedReadyQuoteAsync();
        quote.Method = QuoteMethod.File;
        quote.OpportunityId = null;
        quote.ValidUntil = null;
        await _db.SaveChangesAsync();
        var request = System.Text.Json.JsonSerializer.Deserialize<UpdateQuoteRequest>(json)!;
        request.SubtotalBeforeTax = 100m;

        var saved = await _sut.UpdateAsync(quote.Id, request, owner.Id, true, false);

        Assert.NotNull(saved);
        Assert.Equal(expectedVat, saved.VatPercent);
        Assert.Equal(100m + expectedVat, saved.GrandTotal);
        Assert.Equal(0m, saved.DiscountPercent);
        Assert.Null(saved.ValidUntil);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"VatPercent":null}""")]
    public async Task LegacyUnitCostCreate_DefaultsToEightPercent(string json)
    {
        var (owner, opportunity) = await SeedOpportunityAsync();
        var vat = System.Text.Json.JsonSerializer.Deserialize<CreateQuoteRequest>(json)!.VatPercent;
        var request = NewUnitCostRequest(opportunity.Id);
        request.VatPercent = vat;

        var created = await _sut.CreateAsync(request, owner.Id, canManage: true);

        Assert.Equal(8m, created.VatPercent);
    }

    [Fact]
    public async Task FileUpdate_OnApprovedQuoteOpensDraftAndRejectsLinkChanges()
    {
        var (owner, quote) = await SeedApprovedReadyQuoteAsync();
        quote.Method = QuoteMethod.File;
        quote.Status = QuoteStatus.Approved;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<QuoteOperationException>(() =>
            _sut.UpdateAsync(quote.Id, new() { OpportunityId = null }, owner.Id, true, false));
        Assert.Equal("QUOTE_FILE_LINK_FIELDS_IMMUTABLE", error.Code);
        Assert.Equal(QuoteStatus.Approved, quote.Status);
        var saved = await _sut.UpdateAsync(quote.Id, new() { SubtotalBeforeTax = 200m }, owner.Id, true, false);
        Assert.Equal("Draft", saved!.Status);
        Assert.Equal(2, saved.Version);
        Assert.Single(_db.QuoteVersionSnapshots);
    }

    [Fact]
    public async Task FileSubmit_RequiresMainAndCapturesAllDocuments()
    {
        var (owner, quote) = await SeedApprovedReadyQuoteAsync();
        quote.Method = QuoteMethod.File;
        quote.OpportunityId = null;
        var attachment = new QuoteDocument { QuoteId = quote.Id, OriginalFileName = "appendix.pdf" };
        _db.Add(attachment);
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<QuoteOperationException>(() =>
            _sut.SubmitAsync(quote.Id, new(), owner.Id, true, false));
        Assert.Equal("QUOTE_FILE_MAIN_REQUIRED", error.Code);
        var main = new QuoteDocument { QuoteId = quote.Id, IsMain = true, OriginalFileName = "price.pdf" };
        _db.Add(main);
        await _db.SaveChangesAsync();

        var submitted = await _sut.SubmitAsync(quote.Id, new(), owner.Id, true, false);
        var submitLog = Assert.Single(submitted!.ApprovalLogs.Where(log => log.Action == "Submit"));
        Assert.Equal(main.Id, submitLog.Evidence!.MainDocumentId);
        Assert.Equal(attachment.Id, Assert.Single(submitLog.Evidence.AttachmentDocumentIds));
        Assert.Equal(quote.GrandTotal, submitLog.Evidence.GrandTotal);
        Assert.Equal(owner.Id, submitLog.Evidence.SubmittedByUserId);

        quote.Status = QuoteStatus.Approved;
        await _db.SaveChangesAsync();
        await _sut.UpdateAsync(quote.Id, new() { SubtotalBeforeTax = quote.Subtotal + 1m }, owner.Id, true, false);

        var repriced = await Assert.ThrowsAsync<QuoteOperationException>(() =>
            _sut.SubmitAsync(quote.Id, new(), owner.Id, true, false));
        Assert.Equal("QUOTE_FILE_MAIN_UPDATE_REQUIRED", repriced.Code);
    }

    [Fact]
    public async Task ApprovalLog_DecisionJoinsPrecedingSubmitEvenAtSameTimeAndVersion()
    {
        var (owner, quote) = await SeedApprovedReadyQuoteAsync();
        var at = DateTime.UtcNow;
        foreach (var action in new[] { QuoteWorkflowAction.Submit, QuoteWorkflowAction.WithdrawApproval,
                     QuoteWorkflowAction.Submit, QuoteWorkflowAction.Approve })
            _db.QuoteApprovalLogs.Add(new QuoteApprovalLog { QuoteId = quote.Id, Action = action, CreatedAt = at });
        await _db.SaveChangesAsync();

        var result = await _sut.GetAsync(quote.Id, owner.Id, false);
        var submits = result!.ApprovalLogs.Where(log => log.Action == "Submit").ToArray();
        Assert.All(submits, log => Assert.Null(log.Evidence));
        Assert.Equal(submits[0].Id, result.ApprovalLogs.Single(log => log.Action == "WithdrawApproval").SubmitLogId);
        Assert.Equal(submits[1].Id, result.ApprovalLogs.Single(log => log.Action == "Approve").SubmitLogId);
    }

    private async Task<(ApplicationUser owner, Quote quote)> SeedApprovedReadyQuoteAsync()
    {
        var (user, opp) = await SeedOpportunityAsync();
        var created = await _sut.CreateAsync(new CreateQuoteRequest
        {
            OpportunityId = opp.Id,
            Method = QuoteMethod.UnitCost,
            Type = ContractType.Construction,
            ExpectedCost = 0m,
            AreaSqm = 100m,
            UnitPricePerSqm = 10_000_000m,
            MaterialRateCatalogId = _rateCatalogId,
            PricingEffectiveDate = _pricingDate,
            DiscountPercent = 0m,
            VatPercent = 8m,
        }, user.Id, canManage: true);

        var quote = await _db.Quotes.FirstAsync(q => q.Id == created.Id);
        await SeedApprovedFinanceReviewAsync(quote, user.Id);
        return (user, quote);
    }

    private async Task SeedApprovedFinanceReviewAsync(Quote quote, int userId)
    {
        var group = new RoleGroup
        {
            Code = $"FINANCE-{Guid.NewGuid():N}"[..30],
            LabelKey = "rbac.group.finance",
        };
        _db.RoleGroups.Add(group);
        await _db.SaveChangesAsync();
        _db.DepartmentWorkPackages.Add(new DepartmentWorkPackage
        {
            Code = $"WP-FIN-{Guid.NewGuid():N}"[..30],
            Kind = WorkPackageKind.Project,
            Purpose = WorkPackagePurpose.FinanceCommercialReview,
            Name = "Rà soát thương mại báo giá",
            OperationalProjectId = quote.OperationalProjectId,
            SourceOpportunityId = quote.OpportunityId,
            SourceQuoteId = quote.Id,
            DepartmentRoleGroupId = group.Id,
            LeadUserId = userId,
            Status = WorkPackageStatus.Active,
            CreatedByUserId = userId,
            UpdatedByUserId = userId,
            FinanceReview = new DepartmentFinanceReview
            {
                Status = FinanceReviewStatus.Approved,
                ContractConditionsReviewed = true,
                GuaranteesReviewed = true,
                PaymentTermsReviewed = true,
                CreatedByUserId = userId,
                UpdatedByUserId = userId,
                ReviewedByUserId = userId,
                ReviewedAt = DateTime.UtcNow,
                // The review speaks for the quotation version it covered; the
                // send gate rejects a review pinned to an older version.
                ReviewedQuoteVersion = quote.Version,
            },
        });
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task CreateAsync_UnitCost_DerivesCatalogRateAndProvenance()
    {
        var (user, opportunity) = await SeedOpportunityAsync();
        var request = NewUnitCostRequest(opportunity.Id);
        request.UnitPricePerSqm = null;

        var result = await _sut.CreateAsync(request, user.Id, canManage: true);

        Assert.Equal(10_000_000m, result.UnitPricePerSqm);
        Assert.Equal(10_000_000m, result.CatalogUnitPricePerSqm);
        Assert.Equal(10_000_000m, await _db.MaterialRateRevisions
            .Where(revision => revision.Id == result.MaterialRateRevisionId)
            .SelectMany(revision => revision.Lines)
            .SumAsync(line => line.AmountPerSqm));
        Assert.Equal("Catalog", result.RateSource);
        Assert.NotNull(result.MaterialRateRevisionId);
        Assert.Equal(_pricingDate, result.PricingEffectiveDate);
    }

    [Fact]
    public async Task CreateAsync_UnitCostRoundsFractionalCatalogTotalToStoredMoneyScale()
    {
        var line = await _db.MaterialRateLines.SingleAsync();
        line.AmountPerSqm = 10_000_000.005m;
        await _db.SaveChangesAsync();
        var (user, opportunity) = await SeedOpportunityAsync();
        var request = NewUnitCostRequest(opportunity.Id);
        request.UnitPricePerSqm = null;

        var result = await _sut.CreateAsync(request, user.Id, canManage: true);

        Assert.Equal(10_000_000.01m, result.UnitPricePerSqm);
        Assert.Equal(10_000_000.01m, result.CatalogUnitPricePerSqm);
        Assert.Equal("Catalog", result.RateSource);
    }

    [Fact]
    public async Task CreateAsync_DifferentRate_RequiresPermissionAndVietnameseReason()
    {
        var (user, opportunity) = await SeedOpportunityAsync();
        var request = NewUnitCostRequest(opportunity.Id);
        request.UnitPricePerSqm = 9_000_000m;
        request.RateOverrideReason = "Điều chỉnh theo phạm vi thi công thực tế.";

        await Assert.ThrowsAsync<QuoteOperationException>(() =>
            _sut.CreateAsync(request, user.Id, canManage: true));

        var result = await _sut.CreateAsync(
            request, user.Id, canManage: true, canOverrideRate: true);
        Assert.Equal("Override", result.RateSource);
        Assert.Equal(user.Id, result.RateOverrideByUserId);
        Assert.Equal(request.RateOverrideReason, result.RateOverrideReason);
        Assert.NotNull(result.RateOverrideAt);
    }

    [Fact]
    public async Task CreateAsync_UnitCost_RejectsDateWithoutApprovedEffectiveRevision()
    {
        var (user, opportunity) = await SeedOpportunityAsync();
        var request = NewUnitCostRequest(opportunity.Id);
        request.PricingEffectiveDate = new DateOnly(2025, 12, 31);

        var exception = await Assert.ThrowsAsync<QuoteOperationException>(() =>
            _sut.CreateAsync(request, user.Id, canManage: true));

        Assert.Contains("đã duyệt có hiệu lực", exception.Message);
        Assert.Empty(_db.Quotes);
    }

    [Fact]
    public async Task CreateAsync_DifferentRate_RejectsNonVietnameseReasonWithPermission()
    {
        var (user, opportunity) = await SeedOpportunityAsync();
        var request = NewUnitCostRequest(opportunity.Id);
        request.UnitPricePerSqm = 9_000_000m;
        request.RateOverrideReason = "Customer requested a lower rate.";

        var exception = await Assert.ThrowsAsync<QuoteOperationException>(() =>
            _sut.CreateAsync(request, user.Id, canManage: true, canOverrideRate: true));

        Assert.Contains("tiếng Việt", exception.Message);
        Assert.Empty(_db.Quotes);
    }

    [Fact]
    public async Task MigratedUnitCostQuote_RemainsReadableAsOverrideAfterUpdate()
    {
        var (user, opportunity) = await SeedOpportunityAsync();
        var migrated = new Quote
        {
            Code = "QT-MIGRATED-001",
            OpportunityId = opportunity.Id,
            CustomerId = opportunity.CustomerId,
            OwnerUserId = user.Id,
            Method = QuoteMethod.UnitCost,
            AreaSqm = 100m,
            UnitPricePerSqm = 5_000_000m,
            RateSource = QuoteRateSource.Override,
            RateOverrideReason = "Giá được chuyển đổi từ dữ liệu trước Module 1.",
            Subtotal = 500_000_000m,
            VatPercent = 8m,
            GrandTotal = 540_000_000m,
            ValidUntil = DateTime.UtcNow.AddDays(30),
        };
        _db.Quotes.Add(migrated);
        await _db.SaveChangesAsync();

        var existing = await _sut.GetAsync(migrated.Id, user.Id, canSeeAll: false);
        Assert.Equal("Override", existing!.RateSource);
        Assert.Null(existing.MaterialRateRevisionId);
        Assert.Null(existing.CatalogUnitPricePerSqm);

        var updated = await _sut.UpdateAsync(migrated.Id, new UpdateQuoteRequest
        {
            AreaSqm = 120m,
            UnitPricePerSqm = 5_000_000m,
            DiscountPercent = 0m,
            VatPercent = 8m,
            ValidUntil = migrated.ValidUntil,
        }, user.Id, canManage: true, canSeeAll: false);

        Assert.Equal("Override", updated!.RateSource);
        Assert.Null(updated.MaterialRateRevisionId);
        Assert.Equal(648_000_000m, updated.GrandTotal);
    }

    [Fact]
    public async Task UpdateAsync_AfterApproval_SnapshotKeepsOriginalRateProvenance()
    {
        var (user, opportunity) = await SeedOpportunityAsync();
        var request = NewUnitCostRequest(opportunity.Id);
        request.UnitPricePerSqm = 9_000_000m;
        request.RateOverrideReason = "Điều chỉnh theo phạm vi thi công thực tế.";
        var created = await _sut.CreateAsync(
            request, user.Id, canManage: true, canOverrideRate: true);
        var tracked = await _db.Quotes.SingleAsync(quote => quote.Id == created.Id);
        tracked.Status = QuoteStatus.Approved;
        await _db.SaveChangesAsync();

        await _sut.UpdateAsync(created.Id, new UpdateQuoteRequest
        {
            AreaSqm = created.AreaSqm,
            UnitPricePerSqm = created.CatalogUnitPricePerSqm,
            MaterialRateCatalogId = _rateCatalogId,
            PricingEffectiveDate = _pricingDate,
            DiscountPercent = created.DiscountPercent,
            VatPercent = created.VatPercent,
            ValidUntil = created.ValidUntil,
        }, user.Id, canManage: true, canSeeAll: true);

        var snapshot = await _db.QuoteVersionSnapshots.SingleAsync();
        Assert.Equal(created.MaterialRateRevisionId, snapshot.MaterialRateRevisionId);
        Assert.Equal(_pricingDate, snapshot.PricingEffectiveDate);
        Assert.Equal(10_000_000m, snapshot.CatalogUnitPricePerSqm);
        Assert.Equal(QuoteRateSource.Override, snapshot.RateSource);
        Assert.Equal(request.RateOverrideReason, snapshot.RateOverrideReason);
        Assert.Equal(user.Id, snapshot.RateOverrideByUserId);
        Assert.Equal(created.RateOverrideAt, snapshot.RateOverrideAt);

        var versions = await _sut.GetVersionsAsync(created.Id, user.Id, canSeeAll: true);
        var original = Assert.Single(versions!.Versions, version => version.Version == 1);
        Assert.Equal(_rateCatalogId, original.MaterialRateCatalogId);
        Assert.Equal("RATE-TEST", original.MaterialRateCatalogCode);
        Assert.Equal("Override", original.RateSource);
        Assert.Equal(9_000_000m, original.UnitPricePerSqm);
    }

    [Fact]
    public async Task A_quote_being_archived_is_not_emailed()
    {
        using var lease = _sendGate.TryEnter(1);

        await Assert.ThrowsAsync<QuoteOperationException>(() => _sut.SendToCustomerAsync(
            1, new SendQuoteEmailRequest(), caller: 1, canSend: true, canSeeAll: true, canEdit: true));

        _email.VerifyNoOtherCalls();
    }
}
