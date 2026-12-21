using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class ProjectScheduleNotifierTests : IDisposable
{
    private readonly AppDbContext db = DbContextFactory.Create();
    private readonly ProjectScheduleNotifier notifier;
    private readonly ApplicationUser author = new() { Email = "crm@example.test", FullName = "Lê CRM", PhoneNumber = "0901234567", IsActive = true };
    private readonly ApplicationUser approver = new() { Email = "pm@example.test", FullName = "Nguyễn PM", PhoneNumber = "0901234568", IsActive = true };
    private readonly ApplicationUser other = new() { Email = "head.crm@example.test", FullName = "Trưởng KD", PhoneNumber = "0901234569", IsActive = true };
    private readonly ApplicationUser noEmail = new() { Email = " ", FullName = "Chỉ huy trưởng", PhoneNumber = "0901234570", IsActive = true };
    private readonly ProjectScheduleRevision revision;

    public ProjectScheduleNotifierTests()
    {
        db.AddRange(author, approver, other, noEmail);
        db.ApprovalEmailTemplates.AddRange(ApprovalEmailCatalog.All.Select(d => new ApprovalEmailTemplate
        {
            Code = d.Code,
            SubjectVi = d.DefaultSubject,
            BodyVi = d.DefaultBody,
        }));
        db.SaveChanges();
        var project = new OperationalProject { Code = "PJ-2026-021", Name = "Kho lạnh Bình Dương" };
        db.Add(project);
        db.SaveChanges();
        revision = new ProjectScheduleRevision
        {
            OperationalProjectId = project.Id,
            Version = 3,
            ChangeReason = "Chủ đầu tư dời mốc <bàn giao>",
            CreatedByUserId = author.Id,
            SubmittedByUserId = author.Id,
            ApproverUserId = approver.Id,
        };
        db.Add(revision);
        db.SaveChanges();
        notifier = new ProjectScheduleNotifier(db,
            new ApprovalEmailService(db, Mock.Of<IEmailService>(), Mock.Of<INotificationService>(), NullLogger<ApprovalEmailService>.Instance),
            TestHttpContext.ServedFrom("https://nicon.example.test"), NullLogger<ProjectScheduleNotifier>.Instance);
    }

    [Fact]
    public async Task Request_GoesToTheApprover_CopyingTheAuthor_AsPreviewed_AndNeverTwice()
    {
        var preview = await notifier.PreviewRequestAsync(revision, approver.Id, author.Id, "1 · Móng", default);
        Assert.NotNull(preview);
        Assert.Equal(approver.Email, preview.ToEmail);
        Assert.Equal([author.Email!], JsonSerializer.Deserialize<string[]>(preview.CcEmailsJson));
        Assert.Contains(WebUtility.HtmlEncode("Chủ đầu tư dời mốc <bàn giao>"), preview.Body);

        await notifier.QueueRequestAsync(revision, approver.Id, author.Id, "1 · Móng", default);
        await db.SaveChangesAsync();
        await notifier.QueueRequestAsync(revision, approver.Id, author.Id, "1 · Móng", default);
        await db.SaveChangesAsync();
        var queued = await db.ApprovalEmails.SingleAsync();
        Assert.Equal((preview.Subject, preview.Body, approver.Id), (queued.Subject, queued.Body, queued.ToUserId));
    }

    [Fact]
    public async Task ApproverWithoutEmail_IsNamed()
    {
        var error = await Assert.ThrowsAsync<ApprovalEmailMissingException>(() =>
            notifier.PreviewRequestAsync(revision, noEmail.Id, author.Id, "", default));
        Assert.Equal(noEmail.Id, Assert.Single(error.People).UserId);
    }

    [Fact]
    public async Task Reassigned_GoesToTheOldApprover_CopyingTheAuthor()
    {
        await notifier.QueueReassignedAsync(revision, approver.Id, author.Id, default);
        await db.SaveChangesAsync();
        var notice = await db.ApprovalEmails.SingleAsync();
        Assert.Equal((ProjectScheduleNotifier.Reassigned, approver.Id), (notice.TemplateCode, notice.ToUserId));
        Assert.Equal([author.Email!], JsonSerializer.Deserialize<string[]>(notice.CcEmailsJson));
    }

    [Fact]
    public async Task Reassigned_AlsoReachesTheDelegateWhoGotTheRequest()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        db.ApprovalDelegations.Add(new ApprovalDelegation
        {
            DelegatorUserId = approver.Id,
            DelegateUserId = other.Id,
            StartDate = today.AddDays(-1),
            EndDate = today.AddDays(1),
            Reason = "Nghỉ phép",
            CreatedByUserId = approver.Id,
        });
        await db.SaveChangesAsync();
        await notifier.QueueRequestAsync(revision, approver.Id, author.Id, "1 · Móng", default);
        await db.SaveChangesAsync();
        Assert.Contains(other.Email!, db.ApprovalEmails.Single(e => e.TemplateCode == ProjectScheduleNotifier.Requested && e.ToUserId == approver.Id).CcEmailsJson);

        await notifier.QueueReassignedAsync(revision, approver.Id, author.Id, default);
        await db.SaveChangesAsync();

        var notice = await db.ApprovalEmails.SingleAsync(e => e.TemplateCode == ProjectScheduleNotifier.Reassigned);
        Assert.Equal(approver.Id, notice.ToUserId);
        Assert.Equal(new[] { author.Email!, other.Email! }.Order(),
            JsonSerializer.Deserialize<string[]>(notice.CcEmailsJson)!.Order());
    }

    [Fact]
    public async Task Rejected_GoesToTheAuthor_CopyingTheApproverAndTheDelegate()
    {
        await notifier.QueueRejectedAsync(revision, approver.Id, other.Id, "Mốc kết cấu chưa theo yêu cầu mới", default);
        await db.SaveChangesAsync();
        var result = await db.ApprovalEmails.SingleAsync();
        Assert.Equal((ProjectScheduleNotifier.Rejected, author.Id), (result.TemplateCode, result.ToUserId));
        Assert.Equal(new[] { approver.Email, other.Email }.Order(), JsonSerializer.Deserialize<string[]>(result.CcEmailsJson)!.Order());
        Assert.Contains(WebUtility.HtmlEncode("Mốc kết cấu chưa theo yêu cầu mới"), result.Body);
    }

    [Fact]
    public async Task Published_OneEmailForTheEvent_AsPreviewed_CopyingTheOtherFollowers()
    {
        int[] followers = [author.Id, other.Id, noEmail.Id];
        var preview = Assert.Single(await notifier.PreviewPublishedAsync(revision, followers, "1 · Móng", approver.Id, default));
        await notifier.QueuePublishedAsync(revision, followers, "1 · Móng", approver.Id, default);
        await db.SaveChangesAsync();
        var queued = await db.ApprovalEmails.SingleAsync();
        Assert.Equal(author.Id, queued.ToUserId);
        Assert.Equal([other.Email!], JsonSerializer.Deserialize<string[]>(queued.CcEmailsJson)!);
        Assert.Contains(WebUtility.HtmlEncode(other.FullName), queued.Body);
        Assert.Equal((preview.Body, preview.CcEmailsJson), (queued.Body, queued.CcEmailsJson));
    }

    [Fact]
    public void LongChangeSummary_IsCut()
    {
        var summary = new string('x', ProjectScheduleNotifier.MaxSummaryLength + 50);
        var capped = ProjectScheduleNotifier.CapSummary(summary);
        Assert.Equal(ProjectScheduleNotifier.MaxSummaryLength, capped.Length);
        Assert.EndsWith("…", capped);
        Assert.Equal("ngắn", ProjectScheduleNotifier.CapSummary("ngắn"));
    }

    [Fact]
    public async Task SwitchedOff_QueuesNothing()
    {
        foreach (var template in db.ApprovalEmailTemplates.Where(t => t.Code.StartsWith("project-schedule.")))
            template.Enabled = false;
        await db.SaveChangesAsync();
        Assert.Null(await notifier.PreviewRequestAsync(revision, approver.Id, author.Id, "", default));
        Assert.Empty(await notifier.PreviewPublishedAsync(revision, [author.Id], "", approver.Id, default));
        await notifier.QueueRequestAsync(revision, approver.Id, author.Id, "", default);
        await notifier.QueueRejectedAsync(revision, approver.Id, null, "Lý do", default);
        Assert.Empty(db.ChangeTracker.Entries<ApprovalEmail>());
    }

    public void Dispose() => db.Dispose();
}
