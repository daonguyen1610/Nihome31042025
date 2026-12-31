using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class QuoteApprovalEmailServiceTests : IDisposable
{
    private readonly AppDbContext db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> permissions = new();

    public QuoteApprovalEmailServiceTests()
    {
        db.ApprovalEmailTemplates.AddRange(ApprovalEmailCatalog.All.Select(d => new ApprovalEmailTemplate
        {
            Code = d.Code,
            SubjectVi = d.DefaultSubject,
            BodyVi = d.DefaultBody,
        }));
        db.SaveChanges();
    }

    public void Dispose() => db.Dispose();

    [Fact]
    public async Task QueueDecision_AddressesAuthorAndCcsTheTeam()
    {
        var (quote, owner, approver) = await SeedPendingQuoteAsync();
        var teammate = await AddMemberAsync(quote, "design@example.com", "0901234003");
        AllowView();
        var service = CreateService();

        await service.QueueDecisionAsync(quote.Id, approver.Id, approved: true, "Đồng ý", null, default);
        await db.SaveChangesAsync();

        var message = await db.ApprovalEmails.SingleAsync();
        Assert.Equal(QuoteApprovalEmailService.Approved, message.TemplateCode);
        Assert.Equal(ApprovalEmailKinds.Result, message.Kind);
        Assert.Equal(QuoteApprovalEmailService.RefType, message.RefEntityType);
        Assert.Equal(quote.Id, message.RefEntityId);
        Assert.Equal(owner.Id, message.ToUserId);
        Assert.Equal(ApprovalEmail.Pending, message.Status);
        var cc = JsonSerializer.Deserialize<string[]>(message.CcEmailsJson)!;
        Assert.Contains(teammate.Email, cc);
        Assert.Contains(approver.Email, cc);
        Assert.DoesNotContain(owner.Email, cc);
        Assert.Contains("https://nicon.example/admin/quotes/" + quote.Id, message.Body);
    }

    [Fact]
    public async Task FileDecisionEmailUsesGrandTotalIncludingVat()
    {
        var (quote, _, approver) = await SeedPendingQuoteAsync();
        quote.Method = QuoteMethod.File;
        quote.Subtotal = 1000m;
        quote.VatPercent = 8m;
        quote.GrandTotal = 1080m;
        await db.SaveChangesAsync();

        await CreateService().QueueDecisionAsync(quote.Id, approver.Id, approved: true, null, null, default);
        await db.SaveChangesAsync();

        Assert.Contains("1,080", (await db.ApprovalEmails.SingleAsync()).Body);
    }

    [Fact]
    public async Task RejectedDecision_UsesTheRejectedTemplateWithTheReason()
    {
        var (quote, _, approver) = await SeedPendingQuoteAsync();
        var service = CreateService();

        await service.QueueDecisionAsync(quote.Id, approver.Id, approved: false, "Thiếu điều khoản thanh toán", null, default);
        await db.SaveChangesAsync();

        var message = await db.ApprovalEmails.SingleAsync();
        Assert.Equal(QuoteApprovalEmailService.Rejected, message.TemplateCode);
        Assert.Contains(System.Net.WebUtility.HtmlEncode("Thiếu điều khoản thanh toán"), message.Body);
    }

    [Fact]
    public async Task DelegateDecision_NamesTheDelegateAndCopiesTheApprover()
    {
        var (quote, owner, approver) = await SeedPendingQuoteAsync();
        var delegate_ = new ApplicationUser
        {
            Email = "deputy@example.com",
            PhoneNumber = "0901234004",
            FullName = "Người được ủy quyền",
            IsActive = true,
        };
        db.Users.Add(delegate_);
        await db.SaveChangesAsync();
        var service = CreateService();

        await service.QueueDecisionAsync(quote.Id, approver.Id, approved: true, null, delegate_.Id, default);
        await db.SaveChangesAsync();

        var message = await db.ApprovalEmails.SingleAsync();
        Assert.Equal(owner.Id, message.ToUserId);
        var cc = JsonSerializer.Deserialize<string[]>(message.CcEmailsJson)!;
        Assert.Contains(approver.Email, cc);
        Assert.Contains(delegate_.Email, cc);
        Assert.Contains("Người được ủy quyền", message.Body);
    }

    [Fact]
    public async Task SubmitterWithoutEmail_NeverBlocksTheDecision()
    {
        var (quote, owner, approver) = await SeedPendingQuoteAsync();
        owner.Email = "";
        await db.SaveChangesAsync();
        var service = CreateService();

        await service.QueueDecisionAsync(quote.Id, approver.Id, approved: true, null, null, default);
        await db.SaveChangesAsync();

        Assert.Equal(ApprovalEmail.NeedsAction, (await db.ApprovalEmails.SingleAsync()).Status);
    }

    [Fact]
    public async Task SwitchedOffTemplate_QueuesNothing()
    {
        var (quote, _, approver) = await SeedPendingQuoteAsync();
        (await db.ApprovalEmailTemplates.SingleAsync(t => t.Code == QuoteApprovalEmailService.Approved)).Enabled = false;
        await db.SaveChangesAsync();
        var service = CreateService();

        await service.QueueDecisionAsync(quote.Id, approver.Id, approved: true, null, null, default);
        await db.SaveChangesAsync();

        Assert.Empty(db.ApprovalEmails);
    }

    [Fact]
    public async Task NextStep_StopsWhenTheNextApproverHasNoEmail()
    {
        var (quote, _, _) = await SeedPendingQuoteAsync();
        var next = new ApplicationUser { Email = "", PhoneNumber = "0901234005", FullName = "BGĐ", IsActive = true };
        db.Users.Add(next);
        await db.SaveChangesAsync();
        var service = CreateService();

        await Assert.ThrowsAsync<ApprovalEmailMissingException>(() =>
            service.QueueNextStepAsync(quote.Id, next.Id, default));
        Assert.Empty(db.ChangeTracker.Entries<ApprovalEmail>());
    }

    [Fact]
    public async Task NextStep_WithoutEmail_DoesNotBlock_WhenTheRequestEmailIsSwitchedOff()
    {
        // Decision 11/12/2026: an email that is never sent never needs an address.
        var (quote, _, _) = await SeedPendingQuoteAsync();
        var next = new ApplicationUser { Email = "", PhoneNumber = "0901234006", FullName = "BGĐ", IsActive = true };
        db.Users.Add(next);
        (await db.ApprovalEmailTemplates.SingleAsync(t => t.Code == QuoteApprovalEmailService.Requested)).Enabled = false;
        await db.SaveChangesAsync();

        await CreateService().QueueNextStepAsync(quote.Id, next.Id, default);

        Assert.Empty(db.ChangeTracker.Entries<ApprovalEmail>());
    }

    [Fact]
    public async Task NextStep_QueuesTheRequestForTheNextApprover()
    {
        var (quote, owner, _) = await SeedPendingQuoteAsync();
        var next = new ApplicationUser { Email = "director@example.com", PhoneNumber = "0901234006", FullName = "BGĐ", IsActive = true };
        db.Users.Add(next);
        await db.SaveChangesAsync();
        var service = CreateService();

        await service.QueueNextStepAsync(quote.Id, next.Id, default);
        await db.SaveChangesAsync();

        var message = await db.ApprovalEmails.SingleAsync();
        Assert.Equal(QuoteApprovalEmailService.Requested, message.TemplateCode);
        Assert.Equal(next.Id, message.ToUserId);
        Assert.Contains(owner.Email, JsonSerializer.Deserialize<string[]>(message.CcEmailsJson)!);
    }

    [Fact]
    public async Task Decision_CannotBeQueuedBySomeoneOtherThanTheApprover()
    {
        var (quote, _, _) = await SeedPendingQuoteAsync();
        var service = CreateService();

        await Assert.ThrowsAsync<QuoteOperationException>(() =>
            service.QueueDecisionAsync(quote.Id, quote.OwnerUserId!.Value, approved: true, null, null, default));
    }

    private void AllowView()
    {
        permissions.Setup(item => item.HasAsync(It.IsAny<int>(), "crm.quotes.view", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        permissions.Setup(item => item.HasAsync(It.IsAny<int>(), "crm.quotes.view.all", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
    }

    private async Task<ApplicationUser> AddMemberAsync(Quote quote, string email, string phone)
    {
        var user = new ApplicationUser { Email = email, PhoneNumber = phone, FullName = "Thiết kế", IsActive = true };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = quote.OperationalProjectId!.Value,
            UserId = user.Id,
            Position = "Design",
            StartedAt = DateTime.UtcNow,
            CreatedByUserId = user.Id,
            UpdatedByUserId = user.Id,
        });
        await db.SaveChangesAsync();
        return user;
    }

    private async Task<(Quote Quote, ApplicationUser Owner, ApplicationUser Approver)> SeedPendingQuoteAsync()
    {
        // The head of Cung ứng (DEPT_HEAD of PROCUREMENT) approves when no workflow is set.
        var managerRole = new Role { Code = RbacRoleCodes.DepartmentHead, Name = "Trưởng bộ phận", RoleGroup = new RoleGroup { Code = RoleGroupCodes.Procurement, LabelKey = "rbac.group.procurement" } };
        var owner = new ApplicationUser
        {
            Email = "sales@example.com",
            PhoneNumber = "0901234001",
            FullName = "Sales",
            IsActive = true,
        };
        var approver = new ApplicationUser
        {
            Email = "manager@example.com",
            PhoneNumber = "0901234002",
            FullName = "Manager",
            RoleEntity = managerRole,
            IsActive = true,
        };
        var project = new OperationalProject { Code = "PJ-DECISION", Name = "Dự án quyết định" };
        db.AddRange(owner, approver, project);
        await db.SaveChangesAsync();
        var quote = new Quote
        {
            Code = "QT-DECISION-01",
            Opportunity = new Opportunity { Name = "Cơ hội quyết định" },
            OperationalProjectId = project.Id,
            OwnerUserId = owner.Id,
            Status = QuoteStatus.PendingApproval,
            ApprovalApproverUserId = approver.Id,
            SubmittedByUserId = owner.Id,
        };
        db.Quotes.Add(quote);
        await db.SaveChangesAsync();
        return (quote, owner, approver);
    }

    private QuoteApprovalEmailService CreateService() => new(db, new EphemeralDataProtectionProvider(),
        permissions.Object,
        new ApprovalEmailService(db, Mock.Of<IEmailService>(), Mock.Of<INotificationService>(),
            NullLogger<ApprovalEmailService>.Instance),
        TestHttpContext.ServedFrom("https://nicon.example"), NullLogger<QuoteApprovalEmailService>.Instance);
}
