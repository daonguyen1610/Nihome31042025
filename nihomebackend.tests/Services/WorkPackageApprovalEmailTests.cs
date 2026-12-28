using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class WorkPackageApprovalEmailTests : IDisposable
{
    private readonly AppDbContext db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> permissions = new();
    private readonly WorkPackageApprovalEmailService service;
    private readonly ApplicationUser author = new() { Email = "author@example.test", FullName = "Mai <Anh>", PhoneNumber = "0901234567", IsActive = true };
    private readonly ApplicationUser lead = new() { Email = "lead@example.test", FullName = "Trần An", PhoneNumber = "0901234568", IsActive = true };
    private readonly ApplicationUser cm = new() { Email = "cm@example.test", FullName = "Phòng CM", PhoneNumber = "0901234569", IsActive = true };
    private readonly ApplicationUser qs = new() { Email = "qs@example.test", FullName = "QS", PhoneNumber = "0901234570", IsActive = true };
    private readonly DepartmentWorkPackage package;

    public WorkPackageApprovalEmailTests()
    {
        db.AddRange(author, lead, cm, qs);
        db.ApprovalEmailTemplates.AddRange(ApprovalEmailCatalog.All.Select(d => new ApprovalEmailTemplate
        {
            Code = d.Code,
            SubjectVi = d.DefaultSubject,
            BodyVi = d.DefaultBody,
        }));
        db.SaveChanges();
        package = new() { Code = "WP-AN-PHU-01", Name = "Báo giá MEP <An Phú>", LeadUserId = lead.Id, CreatedByUserId = author.Id };
        db.Add(package);
        db.SaveChanges();
        permissions.Setup(item => item.HasAsync(lead.Id, "work.packages.verify", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        service = new(db, new EphemeralDataProtectionProvider(), permissions.Object,
            new ApprovalEmailService(db, Mock.Of<IEmailService>(), Mock.Of<INotificationService>(),
                NullLogger<ApprovalEmailService>.Instance),
            NullLogger<WorkPackageApprovalEmailService>.Instance,
            TestHttpContext.ServedFrom("https://nicon.example.test"));
    }

    [Theory]
    [InlineData("self")]
    [InlineData("inactive")]
    [InlineData("permission")]
    public async Task Preview_RejectsInvalidApprover(string reason)
    {
        if (reason == "self") package.LeadUserId = author.Id;
        if (reason == "inactive") lead.IsActive = false;
        if (reason == "permission") permissions.Setup(item => item.HasAsync(lead.Id, "work.packages.verify", It.IsAny<CancellationToken>())).ReturnsAsync(false);
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() => Preview());
        Assert.Empty(db.ChangeTracker.Entries<ApprovalEmail>());
    }

    [Fact]
    public async Task InputPricing_IsApprovedOnlyByWhoAlsoHoldsThePriceRight()
    {
        package.Purpose = WorkPackagePurpose.ProcurementInputPricing;
        await db.SaveChangesAsync();
        void GrantPrice(bool granted) => permissions.Setup(item => item.HasAsync(
            lead.Id, "work.packages.approve-price", It.IsAny<CancellationToken>())).ReturnsAsync(granted);

        // The confirm right alone is not enough, at preview and again at send.
        var refused = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() => Preview());
        Assert.Equal(WorkPackageApprovalEmailService.PriceApproverNotEligibleCode, refused.Code);
        GrantPrice(true);
        var preview = await Preview();
        GrantPrice(false);
        refused = await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() => Queue(preview.PreviewToken));
        Assert.Equal(WorkPackageApprovalEmailService.PriceApproverNotEligibleCode, refused.Code);
        Assert.Empty(db.ChangeTracker.Entries<ApprovalEmail>());

        permissions.Setup(item => item.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                "work.packages.verify", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { lead.Id, cm.Id });
        permissions.Setup(item => item.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(),
                "work.packages.approve-price", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { lead.Id, qs.Id });
        var candidates = await service.ListApproverCandidatesAsync(package, author.Id, default);
        Assert.Equal(lead.Id, Assert.Single(candidates).UserId);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData(" ")]
    public async Task Preview_NamesAnApproverWithoutEmail(string address)
    {
        lead.Email = address;
        await db.SaveChangesAsync();
        var error = await Assert.ThrowsAsync<ApprovalEmailMissingException>(() => Preview());
        Assert.Equal(lead.Id, Assert.Single(error.People).UserId);
    }

    [Fact]
    public async Task Preview_EncodesBusinessValues_AndQueueFreezesExactContent()
    {
        var preview = await Preview();
        Assert.True(preview.EmailEnabled);
        Assert.Contains("&lt;An Ph", preview.Body);
        Assert.Contains($"href=\"https://nicon.example.test/admin/work-packages/{package.Id}\"", preview.Body);
        Assert.DoesNotContain("<An Phú>", preview.Body);
        Assert.DoesNotContain("{{", preview.Body);
        var queued = await Queue(preview.PreviewToken);
        await db.SaveChangesAsync();
        Assert.Equal(lead.Id, queued.ApproverUserId);
        var row = Assert.Single(await db.ApprovalEmails.ToListAsync());
        Assert.Equal("input-price-offer.requested", row.TemplateCode);
        Assert.Equal(EntityTypes.ProcurementInputPriceOffer, row.RefEntityType);
        Assert.Equal(10, row.RefEntityId);
        Assert.Equal(preview.Subject, row.Subject);
        Assert.Equal(preview.Body, row.Body);
        Assert.Equal(lead.Email, row.ToEmail);
    }

    [Theory]
    [InlineData("template")]
    [InlineData("recipient")]
    [InlineData("record")]
    [InlineData("caller")]
    [InlineData("token")]
    public async Task Queue_RejectsChangedOrForgedPreview(string change)
    {
        var preview = await Preview();
        if (change == "template")
            (await db.ApprovalEmailTemplates.SingleAsync(t => t.Code == "input-price-offer.requested")).SubjectVi = "Đổi {{workPackageCode}}";
        if (change == "recipient") lead.Email = "new-lead@example.test";
        if (change == "record") package.Name = "Cập nhật phạm vi MEP";
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() => service.QueueAsync(package, "InputPriceOffer", 10, "BG-AN-PHU-01",
            author.Id, "version", change == "caller" ? lead.Id : author.Id, change == "token" ? "forged" : preview.PreviewToken, default));
        Assert.Empty(db.ChangeTracker.Entries<ApprovalEmail>());
    }

    [Fact]
    public async Task ChosenCc_IsCopied_AndStoredForTheResult()
    {
        var preview = await service.PreviewAsync(package, "InputPriceOffer", 10, "BG-AN-PHU-01", author.Id,
            "version", author.Id, default, new WorkPackageApprovalRecipientsRequest { CcUserIds = [qs.Id, cm.Id, cm.Id, lead.Id] });
        Assert.Equal(lead.Email, preview.ToEmail);
        Assert.Equal(new[] { author.Email, cm.Email, qs.Email }.Order(), preview.CcEmails!.Order());
        var queued = await Queue(preview.PreviewToken);
        Assert.Equal(new[] { cm.Id, qs.Id }.Order(), JsonSerializer.Deserialize<int[]>(queued.CcUserIdsJson)!.Order());
        Assert.Equal(lead.Id, package.LeadUserId);
    }

    [Fact]
    public async Task Cc_RejectsInactiveOrTooManyPeople()
    {
        cm.IsActive = false;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() => service.PreviewAsync(package,
            "InputPriceOffer", 10, "BG-AN-PHU-01", author.Id, "version", author.Id, default, new() { CcUserIds = [cm.Id] }));
        await Assert.ThrowsAsync<DepartmentWorkPackageOperationException>(() => service.PreviewAsync(package,
            "InputPriceOffer", 10, "BG-AN-PHU-01", author.Id, "version", author.Id, default,
            new() { CcUserIds = Enumerable.Range(1000, 21).ToList() }));
    }

    [Fact]
    public async Task SwitchedOff_PreviewsNoEmail_AndSendStillWorks()
    {
        (await db.ApprovalEmailTemplates.SingleAsync(t => t.Code == "input-price-offer.requested")).Enabled = false;
        await db.SaveChangesAsync();
        var preview = await Preview();
        Assert.False(preview.EmailEnabled);
        Assert.Equal("", preview.Body);
        await Queue(preview.PreviewToken);
        await db.SaveChangesAsync();
        Assert.Empty(db.ApprovalEmails);
    }

    [Theory]
    [InlineData("InputPriceOffer", "input-price-offer", EntityTypes.ProcurementInputPriceOffer)]
    [InlineData("FinanceReview", "finance-review", EntityTypes.DepartmentFinanceReview)]
    [InlineData("ProjectBoqRevision", "work-package-boq", EntityTypes.ProjectBoqRevision)]
    public async Task Result_GoesToTheSender_CopyingTheChosenCcTheApproverAndTheDelegate(string type, string prefix, string refType)
    {
        var deputy = new ApplicationUser { Email = "deputy@example.test", FullName = "Người duyệt thay", PhoneNumber = "0901234571", IsActive = true };
        db.Users.Add(deputy);
        await db.SaveChangesAsync();

        await service.QueueResultAsync(package, type, 10, "BG-AN-PHU-01", author.Id, JsonSerializer.Serialize(new[] { cm.Id, author.Id }),
            approved: false, "Thiếu bảng so sánh", lead.Id, deputy.Id, default);
        await db.SaveChangesAsync();

        var row = Assert.Single(await db.ApprovalEmails.ToListAsync());
        Assert.Equal(prefix + ".rejected", row.TemplateCode);
        Assert.Equal(refType, row.RefEntityType);
        Assert.Equal(author.Id, row.ToUserId);
        var cc = JsonSerializer.Deserialize<string[]>(row.CcEmailsJson)!;
        Assert.Equal(new[] { cm.Email, deputy.Email, lead.Email }.Order(), cc.Order());
        Assert.Contains(System.Net.WebUtility.HtmlEncode("Thiếu bảng so sánh"), row.Body);
    }

    private Task<WorkPackageApprovalPreview> Preview() => service.PreviewAsync(package, "InputPriceOffer", 10, "BG-AN-PHU-01", author.Id, "version", author.Id, default);
    private Task<WorkPackageApprovalQueued> Queue(string token) => service.QueueAsync(package, "InputPriceOffer", 10, "BG-AN-PHU-01", author.Id, "version", author.Id, token, default);
    public void Dispose() => db.Dispose();
}
