using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class LeadServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly Mock<IPermissionService> _permissions;
    private readonly Mock<INotificationService> _notifications;
    private readonly LeadService _sut;

    public LeadServiceTests()
    {
        _db = DbContextFactory.Create();
        _permissions = new Mock<IPermissionService>();
        _notifications = new Mock<INotificationService>();
        var hardDelete = HardDeleteTestServices.Create(_db, Mock.Of<IProjectDocumentStagingService>());
        _sut = new LeadService(
            _db,
            _permissions.Object,
            _notifications.Object,
            NullLogger<LeadService>.Instance,
            hardDelete.CrmPlans,
            hardDelete.Operations);
    }

    public void Dispose() => _db.Dispose();

    // ---------------- Create ----------------

    [Fact]
    public async Task CreateAsync_RequiresPhoneOrEmail()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");

        var ex = await Assert.ThrowsAsync<LeadOperationException>(() => _sut.CreateAsync(
            new CreateLeadRequest { Name = "Ms. Nga", SourceCode = "marketing" },
            sales.Id,
            canManage: true));

        Assert.Contains("ít nhất một", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_db.Leads);
    }

    [Fact]
    public async Task CreateAsync_RejectsUnknownSourceCode()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing"); // only marketing seeded

        var ex = await Assert.ThrowsAsync<LeadOperationException>(() => _sut.CreateAsync(
            new CreateLeadRequest { Name = "Ms. Nga", Phone = "0900000000", SourceCode = "tiktok" },
            sales.Id,
            canManage: true));

        Assert.Contains("SourceCode", ex.Message);
    }

    [Fact]
    public async Task CreateAsync_RejectsInactiveSource()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing", isActive: false);

        await Assert.ThrowsAsync<LeadOperationException>(() => _sut.CreateAsync(
            new CreateLeadRequest { Name = "Ms. Nga", Phone = "0900000000", SourceCode = "marketing" },
            sales.Id,
            canManage: true));
    }

    [Fact]
    public async Task CreateAsync_WithoutManagePermission_Throws()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");

        await Assert.ThrowsAsync<LeadOperationException>(() => _sut.CreateAsync(
            new CreateLeadRequest { Name = "Ms. Nga", Phone = "0900000000", SourceCode = "marketing" },
            sales.Id,
            canManage: false));
    }

    [Fact]
    public async Task CreateAsync_PersistsLeadWithProvidedOwner()
    {
        var creator = await SeedUserAsync(UserRole.USER);
        var owner = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        AllowManageLeads(owner.Id);

        var response = await _sut.CreateAsync(
            new CreateLeadRequest
            {
                Name = "Ms. Nga",
                CompanyName = "ACME",
                Phone = "0900000000",
                SourceCode = "marketing",
                OwnerUserId = owner.Id,
                Note = "referred by CEO",
            },
            creator.Id,
            canManage: true);

        Assert.Equal(owner.Id, response.OwnerUserId);
        Assert.Equal(LeadStatus.New, response.Status);
        Assert.Equal("marketing", response.SourceCode);

        var saved = Assert.Single(_db.Leads);
        Assert.Equal(creator.Id, saved.CreatedByUserId);
    }

    [Fact]
    public async Task CreateAsync_RoundRobin_PicksUserWithFewestOpenLeads()
    {
        var creator = await SeedUserAsync(UserRole.USER);
        var salesA = await SeedUserAsync(UserRole.USER);
        var salesB = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        AllowManageLeads(salesA.Id);
        AllowManageLeads(salesB.Id);

        // salesA already owns 2 open leads; salesB owns 0.
        _db.Leads.AddRange(
            new Lead { Name = "L1", SourceCode = "marketing", Phone = "1", OwnerUserId = salesA.Id, Status = LeadStatus.New },
            new Lead { Name = "L2", SourceCode = "marketing", Phone = "1", OwnerUserId = salesA.Id, Status = LeadStatus.Contacted });
        await _db.SaveChangesAsync();

        var response = await _sut.CreateAsync(
            new CreateLeadRequest { Name = "Ms. Nga", Phone = "0987654321", SourceCode = "marketing" },
            creator.Id,
            canManage: true);

        Assert.Equal(salesB.Id, response.OwnerUserId);
    }

    [Fact]
    public async Task CreateAsync_RoundRobin_IgnoresConvertedAndJunkLeadsWhenCounting()
    {
        var creator = await SeedUserAsync(UserRole.USER);
        var salesA = await SeedUserAsync(UserRole.USER);
        var salesB = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        AllowManageLeads(salesA.Id);
        AllowManageLeads(salesB.Id);

        // salesA has 3 Converted + 1 Junk (all ignored) → workload = 0.
        // salesB has 1 New → workload = 1. Round-robin should pick salesA.
        _db.Leads.AddRange(
            new Lead { Name = "c1", SourceCode = "marketing", Phone = "1", OwnerUserId = salesA.Id, Status = LeadStatus.Converted },
            new Lead { Name = "c2", SourceCode = "marketing", Phone = "1", OwnerUserId = salesA.Id, Status = LeadStatus.Converted },
            new Lead { Name = "c3", SourceCode = "marketing", Phone = "1", OwnerUserId = salesA.Id, Status = LeadStatus.Converted },
            new Lead { Name = "j1", SourceCode = "marketing", Phone = "1", OwnerUserId = salesA.Id, Status = LeadStatus.Junk },
            new Lead { Name = "b1", SourceCode = "marketing", Phone = "1", OwnerUserId = salesB.Id, Status = LeadStatus.New });
        await _db.SaveChangesAsync();

        var response = await _sut.CreateAsync(
            new CreateLeadRequest { Name = "Fresh", Phone = "0987654321", SourceCode = "marketing" },
            creator.Id,
            canManage: true);

        Assert.Equal(salesA.Id, response.OwnerUserId);
    }

    [Fact]
    public async Task CreateAsync_LeavesUnassigned_WhenNoEligibleOwnerExists()
    {
        var creator = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        // No user has crm.leads.manage — permissions.HasAsync stays false by default.

        var response = await _sut.CreateAsync(
            new CreateLeadRequest { Name = "Ms. Nga", Phone = "0987654321", SourceCode = "marketing" },
            creator.Id,
            canManage: true);

        Assert.Null(response.OwnerUserId);
    }

    [Fact]
    public async Task CreateAsync_RejectsInactiveOrUnpermittedProvidedOwner()
    {
        var creator = await SeedUserAsync(UserRole.USER);
        var owner = await SeedUserAsync(UserRole.USER, isActive: false);
        SeedSource("marketing");
        AllowManageLeads(owner.Id); // has permission but user inactive

        await Assert.ThrowsAsync<LeadOperationException>(() => _sut.CreateAsync(
            new CreateLeadRequest { Name = "N", Phone = "0987654321", SourceCode = "marketing", OwnerUserId = owner.Id },
            creator.Id,
            canManage: true));
    }

    [Fact]
    public async Task CreateAsync_FiresLeadAssignedNotification_WhenOwnerSet()
    {
        var creator = await SeedUserAsync(UserRole.USER);
        var owner = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        AllowManageLeads(owner.Id);

        await _sut.CreateAsync(
            new CreateLeadRequest { Name = "Ms. Nga", Phone = "0987654321", SourceCode = "marketing", OwnerUserId = owner.Id },
            creator.Id,
            canManage: true,
            languageCode: "en");

        _notifications.Verify(n => n.NotifyFromTemplateAsync(
            owner.Id,
            "lead.assigned",
            It.Is<IDictionary<string, string>>(d => d["leadName"].Contains("Ms. Nga")),
            "Lead",
            It.IsAny<int?>(),
            It.IsAny<string?>(),
            "en"), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_DoesNotFail_WhenNotificationDispatchThrows()
    {
        var creator = await SeedUserAsync(UserRole.USER);
        var owner = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        AllowManageLeads(owner.Id);
        _notifications
            .Setup(n => n.NotifyFromTemplateAsync(
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<string?>(),
                It.IsAny<int?>(),
                It.IsAny<string?>(),
                It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("smtp down"));

        var response = await _sut.CreateAsync(
            new CreateLeadRequest { Name = "Ms. Nga", Phone = "0987654321", SourceCode = "marketing", OwnerUserId = owner.Id },
            creator.Id,
            canManage: true);

        Assert.NotNull(response);
        Assert.Single(_db.Leads);
    }

    // ---------------- List & Get scoping ----------------

    [Fact]
    public async Task ListAsync_SalesUser_SeesOnlyOwnLeads()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        var other = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        _db.Leads.AddRange(
            new Lead { Name = "Mine", SourceCode = "marketing", Phone = "1", OwnerUserId = sales.Id },
            new Lead { Name = "Theirs", SourceCode = "marketing", Phone = "1", OwnerUserId = other.Id });
        await _db.SaveChangesAsync();

        var list = await _sut.ListAsync(sales.Id, canSeeAll: false);

        Assert.Equal(1, list.Total);
        Assert.Equal("Mine", Assert.Single(list.Items).Name);
    }

    [Fact]
    public async Task ListAsync_Manager_SeesAllLeads()
    {
        var manager = await SeedUserAsync(UserRole.USER);
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        _db.Leads.AddRange(
            new Lead { Name = "A", SourceCode = "marketing", Phone = "1", OwnerUserId = sales.Id },
            new Lead { Name = "B", SourceCode = "marketing", Phone = "1", OwnerUserId = null });
        await _db.SaveChangesAsync();

        var list = await _sut.ListAsync(manager.Id, canSeeAll: true);

        Assert.Equal(2, list.Total);
    }

    [Fact]
    public async Task ListAsync_FiltersByStatusAndSource()
    {
        var manager = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        SeedSource("referral");
        _db.Leads.AddRange(
            new Lead { Name = "A", SourceCode = "marketing", Phone = "1", Status = LeadStatus.New },
            new Lead { Name = "B", SourceCode = "referral", Phone = "1", Status = LeadStatus.Contacted },
            new Lead { Name = "C", SourceCode = "marketing", Phone = "1", Status = LeadStatus.Contacted });
        await _db.SaveChangesAsync();

        var byStatus = await _sut.ListAsync(manager.Id, canSeeAll: true, status: LeadStatus.Contacted);
        Assert.Equal(2, byStatus.Total);

        var bySource = await _sut.ListAsync(manager.Id, canSeeAll: true, sourceCode: "marketing");
        Assert.Equal(2, bySource.Total);

        var combined = await _sut.ListAsync(manager.Id, canSeeAll: true, status: LeadStatus.Contacted, sourceCode: "marketing");
        Assert.Equal("C", Assert.Single(combined.Items).Name);
    }

    [Fact]
    public async Task ListAsync_SearchesNamePhoneEmailCompany()
    {
        var manager = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        _db.Leads.AddRange(
            new Lead { Name = "Anna", SourceCode = "marketing", Phone = "555" },
            new Lead { Name = "Bob", CompanyName = "AnnaCorp", SourceCode = "marketing", Phone = "1" },
            new Lead { Name = "Chi", Email = "anna@ex.com", SourceCode = "marketing", Phone = "1" },
            new Lead { Name = "Zach", SourceCode = "marketing", Phone = "1" });
        await _db.SaveChangesAsync();

        var result = await _sut.ListAsync(manager.Id, canSeeAll: true, search: "anna");
        Assert.Equal(3, result.Total);
    }

    [Fact]
    public async Task ListAsync_CapsPageSizeAt100()
    {
        var manager = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        for (var i = 0; i < 120; i++)
        {
            _db.Leads.Add(new Lead { Name = $"L{i}", SourceCode = "marketing", Phone = "1" });
        }
        await _db.SaveChangesAsync();

        var page = await _sut.ListAsync(manager.Id, canSeeAll: true, pageSize: 500);

        Assert.Equal(120, page.Total);
        Assert.Equal(100, page.PageSize);
        Assert.Equal(100, page.Items.Count);
    }

    [Fact]
    public async Task GetAsync_SalesUser_CannotSeeOtherLead()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        var other = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        _db.Leads.Add(new Lead { Id = 42, Name = "L", SourceCode = "marketing", Phone = "1", OwnerUserId = other.Id });
        await _db.SaveChangesAsync();

        var found = await _sut.GetAsync(42, sales.Id, canSeeAll: false);
        Assert.Null(found);
    }

    [Fact]
    public async Task GetAsync_ReturnsActivitiesOrderedByCreatedAtDesc()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = new Lead { Name = "L", SourceCode = "marketing", Phone = "1", OwnerUserId = sales.Id };
        _db.Leads.Add(lead);
        await _db.SaveChangesAsync();

        _db.LeadActivities.AddRange(
            new LeadActivity { LeadId = lead.Id, Type = LeadActivityType.Call, Content = "1st", CreatedByUserId = sales.Id, CreatedAt = new DateTime(2026, 1, 1) },
            new LeadActivity { LeadId = lead.Id, Type = LeadActivityType.Email, Content = "2nd", CreatedByUserId = sales.Id, CreatedAt = new DateTime(2026, 1, 5) },
            new LeadActivity { LeadId = lead.Id, Type = LeadActivityType.Note, Content = "3rd", CreatedByUserId = sales.Id, CreatedAt = new DateTime(2026, 1, 3) });
        await _db.SaveChangesAsync();

        var found = await _sut.GetAsync(lead.Id, sales.Id, canSeeAll: false);

        Assert.NotNull(found);
        Assert.Equal(new[] { "2nd", "3rd", "1st" }, found!.Activities.Select(a => a.Content));
    }

    // ---------------- Update / status rules ----------------

    [Fact]
    public async Task UpdateAsync_ConvertedLead_CannotBeEdited()
    {
        var manager = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(status: LeadStatus.Converted);

        await Assert.ThrowsAsync<LeadOperationException>(() => _sut.UpdateAsync(
            lead.Id,
            BuildUpdate(status: LeadStatus.Contacted),
            manager.Id,
            canManage: true,
            canSeeAll: true));
    }

    [Fact]
    public async Task UpdateAsync_SalesUser_CannotMoveToJunk()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(ownerId: sales.Id);

        var ex = await Assert.ThrowsAsync<LeadOperationException>(() => _sut.UpdateAsync(
            lead.Id,
            BuildUpdate(status: LeadStatus.Junk, ownerId: sales.Id),
            sales.Id,
            canManage: true,
            canSeeAll: false));

        Assert.Contains("Trưởng phòng Kinh doanh", ex.Message);
    }

    [Fact]
    public async Task UpdateAsync_SalesUser_CannotMoveToNotInterested()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(ownerId: sales.Id);

        await Assert.ThrowsAsync<LeadOperationException>(() => _sut.UpdateAsync(
            lead.Id,
            BuildUpdate(status: LeadStatus.NotInterested, ownerId: sales.Id),
            sales.Id,
            canManage: true,
            canSeeAll: false));
    }

    [Fact]
    public async Task UpdateAsync_Manager_CanMoveToJunk()
    {
        var manager = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync();

        var response = await _sut.UpdateAsync(
            lead.Id,
            BuildUpdate(status: LeadStatus.Junk),
            manager.Id,
            canManage: true,
            canSeeAll: true);

        Assert.NotNull(response);
        Assert.Equal(LeadStatus.Junk, response!.Status);
    }

    [Fact]
    public async Task UpdateAsync_RejectsDirectTransitionToConverted()
    {
        var manager = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync();

        var ex = await Assert.ThrowsAsync<LeadOperationException>(() => _sut.UpdateAsync(
            lead.Id,
            BuildUpdate(status: LeadStatus.Converted),
            manager.Id,
            canManage: true,
            canSeeAll: true));

        Assert.Contains("nút Chuyển đổi", ex.Message);
    }

    [Fact]
    public async Task UpdateAsync_SalesUser_CannotReassignToDifferentOwner()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        var other = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        AllowManageLeads(other.Id);
        var lead = await SeedLeadAsync(ownerId: sales.Id);

        await Assert.ThrowsAsync<LeadOperationException>(() => _sut.UpdateAsync(
            lead.Id,
            BuildUpdate(status: LeadStatus.Contacted, ownerId: other.Id),
            sales.Id,
            canManage: true,
            canSeeAll: false));
    }

    [Fact]
    public async Task UpdateAsync_Manager_ReassignFiresNotificationForNewOwnerOnly()
    {
        var manager = await SeedUserAsync(UserRole.USER);
        var current = await SeedUserAsync(UserRole.USER);
        var newOwner = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        AllowManageLeads(newOwner.Id);
        var lead = await SeedLeadAsync(ownerId: current.Id);

        await _sut.UpdateAsync(
            lead.Id,
            BuildUpdate(status: LeadStatus.Contacted, ownerId: newOwner.Id),
            manager.Id,
            canManage: true,
            canSeeAll: true);

        _notifications.Verify(n => n.NotifyFromTemplateAsync(
            newOwner.Id,
            "lead.assigned",
            It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string?>(),
            It.IsAny<int?>(),
            It.IsAny<string?>(),
            It.IsAny<string>()), Times.Once);

        _notifications.Verify(n => n.NotifyFromTemplateAsync(
            current.Id,
            It.IsAny<string>(),
            It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string?>(),
            It.IsAny<int?>(),
            It.IsAny<string?>(),
            It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_SameOwner_DoesNotFireNotification()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(ownerId: sales.Id);

        await _sut.UpdateAsync(
            lead.Id,
            BuildUpdate(status: LeadStatus.Contacted, ownerId: sales.Id),
            sales.Id,
            canManage: true,
            canSeeAll: false);

        _notifications.Verify(n => n.NotifyFromTemplateAsync(
            It.IsAny<int>(),
            It.IsAny<string>(),
            It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string?>(),
            It.IsAny<int?>(),
            It.IsAny<string?>(),
            It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_SalesUser_CannotSeeOrEditOtherOwnersLead()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        var otherSales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(ownerId: otherSales.Id);

        var response = await _sut.UpdateAsync(
            lead.Id,
            BuildUpdate(status: LeadStatus.Contacted, ownerId: sales.Id),
            sales.Id,
            canManage: true,
            canSeeAll: false);

        Assert.Null(response);
    }

    [Fact]
    public async Task UpdateAsync_Manager_CanUnassignOwner()
    {
        var manager = await SeedUserAsync(UserRole.USER);
        var current = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(ownerId: current.Id);

        var response = await _sut.UpdateAsync(
            lead.Id,
            BuildUpdate(status: LeadStatus.Contacted, ownerId: null),
            manager.Id,
            canManage: true,
            canSeeAll: true);

        Assert.NotNull(response);
        Assert.Null(response!.OwnerUserId);

        // Unassignment must NOT fire the assign notification.
        _notifications.Verify(n => n.NotifyFromTemplateAsync(
            It.IsAny<int>(),
            It.IsAny<string>(),
            It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string?>(),
            It.IsAny<int?>(),
            It.IsAny<string?>(),
            It.IsAny<string>()), Times.Never);
    }

    // ---------------- Convert ----------------

    [Fact]
    public async Task ConvertAsync_RequiresConvertPermission()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(ownerId: sales.Id);

        await Assert.ThrowsAsync<LeadOperationException>(() =>
            _sut.ConvertAsync(lead.Id, new ConvertLeadRequest(), sales.Id, canConvert: false));
    }

    [Fact]
    public async Task ConvertAsync_WithoutCustomerId_AutoCreatesCustomer()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(ownerId: sales.Id);

        var response = await _sut.ConvertAsync(
            lead.Id,
            new ConvertLeadRequest { Note = "auto-create" },
            sales.Id,
            canConvert: true);

        Assert.NotNull(response);
        Assert.Equal(LeadStatus.Converted, response!.Status);
        Assert.NotNull(response.ConvertedCustomerId);
        Assert.True(response.ConvertedCustomerId > 0);

        // Verify customer was created
        var customer = await _db.Customers
            .Include(c => c.Contacts)
            .FirstOrDefaultAsync(c => c.Id == response.ConvertedCustomerId);
        Assert.NotNull(customer);
        Assert.Equal(lead.Name, customer!.Contacts.First().FullName);
        Assert.Equal(lead.Phone, customer.Contacts.First().Phone);
        Assert.Equal(lead.Email, customer.Contacts.First().Email);
        Assert.Equal(lead.SourceCode, customer.SourceCode);
        // Verify owner is preserved from lead
        Assert.Equal(lead.OwnerUserId, customer.OwnerUserId);
    }

    [Fact]
    public async Task ConvertAsync_SetsStatusAndStamps()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(ownerId: sales.Id);

        // Convert now verifies the ids it is handed, so this test seeds the real
        // rows instead of the arbitrary numbers it used to pass.
        var customer = new Customer
        {
            Type = CustomerType.Individual,
            Name = "Existing customer",
            SourceCode = "marketing",
        };
        _db.Customers.Add(customer);
        await _db.SaveChangesAsync();

        var opportunity = new Opportunity { Name = "Existing opportunity", CustomerId = customer.Id };
        _db.Opportunities.Add(opportunity);
        await _db.SaveChangesAsync();

        var response = await _sut.ConvertAsync(
            lead.Id,
            new ConvertLeadRequest
            {
                CustomerId = customer.Id,
                OpportunityId = opportunity.Id,
                Note = "signed",
            },
            sales.Id,
            canConvert: true);

        Assert.NotNull(response);
        Assert.Equal(LeadStatus.Converted, response!.Status);
        Assert.Equal(customer.Id, response.ConvertedCustomerId);
        Assert.Equal(opportunity.Id, response.ConvertedOpportunityId);
        Assert.NotNull(response.ConvertedAt);

        var savedActivity = Assert.Single(_db.LeadActivities);
        Assert.Contains("signed", savedActivity.Content);
    }

    [Fact]
    public async Task ConvertAsync_CreatesCustomerAndOpportunity_WhenNoIdsGiven()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);

        var response = await _sut.ConvertAsync(
            lead.Id,
            new ConvertLeadRequest(),
            sales.Id,
            canConvert: true);

        Assert.NotNull(response);
        Assert.NotNull(response!.ConvertedCustomerId);
        Assert.NotNull(response.ConvertedOpportunityId);

        var customer = await _db.Customers
            .Include(c => c.Contacts)
            .SingleAsync(c => c.Id == response.ConvertedCustomerId);
        Assert.Equal(CustomerType.Individual, customer.Type);
        Assert.Equal("Ms. Nga", customer.Name);
        Assert.Equal("marketing", customer.SourceCode);
        Assert.Equal(CustomerRelationshipStatus.Prospect, customer.RelationshipStatus);
        Assert.Equal(sales.Id, customer.OwnerUserId);

        var contact = Assert.Single(customer.Contacts);
        Assert.True(contact.IsPrimary);
        Assert.Equal("0900000000", contact.Phone);

        var opportunity = await _db.Opportunities
            .SingleAsync(o => o.Id == response.ConvertedOpportunityId);
        Assert.Equal(customer.Id, opportunity.CustomerId);
        Assert.Equal(OpportunityStage.Prospecting, opportunity.Stage);
        Assert.Equal(sales.Id, opportunity.OwnerUserId);
    }

    [Fact]
    public async Task ConvertAsync_StampsIdenticalTimestampOnAllThreeRows()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);

        var response = await _sut.ConvertAsync(
            lead.Id, new ConvertLeadRequest(), sales.Id, canConvert: true);

        var saved = await _db.Leads.SingleAsync(l => l.Id == lead.Id);
        var customer = await _db.Customers.SingleAsync(c => c.Id == response!.ConvertedCustomerId);
        var opportunity = await _db.Opportunities.SingleAsync(o => o.Id == response!.ConvertedOpportunityId);

        // UnconvertAsync recognises auto-created rows by exactly this match. If this
        // test goes red, unconvert stops deleting and always falls back to unlinking.
        Assert.Equal(saved.ConvertedAt, customer.CreatedAt);
        Assert.Equal(saved.ConvertedAt, opportunity.CreatedAt);
        var project = await _db.OperationalProjects.SingleAsync(p => p.Id == opportunity.OperationalProjectId);
        Assert.Equal(saved.ConvertedAt, project.CreatedAt);
    }

    [Fact]
    public async Task ConvertAsync_OpensPlanningProjectForNewOpportunity()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);
        lead.CompanyName = "Công ty TNHH Sản xuất Minh Phúc";
        await _db.SaveChangesAsync();

        var response = await _sut.ConvertAsync(
            lead.Id,
            new ConvertLeadRequest
            {
                Address = "Lô B2, KCN Tân Uyên, Bình Dương",
                RepresentativeName = "Nguyễn Minh Phúc",
            },
            sales.Id,
            canConvert: true);

        var opportunity = await _db.Opportunities.SingleAsync(o => o.Id == response!.ConvertedOpportunityId);
        Assert.NotNull(opportunity.OperationalProjectId);
        var project = await _db.OperationalProjects.SingleAsync();
        Assert.Equal(opportunity.OperationalProjectId, project.Id);
        Assert.Equal(response!.ConvertedCustomerId, project.CustomerId);
        Assert.Equal(OperationalProjectStatus.Planning, project.Status);
        Assert.Equal("Dự án Công ty TNHH Sản xuất Minh Phúc", project.Name);
        // NICON answer 1 (19/11/2026): the real PJ code comes when the opportunity passes Cổng 1.
        Assert.Matches(@"^TMP-\d{4}-0001$", project.Code);
        // The converting user created the project, so it shows up in their list
        // even without a PM assignment.
        Assert.Equal(sales.Id, project.CreatedByUserId);
        Assert.Null(project.ProjectManagerUserId);
    }

    [Fact]
    public async Task ConvertAsync_TemporaryCodeFollowsHighestSequence_WhenSequenceHasGap()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var customer = new Customer { Type = CustomerType.Individual, Name = "Khách cũ", SourceCode = "marketing" };
        _db.Customers.Add(customer);
        var year = DateTime.UtcNow.Year;
        _db.OperationalProjects.AddRange(
            new OperationalProject { Code = $"PJ-{year}-0001", Name = "Nhà máy GĐ1", Customer = customer },
            new OperationalProject { Code = $"TMP-{year}-0001", Name = "Nhà xưởng A", Customer = customer },
            new OperationalProject { Code = $"TMP-{year}-0003", Name = "Kho lạnh", Customer = customer });
        await _db.SaveChangesAsync();
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);

        var response = await _sut.ConvertAsync(
            lead.Id, new ConvertLeadRequest(), sales.Id, canConvert: true);

        var opportunity = await _db.Opportunities.SingleAsync(o => o.Id == response!.ConvertedOpportunityId);
        var project = await _db.OperationalProjects.SingleAsync(p => p.Id == opportunity.OperationalProjectId);
        Assert.Equal($"TMP-{year}-0004", project.Code);
    }

    [Fact]
    public async Task ConvertAsync_IntoExistingOpportunity_DoesNotOpenAnotherProject()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var customer = new Customer { Type = CustomerType.Individual, Name = "Khách cũ", SourceCode = "marketing" };
        var opportunity = new Opportunity { Name = "Kho lạnh Bình Dương", Customer = customer };
        _db.Opportunities.Add(opportunity);
        await _db.SaveChangesAsync();
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);

        await _sut.ConvertAsync(
            lead.Id, new ConvertLeadRequest { OpportunityId = opportunity.Id }, sales.Id, canConvert: true);

        Assert.Empty(_db.OperationalProjects);
        Assert.Null((await _db.Opportunities.SingleAsync()).OperationalProjectId);
    }

    [Fact]
    public async Task ConvertAsync_RejectedConversion_LeavesNoProject()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);
        lead.CompanyName = "Công ty Alpha";
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<LeadOperationException>(() => _sut.ConvertAsync(
            lead.Id, new ConvertLeadRequest { CustomerId = 999_999 }, sales.Id, canConvert: true));

        Assert.Empty(_db.OperationalProjects);
    }

    [Fact]
    public async Task ConvertAsync_CompanyLeadWithoutAddressOrRepresentative_CreatesCompanyCustomer()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);
        lead.CompanyName = "Công ty Alpha";
        await _db.SaveChangesAsync();

        var response = await _sut.ConvertAsync(lead.Id, new ConvertLeadRequest(), sales.Id, canConvert: true);

        var customer = await _db.Customers.Include(item => item.Contacts)
            .SingleAsync(item => item.Id == response!.ConvertedCustomerId);
        Assert.Equal(CustomerType.Company, customer.Type);
        Assert.Equal("Công ty Alpha", customer.Name);
        Assert.Null(customer.Address);
        Assert.Null(customer.RepresentativeName);
        Assert.DoesNotContain(customer.Contacts, contact => contact.IsLegalRepresentative);
    }

    [Fact]
    public async Task ConvertAsync_CreatesCompanyCustomer_WhenTaxIdIsMissing()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);
        lead.CompanyName = "Công ty chưa có MST";
        await _db.SaveChangesAsync();

        var response = await _sut.ConvertAsync(
            lead.Id,
            new ConvertLeadRequest
            {
                Address = "12 Nguyễn Trãi, Hà Nội",
                RepresentativeName = "Ms. Nga",
            },
            sales.Id,
            canConvert: true);

        var customer = await _db.Customers.SingleAsync(c => c.Id == response!.ConvertedCustomerId);
        Assert.Equal(CustomerType.Company, customer.Type);
        Assert.Null(customer.TaxId);
        Assert.Equal("12 Nguyễn Trãi, Hà Nội", customer.Address);
        Assert.Equal("Ms. Nga", customer.RepresentativeName);
    }

    [Fact]
    public async Task ConvertAsync_CreatesCompanyCustomer_WhenCompanyFieldsSupplied()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);
        lead.CompanyName = "Công ty Alpha";
        await _db.SaveChangesAsync();

        var response = await _sut.ConvertAsync(
            lead.Id,
            new ConvertLeadRequest
            {
                TaxId = "0101234567",
                Address = "12 Nguyễn Trãi, Hà Nội",
                RepresentativeName = "Ms. Nga",
            },
            sales.Id,
            canConvert: true);

        var customer = await _db.Customers.SingleAsync(c => c.Id == response!.ConvertedCustomerId);
        Assert.Equal(CustomerType.Company, customer.Type);
        Assert.Equal("Công ty Alpha", customer.Name);
        Assert.Equal("0101234567", customer.TaxId);
        Assert.Equal("Ms. Nga", customer.RepresentativeName);
    }

    [Fact]
    public async Task ConvertAsync_RejectsNewCustomerLinkedToExistingOpportunity()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);

        var otherCustomer = new Customer
        {
            Type = CustomerType.Individual,
            Name = "Khách cũ",
            SourceCode = "marketing",
        };
        _db.Customers.Add(otherCustomer);
        await _db.SaveChangesAsync();

        var opportunity = new Opportunity { Name = "Cơ hội cũ", CustomerId = otherCustomer.Id };
        _db.Opportunities.Add(opportunity);
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<LeadOperationException>(() => _sut.ConvertAsync(
            lead.Id,
            new ConvertLeadRequest { OpportunityId = opportunity.Id, CustomerId = 999999 },
            sales.Id,
            canConvert: true));

        Assert.Contains("khác khách hàng của Cơ hội", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConvertAsync_ReusesExistingCustomer_AndCreatesOpportunityOnly()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);

        var existing = new Customer
        {
            Type = CustomerType.Individual,
            Name = "Khách cũ",
            SourceCode = "marketing",
        };
        _db.Customers.Add(existing);
        await _db.SaveChangesAsync();

        var response = await _sut.ConvertAsync(
            lead.Id,
            new ConvertLeadRequest { CustomerId = existing.Id },
            sales.Id,
            canConvert: true);

        Assert.Equal(existing.Id, response!.ConvertedCustomerId);
        Assert.Single(_db.Customers);
        var opportunity = await _db.Opportunities.SingleAsync();
        Assert.Equal(existing.Id, opportunity.CustomerId);
    }

    [Fact]
    public async Task ConvertAsync_RejectsDuplicateIndividualByPrimaryPhone()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);

        _db.Customers.Add(new Customer
        {
            Type = CustomerType.Individual,
            Name = "Trùng số",
            SourceCode = "marketing",
            Contacts = new List<CustomerContact>
            {
                new() { FullName = "Trùng số", Phone = "0900000000", IsPrimary = true },
            },
        });
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<CustomerDuplicateException>(() => _sut.ConvertAsync(
            lead.Id, new ConvertLeadRequest(), sales.Id, canConvert: true));

        Assert.Equal("Phone", ex.Detail.Field);
        Assert.Single(_db.Customers);
        Assert.Empty(_db.Opportunities);

        var saved = await _db.Leads.SingleAsync(l => l.Id == lead.Id);
        Assert.NotEqual(LeadStatus.Converted, saved.Status);
    }

    [Fact]
    public async Task ConvertAsync_AlreadyConverted_Throws()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(status: LeadStatus.Converted);

        await Assert.ThrowsAsync<LeadOperationException>(() =>
            _sut.ConvertAsync(lead.Id, new ConvertLeadRequest(), sales.Id, canConvert: true));
    }

    [Fact]
    public async Task ConvertAsync_JunkOrNotInterested_Throws()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var junk = await SeedLeadAsync(status: LeadStatus.Junk);

        await Assert.ThrowsAsync<LeadOperationException>(() =>
            _sut.ConvertAsync(junk.Id, new ConvertLeadRequest(), sales.Id, canConvert: true));
    }

    // ---------------- Unconvert ----------------

    [Fact]
    public async Task UnconvertAsync_PreservesCustomer_WhenBothAutoCreatedAndClean()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);
        await _sut.ConvertAsync(lead.Id, new ConvertLeadRequest(), sales.Id, canConvert: true);

        var result = await _sut.UnconvertAsync(lead.Id, sales.Id, canConvert: true);

        Assert.NotNull(result);
        Assert.Equal(UnconvertOutcome.DeletedOpportunity, result!.Outcome);
        Assert.Single(_db.Customers);
        Assert.NotNull(result.KeptCustomerId);
        Assert.Empty(_db.Opportunities);
        Assert.Empty(_db.OperationalProjects);

        var saved = await _db.Leads.SingleAsync(l => l.Id == lead.Id);
        Assert.Equal(LeadStatus.Interested, saved.Status);
        Assert.Null(saved.ConvertedAt);
        Assert.Null(saved.ConvertedCustomerId);
        Assert.Null(saved.ConvertedOpportunityId);
    }

    [Fact]
    public async Task UnconvertAsync_KeepsAutoCreatedProject_WhenAnotherOpportunityUsesIt()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);
        var converted = await _sut.ConvertAsync(lead.Id, new ConvertLeadRequest(), sales.Id, canConvert: true);
        var projectId = (await _db.Opportunities.SingleAsync()).OperationalProjectId!.Value;
        _db.Opportunities.Add(new Opportunity
        {
            Name = "Mở rộng xưởng giai đoạn 2",
            CustomerId = converted!.ConvertedCustomerId!.Value,
            OperationalProjectId = projectId,
        });
        await _db.SaveChangesAsync();

        var result = await _sut.UnconvertAsync(lead.Id, sales.Id, canConvert: true);

        Assert.Equal(UnconvertOutcome.DeletedOpportunity, result!.Outcome);
        Assert.Single(_db.OperationalProjects);
        var remaining = await _db.Opportunities.SingleAsync();
        Assert.Equal(projectId, remaining.OperationalProjectId);
    }

    [Fact]
    public async Task UnconvertAsync_KeepsExistingCustomer_DeletesOpportunityOnly()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);

        var existing = new Customer
        {
            Type = CustomerType.Individual,
            Name = "Khách cũ",
            SourceCode = "marketing",
        };
        _db.Customers.Add(existing);
        await _db.SaveChangesAsync();

        await _sut.ConvertAsync(
            lead.Id, new ConvertLeadRequest { CustomerId = existing.Id }, sales.Id, canConvert: true);

        var result = await _sut.UnconvertAsync(lead.Id, sales.Id, canConvert: true);

        Assert.Equal(UnconvertOutcome.DeletedOpportunity, result!.Outcome);
        Assert.Equal(existing.Id, result.KeptCustomerId);
        Assert.Single(_db.Customers);
        Assert.Empty(_db.Opportunities);
    }

    [Fact]
    public async Task UnconvertAsync_OnlyUnlinks_WhenOpportunityHasQuote()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);

        var converted = await _sut.ConvertAsync(
            lead.Id, new ConvertLeadRequest(), sales.Id, canConvert: true);

        _db.Quotes.Add(new Quote
        {
            Code = "QT-2026-0001",
            OpportunityId = converted!.ConvertedOpportunityId!.Value,
        });
        await _db.SaveChangesAsync();

        var result = await _sut.UnconvertAsync(lead.Id, sales.Id, canConvert: true);

        Assert.Equal(UnconvertOutcome.UnlinkedOnly, result!.Outcome);
        Assert.Single(_db.Customers);
        Assert.Single(_db.Opportunities);
        Assert.NotNull(result.KeptCustomerId);
        Assert.NotNull(result.KeptOpportunityId);
    }

    [Fact]
    public async Task UnconvertAsync_OnlyUnlinks_WhenPastTwentyFourHours()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);
        await _sut.ConvertAsync(lead.Id, new ConvertLeadRequest(), sales.Id, canConvert: true);

        // Move all three stamps back together so the auto-created marker survives
        // and only the window lapses.
        var stale = DateTime.UtcNow.AddHours(-25);
        var saved = await _db.Leads.SingleAsync(l => l.Id == lead.Id);
        var customer = await _db.Customers.SingleAsync();
        var opportunity = await _db.Opportunities.SingleAsync();
        saved.ConvertedAt = stale;
        customer.CreatedAt = stale;
        opportunity.CreatedAt = stale;
        await _db.SaveChangesAsync();

        var result = await _sut.UnconvertAsync(lead.Id, sales.Id, canConvert: true);

        Assert.Equal(UnconvertOutcome.UnlinkedOnly, result!.Outcome);
        Assert.Single(_db.Customers);
        Assert.Single(_db.Opportunities);
    }

    [Fact]
    public async Task UnconvertAsync_PreservesCustomerAndMigratedActivities()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);

        // Convert migrates the lead's care history onto the new customer. Those
        // rows must not read as somebody else's work, or nothing is deletable.
        _db.LeadActivities.Add(new LeadActivity
        {
            LeadId = lead.Id,
            Type = LeadActivityType.Call,
            Content = "Gọi trước khi chuyển đổi",
            CreatedByUserId = sales.Id,
        });
        await _db.SaveChangesAsync();

        await _sut.ConvertAsync(lead.Id, new ConvertLeadRequest(), sales.Id, canConvert: true);
        Assert.NotEmpty(_db.CustomerActivities);

        var result = await _sut.UnconvertAsync(lead.Id, sales.Id, canConvert: true);

        Assert.Equal(UnconvertOutcome.DeletedOpportunity, result!.Outcome);
        Assert.Single(_db.Customers);
        Assert.NotEmpty(_db.CustomerActivities);
    }

    [Fact]
    public async Task UnconvertAsync_KeepsCustomer_WhenItHasActivitiesOrDocuments()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);

        var converted = await _sut.ConvertAsync(
            lead.Id, new ConvertLeadRequest(), sales.Id, canConvert: true);

        // Cascade delete would take this row without a word — that is what the
        // guard exists to prevent.
        _db.CustomerActivities.Add(new CustomerActivity
        {
            CustomerId = converted!.ConvertedCustomerId!.Value,
            Type = CustomerActivityType.Note,
            Content = "Đã gọi điện chăm sóc",
            CreatedByUserId = sales.Id,
        });
        await _db.SaveChangesAsync();

        var result = await _sut.UnconvertAsync(lead.Id, sales.Id, canConvert: true);

        Assert.Equal(UnconvertOutcome.DeletedOpportunity, result!.Outcome);
        Assert.Single(_db.Customers);
        Assert.Single(_db.CustomerActivities);
        Assert.Empty(_db.Opportunities);
    }

    [Fact]
    public async Task UnconvertAsync_RejectsLeadThatWasNeverConverted()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(LeadStatus.Interested, ownerId: sales.Id);

        var ex = await Assert.ThrowsAsync<LeadOperationException>(
            () => _sut.UnconvertAsync(lead.Id, sales.Id, canConvert: true));

        Assert.Contains("đã chuyển đổi", ex.Message);
    }

    // ---------------- Delete ----------------

    [Theory]
    [InlineData(LeadStatus.New)]
    [InlineData(LeadStatus.Contacted)]
    [InlineData(LeadStatus.Interested)]
    [InlineData(LeadStatus.NotInterested)]
    [InlineData(LeadStatus.Converted)]
    [InlineData(LeadStatus.Junk)]
    public async Task DeleteAsync_AnyStatus_RemovesLead(LeadStatus status)
    {
        var manager = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(status: status);

        var impact = await _sut.GetDeletionImpactAsync(lead.Id, manager.Id, true, true);
        var deleted = await _sut.DeleteAsync(lead.Id, Confirm(impact!, lead), manager.Id, true, true);

        Assert.True(deleted!.IsComplete);
        Assert.Empty(_db.Leads);
    }

    [Fact]
    public async Task DeleteAsync_ConvertedLead_PreservesConvertedPrincipals()
    {
        var manager = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var customer = new Customer { Name = "Converted customer", Type = CustomerType.Company };
        _db.Customers.Add(customer);
        await _db.SaveChangesAsync();
        var opportunity = new Opportunity
        {
            Name = "Converted opportunity",
            CustomerId = customer.Id,
            OwnerUserId = manager.Id,
        };
        _db.Opportunities.Add(opportunity);
        await _db.SaveChangesAsync();
        var lead = await SeedLeadAsync(status: LeadStatus.Converted);
        lead.ConvertedCustomerId = customer.Id;
        lead.ConvertedOpportunityId = opportunity.Id;
        await _db.SaveChangesAsync();

        var impact = await _sut.GetDeletionImpactAsync(lead.Id, manager.Id, true, true);
        var deleted = await _sut.DeleteAsync(lead.Id, Confirm(impact!, lead), manager.Id, true, true);

        Assert.True(deleted!.IsComplete);
        Assert.Empty(_db.Leads);
        Assert.True(await _db.Customers.AnyAsync(c => c.Id == customer.Id));
        Assert.True(await _db.Opportunities.AnyAsync(o => o.Id == opportunity.Id));
        Assert.True(await _db.Users.AnyAsync(u => u.Id == manager.Id));
    }

    [Fact]
    public async Task DeleteAsync_MissingId_ReturnsNull()
    {
        var manager = await SeedUserAsync(UserRole.USER);
        var deleted = await _sut.DeleteAsync(
            99999, new ConfirmDeletionRequest(), manager.Id, canManage: true, canSeeAll: true);
        Assert.Null(deleted);
    }

    [Fact]
    public async Task DeleteAsync_SalesUser_CannotDeleteOtherOwnersLead()
    {
        // SECURITY: same guard as Customer — no cross-owner delete.
        var sales = await SeedUserAsync(UserRole.USER);
        var other = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(ownerId: other.Id);

        var deleted = await _sut.DeleteAsync(
            lead.Id, new ConfirmDeletionRequest(), sales.Id, canManage: true, canSeeAll: false);

        Assert.Null(deleted);
        Assert.Single(_db.Leads);
    }

    [Fact]
    public async Task DeleteAsync_SalesUser_CanDeleteOwnLead()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(ownerId: sales.Id);

        var impact = await _sut.GetDeletionImpactAsync(lead.Id, sales.Id, true, false);
        Assert.True((await _sut.DeleteAsync(
            lead.Id, Confirm(impact!, lead), sales.Id, true, false))!.IsComplete);
        Assert.Empty(_db.Leads);
    }

    private static ConfirmDeletionRequest Confirm(DeletionImpactResponse impact, Lead lead) => new()
    {
        PlanToken = impact.PlanToken,
        Confirmation = impact.RequiredConfirmation,
        RowVersion = CrmConcurrency.Encode(lead.RowVersion),
    };

    // ---------------- Activities ----------------

    [Fact]
    public async Task AddActivityAsync_OtherOwnersLead_ReturnsNullForSales()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        var owner = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(ownerId: owner.Id);

        var response = await _sut.AddActivityAsync(
            lead.Id,
            new CreateLeadActivityRequest { Type = LeadActivityType.Call, Content = "Hi" },
            sales.Id,
            canSeeAll: false);

        Assert.Null(response);
        Assert.Empty(_db.LeadActivities);
    }

    [Fact]
    public async Task AddActivityAsync_OwnerCanAppendEntry()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        var lead = await SeedLeadAsync(ownerId: sales.Id);

        var response = await _sut.AddActivityAsync(
            lead.Id,
            new CreateLeadActivityRequest { Type = LeadActivityType.Meeting, Content = "  site visit  " },
            sales.Id,
            canSeeAll: false);

        Assert.NotNull(response);
        Assert.Equal(LeadActivityType.Meeting, response!.Type);
        Assert.Equal("site visit", response.Content);
    }

    // ---------------- Helpers ----------------

    [Fact]
    public async Task CreateAsync_RejectsInactiveSegment()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        _db.MasterDataOptions.Single(option => option.Category == "lead_segment").IsActive = false;
        await _db.SaveChangesAsync();

        var exception = await Assert.ThrowsAsync<LeadOperationException>(() => _sut.CreateAsync(
            new CreateLeadRequest
            {
                Name = "Ms. Nga",
                Phone = "0900000000",
                SourceCode = "marketing",
                SegmentCode = "unclassified",
            },
            sales.Id,
            canManage: true));

        Assert.Contains("Phân khúc Lead", exception.Message);
        Assert.Empty(_db.Leads);
    }

    [Fact]
    public async Task UpdateAsync_ValidatesAndPersistsActiveSegment()
    {
        var sales = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        _db.MasterDataOptions.Add(new MasterDataOption
        {
            Category = "lead_segment",
            Code = "commercial",
            Name = "Thương mại",
            IsActive = true,
        });
        var lead = await SeedLeadAsync(ownerId: sales.Id);

        var response = await _sut.UpdateAsync(
            lead.Id,
            new UpdateLeadRequest
            {
                Name = lead.Name,
                Phone = lead.Phone,
                SourceCode = lead.SourceCode,
                SegmentCode = "commercial",
                Status = LeadStatus.Contacted,
                OwnerUserId = sales.Id,
            },
            sales.Id,
            canManage: true,
            canSeeAll: false);

        Assert.Equal("commercial", response!.SegmentCode);
        Assert.Equal("commercial", (await _db.Leads.FindAsync(lead.Id))!.SegmentCode);
    }

    [Fact]
    public async Task ListAsync_FiltersBySegmentAndReturnsSegmentCode()
    {
        var manager = await SeedUserAsync(UserRole.USER);
        SeedSource("marketing");
        _db.Leads.AddRange(
            new Lead { Name = "A", Phone = "1", SourceCode = "marketing", SegmentCode = "unclassified" },
            new Lead { Name = "B", Phone = "2", SourceCode = "marketing", SegmentCode = "commercial" });
        await _db.SaveChangesAsync();

        var result = await _sut.ListAsync(manager.Id, canSeeAll: true, segmentCode: "commercial");

        var item = Assert.Single(result.Items);
        Assert.Equal("B", item.Name);
        Assert.Equal("commercial", item.SegmentCode);
    }

    [Fact]
    public async Task ListAsync_CountsEveryStatusUnderTheOtherFilters()
    {
        var manager = await SeedUserAsync(UserRole.USER);
        _db.Leads.AddRange(
            new Lead { Name = "Alpha", Phone = "1", Status = LeadStatus.New },
            new Lead { Name = "Alpha two", Phone = "1", Status = LeadStatus.Contacted },
            new Lead { Name = "Beta", Phone = "1", Status = LeadStatus.Contacted });
        await _db.SaveChangesAsync();

        var list = await _sut.ListAsync(manager.Id, canSeeAll: true, status: LeadStatus.New, search: "Alpha");

        Assert.Equal(1, list.Total);
        Assert.Equal(1, list.StatusCounts["New"]);
        Assert.Equal(1, list.StatusCounts["Contacted"]);
    }

    private async Task<ApplicationUser> SeedUserAsync(UserRole role, bool isActive = true)
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var user = new ApplicationUser
        {
            PhoneNumber = suffix,
            PasswordHash = "hash",
            Role = role,
            IsActive = isActive,
            Email = $"user-{suffix}@nihome.test",
            FullName = $"User {suffix[..4]}",
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user;
    }

    private void SeedSource(string code, bool isActive = true)
    {
        if (!_db.MasterDataOptions.Any(o => o.Category == "lead_segment" && o.Code == "unclassified"))
        {
            _db.MasterDataOptions.Add(new MasterDataOption
            {
                Category = "lead_segment",
                Code = "unclassified",
                Name = "Chưa phân loại",
                SortOrder = 1,
                IsActive = true,
            });
            _db.SaveChanges();
        }

        if (_db.MasterDataOptions.Any(o => o.Category == "customer_source" && o.Code == code))
        {
            return;
        }

        _db.MasterDataOptions.Add(new MasterDataOption
        {
            Category = "customer_source",
            Code = code,
            Name = code,
            SortOrder = 1,
            IsActive = isActive,
        });
        _db.SaveChanges();
    }

    private void AllowManageLeads(int userId)
    {
        _permissions
            .Setup(p => p.HasAsync(userId, "crm.leads.manage", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
    }

    private async Task<Lead> SeedLeadAsync(
        LeadStatus status = LeadStatus.New,
        int? ownerId = null,
        string sourceCode = "marketing")
    {
        var lead = new Lead
        {
            Name = "Ms. Nga",
            SourceCode = sourceCode,
            Phone = "0900000000",
            Status = status,
            OwnerUserId = ownerId,
            RowVersion = BitConverter.GetBytes(DateTime.UtcNow.Ticks),
        };
        _db.Leads.Add(lead);
        await _db.SaveChangesAsync();
        return lead;
    }

    private static UpdateLeadRequest BuildUpdate(
        LeadStatus status = LeadStatus.Contacted,
        int? ownerId = null,
        string sourceCode = "marketing") => new()
        {
            Name = "Ms. Nga",
            Phone = "0900000000",
            SourceCode = sourceCode,
            Status = status,
            OwnerUserId = ownerId,
        };
}
