using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class NotificationServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly NotificationService _sut;

    public NotificationServiceTests()
    {
        _db = DbContextFactory.Create();
        _sut = NotificationServiceTestFactory.Create(_db);
    }

    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData(NotificationChannel.InApp, false)]
    [InlineData(NotificationChannel.Both, true)]
    public async Task IncidentAlert_UsesRecipientLanguageAndReportsEmailOnly(NotificationChannel channel, bool sent)
    {
        var user = await SeedUserAsync(UserRole.USER);
        var template = await SeedTemplateAsync(HseIncidentAlerts.Template, channel);
        SeedTranslation(template.TitleKey, "vi", "VI title");
        SeedTranslation(template.TitleKey, "ja", "JA title");
        await _db.SaveChangesAsync();
        await _sut.SetLanguageAsync(user.Id, "ja");

        Assert.Equal(sent, await _sut.TryNotifyFromTemplateAsync(user.Id, template.Code));
        Assert.Equal("JA title", Assert.Single(_db.Notifications).Title);
    }

    [Fact]
    public async Task CreateAsync_CreatesNotificationForUser()
    {
        var user = await SeedUserAsync(UserRole.ADMIN);

        var result = await _sut.CreateAsync(user.Id, "System", "Hello", "Body", "/admin");

        Assert.Equal("System", result.Module);
        Assert.Equal(1, _db.Notifications.Count());
    }

    [Fact]
    public async Task CreateForAdminsAsync_CreatesOnlyForActiveAdmins()
    {
        var superAdmin = await SeedUserAsync(UserRole.SUPER_ADMIN);
        var admin = await SeedUserAsync(UserRole.ADMIN);
        await SeedUserAsync(UserRole.ADMIN, isActive: false);
        await SeedUserAsync(UserRole.USER);

        var count = await _sut.CreateForAdminsAsync("Contact", "New contact");

        Assert.Equal(2, count);
        Assert.Contains(_db.Notifications, n => n.UserId == superAdmin.Id);
        Assert.Contains(_db.Notifications, n => n.UserId == admin.Id);
    }

    [Fact]
    public async Task GetForUserAsync_ReturnsOnlyCurrentUserNotifications()
    {
        var user = await SeedUserAsync(UserRole.ADMIN);
        var other = await SeedUserAsync(UserRole.ADMIN);
        await _sut.CreateAsync(other.Id, "System", "Other");
        await _sut.CreateAsync(user.Id, "System", "Mine");

        var result = await _sut.GetForUserAsync(user.Id);

        Assert.Single(result);
        Assert.Equal("Mine", result[0].Title);
    }

    [Fact]
    public async Task GetForUserAsync_ReturnsRequestedPageInNewestOrder()
    {
        var user = await SeedUserAsync(UserRole.ADMIN);
        var baseDate = new DateTime(2026, 5, 26, 0, 0, 0, DateTimeKind.Utc);
        await SeedNotificationAsync(user.Id, "Oldest", baseDate);
        await SeedNotificationAsync(user.Id, "Middle", baseDate.AddMinutes(1));
        await SeedNotificationAsync(user.Id, "Newest", baseDate.AddMinutes(2));

        var result = await _sut.GetForUserAsync(user.Id, skip: 1, take: 1);

        Assert.Single(result);
        Assert.Equal("Middle", result[0].Title);
    }

    [Fact]
    public async Task GetForUserAsync_ClampsPageSize()
    {
        var user = await SeedUserAsync(UserRole.ADMIN);
        var baseDate = new DateTime(2026, 5, 26, 0, 0, 0, DateTimeKind.Utc);
        for (var index = 0; index < 105; index++)
        {
            await SeedNotificationAsync(user.Id, $"Notification {index}", baseDate.AddMinutes(index));
        }

        var result = await _sut.GetForUserAsync(user.Id, skip: -10, take: 500);

        Assert.Equal(100, result.Count);
        Assert.Equal("Notification 104", result[0].Title);
    }

    [Fact]
    public async Task GetUnreadCountAsync_CountsUnreadForUser()
    {
        var user = await SeedUserAsync(UserRole.ADMIN);
        var read = await _sut.CreateAsync(user.Id, "System", "Read");
        await _sut.CreateAsync(user.Id, "System", "Unread");
        await _sut.MarkReadAsync(read.Id, user.Id);

        var count = await _sut.GetUnreadCountAsync(user.Id);

        Assert.Equal(1, count);
    }

    [Fact]
    public async Task MarkReadAsync_ReturnsNull_ForWrongUser()
    {
        var user = await SeedUserAsync(UserRole.ADMIN);
        var other = await SeedUserAsync(UserRole.ADMIN);
        var notification = await _sut.CreateAsync(user.Id, "System", "Mine");

        var result = await _sut.MarkReadAsync(notification.Id, other.Id);

        Assert.Null(result);
        Assert.False(_db.Notifications.Single(n => n.Id == notification.Id).IsRead);
    }

    [Fact]
    public async Task MarkAllReadAsync_MarksOnlyCurrentUserNotifications()
    {
        var user = await SeedUserAsync(UserRole.ADMIN);
        var other = await SeedUserAsync(UserRole.ADMIN);
        await _sut.CreateAsync(user.Id, "System", "One");
        await _sut.CreateAsync(user.Id, "System", "Two");
        await _sut.CreateAsync(other.Id, "System", "Other");

        var count = await _sut.MarkAllReadAsync(user.Id);

        Assert.Equal(2, count);
        Assert.Equal(0, await _sut.GetUnreadCountAsync(user.Id));
        Assert.Equal(1, await _sut.GetUnreadCountAsync(other.Id));
    }

    [Fact]
    public async Task DeleteAsync_DeletesOnlyCurrentUserNotification()
    {
        var user = await SeedUserAsync(UserRole.ADMIN);
        var other = await SeedUserAsync(UserRole.ADMIN);
        var notification = await _sut.CreateAsync(user.Id, "System", "Mine");

        Assert.False(await _sut.DeleteAsync(notification.Id, other.Id));
        Assert.True(await _sut.DeleteAsync(notification.Id, user.Id));
        Assert.Empty(_db.Notifications);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_DoesNotLeaveAFailedNoticeForTheNextSave()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new RejectNotificationSave()).Options);
        var user = new ApplicationUser { PhoneNumber = "0900000999", FullName = "Reader", IsActive = true };
        db.Users.Add(user);
        db.NotificationTemplates.Add(new NotificationTemplate
        {
            Code = "quote.approved",
            Module = "crm.quotes",
            TitleKey = "title",
            BodyKey = "body",
            Channel = NotificationChannel.InApp,
            IsActive = true,
        });
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            NotificationServiceTestFactory.Create(db).NotifyFromTemplateAsync(user.Id, "quote.approved"));

        await db.SaveChangesAsync();
        Assert.Empty(db.Notifications);
    }

    private sealed class RejectNotificationSave : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            eventData.Context!.ChangeTracker.Entries<Notification>().Any(x => x.State == EntityState.Added)
                ? throw new DbUpdateException("Notification rejected.")
                : base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    // -------------- NIH-381: NotifyFromTemplateAsync + channel routing --------------

    [Fact]
    public async Task NotifyFromTemplateAsync_ReturnsNull_WhenTemplateMissing()
    {
        var user = await SeedUserAsync(UserRole.ADMIN);

        var result = await _sut.NotifyFromTemplateAsync(user.Id, "nope");

        Assert.Null(result);
        Assert.Empty(_db.Notifications);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_ReturnsNull_WhenTemplateInactive()
    {
        var user = await SeedUserAsync(UserRole.ADMIN);
        await SeedTemplateAsync("quote.approved", channel: NotificationChannel.InApp, isActive: false);

        var result = await _sut.NotifyFromTemplateAsync(user.Id, "quote.approved");

        Assert.Null(result);
        Assert.Empty(_db.Notifications);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_ReturnsNull_WhenUserInactive()
    {
        var user = await SeedUserAsync(UserRole.ADMIN, isActive: false);
        await SeedTemplateAsync("lead.assigned", channel: NotificationChannel.InApp);

        var result = await _sut.NotifyFromTemplateAsync(user.Id, "lead.assigned");

        Assert.Null(result);
        Assert.Empty(_db.Notifications);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_TranslatesLabelValuesIntoTheRecipientsLanguage()
    {
        // Stages and statuses are sent as label keys so nobody reads "ClientApproved".
        var user = await SeedUserAsync(UserRole.USER);
        await SeedTemplateAsync("lead.assigned");
        SeedTranslation("notification.lead.assigned.title", "vi", "Hồ sơ {{title}}: {{status}}");
        SeedTranslation("designProjects.reviews.status.ClientApproved", "vi", "Khách duyệt");
        await _db.SaveChangesAsync();

        var result = await _sut.NotifyFromTemplateAsync(user.Id, "lead.assigned", new Dictionary<string, string>
        {
            ["title"] = "Phương án mặt tiền",
            ["status"] = NotificationService.Label("designProjects.reviews.status.ClientApproved"),
        });
        var unknown = await _sut.NotifyFromTemplateAsync(user.Id, "lead.assigned", new Dictionary<string, string>
        {
            ["title"] = "Phương án mặt tiền",
            ["status"] = NotificationService.Label("designProjects.reviews.status.Missing"),
        });

        Assert.Equal("Hồ sơ Phương án mặt tiền: Khách duyệt", result!.Title);
        // A missing label falls back to the key's last segment rather than the marker.
        Assert.Equal("Hồ sơ Phương án mặt tiền: Missing", unknown!.Title);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_InApp_RendersTitle_AndPersistsRow()
    {
        var user = await SeedUserAsync(UserRole.USER);
        await SeedTemplateAsync("lead.assigned");
        SeedTranslation("notification.lead.assigned.title", "vi", "Bạn có Lead mới: {{leadName}}");
        SeedTranslation("notification.lead.assigned.body", "vi", "Lead {{leadName}} từ {{leadSource}}.");
        await _db.SaveChangesAsync();

        var data = new Dictionary<string, string>
        {
            ["leadName"] = "Acme JSC",
            ["leadSource"] = "Sự kiện",
        };
        var result = await _sut.NotifyFromTemplateAsync(user.Id, "lead.assigned", data,
            refEntityType: "Lead", refEntityId: 42);

        Assert.NotNull(result);
        Assert.Equal("Bạn có Lead mới: Acme JSC", result!.Title);
        Assert.Equal("Lead Acme JSC từ Sự kiện.", result.Body);

        var row = _db.Notifications.Single();
        Assert.Equal(user.Id, row.UserId);
        Assert.Equal("lead.assigned", row.TemplateCode);
        Assert.Equal("Lead", row.RefEntityType);
        Assert.Equal(42, row.RefEntityId);
        Assert.Equal("crm.leads", row.Module);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_UsesRequestedLanguage()
    {
        var user = await SeedUserAsync(UserRole.USER);
        await SeedTemplateAsync("lead.assigned");
        SeedTranslation("notification.lead.assigned.title", "vi", "VI title");
        SeedTranslation("notification.lead.assigned.title", "en", "EN title");
        SeedTranslation("notification.lead.assigned.body", "vi", "VI body");
        SeedTranslation("notification.lead.assigned.body", "en", "EN body");
        await _db.SaveChangesAsync();

        var enResult = await _sut.NotifyFromTemplateAsync(user.Id, "lead.assigned", languageCode: "en");
        var viResult = await _sut.NotifyFromTemplateAsync(user.Id, "lead.assigned", languageCode: "vi");

        Assert.Equal("EN title", enResult!.Title);
        Assert.Equal("VI title", viResult!.Title);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_FallsBackToKey_WhenTranslationMissing()
    {
        var user = await SeedUserAsync(UserRole.USER);
        await SeedTemplateAsync("lead.assigned");
        // No translation seeded — should surface the raw key so the miss is visible.
        var result = await _sut.NotifyFromTemplateAsync(user.Id, "lead.assigned");

        Assert.Equal("notification.lead.assigned.title", result!.Title);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_LeavesUnknownPlaceholderInPlace()
    {
        var user = await SeedUserAsync(UserRole.USER);
        await SeedTemplateAsync("lead.assigned");
        SeedTranslation("notification.lead.assigned.title", "vi", "Hi {{missing}}");
        await _db.SaveChangesAsync();

        var result = await _sut.NotifyFromTemplateAsync(user.Id, "lead.assigned",
            new Dictionary<string, string> { ["other"] = "x" });

        Assert.Equal("Hi {{missing}}", result!.Title);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_TextLongerThanTheColumns_IsShortened()
    {
        var user = await SeedUserAsync(UserRole.USER);
        await SeedTemplateAsync("lead.assigned");
        SeedTranslation("notification.lead.assigned.title", "vi", "{{reason}}");
        SeedTranslation("notification.lead.assigned.body", "vi", "Lý do: {{reason}}");
        await _db.SaveChangesAsync();

        await _sut.NotifyFromTemplateAsync(user.Id, "lead.assigned",
            new Dictionary<string, string> { ["reason"] = new string('a', 2000) });

        var row = _db.Notifications.Single();
        Assert.Equal(200, row.Title.Length);
        Assert.Equal(1000, row.Body!.Length);
        Assert.EndsWith("…", row.Body);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_EmailChannel_DoesNotCreateInAppRow_ButSendsEmail()
    {
        var email = new CapturingEmailService();
        var sut = NotificationServiceTestFactory.Create(_db, email);

        var user = await SeedUserAsync(UserRole.USER, email: "sales@nihome.test");
        await SeedTemplateAsync("permit.expiring-soon", channel: NotificationChannel.Email);
        SeedTranslation("notification.permit.expiring-soon.title", "vi", "Permit expiring");
        SeedTranslation("notification.permit.expiring-soon.body", "vi", "Body");
        await _db.SaveChangesAsync();
        var result = await sut.NotifyFromTemplateAsync(user.Id, "permit.expiring-soon");

        Assert.Null(result); // no in-app row for Email-only
        Assert.Empty(_db.Notifications);
        Assert.Single(email.Sent);
        Assert.Equal("sales@nihome.test", email.Sent[0].To);
        Assert.Equal("Permit expiring", email.Sent[0].Subject);
        Assert.Contains("max-width:600px", email.Sent[0].Body);
        Assert.Contains("Permit expiring", email.Sent[0].Body);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_BothChannel_CreatesRowAndSendsEmail()
    {
        var email = new CapturingEmailService();
        var sut = NotificationServiceTestFactory.Create(_db, email);

        var user = await SeedUserAsync(UserRole.USER, email: "sales@nihome.test");
        await SeedTemplateAsync("quote.submitted-for-approval", channel: NotificationChannel.Both);
        SeedTranslation("notification.quote.submitted-for-approval.title", "vi", "Cần duyệt");
        SeedTranslation("notification.quote.submitted-for-approval.body", "vi", "Chi tiết");
        await _db.SaveChangesAsync();

        var result = await sut.NotifyFromTemplateAsync(user.Id, "quote.submitted-for-approval");

        Assert.NotNull(result);
        Assert.Single(_db.Notifications);
        Assert.Single(email.Sent);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_ApprovalEmailCode_NeverSendsEmailHere()
    {
        var email = new CapturingEmailService();
        var sut = NotificationServiceTestFactory.Create(_db, email);
        var user = await SeedUserAsync(UserRole.USER, email: "legal@nihome.test");
        await SeedTemplateAsync("contract.review-requested", channel: NotificationChannel.Both);
        SeedTranslation("notification.contract.review-requested.title", "vi", "Cần xem xét");
        SeedTranslation("notification.contract.review-requested.body", "vi", "Chi tiết");
        await _db.SaveChangesAsync();

        await sut.NotifyFromTemplateAsync(user.Id, "contract.review-requested");

        Assert.Single(_db.Notifications);
        Assert.Empty(email.Sent);
    }

    // -------- security: outbound email must be HTML-safe (Copilot review NIH-381) --------

    [Fact]
    public async Task NotifyFromTemplateAsync_EmailChannel_HtmlEncodesPlaceholderValues()
    {
        var email = new CapturingEmailService();
        var sut = NotificationServiceTestFactory.Create(_db, email);

        var user = await SeedUserAsync(UserRole.USER, email: "sales@nihome.test");
        await SeedTemplateAsync("contract.activated", channel: NotificationChannel.Email);
        SeedTranslation("notification.contract.activated.title", "vi", "Rejected");
        SeedTranslation("notification.contract.activated.body", "vi", "Reason: {{reason}}");
        await _db.SaveChangesAsync();

        var data = new Dictionary<string, string>
        {
            ["reason"] = "<script>alert('xss')</script>",
        };
        await sut.NotifyFromTemplateAsync(user.Id, "contract.activated", data);

        Assert.Single(email.Sent);
        var body = email.Sent[0].Body;
        // The angle brackets must be encoded so no browser or webmail renders
        // the injected script.
        Assert.DoesNotContain("<script>", body);
        Assert.DoesNotContain("</script>", body);
        Assert.Contains("&lt;script&gt;", body);
        Assert.Contains("&#39;xss&#39;", body);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_EmailChannel_KeepsAdminAuthoredTemplateMarkup()
    {
        // The template itself lives in the translation table (edited by admins)
        // and is trusted — only untrusted placeholder VALUES get encoded.
        var email = new CapturingEmailService();
        var sut = NotificationServiceTestFactory.Create(_db, email);

        var user = await SeedUserAsync(UserRole.USER, email: "sales@nihome.test");
        await SeedTemplateAsync("contract.activated", channel: NotificationChannel.Email);
        SeedTranslation("notification.contract.activated.title", "vi", "Approved");
        SeedTranslation("notification.contract.activated.body", "vi", "<b>{{amount}}</b> approved");
        await _db.SaveChangesAsync();

        await sut.NotifyFromTemplateAsync(user.Id, "contract.activated",
            new Dictionary<string, string> { ["amount"] = "1,500,000₫" });

        var body = email.Sent[0].Body;
        // Admin markup preserved…
        Assert.Contains("<b>", body);
        Assert.Contains("</b>", body);
        // …placeholder value substituted as-is (no encoding needed for this
        // benign string but the encoder must not corrupt it either).
        Assert.Contains("1,500,000₫", body);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_EmailChannel_ConvertsNewlinesToBr()
    {
        var email = new CapturingEmailService();
        var sut = NotificationServiceTestFactory.Create(_db, email);

        var user = await SeedUserAsync(UserRole.USER, email: "sales@nihome.test");
        await SeedTemplateAsync("contract.activated", channel: NotificationChannel.Email);
        SeedTranslation("notification.contract.activated.title", "vi", "Contract activated");
        SeedTranslation("notification.contract.activated.body", "vi", "Line 1\nLine 2\nLine 3");
        await _db.SaveChangesAsync();

        await sut.NotifyFromTemplateAsync(user.Id, "contract.activated");

        var body = email.Sent[0].Body;
        Assert.Contains("Line 1<br/>Line 2<br/>Line 3", body);
        Assert.Contains("max-width:600px", body);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_InAppBody_StaysPlainTextRegardlessOfEmailEncoding()
    {
        // The in-app row must keep the plain-text body so the bell drawer
        // (which does not render HTML) shows the original characters.
        var user = await SeedUserAsync(UserRole.USER);
        await SeedTemplateAsync("contract.activated", channel: NotificationChannel.Both);
        SeedTranslation("notification.contract.activated.title", "vi", "R");
        SeedTranslation("notification.contract.activated.body", "vi", "Reason: {{reason}}");
        await _db.SaveChangesAsync();

        var email = new CapturingEmailService();
        var sut = NotificationServiceTestFactory.Create(_db, email);

        var response = await sut.NotifyFromTemplateAsync(user.Id, "contract.activated",
            new Dictionary<string, string> { ["reason"] = "<b>&</b>" });

        Assert.NotNull(response);
        Assert.Equal("Reason: <b>&</b>", response!.Body);
        // Email body IS encoded.
        Assert.Contains("&lt;b&gt;", email.Sent[0].Body);
        Assert.Contains("&amp;", email.Sent[0].Body);
    }

    // -------- schema alignment: template.Module (80) vs Notification.Module (80) --------

    [Fact]
    public async Task NotifyFromTemplateAsync_LongTemplateModule_PersistsWithoutError()
    {
        var user = await SeedUserAsync(UserRole.USER);
        // Exactly 80 characters — the entity + schema limit for both tables.
        var longModule = new string('m', 80);
        _db.NotificationTemplates.Add(new NotificationTemplate
        {
            Code = "long.module.test",
            Module = longModule,
            TitleKey = "notification.long.module.test.title",
            BodyKey = "notification.long.module.test.body",
            Channel = NotificationChannel.InApp,
            IsActive = true,
        });
        SeedTranslation("notification.long.module.test.title", "vi", "T");
        await _db.SaveChangesAsync();

        var response = await _sut.NotifyFromTemplateAsync(user.Id, "long.module.test");

        Assert.NotNull(response);
        var row = _db.Notifications.Single();
        Assert.Equal(80, row.Module.Length);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_ModuleLongerThan80_IsTruncatedNotRejected()
    {
        // Even if a future template pushes past the 80-char limit, the service
        // truncates defensively so callers never crash on SaveChanges.
        var user = await SeedUserAsync(UserRole.USER);
        var tooLong = new string('x', 120);
        _db.NotificationTemplates.Add(new NotificationTemplate
        {
            Code = "too.long.module",
            Module = tooLong,
            TitleKey = "notification.too.long.module.title",
            BodyKey = "notification.too.long.module.body",
            Channel = NotificationChannel.InApp,
            IsActive = true,
        });
        SeedTranslation("notification.too.long.module.title", "vi", "T");
        await _db.SaveChangesAsync();

        var response = await _sut.NotifyFromTemplateAsync(user.Id, "too.long.module");

        Assert.NotNull(response);
        var row = _db.Notifications.Single();
        Assert.Equal(80, row.Module.Length);
        Assert.True(row.Module.All(c => c == 'x'));
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_EmailFailure_DoesNotRollBackInAppRow()
    {
        var email = new CapturingEmailService { ThrowOnSend = true };
        var sut = NotificationServiceTestFactory.Create(_db, email);

        var user = await SeedUserAsync(UserRole.USER, email: "sales@nihome.test");
        await SeedTemplateAsync("quote.submitted-for-approval", channel: NotificationChannel.Both);
        SeedTranslation("notification.quote.submitted-for-approval.title", "vi", "T");
        SeedTranslation("notification.quote.submitted-for-approval.body", "vi", "B");
        await _db.SaveChangesAsync();

        var result = await sut.NotifyFromTemplateAsync(user.Id, "quote.submitted-for-approval");

        // In-app row must still be persisted so the user sees the notification
        // even if SMTP is down.
        Assert.NotNull(result);
        Assert.Single(_db.Notifications);
        Assert.Empty(email.Sent);
    }

    [Fact]
    public async Task NotifyFromTemplateAsync_EmailChannel_SkipsUserWithoutEmail()
    {
        var email = new CapturingEmailService();
        var sut = NotificationServiceTestFactory.Create(_db, email);

        var user = await SeedUserAsync(UserRole.USER, email: "");
        await SeedTemplateAsync("permit.expiring-soon", channel: NotificationChannel.Email);
        SeedTranslation("notification.permit.expiring-soon.title", "vi", "T");
        await _db.SaveChangesAsync();

        var result = await sut.NotifyFromTemplateAsync(user.Id, "permit.expiring-soon");

        Assert.Null(result);
        Assert.Empty(email.Sent);
    }

    [Fact]
    public async Task NotifyManyFromTemplateAsync_CountsOnlyInAppRows()
    {
        var u1 = await SeedUserAsync(UserRole.USER);
        var u2 = await SeedUserAsync(UserRole.USER);
        await SeedTemplateAsync("quote.approved", channel: NotificationChannel.InApp);
        SeedTranslation("notification.quote.approved.title", "vi", "R");
        SeedTranslation("notification.quote.approved.body", "vi", "B");
        await _db.SaveChangesAsync();

        var count = await _sut.NotifyManyFromTemplateAsync(new[] { u1.Id, u2.Id }, "quote.approved");

        Assert.Equal(2, count);
        Assert.Equal(2, _db.Notifications.Count());
    }

    [Fact]
    public async Task UpdateTemplateAsync_UpdatesChannelAndActiveFlag()
    {
        var template = await SeedTemplateAsync("quote.approved", channel: NotificationChannel.InApp);

        var updated = await _sut.UpdateTemplateAsync("quote.approved", NotificationChannel.Both, isActive: false);

        Assert.NotNull(updated);
        Assert.Equal(NotificationChannel.Both, updated!.Channel);
        Assert.False(updated.IsActive);
        Assert.NotNull(updated.UpdatedAt);
    }

    [Fact]
    public async Task UpdateTemplateAsync_ReturnsNull_ForUnknownCode()
    {
        var result = await _sut.UpdateTemplateAsync("nope", NotificationChannel.Both, true);
        Assert.Null(result);
    }

    private async Task<ApplicationUser> SeedUserAsync(UserRole role, bool isActive = true, string? email = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var user = new ApplicationUser
        {
            PhoneNumber = suffix,
            PasswordHash = "hash",
            Role = role,
            IsActive = isActive,
            Email = email ?? $"user-{suffix}@nihome.test",
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user;
    }

    private async Task<NotificationTemplate> SeedTemplateAsync(
        string code,
        NotificationChannel channel = NotificationChannel.InApp,
        bool isActive = true)
    {
        var module = code.Split('.', 2)[0] switch
        {
            "lead" => "crm.leads",
            "quote" => "crm.quotes",
            "contract" => "crm.contracts",
            "design" => "design.revisions",
            "permit" => "permit.checklists",
            _ => "system",
        };
        var t = new NotificationTemplate
        {
            Code = code,
            Module = module,
            TitleKey = $"notification.{code}.title",
            BodyKey = $"notification.{code}.body",
            Channel = channel,
            IsActive = isActive,
        };
        _db.NotificationTemplates.Add(t);
        await _db.SaveChangesAsync();
        return t;
    }

    private void SeedTranslation(string key, string lang, string value)
    {
        _db.Translations.Add(new Translation
        {
            Key = key,
            LanguageCode = lang,
            Value = value,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
    }

    private async Task SeedNotificationAsync(int userId, string title, DateTime createdAt)
    {
        _db.Notifications.Add(new Notification
        {
            UserId = userId,
            Module = "System",
            Title = title,
            CreatedAt = createdAt,
        });

        await _db.SaveChangesAsync();
    }
}
