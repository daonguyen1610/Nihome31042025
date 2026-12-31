using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.HardDelete;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class CustomerServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly ICrmHardDeletePlanService _plans;
    private readonly CustomerService _sut;

    public CustomerServiceTests()
    {
        _db = DbContextFactory.Create();
        var hardDelete = HardDeleteTestServices.Create(
            _db, Mock.Of<IProjectDocumentStagingService>());
        _plans = hardDelete.CrmPlans;
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(service => service.GetForUserAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<string>());
        _sut = new CustomerService(
            _db,
            NullLogger<CustomerService>.Instance,
            hardDelete.CrmPlans,
            hardDelete.Operations,
            permissions.Object);
    }

    public void Dispose() => _db.Dispose();

    // ---------------- Create validation ----------------

    private async Task ArchiveFixtureAsync(int customerId)
    {
        var customer = await _db.Customers.SingleAsync(x => x.Id == customerId);
        customer.ArchivedAt = DateTime.UtcNow;
        customer.ArchiveReason = "Ngừng dùng";
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Create_WithoutManage_Throws()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        await Assert.ThrowsAsync<CustomerOperationException>(() =>
            CreateOwnedAsync(BuildCreate(), user.Id, canManage: false));
    }

    [Fact]
    public async Task Create_CompanyWithoutTaxIdAddressOrRepresentative_CanBeCompletedLater()
    {
        // NICON: a prospect company often has no tax id or legal representative yet.
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var req = BuildCreate(type: CustomerType.Company, name: "Công ty TNHH Gia Dụng Tân Phúc");
        req.TaxId = null;
        req.Address = null;
        req.RepresentativeName = null;
        req.PrimaryContact.FullName = "Anh Quang – phòng mua hàng";

        var created = await CreateOwnedAsync(req, user.Id, canManage: true);

        var saved = await _db.Customers.Include(item => item.Contacts).SingleAsync(item => item.Id == created.Id);
        Assert.Equal(CustomerType.Company, saved.Type);
        Assert.Null(saved.TaxId);
        Assert.Null(saved.RepresentativeName);
        // The contact person is not recorded as the legal representative just because one was not named.
        Assert.DoesNotContain(saved.Contacts, contact => contact.IsLegalRepresentative);
    }

    [Fact]
    public async Task Create_CompanyWithRepresentative_RecordsTheContactAsLegalRepresentative()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var req = BuildCreate(type: CustomerType.Company, name: "Công ty CP Xây dựng Minh An");
        req.PrimaryContact.FullName = req.RepresentativeName!;

        var created = await CreateOwnedAsync(req, user.Id, canManage: true);

        var saved = await _db.Customers.Include(item => item.Contacts).SingleAsync(item => item.Id == created.Id);
        Assert.True(Assert.Single(saved.Contacts).IsLegalRepresentative);
    }

    [Fact]
    public async Task Create_CompanyWithContactOtherThanRepresentative_KeepsBothPeople()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var req = BuildCreate(type: CustomerType.Company, name: "Công ty CP Xây dựng Minh An");
        req.PrimaryContact.FullName = "Anh Quang – phòng mua hàng";

        var created = await CreateOwnedAsync(req, user.Id, canManage: true);

        var contacts = await _db.CustomerContacts.Where(item => item.CustomerId == created.Id).ToListAsync();
        var primary = Assert.Single(contacts, contact => contact.IsPrimary);
        Assert.Equal("Anh Quang – phòng mua hàng", primary.FullName);
        Assert.False(primary.IsLegalRepresentative);
        Assert.Equal("Nguyễn Văn CEO", Assert.Single(contacts, contact => contact.IsLegalRepresentative).FullName);
    }

    [Fact]
    public async Task Update_NamingARepresentativeLater_AddsThemWithoutRenamingTheContact()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var req = BuildCreate(type: CustomerType.Company, name: "Công ty TNHH Gia Dụng Tân Phúc");
        req.TaxId = null;
        req.RepresentativeName = null;
        req.PrimaryContact.FullName = "Anh Quang – phòng mua hàng";
        var created = await CreateOwnedAsync(req, user.Id, canManage: true);
        var update = BuildUpdate();
        update.Type = CustomerType.Company;
        update.Name = "Công ty TNHH Gia Dụng Tân Phúc";
        update.TaxId = "0316789012";
        update.RepresentativeName = "Bà Trần Thị Phúc";
        update.OwnerUserId = user.Id;
        update.RowVersion = created.RowVersion;

        await _sut.UpdateAsync(created.Id, update, user.Id, canManage: true, canSeeAll: true);

        var contacts = await _db.CustomerContacts.Where(item => item.CustomerId == created.Id).ToListAsync();
        Assert.Equal("Anh Quang – phòng mua hàng", Assert.Single(contacts, contact => contact.IsPrimary).FullName);
        Assert.Equal("Bà Trần Thị Phúc", Assert.Single(contacts, contact => contact.IsLegalRepresentative).FullName);
    }

    [Fact]
    public async Task Create_IndividualDoesNotRequireCompanyFields()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var req = BuildCreate(type: CustomerType.Individual);
        req.TaxId = null;
        req.Address = null;
        req.RepresentativeName = null;

        var response = await CreateOwnedAsync(req, user.Id, canManage: true);
        Assert.NotNull(response);
        Assert.Equal(CustomerType.Individual, response.Type);
    }

    [Fact]
    public async Task Create_ContactMustHavePhoneOrEmail()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var req = BuildCreate();
        req.PrimaryContact.Phone = null;
        req.PrimaryContact.Email = null;
        await Assert.ThrowsAsync<CustomerOperationException>(() =>
            CreateOwnedAsync(req, user.Id, canManage: true));
    }

    [Fact]
    public async Task Create_RejectsUnknownSource()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var req = BuildCreate();
        req.SourceCode = "tiktok";
        await Assert.ThrowsAsync<CustomerOperationException>(() =>
            CreateOwnedAsync(req, user.Id, canManage: true));
    }

    [Fact]
    public async Task Create_WithoutOwner_IsRefused()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");

        var ex = await Assert.ThrowsAsync<CustomerOperationException>(
            () => _sut.CreateAsync(BuildCreate(), user.Id, canManage: true));

        Assert.Contains("người phụ trách", ex.Message);
    }

    [Fact]
    public async Task Create_ForcesPrimaryContactFlag()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var req = BuildCreate();
        req.PrimaryContact.IsPrimary = false; // even if caller lies, service forces primary=true

        var response = await CreateOwnedAsync(req, user.Id, canManage: true);
        Assert.Single(response.Contacts);
        Assert.True(response.Contacts[0].IsPrimary);
    }

    // ---------------- Duplicate detection ----------------

    [Fact]
    public async Task Create_Company_DuplicateTaxId_ThrowsDuplicateWithoutReason()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        await CreateOwnedAsync(BuildCreate(type: CustomerType.Company, name: "ACME"), user.Id, canManage: true);

        var ex = await Assert.ThrowsAsync<CustomerDuplicateException>(() =>
            CreateOwnedAsync(BuildCreate(type: CustomerType.Company, name: "ACME clone"), user.Id, canManage: true));

        Assert.Equal("TaxId", ex.Detail.Field);
        Assert.Contains("ACME", ex.Detail.ExistingCustomerName);
    }

    [Theory]
    [InlineData(CustomerType.Company, true)]
    [InlineData(CustomerType.Individual, false)]
    public async Task Create_ArchivedDuplicate_ReportsWhetherPurgeBlocksRestore(CustomerType type, bool purging)
    {
        var owner = await SeedUserAsync();
        var caller = await SeedUserAsync();
        SeedSource("marketing");
        var existing = await CreateOwnedAsync(BuildCreate(type: type), owner.Id, canManage: true);
        await ArchiveFixtureAsync(existing.Id);
        if (purging)
        {
            _db.HardDeleteOperations.Add(new HardDeleteOperation
            {
                Id = Guid.NewGuid(),
                ResourceType = nameof(Customer),
                ResourceId = existing.Id.ToString(),
                Status = HardDeleteOperationStatus.Ready,
            });
            await _db.SaveChangesAsync();
        }

        var ex = await Assert.ThrowsAsync<CustomerDuplicateException>(() =>
            CreateOwnedAsync(BuildCreate(type: type), caller.Id, canManage: true));

        Assert.True(ex.Detail.ExistingCustomerArchived);
        Assert.Equal(purging, ex.Detail.ExistingCustomerPurgeBlocking);
        Assert.Null(ex.Detail.ExistingCustomerId);
        Assert.Null(ex.Detail.ExistingCustomerName);
    }

    [Fact]
    public async Task Create_Company_DuplicateTaxId_AllowsWithOverrideReason()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        await CreateOwnedAsync(BuildCreate(type: CustomerType.Company, name: "ACME"), user.Id, canManage: true);

        var second = BuildCreate(type: CustomerType.Company, name: "ACME sister");
        second.DuplicateOverrideReason = "Cùng tập đoàn, khác pháp nhân";
        var response = await CreateOwnedAsync(second, user.Id, canManage: true);

        Assert.NotNull(response);
        Assert.Equal(2, _db.Customers.Count());
    }

    [Fact]
    public async Task Create_Individual_DuplicatePhone_ThrowsDuplicate()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        await CreateOwnedAsync(BuildCreate(type: CustomerType.Individual, name: "Nga"), user.Id, canManage: true);

        var ex = await Assert.ThrowsAsync<CustomerDuplicateException>(() =>
            CreateOwnedAsync(BuildCreate(type: CustomerType.Individual, name: "Nga 2"), user.Id, canManage: true));

        Assert.Equal("Phone", ex.Detail.Field);
    }

    [Fact]
    public async Task Update_ExcludesSelfFromDuplicateCheck()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(type: CustomerType.Company, name: "ACME"), user.Id, canManage: true);

        var updated = await _sut.UpdateAsync(
            created.Id,
            new UpdateCustomerRequest
            {
                Type = CustomerType.Company,
                Name = "ACME renamed",
                TaxId = "1234567890",   // same as before
                Address = "1 Nguyễn Trãi",
                RepresentativeName = "CEO",
                SourceCode = "marketing",
                RelationshipStatus = CustomerRelationshipStatus.InProgress,
                OwnerUserId = user.Id,
            },
            user.Id,
            canManage: true,
            canSeeAll: true);

        Assert.NotNull(updated);
        Assert.Equal("ACME renamed", updated!.Name);
    }

    // ---------------- RBAC scoping ----------------

    [Fact]
    public async Task List_SalesUser_SeesOnlyOwnCustomers()
    {
        var sales = await SeedUserAsync();
        var other = await SeedUserAsync();
        SeedSource("marketing");
        await CreateOwnedAsync(BuildCreate(name: "Mine"), sales.Id, canManage: true);
        await CreateOwnedAsync(BuildCreate(name: "Other", phone: "0900002222"), other.Id, canManage: true);

        var list = await _sut.ListAsync(sales.Id, canSeeAll: false);
        Assert.Equal(1, list.Total);
        Assert.Equal("Mine", list.Items[0].Name);
    }

    [Fact]
    public async Task Get_SalesUser_CannotSeeOtherOwnersCustomer()
    {
        var sales = await SeedUserAsync();
        var other = await SeedUserAsync();
        SeedSource("marketing");
        var owned = await CreateOwnedAsync(BuildCreate(name: "Theirs"), other.Id, canManage: true);

        Assert.Null(await _sut.GetAsync(owned.Id, sales.Id, canSeeAll: false));
    }

    [Fact]
    public async Task Update_SalesUser_CannotReassign()
    {
        var sales = await SeedUserAsync();
        var other = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(name: "Mine"), sales.Id, canManage: true);

        await Assert.ThrowsAsync<CustomerOperationException>(() =>
            _sut.UpdateAsync(created.Id, BuildUpdate(ownerUserId: other.Id), sales.Id, canManage: true, canSeeAll: false));
    }

    [Fact]
    public async Task Update_SalesUser_CannotSuspend()
    {
        var sales = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(), sales.Id, canManage: true);

        var ex = await Assert.ThrowsAsync<CustomerOperationException>(() =>
            _sut.UpdateAsync(created.Id,
                BuildUpdate(status: CustomerRelationshipStatus.Suspended, ownerUserId: sales.Id),
                sales.Id,
                canManage: true,
                canSeeAll: false));
        Assert.Contains("tạm ngừng", ex.Message);
    }

    [Fact]
    public async Task Update_Manager_CanSuspendAndReassign()
    {
        var manager = await SeedUserAsync();
        var sales = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(), sales.Id, canManage: true);

        var updated = await _sut.UpdateAsync(created.Id,
            BuildUpdate(status: CustomerRelationshipStatus.Suspended, ownerUserId: manager.Id),
            manager.Id,
            canManage: true,
            canSeeAll: true);

        Assert.Equal(CustomerRelationshipStatus.Suspended, updated!.RelationshipStatus);
        Assert.Equal(manager.Id, updated.OwnerUserId);
    }

    // ---------------- Contacts ----------------

    public enum ContactChange { Edit, Promote, Delete }

    [Theory]
    [InlineData(ContactChange.Edit, true, false)]
    [InlineData(ContactChange.Edit, true, true)]
    [InlineData(ContactChange.Promote, true, false)]
    [InlineData(ContactChange.Promote, true, true)]
    [InlineData(ContactChange.Delete, true, false)]
    [InlineData(ContactChange.Delete, true, true)]
    [InlineData(ContactChange.Edit, false, true)]
    [InlineData(ContactChange.Promote, false, true)]
    [InlineData(ContactChange.Delete, false, true)]
    public async Task Contact_DuplicateRequiresReasonOnlyWhenPrimaryPhoneChanges(
        ContactChange change, bool phoneChanges, bool archived)
    {
        var sales = await SeedUserAsync();
        SeedSource("marketing");
        const string sharedPhone = "0900004444";
        var other = await CreateOwnedAsync(BuildCreate(name: "Long", phone: sharedPhone), sales.Id, true);
        if (archived) await ArchiveFixtureAsync(other.Id);

        var request = BuildCreate(phone: phoneChanges ? "0900001111" : sharedPhone);
        if (!phoneChanges) request.DuplicateOverrideReason = "Dùng chung số gia đình";
        var customer = await CreateOwnedAsync(request, sales.Id, true);
        var primary = Assert.Single(customer.Contacts);
        var targetId = primary.Id;
        if (change != ContactChange.Edit)
        {
            var backup = await _sut.UpsertContactAsync(customer.Id,
                new UpsertCustomerContactRequest { FullName = "Backup", Phone = sharedPhone },
                sales.Id, canManage: true, canSeeAll: false);
            targetId = backup!.Id;
        }

        async Task ApplyAsync(string? reason)
        {
            if (change == ContactChange.Delete)
            {
                Assert.True(await _sut.DeleteContactAsync(customer.Id, primary.Id, sales.Id,
                    canManage: true, canSeeAll: false, duplicateOverrideReason: reason));
                return;
            }

            await _sut.UpsertContactAsync(customer.Id, new UpsertCustomerContactRequest
            {
                Id = targetId,
                FullName = "Updated",
                Phone = sharedPhone,
                IsPrimary = change == ContactChange.Promote,
                DuplicateOverrideReason = reason,
            }, sales.Id, canManage: true, canSeeAll: false);
        }

        if (phoneChanges)
        {
            var ex = await Assert.ThrowsAsync<CustomerDuplicateException>(() => ApplyAsync(null));
            Assert.Equal("Phone", ex.Detail.Field);
            Assert.Equal(sharedPhone, ex.Detail.Value);
            Assert.Equal(archived, ex.Detail.ExistingCustomerArchived);
            Assert.False(_db.ChangeTracker.HasChanges());
        }

        await ApplyAsync(phoneChanges ? "Dùng chung số gia đình" : null);
        var contacts = await _db.CustomerContacts.AsNoTracking().Where(c => c.CustomerId == customer.Id).ToListAsync();
        var saved = Assert.Single(contacts, c => c.IsPrimary);
        Assert.Equal(targetId, saved.Id);
        Assert.Equal(sharedPhone, saved.Phone);
        if (change == ContactChange.Delete) Assert.DoesNotContain(contacts, c => c.Id == primary.Id);
        else Assert.Equal("Updated", saved.FullName);
    }

    [Fact]
    public async Task UpsertContact_AddingWithIsPrimaryDemotesExistingPrimary()
    {
        var sales = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(), sales.Id, canManage: true);

        var newContact = await _sut.UpsertContactAsync(created.Id,
            new UpsertCustomerContactRequest { FullName = "Anh Long", Phone = "0900004444", IsPrimary = true },
            sales.Id, canManage: true, canSeeAll: false);

        Assert.NotNull(newContact);
        Assert.True(newContact!.IsPrimary);

        var contacts = _db.CustomerContacts.Where(c => c.CustomerId == created.Id).ToList();
        Assert.Single(contacts, c => c.IsPrimary);
        Assert.Equal("Anh Long", contacts.Single(c => c.IsPrimary).FullName);
    }

    [Fact]
    public async Task UpsertContact_UnsettingOnlyPrimary_KeepsItPrimary()
    {
        var sales = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(), sales.Id, canManage: true);
        var primaryContactId = created.Contacts[0].Id;

        var updated = await _sut.UpsertContactAsync(created.Id,
            new UpsertCustomerContactRequest
            {
                Id = primaryContactId,
                FullName = created.Contacts[0].FullName,
                Phone = created.Contacts[0].Phone,
                IsPrimary = false, // caller tries to unset — service must refuse to leave zero primaries
            },
            sales.Id, canManage: true, canSeeAll: false);

        Assert.True(updated!.IsPrimary);
    }

    [Fact]
    public async Task DeleteContact_OnlyContact_Throws()
    {
        var sales = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(), sales.Id, canManage: true);

        await Assert.ThrowsAsync<CustomerOperationException>(() =>
            _sut.DeleteContactAsync(created.Id, created.Contacts[0].Id, sales.Id, canManage: true, canSeeAll: false));
    }

    [Fact]
    public async Task DeleteContact_PrimaryPromotesOldestSurvivor()
    {
        var sales = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(), sales.Id, canManage: true);
        var primaryId = created.Contacts[0].Id;

        // Add second contact non-primary.
        var second = await _sut.UpsertContactAsync(created.Id,
            new UpsertCustomerContactRequest { FullName = "Backup", Phone = "0900004444" },
            sales.Id, canManage: true, canSeeAll: false);

        var deleted = await _sut.DeleteContactAsync(created.Id, primaryId, sales.Id, canManage: true, canSeeAll: false);
        Assert.True(deleted);

        var remaining = _db.CustomerContacts.Where(c => c.CustomerId == created.Id).ToList();
        Assert.Single(remaining);
        Assert.True(remaining[0].IsPrimary);
        Assert.Equal(second!.Id, remaining[0].Id);
    }

    // ---------------- Activities ----------------

    [Fact]
    public async Task AddActivity_SalesUser_CannotAddToOtherOwnersCustomer()
    {
        var sales = await SeedUserAsync();
        var other = await SeedUserAsync();
        SeedSource("marketing");
        var owned = await CreateOwnedAsync(BuildCreate(name: "Their"), other.Id, canManage: true);

        var response = await _sut.AddActivityAsync(owned.Id,
            new CreateCustomerActivityRequest { Type = CustomerActivityType.Call, Content = "hi" },
            sales.Id, canSeeAll: false);

        Assert.Null(response);
        Assert.Empty(_db.CustomerActivities);
    }

    [Fact]
    public async Task AddActivity_OwnerCanAppend()
    {
        var sales = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(), sales.Id, canManage: true);

        var response = await _sut.AddActivityAsync(created.Id,
            new CreateCustomerActivityRequest { Type = CustomerActivityType.Meeting, Content = "  Site visit  " },
            sales.Id, canSeeAll: false);

        Assert.NotNull(response);
        Assert.Equal("Site visit", response!.Content);
    }

    // NICON feedback row 23: the care date is when the call or visit happened, never in the future.
    [Fact]
    public async Task AddActivity_RecordsAnEarlierCareDate_AndRejectsAFutureOne()
    {
        var sales = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(), sales.Id, canManage: true);
        var earlier = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-3);

        var response = await _sut.AddActivityAsync(created.Id,
            new CreateCustomerActivityRequest { Type = CustomerActivityType.Call, Content = "Gọi chị Lan hỏi tiến độ", OccurredOn = earlier },
            sales.Id, canSeeAll: false);

        // Stored at midday of that day in the display time zone (Vietnam by default), shown date-only.
        Assert.Equal(earlier, response!.OccurredOn);
        Assert.Equal(earlier.ToDateTime(new TimeOnly(5, 0)), response.OccurredAt);
        await Assert.ThrowsAsync<CustomerOperationException>(() => _sut.AddActivityAsync(created.Id,
            new CreateCustomerActivityRequest { Type = CustomerActivityType.Call, Content = "Sẽ gọi", OccurredOn = earlier.AddDays(6) },
            sales.Id, canSeeAll: false));
        // A half-typed year (0026) is refused; today means now, with a time.
        await Assert.ThrowsAsync<CustomerOperationException>(() => _sut.AddActivityAsync(created.Id,
            new CreateCustomerActivityRequest { Type = CustomerActivityType.Call, Content = "Gõ dở", OccurredOn = new DateOnly(26, 11, 20) },
            sales.Id, canSeeAll: false));
        var today = await _sut.AddActivityAsync(created.Id,
            new CreateCustomerActivityRequest { Type = CustomerActivityType.Call, Content = "Hôm nay", OccurredOn = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)) },
            sales.Id, canSeeAll: false);
        Assert.Null(today!.OccurredOn);
        Assert.True(today.OccurredAt <= DateTime.UtcNow);
        // A time later today is still in the future.
        await Assert.ThrowsAsync<CustomerOperationException>(() => _sut.AddActivityAsync(created.Id,
            new CreateCustomerActivityRequest { Type = CustomerActivityType.Call, Content = "Sẽ gọi", OccurredAt = DateTime.UtcNow.AddHours(2).AddSeconds(7) },
            sales.Id, canSeeAll: false));
    }

    // NICON feedback row 23: optional company details; an individual keeps none of them.
    [Fact]
    public async Task Create_KeepsCompanyOptionalDetails_OnlyForCompanies()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var company = BuildCreate(type: CustomerType.Company, name: "Công ty TNHH Thực phẩm Thái Bình");
        company.EnglishName = "  Thai Binh Foods Co., Ltd  ";
        company.RepresentativeBirthYear = 1975;
        company.RepresentativeAddress = "12 Lý Bôn, Thái Bình";
        var individual = BuildCreate(type: CustomerType.Individual, name: "Anh Hùng");
        individual.TaxId = null;
        individual.EnglishName = "Hung";
        // A value typed before switching to Individual is ignored, not refused.
        individual.RepresentativeBirthYear = 1880;

        var savedCompany = await CreateOwnedAsync(company, user.Id, canManage: true);
        var savedIndividual = await CreateOwnedAsync(individual, user.Id, canManage: true);

        Assert.Equal("Thai Binh Foods Co., Ltd", savedCompany.EnglishName);
        Assert.Equal(1975, savedCompany.RepresentativeBirthYear);
        Assert.Equal("12 Lý Bôn, Thái Bình", savedCompany.RepresentativeAddress);
        Assert.Null(savedIndividual.EnglishName);
        Assert.Null(savedIndividual.RepresentativeBirthYear);
    }

    // A different legal representative does not inherit the previous one's birth year and address.
    [Fact]
    public async Task ChangingTheRepresentativeContact_ClearsTheirBirthYearAndAddress()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var req = BuildCreate(type: CustomerType.Company, name: "Công ty TNHH Thực phẩm Thái Bình");
        req.RepresentativeName = "Bà Mai";
        req.RepresentativeBirthYear = 1975;
        req.RepresentativeAddress = "12 Lý Bôn";
        var created = await CreateOwnedAsync(req, user.Id, canManage: true);

        await _sut.UpsertContactAsync(created.Id, new UpsertCustomerContactRequest
        {
            FullName = "Ông Phúc",
            Phone = "0912345678",
            IsLegalRepresentative = true,
        }, user.Id, canManage: true, canSeeAll: true);

        var saved = await _db.Customers.AsNoTracking().SingleAsync(item => item.Id == created.Id);
        Assert.Equal("Ông Phúc", saved.RepresentativeName);
        Assert.Null(saved.RepresentativeBirthYear);
        Assert.Null(saved.RepresentativeAddress);
    }

    // Renaming the representative in the edit form drops the details sent back unchanged.
    [Fact]
    public async Task Update_NewRepresentativeName_DropsTheOldDetailsButKeepsNewOnes()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var req = BuildCreate(type: CustomerType.Company, name: "Công ty TNHH Thực phẩm Thái Bình");
        req.RepresentativeName = "Bà Mai";
        req.RepresentativeBirthYear = 1975;
        req.RepresentativeAddress = "12 Lý Bôn";
        var created = await CreateOwnedAsync(req, user.Id, canManage: true);
        var update = BuildUpdate();
        update.Type = CustomerType.Company;
        update.Name = created.Name;
        update.OwnerUserId = user.Id;
        update.RowVersion = created.RowVersion;
        update.RepresentativeName = "Ông Phúc";
        update.RepresentativeBirthYear = 1975;
        update.RepresentativeAddress = "45 Trần Hưng Đạo";

        var updated = await _sut.UpdateAsync(created.Id, update, user.Id, canManage: true, canSeeAll: true);

        Assert.Equal("Ông Phúc", updated!.RepresentativeName);
        Assert.Null(updated.RepresentativeBirthYear);
        Assert.Equal("45 Trần Hưng Đạo", updated.RepresentativeAddress);
    }

    [Fact]
    public async Task Create_RejectsARepresentativeBirthYearInTheFuture()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var req = BuildCreate(type: CustomerType.Company);
        req.RepresentativeBirthYear = DateTime.UtcNow.Year + 2;

        await Assert.ThrowsAsync<CustomerOperationException>(() => CreateOwnedAsync(req, user.Id, canManage: true));
        Assert.Empty(await _db.Customers.ToListAsync());
    }

    // ---------------- Delete ----------------

    [Fact]
    public async Task Delete_CustomerWithoutDownstreamRoots_RemovesOwnedRows()
    {
        var sales = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(), sales.Id, canManage: true);
        var customer = await _db.Customers.SingleAsync(item => item.Id == created.Id);
        customer.RowVersion = BitConverter.GetBytes(1L);
        _db.CustomerActivities.Add(new CustomerActivity
        {
            CustomerId = customer.Id,
            Type = CustomerActivityType.Note,
            Content = "Owned history",
            CreatedByUserId = sales.Id,
        });
        await _db.SaveChangesAsync();

        await ArchiveFixtureAsync(created.Id);
        var impact = await _sut.GetDeletionImpactAsync(
            created.Id, sales.Id, canManage: true, canSeeAll: true);
        var result = await _sut.DeleteAsync(
            created.Id, Confirm(impact!, customer), sales.Id, canManage: true, canSeeAll: true);

        Assert.True(result!.IsComplete);
        Assert.Empty(_db.Customers);
        Assert.Empty(_db.CustomerContacts);
        Assert.Empty(_db.CustomerActivities);
    }

    [Fact]
    public async Task Delete_SalesUser_CannotDeleteOtherOwnersCustomer()
    {
        // SECURITY: Sales must never be able to wipe another user's customer
        // just by knowing the id. Return false (not throw) so the caller
        // cannot infer whether the row exists.
        var sales = await SeedUserAsync();
        var other = await SeedUserAsync();
        SeedSource("marketing");
        var owned = await CreateOwnedAsync(BuildCreate(name: "Theirs"), other.Id, canManage: true);

        var impact = await _sut.GetDeletionImpactAsync(
            owned.Id, sales.Id, canManage: true, canSeeAll: false);

        Assert.Null(impact);
        Assert.Single(_db.Customers); // still exists
    }

    [Fact]
    public async Task Delete_PurgePermissionCanDeleteOwnArchivedCustomer()
    {
        var sales = await SeedUserAsync();
        SeedSource("marketing");
        var mine = await CreateOwnedAsync(BuildCreate(), sales.Id, canManage: true);

        var customer = await _db.Customers.SingleAsync(item => item.Id == mine.Id);
        customer.RowVersion = BitConverter.GetBytes(2L);
        await _db.SaveChangesAsync();
        await ArchiveFixtureAsync(mine.Id);
        var impact = await _sut.GetDeletionImpactAsync(
            mine.Id, sales.Id, canManage: true, canSeeAll: false);

        Assert.True((await _sut.DeleteAsync(
            mine.Id, Confirm(impact!, customer), sales.Id, canManage: true, canSeeAll: false))!.IsComplete);
        Assert.Empty(_db.Customers);
    }

    [Fact]
    public async Task ForCustomerAsync_ManagedDocumentCreatesDurableLocalFileItem()
    {
        var sales = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(), sales.Id, canManage: true);
        _db.CustomerDocuments.Add(new CustomerDocument
        {
            CustomerId = created.Id,
            FilePath = $"/files/customers/{created.Id}/brief.pdf",
            OriginalFileName = "brief.pdf",
        });
        await _db.SaveChangesAsync();

        var plan = await _plans.ForCustomerAsync(created.Id);

        Assert.True(plan!.Impact.CanDelete);
        Assert.Contains(plan.Items, item =>
            item.Kind == HardDeleteItemKind.LocalFile &&
            item.ActionIdentifier == $"/files/customers/{created.Id}/brief.pdf");
    }

    [Fact]
    public async Task ForCustomerAsync_ListsTheFollowUpRemindersItWillDelete()
    {
        var sales = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(), sales.Id, canManage: true);
        var activity = new CustomerActivity { CustomerId = created.Id, Content = "Gọi lại", CreatedByUserId = sales.Id };
        _db.CustomerActivities.Add(activity);
        await _db.SaveChangesAsync();
        _db.CrmDueReminders.Add(new CrmDueReminder
        {
            Kind = CrmDueReminderKinds.CustomerFollowUp,
            EntityId = activity.Id,
            DueDate = DateOnly.FromDateTime(DateTime.UtcNow),
        });
        await _db.SaveChangesAsync();

        var plan = await _plans.ForCustomerAsync(created.Id);

        Assert.Contains(plan!.Impact.Items, item => item.Key == "customer.followUpReminders" && item.Count == 1);
    }

    [Fact]
    public async Task Delete_ConfirmationWithWhitespaceRejectsAndPreservesCustomer()
    {
        var sales = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(), sales.Id, canManage: true);
        var customer = await _db.Customers.SingleAsync(item => item.Id == created.Id);
        customer.RowVersion = BitConverter.GetBytes(3L);
        await _db.SaveChangesAsync();
        await ArchiveFixtureAsync(created.Id);
        var impact = await _sut.GetDeletionImpactAsync(
            created.Id, sales.Id, canManage: true, canSeeAll: true);
        var request = Confirm(impact!, customer);
        request.Confirmation = $" {request.Confirmation} ";

        await Assert.ThrowsAsync<RecordArchiveException>(() => _sut.DeleteAsync(
            created.Id, request, sales.Id, canManage: true, canSeeAll: true));

        Assert.NotNull(await _db.Customers.FindAsync(created.Id));
        Assert.Empty(_db.HardDeleteOperations);
    }

    [Fact]
    public async Task ForwardRecovery_AfterCustomerRowWasDeleted_AllowsCleanup()
    {
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(service => service.HasAsync(
                It.IsAny<int>(), "crm.customers.manage", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var handler = new CustomerHardDeleteHandler(
            _db, Mock.Of<ICrmHardDeletePlanService>(), permissions.Object);
        var context = new HardDeleteResourceContext(
            Guid.NewGuid(), "Customer", "123", "plan", "456",
            "delete-customer-aggregate", IsForwardRecovery: true);

        await handler.AuthorizeAsync(context);
    }

    [Fact]
    public async Task DeletionImpact_DownstreamRootsBlockAndPreserveCompleteGraph()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var created = await CreateOwnedAsync(BuildCreate(), user.Id, canManage: true);
        var otherCustomer = new Customer
        {
            Name = "Unrelated customer",
            Type = CustomerType.Individual,
            SourceCode = "marketing",
            OwnerUserId = user.Id,
        };
        _db.Customers.Add(otherCustomer);
        await _db.SaveChangesAsync();

        var opportunity = new Opportunity
        {
            Name = "Owned opportunity",
            CustomerId = created.Id,
            OwnerUserId = user.Id,
        };
        _db.Opportunities.Add(opportunity);
        await _db.SaveChangesAsync();
        var quote = new Quote
        {
            Code = "QT-DELETE-CUSTOMER",
            OpportunityId = opportunity.Id,
            CustomerId = opportunity.CustomerId,
            OwnerUserId = user.Id,
            AreaSqm = 1,
            UnitPricePerSqm = 1,
            Subtotal = 1,
            GrandTotal = 1,
        };
        var contract = new Contract
        {
            ContractNumber = "HD-DELETE-CUSTOMER",
            CustomerId = created.Id,
            OpportunityId = opportunity.Id,
            OwnerUserId = user.Id,
        };
        var tender = new Tender
        {
            Code = "TD-DELETE-CUSTOMER",
            Name = "Owned tender",
            CustomerId = created.Id,
            SubmissionDeadline = DateTime.UtcNow.AddDays(1),
            ChecklistItems =
            [
                new TenderChecklistItem { Title = "Owned checklist item" },
            ],
        };
        var project = new DesignProject
        {
            ProjectCode = "DP-DELETE-CUSTOMER",
            Name = "Owned design project",
            CustomerId = created.Id,
            Contract = contract,
        };
        var convertedLead = new Lead
        {
            Name = "Preserved converted lead",
            Phone = "0900000888",
            SourceCode = "marketing",
            ConvertedCustomerId = created.Id,
            ConvertedOpportunityId = opportunity.Id,
        };
        _db.AddRange(quote, tender, project, convertedLead);
        await _db.SaveChangesAsync();
        _db.EntityTranslations.AddRange(
            new EntityTranslation
            {
                EntityType = "Customer",
                EntityId = created.Id,
                FieldName = "Name",
                LanguageCode = "en",
                Value = "Deleted customer",
            },
            new EntityTranslation
            {
                EntityType = "DesignProject",
                EntityId = project.Id,
                FieldName = "Name",
                LanguageCode = "en",
                Value = "Deleted project",
            });
        await _db.SaveChangesAsync();

        await ArchiveFixtureAsync(created.Id);
        var impact = await _plans.ForCustomerAsync(created.Id);

        Assert.NotNull(impact);
        Assert.False(impact!.Impact.CanDelete);
        Assert.Contains(impact.Impact.Items, item =>
            item.Key == "customer.opportunities" && item.Action == DeletionImpactActions.Block);
        Assert.Contains(impact.Impact.Items, item =>
            item.Key == "customer.contracts" && item.Action == DeletionImpactActions.Block);
        Assert.Contains(impact.Impact.Items, item =>
            item.Key == "customer.tenders" && item.Action == DeletionImpactActions.Block);
        Assert.Contains(impact.Impact.Items, item =>
            item.Key == "customer.designProjects" && item.Action == DeletionImpactActions.Block);
        await Assert.ThrowsAsync<RecordArchiveException>(() => _sut.DeleteAsync(
            created.Id,
            new ConfirmDeletionRequest
            {
                PlanToken = impact.Impact.PlanToken,
                Confirmation = impact.Impact.RequiredConfirmation,
                RowVersion = Convert.ToBase64String(BitConverter.GetBytes(1L)),
            },
            user.Id, canManage: true, canSeeAll: true));

        Assert.NotNull(await _db.Customers.FindAsync(created.Id));
        Assert.NotNull(await _db.Opportunities.FindAsync(opportunity.Id));
        Assert.NotNull(await _db.Quotes.FindAsync(quote.Id));
        Assert.NotNull(await _db.Contracts.FindAsync(contract.Id));
        Assert.NotNull(await _db.Tenders.FindAsync(tender.Id));
        Assert.NotNull(await _db.DesignProjects.FindAsync(project.Id));
        var preservedLead = await _db.Leads.FindAsync(convertedLead.Id);
        Assert.Equal(created.Id, preservedLead!.ConvertedCustomerId);
        Assert.Equal(opportunity.Id, preservedLead.ConvertedOpportunityId);
        Assert.NotNull(await _db.Customers.FindAsync(otherCustomer.Id));
        Assert.NotNull(await _db.Users.FindAsync(user.Id));
    }

    private static ConfirmDeletionRequest Confirm(DeletionImpactResponse impact, Customer customer) => new()
    {
        PlanToken = impact.PlanToken,
        Confirmation = impact.RequiredConfirmation,
        RowVersion = CrmConcurrency.Encode(customer.RowVersion),
    };

    // ---------------- Helpers ----------------

    [Fact]
    public async Task ListAsync_CountsEveryStatusUnderTheOtherFilters()
    {
        var manager = await SeedUserAsync();
        _db.Customers.AddRange(
            new Customer { Name = "Alpha", Type = CustomerType.Company, RelationshipStatus = CustomerRelationshipStatus.Prospect, OwnerUserId = manager.Id },
            new Customer { Name = "Alpha two", Type = CustomerType.Company, RelationshipStatus = CustomerRelationshipStatus.Signed, OwnerUserId = manager.Id },
            new Customer { Name = "Beta", Type = CustomerType.Company, RelationshipStatus = CustomerRelationshipStatus.Signed, OwnerUserId = manager.Id });
        await _db.SaveChangesAsync();

        var list = await _sut.ListAsync(manager.Id, canSeeAll: true, status: CustomerRelationshipStatus.Prospect, search: "Alpha");

        Assert.Equal(1, list.Total);
        Assert.Equal(1, list.StatusCounts["Prospect"]);
        Assert.Equal(1, list.StatusCounts["Signed"]);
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

    // ---------------- Business sector (NICON feedback rows 21, 22) ----------------

    [Fact]
    public async Task BusinessSector_IsSavedFilteredAndKeptAfterItIsSwitchedOff()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        var food = SeedSector("food-beverage", isActive: true);
        SeedSector("textile-garment", isActive: true);
        var bakery = BuildCreate(type: CustomerType.Company, name: "Công ty CP Bánh kẹo Hữu Nghị");
        bakery.BusinessSectorCode = "food-beverage";
        bakery.BusinessDetail = "  Sản xuất bánh kẹo, kho lạnh  ";
        var created = await CreateOwnedAsync(bakery, user.Id, canManage: true);
        var garment = BuildCreate(name: "Anh Tuấn", phone: "0900002222");
        garment.BusinessSectorCode = "textile-garment";
        await CreateOwnedAsync(garment, user.Id, canManage: true);

        Assert.Equal("Sản xuất bánh kẹo, kho lạnh", created.BusinessDetail);
        var filtered = await _sut.ListAsync(user.Id, canSeeAll: true, businessSectorCode: "food-beverage");
        Assert.Equal(created.Id, Assert.Single(filtered.Items).Id);

        // An admin switches the sector off: the customer keeps it when saved again.
        food.IsActive = false;
        await _db.SaveChangesAsync();
        var update = BuildUpdate(ownerUserId: user.Id);
        update.Type = CustomerType.Company;
        update.Name = bakery.Name;
        update.BusinessSectorCode = "food-beverage";
        update.RowVersion = created.RowVersion;
        var updated = await _sut.UpdateAsync(created.Id, update, user.Id, canManage: true, canSeeAll: true);
        Assert.Equal("food-beverage", updated!.BusinessSectorCode);
    }

    [Fact]
    public async Task BusinessSector_NotInTheActiveList_IsRefused()
    {
        var user = await SeedUserAsync();
        SeedSource("marketing");
        SeedSector("mining-minerals", isActive: false);
        var req = BuildCreate();
        req.BusinessSectorCode = "mining-minerals";
        await Assert.ThrowsAsync<CustomerOperationException>(() =>
            CreateOwnedAsync(req, user.Id, canManage: true));
        req.BusinessSectorCode = "khong-co";
        await Assert.ThrowsAsync<CustomerOperationException>(() =>
            CreateOwnedAsync(req, user.Id, canManage: true));
    }

    private MasterDataOption SeedSector(string code, bool isActive)
    {
        var option = new MasterDataOption
        {
            Category = "business_sector",
            Code = code,
            Name = code,
            SortOrder = 1,
            IsActive = isActive,
        };
        _db.MasterDataOptions.Add(option);
        _db.SaveChanges();
        return option;
    }

    private void SeedSource(string code)
    {
        if (_db.MasterDataOptions.Any(o => o.Category == "customer_source" && o.Code == code)) return;
        _db.MasterDataOptions.Add(new MasterDataOption
        {
            Category = "customer_source",
            Code = code,
            Name = code,
            SortOrder = 1,
            IsActive = true,
        });
        _db.SaveChanges();
    }

    /// <summary>Creates with the caller picked as owner, unless the test chose someone.</summary>
    private Task<CustomerResponse> CreateOwnedAsync(CreateCustomerRequest request, int callerUserId, bool canManage)
    {
        request.OwnerUserId ??= callerUserId;
        return _sut.CreateAsync(request, callerUserId, canManage);
    }

    private static CreateCustomerRequest BuildCreate(
        CustomerType type = CustomerType.Individual,
        string name = "Ms. Nga",
        string phone = "0900001111",
        string sourceCode = "marketing") => new()
        {
            Type = type,
            Name = name,
            SourceCode = sourceCode,
            TaxId = type == CustomerType.Company ? "1234567890" : null,
            Address = type == CustomerType.Company ? "1 Nguyễn Trãi, Hà Nội" : null,
            RepresentativeName = type == CustomerType.Company ? "Nguyễn Văn CEO" : null,
            PrimaryContact = new UpsertCustomerContactRequest
            {
                FullName = name,
                Phone = phone,
                IsPrimary = true,
            },
        };

    private static UpdateCustomerRequest BuildUpdate(
        CustomerRelationshipStatus status = CustomerRelationshipStatus.InProgress,
        int? ownerUserId = null) => new()
        {
            Type = CustomerType.Individual,
            Name = "Ms. Nga",
            SourceCode = "marketing",
            RelationshipStatus = status,
            OwnerUserId = ownerUserId,
        };
}
