using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class OpportunityServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly Mock<INotificationService> _notifications;
    private readonly Mock<IQuoteDocumentService> _quoteDocuments;
    private readonly Mock<IProjectDocumentStagingService> _projectDocuments;
    private readonly Mock<IDesignProjectService> _designProjects;
    private readonly Mock<IProjectAccessService> _projectAccess;
    private readonly OpportunityService _sut;

    public OpportunityServiceTests()
    {
        _db = DbContextFactory.Create();
        _notifications = new Mock<INotificationService>();
        _quoteDocuments = new Mock<IQuoteDocumentService>();
        _projectDocuments = new Mock<IProjectDocumentStagingService>();
        _designProjects = new Mock<IDesignProjectService>();
        _projectAccess = new Mock<IProjectAccessService>();
        _sut = new OpportunityService(
            _db,
            _notifications.Object,
            _quoteDocuments.Object,
            NullLogger<OpportunityService>.Instance,
            _projectDocuments.Object,
            new OpportunityClosureInvariantService(_db),
            _designProjects.Object,
            _projectAccess.Object,
            designCreatedNotifier: new DesignProjectCreatedNotifier(
                _db, _notifications.Object, NoReceiveNewHolders(), NullLogger<DesignProjectCreatedNotifier>.Instance));
    }
    private static IPermissionService NoReceiveNewHolders()
    {
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(item => item.FilterByRolePermissionAsync(
                It.IsAny<IReadOnlyCollection<int>>(), DesignProjectGrants.ReceiveNew, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int>());
        return permissions.Object;
    }

    public void Dispose() => _db.Dispose();

    // ---------------- History ----------------

    [Fact]
    public async Task ListHistoryAsync_ReadsNewStageFromStageChangeSnapshots()
    {
        var owner = await SeedUserAsync();
        var customer = await SeedCustomerAsync(owner.Id);
        var opportunity = await SeedOpportunityAsync(customer, owner);
        var resourceId = opportunity.Id.ToString();
        var start = DateTime.UtcNow.AddMinutes(-10);
        AuditLog Entry(int minute, string action, string? json) => new()
        {
            AuditId = Guid.NewGuid().ToString(),
            CreatedAt = start.AddMinutes(minute),
            ActorUserId = owner.Id,
            Action = action,
            ResourceType = EntityTypes.Opportunity,
            ResourceId = resourceId,
            Message = $"Opportunity #{resourceId} changed.",
            Status = "success",
            NewValueJson = json,
        };
        _db.AuditLogs.AddRange(
            Entry(1, "opportunity.stage-change", "{\"Stage\":4}"),
            Entry(2, "opportunity.stage-change", "{\"Stage\":\"Negotiation\"}"),
            Entry(3, "opportunity.stage-change", "{\"Stage\":"),
            Entry(4, "opportunity.update", "{\"Stage\":5}"),
            Entry(5, "opportunity.stage-change",
                "{\"Id\":7,\"Contracts\":[{\"Id\":2}],\"Stage\":5,\"Activities\":[{\"Content\":\"Khảo sát hiện trạng...[truncated]"));
        await _db.SaveChangesAsync();

        var history = await _sut.ListHistoryAsync(opportunity.Id, owner.Id, canSeeAll: false);

        Assert.NotNull(history);
        Assert.Equal(
            new OpportunityStage?[] { OpportunityStage.Lost, null, null, OpportunityStage.Negotiation, OpportunityStage.Won },
            history!.Select(item => item.Stage).ToArray());
    }

    // ---------------- Create ----------------

    [Fact]
    public async Task CreateAsync_WithoutManagePermission_Throws()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);

        var ex = await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.CreateAsync(
            new CreateOpportunityRequest
            {
                Name = "New deal",
                CustomerId = customer.Id,
                EstimatedValue = 1000,
                WinProbability = 20,
            },
            user.Id,
            canManage: false));

        Assert.Contains("quyền", ex.Message);
    }

    [Fact]
    public async Task CreateAsync_RejectsUnknownCustomer()
    {
        var user = await SeedUserAsync();

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.CreateAsync(
            new CreateOpportunityRequest
            {
                Name = "New deal",
                CustomerId = 9999,
                EstimatedValue = 1000,
                WinProbability = 20,
            },
            user.Id,
            canManage: true));
    }

    [Fact]
    public async Task CreateAsync_CapturesTheActiveCurrency()
    {
        _db.SiteSettings.Add(new SiteSettings { CurrencyCode = "USD", UsdVndRate = 25_000m });
        await _db.SaveChangesAsync();
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);

        var created = await _sut.CreateAsync(new CreateOpportunityRequest
        {
            Name = "New deal",
            CustomerId = customer.Id,
            OwnerUserId = user.Id,
            EstimatedValue = 100,
            WinProbability = 20,
        }, user.Id, canManage: true);

        Assert.Equal("USD", created.Currency);
        Assert.Equal("USD", (await _db.Opportunities.SingleAsync(
            opportunity => opportunity.Id == created.Id)).Currency);
    }

    [Theory]
    [InlineData(OpportunityStage.Qualification)]
    [InlineData(OpportunityStage.Proposal)]
    [InlineData(OpportunityStage.Negotiation)]
    [InlineData(OpportunityStage.Won)]
    [InlineData(OpportunityStage.Lost)]
    public async Task CreateAsync_RejectsAnyStageAfterProspecting(OpportunityStage stage)
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.CreateAsync(
            new CreateOpportunityRequest
            {
                Name = "New deal",
                CustomerId = customer.Id,
                Stage = stage,
                EstimatedValue = 1000,
                WinProbability = 50,
            },
            user.Id,
            canManage: true));
    }

    [Fact]
    public async Task CreateAsync_WithoutOwner_IsRefused()
    {
        var caller = await SeedUserAsync();
        var customer = await SeedCustomerAsync(caller.Id);

        var ex = await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.CreateAsync(
            new CreateOpportunityRequest
            {
                Name = "New deal",
                CustomerId = customer.Id,
                EstimatedValue = 500_000_000,
                WinProbability = 30,
            },
            caller.Id,
            canManage: true,
            canSeeAll: false));

        Assert.Contains("người phụ trách", ex.Message);
    }

    [Fact]
    public async Task CreateAsync_FiresAssignedNotification_WhenOwnerDiffersFromCaller()
    {
        var caller = await SeedUserAsync();
        var owner = await SeedUserAsync();
        var customer = await SeedCustomerAsync(caller.Id);

        await _sut.CreateAsync(
            new CreateOpportunityRequest
            {
                Name = "Deal",
                CustomerId = customer.Id,
                OwnerUserId = owner.Id,
                EstimatedValue = 1000,
                WinProbability = 10,
            },
            caller.Id,
            canManage: true,
            canSeeAll: true);

        _notifications.Verify(n => n.NotifyFromTemplateAsync(
                owner.Id,
                "opportunity.assigned",
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<string?>(),
                It.IsAny<int?>(),
                It.IsAny<string?>(),
                It.IsAny<string>()),
            Times.Once);
    }

    [Fact]
    public async Task CreateAsync_OrdinarySalesCannotAssignAnotherOwner()
    {
        var caller = await SeedUserAsync();
        var owner = await SeedUserAsync();
        var customer = await SeedCustomerAsync(caller.Id);

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.CreateAsync(
            new CreateOpportunityRequest
            {
                Name = "Foreign owner deal",
                CustomerId = customer.Id,
                OwnerUserId = owner.Id,
                EstimatedValue = 1000,
                WinProbability = 10,
            },
            caller.Id,
            canManage: true,
            canSeeAll: false));

        Assert.Empty(_db.Opportunities);
    }

    [Fact]
    public async Task CreateAsync_OrdinarySalesCannotUseAnotherOwnersCustomer()
    {
        var caller = await SeedUserAsync();
        var customerOwner = await SeedUserAsync();
        var customer = await SeedCustomerAsync(customerOwner.Id);

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.CreateAsync(
            new CreateOpportunityRequest
            {
                Name = "Foreign customer deal",
                CustomerId = customer.Id,
                EstimatedValue = 1000,
                WinProbability = 10,
            },
            caller.Id,
            canManage: true,
            canSeeAll: false,
            canSeeAllCustomers: false));

        Assert.Empty(_db.Opportunities);
    }

    [Fact]
    public async Task CreateAsync_RejectsUnknownOwnerEvenWithFullScope()
    {
        var caller = await SeedUserAsync();
        var customer = await SeedCustomerAsync(caller.Id);

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.CreateAsync(
            new CreateOpportunityRequest
            {
                Name = "Unknown owner deal",
                CustomerId = customer.Id,
                OwnerUserId = int.MaxValue,
                EstimatedValue = 1000,
                WinProbability = 10,
            },
            caller.Id,
            canManage: true,
            canSeeAll: true));

        Assert.Empty(_db.Opportunities);
    }

    // ---------------- Owner scoping (List / Get / Update / Delete) ----------------

    [Fact]
    public async Task ListAsync_WithoutSeeAll_OnlyReturnsOwnRows()
    {
        var salesA = await SeedUserAsync();
        var salesB = await SeedUserAsync();
        var customer = await SeedCustomerAsync(salesA.Id);

        await SeedOpportunityAsync(customer, salesA);
        await SeedOpportunityAsync(customer, salesA);
        await SeedOpportunityAsync(customer, salesB);

        var result = await _sut.ListAsync(salesA.Id, canSeeAll: false);
        Assert.Equal(2, result.Total);
        Assert.All(result.Items, o => Assert.Equal(salesA.Id, o.OwnerUserId));
    }

    [Fact]
    public async Task GetAsync_WithoutSeeAll_HidesOtherOwnersOpportunity()
    {
        var salesA = await SeedUserAsync();
        var salesB = await SeedUserAsync();
        var customer = await SeedCustomerAsync(salesA.Id);
        var op = await SeedOpportunityAsync(customer, salesB);

        var found = await _sut.GetAsync(op.Id, salesA.Id, canSeeAll: false);
        Assert.Null(found);
    }

    [Fact]
    public async Task GetAsync_WithContractView_ReturnsOnlyVisibleLinkedContracts()
    {
        var owner = await SeedUserAsync();
        var otherOwner = await SeedUserAsync();
        var customer = await SeedCustomerAsync(owner.Id);
        var opportunity = await SeedOpportunityAsync(customer, owner);
        _db.Contracts.AddRange(
            new Contract
            {
                ContractNumber = "HD-VISIBLE",
                CustomerId = customer.Id,
                OpportunityId = opportunity.Id,
                OwnerUserId = owner.Id,
                Status = ContractStatus.Signed,
                SignedDate = DateTime.UtcNow,
            },
            new Contract
            {
                ContractNumber = "HD-HIDDEN",
                CustomerId = customer.Id,
                OpportunityId = opportunity.Id,
                OwnerUserId = otherOwner.Id,
                Status = ContractStatus.Draft,
            });
        await _db.SaveChangesAsync();

        var found = await _sut.GetAsync(
            opportunity.Id,
            owner.Id,
            canSeeAll: false,
            canViewContracts: true,
            canViewAllContracts: false);

        var contract = Assert.Single(found!.Contracts);
        Assert.Equal("HD-VISIBLE", contract.ContractNumber);
    }

    [Fact]
    public async Task UpdateAsync_SalesWithoutSeeAll_CannotReassignToAnotherUser()
    {
        var salesA = await SeedUserAsync();
        var salesB = await SeedUserAsync();
        var customer = await SeedCustomerAsync(salesA.Id);
        var op = await SeedOpportunityAsync(customer, salesA);

        var ex = await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.UpdateAsync(
            op.Id,
            new UpdateOpportunityRequest
            {
                Name = op.Name,
                CustomerId = customer.Id,
                OwnerUserId = salesB.Id,
                EstimatedValue = op.EstimatedValue,
                WinProbability = op.WinProbability,
            },
            salesA.Id,
            canManage: true,
            canSeeAll: false));

        Assert.Contains("gán", ex.Message);
    }

    [Fact]
    public async Task UpdateAsync_OrdinarySalesCannotUseAnotherOwnersCustomer()
    {
        var caller = await SeedUserAsync();
        var customerOwner = await SeedUserAsync();
        var ownCustomer = await SeedCustomerAsync(caller.Id);
        var foreignCustomer = await SeedCustomerAsync(customerOwner.Id);
        var opportunity = await SeedOpportunityAsync(ownCustomer, caller);

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.UpdateAsync(
            opportunity.Id,
            new UpdateOpportunityRequest
            {
                Name = "Changed",
                CustomerId = foreignCustomer.Id,
                EstimatedValue = opportunity.EstimatedValue,
                WinProbability = opportunity.WinProbability,
            },
            caller.Id,
            canManage: true,
            canSeeAll: false,
            canSeeAllCustomers: false));

        var persisted = await _db.Opportunities.AsNoTracking().SingleAsync(item => item.Id == opportunity.Id);
        Assert.Equal(ownCustomer.Id, persisted.CustomerId);
        Assert.Equal(opportunity.Name, persisted.Name);
    }

    [Fact]
    public async Task UpdateAsync_OmittedOwner_PreservesCurrentOwner()
    {
        var caller = await SeedUserAsync();
        var customer = await SeedCustomerAsync(caller.Id);
        var opportunity = await SeedOpportunityAsync(customer, caller);

        await _sut.UpdateAsync(
            opportunity.Id,
            new UpdateOpportunityRequest
            {
                Name = "Updated",
                CustomerId = customer.Id,
                OwnerUserId = null,
                EstimatedValue = opportunity.EstimatedValue,
                WinProbability = opportunity.WinProbability,
            },
            caller.Id,
            canManage: true,
            canSeeAll: false,
            canSeeAllCustomers: false);

        var persisted = await _db.Opportunities.AsNoTracking().SingleAsync(item => item.Id == opportunity.Id);
        Assert.Equal(caller.Id, persisted.OwnerUserId);
    }

    [Fact]
    public async Task UpdateAsync_ProjectChange_MovesQuoteFilesAndUpdatesQuoteProject()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var oldProject = new OperationalProject { Code = "OP-OLD", Name = "Old", CustomerId = customer.Id };
        var newProject = new OperationalProject { Code = "OP-NEW", Name = "New", CustomerId = customer.Id };
        _db.OperationalProjects.AddRange(oldProject, newProject);
        await _db.SaveChangesAsync();
        _projectAccess.Setup(access => access.CanViewOperationalProjectAsync(
                user.Id, newProject.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var opportunity = await SeedOpportunityAsync(customer, user);
        opportunity.OperationalProjectId = oldProject.Id;
        var quote = new Quote
        {
            Code = "QT-MOVE",
            OpportunityId = opportunity.Id,
            CustomerId = opportunity.CustomerId,
            OperationalProjectId = oldProject.Id,
            OwnerUserId = user.Id,
        };
        var archived = new Quote
        {
            Code = "QT-MOVE-OLD",
            OpportunityId = opportunity.Id,
            CustomerId = opportunity.CustomerId,
            OperationalProjectId = oldProject.Id,
            OwnerUserId = user.Id,
            ArchivedAt = DateTime.UtcNow,
        };
        _db.Quotes.AddRange(quote, archived);
        await _db.SaveChangesAsync();
        var document = new QuoteDocument
        {
            QuoteId = quote.Id,
            FilePath = "/files/quotes/move.pdf",
            OriginalFileName = "move.pdf",
        };
        _db.QuoteDocuments.Add(document);
        await _db.SaveChangesAsync();

        await _sut.UpdateAsync(opportunity.Id, new UpdateOpportunityRequest
        {
            Name = opportunity.Name,
            CustomerId = customer.Id,
            OperationalProjectId = newProject.Id,
            OwnerUserId = user.Id,
            EstimatedValue = opportunity.EstimatedValue,
            WinProbability = opportunity.WinProbability,
        }, user.Id, canManage: true, canSeeAll: true);

        Assert.Equal(newProject.Id, quote.OperationalProjectId);
        Assert.Equal(newProject.Id, archived.OperationalProjectId);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFilesMoveAsync(
            oldProject.Id, newProject.Id,
            It.Is<IReadOnlyCollection<ProjectDocumentMoveDescriptor>>(files => files.Count == 1 &&
                files.Single().SourceEntityType == nameof(QuoteDocument) &&
                files.Single().SourceSlot == "file" &&
                files.Single().SourceRecordId == document.Id &&
                files.Single().Category == ProjectDocumentCategory.CrmPreDesign),
            user.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateAsync_WhenOpportunityHasNoProjectPreservesQuoteProjectAndChecksItsCustomer(bool changeCustomer)
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var replacement = await SeedCustomerAsync(user.Id);
        var opportunity = await SeedOpportunityAsync(customer, user);
        var project = new OperationalProject { Code = "OP-QUOTE-ONLY", Name = "Quote project", CustomerId = customer.Id };
        var quote = new Quote
        {
            Code = "QT-QUOTE-ONLY",
            CustomerId = customer.Id,
            Opportunity = opportunity,
            OperationalProject = project,
        };
        _db.Quotes.Add(quote);
        await _db.SaveChangesAsync();
        var request = new UpdateOpportunityRequest
        {
            Name = opportunity.Name,
            CustomerId = changeCustomer ? replacement.Id : customer.Id,
        };

        if (changeCustomer)
        {
            var error = await Assert.ThrowsAsync<OpportunityOperationException>(() =>
                _sut.UpdateAsync(opportunity.Id, request, user.Id, true, true));
            Assert.Equal("OPPORTUNITY_QUOTE_PROJECT_CUSTOMER_MISMATCH", error.Code);
        }
        else
        {
            await _sut.UpdateAsync(opportunity.Id, request, user.Id, true, true);
        }

        Assert.Equal(project.Id, quote.OperationalProjectId);
        Assert.Equal(customer.Id, quote.CustomerId);
    }

    [Fact]
    public async Task UpdateAsync_CustomerChangeWithoutProjectUpdatesArchivedQuotes()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var replacement = await SeedCustomerAsync(user.Id);
        var opportunity = await SeedOpportunityAsync(customer, user);
        var quote = new Quote
        {
            Code = "QT-ARCHIVED-CUSTOMER",
            CustomerId = customer.Id,
            Opportunity = opportunity,
            ArchivedAt = DateTime.UtcNow,
        };
        _db.Quotes.Add(quote);
        await _db.SaveChangesAsync();

        await _sut.UpdateAsync(opportunity.Id, new UpdateOpportunityRequest
        {
            Name = opportunity.Name,
            CustomerId = replacement.Id,
        }, user.Id, true, true);

        Assert.Equal(replacement.Id, quote.CustomerId);
        Assert.NotNull(quote.ArchivedAt);
    }

    [Fact]
    public async Task UpdateAsync_NullProject_PreservesProjectWithoutMovingFiles()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var project = new OperationalProject { Code = "OP-KEEP", Name = "Keep", CustomerId = customer.Id };
        _db.OperationalProjects.Add(project);
        await _db.SaveChangesAsync();
        var opportunity = await SeedOpportunityAsync(customer, user);
        opportunity.OperationalProjectId = project.Id;
        await _db.SaveChangesAsync();

        await _sut.UpdateAsync(opportunity.Id, new UpdateOpportunityRequest
        {
            Name = opportunity.Name,
            CustomerId = customer.Id,
            OperationalProjectId = null,
            OwnerUserId = user.Id,
            EstimatedValue = opportunity.EstimatedValue,
            WinProbability = opportunity.WinProbability,
        }, user.Id, canManage: true, canSeeAll: true);

        Assert.Equal(project.Id, opportunity.OperationalProjectId);
        _projectDocuments.Verify(staging => staging.StageExistingManagedFilesMoveAsync(
            It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<IReadOnlyCollection<ProjectDocumentMoveDescriptor>>(),
            It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(OpportunityStage.Won)]
    [InlineData(OpportunityStage.Lost)]
    public async Task UpdateAsync_TerminalOpportunity_IsRejected(OpportunityStage stage)
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var opportunity = await SeedOpportunityAsync(customer, user, stage);

        var exception = await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.UpdateAsync(
            opportunity.Id,
            new UpdateOpportunityRequest
            {
                Name = "Changed after close",
                CustomerId = customer.Id,
                OwnerUserId = user.Id,
                EstimatedValue = opportunity.EstimatedValue,
                WinProbability = opportunity.WinProbability,
            },
            user.Id,
            canManage: true,
            canSeeAll: true));

        Assert.Contains("đã kết thúc", exception.Message);
        Assert.Equal(opportunity.Name, (await _db.Opportunities.FindAsync(opportunity.Id))!.Name);
    }

    [Fact]
    public async Task DeleteAsync_SalesUser_CannotDeleteOtherOwnersOpportunity()
    {
        var salesA = await SeedUserAsync();
        var salesB = await SeedUserAsync();
        var customer = await SeedCustomerAsync(salesA.Id);
        var op = await SeedOpportunityAsync(customer, salesB);

        var removed = await _sut.DeleteAsync(op.Id, salesA.Id, canManage: true, canSeeAll: false);
        Assert.False(removed);
        Assert.NotNull(await _db.Opportunities.FindAsync(op.Id));
    }

    // ---------------- Stage transitions ----------------

    [Theory]
    [InlineData(OpportunityStage.Prospecting, OpportunityStage.Qualification)]
    [InlineData(OpportunityStage.Qualification, OpportunityStage.Proposal)]
    [InlineData(OpportunityStage.Proposal, OpportunityStage.Negotiation)]
    public async Task ChangeStageAsync_ForwardTransition_PersistsAndAddsActivity(
        OpportunityStage from, OpportunityStage to)
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var op = await SeedOpportunityAsync(customer, user, from);
        if (to == OpportunityStage.Proposal) await SeedAssessmentAsync(op, OpportunityAssessmentStatus.Approved);

        var response = await _sut.ChangeStageAsync(op.Id,
            new ChangeOpportunityStageRequest { TargetStage = to },
            user.Id, canManage: true, canSeeAll: true);

        Assert.NotNull(response);
        Assert.Equal(to, response!.Stage);
        Assert.Single(_db.OpportunityActivities.Where(a => a.Type == OpportunityActivityType.StageChange));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(OpportunityAssessmentStatus.Draft)]
    [InlineData(OpportunityAssessmentStatus.PendingApproval)]
    [InlineData(OpportunityAssessmentStatus.Stopped)]
    public async Task ChangeStageAsync_ToProposal_IsBlockedUntilGate1Passes(OpportunityAssessmentStatus? assessment)
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var op = await SeedOpportunityAsync(customer, user, OpportunityStage.Qualification);
        if (assessment is { } status) await SeedAssessmentAsync(op, status);

        var ex = await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.ChangeStageAsync(
            op.Id,
            new ChangeOpportunityStageRequest { TargetStage = OpportunityStage.Proposal },
            user.Id, canManage: true, canSeeAll: true));

        Assert.Equal("OPPORTUNITY_GATE1_REQUIRED", ex.Code);
        Assert.Equal(OpportunityStage.Qualification, (await _db.Opportunities.FindAsync(op.Id))!.Stage);
        Assert.False((await _sut.GetAsync(op.Id, user.Id, canSeeAll: true))!.Gate1Passed);
    }

    [Fact]
    public async Task GetAsync_Gate1Passed_IsTrueFromProposalOrWithAnApprovedAssessment()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var legacy = await SeedOpportunityAsync(customer, user, OpportunityStage.Proposal);
        var approved = await SeedOpportunityAsync(customer, user, OpportunityStage.Qualification);
        await SeedAssessmentAsync(approved, OpportunityAssessmentStatus.Approved);

        Assert.True((await _sut.GetAsync(legacy.Id, user.Id, canSeeAll: true))!.Gate1Passed);
        Assert.True((await _sut.GetAsync(approved.Id, user.Id, canSeeAll: true))!.Gate1Passed);
    }

    [Fact]
    public async Task ListAsync_QuoteEligibleOnly_LeavesOutOpportunitiesThatHaveNotPassedGate1()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var blocked = await SeedOpportunityAsync(customer, user, OpportunityStage.Prospecting);
        var passed = await SeedOpportunityAsync(customer, user, OpportunityStage.Qualification);
        await SeedAssessmentAsync(passed, OpportunityAssessmentStatus.Approved);
        var legacy = await SeedOpportunityAsync(customer, user, OpportunityStage.Proposal);
        await LinkProjectAsync(customer.Id, blocked, passed, legacy);

        var list = await _sut.ListAsync(user.Id, canSeeAll: true, quoteEligibleOnly: true);

        Assert.DoesNotContain(list.Items, item => item.Id == blocked.Id);
        Assert.Equal(new[] { passed.Id, legacy.Id }.Order(), list.Items.Select(item => item.Id).Order());
    }

    [Theory]
    [InlineData(OpportunityStage.Prospecting, OpportunityStage.Proposal)]
    [InlineData(OpportunityStage.Qualification, OpportunityStage.Prospecting)]
    [InlineData(OpportunityStage.Proposal, OpportunityStage.Won)]
    public async Task ChangeStageAsync_SkippedOrBackwardTransition_IsRejected(
        OpportunityStage from, OpportunityStage to)
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var op = await SeedOpportunityAsync(customer, user, from);

        var exception = await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.ChangeStageAsync(
            op.Id,
            new ChangeOpportunityStageRequest { TargetStage = to },
            user.Id, canManage: true, canSeeAll: true));

        Assert.Contains("tuần tự", exception.Message);
        Assert.Equal(from, (await _db.Opportunities.FindAsync(op.Id))!.Stage);
        Assert.Empty(_db.OpportunityActivities);
    }

    [Theory]
    [InlineData(OpportunityStage.Won, OpportunityStage.Prospecting)]
    [InlineData(OpportunityStage.Won, OpportunityStage.Lost)]
    [InlineData(OpportunityStage.Lost, OpportunityStage.Negotiation)]
    public async Task ChangeStageAsync_FromTerminal_IsRejected(OpportunityStage from, OpportunityStage to)
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var op = await SeedOpportunityAsync(customer, user, from);
        if (from == OpportunityStage.Lost)
        {
            op.LostReasonCode = "other";
            op.LostNote = "seeded";
            await _db.SaveChangesAsync();
        }

        var ex = await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.ChangeStageAsync(
            op.Id,
            new ChangeOpportunityStageRequest { TargetStage = to },
            user.Id, canManage: true, canSeeAll: true));

        Assert.Contains("giai đoạn", ex.Message);
    }

    [Fact]
    public async Task ChangeStageAsync_ToWon_WithoutSignedContract_IsRejected()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var op = await SeedOpportunityAsync(customer, user, OpportunityStage.Negotiation);

        var exception = await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.ChangeStageAsync(op.Id,
            new ChangeOpportunityStageRequest
            {
                TargetStage = OpportunityStage.Won,
            },
            user.Id, canManage: true, canSeeAll: true));

        Assert.Equal("OPPORTUNITY_SIGNED_CONTRACT_REQUIRED", exception.Code);
        Assert.Contains("liên kết với cơ hội", exception.Message);
        Assert.Contains("có ngày ký", exception.Message);
        Assert.Contains("không ở trạng thái Nháp hoặc Đã hủy", exception.Message);
        Assert.Equal(OpportunityStage.Negotiation, (await _db.Opportunities.FindAsync(op.Id))!.Stage);
    }

    [Fact]
    public async Task ChangeStageAsync_ToWon_WithDifferentCustomerContract_IsRejected()
    {
        var user = await SeedUserAsync();
        var opportunityCustomer = await SeedCustomerAsync(user.Id);
        var contractCustomer = await SeedCustomerAsync(user.Id);
        var opportunity = await SeedOpportunityAsync(
            opportunityCustomer, user, OpportunityStage.Negotiation);
        _db.Contracts.Add(new Contract
        {
            ContractNumber = $"HD-{Guid.NewGuid():N}",
            CustomerId = contractCustomer.Id,
            OpportunityId = opportunity.Id,
            Status = ContractStatus.Signed,
            SignedDate = DateTime.UtcNow,
            Value = 1_000_000m,
        });
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.ChangeStageAsync(
            opportunity.Id,
            new ChangeOpportunityStageRequest { TargetStage = OpportunityStage.Won },
            user.Id, canManage: true, canSeeAll: true));

        Assert.Equal(OpportunityStage.Negotiation,
            (await _db.Opportunities.FindAsync(opportunity.Id))!.Stage);
    }

    [Theory]
    [InlineData(ContractStatus.Draft, true)]
    [InlineData(ContractStatus.Cancelled, true)]
    [InlineData(ContractStatus.Signed, false)]
    public async Task ChangeStageAsync_ToWon_WithInvalidContractEvidence_IsRejected(
        ContractStatus status, bool hasSignedDate)
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var opportunity = await SeedOpportunityAsync(customer, user, OpportunityStage.Negotiation);
        _db.Contracts.Add(new Contract
        {
            ContractNumber = $"HD-{Guid.NewGuid():N}",
            CustomerId = customer.Id,
            OpportunityId = opportunity.Id,
            Status = status,
            SignedDate = hasSignedDate ? DateTime.UtcNow : null,
            Value = 1_000_000m,
        });
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.ChangeStageAsync(
            opportunity.Id,
            new ChangeOpportunityStageRequest { TargetStage = OpportunityStage.Won },
            user.Id, canManage: true, canSeeAll: true));
    }

    [Fact]
    public async Task ChangeStageAsync_ToWon_WithSignedContract_SetsProbability100AndClosedAt()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var op = await SeedOpportunityAsync(customer, user, OpportunityStage.Negotiation);
        _db.Contracts.Add(new Contract
        {
            ContractNumber = $"HD-{Guid.NewGuid():N}",
            CustomerId = customer.Id,
            OpportunityId = op.Id,
            Status = ContractStatus.Signed,
            SignedDate = DateTime.UtcNow,
            Value = 1_000_000m,
        });
        await _db.SaveChangesAsync();

        var response = await _sut.ChangeStageAsync(op.Id,
            new ChangeOpportunityStageRequest { TargetStage = OpportunityStage.Won },
            user.Id, canManage: true, canSeeAll: true);

        Assert.NotNull(response);
        Assert.Equal(OpportunityStage.Won, response!.Stage);
        Assert.Equal(100, response.WinProbability);
        Assert.NotNull(response.ClosedAt);
    }

    [Fact]
    public async Task ChangeStageAsync_ToWon_WithUnrelatedQuote_IsRejected()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var opportunity = await SeedOpportunityAsync(customer, user, OpportunityStage.Negotiation);
        var unrelatedOpportunity = await SeedOpportunityAsync(customer, user, OpportunityStage.Proposal);
        _db.Contracts.Add(new Contract
        {
            ContractNumber = $"HD-{Guid.NewGuid():N}",
            CustomerId = customer.Id,
            OpportunityId = opportunity.Id,
            Status = ContractStatus.Signed,
            SignedDate = DateTime.UtcNow,
            Value = 1_000_000m,
        });
        var quote = new Quote
        {
            Code = $"QT-{Guid.NewGuid():N}",
            OpportunityId = unrelatedOpportunity.Id,
            CustomerId = unrelatedOpportunity.CustomerId,
        };
        _db.Quotes.Add(quote);
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.ChangeStageAsync(
            opportunity.Id,
            new ChangeOpportunityStageRequest
            {
                TargetStage = OpportunityStage.Won,
                WonQuoteId = quote.Id,
            },
            user.Id, canManage: true, canSeeAll: true));

        Assert.Equal(OpportunityStage.Negotiation,
            (await _db.Opportunities.FindAsync(opportunity.Id))!.Stage);
    }

    [Fact]
    public async Task ChangeStageAsync_ToWon_WithUnrelatedTender_IsRejected()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var opportunity = await SeedOpportunityAsync(customer, user, OpportunityStage.Negotiation);
        var otherCustomer = await SeedCustomerAsync(user.Id);
        _db.Contracts.Add(new Contract
        {
            ContractNumber = $"HD-{Guid.NewGuid():N}",
            CustomerId = customer.Id,
            OpportunityId = opportunity.Id,
            Status = ContractStatus.Signed,
            SignedDate = DateTime.UtcNow,
            Value = 1_000_000m,
        });
        var tender = new Tender
        {
            Code = $"TD-{Guid.NewGuid():N}",
            Name = "Unrelated tender",
            CustomerId = otherCustomer.Id,
            SubmissionDeadline = DateTime.UtcNow.AddDays(1),
            WonOpportunityId = opportunity.Id,
            Status = TenderStatus.Won,
        };
        _db.Tenders.Add(tender);
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.ChangeStageAsync(
            opportunity.Id,
            new ChangeOpportunityStageRequest
            {
                TargetStage = OpportunityStage.Won,
                WonTenderId = tender.Id,
            },
            user.Id, canManage: true, canSeeAll: true));

        Assert.Equal(OpportunityStage.Negotiation,
            (await _db.Opportunities.FindAsync(opportunity.Id))!.Stage);
    }

    [Fact]
    public async Task ChangeStageAsync_ToLost_WithoutReason_IsRejected()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var op = await SeedOpportunityAsync(customer, user);

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.ChangeStageAsync(
            op.Id,
            new ChangeOpportunityStageRequest { TargetStage = OpportunityStage.Lost },
            user.Id, canManage: true, canSeeAll: true));
    }

    [Fact]
    public async Task ChangeStageAsync_ToLost_WithUnknownReasonCode_IsRejected()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var op = await SeedOpportunityAsync(customer, user);

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.ChangeStageAsync(
            op.Id,
            new ChangeOpportunityStageRequest
            {
                TargetStage = OpportunityStage.Lost,
                LostReasonCode = "does-not-exist",
                LostNote = "n/a",
            },
            user.Id, canManage: true, canSeeAll: true));
    }

    [Fact]
    public async Task ChangeStageAsync_ToLost_WithInactiveReason_IsRejected()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var opportunity = await SeedOpportunityAsync(customer, user);
        SeedLostReason("inactive");
        var reason = await _db.MasterDataOptions.SingleAsync(item => item.Code == "inactive");
        reason.IsActive = false;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.ChangeStageAsync(
            opportunity.Id,
            new ChangeOpportunityStageRequest
            {
                TargetStage = OpportunityStage.Lost,
                LostReasonCode = reason.Code,
                LostNote = "Không còn sử dụng",
            },
            user.Id, canManage: true, canSeeAll: true));
    }

    [Fact]
    public async Task ChangeStageAsync_ToLost_WithoutNote_IsRejected()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var opportunity = await SeedOpportunityAsync(customer, user);
        SeedLostReason("price");

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.ChangeStageAsync(
            opportunity.Id,
            new ChangeOpportunityStageRequest
            {
                TargetStage = OpportunityStage.Lost,
                LostReasonCode = "price",
                LostNote = " ",
            },
            user.Id, canManage: true, canSeeAll: true));
    }

    [Fact]
    public async Task ChangeStageAsync_ToLost_WithValidReason_PersistsReasonAndNote()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var op = await SeedOpportunityAsync(customer, user);
        SeedLostReason("price");

        var response = await _sut.ChangeStageAsync(op.Id,
            new ChangeOpportunityStageRequest
            {
                TargetStage = OpportunityStage.Lost,
                LostReasonCode = "price",
                LostNote = "Khách bảo giá cao.",
            },
            user.Id, canManage: true, canSeeAll: true);

        Assert.NotNull(response);
        Assert.Equal(OpportunityStage.Lost, response!.Stage);
        Assert.Equal("price", response.LostReasonCode);
        Assert.Equal("Khách bảo giá cao.", response.LostNote);
        Assert.Equal(0, response.WinProbability);
    }

    // ---------------- Pipeline ----------------

    [Fact]
    public async Task GetPipelineAsync_GroupsBucketedByStage_WithTotals()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);

        await SeedOpportunityAsync(customer, user, OpportunityStage.Prospecting, value: 100);
        await SeedOpportunityAsync(customer, user, OpportunityStage.Prospecting, value: 200);
        await SeedOpportunityAsync(customer, user, OpportunityStage.Negotiation, value: 500);

        var pipeline = await _sut.GetPipelineAsync(user.Id, canSeeAll: true);

        Assert.Equal(6, pipeline.Columns.Count);
        var prospecting = pipeline.Columns.Single(c => c.Stage == OpportunityStage.Prospecting);
        Assert.Equal(2, prospecting.Count);
        Assert.Equal(300, prospecting.TotalValue);
        var negotiation = pipeline.Columns.Single(c => c.Stage == OpportunityStage.Negotiation);
        Assert.Equal(500, negotiation.TotalValue);
    }

    [Fact]
    public async Task GetPipelineAsync_WithoutSeeAll_OnlyCountsOwnRows()
    {
        var salesA = await SeedUserAsync();
        var salesB = await SeedUserAsync();
        var customer = await SeedCustomerAsync(salesA.Id);

        await SeedOpportunityAsync(customer, salesA, OpportunityStage.Prospecting, value: 100);
        await SeedOpportunityAsync(customer, salesB, OpportunityStage.Prospecting, value: 999);

        var pipeline = await _sut.GetPipelineAsync(salesA.Id, canSeeAll: false);
        var prospecting = pipeline.Columns.Single(c => c.Stage == OpportunityStage.Prospecting);
        Assert.Equal(1, prospecting.Count);
        Assert.Equal(100, prospecting.TotalValue);
    }

    // ---------------- Regression guards for edge cases ----------------

    [Fact]
    public async Task GetAsync_WithUnknownId_ReturnsNull()
    {
        var user = await SeedUserAsync();
        var found = await _sut.GetAsync(999_999, user.Id, canSeeAll: true);
        Assert.Null(found);
    }

    [Fact]
    public async Task UpdateAsync_WithUnknownId_ReturnsNull()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);

        var response = await _sut.UpdateAsync(
            999_999,
            new UpdateOpportunityRequest
            {
                Name = "ghost",
                CustomerId = customer.Id,
                EstimatedValue = 1,
                WinProbability = 1,
            },
            user.Id,
            canManage: true,
            canSeeAll: true);

        Assert.Null(response);
    }

    [Fact]
    public async Task UpdateAsync_WithoutManagePermission_Throws()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var op = await SeedOpportunityAsync(customer, user);

        await Assert.ThrowsAsync<OpportunityOperationException>(() => _sut.UpdateAsync(
            op.Id,
            new UpdateOpportunityRequest
            {
                Name = "renamed",
                CustomerId = customer.Id,
                EstimatedValue = 1,
                WinProbability = 1,
            },
            user.Id,
            canManage: false,
            canSeeAll: true));
    }

    [Fact]
    public async Task DeleteAsync_WithoutManagePermission_ReturnsFalse()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var op = await SeedOpportunityAsync(customer, user);

        var removed = await _sut.DeleteAsync(op.Id, user.Id, canManage: false, canSeeAll: true);
        Assert.False(removed);
        Assert.NotNull(await _db.Opportunities.FindAsync(op.Id));
    }

    [Fact]
    public async Task DeleteAsync_RemovesQuotesAndClearsPreservedReferences()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var opportunity = await SeedOpportunityAsync(customer, user);
        var quote = new Quote
        {
            Code = "QT-DELETE-OPPORTUNITY",
            OpportunityId = opportunity.Id,
            CustomerId = opportunity.CustomerId,
            OwnerUserId = user.Id,
            AreaSqm = 1,
            UnitPricePerSqm = 1,
            Subtotal = 1,
            GrandTotal = 1,
        };
        _db.Quotes.Add(quote);
        await _db.SaveChangesAsync();
        _db.QuoteItems.Add(new QuoteItem
        {
            QuoteId = quote.Id,
            Name = "Owned quote item",
            Unit = "item",
            Quantity = 1,
            UnitPrice = 1,
            Amount = 1,
        });
        var contract = new Contract
        {
            ContractNumber = "HD-DELETE-OPPORTUNITY",
            CustomerId = customer.Id,
            OpportunityId = opportunity.Id,
            QuoteId = quote.Id,
            OwnerUserId = user.Id,
        };
        var survey = new Survey
        {
            Code = "SV-DELETE-OPPORTUNITY",
            Location = "Preserved survey",
            SurveyDate = DateTime.UtcNow,
            LinkedOpportunityId = opportunity.Id,
        };
        var lead = new Lead
        {
            Name = "Preserved lead",
            Phone = "0900000999",
            SourceCode = "marketing",
            ConvertedOpportunityId = opportunity.Id,
        };
        var tender = new Tender
        {
            Code = "TD-DELETE-OPPORTUNITY",
            Name = "Preserved tender",
            CustomerId = customer.Id,
            SubmissionDeadline = DateTime.UtcNow.AddDays(1),
            WonOpportunityId = opportunity.Id,
        };
        _db.AddRange(contract, survey, lead, tender);
        _db.EntityTranslations.AddRange(
            new EntityTranslation
            {
                EntityType = "Opportunity",
                EntityId = opportunity.Id,
                FieldName = "Name",
                LanguageCode = "en",
                Value = "Deleted opportunity",
            },
            new EntityTranslation
            {
                EntityType = "Quote",
                EntityId = quote.Id,
                FieldName = "PackageDescription",
                LanguageCode = "en",
                Value = "Deleted quote",
            });
        await _db.SaveChangesAsync();

        Assert.True(await _sut.DeleteAsync(
            opportunity.Id, user.Id, canManage: true, canSeeAll: true));

        Assert.False(await _db.Opportunities.AnyAsync(row => row.Id == opportunity.Id));
        Assert.False(await _db.Quotes.AnyAsync(row => row.Id == quote.Id));
        _quoteDocuments.Verify(service => service.DeleteQuoteFiles(quote.Id), Times.Once);
        Assert.False(await _db.QuoteItems.AnyAsync(row => row.QuoteId == quote.Id));
        Assert.False(await _db.EntityTranslations.AnyAsync(row =>
            (row.EntityType == "Opportunity" && row.EntityId == opportunity.Id)
            || (row.EntityType == "Quote" && row.EntityId == quote.Id)));
        Assert.Null((await _db.Contracts.FindAsync(contract.Id))!.OpportunityId);
        Assert.Null((await _db.Contracts.FindAsync(contract.Id))!.QuoteId);
        Assert.Null((await _db.Surveys.FindAsync(survey.Id))!.LinkedOpportunityId);
        Assert.Null((await _db.Leads.FindAsync(lead.Id))!.ConvertedOpportunityId);
        Assert.Null((await _db.Tenders.FindAsync(tender.Id))!.WonOpportunityId);
        Assert.NotNull(await _db.Customers.FindAsync(customer.Id));
        Assert.NotNull(await _db.Users.FindAsync(user.Id));
    }

    [Fact]
    public async Task ChangeStageAsync_SameStage_IsNoOpAndDoesNotEmitActivity()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var op = await SeedOpportunityAsync(customer, user, OpportunityStage.Prospecting);
        var before = await _db.OpportunityActivities.CountAsync();

        var response = await _sut.ChangeStageAsync(
            op.Id,
            new ChangeOpportunityStageRequest { TargetStage = OpportunityStage.Prospecting },
            user.Id, canManage: true, canSeeAll: true);

        Assert.NotNull(response);
        Assert.Equal(OpportunityStage.Prospecting, response!.Stage);
        Assert.Equal(before, await _db.OpportunityActivities.CountAsync());
    }

    [Fact]
    public async Task ChangeStageAsync_WithUnknownId_ReturnsNull()
    {
        var user = await SeedUserAsync();
        var response = await _sut.ChangeStageAsync(
            999_999,
            new ChangeOpportunityStageRequest { TargetStage = OpportunityStage.Qualification },
            user.Id, canManage: true, canSeeAll: true);
        Assert.Null(response);
    }

    [Fact]
    public async Task ChangeStageAsync_WithoutSeeAll_HidesOtherOwners()
    {
        var salesA = await SeedUserAsync();
        var salesB = await SeedUserAsync();
        var customer = await SeedCustomerAsync(salesA.Id);
        var op = await SeedOpportunityAsync(customer, salesB, OpportunityStage.Prospecting);

        var response = await _sut.ChangeStageAsync(
            op.Id,
            new ChangeOpportunityStageRequest { TargetStage = OpportunityStage.Qualification },
            salesA.Id, canManage: true, canSeeAll: false);

        Assert.Null(response);
        // Original row is untouched
        var reloaded = await _db.Opportunities.FindAsync(op.Id);
        Assert.Equal(OpportunityStage.Prospecting, reloaded!.Stage);
    }

    [Fact]
    public async Task AddActivityAsync_PersistsAndBumpsUpdatedAt()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var op = await SeedOpportunityAsync(customer, user);
        var originalUpdatedAt = op.UpdatedAt;

        var response = await _sut.AddActivityAsync(
            op.Id,
            new AddOpportunityActivityRequest
            {
                Type = OpportunityActivityType.Note,
                Content = "  call notes  ",
            },
            user.Id,
            canSeeAll: false);

        Assert.NotNull(response);
        Assert.Equal("call notes", response!.Content);
        Assert.Equal(user.Id, response.CreatedByUserId);

        var reloaded = await _db.Opportunities.FindAsync(op.Id);
        Assert.True(reloaded!.UpdatedAt >= originalUpdatedAt);
    }

    [Fact]
    public async Task AddActivityAsync_UnknownOpportunity_ReturnsNull()
    {
        var user = await SeedUserAsync();
        var response = await _sut.AddActivityAsync(
            999_999,
            new AddOpportunityActivityRequest { Type = OpportunityActivityType.Note, Content = "x" },
            user.Id,
            canSeeAll: true);
        Assert.Null(response);
    }

    [Fact]
    public async Task AddActivityAsync_WithoutSeeAll_HidesOtherOwners()
    {
        var salesA = await SeedUserAsync();
        var salesB = await SeedUserAsync();
        var customer = await SeedCustomerAsync(salesA.Id);
        var op = await SeedOpportunityAsync(customer, salesB);

        var response = await _sut.AddActivityAsync(
            op.Id,
            new AddOpportunityActivityRequest { Type = OpportunityActivityType.Note, Content = "peek" },
            salesA.Id,
            canSeeAll: false);
        Assert.Null(response);
    }

    [Fact]
    public async Task CreateAsync_WithSameOwnerAsCaller_DoesNotFireAssignedNotification()
    {
        var caller = await SeedUserAsync();
        var customer = await SeedCustomerAsync(caller.Id);

        await _sut.CreateAsync(
            new CreateOpportunityRequest
            {
                Name = "own deal",
                CustomerId = customer.Id,
                OwnerUserId = caller.Id,
                EstimatedValue = 1_000,
                WinProbability = 30,
            },
            caller.Id,
            canManage: true);

        _notifications.Verify(n => n.NotifyFromTemplateAsync(
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<string?>(),
                It.IsAny<int?>(),
                It.IsAny<string?>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task ListAsync_ClampsPageSizeToMaxAndFloors()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        for (var i = 0; i < 3; i++)
            await SeedOpportunityAsync(customer, user);

        // pageSize < 1 → floored to 1
        var floored = await _sut.ListAsync(user.Id, canSeeAll: true, pageSize: 0);
        Assert.Equal(1, floored.PageSize);
        Assert.Single(floored.Items);

        // pageSize > 100 → capped at 100
        var capped = await _sut.ListAsync(user.Id, canSeeAll: true, pageSize: 999);
        Assert.Equal(100, capped.PageSize);

        // page < 1 → floored to 1
        var page = await _sut.ListAsync(user.Id, canSeeAll: true, page: 0);
        Assert.Equal(1, page.Page);
    }

    [Fact]
    public async Task ListAsync_FiltersByMinAndMaxValue()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        await SeedOpportunityAsync(customer, user, value: 100);
        await SeedOpportunityAsync(customer, user, value: 500);
        await SeedOpportunityAsync(customer, user, value: 2_000);

        var band = await _sut.ListAsync(user.Id, canSeeAll: true, minValue: 200, maxValue: 1_000);
        Assert.Single(band.Items);
        Assert.Equal(500, band.Items[0].EstimatedValue);
    }

    [Fact]
    public async Task ListAsync_FiltersByExpectedCloseRange()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);

        var oldOp = await SeedOpportunityAsync(customer, user);
        oldOp.ExpectedCloseDate = new DateTime(2026, 1, 1);
        var newOp = await SeedOpportunityAsync(customer, user);
        newOp.ExpectedCloseDate = new DateTime(2026, 12, 31);
        await _db.SaveChangesAsync();

        var result = await _sut.ListAsync(
            user.Id,
            canSeeAll: true,
            expectedCloseFrom: new DateTime(2026, 6, 1),
            expectedCloseTo: new DateTime(2027, 1, 1));

        Assert.Single(result.Items);
        Assert.Equal(newOp.Id, result.Items[0].Id);
    }

    [Fact]
    public async Task ListAsync_QuoteEligibleOnly_ExcludesLostAndWonWithWinningQuote()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);
        var open = await SeedOpportunityAsync(customer, user, OpportunityStage.Proposal);
        var wonWithoutQuote = await SeedOpportunityAsync(customer, user, OpportunityStage.Won);
        var lost = await SeedOpportunityAsync(customer, user, OpportunityStage.Lost);
        var wonWithQuote = await SeedOpportunityAsync(customer, user, OpportunityStage.Won);
        await LinkProjectAsync(customer.Id, open, wonWithoutQuote, lost, wonWithQuote);
        var winningQuote = new Quote
        {
            Code = $"QT-TEST-{Guid.NewGuid():N}",
            OpportunityId = wonWithQuote.Id,
            CustomerId = wonWithQuote.CustomerId,
            OwnerUserId = user.Id,
            ValidUntil = DateTime.UtcNow.AddDays(30),
        };
        _db.Quotes.Add(winningQuote);
        await _db.SaveChangesAsync();
        wonWithQuote.WonQuoteId = winningQuote.Id;
        await _db.SaveChangesAsync();

        var result = await _sut.ListAsync(user.Id, canSeeAll: true, quoteEligibleOnly: true);

        Assert.Equal(2, result.Total);
        Assert.Contains(result.Items, item => item.Id == open.Id);
        Assert.Contains(result.Items, item => item.Id == wonWithoutQuote.Id);
        Assert.DoesNotContain(result.Items, item => item.Id == wonWithQuote.Id);

        var byId = await _sut.ListAsync(user.Id, canSeeAll: true,
            search: $"#{open.Id}", quoteEligibleOnly: true);
        Assert.Single(byId.Items);
        Assert.Equal(open.Id, byId.Items[0].Id);
    }

    [Fact]
    public async Task ListAsync_DefaultSort_IsExpectedCloseAscWithNullsLast()
    {
        var user = await SeedUserAsync();
        var customer = await SeedCustomerAsync(user.Id);

        var noDate = await SeedOpportunityAsync(customer, user);
        // noDate has null ExpectedCloseDate by default helper

        var far = await SeedOpportunityAsync(customer, user);
        far.ExpectedCloseDate = new DateTime(2027, 6, 1);
        var soon = await SeedOpportunityAsync(customer, user);
        soon.ExpectedCloseDate = new DateTime(2026, 8, 15);
        await _db.SaveChangesAsync();

        var result = await _sut.ListAsync(user.Id, canSeeAll: true);
        var ids = result.Items.Select(i => i.Id).ToList();

        Assert.Equal(new[] { soon.Id, far.Id, noDate.Id }, ids);
    }

    // ---------------- Helpers ----------------

    [Fact]
    public async Task ListAsync_CountsEveryStageUnderTheOtherFilters()
    {
        var owner = await SeedUserAsync();
        var customer = await SeedCustomerAsync(owner.Id);
        await SeedOpportunityAsync(customer, owner, OpportunityStage.Prospecting, value: 10m);
        await SeedOpportunityAsync(customer, owner, OpportunityStage.Proposal, value: 900m);
        await SeedOpportunityAsync(customer, owner, OpportunityStage.Proposal, value: 10m);

        var list = await _sut.ListAsync(owner.Id, canSeeAll: true, stage: OpportunityStage.Prospecting, maxValue: 100m);

        Assert.Equal(1, list.Total);
        Assert.Equal(1, list.StageCounts["Prospecting"]);
        Assert.Equal(1, list.StageCounts["Proposal"]);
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

    private async Task<Customer> SeedCustomerAsync(int ownerId)
    {
        var customer = new Customer
        {
            Name = "Test Customer " + Guid.NewGuid().ToString("N")[..6],
            Type = CustomerType.Individual,
            SourceCode = "marketing",
            OwnerUserId = ownerId,
            CreatedByUserId = ownerId,
        };
        _db.Customers.Add(customer);
        await _db.SaveChangesAsync();
        return customer;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PreviewDesignAsync_SaysWhetherTheCallerMayAssignTheTeam(bool managesTeam)
    {
        var owner = await SeedUserAsync();
        var customer = await SeedCustomerAsync(owner.Id);
        var opportunity = await SeedOpportunityAsync(customer, owner);
        var project = new OperationalProject
        {
            Code = "TMP-PREVIEW",
            Name = "Preview project",
            CustomerId = customer.Id,
        };
        _db.OperationalProjects.Add(project);
        await _db.SaveChangesAsync();
        _projectAccess.Setup(item => item.CanViewOperationalProjectAsync(
            owner.Id, project.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _projectAccess.Setup(item => item.CanManageTeamAsync(
            owner.Id, project.Id, It.IsAny<CancellationToken>())).ReturnsAsync(managesTeam);

        var preview = await _sut.PreviewDesignAsync(opportunity.Id, owner.Id, false, project.Id);

        Assert.Equal("create", preview!.State);
        Assert.Equal(managesTeam, preview.CanAssignTeam);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StartDesignAsync_TellsTheDesignTeamOnlyWhenADossierIsCreated(bool created)
    {
        var sales = await SeedUserAsync();
        var designLead = await SeedUserAsync();
        var customer = await SeedCustomerAsync(sales.Id);
        var project = new OperationalProject { Code = "OP-DESIGN-NOTICE", Name = "Nhà xưởng Bình Dương", CustomerId = customer.Id };
        _db.OperationalProjects.Add(project);
        await _db.SaveChangesAsync();
        var opportunity = await SeedOpportunityAsync(customer, sales, OpportunityStage.Proposal);
        opportunity.OperationalProjectId = project.Id;
        await _db.SaveChangesAsync();
        _projectAccess.Setup(item => item.CanViewOperationalProjectAsync(sales.Id, project.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var dossier = new DesignProjectResponse
        {
            Id = 77,
            ProjectCode = "DP-2026-077",
            Name = "Thiết kế nhà xưởng Bình Dương",
            DesignLeadUserId = designLead.Id,
            ProjectManagerUserId = sales.Id,
        };
        _designProjects.Setup(item => item.EnsureForOpportunityAsync(opportunity.Id, sales.Id, false, It.IsAny<StartOpportunityDesignRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EnsureDesignProjectResult(dossier, created));

        await _sut.StartDesignAsync(opportunity.Id, sales.Id, canSeeAll: false,
            new StartOpportunityDesignRequest { OperationalProjectId = opportunity.OperationalProjectId });

        // The salesperson who started it is not told about their own action.
        _notifications.Verify(n => n.NotifyManyFromTemplateAsync(
            It.Is<IEnumerable<int>>(ids => ids.SequenceEqual(new[] { designLead.Id })),
            DesignProjectCreatedNotifier.Template,
            It.Is<IDictionary<string, string>>(data =>
                data["projectCode"] == "DP-2026-077" && data["opportunityName"] == opportunity.Name),
            "DesignProject", 77, "/admin/design-projects/77", "vi"), created ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task StartDesignAsync_IsRefusedForAnArchivedOpportunity()
    {
        var sales = await SeedUserAsync();
        var customer = await SeedCustomerAsync(sales.Id);
        var opportunity = await SeedOpportunityAsync(customer, sales, OpportunityStage.Proposal);
        opportunity.ArchivedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var refused = await Assert.ThrowsAsync<RecordArchiveException>(() => _sut.StartDesignAsync(
            opportunity.Id, sales.Id, canSeeAll: false, new StartOpportunityDesignRequest { Name = "Thiết kế" }));

        Assert.Equal(RecordArchiving.ArchivedCode, refused.Code);
        _designProjects.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task StartDesignAsync_TellsEveryHolderOfTheReceiveNewPermissionExceptTheCaller()
    {
        var sales = await SeedUserAsync();
        var designHead = await SeedUserAsync();
        var customer = await SeedCustomerAsync(sales.Id);
        var project = new OperationalProject { Code = "OP-DESIGN-HEAD", Name = "Showroom Quận 7", CustomerId = customer.Id };
        _db.OperationalProjects.Add(project);
        await _db.SaveChangesAsync();
        var opportunity = await SeedOpportunityAsync(customer, sales, OpportunityStage.Proposal);
        opportunity.OperationalProjectId = project.Id;
        await _db.SaveChangesAsync();
        _projectAccess.Setup(item => item.CanViewOperationalProjectAsync(sales.Id, project.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(item => item.FilterByRolePermissionAsync(
                It.IsAny<IReadOnlyCollection<int>>(), DesignProjectGrants.ReceiveNew, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { designHead.Id, sales.Id });
        var sut = new OpportunityService(_db, _notifications.Object, _quoteDocuments.Object,
            NullLogger<OpportunityService>.Instance, _projectDocuments.Object,
            new OpportunityClosureInvariantService(_db), _designProjects.Object, _projectAccess.Object,
            designCreatedNotifier: new DesignProjectCreatedNotifier(
                _db, _notifications.Object, permissions.Object, NullLogger<DesignProjectCreatedNotifier>.Instance));
        var dossier = new DesignProjectResponse { Id = 78, ProjectCode = "DP-2026-078", Name = "Thiết kế showroom" };
        _designProjects.Setup(item => item.EnsureForOpportunityAsync(opportunity.Id, sales.Id, false, It.IsAny<StartOpportunityDesignRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EnsureDesignProjectResult(dossier, true));

        await sut.StartDesignAsync(opportunity.Id, sales.Id, canSeeAll: false,
            new StartOpportunityDesignRequest { OperationalProjectId = opportunity.OperationalProjectId });

        _notifications.Verify(n => n.NotifyManyFromTemplateAsync(
            It.Is<IEnumerable<int>>(ids => ids.SequenceEqual(new[] { designHead.Id })),
            DesignProjectCreatedNotifier.Template,
            It.IsAny<IDictionary<string, string>>(),
            "DesignProject", 78, "/admin/design-projects/78", "vi"), Times.Once());
    }

    private async Task<Opportunity> SeedOpportunityAsync(
        Customer customer,
        ApplicationUser owner,
        OpportunityStage stage = OpportunityStage.Prospecting,
        decimal value = 1_000_000m)
    {
        var op = new Opportunity
        {
            Name = "Deal " + Guid.NewGuid().ToString("N")[..6],
            CustomerId = customer.Id,
            OwnerUserId = owner.Id,
            EstimatedValue = value,
            WinProbability = 25,
            Stage = stage,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
        };
        _db.Opportunities.Add(op);
        await _db.SaveChangesAsync();
        return op;
    }

    private async Task LinkProjectAsync(int customerId, params Opportunity[] opportunities)
    {
        var project = new OperationalProject { Code = "P-ELIGIBLE", Name = "Quote project", CustomerId = customerId };
        foreach (var opportunity in opportunities)
            opportunity.OperationalProject = project;
        await _db.SaveChangesAsync();
    }

    private async Task SeedAssessmentAsync(Opportunity opportunity, OpportunityAssessmentStatus status)
    {
        _db.OpportunityAssessments.Add(new OpportunityAssessment { OpportunityId = opportunity.Id, Status = status });
        await _db.SaveChangesAsync();
    }

    private void SeedLostReason(string code)
    {
        if (_db.MasterDataOptions.Any(m => m.Category == "opportunity_lost_reason" && m.Code == code))
            return;

        _db.MasterDataOptions.Add(new MasterDataOption
        {
            Category = "opportunity_lost_reason",
            Code = code,
            Name = code,
            SortOrder = 1,
            IsActive = true,
        });
        _db.SaveChanges();
    }
}
