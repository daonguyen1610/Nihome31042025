using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class CmScheduleNotifierTests : IDisposable
{
    private readonly AppDbContext db = DbContextFactory.Create();
    private readonly CmScheduleNotifier notifier;
    private readonly ApplicationUser author = new() { Email = "cm.author@example.test", FullName = "Lê Phòng CM", PhoneNumber = "0901234567", IsActive = true };
    private readonly ApplicationUser pm = new() { Email = "pm@example.test", FullName = "Nguyễn PM", PhoneNumber = "0901234568", IsActive = true };
    private readonly ApplicationUser delegateUser = new() { Email = "delegate@example.test", FullName = "Trần Ủy quyền", PhoneNumber = "0901234569", IsActive = true };
    private readonly OperationalProject project;
    private readonly CmScheduleBaseline baseline;

    public CmScheduleNotifierTests()
    {
        db.AddRange(author, pm, delegateUser);
        db.ApprovalEmailTemplates.AddRange(ApprovalEmailCatalog.All.Select(d => new ApprovalEmailTemplate
        {
            Code = d.Code,
            SubjectVi = d.DefaultSubject,
            BodyVi = d.DefaultBody,
        }));
        db.SaveChanges();
        project = new OperationalProject { Code = "PJ-2026-014", Name = "Nhà máy An Phú", ProjectManagerUserId = pm.Id };
        db.Add(project);
        db.SaveChanges();
        baseline = new CmScheduleBaseline
        {
            OperationalProjectId = project.Id,
            Version = 2,
            CrmRevisionId = 1,
            Status = "Draft",
            ChangeReason = "Điều chỉnh mốc <bàn giao>",
            ItemsJson = JsonSerializer.Serialize(new[]
            {
                new CmScheduleLine(1, null, Guid.NewGuid(), "1.1", "Móng", new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 15),
                    new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 15), 20, true, []),
            }),
            ApproverUserId = pm.Id,
            SiteManagerUserId = pm.Id,
            CreatedByUserId = author.Id,
            RowVersion = [1],
        };
        db.Add(baseline);
        db.SaveChanges();
        notifier = new CmScheduleNotifier(db, new EphemeralDataProtectionProvider(),
            new ApprovalEmailService(db, Mock.Of<IEmailService>(), Mock.Of<INotificationService>(), NullLogger<ApprovalEmailService>.Instance),
            TestHttpContext.ServedFrom("https://nicon.example.test"), NullLogger<CmScheduleNotifier>.Instance);
    }

    [Fact]
    public async Task Request_GoesToThePm_CopyingTheAuthor_ExactlyAsPreviewed()
    {
        var preview = await notifier.PreviewAsync(baseline, author.Id, default);
        Assert.True(preview.EmailEnabled);
        var shown = Assert.Single(preview.Emails);
        Assert.Equal(pm.Email, shown.ToEmail);
        Assert.Equal([author.Email!], shown.CcEmails);
        Assert.Contains(WebUtility.HtmlEncode("Điều chỉnh mốc <bàn giao>"), shown.Body);
        Assert.Contains($"/admin/construction/cm/schedule?projectId={project.Id}", shown.Body);

        await notifier.QueueAsync(baseline, author.Id, preview.PreviewToken, default);
        await db.SaveChangesAsync();
        var queued = await db.ApprovalEmails.SingleAsync();
        Assert.Equal((CmScheduleNotifier.Requested, CmScheduleNotifier.RefType, baseline.Id, pm.Id),
            (queued.TemplateCode, queued.RefEntityType, queued.RefEntityId, queued.ToUserId));
        Assert.Equal((shown.Subject, shown.Body), (queued.Subject, queued.Body));
    }

    [Fact]
    public async Task Queue_RejectsAPreviewOfAnotherPlanOrCaller()
    {
        var preview = await notifier.PreviewAsync(baseline, author.Id, default);
        await Assert.ThrowsAsync<CmScheduleException>(() => notifier.QueueAsync(baseline, pm.Id, preview.PreviewToken, default));
        baseline.ChangeReason = "Lý do khác";
        await Assert.ThrowsAsync<CmScheduleException>(() => notifier.QueueAsync(baseline, author.Id, preview.PreviewToken, default));
        await Assert.ThrowsAsync<CmScheduleException>(() => notifier.QueueAsync(baseline, author.Id, "forged", default));
        Assert.Empty(db.ChangeTracker.Entries<ApprovalEmail>());
    }

    [Fact]
    public async Task ProjectWithoutPm_NamesTheMissingRole()
    {
        project.ProjectManagerUserId = null;
        await db.SaveChangesAsync();
        var error = await Assert.ThrowsAsync<ApprovalNoDeciderException>(() => notifier.PreviewAsync(baseline, author.Id, default));
        Assert.Equal("approvalEmail.noDecider.cmSchedule", error.RoleLabelKey);
    }

    [Fact]
    public async Task PmWithoutEmail_IsNamed()
    {
        pm.Email = " ";
        await db.SaveChangesAsync();
        var error = await Assert.ThrowsAsync<ApprovalEmailMissingException>(() => notifier.PreviewAsync(baseline, author.Id, default));
        Assert.Equal(pm.Id, Assert.Single(error.People).UserId);
    }

    [Fact]
    public async Task PmWithoutEmail_DoesNotBlock_WhenTheEmailIsSwitchedOff()
    {
        // Decision 11/12/2026: an email that is never sent never needs an address.
        pm.Email = " ";
        (await db.ApprovalEmailTemplates.SingleAsync(t => t.Code == CmScheduleNotifier.Requested)).Enabled = false;
        await db.SaveChangesAsync();
        var preview = await notifier.PreviewAsync(baseline, author.Id, default);
        Assert.False(preview.EmailEnabled);
        await notifier.QueueAsync(baseline, author.Id, preview.PreviewToken, default);
        Assert.Empty(db.ChangeTracker.Entries<ApprovalEmail>());
    }

    [Fact]
    public async Task NobodyToDecide_StillBlocks_WhenTheEmailIsSwitchedOff()
    {
        project.ProjectManagerUserId = null;
        (await db.ApprovalEmailTemplates.SingleAsync(t => t.Code == CmScheduleNotifier.Requested)).Enabled = false;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ApprovalNoDeciderException>(() => notifier.PreviewAsync(baseline, author.Id, default));
    }

    [Fact]
    public async Task SwitchedOff_PreviewsNoEmail_AndSendQueuesNothing()
    {
        (await db.ApprovalEmailTemplates.SingleAsync(t => t.Code == CmScheduleNotifier.Requested)).Enabled = false;
        await db.SaveChangesAsync();
        var preview = await notifier.PreviewAsync(baseline, author.Id, default);
        Assert.False(preview.EmailEnabled);
        Assert.Empty(preview.Emails);
        await notifier.QueueAsync(baseline, author.Id, preview.PreviewToken, default);
        Assert.Empty(db.ChangeTracker.Entries<ApprovalEmail>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Decision_GoesToTheAuthor_CopyingThePmAndTheDelegate(bool approved)
    {
        await notifier.QueueResultAsync(baseline, approved, approved ? null : "Thiếu mốc lắp dựng", pm.Id, delegateUser.Id, default);
        await db.SaveChangesAsync();
        var result = await db.ApprovalEmails.SingleAsync();
        Assert.Equal(approved ? CmScheduleNotifier.Approved : CmScheduleNotifier.Rejected, result.TemplateCode);
        Assert.Equal(author.Id, result.ToUserId);
        Assert.Equal(new[] { pm.Email, delegateUser.Email }.Order(), JsonSerializer.Deserialize<string[]>(result.CcEmailsJson)!.Order());
        if (!approved) Assert.Contains(WebUtility.HtmlEncode("Thiếu mốc lắp dựng"), result.Body);
    }

    [Fact]
    public async Task Withdrawn_GoesToThePm_CopyingTheAuthor()
    {
        await notifier.QueueWithdrawnAsync(baseline, default);
        await db.SaveChangesAsync();
        var notice = await db.ApprovalEmails.SingleAsync();
        Assert.Equal((CmScheduleNotifier.Withdrawn, pm.Id), (notice.TemplateCode, notice.ToUserId));
        Assert.Equal([author.Email!], JsonSerializer.Deserialize<string[]>(notice.CcEmailsJson));
    }

    [Fact]
    public async Task Withdrawn_AlsoReachesTheDelegateWhoGotTheRequest()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        db.ApprovalDelegations.Add(new ApprovalDelegation
        {
            DelegatorUserId = pm.Id,
            DelegateUserId = delegateUser.Id,
            StartDate = today.AddDays(-1),
            EndDate = today.AddDays(1),
            Reason = "Nghỉ phép",
            CreatedByUserId = pm.Id,
        });
        await db.SaveChangesAsync();
        var preview = await notifier.PreviewAsync(baseline, author.Id, default);
        await notifier.QueueAsync(baseline, author.Id, preview.PreviewToken, default);
        await db.SaveChangesAsync();
        Assert.Contains(delegateUser.Email!, db.ApprovalEmails.Single(e => e.TemplateCode == CmScheduleNotifier.Requested && e.ToUserId == pm.Id).CcEmailsJson);

        await notifier.QueueWithdrawnAsync(baseline, default);
        await db.SaveChangesAsync();

        var notice = await db.ApprovalEmails.SingleAsync(e => e.TemplateCode == CmScheduleNotifier.Withdrawn);
        Assert.Equal(pm.Id, notice.ToUserId);
        Assert.Equal(new[] { author.Email!, delegateUser.Email! }.Order(),
            JsonSerializer.Deserialize<string[]>(notice.CcEmailsJson)!.Order());
    }

    public void Dispose() => db.Dispose();
}
