using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>
/// Overdue reminders for IFC packets: the person whose turn it is is reminded once per opening of a step,
/// and only when they can still decide it.
/// </summary>
public sealed class IfcApprovalReminderServiceTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc);
    private readonly AppDbContext db = DbContextFactory.Create();
    private readonly Mock<INotificationService> notifications = new();
    private readonly Mock<IPermissionService> permissions = new();
    private readonly IfcApprovalReminderService service;
    private readonly ApplicationUser chuNhiem;
    private readonly ApplicationUser projectManager;
    private readonly ApplicationUser preparer;
    private readonly DesignProject project;

    public IfcApprovalReminderServiceTests()
    {
        permissions.Setup(item => item.HasAsync(It.IsAny<int>(), "design.ifc.release", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        db.ApprovalEmailTemplates.AddRange(ApprovalEmailCatalog.All.Select(definition => new ApprovalEmailTemplate
        {
            Code = definition.Code,
            SubjectVi = definition.DefaultSubject,
            BodyVi = definition.DefaultBody,
        }));
        // The worker has no HTTP request, as in production.
        var approvalEmails = new IfcReleaseEmails(db,
            new ApprovalEmailService(db, Mock.Of<IEmailService>(), notifications.Object,
                NullLogger<ApprovalEmailService>.Instance),
            Mock.Of<Microsoft.AspNetCore.Http.IHttpContextAccessor>(), NullLogger<IfcReleaseEmails>.Instance);
        service = new IfcApprovalReminderService(db, notifications.Object, permissions.Object,
            NullLogger<IfcApprovalReminderService>.Instance, approvalEmails);
        chuNhiem = Staff("0911777001", "Lê Thị Chủ Nhiệm");
        projectManager = Staff("0911777002", "Trần Văn PM");
        preparer = Staff("0911777003", "Phạm Văn Chủ Trì");
        var customer = new Customer { Name = "Công ty Hưng Phát", Type = CustomerType.Company };
        db.Customers.Add(customer);
        db.SaveChanges();
        var operational = new OperationalProject
        {
            Code = "PJ-IFC-RM",
            Name = "Nhà xưởng Hưng Phát",
            CustomerId = customer.Id,
            ProjectManagerUserId = projectManager.Id,
        };
        db.OperationalProjects.Add(operational);
        db.SaveChanges();
        project = new DesignProject
        {
            OperationalProjectId = operational.Id,
            ProjectCode = "DP-IFC-RM",
            Name = "Thiết kế nhà xưởng",
            CustomerId = customer.Id,
            ProjectManagerUserId = chuNhiem.Id,
            CurrentStage = DesignProjectStage.ShopDrawing,
        };
        db.DesignProjects.Add(project);
        db.SaveChanges();
    }

    [Fact]
    public async Task OverdueStep_RemindsItsHolderOnce_EvenWhenRunTwice()
    {
        var release = Waiting(startedHoursAgo: 30, slaHours: 24);

        await service.SendOverdueAsync(Now, CancellationToken.None);
        await service.SendOverdueAsync(Now.AddMinutes(15), CancellationToken.None);

        notifications.Verify(item => item.NotifyFromTemplateAsync(chuNhiem.Id,
            IfcApprovalReminderService.TemplateCode,
            It.Is<IDictionary<string, string>>(data => data["releaseNumber"] == release.ReleaseNumber
                && data["stepName"] == "Chủ nhiệm kiểm tra"),
            "IfcRelease", release.Id, $"/admin/ifc-releases/{release.Id}", It.IsAny<string>()), Times.Once);
        Assert.Equal(1, await db.CrmDueReminders.CountAsync(r => r.Kind == CrmDueReminderKinds.IfcApprovalOverdue));
    }

    [Fact]
    public async Task OverdueStep_EmailsItsHolderOnceWithTheSiteAddressSavedWhenTheStepOpened()
    {
        // No request email exists: the link comes from the address saved when the step opened.
        var release = Waiting(startedHoursAgo: 30, slaHours: 24);

        await service.SendOverdueAsync(Now, CancellationToken.None);
        await service.SendOverdueAsync(Now.AddMinutes(15), CancellationToken.None);

        var email = Assert.Single(await db.ApprovalEmails
            .Where(item => item.TemplateCode == IfcReleaseEmails.Overdue).ToListAsync());
        Assert.Equal(chuNhiem.Id, email.ToUserId);
        var body = System.Net.WebUtility.HtmlDecode(email.Body);
        Assert.Contains($"https://nihome.test/admin/ifc-releases/{release.Id}", body);
        Assert.Contains("Chủ nhiệm kiểm tra", body);
    }

    [Fact]
    public async Task OverdueStep_WithoutASavedSiteAddress_StillNotifiesInAppButQueuesNoEmail()
    {
        var release = Waiting(startedHoursAgo: 30, slaHours: 24);
        release.LinkOrigin = null;
        db.SaveChanges();

        await service.SendOverdueAsync(Now, CancellationToken.None);

        Assert.Empty(await db.ApprovalEmails.Where(item => item.TemplateCode == IfcReleaseEmails.Overdue).ToListAsync());
        Assert.Equal(1, await db.CrmDueReminders.CountAsync(r => r.Kind == CrmDueReminderKinds.IfcApprovalOverdue));
        notifications.Verify(item => item.NotifyFromTemplateAsync(chuNhiem.Id,
            IfcApprovalReminderService.TemplateCode, It.IsAny<IDictionary<string, string>>(), "IfcRelease", release.Id,
            It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task OverdueEmailSwitchedOff_StillRemindsInAppOnceButQueuesNoEmail()
    {
        db.ApprovalEmailTemplates.Single(item => item.Code == IfcReleaseEmails.Overdue).Enabled = false;
        db.SaveChanges();
        var release = Waiting(startedHoursAgo: 30, slaHours: 24);

        await service.SendOverdueAsync(Now, CancellationToken.None);

        Assert.Empty(await db.ApprovalEmails.ToListAsync());
        Assert.Equal(1, await db.CrmDueReminders.CountAsync(r => r.Kind == CrmDueReminderKinds.IfcApprovalOverdue));
        notifications.Verify(item => item.NotifyFromTemplateAsync(chuNhiem.Id,
            IfcApprovalReminderService.TemplateCode, It.IsAny<IDictionary<string, string>>(), "IfcRelease", release.Id,
            It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task OverdueEmail_ReachesAnActiveDelegate_AndCopiesTheSenderAndTheCreator()
    {
        var deputy = Staff("0911777004", "Vũ Thị Ủy Quyền");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        db.ApprovalDelegations.Add(new ApprovalDelegation
        {
            DelegatorUserId = chuNhiem.Id,
            DelegateUserId = deputy.Id,
            StartDate = today.AddDays(-1),
            EndDate = today.AddDays(1),
            Reason = "Nghỉ phép",
            CreatedByUserId = chuNhiem.Id,
        });
        db.SaveChanges();
        Waiting(startedHoursAgo: 30, slaHours: 24, createdBy: projectManager.Id);

        await service.SendOverdueAsync(Now, CancellationToken.None);

        var emails = await db.ApprovalEmails.Where(item => item.TemplateCode == IfcReleaseEmails.Overdue)
            .OrderBy(item => item.Id).ToListAsync();
        Assert.Equal([chuNhiem.Id, deputy.Id], emails.Select(item => item.ToUserId));
        Assert.Null(emails[0].DelegationId);
        Assert.NotNull(emails[1].DelegationId);
        Assert.Contains(preparer.Email!, emails[0].CcEmailsJson);
        Assert.Contains(projectManager.Email!, emails[0].CcEmailsJson);
        // The CC goes on the holder's email only, as for every request email, so nobody is copied twice.
        Assert.Equal("[]", emails[1].CcEmailsJson);
    }

    [Fact]
    public async Task StepWithinItsHours_IsNotReminded()
    {
        Waiting(startedHoursAgo: 10, slaHours: 24);

        await service.SendOverdueAsync(Now, CancellationToken.None);

        notifications.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ASendAgainAfterAReturn_RemindsAgainForTheNewOpening()
    {
        var release = Waiting(startedHoursAgo: 30, slaHours: 24);
        await service.SendOverdueAsync(Now, CancellationToken.None);

        // Returned, sent again two days later and overdue again: a new Submit row opens the step.
        release.Decisions.Add(new IfcReleaseDecision
        {
            Action = IfcReleaseDecisionActions.Return,
            ActorUserId = chuNhiem.Id,
            Reason = "Thiếu bản vẽ",
            CreatedAt = Now,
        });
        release.Decisions.Add(new IfcReleaseDecision
        {
            Action = IfcReleaseDecisionActions.Submit,
            ActorUserId = preparer.Id,
            CreatedAt = Now,
        });
        db.SaveChanges();
        var steps = NewSteps(startedAt: Now.AddHours(-26));
        release.ApprovalStepsJson = QuoteApprovalChain.Write(steps);
        db.SaveChanges();
        await service.SendOverdueAsync(Now.AddDays(2), CancellationToken.None);

        notifications.Verify(item => item.NotifyFromTemplateAsync(chuNhiem.Id,
            IfcApprovalReminderService.TemplateCode, It.IsAny<IDictionary<string, string>>(), "IfcRelease", release.Id,
            It.IsAny<string>(), It.IsAny<string>()), Times.Exactly(2));
    }

    [Fact]
    public async Task HolderWhoCannotDecide_IsNotReminded()
    {
        // The preparer is also the Chủ nhiệm of the dossier's step, so the packet stalls rather than nagging them.
        Waiting(startedHoursAgo: 30, slaHours: 24, createdBy: chuNhiem.Id, submittedBy: chuNhiem.Id);

        await service.SendOverdueAsync(Now, CancellationToken.None);

        notifications.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task InactiveHolder_IsNotReminded()
    {
        Waiting(startedHoursAgo: 30, slaHours: 24);
        chuNhiem.IsActive = false;
        db.SaveChanges();

        await service.SendOverdueAsync(Now, CancellationToken.None);

        notifications.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task HolderWithoutTheReleaseRight_IsNotReminded()
    {
        Waiting(startedHoursAgo: 30, slaHours: 24);
        permissions.Setup(item => item.HasAsync(chuNhiem.Id, "design.ifc.release", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        await service.SendOverdueAsync(Now, CancellationToken.None);

        notifications.VerifyNoOtherCalls();
    }

    private List<QuoteApprovalStep> NewSteps(DateTime startedAt) =>
    [
        new(1, "Chủ nhiệm kiểm tra", "DESIGN_MANAGER", null, 24, chuNhiem.Id, chuNhiem.FullName!, startedAt, null),
        new(2, "PM phê duyệt", "PM", null, 24, projectManager.Id, projectManager.FullName!, null, null),
    ];

    /// <summary>A packet waiting at the Chủ nhiệm's step that started <paramref name="startedHoursAgo"/> hours ago.</summary>
    private IfcRelease Waiting(int startedHoursAgo, int slaHours, int? createdBy = null, int? submittedBy = null)
    {
        var started = Now.AddHours(-startedHoursAgo);
        var steps = NewSteps(started);
        steps[0] = steps[0] with { SlaHours = slaHours };
        var release = new IfcRelease
        {
            DesignProjectId = project.Id,
            ReleaseNumber = $"IFC-RM-{Guid.NewGuid():N}"[..14],
            Title = "Phát hành bản vẽ IFC nhà xưởng",
            Status = IfcReleaseStatus.PendingCheck,
            ApprovalStepsJson = QuoteApprovalChain.Write(steps),
            ApprovalStepIndex = 0,
            CreatedByUserId = createdBy ?? preparer.Id,
            SubmittedByUserId = submittedBy ?? preparer.Id,
            SubmittedAt = started,
            LinkOrigin = "https://nihome.test",
            Decisions =
            [
                new IfcReleaseDecision
                {
                    Action = IfcReleaseDecisionActions.Submit,
                    ActorUserId = submittedBy ?? preparer.Id,
                    CreatedAt = started,
                },
            ],
        };
        db.IfcReleases.Add(release);
        db.SaveChanges();
        return release;
    }

    private ApplicationUser Staff(string phone, string name)
    {
        var user = new ApplicationUser
        {
            PhoneNumber = phone,
            FullName = name,
            Email = $"{phone}@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        db.Users.Add(user);
        db.SaveChanges();
        return user;
    }

    public void Dispose() => db.Dispose();
}
