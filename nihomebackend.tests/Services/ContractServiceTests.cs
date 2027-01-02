using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class ContractServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly ContractService _sut;
    private readonly Mock<IProjectDocumentStagingService> _projectDocuments = new();
    private readonly string _contentRoot;
    private int _customerA;
    private int _customerB;
    private int _projectA;
    private int _projectB;
    private int _accountantId;

    /// <summary>Grant the finance permissions used by these service tests.</summary>
    private static IPermissionService AccountantGrants()
    {
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(item => item.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                FinanceService.AccountantPermission, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string _, CancellationToken _) => ids.ToHashSet());
        permissions.Setup(item => item.HasAsync(It.IsAny<int>(), "finance.payments.view", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        permissions.Setup(item => item.HasAsync(It.IsAny<int>(), "crm.quotes.view", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        permissions.Setup(item => item.HasAsync(It.IsAny<int>(), "crm.quotes.view.all", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        return permissions.Object;
    }

    public ContractServiceTests()
    {
        _db = DbContextFactory.Create();
        _contentRoot = Path.Combine(Path.GetTempPath(), $"nihome-contract-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(_contentRoot, "wwwroot", "files", "contracts"));
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(item => item.ContentRootPath).Returns(_contentRoot);
        _sut = new ContractService(
            _db,
            NullLogger<ContractService>.Instance,
            _projectDocuments.Object,
            new OpportunityClosureInvariantService(_db),
            environment.Object,
            AccountantGrants());

        var accountantRole = new Role { Code = "ACCOUNTANT", Name = "Accountant" };
        var accountant = new ApplicationUser
        {
            PhoneNumber = "0900000999",
            FullName = "Contract Test Accountant",
            Email = "contract-accountant@test.local",
            PasswordHash = "test",
            RoleEntity = accountantRole,
        };
        _db.AddRange(accountantRole, accountant);
        _db.Customers.AddRange(
            new Customer
            {
                Name = "Customer A",
                OwnerUserId = 1,
                Type = CustomerType.Company,
                TaxId = "TAX-CUSTOMER-A",
                Address = "1 Nguyen Trai",
                RepresentativeName = "Customer A Representative",
                Contacts =
                [
                    new CustomerContact
                    {
                        FullName = "Customer A Representative",
                        IsPrimary = true,
                        IsLegalRepresentative = true,
                        LegalRepresentativeSince = DateTime.UtcNow,
                    },
                ],
            },
            new Customer { Name = "Customer B", OwnerUserId = 1, Type = CustomerType.Individual });
        _db.SaveChanges();
        _customerA = _db.Customers.Single(c => c.Name == "Customer A").Id;
        _customerB = _db.Customers.Single(c => c.Name == "Customer B").Id;
        _db.OperationalProjects.AddRange(
            new OperationalProject { Code = "PJ-CONTRACT-A", Name = "Contract Project A", CustomerId = _customerA },
            new OperationalProject { Code = "PJ-CONTRACT-B", Name = "Contract Project B", CustomerId = _customerB });
        _db.SaveChanges();
        _projectA = _db.OperationalProjects.Single(project => project.Code == "PJ-CONTRACT-A").Id;
        _projectB = _db.OperationalProjects.Single(project => project.Code == "PJ-CONTRACT-B").Id;
        _accountantId = accountant.Id;
    }

    public void Dispose()
    {
        _db.Dispose();
        if (Directory.Exists(_contentRoot)) Directory.Delete(_contentRoot, recursive: true);
    }

    [Theory]
    [InlineData(ContractStatus.Draft, ContractPhase.Negotiation)]
    [InlineData(ContractStatus.UnderReview, ContractPhase.Negotiation)]
    [InlineData(ContractStatus.Approved, ContractPhase.Negotiation)]
    [InlineData(ContractStatus.Signed, ContractPhase.Execution)]
    [InlineData(ContractStatus.InProgress, ContractPhase.Execution)]
    [InlineData(ContractStatus.OnHold, ContractPhase.Execution)]
    [InlineData(ContractStatus.Settled, ContractPhase.Completion)]
    [InlineData(ContractStatus.Liquidated, ContractPhase.Liquidation)]
    [InlineData(ContractStatus.Cancelled, null)]
    public async Task ListAndDetail_DerivePhaseFromStatus(ContractStatus status, ContractPhase? phase)
    {
        var contract = new Contract
        {
            ContractNumber = "HD-PHASE",
            CustomerId = _customerA,
            OperationalProjectId = _projectA,
            OwnerUserId = _accountantId,
            Type = ContractType.Construction,
            Status = status,
        };
        _db.Contracts.Add(contract);
        await _db.SaveChangesAsync();

        var detail = await _sut.GetAsync(contract.Id, _accountantId, canSeeAll: false);
        var list = await _sut.ListAsync(_accountantId, canSeeAll: false, status: status, phase: phase);
        Assert.NotNull(detail);
        Assert.Equal(phase, detail.Phase);
        Assert.Equal(phase, Assert.Single(list.Items).Phase);
        if (phase.HasValue)
            Assert.Equal(1, list.PhaseCounts[phase.Value.ToString()]);
        else
            Assert.Empty(list.PhaseCounts);
    }

    private UpsertContractRequest Req(
        int? customerId = null,
        string? number = null,
        ContractStatus status = ContractStatus.Draft,
        decimal value = 1_000_000m,
        DateTime? signed = null,
        DateTime? start = null,
        DateTime? end = null,
        int? owner = null)
    {
        var selectedCustomerId = customerId ?? _customerA;
        int? quoteId = null;
        if (selectedCustomerId == _customerA || selectedCustomerId == _customerB)
        {
            var opportunity = new Opportunity
            {
                Stage = OpportunityStage.Proposal,
                Name = $"Contract quotation opportunity {Guid.NewGuid():N}",
                CustomerId = selectedCustomerId,
            };
            var quote = new Quote
            {
                Code = $"QT-CONTRACT-{Guid.NewGuid():N}",
                Opportunity = opportunity,
                Customer = opportunity.Customer,
                CustomerId = opportunity.CustomerId,
                OperationalProjectId = selectedCustomerId == _customerB ? _projectB : _projectA,
                Status = QuoteStatus.Approved,
            };
            _db.Quotes.Add(quote);
            _db.SaveChanges();
            var financeGroup = _db.RoleGroups.FirstOrDefault(group => group.Code == "FINANCE");
            if (financeGroup is null)
            {
                financeGroup = new RoleGroup { Code = "FINANCE", LabelKey = "rbac.group.finance" };
                _db.RoleGroups.Add(financeGroup);
                _db.SaveChanges();
            }
            _db.DepartmentWorkPackages.Add(new DepartmentWorkPackage
            {
                Code = $"FIN-QUOTE-{Guid.NewGuid():N}",
                Name = "Rà soát điều kiện hợp đồng",
                Kind = WorkPackageKind.Internal,
                Purpose = WorkPackagePurpose.FinanceCommercialReview,
                OperationalProjectId = quote.OperationalProjectId,
                SourceQuoteId = quote.Id,
                DepartmentRoleGroupId = financeGroup.Id,
                LeadUserId = _accountantId,
                CreatedByUserId = _accountantId,
                UpdatedByUserId = _accountantId,
                FinanceReview = new DepartmentFinanceReview
                {
                    Status = FinanceReviewStatus.Approved,
                    ReviewedQuoteVersion = quote.Version,
                    ReviewedAt = DateTime.UtcNow,
                    CreatedByUserId = _accountantId,
                    UpdatedByUserId = _accountantId,
                },
            });
            _db.SaveChanges();
            quoteId = quote.Id;
        }
        return new()
        {
            ContractNumber = number,
            CustomerId = selectedCustomerId,
            OperationalProjectId = selectedCustomerId == _customerB ? _projectB : _projectA,
            Direction = ContractDirection.Upstream,
            Type = ContractType.DesignAndBuild,
            QuoteId = quoteId,
            Status = status,
            Value = value,
            SignedDate = signed,
            StartDate = start,
            EndDate = end,
            OwnerUserId = owner,
        };
    }

    // ---------------- Create ----------------

    [Fact]
    public async Task PreviewNextNumber_ReturnsNumberWithoutPersistingContract()
    {
        var preview = await _sut.PreviewNextNumberAsync();

        Assert.Equal($"HD-{DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).Year}-0001", preview);
        Assert.Empty(_db.Contracts);
    }

    [Theory]
    [InlineData(true, false, "member", true)]   // active team member
    [InlineData(true, false, "manager", true)]  // the project's manager
    [InlineData(true, true, "none", true)]      // views all projects
    [InlineData(true, false, "former", false)]  // left the team
    [InlineData(true, false, "none", false)]    // views projects, but not this one
    [InlineData(false, true, "manager", false)] // may not view projects at all
    public async Task Detail_GivesSiteDetails_OnlyToWhoMayOpenTheProject(
        bool projectView, bool viewAll, string relation, bool expected)
    {
        // NICON feedback row 25: the contract reads the project's site details under the
        // project page's own access rule, for reads and for the result of a change alike.
        var created = await _sut.CreateAsync(Req(), callerUserId: 1, canReassignOwner: true);
        var project = _db.OperationalProjects.Single(item => item.Id == created.OperationalProjectId);
        project.SiteAddress = "Lô C5, KCN Tân Uyên, Bình Dương";
        project.BusinessSectorCode = "food-beverage";
        if (relation == "manager") project.ProjectManagerUserId = 7;
        if (relation is "member" or "former")
            _db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = 7,
                StartedAt = DateTime.UtcNow.AddDays(-30),
                EndedAt = relation == "former" ? DateTime.UtcNow.AddDays(-1) : null,
            });
        _db.MasterDataOptions.Add(new MasterDataOption
        {
            Category = "business_sector",
            Code = "food-beverage",
            Name = "Thực phẩm & Đồ uống",
            LabelKey = "masterData.business_sector.food-beverage.label",
            IsActive = false,
        });
        await _db.SaveChangesAsync();
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(item => item.HasAsync(7, "operations.projects.view", It.IsAny<CancellationToken>()))
            .ReturnsAsync(projectView);
        permissions.Setup(item => item.HasAsync(7, "operations.projects.view.all", It.IsAny<CancellationToken>()))
            .ReturnsAsync(viewAll);
        _db.Translations.Add(new Translation
        {
            Key = "masterData.business_sector.food-beverage.label",
            LanguageCode = "en",
            Value = "Food & beverage",
        });
        await _db.SaveChangesAsync();
        var english = new Mock<IRequestLanguage>();
        english.SetupGet(item => item.Lang).Returns("en");
        var service = new ContractService(_db, NullLogger<ContractService>.Instance, _projectDocuments.Object,
            new OpportunityClosureInvariantService(_db), null, permissions.Object,
            new ProjectAccessService(_db, permissions.Object), english.Object);

        var detail = await service.GetAsync(created.Id, 7, canSeeAll: true);

        Assert.Equal(expected, detail!.ProjectSite is not null);
        if (!expected) return;
        Assert.Equal("Lô C5, KCN Tân Uyên, Bình Dương", detail.ProjectSite!.SiteAddress);
        // A switched-off sector is still named, in the reader's language.
        Assert.Equal("Food & beverage", detail.ProjectSite.BusinessSectorName);
    }

    [Fact]
    public async Task Create_AutoGeneratesContractNumber()
    {
        var result = await _sut.CreateAsync(Req(), callerUserId: 42, canReassignOwner: true);
        Assert.StartsWith("HD-", result.ContractNumber);
        Assert.EndsWith("-0001", result.ContractNumber);
        Assert.Equal(1, result.OwnerUserId); // inherited from the customer
    }

    [Fact]
    public async Task Create_UpstreamWithAgreedValue_DoesNotRequireQuote()
    {
        var request = Req();
        request.QuoteId = null;

        var contract = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        Assert.Null(contract.QuoteId);
        Assert.Single(_db.Contracts);
    }

    [Fact]
    public async Task Create_CapturesTheActiveCurrency()
    {
        _db.SiteSettings.Add(new SiteSettings { CurrencyCode = "USD", UsdVndRate = 25_000m });
        _db.SaveChanges();

        var created = await _sut.CreateAsync(Req(), callerUserId: 1, canReassignOwner: true);

        Assert.Equal("USD", created.Currency);
        Assert.Equal("USD", _db.Contracts.Single(contract => contract.Id == created.Id).Currency);
    }

    [Fact]
    public async Task List_ConvertsMixedCurrencyValuesToTheDisplayCurrency()
    {
        await _sut.CreateAsync(Req(value: 2_500_000m), 1, canReassignOwner: true);
        _db.SiteSettings.Add(new SiteSettings { CurrencyCode = "USD", UsdVndRate = 25_000m });
        _db.SaveChanges();
        await _sut.CreateAsync(Req(value: 200m), 1, canReassignOwner: true);

        var list = await _sut.ListAsync(callerUserId: 1, canSeeAll: true);

        Assert.Equal(300m, list.TotalCurrentValue);
    }

    [Fact]
    public async Task Create_QuoteAlreadyUsedByLiveContract_RejectsDuplicate()
    {
        var firstRequest = Req();
        var first = await _sut.CreateAsync(firstRequest, 1, canReassignOwner: true);
        var secondRequest = Req();
        secondRequest.QuoteId = firstRequest.QuoteId;

        var error = await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(secondRequest, 1, canReassignOwner: true));

        Assert.Contains(first.ContractNumber, error.Message);
        Assert.Single(_db.Contracts);
    }

    [Fact]
    public async Task Create_UpstreamContract_StoresWarrantyMonths()
    {
        var request = Req();
        request.WarrantyMonths = 12;

        var created = await _sut.CreateAsync(request, 1, canReassignOwner: true);

        Assert.Equal(12, created.WarrantyMonths);
        Assert.Equal(12, _db.Contracts.Single().WarrantyMonths);
    }

    [Fact]
    public async Task Create_DownstreamContractWithWarrantyMonths_IsRejected()
    {
        var request = Req();
        request.Direction = ContractDirection.Downstream;
        request.Type = ContractType.Supply;
        request.WarrantyMonths = 12;

        var error = await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(request, 1, canReassignOwner: true));

        Assert.Contains("Số tháng bảo hành", error.Message);
        Assert.Empty(_db.Contracts);
    }

    [Fact]
    public async Task Create_UnapprovedQuote_RejectsWithoutPersistingContract()
    {
        var request = Req();
        _db.Quotes.Find(request.QuoteId)!.Status = QuoteStatus.Draft;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(request, 1, canReassignOwner: true));

        Assert.Contains("chưa được duyệt", error.Message);
        Assert.Empty(_db.Contracts);
    }

    [Fact]
    public async Task Create_OpportunityBeforeGate1_IsRejectedUntilAssessmentApproved()
    {
        var request = Req();
        var opportunity = _db.Opportunities.Single(item => item.Id == _db.Quotes.Single(quote => quote.Id == request.QuoteId).OpportunityId);
        opportunity.Stage = OpportunityStage.Qualification;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(request, 1, canReassignOwner: true));

        Assert.Equal(OpportunityAssessmentService.GateRequiredCode, error.Code);
        Assert.Empty(_db.Contracts);

        _db.OpportunityAssessments.Add(new OpportunityAssessment
        {
            OpportunityId = opportunity.Id,
            Status = OpportunityAssessmentStatus.Approved,
        });
        await _db.SaveChangesAsync();

        var created = await _sut.CreateAsync(request, 1, canReassignOwner: true);

        Assert.Equal(opportunity.Id, created.OpportunityId);
    }

    [Theory]
    [InlineData(ContractStatus.Draft, ContractType.Design, false)]
    [InlineData(ContractStatus.Signed, ContractType.Construction, false)]
    [InlineData(ContractStatus.Signed, ContractType.Design, true)]
    [InlineData(ContractStatus.InProgress, ContractType.Consulting, true)]
    [InlineData(ContractStatus.Settled, ContractType.Unclassified, true)]
    public async Task Update_SaleContractPastDraft_KeepsItsConstructionScope(
        ContractStatus status, ContractType type, bool refused)
    {
        var request = Req();
        var created = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        var contract = await _db.Contracts.SingleAsync(item => item.Id == created.Id);
        contract.Status = status;
        await _db.SaveChangesAsync();
        request.Status = status;
        request.SignedDate = DateTime.UtcNow.Date;
        request.Type = type;
        request.RowVersion = created.RowVersion;

        var error = await Record.ExceptionAsync(
            () => _sut.UpdateAsync(created.Id, request, 1, canSeeAll: true, canReassignOwner: true));

        if (refused)
        {
            Assert.Equal("CONTRACT_SCOPE_LOCKED", Assert.IsType<ContractValidationException>(error).Code);
            Assert.Equal(ContractType.DesignAndBuild, contract.Type);
        }
        else
        {
            Assert.Null(error);
            Assert.Equal(type, contract.Type);
        }
    }

    [Fact]
    public async Task Update_AttachingOpportunityBeforeGate1_IsRejected()
    {
        var request = Req();
        var created = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        var other = new Opportunity { Name = "Not yet assessed", CustomerId = _customerA, Stage = OpportunityStage.Qualification };
        _db.Opportunities.Add(other);
        await _db.SaveChangesAsync();
        request.QuoteId = null;
        request.OpportunityId = other.Id;
        request.RowVersion = created.RowVersion;

        var error = await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.UpdateAsync(created.Id, request, 1, canSeeAll: true, canReassignOwner: true));

        Assert.Equal(OpportunityAssessmentService.GateRequiredCode, error.Code);
        Assert.NotEqual(other.Id, _db.Contracts.Single(item => item.Id == created.Id).OpportunityId);
    }

    [Fact]
    public async Task Create_ApprovedButExpiredQuote_RejectsWithoutPersistingContract()
    {
        var request = Req();
        // A quote is valid through its last day, so yesterday is the latest expired one.
        _db.Quotes.Find(request.QuoteId)!.ValidUntil = DateTime.UtcNow.AddDays(-1);
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(request, 1, canReassignOwner: true));

        Assert.Contains("hết hạn", error.Message);
        Assert.Empty(_db.Contracts);
    }

    [Fact]
    public async Task Create_ApprovedQuoteOnItsLastDay_IsAccepted()
    {
        var request = Req();
        // UTC-12: the start of this zone's day is always behind the current UTC instant (issue #841).
        _db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = "Etc/GMT+12" });
        _db.Quotes.Find(request.QuoteId)!.ValidUntil =
            DisplaySettings.TodayIn(DisplaySettings.ResolveTimeZone("Etc/GMT+12"));
        await _db.SaveChangesAsync();

        var created = await _sut.CreateAsync(request, 1, canReassignOwner: true);

        Assert.Equal(request.QuoteId, created.QuoteId);
    }

    [Fact]
    public async Task Create_CustomerApprovedQuote_RemainsValidAfterValidityDate()
    {
        var request = Req();
        var quote = _db.Quotes.Find(request.QuoteId)!;
        quote.Status = QuoteStatus.CustomerApproved;
        quote.ValidUntil = DateTime.UtcNow.AddMinutes(-1);
        await _db.SaveChangesAsync();

        var created = await _sut.CreateAsync(request, 1, canReassignOwner: true);

        Assert.Equal(quote.Id, created.QuoteId);
    }

    [Fact]
    public async Task Create_DownstreamWithCustomerQuote_RejectsWithoutPersistingContract()
    {
        var vendor = new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = "SUP-QUOTE-UNIT",
            CompanyName = "Project supplier",
            VendorType = VendorType.Supplier,
            IsActive = true,
        };
        _db.Vendors.Add(vendor);
        await _db.SaveChangesAsync();
        var request = Req();
        request.Direction = ContractDirection.Downstream;
        request.Type = ContractType.Supply;
        request.VendorId = vendor.Id;

        var error = await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(request, 1, canReassignOwner: true));

        Assert.Contains("Báo giá", error.Message);
        Assert.Empty(_db.Contracts);
    }

    [Fact]
    public async Task Update_DownstreamCannotAttachCustomerQuote()
    {
        var vendor = new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = "SUP-QUOTE-UPDATE",
            CompanyName = "Project supplier",
            VendorType = VendorType.Supplier,
            IsActive = true,
        };
        _db.Vendors.Add(vendor);
        await _db.SaveChangesAsync();
        var request = Req();
        request.Direction = ContractDirection.Downstream;
        request.Type = ContractType.Supply;
        request.VendorId = vendor.Id;
        var quoteId = request.QuoteId;
        request.QuoteId = null;
        var created = await _sut.CreateAsync(request, 1, canReassignOwner: true);

        request.QuoteId = quoteId;
        await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.UpdateAsync(created.Id, request, 1, canSeeAll: true, canReassignOwner: true));

        Assert.Null(_db.Contracts.Single().QuoteId);
    }

    [Fact]
    public async Task Update_CannotAttachQuoteUsedByAnotherLiveContract()
    {
        var firstRequest = Req();
        var first = await _sut.CreateAsync(firstRequest, 1, canReassignOwner: true);
        var secondRequest = Req();
        var second = await _sut.CreateAsync(secondRequest, 1, canReassignOwner: true);
        secondRequest.QuoteId = firstRequest.QuoteId;
        secondRequest.ContractNumber = second.ContractNumber;

        await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.UpdateAsync(second.Id, secondRequest, 1, canSeeAll: true, canReassignOwner: true));

        Assert.Equal(second.QuoteId, _db.Contracts.Single(item => item.Id == second.Id).QuoteId);
        Assert.Equal(first.QuoteId, _db.Contracts.Single(item => item.Id == first.Id).QuoteId);
    }

    [Fact]
    public async Task Create_RejectsMissingOrDirectionIncompatibleClassification()
    {
        var missingType = Req();
        missingType.Type = ContractType.Unclassified;
        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(missingType, 1, canReassignOwner: true));

        var upstreamSupply = Req();
        upstreamSupply.Type = ContractType.Supply;
        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(upstreamSupply, 1, canReassignOwner: true));

        var downstreamWithoutVendor = Req();
        downstreamWithoutVendor.Direction = ContractDirection.Downstream;
        downstreamWithoutVendor.Type = ContractType.Subcontract;
        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(downstreamWithoutVendor, 1, canReassignOwner: true));

        Assert.Empty(_db.Contracts);
    }

    [Fact]
    public async Task DownstreamContract_NewSupplierMustBeApproved_SavedOneStaysEditable()
    {
        var first = new Vendor { VendorCode = "SUP-APPR", CompanyName = "First supplier", VendorType = VendorType.Supplier, IsActive = true };
        var second = new Vendor { VendorCode = "SUP-WAIT", CompanyName = "Second supplier", VendorType = VendorType.Supplier, IsActive = true };
        _db.Vendors.AddRange(first, second);
        await _db.SaveChangesAsync();
        var request = Req();
        request.Direction = ContractDirection.Downstream;
        request.Type = ContractType.Supply;
        request.VendorId = first.Id;
        request.QuoteId = null;

        var refused = await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(request, 1, canReassignOwner: true));
        Assert.Equal("CONTRACT_VENDOR_NOT_APPROVED", refused.Code);

        first.ApprovedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        var created = await _sut.CreateAsync(request, 1, canReassignOwner: true);

        first.ApprovedAt = null;
        await _db.SaveChangesAsync();
        (await _db.Contracts.FindAsync(created.Id))!.Status = ContractStatus.Approved;
        await _db.SaveChangesAsync();
        refused = await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.TransitionStatusAsync(created.Id, ContractStatus.Signed, 1, canSeeAll: true));
        Assert.Equal("CONTRACT_VENDOR_UNUSABLE", refused.Code);
        (await _db.Contracts.FindAsync(created.Id))!.Status = ContractStatus.Draft;
        await _db.SaveChangesAsync();
        request.ContractNumber = created.ContractNumber;
        Assert.NotNull(await _sut.UpdateAsync(created.Id, request, 1, canSeeAll: true, canReassignOwner: true));

        request.VendorId = second.Id;
        refused = await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.UpdateAsync(created.Id, request, 1, canSeeAll: true, canReassignOwner: true));
        Assert.Equal("CONTRACT_VENDOR_NOT_APPROVED", refused.Code);
    }

    [Fact]
    public async Task Create_DownstreamContract_RequiresCompatibleActiveVendor()
    {
        var supplier = new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = "SUP-UNIT",
            CompanyName = "Unit supplier",
            VendorType = VendorType.Supplier,
            IsActive = true,
        };
        _db.Vendors.Add(supplier);
        await _db.SaveChangesAsync();

        var incompatible = Req();
        incompatible.Direction = ContractDirection.Downstream;
        incompatible.Type = ContractType.Subcontract;
        incompatible.VendorId = supplier.Id;
        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(incompatible, 1, canReassignOwner: true));

        var valid = Req();
        valid.Direction = ContractDirection.Downstream;
        valid.Type = ContractType.Supply;
        valid.VendorId = supplier.Id;
        valid.QuoteId = null;
        var created = await _sut.CreateAsync(valid, 1, canReassignOwner: true);

        Assert.Equal(ContractDirection.Downstream, created.Direction);
        Assert.Equal(ContractType.Supply, created.Type);
        Assert.Equal(supplier.Id, created.VendorId);
        Assert.Equal(supplier.CompanyName, created.VendorName);
    }

    [Fact]
    public async Task Update_WithPaymentRequest_CannotChangeDownstreamIdentity()
    {
        var supplier = new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = "SUP-PAYMENT-LOCK",
            CompanyName = "Payment locked supplier",
            VendorType = VendorType.Supplier,
            IsActive = true,
        };
        _db.Vendors.Add(supplier);
        await _db.SaveChangesAsync();

        var request = Req();
        request.Direction = ContractDirection.Downstream;
        request.Type = ContractType.Supply;
        request.VendorId = supplier.Id;
        request.QuoteId = null;
        var created = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        _db.PaymentRequests.Add(new PaymentRequest
        {
            Code = "PAY-LOCK-001",
            ContractId = created.Id,
            VendorId = supplier.Id,
            SupplierInvoiceNumber = "INV-LOCK-001",
            InvoiceDate = DateOnly.FromDateTime(DateTime.UtcNow),
            InvoiceAmount = 100_000m,
            ReceivedAt = DateTime.UtcNow,
            AssignedAccountantUserId = _accountantId,
            CreatedByUserId = _accountantId,
        });
        await _db.SaveChangesAsync();

        request.Direction = ContractDirection.Upstream;
        request.Type = ContractType.DesignAndBuild;
        request.VendorId = null;
        request.RowVersion = created.RowVersion;
        var error = await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.UpdateAsync(created.Id, request, 1, canSeeAll: true, canReassignOwner: true));

        Assert.Contains("Đề nghị thanh toán", error.Message);
        var persisted = _db.Contracts.Single(item => item.Id == created.Id);
        Assert.Equal(ContractDirection.Downstream, persisted.Direction);
        Assert.Equal(supplier.Id, persisted.VendorId);
        Assert.Equal(_projectA, persisted.OperationalProjectId);
        Assert.Single(_db.PaymentRequests, item => item.ContractId == created.Id);
    }

    [Fact]
    public async Task Update_SubcontractWithPaymentRequests_CannotBecomeSupply()
    {
        var vendor = new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = "SUB-PAYMENT-LOCK",
            CompanyName = "Payment locked subcontractor",
            VendorType = VendorType.Both,
            IsActive = true,
        };
        _db.Vendors.Add(vendor);
        await _db.SaveChangesAsync();

        var request = Req();
        request.Direction = ContractDirection.Downstream;
        request.Type = ContractType.Subcontract;
        request.VendorId = vendor.Id;
        request.QuoteId = null;
        var created = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        _db.PaymentRequests.Add(new PaymentRequest
        {
            Code = "PAY-LOCK-002",
            ContractId = created.Id,
            VendorId = vendor.Id,
            SupplierInvoiceNumber = "INV-LOCK-002",
            InvoiceDate = DateOnly.FromDateTime(DateTime.UtcNow),
            InvoiceAmount = 100_000m,
            ReceivedAt = DateTime.UtcNow,
            AssignedAccountantUserId = _accountantId,
            CreatedByUserId = _accountantId,
        });
        await _db.SaveChangesAsync();

        request.Type = ContractType.Supply;
        request.RowVersion = created.RowVersion;
        var refused = await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.UpdateAsync(created.Id, request, 1, canSeeAll: true, canReassignOwner: true));
        Assert.Equal("CONTRACT_TYPE_LOCKED_BY_PAYMENTS", refused.Code);

        Assert.Equal(ContractType.Subcontract, _db.Contracts.Single(item => item.Id == created.Id).Type);
    }

    [Fact]
    public async Task Create_AutoNumberSkipsManuallyEnteredSuffixes()
    {
        // A hand-entered number can carry any suffix, and a non-numeric one sorts
        // above the generated ones: "HD-2026-MUS" beats "HD-2026-0005" as a string.
        // The generator used to take that top row, fail to parse it, reset to 1 and
        // collide with the contract already holding 0001.
        var year = DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).Year;
        await _sut.CreateAsync(Req(number: $"HD-{year}-0001"), 1, canReassignOwner: true);
        await _sut.CreateAsync(Req(number: $"HD-{year}-0005"), 1, canReassignOwner: true);
        await _sut.CreateAsync(Req(number: $"HD-{year}-MUS"), 1, canReassignOwner: true);

        var generated = await _sut.CreateAsync(Req(), 1, canReassignOwner: true);

        Assert.Equal($"HD-{year}-0006", generated.ContractNumber);
    }

    [Fact]
    public async Task Create_IncrementsNumberSequenceInSameYear()
    {
        await _sut.CreateAsync(Req(), 1, canReassignOwner: true);
        var second = await _sut.CreateAsync(Req(customerId: _customerB), 1, canReassignOwner: true);
        Assert.EndsWith("-0002", second.ContractNumber);
    }

    [Fact]
    public async Task Create_WithExplicitNumberIsHonoured()
    {
        var result = await _sut.CreateAsync(Req(number: "HD-CUSTOM-001"), 1, canReassignOwner: true);
        Assert.Equal("HD-CUSTOM-001", result.ContractNumber);
    }

    [Fact]
    public async Task Create_DuplicateExplicitNumberThrows()
    {
        await _sut.CreateAsync(Req(number: "HD-DUP"), 1, canReassignOwner: true);
        await Assert.ThrowsAsync<ContractDuplicateNumberException>(
            () => _sut.CreateAsync(Req(customerId: _customerB, number: "HD-DUP"), 1, canReassignOwner: true));
    }

    [Fact]
    public async Task Create_UnknownCustomerThrowsValidation()
    {
        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(Req(customerId: 9999), 1, canReassignOwner: true));
    }

    [Fact]
    public async Task Create_EndDateBeforeStartDateThrows()
    {
        var req = Req(start: new DateTime(2026, 3, 1), end: new DateTime(2026, 2, 1));
        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(req, 1, canReassignOwner: true));
    }

    [Fact]
    public async Task Create_NonDraftStatusThrowsWithoutPersisting()
    {
        var request = Req(status: ContractStatus.Settled, signed: DateTime.UtcNow);

        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(request, 1, canReassignOwner: true));

        Assert.Empty(_db.Contracts);
    }

    [Fact]
    public async Task Create_StartBeforeSignedDateThrows()
    {
        var request = Req(
            signed: new DateTime(2026, 6, 2),
            start: new DateTime(2026, 6, 1));

        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(request, 1, canReassignOwner: true));
    }

    [Fact]
    public async Task Create_SalesCallerCannotReassignOwner()
    {
        // Sales user (canReassignOwner=false) tries to pin the contract to
        // a different owner. The service keeps the inherited owner, so the
        // record stays inside their own scope.
        (await _db.Customers.FindAsync(_customerA))!.OwnerUserId = 100;
        await _db.SaveChangesAsync();
        var result = await _sut.CreateAsync(Req(owner: 999), callerUserId: 100, canReassignOwner: false);
        Assert.Equal(100, result.OwnerUserId);
    }

    [Fact]
    public async Task Create_WithNothingToInherit_NeedsAPickedOwner()
    {
        (await _db.Customers.FindAsync(_customerA))!.OwnerUserId = null;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(Req(), callerUserId: 42, canReassignOwner: true));
        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(Req(owner: 999), callerUserId: 42, canReassignOwner: false));
        var picked = await _sut.CreateAsync(Req(owner: 42), callerUserId: 42, canReassignOwner: false);

        Assert.Equal(42, picked.OwnerUserId);
    }

    [Fact]
    public async Task Create_ManagerCallerCanReassignOwner()
    {
        var result = await _sut.CreateAsync(Req(owner: 999), callerUserId: 1, canReassignOwner: true);
        Assert.Equal(999, result.OwnerUserId);
    }

    [Fact]
    public async Task Create_WithoutExplicitOwner_InheritsCustomerOwner()
    {
        var customer = await _db.Customers.FindAsync(_customerA);
        customer!.OwnerUserId = 321;
        await _db.SaveChangesAsync();

        var result = await _sut.CreateAsync(Req(), callerUserId: 1, canReassignOwner: true);

        Assert.Equal(321, result.OwnerUserId);
    }

    [Fact]
    public async Task Create_SalesCallerCannotUseAnotherOwnersCustomer()
    {
        var customer = await _db.Customers.FindAsync(_customerA);
        customer!.OwnerUserId = 321;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.CreateAsync(Req(), callerUserId: 100, canReassignOwner: false));
    }

    [Fact]
    public async Task Create_RejectsOpportunityFromAnotherCustomer()
    {
        var opportunity = new Opportunity { Name = "Other customer opportunity", CustomerId = _customerB };
        _db.Opportunities.Add(opportunity);
        await _db.SaveChangesAsync();
        var request = Req(customerId: _customerA);
        request.OpportunityId = opportunity.Id;

        await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.CreateAsync(request, callerUserId: 1, canReassignOwner: true));
    }

    [Fact]
    public async Task Create_RejectsQuoteFromAnotherOpportunity()
    {
        var selectedOpportunity = new Opportunity { Name = "Selected opportunity", CustomerId = _customerA };
        var otherOpportunity = new Opportunity { Name = "Other opportunity", CustomerId = _customerA };
        _db.Opportunities.AddRange(selectedOpportunity, otherOpportunity);
        await _db.SaveChangesAsync();
        var quote = new Quote
        {
            Code = "QT-OTHER-OPPORTUNITY",
            OpportunityId = otherOpportunity.Id,
            CustomerId = otherOpportunity.CustomerId,
            ValidUntil = DateTime.UtcNow.AddDays(30),
        };
        _db.Quotes.Add(quote);
        await _db.SaveChangesAsync();
        var request = Req(customerId: _customerA);
        request.OpportunityId = selectedOpportunity.Id;
        request.QuoteId = quote.Id;

        await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.CreateAsync(request, callerUserId: 1, canReassignOwner: true));
    }

    // ---------------- List / RBAC scoping ----------------

    [Fact]
    public async Task List_SalesOnlySeesOwnRows_UnlessCanSeeAll()
    {
        await _sut.CreateAsync(Req(owner: 100), 100, canReassignOwner: true);
        await _sut.CreateAsync(Req(customerId: _customerB, owner: 200), 200, canReassignOwner: true);

        var salesView = await _sut.ListAsync(callerUserId: 100, canSeeAll: false);
        Assert.Equal(1, salesView.Total);
        Assert.All(salesView.Items, i => Assert.Equal(100, i.OwnerUserId));

        var managerView = await _sut.ListAsync(callerUserId: 100, canSeeAll: true);
        Assert.Equal(2, managerView.Total);
    }

    [Fact]
    public async Task List_SortsBySignedDateDesc_ThenCreatedAtDesc()
    {
        var older = await _sut.CreateAsync(Req(signed: new DateTime(2026, 1, 1)), 1, canReassignOwner: true);
        var newer = await _sut.CreateAsync(Req(customerId: _customerB, signed: new DateTime(2026, 6, 1)), 1, canReassignOwner: true);
        var unsigned = await _sut.CreateAsync(Req(customerId: _customerA, number: "HD-DRAFT"), 1, canReassignOwner: true);

        var view = await _sut.ListAsync(callerUserId: 1, canSeeAll: true);

        // Signed rows first (desc by signed date), unsigned trails.
        Assert.Equal(newer.Id, view.Items[0].Id);
        Assert.Equal(older.Id, view.Items[1].Id);
        Assert.Equal(unsigned.Id, view.Items[2].Id);
    }

    [Fact]
    public async Task List_AppliesStatusAndValueFilters()
    {
        await _sut.CreateAsync(Req(status: ContractStatus.Draft, value: 100), 1, canReassignOwner: true);
        var signed = await _sut.CreateAsync(Req(customerId: _customerB, value: 1000), 1, canReassignOwner: true);
        _db.Contracts.Find(signed.Id)!.Status = ContractStatus.Signed;
        _db.Contracts.Find(signed.Id)!.SignedDate = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var draft = await _sut.ListAsync(1, true, status: ContractStatus.Draft);
        Assert.Single(draft.Items);

        var expensive = await _sut.ListAsync(1, true, valueMin: 500);
        Assert.Single(expensive.Items);
        Assert.Equal(1000m, expensive.Items[0].Value);
    }

    [Fact]
    public async Task ListAndDetail_CountOverdueFromTheDisplayTimeZoneDate()
    {
        var (zoneId, today, vietnamToday) = OtherDayZone.Pick();
        _db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = zoneId });
        var created = await _sut.CreateAsync(Req(), 1, canReassignOwner: true);
        _db.Contracts.Find(created.Id)!.Status = ContractStatus.Signed;
        // Due on the earlier of the two dates: overdue only for the zone already past it.
        _db.ContractPaymentMilestones.Add(new ContractPaymentMilestone
        {
            ContractId = created.Id,
            Order = 1,
            Name = "Zone",
            PercentValue = 100,
            DueDate = today < vietnamToday ? today : vietnamToday,
        });
        await _db.SaveChangesAsync();
        var expected = today > vietnamToday ? 1 : 0;

        Assert.Equal(expected, (await _sut.ListAsync(1, true)).AllOverdueCount);
        Assert.Equal(expected, (await _sut.GetAsync(created.Id, 1, canSeeAll: true))!.OverduePaymentMilestoneCount);
    }

    [Fact]
    public async Task List_CountsEveryStatusAndOverdueTabIgnoringTheChosenTab()
    {
        await _sut.CreateAsync(Req(status: ContractStatus.Draft), 1, canReassignOwner: true);
        var late = await _sut.CreateAsync(Req(customerId: _customerB), 1, canReassignOwner: true);
        _db.Contracts.Find(late.Id)!.Status = ContractStatus.Signed;
        _db.ContractPaymentMilestones.Add(new ContractPaymentMilestone
        {
            ContractId = late.Id,
            Order = 1,
            Name = "Late",
            PercentValue = 100,
            DueDate = DateTime.UtcNow.Date.AddDays(-1),
        });
        await _db.SaveChangesAsync();

        var drafts = await _sut.ListAsync(1, true, status: ContractStatus.Draft);
        Assert.Single(drafts.Items);
        Assert.Equal(1, drafts.StatusCounts["Draft"]);
        Assert.Equal(1, drafts.StatusCounts["Signed"]);
        Assert.Equal(1, drafts.AllOverdueCount);

        var overdue = await _sut.ListAsync(1, true, overdueOnly: true);
        Assert.Equal(late.Id, Assert.Single(overdue.Items).Id);
        Assert.Equal(1, overdue.Total);
        Assert.Equal(2, overdue.StatusCounts.Values.Sum());

        // Other filters narrow the tab counts too.
        var otherCustomer = await _sut.ListAsync(1, true, customerId: _customerB);
        Assert.Equal(new[] { "Signed" }, otherCustomer.StatusCounts.Keys);
    }

    [Fact]
    public async Task List_OverdueOnlyCountsSignedContractsAndOpenedCollectionMilestones()
    {
        async Task<int> LateContractAsync(
            ContractStatus status,
            ContractDirection direction = ContractDirection.Upstream,
            DesignReviewStage? opensOn = null)
        {
            var created = await _sut.CreateAsync(Req(), 1, canReassignOwner: true);
            var contract = _db.Contracts.Find(created.Id)!;
            contract.Status = status;
            contract.Direction = direction;
            _db.ContractPaymentMilestones.Add(new ContractPaymentMilestone
            {
                ContractId = created.Id,
                Order = 1,
                Name = "Late",
                PercentValue = 100,
                DueDate = DateTime.UtcNow.Date.AddDays(-2),
                OpensOnDesignStage = opensOn,
            });
            await _db.SaveChangesAsync();
            return created.Id;
        }

        var draft = await LateContractAsync(ContractStatus.Draft);
        await LateContractAsync(ContractStatus.Cancelled);
        await LateContractAsync(ContractStatus.Signed, opensOn: DesignReviewStage.Concept);
        var running = await LateContractAsync(ContractStatus.InProgress);
        var downstreamDraft = await LateContractAsync(
            ContractStatus.Draft, ContractDirection.Downstream);
        var downstreamSigned = await LateContractAsync(
            ContractStatus.Signed, ContractDirection.Downstream);

        var overdue = await _sut.ListAsync(1, true, overdueOnly: true);

        Assert.Equal(
            new[] { running, downstreamSigned }.Order(),
            overdue.Items.Select(item => item.Id).Order());
        Assert.Equal(2, overdue.OverdueContractCount);
        Assert.Equal(2, overdue.AllOverdueCount);
        Assert.Equal(0, (await _sut.GetAsync(draft, 1, true))!.OverduePaymentMilestoneCount);
        Assert.Equal(0, (await _sut.GetAsync(downstreamDraft, 1, true))!.OverduePaymentMilestoneCount);
    }

    [Fact]
    public async Task List_InstalmentWithNothingLeftToCollectIsNotOverdue()
    {
        var created = await _sut.CreateAsync(Req(), 1, canReassignOwner: true);
        var contract = _db.Contracts.Find(created.Id)!;
        contract.Status = ContractStatus.Settled;
        // Settled below the first instalment, so the whole balance sits on the one not yet due.
        contract.SettlementValue = contract.Value * 0.4m;
        foreach (var (order, days) in new[] { (1, 1), (2, -2) })
            _db.ContractPaymentMilestones.Add(new ContractPaymentMilestone
            {
                ContractId = created.Id,
                Order = order,
                Name = $"Part {order}",
                PercentValue = 50,
                DueDate = DateTime.UtcNow.Date.AddDays(days),
            });
        await _db.SaveChangesAsync();

        var all = await _sut.ListAsync(1, true);
        var overdue = await _sut.ListAsync(1, true, overdueOnly: true);

        Assert.Equal(0, all.AllOverdueCount);
        Assert.Equal(0, all.OverdueContractCount);
        Assert.Equal(0, Assert.Single(all.Items).OverduePaymentMilestoneCount);
        Assert.Empty(overdue.Items);
        Assert.Equal(0, (await _sut.GetAsync(created.Id, 1, true))!.OverduePaymentMilestoneCount);
    }

    [Fact]
    public async Task List_CountsDueSoonOnlyForMoneyStillOwedOnSignedContracts()
    {
        var request = Req(value: 1_000m, end: new DateTime(2026, 9, 30), owner: 100);
        request.PaymentMilestones =
        [
            new ContractPaymentMilestoneRequest
            {
                Order = 1,
                Name = "Next collection",
                PercentValue = 100,
                DueDate = DateTime.UtcNow.Date.AddDays(10),
                Status = PaymentMilestoneStatus.Pending,
            },
        ];
        var created = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        var contract = _db.Contracts.Find(created.Id)!;
        async Task<int> DueSoonAsync(ContractStatus status)
        {
            contract.Status = status;
            await _db.SaveChangesAsync();
            return (await _sut.ListAsync(1, true, ownerUserId: 100)).DueSoonContractCount;
        }

        Assert.Equal(0, await DueSoonAsync(ContractStatus.Draft));
        Assert.Equal(1, await DueSoonAsync(ContractStatus.Signed));
        Assert.Equal(0, await DueSoonAsync(ContractStatus.Cancelled));
        Assert.Equal(1, await DueSoonAsync(ContractStatus.InProgress));
        Assert.Equal(1, await DueSoonAsync(ContractStatus.OnHold));
        Assert.Equal(0, await DueSoonAsync(ContractStatus.Liquidated));

        var today = DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone);
        var milestone = _db.ContractPaymentMilestones.Single();
        foreach (var (days, expected) in new[] { (0, 1), (30, 1), (31, 0) })
        {
            milestone.DueDate = today.AddDays(days);
            Assert.Equal(expected, await DueSoonAsync(ContractStatus.Signed));
        }

        milestone.DueDate = today.AddDays(10);
        milestone.OpensOnDesignStage = DesignReviewStage.Concept;
        Assert.Equal(0, await DueSoonAsync(ContractStatus.Signed));
        milestone.OpenedAt = DateTime.UtcNow;
        Assert.Equal(1, await DueSoonAsync(ContractStatus.Signed));
        contract.Direction = ContractDirection.Downstream;
        Assert.Equal(1, await DueSoonAsync(ContractStatus.Signed));
        Assert.Equal(0, await DueSoonAsync(ContractStatus.Draft));
        contract.Direction = ContractDirection.Upstream;
        contract.SettlementValue = 0m;
        Assert.Equal(0, await DueSoonAsync(ContractStatus.Settled));
    }

    [Fact]
    public async Task List_UsesCurrentValueAndExposesCollectionRisk()
    {
        var request = Req(value: 1_000m, end: new DateTime(2026, 9, 30), owner: 100);
        request.PaymentMilestones =
        [
            new ContractPaymentMilestoneRequest
            {
                Order = 1,
                Name = "Overdue collection",
                PercentValue = 40,
                DueDate = DateTime.UtcNow.Date.AddDays(-1),
                Status = PaymentMilestoneStatus.Pending,
            },
            new ContractPaymentMilestoneRequest
            {
                Order = 2,
                Name = "Next collection",
                PercentValue = 60,
                DueDate = DateTime.UtcNow.Date.AddDays(10),
                Status = PaymentMilestoneStatus.Pending,
            },
        ];
        var contract = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        await _sut.UpdateMilestoneStatusAsync(
            contract.Id, contract.PaymentMilestones[0].Id, PaymentMilestoneStatus.Requested,
            null, _accountantId, null, 1, true);
        _db.ContractAppendices.Add(new ContractAppendix
        {
            ContractId = contract.Id,
            VoNumber = 1,
            Title = "Approved change",
            Reason = "Scope increase",
            ValueDelta = 250m,
            Status = ContractAppendixStatus.Approved,
        });
        _db.Contracts.Find(contract.Id)!.Status = ContractStatus.Signed;
        await _db.SaveChangesAsync();

        var list = await _sut.ListAsync(
            1,
            true,
            ownerUserId: 100,
            endFrom: new DateTime(2026, 9, 1),
            endTo: new DateTime(2026, 9, 30),
            valueMin: 1_200m);

        var row = Assert.Single(list.Items);
        Assert.Equal(1_250m, row.CurrentValue);
        Assert.Equal(400m, row.NextPaymentAmount);
        Assert.Equal(1_000m, row.OutstandingScheduledAmount);
        Assert.Equal(1, row.OverduePaymentMilestoneCount);
        Assert.Equal(1_250m, list.TotalCurrentValue);
        Assert.Equal(1, list.OverdueContractCount);
        Assert.Equal(1, list.DueSoonContractCount);
    }

    [Fact]
    public async Task GetFilterOptions_ReturnsOnlyOptionsInCallerScope()
    {
        await _sut.CreateAsync(Req(owner: 100), 100, canReassignOwner: true);
        await _sut.CreateAsync(Req(customerId: _customerB, owner: 200), 200, canReassignOwner: true);

        var options = await _sut.GetFilterOptionsAsync(100, canSeeAll: false, ContractDirection.Upstream);

        Assert.Single(options.Owners);
        Assert.Equal(100, options.Owners[0].Id);
        Assert.Single(options.Customers);
        Assert.Equal(_customerA, options.Customers[0].Id);
        Assert.Single(options.Projects);
        Assert.Equal(_projectA, options.Projects[0].Id);
    }

    [Fact]
    public async Task List_SignedToFilter_IsEndOfDayInclusive()
    {
        // Row signed later on the same UTC day the caller filtered up to.
        await _sut.CreateAsync(Req(signed: new DateTime(2026, 6, 15, 22, 30, 0, DateTimeKind.Utc)), 1, canReassignOwner: true);
        // Row signed the next day — should be excluded.
        await _sut.CreateAsync(Req(customerId: _customerB, signed: new DateTime(2026, 6, 16, 0, 0, 0, DateTimeKind.Utc)), 1, canReassignOwner: true);

        var upToJune15 = await _sut.ListAsync(1, true, signedTo: new DateTime(2026, 6, 15));
        Assert.Single(upToJune15.Items);
        Assert.Equal(new DateTime(2026, 6, 15, 22, 30, 0, DateTimeKind.Utc), upToJune15.Items[0].SignedDate!.Value);
    }

    [Fact]
    public async Task List_SearchMatchesContractNumberOrCustomerName()
    {
        await _sut.CreateAsync(Req(number: "HD-FIND-001"), 1, canReassignOwner: true);
        await _sut.CreateAsync(Req(customerId: _customerB, number: "HD-OTHER"), 1, canReassignOwner: true);

        var byNumber = await _sut.ListAsync(1, true, search: "FIND");
        Assert.Single(byNumber.Items);

        var byCustomer = await _sut.ListAsync(1, true, search: "Customer B");
        Assert.Single(byCustomer.Items);
        Assert.Equal("Customer B", byCustomer.Items[0].CustomerName);
    }

    [Fact]
    public async Task List_SearchMatchesCustomerTaxId()
    {
        _db.Customers.Single(c => c.Id == _customerA).TaxId = "0312345678";
        _db.SaveChanges();
        await _sut.CreateAsync(Req(number: "HD-TAX-A"), 1, canReassignOwner: true);
        await _sut.CreateAsync(Req(customerId: _customerB, number: "HD-TAX-B"), 1, canReassignOwner: true);

        var byTaxId = await _sut.ListAsync(1, true, search: "0312345");

        Assert.Equal("HD-TAX-A", Assert.Single(byTaxId.Items).ContractNumber);
    }

    [Fact]
    public async Task List_AppliesRequestedSortAndStablePagination()
    {
        var low = await _sut.CreateAsync(
            Req(number: "HD-SORT-LOW", value: 100), 1, canReassignOwner: true);
        var high = await _sut.CreateAsync(
            Req(customerId: _customerB, number: "HD-SORT-HIGH", value: 900),
            1,
            canReassignOwner: true);

        var firstPage = await _sut.ListAsync(
            1,
            true,
            page: 1,
            pageSize: 1,
            sortBy: "value",
            sortDirection: "asc");
        var secondPage = await _sut.ListAsync(
            1,
            true,
            page: 2,
            pageSize: 1,
            sortBy: "value",
            sortDirection: "asc");

        Assert.Equal(2, firstPage.Total);
        Assert.Equal(low.Id, Assert.Single(firstPage.Items).Id);
        Assert.Equal(high.Id, Assert.Single(secondPage.Items).Id);
    }

    // ---------------- Update / Delete ----------------

    [Fact]
    public async Task Update_SalesCannotEditOtherOwnersRow()
    {
        var owned = await _sut.CreateAsync(Req(owner: 100), 100, canReassignOwner: true);
        var result = await _sut.UpdateAsync(owned.Id, Req(owner: 100, status: ContractStatus.Signed), callerUserId: 200, canSeeAll: false, canReassignOwner: false);
        Assert.Null(result);

        var forbidden = await _sut.GetAsync(owned.Id, callerUserId: 200, canSeeAll: false);
        Assert.Null(forbidden);
    }

    [Fact]
    public async Task Update_SalesCannotReassignOwner()
    {
        var owned = await _sut.CreateAsync(Req(owner: 100), 100, canReassignOwner: true);
        var req = Req(owner: 999);
        var result = await _sut.UpdateAsync(owned.Id, req, callerUserId: 100, canSeeAll: false, canReassignOwner: false);
        Assert.NotNull(result);
        // Owner unchanged — the request-supplied owner is ignored for sales.
        Assert.Equal(100, result!.OwnerUserId);
    }

    [Fact]
    public async Task Update_ManagerCanReassignOwner()
    {
        var owned = await _sut.CreateAsync(Req(owner: 100), 100, canReassignOwner: true);
        var req = Req(owner: 999);
        var result = await _sut.UpdateAsync(owned.Id, req, callerUserId: 1, canSeeAll: true, canReassignOwner: true);
        Assert.NotNull(result);
        Assert.Equal(999, result!.OwnerUserId);
    }

    [Fact]
    public async Task Update_ManagerChangingCustomer_InheritsNewCustomerOwner()
    {
        var customer = await _db.Customers.FindAsync(_customerB);
        customer!.OwnerUserId = 456;
        await _db.SaveChangesAsync();
        var contract = await _sut.CreateAsync(Req(owner: 100), 1, canReassignOwner: true);

        var result = await _sut.UpdateAsync(
            contract.Id,
            Req(customerId: _customerB),
            callerUserId: 1,
            canSeeAll: true,
            canReassignOwner: true);

        Assert.NotNull(result);
        Assert.Equal(456, result!.OwnerUserId);
    }

    [Fact]
    public async Task Update_DuplicateNumberThrows()
    {
        await _sut.CreateAsync(Req(number: "HD-A"), 1, canReassignOwner: true);
        var b = await _sut.CreateAsync(Req(customerId: _customerB, number: "HD-B"), 1, canReassignOwner: true);

        var req = Req(customerId: _customerB, number: "HD-A");
        await Assert.ThrowsAsync<ContractDuplicateNumberException>(
            () => _sut.UpdateAsync(b.Id, req, 1, canSeeAll: true, canReassignOwner: true));
    }

    [Fact]
    public async Task Update_ProjectChange_MovesAttachmentAndAppendixSidecars()
    {
        var oldProject = new OperationalProject { Code = "OP-C-OLD", Name = "Old", CustomerId = _customerA };
        var newProject = new OperationalProject { Code = "OP-C-NEW", Name = "New", CustomerId = _customerA };
        _db.OperationalProjects.AddRange(oldProject, newProject);
        await _db.SaveChangesAsync();
        var create = Req(number: "HD-MOVE");
        create.QuoteId = null;
        create.OperationalProjectId = oldProject.Id;
        var contract = await _sut.CreateAsync(create, 1, canReassignOwner: true);
        var attachment = new ContractAttachment
        {
            ContractId = contract.Id,
            FilePath = "/files/contracts/attachment.pdf",
            OriginalFileName = "attachment.pdf",
        };
        var appendix = new ContractAppendix
        {
            ContractId = contract.Id,
            VoNumber = 1,
            Title = "Move appendix",
            Reason = "Project changed",
            FilePath = "/files/contracts/appendix.pdf",
        };
        _db.AddRange(attachment, appendix);
        await _db.SaveChangesAsync();
        var update = Req(number: contract.ContractNumber);
        update.QuoteId = null;
        update.OperationalProjectId = newProject.Id;

        await _sut.UpdateAsync(contract.Id, update, 1, canSeeAll: true, canReassignOwner: true);

        _projectDocuments.Verify(staging => staging.StageExistingManagedFilesMoveAsync(
            oldProject.Id, newProject.Id,
            It.Is<IReadOnlyCollection<ProjectDocumentMoveDescriptor>>(files => files.Count == 2 &&
                files.Any(file => file.SourceEntityType == nameof(ContractAttachment) &&
                    file.SourceSlot == "file" && file.SourceRecordId == attachment.Id) &&
                files.Any(file => file.SourceEntityType == nameof(ContractAppendix) &&
                    file.SourceSlot == "file" && file.SourceRecordId == appendix.Id) &&
                files.All(file => file.Category == ProjectDocumentCategory.FinanceContracts &&
                    file.ContractId == contract.Id)),
            1, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Update_ProjectChange_WithLinkedDesignProject_Throws()
    {
        var create = Req(number: "HD-DESIGN-LINK");
        create.QuoteId = null;
        var contract = await _sut.CreateAsync(create, 1, canReassignOwner: true);
        var otherProject = new OperationalProject
        {
            Code = "OP-DESIGN-OTHER",
            Name = "Other design project root",
            CustomerId = _customerA,
        };
        _db.OperationalProjects.Add(otherProject);
        await _db.SaveChangesAsync();
        _db.DesignProjects.Add(new DesignProject
        {
            ProjectCode = "DP-CONTRACT-LINK",
            Name = "Linked design project",
            CustomerId = _customerA,
            ContractId = contract.Id,
            OperationalProjectId = _projectA,
        });
        await _db.SaveChangesAsync();
        var update = Req(number: contract.ContractNumber);
        update.QuoteId = null;
        update.OperationalProjectId = otherProject.Id;

        var exception = await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.UpdateAsync(contract.Id, update, 1, canSeeAll: true, canReassignOwner: true));

        Assert.Contains("Dự án thiết kế", exception.Message);
        Assert.Equal(_projectA, (await _db.Contracts.FindAsync(contract.Id))!.OperationalProjectId);
    }

    [Fact]
    public async Task Update_ProjectChange_WithLegacyUnassignedDesignProject_Throws()
    {
        var contract = await _sut.CreateAsync(Req(number: "HD-LEGACY-DESIGN"), 1, canReassignOwner: true);
        var otherProject = new OperationalProject
        {
            Code = "OP-LEGACY-TARGET",
            Name = "Legacy target project",
            CustomerId = _customerA,
        };
        _db.OperationalProjects.Add(otherProject);
        await _db.SaveChangesAsync();
        _db.DesignProjects.Add(new DesignProject
        {
            ProjectCode = "DP-LEGACY-UNASSIGNED",
            Name = "Legacy unassigned design project",
            CustomerId = _customerA,
            ContractId = contract.Id,
            OperationalProjectId = null,
        });
        await _db.SaveChangesAsync();
        var update = Req(number: contract.ContractNumber);
        update.OperationalProjectId = otherProject.Id;

        await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.UpdateAsync(contract.Id, update, 1, canSeeAll: true, canReassignOwner: true));

        Assert.Equal(_projectA, (await _db.Contracts.FindAsync(contract.Id))!.OperationalProjectId);
    }

    [Fact]
    public async Task Update_ProjectChange_WithProcurementLine_Throws()
    {
        var contract = await _sut.CreateAsync(Req(number: "HD-PROCUREMENT-LINK"), 1, canReassignOwner: true);
        var otherProject = new OperationalProject
        {
            Code = "OP-PROC-OTHER",
            Name = "Other procurement project root",
            CustomerId = _customerA,
        };
        _db.OperationalProjects.Add(otherProject);
        await _db.SaveChangesAsync();
        _db.ContractLines.Add(new ContractLine
        {
            ContractId = contract.Id,
            ProjectBoqLineId = 999,
            ProcurementOwnerUserId = 1,
            Quantity = 1,
            NegotiatedUnitPrice = 100,
        });
        await _db.SaveChangesAsync();
        var update = Req(number: contract.ContractNumber);
        update.OperationalProjectId = otherProject.Id;

        var exception = await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.UpdateAsync(contract.Id, update, 1, canSeeAll: true, canReassignOwner: true));

        Assert.Contains("dòng mua sắm", exception.Message);
        Assert.Equal(_projectA, (await _db.Contracts.FindAsync(contract.Id))!.OperationalProjectId);
    }

    [Fact]
    public async Task Delete_SalesCanOnlyDeleteOwnRows()
    {
        var owned = await _sut.CreateAsync(Req(owner: 100), 100, canReassignOwner: true);
        var attachmentPath = CreateManagedFile("attachment.pdf");
        var appendixPath = CreateManagedFile("appendix.pdf");
        _db.ContractAttachments.Add(new ContractAttachment
        {
            ContractId = owned.Id,
            FilePath = attachmentPath,
            OriginalFileName = "attachment.pdf",
        });
        _db.ContractAppendices.Add(new ContractAppendix
        {
            ContractId = owned.Id,
            VoNumber = 1,
            Title = "Appendix",
            Reason = "Test cleanup",
            ValueDelta = 1,
            FilePath = appendixPath,
        });
        await _db.SaveChangesAsync();

        Assert.False(await _sut.DeleteAsync(owned.Id, callerUserId: 200, canSeeAll: false));
        Assert.True(File.Exists(FullPath(attachmentPath)));
        Assert.True(File.Exists(FullPath(appendixPath)));
        Assert.True(await _sut.DeleteAsync(owned.Id, callerUserId: 100, canSeeAll: false));
        Assert.False(File.Exists(FullPath(attachmentPath)));
        Assert.False(File.Exists(FullPath(appendixPath)));
    }

    private string CreateManagedFile(string fileName)
    {
        var relativePath = $"/files/contracts/{fileName}";
        File.WriteAllText(FullPath(relativePath), "contract file");
        return relativePath;
    }

    private string FullPath(string relativePath) =>
        Path.Combine(_contentRoot, "wwwroot", relativePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

    // ---------------- Payment milestones (NIH-103) ----------------

    private static ContractPaymentMilestoneRequest Milestone(int order, decimal percent, string? name = null) =>
        new()
        {
            Order = order,
            Name = name ?? $"Đợt {order}",
            PercentValue = percent,
            Status = PaymentMilestoneStatus.Pending,
        };

    [Fact]
    public async Task Create_WithMilestonesSumming100_PersistsAndComputesAmount()
    {
        var req = Req(value: 1_000_000_000m);
        req.PaymentMilestones = new()
        {
            Milestone(1, 30m, "Tạm ứng"),
            Milestone(2, 60m, "Nghiệm thu giai đoạn"),
            Milestone(3, 10m, "Quyết toán"),
        };

        var result = await _sut.CreateAsync(req, 1, canReassignOwner: true);

        Assert.Equal(3, result.PaymentMilestones.Count);
        Assert.Equal(300_000_000m, result.PaymentMilestones[0].Amount);
        Assert.Equal(600_000_000m, result.PaymentMilestones[1].Amount);
        Assert.Equal(100_000_000m, result.PaymentMilestones[2].Amount);
        Assert.Equal(new[] { 1, 2, 3 }, result.PaymentMilestones.Select(m => m.Order));
    }

    [Fact]
    public async Task Create_NonPendingMilestoneThrows()
    {
        var req = Req(value: 100m);
        var milestone = Milestone(1, 100m, "Paid in full");
        milestone.Status = PaymentMilestoneStatus.Paid;
        milestone.ActualPaymentDate = new DateTime(2026, 8, 30, 12, 30, 0, DateTimeKind.Utc);
        milestone.ResponsibleAccountantUserId = _accountantId;
        req.PaymentMilestones = new() { milestone };

        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(req, 1, canReassignOwner: true));
        Assert.Empty(_db.Contracts);
    }

    [Fact]
    public async Task Create_PaidMilestoneWithoutActualPaymentDateThrows()
    {
        var req = Req(value: 100m);
        var milestone = Milestone(1, 100m, "Paid in full");
        milestone.Status = PaymentMilestoneStatus.Paid;
        req.PaymentMilestones = new() { milestone };

        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(req, 1, canReassignOwner: true));
        Assert.Empty(_db.Contracts);
        Assert.Empty(_db.ContractPaymentMilestones);
    }

    [Fact]
    public async Task Create_MilestonePercentsMustSumTo100()
    {
        var req = Req();
        req.PaymentMilestones = new() { Milestone(1, 40m), Milestone(2, 40m) };
        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(req, 1, canReassignOwner: true));
    }

    [Fact]
    public async Task Create_MilestoneDuplicateOrderThrows()
    {
        var req = Req();
        req.PaymentMilestones = new() { Milestone(1, 50m), Milestone(1, 50m) };
        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.CreateAsync(req, 1, canReassignOwner: true));
    }

    [Fact]
    public async Task Create_EmptyMilestonesListIsAllowed_AndPersistsNothing()
    {
        var req = Req();
        req.PaymentMilestones = new List<ContractPaymentMilestoneRequest>();
        var result = await _sut.CreateAsync(req, 1, canReassignOwner: true);
        Assert.Empty(result.PaymentMilestones);
    }

    [Fact]
    public async Task Update_NullMilestonesLeavesExistingScheduleUntouched()
    {
        var initial = Req(value: 100m);
        initial.PaymentMilestones = new() { Milestone(1, 100m, "Full") };
        var contract = await _sut.CreateAsync(initial, 1, canReassignOwner: true);
        Assert.Single(contract.PaymentMilestones);
        var persistedMilestone = await _db.ContractPaymentMilestones.FindAsync(contract.PaymentMilestones[0].Id);
        persistedMilestone!.Status = PaymentMilestoneStatus.Paid;
        persistedMilestone.ActualPaymentDate = null;
        await _db.SaveChangesAsync();

        var update = Req(value: 100m);
        update.PaymentMilestones = null; // null → preserve
        var refreshed = await _sut.UpdateAsync(contract.Id, update, 1, canSeeAll: true, canReassignOwner: true);
        Assert.NotNull(refreshed);
        Assert.Single(refreshed!.PaymentMilestones);
        Assert.Equal(PaymentMilestoneStatus.Paid, refreshed.PaymentMilestones[0].Status);
        Assert.Null(refreshed.PaymentMilestones[0].ActualPaymentDate);
    }

    [Fact]
    public async Task Update_EmptyMilestonesListWipesTheSchedule()
    {
        var initial = Req();
        initial.PaymentMilestones = new() { Milestone(1, 100m, "Full") };
        var contract = await _sut.CreateAsync(initial, 1, canReassignOwner: true);

        var update = Req();
        update.PaymentMilestones = new List<ContractPaymentMilestoneRequest>();
        var refreshed = await _sut.UpdateAsync(contract.Id, update, 1, canSeeAll: true, canReassignOwner: true);
        Assert.NotNull(refreshed);
        Assert.Empty(refreshed!.PaymentMilestones);
    }

    [Fact]
    public async Task Update_ReplacementMilestoneListSwapsRows()
    {
        var initial = Req();
        initial.PaymentMilestones = new() { Milestone(1, 100m, "Full") };
        var contract = await _sut.CreateAsync(initial, 1, canReassignOwner: true);

        var update = Req();
        update.PaymentMilestones = new()
        {
            Milestone(1, 50m, "First"),
            Milestone(2, 50m, "Second"),
        };
        var refreshed = await _sut.UpdateAsync(contract.Id, update, 1, canSeeAll: true, canReassignOwner: true);
        Assert.NotNull(refreshed);
        Assert.Equal(2, refreshed!.PaymentMilestones.Count);
        Assert.Equal("First", refreshed.PaymentMilestones[0].Name);
        Assert.Equal("Second", refreshed.PaymentMilestones[1].Name);
    }

    [Fact]
    public async Task Update_ExistingMilestonePreservesIdentityAndStatusHistory()
    {
        var initial = Req();
        initial.PaymentMilestones = [Milestone(1, 100m, "Original")];
        var contract = await _sut.CreateAsync(initial, 1, canReassignOwner: true);
        var milestoneId = contract.PaymentMilestones.Single().Id;
        await _sut.UpdateMilestoneStatusAsync(
            contract.Id, milestoneId, PaymentMilestoneStatus.Requested, null,
            _accountantId, "Requested", 1, true);

        var persisted = (await _sut.GetAsync(contract.Id, 1, true))!.PaymentMilestones.Single();
        var update = Req();
        update.PaymentMilestones =
        [
            new ContractPaymentMilestoneRequest
            {
                Id = milestoneId,
                Order = 1,
                Name = "Updated",
                PercentValue = 100m,
                DueDate = new DateTime(2026, 9, 30),
                Status = persisted.Status,
                ResponsibleAccountantUserId = persisted.ResponsibleAccountantUserId,
                RequestedAt = persisted.RequestedAt,
            },
        ];

        var refreshed = await _sut.UpdateAsync(
            contract.Id, update, 1, canSeeAll: true, canReassignOwner: true);

        Assert.Equal(milestoneId, refreshed!.PaymentMilestones.Single().Id);
        Assert.Equal("Updated", refreshed.PaymentMilestones.Single().Name);
        Assert.Single(_db.ContractPaymentMilestoneEvents.Where(
            item => item.ContractPaymentMilestoneId == milestoneId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChangedShareOrOrderOrCollection_DiscardsUnsentPaymentDemandsOnly(bool reorderOnly)
    {
        var initial = Req();
        initial.PaymentMilestones = [Milestone(1, 40m, "First"), Milestone(2, 60m, "Second")];
        var contract = await _sut.CreateAsync(initial, 1, canReassignOwner: true);
        var first = contract.PaymentMilestones.Single(item => item.Order == 1);
        var second = contract.PaymentMilestones.Single(item => item.Order == 2);
        PaymentDemandDocument Demand(int milestoneId, PaymentDemandKind kind, DateTime? sent = null) => new()
        {
            ContractPaymentMilestoneId = milestoneId,
            Kind = kind,
            FileName = "demand.docx",
            Content = [1],
            SentDate = sent,
        };
        _db.PaymentDemandDocuments.AddRange(
            Demand(first.Id, PaymentDemandKind.Notice), Demand(first.Id, PaymentDemandKind.Letter, DateTime.Today));
        await _db.SaveChangesAsync();

        var update = Req();
        update.PaymentMilestones = [.. new[] { first, second }.Select(item => new ContractPaymentMilestoneRequest
        {
            Id = item.Id,
            Order = reorderOnly ? 3 - item.Order : item.Order,
            Name = item.Name,
            Status = item.Status,
            DueDate = item.DueDate,
            PercentValue = reorderOnly ? item.PercentValue : 50m,
        })];
        await _sut.UpdateAsync(contract.Id, update, 1, canSeeAll: true, canReassignOwner: true);
        Assert.Equal(PaymentDemandKind.Letter, Assert.Single(_db.PaymentDemandDocuments).Kind);

        _db.PaymentDemandDocuments.Add(Demand(second.Id, PaymentDemandKind.Notice));
        await _db.SaveChangesAsync();
        await AsDownstreamAsync(contract.Id);
        await _sut.UpdateMilestoneStatusAsync(
            contract.Id, first.Id, PaymentMilestoneStatus.Paid, DateTime.Today, _accountantId, null, 1, true);
        Assert.Equal(PaymentDemandKind.Letter, Assert.Single(_db.PaymentDemandDocuments).Kind);
    }

    [Fact]
    public async Task OverdueUnrequested_CountsSaleContractsOnly()
    {
        var initial = Req();
        initial.PaymentMilestones = [Milestone(1, 100m, "Late")];
        var contract = await _sut.CreateAsync(initial, 1, canReassignOwner: true);
        var entity = _db.Contracts.Single(item => item.Id == contract.Id);
        entity.Status = ContractStatus.Signed;
        _db.ContractPaymentMilestones.Single(item => item.ContractId == contract.Id).DueDate =
            DateTime.Today.AddDays(-5);
        await _db.SaveChangesAsync();
        Assert.Equal(1, (await _sut.GetAsync(contract.Id, 1, true))!.OverdueUnrequestedCount);

        entity.Direction = ContractDirection.Downstream;
        await _db.SaveChangesAsync();
        Assert.Equal(0, (await _sut.GetAsync(contract.Id, 1, true))!.OverdueUnrequestedCount);
    }

    [Fact]
    public async Task Update_CannotDeleteProcessedMilestone()
    {
        var initial = Req();
        initial.PaymentMilestones = [Milestone(1, 100m)];
        var contract = await _sut.CreateAsync(initial, 1, canReassignOwner: true);
        await _sut.UpdateMilestoneStatusAsync(
            contract.Id, contract.PaymentMilestones.Single().Id,
            PaymentMilestoneStatus.Requested, null, _accountantId, null, 1, true);
        var update = Req();
        update.PaymentMilestones = [];

        await Assert.ThrowsAsync<ContractValidationException>(() => _sut.UpdateAsync(
            contract.Id, update, 1, canSeeAll: true, canReassignOwner: true));

        Assert.Single(_db.ContractPaymentMilestones);
        Assert.Single(_db.ContractPaymentMilestoneEvents);
    }

    [Fact]
    public async Task Update_CannotDeleteMilestoneReferencedByPaymentRequest()
    {
        var initial = Req();
        initial.PaymentMilestones = [Milestone(1, 100m)];
        var contract = await _sut.CreateAsync(initial, 1, canReassignOwner: true);
        var milestoneId = contract.PaymentMilestones.Single().Id;
        _db.PaymentRequests.Add(new PaymentRequest
        {
            Code = "PAY-CONTRACT-MILESTONE",
            ContractId = contract.Id,
            VendorId = 1,
            ContractPaymentMilestoneId = milestoneId,
            SupplierInvoiceNumber = "INV-CONTRACT-MILESTONE",
            InvoiceDate = new DateOnly(2026, 9, 1),
            InvoiceAmount = 100m,
            ReceivedAt = DateTime.UtcNow,
            AssignedAccountantUserId = _accountantId,
            CreatedByUserId = _accountantId,
        });
        await _db.SaveChangesAsync();
        var update = Req();
        update.PaymentMilestones = [];

        await Assert.ThrowsAsync<ContractValidationException>(() => _sut.UpdateAsync(
            contract.Id, update, 1, canSeeAll: true, canReassignOwner: true));

        Assert.Single(_db.ContractPaymentMilestones);
        Assert.Equal(milestoneId, _db.PaymentRequests.Single().ContractPaymentMilestoneId);
    }

    [Fact]
    public async Task Update_InvalidMilestones_DoesNotMutateContractHeader()
    {
        var contract = await _sut.CreateAsync(Req(value: 100m), 1, canReassignOwner: true);
        var update = Req(value: 999m);
        update.PaymentMilestones = new() { Milestone(1, 40m), Milestone(2, 40m) };

        await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.UpdateAsync(contract.Id, update, 1, canSeeAll: true, canReassignOwner: true));

        _db.ChangeTracker.Clear();
        var persisted = await _db.Contracts.FindAsync(contract.Id);
        Assert.NotNull(persisted);
        Assert.Equal(100m, persisted!.Value);
    }

    [Fact]
    public async Task Delete_ContractCascadesToMilestones()
    {
        var req = Req();
        req.PaymentMilestones = new() { Milestone(1, 100m, "Full") };
        var contract = await _sut.CreateAsync(req, 1, canReassignOwner: true);
        Assert.Single(_db.ContractPaymentMilestones);

        Assert.True(await _sut.DeleteAsync(contract.Id, 1, canSeeAll: true));
        Assert.Empty(_db.ContractPaymentMilestones);
    }

    private async Task AddSignedScanAsync(int contractId)
    {
        _db.ContractAttachments.Add(new ContractAttachment
        {
            ContractId = contractId,
            Kind = ContractAttachmentKind.SignedScan,
            FilePath = "/files/contracts/nicon-hop-dong-da-ky.pdf",
            OriginalFileName = "nicon-hop-dong-da-ky.pdf",
            ContentType = "application/pdf",
            FileSize = 1,
        });
        await _db.SaveChangesAsync();
    }

    /// <summary>A sale contract is signed only after the internal review approves it.</summary>
    private async Task ApproveReviewAsync(int contractId)
    {
        (await _db.Contracts.FindAsync(contractId))!.Status = ContractStatus.Approved;
        await _db.SaveChangesAsync();
    }

    // ---------------- State transitions (NIH-104) ----------------

    [Fact]
    public async Task Transition_TheOwningSalespersonSigns_AnotherSalespersonCannot()
    {
        // The salesperson who owns the sale signs it through the owner rule, without see-all;
        // a colleague without see-all cannot reach it at all.
        (await _db.Customers.FindAsync(_customerA))!.OwnerUserId = 100;
        await _db.SaveChangesAsync();
        var contract = await _sut.CreateAsync(Req(owner: 100), 100, canReassignOwner: false);
        await AddSignedScanAsync(contract.Id);
        await ApproveReviewAsync(contract.Id);

        Assert.Null(await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 200, canSeeAll: false));
        _db.ChangeTracker.Clear();
        Assert.Equal(ContractStatus.Approved, (await _db.Contracts.FindAsync(contract.Id))!.Status);

        var signed = await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 100, canSeeAll: false);
        Assert.Equal(ContractStatus.Signed, signed!.Status);
    }

    [Fact]
    public async Task Transition_ToSigned_StampsTheDisplayTimeZoneDate()
    {
        var (zoneId, today, _) = OtherDayZone.Pick();
        _db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = zoneId });
        var contract = await _sut.CreateAsync(Req(), 1, canReassignOwner: true);
        await AddSignedScanAsync(contract.Id);
        await ApproveReviewAsync(contract.Id);

        var signed = await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true);

        Assert.Equal(today, signed!.SignedDate);
    }

    [Fact]
    public async Task Transition_SaleContractFromDraftToSigned_NeedsTheReviewApproved()
    {
        // NICON approval matrix (PRD v2 section 4): a sale contract is checked and approved first.
        var contract = await _sut.CreateAsync(Req(), 1, canReassignOwner: true);
        await AddSignedScanAsync(contract.Id);

        var error = await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true));

        Assert.Equal("CONTRACT_REVIEW_REQUIRED", error.Code);
        _db.ChangeTracker.Clear();
        Assert.Equal(ContractStatus.Draft, (await _db.Contracts.FindAsync(contract.Id))!.Status);
    }

    [Fact]
    public async Task Update_ASignedPurchaseContract_CannotBecomeASaleContract()
    {
        // If a signed purchase contract could switch to a sale contract, a sale contract would skip
        // the review that PRD v2 section 4 requires.
        var supplier = new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = "SUP-DIRECTION-LOCK",
            CompanyName = "Direction locked supplier",
            VendorType = VendorType.Supplier,
            IsActive = true,
        };
        _db.Vendors.Add(supplier);
        await _db.SaveChangesAsync();
        var request = Req();
        request.Direction = ContractDirection.Downstream;
        request.Type = ContractType.Supply;
        request.VendorId = supplier.Id;
        request.QuoteId = null;
        var created = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        await AddSignedScanAsync(created.Id);
        await ApproveReviewAsync(created.Id);
        var signed = await _sut.TransitionStatusAsync(created.Id, ContractStatus.Signed, 1, canSeeAll: true);
        Assert.Equal(ContractStatus.Signed, signed!.Status);

        request.Status = ContractStatus.Signed;
        request.Direction = ContractDirection.Upstream;
        request.Type = ContractType.DesignAndBuild;
        request.VendorId = null;
        request.RowVersion = signed.RowVersion;
        var error = await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.UpdateAsync(created.Id, request, 1, canSeeAll: true, canReassignOwner: true));

        Assert.Equal("CONTRACT_DIRECTION_LOCKED", error.Code);
        _db.ChangeTracker.Clear();
        Assert.Equal(ContractDirection.Downstream, (await _db.Contracts.FindAsync(created.Id))!.Direction);
    }

    [Theory]
    [InlineData(true, false, "CONTRACT_DOWNSTREAM_DRAFT_ONLY")]
    [InlineData(false, false, "CONTRACT_REVIEWED_TERMS_LOCKED")]
    [InlineData(false, true, "CONTRACT_REVIEWED_TERMS_LOCKED")]
    public async Task Update_ASignedPurchaseContract_KeepsTheReviewedValueAndVendor(
        bool downstreamOnly, bool changeVendor, string code)
    {
        var supplier = new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = "SUP-TERMS-LOCK",
            CompanyName = "Terms locked supplier",
            VendorType = VendorType.Supplier,
            IsActive = true,
        };
        var replacement = new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = "SUP-TERMS-REPLACEMENT",
            CompanyName = "Replacement supplier",
            VendorType = VendorType.Supplier,
            IsActive = true,
        };
        _db.Vendors.AddRange(supplier, replacement);
        await _db.SaveChangesAsync();
        var request = Req();
        request.Direction = ContractDirection.Downstream;
        request.Type = ContractType.Supply;
        request.VendorId = supplier.Id;
        request.QuoteId = null;
        var created = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        await AddSignedScanAsync(created.Id);
        await ApproveReviewAsync(created.Id);
        var signed = await _sut.TransitionStatusAsync(created.Id, ContractStatus.Signed, 1, canSeeAll: true);

        request.Status = ContractStatus.Signed;
        if (changeVendor) request.VendorId = replacement.Id;
        else request.Value *= 100;
        request.RowVersion = signed!.RowVersion;
        var error = await Assert.ThrowsAsync<ContractValidationException>(() => _sut.UpdateAsync(
            created.Id, request, 1, canSeeAll: true, canReassignOwner: true, downstreamOnly: downstreamOnly));

        Assert.Equal(code, error.Code);
        _db.ChangeTracker.Clear();
        var stored = (await _db.Contracts.FindAsync(created.Id))!;
        Assert.Equal(created.Value, stored.Value);
        Assert.Equal(supplier.Id, stored.VendorId);
    }

    [Fact]
    public async Task Transition_ApprovedToSigned_StampsSignedDateWhenMissing()
    {
        var contract = await _sut.CreateAsync(Req(), 1, canReassignOwner: true);
        await AddSignedScanAsync(contract.Id);
        await ApproveReviewAsync(contract.Id);
        Assert.Null(contract.SignedDate);

        var updated = await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true);
        Assert.NotNull(updated);
        Assert.Equal(ContractStatus.Signed, updated!.Status);
        Assert.NotNull(updated.SignedDate);
    }

    private async Task<ContractResponse> SignSaleContractAsync(DateTime start, DateTime end)
    {
        var contract = await _sut.CreateAsync(
            Req(signed: start, start: start, end: end), 1, canReassignOwner: true);
        await AddSignedScanAsync(contract.Id);
        await ApproveReviewAsync(contract.Id);
        return (await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true))!;
    }

    private async Task<Opportunity> SignAndReadOpportunityAsync(
        decimal contractValue, Action<Opportunity>? prepare = null)
    {
        var request = Req(value: contractValue);
        var contract = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        var opportunityId = (await _db.Contracts.AsNoTracking().SingleAsync(c => c.Id == contract.Id)).OpportunityId!.Value;
        var opportunity = await _db.Opportunities.SingleAsync(o => o.Id == opportunityId);
        prepare?.Invoke(opportunity);
        await _db.SaveChangesAsync();
        await AddSignedScanAsync(contract.Id);
        await ApproveReviewAsync(contract.Id);
        await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true);
        _db.ChangeTracker.Clear();
        return await _db.Opportunities.AsNoTracking().SingleAsync(o => o.Id == opportunityId);
    }

    [Fact]
    public async Task Transition_Signing_FillsAnEmptyOpportunityValueFromTheContract()
    {
        var opportunity = await SignAndReadOpportunityAsync(630_864_720m, o => o.EstimatedValue = 0);

        Assert.Equal(OpportunityStage.Won, opportunity.Stage);
        Assert.Equal(630_864_720m, opportunity.EstimatedValue);
        Assert.Equal((await _db.Contracts.AsNoTracking().FirstAsync()).Currency, opportunity.Currency);
        Assert.Contains(await _db.OpportunityActivities.AsNoTracking()
            .Where(a => a.OpportunityId == opportunity.Id).Select(a => a.Content).ToListAsync(),
            content => content.Contains("giá trị", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Transition_Signing_KeepsAValueTheSalesPersonTyped()
    {
        var opportunity = await SignAndReadOpportunityAsync(630_864_720m, o => o.EstimatedValue = 500_000_000m);

        Assert.Equal(500_000_000m, opportunity.EstimatedValue);
    }

    [Fact]
    public async Task Transition_Signing_FillsTheValueOfAnOpportunityThatIsAlreadyWon()
    {
        var opportunity = await SignAndReadOpportunityAsync(42_000_000m, o =>
        {
            o.Stage = OpportunityStage.Won;
            o.EstimatedValue = 0;
        });

        Assert.Equal(42_000_000m, opportunity.EstimatedValue);
    }

    [Fact]
    public async Task Transition_SigningASaleContract_SetsTheProjectDatesFromTheContracts()
    {
        await SignSaleContractAsync(new DateTime(2026, 11, 15), new DateTime(2027, 2, 15));
        _db.ChangeTracker.Clear();
        var project = await _db.OperationalProjects.FindAsync(_projectA);
        Assert.Equal(new DateTime(2026, 11, 15), project!.StartDate);
        Assert.Equal(new DateTime(2027, 2, 15), project.EndDate);

        await SignSaleContractAsync(new DateTime(2026, 12, 1), new DateTime(2027, 4, 30));
        _db.ChangeTracker.Clear();
        project = await _db.OperationalProjects.FindAsync(_projectA);
        Assert.Equal(new DateTime(2026, 11, 15), project!.StartDate);
        Assert.Equal(new DateTime(2027, 4, 30), project.EndDate);
    }

    [Fact]
    public async Task Update_ChangingTheEndOfASignedSaleContract_MovesTheProjectEnd()
    {
        var contract = await SignSaleContractAsync(new DateTime(2026, 11, 15), new DateTime(2027, 2, 15));
        var request = Req(status: ContractStatus.Signed, signed: contract.SignedDate,
            start: contract.StartDate, end: new DateTime(2027, 3, 20));
        request.QuoteId = contract.QuoteId;
        request.RowVersion = contract.RowVersion;

        await _sut.UpdateAsync(contract.Id, request, 1, canSeeAll: true, canReassignOwner: true);

        _db.ChangeTracker.Clear();
        Assert.Equal(new DateTime(2027, 3, 20), (await _db.OperationalProjects.FindAsync(_projectA))!.EndDate);
    }

    [Fact]
    public async Task SigningStandaloneFileQuoteRequiresApprovalAndScanAndThenClosesIt()
    {
        var request = Req();
        var quote = (await _db.Quotes.FindAsync(request.QuoteId))!;
        quote.Method = QuoteMethod.File;
        quote.OpportunityId = null;
        request.OpportunityId = null;
        await _db.SaveChangesAsync();
        var contract = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        await ApproveReviewAsync(contract.Id);
        await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true));

        await AddSignedScanAsync(contract.Id);
        quote.Status = QuoteStatus.Draft;
        await _db.SaveChangesAsync();
        await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true));
        quote.Status = QuoteStatus.Approved;
        await _db.SaveChangesAsync();

        var signed = await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true);
        Assert.Equal(ContractStatus.Signed, signed!.Status);
        Assert.Equal(QuoteStatus.CustomerApproved, quote.Status);
        Assert.NotNull(quote.ClosedAt);
    }

    [Fact]
    public async Task Transition_ApprovedToSigned_RejectsFinanceReviewForOldQuoteVersion()
    {
        var contract = await _sut.CreateAsync(Req(), 1, canReassignOwner: true);
        await ApproveReviewAsync(contract.Id);
        var review = _db.DepartmentFinanceReviews.Single(item =>
            item.WorkPackage.SourceQuoteId == contract.QuoteId);
        review.ReviewedQuoteVersion = 0;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true));

        _db.ChangeTracker.Clear();
        var unchanged = await _db.Contracts.FindAsync(contract.Id);
        Assert.Equal(ContractStatus.Approved, unchanged!.Status);
        Assert.Null(unchanged.SignedDate);
    }

    [Fact]
    public async Task Update_SignedContractCannotClearSignedDate()
    {
        var contract = await _sut.CreateAsync(Req(), 1, canReassignOwner: true);
        await AddSignedScanAsync(contract.Id);
        await ApproveReviewAsync(contract.Id);
        var signed = (await _sut.TransitionStatusAsync(
            contract.Id, ContractStatus.Signed, 1, canSeeAll: true))!;
        var update = Req(number: signed.ContractNumber, status: ContractStatus.Signed);
        update.SignedDate = null;

        await Assert.ThrowsAsync<ContractValidationException>(() => _sut.UpdateAsync(
            contract.Id, update, 1, canSeeAll: true, canReassignOwner: true));

        _db.ChangeTracker.Clear();
        Assert.NotNull((await _db.Contracts.FindAsync(contract.Id))!.SignedDate);
    }

    [Fact]
    public async Task Transition_DraftToInProgress_IsRejected()
    {
        var contract = await _sut.CreateAsync(Req(), 1, canReassignOwner: true);
        var ex = await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.TransitionStatusAsync(contract.Id, ContractStatus.InProgress, 1, canSeeAll: true));
        Assert.Contains("Illegal", ex.Message);
    }

    [Fact]
    public async Task Transition_SignedToInProgress_DoesNotRequireALegalDossier()
    {
        var contract = await _sut.CreateAsync(Req(), 1, canReassignOwner: true);
        await AddSignedScanAsync(contract.Id);
        await ApproveReviewAsync(contract.Id);
        await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true);

        var started = (await _sut.TransitionStatusAsync(
            contract.Id, ContractStatus.InProgress, 1, canSeeAll: true))!;

        Assert.Equal(ContractStatus.InProgress, started.Status);
        Assert.False(started.HasLegalSetup);
    }

    [Fact]
    public async Task Transition_SignedConsultingContract_StartsWithoutLegalWizard()
    {
        // A consulting contract has no design, permit or construction scope to set up.
        var request = Req();
        request.Type = ContractType.Consulting;
        var contract = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        await AddSignedScanAsync(contract.Id);
        await ApproveReviewAsync(contract.Id);
        await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true);

        var started = await _sut.TransitionStatusAsync(
            contract.Id, ContractStatus.InProgress, 1, canSeeAll: true);

        Assert.Equal(ContractStatus.InProgress, started!.Status);
    }

    // ---------------- Quyết toán / Thanh lý (PRD v2 M-04, QT-06) ----------------

    private async Task<ContractResponse> InProgressWithMilestonesAsync()
    {
        var initial = Req(value: 1_500_000_000m, signed: DateTime.UtcNow.AddDays(-120));
        initial.PaymentMilestones = new()
        {
            Milestone(1, 70m, "Tạm ứng và nghiệm thu"),
            Milestone(2, 30m, "Quyết toán"),
        };
        var contract = await _sut.CreateAsync(initial, 1, canReassignOwner: true);
        await AddSignedScanAsync(contract.Id);
        await ApproveReviewAsync(contract.Id);
        await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true);
        _db.Contracts.Find(contract.Id)!.Status = ContractStatus.InProgress;
        await _db.SaveChangesAsync();
        return contract;
    }

    private async Task AddMinutesAsync(int contractId, ContractAttachmentKind kind)
    {
        _db.ContractAttachments.Add(new ContractAttachment
        {
            ContractId = contractId,
            Kind = kind,
            FilePath = $"/files/contracts/{kind}.pdf",
            OriginalFileName = $"{kind}.pdf",
            ContentType = "application/pdf",
            FileSize = 1,
        });
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Transition_ToSettledOrLiquidated_GoesOnlyThroughTheClosingSteps()
    {
        var contract = await InProgressWithMilestonesAsync();

        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.TransitionStatusAsync(contract.Id, ContractStatus.Settled, 1, canSeeAll: true));
        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.TransitionStatusAsync(contract.Id, ContractStatus.Liquidated, 1, canSeeAll: true));
        Assert.Equal(ContractStatus.InProgress, _db.Contracts.Find(contract.Id)!.Status);
    }

    [Fact]
    public async Task Settle_RecordsTheFinalAccountWhileTheSettlementPaymentIsStillDue()
    {
        var contract = await InProgressWithMilestonesAsync();
        var settledOn = DateTime.UtcNow.Date.AddDays(-2);

        var missing = await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.SettleAsync(contract.Id, settledOn, 1_520_000_000m, 1, canSeeAll: true, rowVersion: null));
        Assert.Equal("CONTRACT_CLOSING_MINUTES_REQUIRED", missing.Code);

        await AddMinutesAsync(contract.Id, ContractAttachmentKind.SettlementMinutes);
        var settled = await _sut.SettleAsync(contract.Id, settledOn, 1_520_000_000m, 1, canSeeAll: true, rowVersion: null);

        Assert.Equal(ContractStatus.Settled, settled!.Status);
        Assert.Equal(settledOn, settled.SettledDate);
        Assert.Equal(1_520_000_000m, settled.SettlementValue);
        Assert.Contains(_db.ContractPaymentMilestones, m => m.Status != PaymentMilestoneStatus.Paid);
    }

    [Theory]
    [InlineData(0, -1, "CONTRACT_SETTLEMENT_VALUE_REQUIRED")]
    [InlineData(1_520_000_000, 1, "CONTRACT_CLOSING_DATE_INVALID")]
    [InlineData(1_520_000_000, -200, "CONTRACT_CLOSING_DATE_INVALID")]
    public async Task Settle_RejectsAMissingValueOrADateOutsideSigningToToday(
        decimal value, int dayOffset, string code)
    {
        var contract = await InProgressWithMilestonesAsync();
        await AddMinutesAsync(contract.Id, ContractAttachmentKind.SettlementMinutes);

        var ex = await Assert.ThrowsAsync<ContractValidationException>(() => _sut.SettleAsync(
            contract.Id, BusinessClock.Today.AddDays(dayOffset), value, 1, canSeeAll: true, rowVersion: null));

        Assert.Equal(code, ex.Code);
        var stored = _db.Contracts.Find(contract.Id)!;
        Assert.Equal(ContractStatus.InProgress, stored.Status);
        Assert.Null(stored.SettledDate);
    }

    [Fact]
    public async Task HigherSettlement_ReopensTheBalance_AndLiquidationRequiresActualReceipts()
    {
        var contract = await InProgressWithMilestonesAsync();
        var today = DateTime.UtcNow.Date;
        var receivedOn = DateOnly.FromDateTime(today.AddDays(-6));
        var receipts = new ContractReceiptService(_db, AccountantGrants());
        var first = contract.PaymentMilestones[0];
        var last = contract.PaymentMilestones[1];
        foreach (var item in _db.ContractPaymentMilestones.Where(item => item.ContractId == contract.Id))
            item.ResponsibleAccountantUserId = _accountantId;
        await _db.SaveChangesAsync();

        await receipts.RecordAsync(contract.Id,
            new RecordReceiptRequest(first.Id, contract.Value, receivedOn, "PT-ORIGINAL"),
            _accountantId, _ => Task.FromResult(true), default);
        await AddMinutesAsync(contract.Id, ContractAttachmentKind.SettlementMinutes);
        var settled = await _sut.SettleAsync(contract.Id, today.AddDays(-5), 1_520_000_000m, 1, true, null);
        var balance = settled!.PaymentMilestones.Single(item => item.Id == last.Id);
        Assert.Equal(PaymentMilestoneStatus.Requested, balance.Status);
        Assert.Equal(20_000_000m, settled.OutstandingScheduledAmount);

        await AddMinutesAsync(contract.Id, ContractAttachmentKind.LiquidationMinutes);
        // Older contracts may already have a schedule marked Paid despite an unpaid balance.
        _db.ContractPaymentMilestones.Single(item => item.Id == last.Id).Status = PaymentMilestoneStatus.Paid;
        await _db.SaveChangesAsync();
        var error = await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.LiquidateAsync(contract.Id, today, 1, true, null));
        Assert.Equal("CONTRACT_SETTLEMENT_BALANCE_DUE", error.Code);

        await receipts.RecordAsync(contract.Id,
            new RecordReceiptRequest(last.Id, 20_000_000m, DateOnly.FromDateTime(today), "PT-BALANCE"),
            _accountantId, _ => Task.FromResult(true), default);
        var liquidated = await _sut.LiquidateAsync(contract.Id, today, 1, true, null);
        Assert.Equal(ContractStatus.Liquidated, liquidated!.Status);
    }

    [Fact]
    public async Task Liquidate_NeedsTheSettlementTheMinutesAndEveryPaymentMade()
    {
        var contract = await InProgressWithMilestonesAsync();
        await AsDownstreamAsync(contract.Id);
        var today = DateTime.UtcNow.Date;

        var notSettled = await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.LiquidateAsync(contract.Id, today, 1, canSeeAll: true, rowVersion: null));
        Assert.Equal("CONTRACT_CLOSING_STATUS_INVALID", notSettled.Code);

        await AddMinutesAsync(contract.Id, ContractAttachmentKind.SettlementMinutes);
        await _sut.SettleAsync(contract.Id, today.AddDays(-5), 1_520_000_000m, 1, canSeeAll: true, rowVersion: null);
        await AddMinutesAsync(contract.Id, ContractAttachmentKind.LiquidationMinutes);

        var unpaid = await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.LiquidateAsync(contract.Id, today, 1, canSeeAll: true, rowVersion: null));
        Assert.Equal("CONTRACT_UNPAID_MILESTONES", unpaid.Code);

        var early = await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.LiquidateAsync(contract.Id, today.AddDays(-6), 1, canSeeAll: true, rowVersion: null));
        Assert.Equal("CONTRACT_CLOSING_DATE_INVALID", early.Code);

        foreach (var m in _db.ContractPaymentMilestones) m.Status = PaymentMilestoneStatus.Paid;
        await _db.SaveChangesAsync();
        var liquidated = await _sut.LiquidateAsync(contract.Id, today, 1, canSeeAll: true, rowVersion: null);

        Assert.Equal(ContractStatus.Liquidated, liquidated!.Status);
        Assert.Equal(today, liquidated.LiquidatedDate);
        await Assert.ThrowsAsync<ContractValidationException>(
            () => _sut.TransitionStatusAsync(contract.Id, ContractStatus.Cancelled, 1, canSeeAll: true));

        var edit = Req(value: 1_600_000_000m, signed: DateTime.UtcNow.AddDays(-120), status: ContractStatus.Liquidated);
        var locked = await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.UpdateAsync(contract.Id, edit, 1, canSeeAll: true, canReassignOwner: true));
        Assert.Equal("CONTRACT_LIQUIDATED_LOCKED", locked.Code);
        Assert.Equal(1_500_000_000m, _db.Contracts.Find(contract.Id)!.Value);
    }

    [Fact]
    public async Task Transition_NoOp_ReturnsCurrentState()
    {
        var contract = await _sut.CreateAsync(Req(signed: DateTime.UtcNow), 1, canReassignOwner: true);
        await AddSignedScanAsync(contract.Id);
        await ApproveReviewAsync(contract.Id);
        await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true);
        var updated = await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true);
        Assert.NotNull(updated);
        Assert.Equal(ContractStatus.Signed, updated!.Status);
    }

    [Fact]
    public async Task UpdateMilestoneStatus_PaidPersistsCustomActualPaymentDate()
    {
        var initial = Req(value: 100m);
        initial.PaymentMilestones = new() { Milestone(1, 100m, "Full") };
        var contract = await _sut.CreateAsync(initial, 1, canReassignOwner: true);
        await AsDownstreamAsync(contract.Id);
        var milestoneId = contract.PaymentMilestones[0].Id;
        var actualPaymentDate = new DateTime(2026, 8, 30, 15, 45, 0, DateTimeKind.Utc);

        var updated = await _sut.UpdateMilestoneStatusAsync(
            contract.Id, milestoneId, PaymentMilestoneStatus.Paid, actualPaymentDate,
            _accountantId, null, 1, canSeeAll: true);
        Assert.NotNull(updated);
        Assert.Equal(PaymentMilestoneStatus.Paid, updated!.PaymentMilestones.Single().Status);
        Assert.Equal(new DateTime(2026, 8, 30), updated.PaymentMilestones.Single().ActualPaymentDate);
    }

    [Fact]
    public async Task UpdateMilestoneStatus_PaidWithoutActualPaymentDateThrowsWithoutMutation()
    {
        var initial = Req(value: 100m);
        initial.PaymentMilestones = new() { Milestone(1, 100m, "Full") };
        var contract = await _sut.CreateAsync(initial, 1, canReassignOwner: true);
        await AsDownstreamAsync(contract.Id);
        var milestoneId = contract.PaymentMilestones[0].Id;

        await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.UpdateMilestoneStatusAsync(
                contract.Id, milestoneId, PaymentMilestoneStatus.Paid, null,
                _accountantId, null, 1, canSeeAll: true));

        _db.ChangeTracker.Clear();
        var persisted = await _db.ContractPaymentMilestones.FindAsync(milestoneId);
        Assert.NotNull(persisted);
        Assert.Equal(PaymentMilestoneStatus.Pending, persisted!.Status);
        Assert.Null(persisted.ActualPaymentDate);
    }

    [Fact]
    public async Task UpdateMilestoneStatus_RepaidCorrectsDateAndNonPaidStatusesClearIt()
    {
        var initial = Req(value: 100m);
        initial.PaymentMilestones = new() { Milestone(1, 100m, "Full") };
        var contract = await _sut.CreateAsync(initial, 1, canReassignOwner: true);
        await AsDownstreamAsync(contract.Id);
        var milestoneId = contract.PaymentMilestones[0].Id;

        await _sut.UpdateMilestoneStatusAsync(
            contract.Id, milestoneId, PaymentMilestoneStatus.Paid, new DateTime(2026, 8, 30),
            _accountantId, null, 1, canSeeAll: true);
        var corrected = await _sut.UpdateMilestoneStatusAsync(
            contract.Id, milestoneId, PaymentMilestoneStatus.Paid, new DateTime(2026, 8, 31),
            _accountantId, null, 1, canSeeAll: true);
        Assert.Equal(new DateTime(2026, 8, 31), corrected!.PaymentMilestones.Single().ActualPaymentDate);

        var requested = await _sut.UpdateMilestoneStatusAsync(
            contract.Id, milestoneId, PaymentMilestoneStatus.Requested, new DateTime(2026, 9, 1),
            _accountantId, null, 1, canSeeAll: true);
        Assert.Null(requested!.PaymentMilestones.Single().ActualPaymentDate);

        await _sut.UpdateMilestoneStatusAsync(
            contract.Id, milestoneId, PaymentMilestoneStatus.Paid, new DateTime(2026, 9, 2),
            _accountantId, null, 1, canSeeAll: true);
        var pending = await _sut.UpdateMilestoneStatusAsync(
            contract.Id, milestoneId, PaymentMilestoneStatus.Pending, new DateTime(2026, 9, 3),
            null, null, 1, canSeeAll: true);
        Assert.Null(pending!.PaymentMilestones.Single().ActualPaymentDate);
    }

    /// <summary>Only a supplier or subcontract schedule is still marked paid by hand.</summary>
    private async Task AsDownstreamAsync(int contractId)
    {
        _db.Contracts.Single(item => item.Id == contractId).Direction = ContractDirection.Downstream;
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task UpdateMilestoneStatus_SaleContractCannotBeMarkedPaidByHand()
    {
        var initial = Req(value: 100m);
        initial.PaymentMilestones = new() { Milestone(1, 100m, "Full") };
        var contract = await _sut.CreateAsync(initial, 1, canReassignOwner: true);

        var error = await Assert.ThrowsAsync<ContractValidationException>(() => _sut.UpdateMilestoneStatusAsync(
            contract.Id, contract.PaymentMilestones[0].Id, PaymentMilestoneStatus.Paid, DateTime.Today,
            _accountantId, null, 1, canSeeAll: true));
        Assert.Equal("MILESTONE_PAID_NEEDS_RECEIPT", error.Code);
    }

    [Fact]
    public async Task UpdateMilestoneStatus_ReturnsNullWhenSalesDoesNotOwn()
    {
        var contract = await _sut.CreateAsync(Req(owner: 100), callerUserId: 100, canReassignOwner: true);
        var milestone = new ContractPaymentMilestone
        {
            ContractId = contract.Id,
            Order = 1,
            Name = "x",
            PercentValue = 100m,
        };
        _db.ContractPaymentMilestones.Add(milestone);
        _db.SaveChanges();

        var result = await _sut.UpdateMilestoneStatusAsync(
            contract.Id, milestone.Id, PaymentMilestoneStatus.Paid, new DateTime(2026, 8, 30),
            responsibleAccountantUserId: _accountantId, note: null,
            callerUserId: 999, canSeeAll: false);
        Assert.Null(result);
    }

    // ---------------- CurrentValue derivation ----------------

    [Fact]
    public async Task Get_CurrentValue_IncludesApprovedVoTotal()
    {
        var contract = await _sut.CreateAsync(Req(value: 1_000_000m), 1, canReassignOwner: true);

        _db.ContractAppendices.AddRange(
            new ContractAppendix
            {
                ContractId = contract.Id,
                VoNumber = 1,
                Title = "Approved +100k",
                Reason = "test",
                ValueDelta = 100_000m,
                Status = ContractAppendixStatus.Approved,
            },
            new ContractAppendix
            {
                ContractId = contract.Id,
                VoNumber = 2,
                Title = "Submitted +200k",
                Reason = "test",
                ValueDelta = 200_000m,
                Status = ContractAppendixStatus.Submitted,
            });
        _db.SaveChanges();

        var refreshed = await _sut.GetAsync(contract.Id, 1, canSeeAll: true);
        Assert.NotNull(refreshed);
        Assert.Equal(100_000m, refreshed!.ApprovedVoTotal);
        Assert.Equal(1_100_000m, refreshed.CurrentValue);
        Assert.Equal(2, refreshed.AppendixCount);
    }

    [Fact]
    public async Task Get_HasSignedScan_ReflectsAttachmentKind()
    {
        var contract = await _sut.CreateAsync(Req(), 1, canReassignOwner: true);
        Assert.False((await _sut.GetAsync(contract.Id, 1, canSeeAll: true))!.HasSignedScan);

        _db.ContractAttachments.Add(new ContractAttachment
        {
            ContractId = contract.Id,
            Kind = ContractAttachmentKind.Supporting,
            FilePath = "/x",
            OriginalFileName = "x.pdf",
            ContentType = "application/pdf",
        });
        _db.SaveChanges();
        Assert.False((await _sut.GetAsync(contract.Id, 1, canSeeAll: true))!.HasSignedScan);

        _db.ContractAttachments.Add(new ContractAttachment
        {
            ContractId = contract.Id,
            Kind = ContractAttachmentKind.SignedScan,
            FilePath = "/y",
            OriginalFileName = "y.pdf",
            ContentType = "application/pdf",
        });
        _db.SaveChanges();
        Assert.True((await _sut.GetAsync(contract.Id, 1, canSeeAll: true))!.HasSignedScan);
    }

    // ---------------- Design project link ----------------

    [Fact]
    public async Task GetAsync_ExposesLinkedDesignProject()
    {
        var contract = await _sut.CreateAsync(Req(customerId: _customerA), 1, canReassignOwner: true);

        _db.DesignProjects.Add(new DesignProject
        {
            ProjectCode = "DP-2026-0001",
            Name = "Dự án hợp đồng HD-001",
            CustomerId = _customerA,
            ContractId = contract.Id,
            CurrentStage = DesignProjectStage.BasicDesign,
            Status = DesignProjectStatus.Active,
        });
        _db.SaveChanges();

        var response = await _sut.GetAsync(contract.Id, 1, canSeeAll: true);

        Assert.NotNull(response!.DesignProjectId);
        Assert.Equal("DP-2026-0001", response.DesignProjectCode);
        Assert.Equal("Dự án hợp đồng HD-001", response.DesignProjectName);
        Assert.Equal("BasicDesign", response.DesignProjectCurrentStage);
    }

    [Fact]
    public async Task GetAsync_LeavesDesignProjectFieldsNull_WhenNoneLinked()
    {
        var contract = await _sut.CreateAsync(Req(customerId: _customerB), 1, canReassignOwner: true);

        var response = await _sut.GetAsync(contract.Id, 1, canSeeAll: true);

        Assert.Null(response!.DesignProjectId);
        Assert.Null(response.DesignProjectCode);
        Assert.Null(response.DesignProjectName);
        Assert.Null(response.DesignProjectCurrentStage);
    }

    [Fact]
    public async Task GetAsync_ShowsExistingDesignProjectOnSameOperationalProject()
    {
        var contract = await _sut.CreateAsync(Req(customerId: _customerA), 1, canReassignOwner: true);
        var operationalProjectId = _db.Contracts.Single(item => item.Id == contract.Id).OperationalProjectId;
        Assert.NotNull(operationalProjectId);
        _db.DesignProjects.Add(new DesignProject
        {
            ProjectCode = "DP-2026-EXISTING",
            Name = "Thiết kế trước hợp đồng",
            CustomerId = _customerA,
            OperationalProjectId = operationalProjectId,
            CurrentStage = DesignProjectStage.Concept,
            Status = DesignProjectStatus.Active,
        });
        await _db.SaveChangesAsync();

        var response = await _sut.GetAsync(contract.Id, 1, canSeeAll: true);

        Assert.NotNull(response!.DesignProjectId);
        Assert.Equal("DP-2026-EXISTING", response.DesignProjectCode);
    }

    [Fact]
    public async Task ListAsync_CarriesTheDesignProjectLink()
    {
        var linked = await _sut.CreateAsync(Req(customerId: _customerA), 1, canReassignOwner: true);
        var bare = await _sut.CreateAsync(Req(customerId: _customerB), 1, canReassignOwner: true);

        _db.DesignProjects.Add(new DesignProject
        {
            ProjectCode = "DP-2026-0002",
            Name = "Dự án hợp đồng HD-002",
            CustomerId = _customerA,
            ContractId = linked.Id,
            CurrentStage = DesignProjectStage.Concept,
            Status = DesignProjectStatus.Active,
        });
        _db.SaveChanges();

        var list = await _sut.ListAsync(callerUserId: 1, canSeeAll: true);

        var linkedRow = list.Items.Single(i => i.Id == linked.Id);
        Assert.Equal("DP-2026-0002", linkedRow.DesignProjectCode);
        Assert.Equal("Concept", linkedRow.DesignProjectCurrentStage);

        var bareRow = list.Items.Single(i => i.Id == bare.Id);
        Assert.Null(bareRow.DesignProjectId);
    }

    [Theory]
    [InlineData("unlink")]
    [InlineData("customer")]
    [InlineData("signed-date")]
    public async Task UpdateAsync_LastQualifyingContract_CannotBeInvalidated(string mutation)
    {
        var opportunity = SeedWonOpportunity();
        var request = Req(signed: DateTime.UtcNow);
        request.OpportunityId = opportunity.Id;
        AlignQuoteWithOpportunity(request, opportunity);
        var contract = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        _db.Contracts.Find(contract.Id)!.Status = ContractStatus.Signed;
        await _db.SaveChangesAsync();
        request.Status = ContractStatus.Signed;
        switch (mutation)
        {
            case "unlink":
                request.OpportunityId = null;
                request.QuoteId = null;
                break;
            case "customer": request.CustomerId = _customerB; break;
            case "signed-date": request.SignedDate = null; break;
        }

        var exception = await Assert.ThrowsAsync<ContractValidationException>(() => _sut.UpdateAsync(
            contract.Id, request, 1, canSeeAll: true, canReassignOwner: true));

        var saved = _db.Contracts.Single(item => item.Id == contract.Id);
        Assert.Contains("hợp đồng hợp lệ cuối cùng", exception.Message);
        Assert.Equal(opportunity.Id, saved.OpportunityId);
        Assert.Equal(_customerA, saved.CustomerId);
        Assert.Equal(ContractStatus.Signed, saved.Status);
        Assert.NotNull(saved.SignedDate);
    }

    [Fact]
    public async Task DeleteAsync_LastQualifyingContract_IsRejected()
    {
        var opportunity = SeedWonOpportunity();
        var request = Req(signed: DateTime.UtcNow);
        request.OpportunityId = opportunity.Id;
        AlignQuoteWithOpportunity(request, opportunity);
        var contract = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        _db.Contracts.Find(contract.Id)!.Status = ContractStatus.Signed;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.DeleteAsync(contract.Id, 1, canSeeAll: true));
        Assert.NotNull(_db.Contracts.Find(contract.Id));
    }

    [Fact]
    public async Task TransitionStatusAsync_LastQualifyingContract_CannotBeCancelled()
    {
        var opportunity = SeedWonOpportunity();
        var request = Req(signed: DateTime.UtcNow);
        request.OpportunityId = opportunity.Id;
        AlignQuoteWithOpportunity(request, opportunity);
        var contract = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        _db.Contracts.Find(contract.Id)!.Status = ContractStatus.Signed;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ContractValidationException>(() => _sut.TransitionStatusAsync(
            contract.Id, ContractStatus.Cancelled, 1, canSeeAll: true));
        Assert.Equal(ContractStatus.Signed, _db.Contracts.Find(contract.Id)!.Status);
    }

    [Fact]
    public async Task DeleteAsync_WhenAnotherQualifyingContractRemains_IsAllowed()
    {
        var opportunity = SeedWonOpportunity();
        var firstRequest = Req(number: "HD-WON-1", signed: DateTime.UtcNow);
        firstRequest.OpportunityId = opportunity.Id;
        AlignQuoteWithOpportunity(firstRequest, opportunity);
        var secondRequest = Req(number: "HD-WON-2", signed: DateTime.UtcNow);
        secondRequest.OpportunityId = opportunity.Id;
        AlignQuoteWithOpportunity(secondRequest, opportunity);
        var first = await _sut.CreateAsync(firstRequest, 1, canReassignOwner: true);
        var second = await _sut.CreateAsync(secondRequest, 1, canReassignOwner: true);
        _db.Contracts.Find(first.Id)!.Status = ContractStatus.Signed;
        _db.Contracts.Find(second.Id)!.Status = ContractStatus.InProgress;
        await _db.SaveChangesAsync();

        Assert.True(await _sut.DeleteAsync(first.Id, 1, canSeeAll: true));
    }

    [Fact]
    public async Task UpdateAsync_WhenAnotherQualifyingContractRemains_CanUnlinkCurrentContract()
    {
        var opportunity = SeedWonOpportunity();
        var firstRequest = Req(number: "HD-WON-UPDATE-1", signed: DateTime.UtcNow);
        firstRequest.OpportunityId = opportunity.Id;
        AlignQuoteWithOpportunity(firstRequest, opportunity);
        var secondRequest = Req(number: "HD-WON-UPDATE-2", signed: DateTime.UtcNow);
        secondRequest.OpportunityId = opportunity.Id;
        AlignQuoteWithOpportunity(secondRequest, opportunity);
        var first = await _sut.CreateAsync(firstRequest, 1, canReassignOwner: true);
        var second = await _sut.CreateAsync(secondRequest, 1, canReassignOwner: true);
        _db.Contracts.Find(first.Id)!.Status = ContractStatus.Signed;
        _db.Contracts.Find(second.Id)!.Status = ContractStatus.InProgress;
        await _db.SaveChangesAsync();
        firstRequest.Status = ContractStatus.Signed;
        firstRequest.OpportunityId = null;
        firstRequest.QuoteId = null;

        var updated = await _sut.UpdateAsync(
            first.Id, firstRequest, 1, canSeeAll: true, canReassignOwner: true);

        Assert.Null(updated!.OpportunityId);
    }

    [Fact]
    public async Task UpdateAsync_KeepingQuotePreservesWonOpportunityWhenRequestOmitsIt()
    {
        var opportunity = SeedWonOpportunity();
        var request = Req(signed: DateTime.UtcNow);
        request.OpportunityId = opportunity.Id;
        AlignQuoteWithOpportunity(request, opportunity);
        var contract = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        _db.Contracts.Find(contract.Id)!.Status = ContractStatus.Signed;
        await _db.SaveChangesAsync();
        request.Status = ContractStatus.Signed;
        request.OpportunityId = null;

        var updated = await _sut.UpdateAsync(contract.Id, request, 1, canSeeAll: true, canReassignOwner: true);

        Assert.Equal(opportunity.Id, updated!.OpportunityId);
        Assert.Equal(request.QuoteId, updated.QuoteId);
    }

    // ---------------- Signing a sale contract updates the CRM (M-04) ----------------

    [Fact]
    public async Task SignedContract_ClosesLinkedQuoteAndReopensItWhenRemoved()
    {
        var request = Req();
        var quoteId = request.QuoteId!.Value;
        request.QuoteId = null;
        var contract = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        var signed = await SignSaleAsync(contract);

        var linked = await _sut.LinkQuoteAsync(signed.Id, quoteId, 1, canSeeAll: true, signed.RowVersion);
        var quote = await _db.Quotes.SingleAsync(item => item.Id == quoteId);
        Assert.Equal(QuoteStatus.CustomerApproved, quote.Status);
        Assert.NotNull(quote.ClosedAt);

        request.Status = ContractStatus.Signed;
        request.SignedDate = linked!.SignedDate;
        request.OpportunityId = linked.OpportunityId;
        request.RowVersion = linked.RowVersion;
        var cleared = await _sut.UpdateAsync(signed.Id, request, 1, canSeeAll: true, canReassignOwner: true);
        Assert.Null(cleared!.QuoteId);
        Assert.Equal(QuoteStatus.Approved, quote.Status);
        Assert.Null(quote.ClosedAt);
    }

    private async Task<ContractResponse> SignSaleAsync(ContractResponse contract)
    {
        await AddSignedScanAsync(contract.Id);
        await ApproveReviewAsync(contract.Id);
        return (await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true))!;
    }

    private async Task SeedBoqRevisionsAsync(int projectId, params (int Number, ProjectBoqRevisionStatus Status)[] revisions)
    {
        _db.ProjectBoqRevisions.AddRange(revisions.Select(item => new ProjectBoqRevision
        {
            OperationalProjectId = projectId,
            RevisionNumber = item.Number,
            Status = item.Status,
            PreparedByUserId = 1,
        }));
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Transition_SigningASaleContract_TurnsTheLatestTenderBoqIntoTheContractBoq()
    {
        await SeedBoqRevisionsAsync(_projectA,
            (1, ProjectBoqRevisionStatus.TenderApproved), (2, ProjectBoqRevisionStatus.TenderApproved));
        var contract = await _sut.CreateAsync(Req(signed: DateTime.UtcNow.Date), 1, canReassignOwner: true);

        await SignSaleAsync(contract);

        _db.ChangeTracker.Clear();
        var latest = _db.ProjectBoqRevisions.Single(item => item.RevisionNumber == 2);
        Assert.Equal(ProjectBoqRevisionStatus.Approved, latest.Status);
        Assert.Equal(contract.Id, latest.UpstreamContractId);
        Assert.Equal(ProjectBoqRevisionStatus.TenderApproved,
            _db.ProjectBoqRevisions.Single(item => item.RevisionNumber == 1).Status);
    }

    [Fact]
    public async Task Transition_CancellingASignedSaleContract_ReturnsItsContractBoqToTheTenderBoq()
    {
        await SeedBoqRevisionsAsync(_projectA, (1, ProjectBoqRevisionStatus.TenderApproved));
        var contract = await _sut.CreateAsync(Req(signed: DateTime.UtcNow.Date), 1, canReassignOwner: true);
        await SignSaleAsync(contract);
        // The plain cancel keeps the last-contract rule, so the opportunity must not rest on this contract.
        _db.Opportunities.Single(item => item.Id == contract.OpportunityId).Stage = OpportunityStage.Negotiation;
        await _db.SaveChangesAsync();

        await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Cancelled, 1, canSeeAll: true, reason: "Hợp đồng có sai sót");

        _db.ChangeTracker.Clear();
        var revision = _db.ProjectBoqRevisions.Single();
        Assert.Equal(ProjectBoqRevisionStatus.TenderApproved, revision.Status);
        Assert.Null(revision.UpstreamContractId);
        Assert.Contains("Hợp đồng có sai sót", _db.Contracts.Single(item => item.Id == contract.Id).Note);
    }

    [Fact]
    public async Task CancelSigned_ReturnsItsContractBoqToTheTenderBoq_SoACorrectedContractCanTakeIt()
    {
        await SeedBoqRevisionsAsync(_projectA, (1, ProjectBoqRevisionStatus.TenderApproved));
        var contract = await _sut.CreateAsync(Req(signed: DateTime.UtcNow.Date), 1, canReassignOwner: true);
        await SignSaleAsync(contract);

        await _sut.CancelSignedAsync(contract.Id, "Hợp đồng có sai sót, sẽ lập hợp đồng mới.", 1, rowVersion: null);

        _db.ChangeTracker.Clear();
        Assert.Equal(ProjectBoqRevisionStatus.TenderApproved, _db.ProjectBoqRevisions.Single().Status);
        var corrected = await _sut.CreateAsync(Req(signed: DateTime.UtcNow.Date), 1, canReassignOwner: true);
        await SignSaleAsync(corrected);
        _db.ChangeTracker.Clear();
        var rebound = _db.ProjectBoqRevisions.Single();
        Assert.Equal(ProjectBoqRevisionStatus.Approved, rebound.Status);
        Assert.Equal(corrected.Id, rebound.UpstreamContractId);
    }

    [Fact]
    public async Task Transition_Cancelling_WithoutAReasonLeavesTheNoteAlone()
    {
        var request = Req();
        request.Note = "Ghi chú cũ";
        var contract = await _sut.CreateAsync(request, 1, canReassignOwner: true);

        await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Cancelled, 1, canSeeAll: true);

        _db.ChangeTracker.Clear();
        Assert.Equal("Ghi chú cũ", _db.Contracts.Single(item => item.Id == contract.Id).Note);
        Assert.Equal(ContractStatus.Cancelled, _db.Contracts.Single(item => item.Id == contract.Id).Status);
    }

    [Fact]
    public async Task Transition_SigningASaleContract_WithoutATenderBoqStillSigns()
    {
        var contract = await _sut.CreateAsync(Req(signed: DateTime.UtcNow.Date), 1, canReassignOwner: true);

        var signed = await SignSaleAsync(contract);

        Assert.Equal(ContractStatus.Signed, signed.Status);
        Assert.Empty(_db.ProjectBoqRevisions);
    }

    [Fact]
    public async Task Transition_SigningASaleContract_KeepsAnExistingContractBoq()
    {
        await SeedBoqRevisionsAsync(_projectA,
            (1, ProjectBoqRevisionStatus.Approved), (2, ProjectBoqRevisionStatus.TenderApproved));
        var contract = await _sut.CreateAsync(Req(signed: DateTime.UtcNow.Date), 1, canReassignOwner: true);

        await SignSaleAsync(contract);

        _db.ChangeTracker.Clear();
        Assert.Equal(ProjectBoqRevisionStatus.TenderApproved,
            _db.ProjectBoqRevisions.Single(item => item.RevisionNumber == 2).Status);
        Assert.Null(_db.ProjectBoqRevisions.Single(item => item.RevisionNumber == 2).UpstreamContractId);
    }

    [Fact]
    public async Task Transition_SigningASaleContractWithoutConstructionScope_LeavesTheTenderBoq()
    {
        await SeedBoqRevisionsAsync(_projectA, (1, ProjectBoqRevisionStatus.TenderApproved));
        var request = Req(signed: DateTime.UtcNow.Date);
        request.Type = ContractType.Design;
        var contract = await _sut.CreateAsync(request, 1, canReassignOwner: true);

        var signed = await SignSaleAsync(contract);

        Assert.Equal(ContractStatus.Signed, signed.Status);
        _db.ChangeTracker.Clear();
        var revision = _db.ProjectBoqRevisions.Single();
        Assert.Equal(ProjectBoqRevisionStatus.TenderApproved, revision.Status);
        Assert.Null(revision.UpstreamContractId);
    }

    [Theory]
    [InlineData(OperationalProjectStatus.Completed)]
    [InlineData(OperationalProjectStatus.Cancelled)]
    public async Task Transition_SigningASaleContractOnAClosedProject_LeavesTheTenderBoq(OperationalProjectStatus status)
    {
        await SeedBoqRevisionsAsync(_projectA, (1, ProjectBoqRevisionStatus.TenderApproved));
        var contract = await _sut.CreateAsync(Req(signed: DateTime.UtcNow.Date), 1, canReassignOwner: true);
        await AddSignedScanAsync(contract.Id);
        await ApproveReviewAsync(contract.Id);
        _db.OperationalProjects.Single(project => project.Id == _projectA).Status = status;
        await _db.SaveChangesAsync();

        await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true);

        _db.ChangeTracker.Clear();
        Assert.Equal(ProjectBoqRevisionStatus.TenderApproved, _db.ProjectBoqRevisions.Single().Status);
    }

    [Fact]
    public async Task Transition_SigningASaleContract_WinsOpportunityLocksQuoteAndSignsCustomer()
    {
        var signedDate = DateTime.UtcNow.Date.AddDays(-3);
        var contract = await _sut.CreateAsync(Req(signed: signedDate), 1, canReassignOwner: true);
        var opportunity = _db.Opportunities.Single(item => item.Id == contract.OpportunityId);
        opportunity.Stage = OpportunityStage.Negotiation;
        _db.Customers.Single(item => item.Id == _customerA).RelationshipStatus = CustomerRelationshipStatus.Prospect;
        await _db.SaveChangesAsync();

        await SignSaleAsync(contract);

        _db.ChangeTracker.Clear();
        var savedOpportunity = _db.Opportunities.Single(item => item.Id == opportunity.Id);
        Assert.Equal(OpportunityStage.Won, savedOpportunity.Stage);
        Assert.Equal(100, savedOpportunity.WinProbability);
        Assert.Equal(signedDate, savedOpportunity.ClosedAt);
        Assert.Equal(contract.QuoteId, savedOpportunity.WonQuoteId);
        Assert.Contains(_db.OpportunityActivities.Where(item => item.OpportunityId == opportunity.Id),
            item => item.Type == OpportunityActivityType.StageChange && item.Content.Contains("Negotiation → Won"));
        var quote = _db.Quotes.Single(item => item.Id == contract.QuoteId);
        Assert.Equal(QuoteStatus.CustomerApproved, quote.Status);
        Assert.Contains(_db.QuoteApprovalLogs.Where(item => item.QuoteId == quote.Id),
            item => item.Action == QuoteWorkflowAction.CustomerApprove);
        Assert.Equal(CustomerRelationshipStatus.Signed, _db.Customers.Single(item => item.Id == _customerA).RelationshipStatus);
    }

    [Fact]
    public async Task Transition_SigningToday_ClosesTheOpportunityAtThatInstant()
    {
        _db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = "Etc/GMT+12" });
        var today = DisplaySettings.TodayIn(DisplaySettings.ResolveTimeZone("Etc/GMT+12"));
        var contract = await _sut.CreateAsync(Req(signed: today), 1, canReassignOwner: true);
        _db.Opportunities.Single(item => item.Id == contract.OpportunityId).Stage = OpportunityStage.Negotiation;
        await _db.SaveChangesAsync();
        var before = DateTime.UtcNow;

        await SignSaleAsync(contract);

        _db.ChangeTracker.Clear();
        var opportunity = _db.Opportunities.Single(item => item.Id == contract.OpportunityId);
        Assert.InRange(opportunity.ClosedAt!.Value, before, DateTime.UtcNow);
    }

    [Fact]
    public async Task Transition_SigningWithoutOpportunityOrQuote_OnlyChangesTheCustomer()
    {
        var contract = await _sut.CreateAsync(Req(), 1, canReassignOwner: true);
        var saved = _db.Contracts.Single(item => item.Id == contract.Id);
        saved.OpportunityId = null;
        saved.QuoteId = null;
        _db.Customers.Single(item => item.Id == _customerA).RelationshipStatus = CustomerRelationshipStatus.InProgress;
        await _db.SaveChangesAsync();

        var signed = await SignSaleAsync(contract);

        Assert.Equal(ContractStatus.Signed, signed.Status);
        _db.ChangeTracker.Clear();
        Assert.Equal(CustomerRelationshipStatus.Signed, _db.Customers.Single(item => item.Id == _customerA).RelationshipStatus);
    }

    [Fact]
    public async Task Transition_SigningForASuspendedCustomer_KeepsTheCustomerSuspended()
    {
        var contract = await _sut.CreateAsync(Req(), 1, canReassignOwner: true);
        _db.Customers.Single(item => item.Id == _customerA).RelationshipStatus = CustomerRelationshipStatus.Suspended;
        await _db.SaveChangesAsync();

        await SignSaleAsync(contract);

        _db.ChangeTracker.Clear();
        Assert.Equal(CustomerRelationshipStatus.Suspended, _db.Customers.Single(item => item.Id == _customerA).RelationshipStatus);
    }

    [Fact]
    public async Task Transition_SecondContractOfTheSameOpportunity_KeepsClosedAtAndWonQuote()
    {
        var firstDate = DateTime.UtcNow.Date.AddDays(-10);
        var first = await _sut.CreateAsync(Req(number: "HD-M04-1", signed: firstDate), 1, canReassignOwner: true);
        var secondRequest = Req(number: "HD-M04-2", signed: DateTime.UtcNow.Date);
        secondRequest.OpportunityId = first.OpportunityId;
        AlignQuoteWithOpportunity(secondRequest, _db.Opportunities.Single(item => item.Id == first.OpportunityId));
        var second = await _sut.CreateAsync(secondRequest, 1, canReassignOwner: true);

        await SignSaleAsync(first);
        await SignSaleAsync(second);

        _db.ChangeTracker.Clear();
        var opportunity = _db.Opportunities.Single(item => item.Id == first.OpportunityId);
        Assert.Equal(firstDate, opportunity.ClosedAt);
        Assert.Equal(first.QuoteId, opportunity.WonQuoteId);
        Assert.Equal(QuoteStatus.CustomerApproved, _db.Quotes.Single(item => item.Id == second.QuoteId).Status);
    }

    [Fact]
    public async Task Transition_SigningWithALostOpportunity_KeepsItLostAndStillLocksQuoteAndSignsCustomer()
    {
        var contract = await _sut.CreateAsync(Req(signed: DateTime.UtcNow.Date), 1, canReassignOwner: true);
        _db.Opportunities.Single(item => item.Id == contract.OpportunityId).Stage = OpportunityStage.Lost;
        _db.Customers.Single(item => item.Id == _customerA).RelationshipStatus = CustomerRelationshipStatus.Prospect;
        await _db.SaveChangesAsync();

        await SignSaleAsync(contract);

        _db.ChangeTracker.Clear();
        var opportunity = _db.Opportunities.Single(item => item.Id == contract.OpportunityId);
        Assert.Equal(OpportunityStage.Lost, opportunity.Stage);
        Assert.Null(opportunity.ClosedAt);
        Assert.Equal(QuoteStatus.CustomerApproved, _db.Quotes.Single(item => item.Id == contract.QuoteId).Status);
        Assert.Equal(CustomerRelationshipStatus.Signed, _db.Customers.Single(item => item.Id == _customerA).RelationshipStatus);
        var detail = await _sut.GetAsync(contract.Id, 1, canSeeAll: true);
        Assert.Equal(OpportunityStage.Lost, detail!.OpportunityStage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PurchaseContract_CannotLinkARestrictedNonContinuationOpportunity(bool update)
    {
        var supplier = new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = "SUP-RESTRICTED",
            CompanyName = "Supplier",
            VendorType = VendorType.Supplier,
            IsActive = true,
        };
        var opportunity = new Opportunity
        {
            Name = "Restricted opportunity",
            CustomerId = _customerA,
            OperationalProjectId = _projectA,
            OwnerUserId = _accountantId,
            Stage = OpportunityStage.Negotiation,
        };
        _db.AddRange(supplier, opportunity);
        await _db.SaveChangesAsync();
        var projectAccess = new Mock<IProjectAccessService>();
        projectAccess.Setup(access => access.CanViewOperationalProjectAsync(1, _projectA, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var service = new ContractService(_db, NullLogger<ContractService>.Instance, _projectDocuments.Object,
            new OpportunityClosureInvariantService(_db), permissions: AccountantGrants(), projectAccess: projectAccess.Object);
        var request = new UpsertContractRequest
        {
            CustomerId = _customerA,
            OperationalProjectId = _projectA,
            Direction = ContractDirection.Downstream,
            Type = ContractType.Supply,
            VendorId = supplier.Id,
            Value = 1_000m,
        };
        if (update)
        {
            var draft = await service.CreateAsync(request, 1, canReassignOwner: false, downstreamOnly: true);
            request.ContractNumber = draft.ContractNumber;
            request.RowVersion = draft.RowVersion;
            request.OpportunityId = opportunity.Id;
            var error = await Assert.ThrowsAsync<ContractLinkAccessException>(() =>
                service.UpdateAsync(draft.Id, request, 1, canSeeAll: false, canReassignOwner: false, downstreamOnly: true));
            Assert.Equal("CONTRACT_OPPORTUNITY_ACCESS_DENIED", error.Code);
        }
        else
        {
            request.OpportunityId = opportunity.Id;
            var error = await Assert.ThrowsAsync<ContractLinkAccessException>(() =>
                service.CreateAsync(request, 1, canReassignOwner: false, downstreamOnly: true));
            Assert.Equal("CONTRACT_OPPORTUNITY_ACCESS_DENIED", error.Code);
        }

        Assert.False(await _db.Contracts.AnyAsync(contract => contract.OpportunityId == opportunity.Id));
    }

    [Fact]
    public async Task Transition_SigningADraftPurchaseContract_IsRefusedUntilItIsApproved()
    {
        var supplier = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = "SUP-N06", CompanyName = "N-06 supplier", VendorType = VendorType.Supplier, IsActive = true };
        _db.Vendors.Add(supplier);
        await _db.SaveChangesAsync();
        var request = Req();
        request.Direction = ContractDirection.Downstream;
        request.Type = ContractType.Supply;
        request.VendorId = supplier.Id;
        request.QuoteId = null;
        var contract = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        await AddSignedScanAsync(contract.Id);

        var ex = await Assert.ThrowsAsync<ContractValidationException>(() =>
            _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true));

        Assert.Equal("CONTRACT_REVIEW_REQUIRED", ex.Code);
        Assert.Contains("hạn mức", ex.Message);
        Assert.Equal(ContractStatus.Draft, (await _db.Contracts.FindAsync(contract.Id))!.Status);
    }

    [Fact]
    public async Task Transition_SigningAPurchaseContract_LeavesTheCrmUntouched()
    {
        var supplier = new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = "SUP-M04",
            CompanyName = "M-04 supplier",
            VendorType = VendorType.Supplier,
            IsActive = true,
        };
        _db.Vendors.Add(supplier);
        await _db.SaveChangesAsync();
        var request = Req();
        request.Direction = ContractDirection.Downstream;
        request.Type = ContractType.Supply;
        request.VendorId = supplier.Id;
        var opportunityId = _db.Quotes.Single(item => item.Id == request.QuoteId).OpportunityId;
        request.QuoteId = null;
        var contract = await _sut.CreateAsync(request, 1, canReassignOwner: true);
        var opportunity = _db.Opportunities.Single(item => item.Id == opportunityId);
        opportunity.Stage = OpportunityStage.Negotiation;
        _db.Contracts.Single(item => item.Id == contract.Id).OpportunityId = opportunity.Id;
        _db.Customers.Single(item => item.Id == _customerA).RelationshipStatus = CustomerRelationshipStatus.Prospect;
        await _db.SaveChangesAsync();
        await AddSignedScanAsync(contract.Id);
        await ApproveReviewAsync(contract.Id);

        await _sut.TransitionStatusAsync(contract.Id, ContractStatus.Signed, 1, canSeeAll: true);

        _db.ChangeTracker.Clear();
        Assert.Equal(OpportunityStage.Negotiation, _db.Opportunities.Single(item => item.Id == opportunityId).Stage);
        Assert.Equal(CustomerRelationshipStatus.Prospect, _db.Customers.Single(item => item.Id == _customerA).RelationshipStatus);
    }

    [Fact]
    public async Task Create_FromAnOpportunity_TakesTheOpportunityOwnerUnlessAnotherIsChosen()
    {
        var request = Req();
        var opportunityId = _db.Quotes.Single(q => q.Id == request.QuoteId).OpportunityId;
        _db.Opportunities.Single(item => item.Id == opportunityId).OwnerUserId = _accountantId;
        await _db.SaveChangesAsync();

        var fromOpportunity = await _sut.CreateAsync(request, 1, canReassignOwner: true);

        Assert.Equal(_accountantId, fromOpportunity.OwnerUserId);

        var chosen = Req(number: "HD-M04-OWNER", owner: 77);
        var chosenOpportunityId = _db.Quotes.Single(q => q.Id == chosen.QuoteId).OpportunityId;
        _db.Opportunities.Single(item => item.Id == chosenOpportunityId).OwnerUserId = _accountantId;
        await _db.SaveChangesAsync();

        var reassigned = await _sut.CreateAsync(chosen, 1, canReassignOwner: true);

        Assert.Equal(77, reassigned.OwnerUserId);
    }

    private Opportunity SeedWonOpportunity()
    {
        var opportunity = new Opportunity
        {
            Name = "Won opportunity",
            CustomerId = _customerA,
            Stage = OpportunityStage.Won,
        };
        _db.Opportunities.Add(opportunity);
        _db.SaveChanges();
        return opportunity;
    }

    private void AlignQuoteWithOpportunity(UpsertContractRequest request, Opportunity opportunity)
    {
        _db.Quotes.Find(request.QuoteId)!.OpportunityId = opportunity.Id;
        _db.SaveChanges();
    }
}
