using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class WorkPackageApprovalEmailsTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Submit_PersistsPreviewAndHistoryOnce_AndMakesDeliveryVisible(bool finance)
    {
        var seed = await SeedAsync(finance);
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var preview = await Preview(seed);
        preview.GetProperty("emailEnabled").GetBoolean().Should().BeTrue();
        preview.GetProperty("body").GetString().Should().Contain($"/admin/work-packages/{seed.PackageId}");
        var submit = await Post(seed.Path + "/submit", new { rowVersion = seed.Version, previewToken = preview.GetProperty("previewToken").GetString() });
        submit.StatusCode.Should().Be(HttpStatusCode.OK, await submit.Content.ReadAsStringAsync());
        var record = await ReadJsonAsync(submit);
        record.GetProperty("status").GetString().Should().Be("Submitted");
        var repeat = await Post(seed.Path + "/submit", new { rowVersion = seed.Version, previewToken = preview.GetProperty("previewToken").GetString() });
        repeat.StatusCode.Should().Be(HttpStatusCode.OK);
        var queued = await EmailsAsync(seed.PackageId);
        queued.Should().ContainSingle();
        queued[0].TemplateCode.Should().Be(finance ? "finance-review.requested" : "input-price-offer.requested");
        queued[0].Subject.Should().Be(preview.GetProperty("subject").GetString());
        queued[0].Body.Should().Be(preview.GetProperty("body").GetString());
        queued[0].ToEmail.Should().Be(preview.GetProperty("toEmail").GetString());
        (await WithDbAsync(db => db.DepartmentWorkPackageHistory.CountAsync(item => item.WorkPackageId == seed.PackageId && item.Action == "Submitted")))
            .Should().Be(1);
        var detail = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{seed.PackageId}"));
        detail.GetProperty("approvalEmails").GetArrayLength().Should().Be(1);
        detail.GetProperty("approvalEmails")[0].GetProperty("recordType").GetString()
            .Should().Be(finance ? "FinanceReview" : "InputPriceOffer");
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("forged")]
    [InlineData("changed-template")]
    [InlineData("stale-record")]
    public async Task Submit_RejectsUnconfirmedOrStaleContent_WithoutChangingState(string kind)
    {
        const string code = "input-price-offer.requested";
        var seed = await SeedAsync(false);
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var preview = await Preview(seed);
        var subject = await WithDbAsync(db => db.ApprovalEmailTemplates.Where(t => t.Code == code).Select(t => t.SubjectVi).SingleAsync());
        try
        {
            if (kind == "changed-template") await WithDbAsync(async db =>
            {
                (await db.ApprovalEmailTemplates.SingleAsync(t => t.Code == code)).SubjectVi = "Đổi {{workPackageCode}}";
                await db.SaveChangesAsync();
            });
            if (kind == "stale-record") await WithDbAsync(async db =>
            {
                var offer = await db.ProcurementInputPriceOffers.SingleAsync(item => item.WorkPackageId == seed.PackageId);
                offer.SupplierReference = "BG-UPDATED";
                await db.SaveChangesAsync();
            });
            var response = await Post(seed.Path + "/submit", new
            {
                rowVersion = seed.Version,
                previewToken = kind == "missing" ? null : kind == "forged" ? "invalid" : preview.GetProperty("previewToken").GetString(),
            });
            response.StatusCode.Should().Be(kind == "stale-record" ? HttpStatusCode.Conflict : HttpStatusCode.BadRequest);
            (await WithDbAsync(db => db.ProcurementInputPriceOffers.SingleAsync(item => item.WorkPackageId == seed.PackageId)))
                .Status.Should().Be(InputPriceOfferStatus.Draft);
            (await EmailsAsync(seed.PackageId)).Should().BeEmpty();
            (await WithDbAsync(db => db.DepartmentWorkPackageHistory.CountAsync(item => item.WorkPackageId == seed.PackageId && item.Action == "Submitted")))
                .Should().Be(0);
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                (await db.ApprovalEmailTemplates.SingleAsync(t => t.Code == code)).SubjectVi = subject;
                await db.SaveChangesAsync();
            });
        }
    }

    [Theory]
    [InlineData("self", null)]
    [InlineData("inactive", null)]
    [InlineData("email", "APPROVAL_EMAIL_MISSING")]
    public async Task InvalidApprover_BlocksPreviewAndSubmit(string kind, string? code)
    {
        var seed = await SeedAsync(false);
        await WithDbAsync(async db =>
        {
            var package = await db.DepartmentWorkPackages.Include(item => item.LeadUser).SingleAsync(item => item.Id == seed.PackageId);
            if (kind == "self") package.LeadUserId = package.CreatedByUserId;
            if (kind == "inactive") package.LeadUser.IsActive = false;
            if (kind == "email") package.LeadUser.Email = "invalid";
            await db.SaveChangesAsync();
        });
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var preview = await Client.PostAsync(seed.Path + "/approval-email-preview", null);
        preview.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        if (code is not null) (await ReadJsonAsync(preview)).GetProperty("code").GetString().Should().Be(code);
        (await Post(seed.Path + "/submit", new { rowVersion = seed.Version })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ApprovalPermissions_KeepTemplateManagementSeparateFromSubmission()
    {
        var seed = await SeedAsync(false);
        (await Client.PostAsync(seed.Path + "/approval-email-preview", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsCustomerAsync);
        (await Client.PostAsync(seed.Path + "/approval-email-preview", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync("/api/approval-emails/templates")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "WAREHOUSE"));
        (await Client.PostAsync(seed.Path + "/approval-email-preview", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.PutAsJsonAsync("/api/approval-emails/templates/input-price-offer.requested",
            new { enabled = true, subject = "Change", body = "<p>Change</p>", rowVersion = "" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DeletionImpact_DisclosesEmails_AndBlocksInFlightDelivery()
    {
        var seed = await SeedAsync(false);
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var preview = await Preview(seed);
        (await Post(seed.Path + "/submit", new { rowVersion = seed.Version, previewToken = preview.GetProperty("previewToken").GetString() })).EnsureSuccessStatusCode();
        await WithDbAsync(async db =>
        {
            var email = await WorkPackageApprovalEmailService.EmailsOf(db, seed.PackageId).SingleAsync();
            email.Status = ApprovalEmail.Sending;
            await db.SaveChangesAsync();
        });
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{seed.PackageId}/deletion-impact"));
        impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item => item.GetProperty("key").GetString() == "workPackages.sendingEmails" && item.GetProperty("action").GetString() == "Block");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChosenCc_IsConfirmedAndPersisted_ForBothDossiers(bool finance)
    {
        var seed = await SeedAsync(finance);
        // CC goes only to people who can open the package: the project's PM and BGĐ (view all).
        var (pmId, bgdId) = (await UserIdAsync("PM"), await UserIdAsync("BGD"));
        await WithDbAsync(async db =>
        {
            var package = await db.DepartmentWorkPackages.Include(item => item.OperationalProject).SingleAsync(item => item.Id == seed.PackageId);
            package.OperationalProject!.ProjectManagerUserId = pmId;
            await db.SaveChangesAsync();
        });
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var custom = await Client.PostAsJsonAsync(seed.Path + "/approval-email-preview", new { ccUserIds = new[] { pmId, bgdId, pmId } });
        custom.StatusCode.Should().Be(HttpStatusCode.OK, await custom.Content.ReadAsStringAsync());
        var preview = await ReadJsonAsync(custom);
        var ccEmails = preview.GetProperty("ccEmails").EnumerateArray().Select(item => item.GetString()).ToList();
        ccEmails.Should().Contain([TestDataSeeder.BusinessRoleEmail("PM"), TestDataSeeder.BusinessRoleEmail("BGD")]);
        (await Post(seed.Path + "/submit", new { rowVersion = seed.Version, previewToken = preview.GetProperty("previewToken").GetString() }))
            .EnsureSuccessStatusCode();
        var stored = await WithDbAsync(db => finance
            ? db.DepartmentFinanceReviews.Where(item => item.WorkPackageId == seed.PackageId).Select(item => item.ApprovalCcUserIdsJson).SingleAsync()
            : db.ProcurementInputPriceOffers.Where(item => item.WorkPackageId == seed.PackageId).Select(item => item.ApprovalCcUserIdsJson).SingleAsync());
        JsonSerializer.Deserialize<int[]>(stored).Should().BeEquivalentTo([pmId, bgdId]);
        var detail = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{seed.PackageId}"));
        detail.GetProperty("approvalEmails")[0].GetProperty("ccEmails").EnumerateArray().Select(item => item.GetString())
            .Should().Contain(TestDataSeeder.BusinessRoleEmail("BGD"));
    }

    [Fact]
    public async Task Preview_RefusesTypedAddressesAndTooManyOrInactiveCc_WithoutEnqueuing()
    {
        var seed = await SeedAsync(false);
        var inactiveId = await WithDbAsync(async db =>
        {
            var user = new ApplicationUser { Email = $"left-{Guid.NewGuid():N}@example.test", FullName = "Nhân viên đã nghỉ", PhoneNumber = "0901234599", IsActive = false, Role = UserRole.USER };
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        (await Client.PostAsJsonAsync(seed.Path + "/approval-email-preview", new { toEmail = "delegate@example.test" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.PostAsJsonAsync(seed.Path + "/approval-email-preview", new { ccEmails = new[] { "cm@example.test" } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.PostAsJsonAsync(seed.Path + "/approval-email-preview", new { ccUserIds = Enumerable.Range(1, 21) })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.PostAsJsonAsync(seed.Path + "/approval-email-preview", new { ccUserIds = new[] { inactiveId } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await EmailsAsync(seed.PackageId)).Should().BeEmpty();
    }

    [Fact]
    public async Task FinanceReview_RefusesAnApproverOutsideTheFinanceDepartment_WithAStableCode()
    {
        var seed = await SeedAsync(true);
        var procurementId = await UserIdAsync("PROCUREMENT");
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);

        var refused = await Client.PostAsJsonAsync(seed.Path + "/approval-email-preview", new { approverUserId = procurementId });

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(refused);
        body.GetProperty("code").GetString().Should().Be(WorkPackageApprovalEmailService.FinanceApproverNotEligibleCode);
        (await EmailsAsync(seed.PackageId)).Should().BeEmpty();
    }

    [Fact]
    public async Task InputPrice_IsSentOnlyToAPriceApprover()
    {
        var seed = await SeedAsync(false);
        var (buyerHeadId, siteHeadId) = (await UserIdAsync("DEPT_HEAD:PROCUREMENT"), await UserIdAsync("DEPT_HEAD:CONSTRUCTION"));
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);

        var candidates = (await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{seed.PackageId}/approvers")))
            .EnumerateArray().Select(item => item.GetProperty("userId").GetInt32()).ToList();
        candidates.Should().Contain(buyerHeadId).And.NotContain(siteHeadId);
        var refused = await Client.PostAsJsonAsync(seed.Path + "/approval-email-preview", new { approverUserId = siteHeadId });

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(refused)).GetProperty("code").GetString()
            .Should().Be(WorkPackageApprovalEmailService.PriceApproverNotEligibleCode);
        (await EmailsAsync(seed.PackageId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Cc_IsLimitedToPeopleWhoCanOpenThePackage()
    {
        // Decision 11/12/2026: the CC list and the server accept only people who can view the work package.
        var seed = await SeedAsync(false);
        var outsiderId = await WithDbAsync(async db =>
        {
            var user = new ApplicationUser { Email = $"outsider-{Guid.NewGuid():N}@example.test", FullName = "Nhân viên ngoài nhóm", PhoneNumber = "0901234598", IsActive = true, Role = UserRole.USER };
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        var bgdId = await UserIdAsync("BGD");
        // The department's own staff sends the dossier.
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PROCUREMENT"));

        var contacts = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{seed.PackageId}/email-contacts"));
        var ids = contacts.EnumerateArray().Select(item => item.GetProperty("userId").GetInt32()).ToList();
        ids.Should().Contain(bgdId).And.NotContain(outsiderId);

        var refused = await Client.PostAsJsonAsync(seed.Path + "/approval-email-preview", new { ccUserIds = new[] { outsiderId } });
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("xem được nhóm công việc");
        (await EmailsAsync(seed.PackageId)).Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProcurementStaffSends_TheHeadDecides_AndTheResultReachesTheSender(bool approve)
    {
        var seed = await SeedAsync(false);
        var staffId = await UserIdAsync("PROCUREMENT");
        var headId = await UserIdAsync("DEPT_HEAD:PROCUREMENT");
        var bgdId = await UserIdAsync("BGD");
        var version = await WithDbAsync(async db =>
        {
            (await db.DepartmentWorkPackages.SingleAsync(item => item.Id == seed.PackageId)).LeadUserId = headId;
            var offer = await db.ProcurementInputPriceOffers.SingleAsync(item => item.WorkPackageId == seed.PackageId);
            offer.CreatedByUserId = staffId;
            await db.SaveChangesAsync();
            return Convert.ToBase64String(offer.RowVersion);
        });

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PROCUREMENT"));
        var previewResponse = await Client.PostAsJsonAsync(seed.Path + "/approval-email-preview", new { ccUserIds = new[] { bgdId } });
        previewResponse.StatusCode.Should().Be(HttpStatusCode.OK, await previewResponse.Content.ReadAsStringAsync());
        var preview = await ReadJsonAsync(previewResponse);
        var submitted = await Post(seed.Path + "/submit", new { rowVersion = version, previewToken = preview.GetProperty("previewToken").GetString() });
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        var rowVersion = (await ReadJsonAsync(submitted)).GetProperty("rowVersion").GetString();

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:PROCUREMENT"));
        var decided = await Post(seed.Path + "/decision", new { approved = approve, reason = approve ? null : "Thiếu bảng so sánh ba nhà cung cấp", rowVersion });
        decided.StatusCode.Should().Be(HttpStatusCode.OK, await decided.Content.ReadAsStringAsync());

        var result = (await EmailsAsync(seed.PackageId)).Single(email => email.Kind == ApprovalEmail.KindResult);
        result.TemplateCode.Should().Be(approve ? "input-price-offer.approved" : "input-price-offer.rejected");
        result.ToUserId.Should().Be(staffId);
        result.CcEmailsJson.Should().Contain(TestDataSeeder.BusinessRoleEmail("DEPT_HEAD:PROCUREMENT"))
            .And.Contain(TestDataSeeder.BusinessRoleEmail("BGD"));
    }

    private async Task<JsonElement> Preview(Seed seed)
    {
        var response = await Client.PostAsync(seed.Path + "/approval-email-preview", null);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await ReadJsonAsync(response);
    }

    private async Task<HttpResponseMessage> Post(string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return await Client.SendAsync(request);
    }

    private Task<List<ApprovalEmail>> EmailsAsync(int packageId) =>
        WithDbAsync(db => WorkPackageApprovalEmailService.EmailsOf(db, packageId).AsNoTracking().ToListAsync());

    private Task<int> UserIdAsync(string roleCode) => WithDbAsync(db => db.Users
        .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[roleCode]).Select(user => user.Id).SingleAsync());

    private sealed record Seed(int PackageId, string Path, string Version);
    private Task<Seed> SeedAsync(bool finance) => WithDbAsync<Seed>(async db =>
    {
        var admin = await db.Users.SingleAsync(item => item.PhoneNumber == TestDataSeeder.SuperAdminPhone);
        var department = await db.RoleGroups.SingleAsync(item => item.Code == (finance ? "FINANCE" : "PROCUREMENT"));
        // A dedicated recipient keeps negative tests from changing shared role accounts.
        // Input prices need an approver who holds the price approval right, which the PM role does.
        var leadRole = await db.Roles.SingleAsync(item => item.Code == (finance ? "ACCOUNTANT" : "PM"));
        var lead = new ApplicationUser { Email = $"review-{Guid.NewGuid():N}@example.test", FullName = "Trưởng phòng An Phú", PhoneNumber = "0901234567", RoleEntityId = leadRole.Id, DepartmentRoleGroupId = department.Id, Role = UserRole.USER };
        var customer = new Customer { Name = "Nhà máy An Phú", SourceCode = "referral" };
        var project = new OperationalProject { Code = $"APP-{Guid.NewGuid():N}"[..25], Name = "Cải tạo MEP An Phú", Customer = customer, ProjectManagerUserId = admin.Id };
        var package = new DepartmentWorkPackage
        {
            Code = $"WP-{Guid.NewGuid():N}"[..25],
            Name = "Rà soát báo giá An Phú",
            Kind = WorkPackageKind.Project,
            Purpose = finance ? WorkPackagePurpose.FinanceCommercialReview : WorkPackagePurpose.ProcurementInputPricing,
            DepartmentRoleGroupId = department.Id,
            LeadUser = lead,
            CreatedByUserId = admin.Id,
            UpdatedByUserId = admin.Id,
            OperationalProject = project
        };
        db.Add(package);
        await db.SaveChangesAsync();
        if (finance)
        {
            var review = new DepartmentFinanceReview
            {
                WorkPackageId = package.Id,
                CreatedByUserId = admin.Id,
                UpdatedByUserId = admin.Id,
                ContractConditionsReviewed = true,
                GuaranteesReviewed = true,
                PaymentTermsReviewed = true
            };
            db.Add(review); await db.SaveChangesAsync();
            return new(package.Id, $"/api/work-packages/{package.Id}/finance-review", Convert.ToBase64String(review.RowVersion));
        }
        var vendor = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = $"MEP-{Guid.NewGuid():N}"[..25], CompanyName = "Công ty Cơ điện An Phú", IsActive = true };
        var offer = new ProcurementInputPriceOffer
        {
            WorkPackageId = package.Id,
            Vendor = vendor,
            CreatedByUserId = admin.Id,
            UpdatedByUserId = admin.Id,
            SupplierReference = "BG-MEP-AN-PHU-01",
            ValidUntil = DateTime.UtcNow.AddDays(30),
            Lines = [new() { ItemCode = "MEP-01", Description = "Cáp điện", Unit = "m", Quantity = 100, UnitPrice = 50000, Amount = 5000000 }]
        };
        db.Add(offer); await db.SaveChangesAsync();
        return new(package.Id, $"/api/work-packages/{package.Id}/input-price-offers/{offer.Id}", Convert.ToBase64String(offer.RowVersion));
    });
}
