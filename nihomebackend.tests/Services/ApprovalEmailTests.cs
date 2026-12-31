using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class ApprovalEmailRecipientsTests
{
    private static ApprovalEmailPerson P(int id, string? email = "x@nicon.vn", bool active = true) =>
        new(id, $"User {id}", email, active);

    [Fact]
    public void Request_IsOneEmailToTheApprover_CopyingTheSubmitterAndEachDelegate()
    {
        var row = ApprovalEmailRecipients.ForRequest(P(1), P(9), [P(2), P(3)], new HashSet<int> { 9 });

        Assert.Equal(1, row.To.Id);
        Assert.Equal([9, 2, 3], row.Cc.Select(p => p.Id));
    }

    [Fact]
    public void Request_CopiesTheFlowCcOnce_AndNeverTheApproverTwice()
    {
        var row = ApprovalEmailRecipients.ForRequest(P(1), P(9), [], new HashSet<int> { 9 },
            [P(7), P(7), P(1), P(9)]);

        Assert.Equal([9, 7], row.Cc.Select(p => p.Id));
    }

    [Fact]
    public void Result_CopiesDecidersAndFlowCc_ButNotTheRecipient()
    {
        var row = ApprovalEmailRecipients.ForResult(P(9), [P(1), P(2)], [P(2), P(9), P(7, "")]);

        Assert.Equal(9, row.To.Id);
        Assert.Equal([1, 2], row.Cc.Select(p => p.Id));
        Assert.Equal([7], row.SkippedCc.Select(p => p.Id));
    }

    [Fact]
    public void Request_DoesNotCopyADelegateWhoAuthoredTheRecordOrIsInactive()
    {
        var row = ApprovalEmailRecipients.ForRequest(P(1), P(9), [P(9), P(3), P(4, active: false)],
            new HashSet<int> { 9, 3 });

        Assert.Equal([9], row.Cc.Select(p => p.Id));
    }

    [Fact]
    public void Request_DoesNotCopyADelegateWithoutAValidEmail()
    {
        var row = ApprovalEmailRecipients.ForRequest(P(1), P(9), [P(2, ""), P(3, "not-an-address")],
            new HashSet<int> { 9 });

        Assert.Equal([9], row.Cc.Select(p => p.Id));
        Assert.Empty(row.SkippedCc);
    }

    [Fact]
    public void Request_ListsASubmitterWithoutEmailAsSkippedCc()
    {
        var row = ApprovalEmailRecipients.ForRequest(P(1), P(9, ""), [], new HashSet<int>());

        Assert.Empty(row.Cc);
        Assert.Equal([9], row.SkippedCc.Select(p => p.Id));
    }

    [Fact]
    public void GroupRequest_IsOneEmailToTheFirstApprover_CopyingTheOthersTheDelegatesAndTheSubmitter()
    {
        var row = ApprovalEmailRecipients.ForGroupRequest(P(9), [P(1), P(2), P(1)], [P(5), P(6, active: false)],
            new HashSet<int> { 9 }, [P(7)]);

        Assert.Equal(1, row.To.Id);
        Assert.Equal([2, 5, 7, 9], row.Cc.Select(p => p.Id));
    }

    [Fact]
    public void GroupRequest_ListsAnApproverWithoutEmailAsSkippedCc()
    {
        var row = ApprovalEmailRecipients.ForGroupRequest(P(9), [P(1), P(2, "")], [], new HashSet<int> { 9 });

        Assert.Equal(1, row.To.Id);
        Assert.Equal([9], row.Cc.Select(p => p.Id));
        Assert.Equal([2], row.SkippedCc.Select(p => p.Id));
    }

    [Fact]
    public void GroupRequest_LeavesOutASubmitterWhoAlreadyGetsAnEmailForTheEvent()
    {
        var row = ApprovalEmailRecipients.ForGroupRequest(P(9), [P(1, ""), P(2), P(3)], [], new HashSet<int> { 9 },
            copySubmitter: false);

        Assert.Equal(2, row.To.Id);
        Assert.Equal([3], row.Cc.Select(p => p.Id));
        Assert.Equal([1], row.SkippedCc.Select(p => p.Id));
    }

    [Fact]
    public void Result_CopiesBothTheApproverAndTheDelegateWhoPressedTheButton()
    {
        var row = ApprovalEmailRecipients.ForResult(P(9), [P(1), P(2), P(2), P(9)]);

        Assert.Equal(9, row.To.Id);
        Assert.Equal([1, 2], row.Cc.Select(p => p.Id));
    }
}

public class ApprovalEmailTemplatesTests
{
    private static readonly ApprovalEmailDefinition Rejected = ApprovalEmailCatalog.Find("contract.review-rejected")!;
    private static readonly ApprovalEmailDefinition Requested = ApprovalEmailCatalog.Find("contract.review-requested")!;

    [Fact]
    public void Defaults_PassTheirOwnValidation()
    {
        foreach (var definition in ApprovalEmailCatalog.All)
        {
            ApprovalEmailTemplates.Validate(definition, definition.DefaultSubject, body: false);
            ApprovalEmailTemplates.Validate(definition, definition.DefaultBody, body: true);
            var rendered = ApprovalEmailTemplates.Render(new(definition.DefaultSubject, definition.DefaultBody), definition.Sample);
            Assert.DoesNotContain("{{", rendered.Subject);
            Assert.DoesNotContain("{{", rendered.Body);
        }
    }

    [Theory]
    [InlineData("NICON {{unknown}}")]
    [InlineData("Line one\nline two")]
    [InlineData("Lý do {{reason}}")]
    public void Subject_RejectsUnknownTokensLineBreaksAndTheReason(string subject) =>
        Assert.Throws<ArgumentException>(() => ApprovalEmailTemplates.Validate(Rejected, subject, body: false));

    [Theory]
    [InlineData("<p>No link {{contractNumber}}</p>")]
    [InlineData("<p><a href=\"{{link}}\">Open</a><script>x()</script></p>")]
    [InlineData("<p><a href=\"{{link}}\">Open</a> <a href=\"javascript:x()\">x</a></p>")]
    [InlineData("<p onclick='x()'><a href=\"{{link}}\">Open</a></p>")]
    [InlineData("<p><a href=\"{{link}}\">Open</a> {{reason}}</p>")]
    public void Body_NeedsTheLink_SafeHtml_AndOnlyTheCodesOwnTokens(string body) =>
        Assert.Throws<ArgumentException>(() => ApprovalEmailTemplates.Validate(Requested, body, body: true));

    [Fact]
    public void Render_EncodesBodyValues_KeepsSubjectPlain_AndCutsLongValues()
    {
        var values = new Dictionary<string, string> { ["reason"] = "<b>" + new string('a', 600) + "</b>" };

        var message = ApprovalEmailTemplates.Render(new("Lý do {{reason}}\n", "<p>{{reason}}</p>"), values);

        Assert.StartsWith("Lý do <b>", message.Subject);
        Assert.Equal(200, message.Subject.Length);
        // Every body is wrapped in the shared layout, so the text sits inside it.
        Assert.Contains("<p>&lt;b&gt;", message.Body);
        var cut = "<b>" + new string('a', ApprovalEmailTemplates.MaxValueLength - 3);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(cut), message.Body);
        Assert.DoesNotContain(new string('a', ApprovalEmailTemplates.MaxValueLength), message.Body);
    }

    [Fact]
    public void Render_KeepsTheScheduleSummaryUpToItsOwnCap()
    {
        // A schedule email lists every WBS line, far past the 500 characters other values get.
        var whole = new string('w', 1000);
        var tooLong = new string('w', ApprovalEmailTemplates.MaxSummaryLength + 10);

        var kept = ApprovalEmailTemplates.Render(new("s", "<p>{{changeSummary}}</p>"),
            new Dictionary<string, string> { ["changeSummary"] = whole });
        var cut = ApprovalEmailTemplates.Render(new("s", "<p>{{changeSummary}}</p>"),
            new Dictionary<string, string> { ["changeSummary"] = tooLong });

        Assert.Contains($"<p>{whole}</p>", kept.Body);
        Assert.Contains($"<p>{new string('w', ApprovalEmailTemplates.MaxSummaryLength)}</p>", cut.Body);
        Assert.DoesNotContain(new string('w', ApprovalEmailTemplates.MaxSummaryLength + 1), cut.Body);
    }
}

public class ApprovalEmailDeliveryTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IEmailService> _mail = new();
    private readonly ApprovalEmailService _sut;
    private int _user;

    public ApprovalEmailDeliveryTests()
    {
        _sut = new ApprovalEmailService(_db, _mail.Object, Mock.Of<INotificationService>(),
            NullLogger<ApprovalEmailService>.Instance);
        var role = new Role { Code = "SALE", Name = "Sales" };
        var user = new ApplicationUser { FullName = "An", Email = "an@nicon.vn", PhoneNumber = "0900000001", PasswordHash = "x", RoleEntity = role };
        _db.AddRange(role, user);
        _db.SaveChanges();
        _user = user.Id;
    }

    public void Dispose() => _db.Dispose();

    private ApprovalEmail Queue(string? email = "an@nicon.vn", DateTime? attempted = null, string status = ApprovalEmail.Pending)
    {
        var row = new ApprovalEmail
        {
            TemplateCode = "contract.review-requested",
            RefEntityType = "Contract",
            RefEntityId = 1,
            ToUserId = _user,
            ToEmail = email ?? "",
            Subject = "s",
            Body = "b",
            Status = status,
            AttemptedAt = attempted,
            NextAttemptAt = DateTime.UtcNow.AddSeconds(-1),
        };
        _db.ApprovalEmails.Add(row);
        _db.SaveChanges();
        return row;
    }

    [Fact]
    public async Task Due_Message_IsSentOnce()
    {
        var row = Queue();

        await _sut.SendDueAsync(CancellationToken.None);
        await _sut.SendDueAsync(CancellationToken.None);

        Assert.Equal((ApprovalEmail.Sent, 1), (row.Status, row.AttemptCount));
        _mail.Verify(m => m.SendEmailWithCcAsync("an@nicon.vn", It.IsAny<IReadOnlyCollection<string>>(), "s", "b", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Failure_RetriesWithBackoff_ThenNeedsAction_AndResendWorksOnce()
    {
        _mail.Setup(m => m.SendEmailWithCcAsync(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("smtp down"));
        var row = Queue();

        for (var attempt = 1; attempt < ApprovalEmailService.MaxAttempts; attempt++)
        {
            await _sut.SendDueAsync(CancellationToken.None);
            Assert.Equal((ApprovalEmail.Pending, attempt), (row.Status, row.AttemptCount));
            Assert.True(row.NextAttemptAt > DateTime.UtcNow.AddSeconds(30));
            row.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
            _db.SaveChanges();
        }
        await _sut.SendDueAsync(CancellationToken.None);

        Assert.Equal((ApprovalEmail.NeedsAction, ApprovalEmailService.ErrFailed), (row.Status, row.LastErrorCode));
        await _sut.ResendAsync(row.Id, CancellationToken.None);
        Assert.Equal((ApprovalEmail.Pending, 0), (row.Status, row.AttemptCount));
        var again = await Assert.ThrowsAsync<ApprovalEmailException>(() => _sut.ResendAsync(row.Id, CancellationToken.None));
        Assert.Equal("APPROVAL_EMAIL_NOT_RESENDABLE", again.Code);
    }

    [Theory]
    [InlineData("Quote")]
    [InlineData("Tender")]
    public async Task Resend_OfAnArchivedRecord_IsRefused(string entityType)
    {
        var quote = new Quote { Code = "BG-ARCHIVED", ArchivedAt = DateTime.UtcNow };
        var tender = new Tender { Code = "TD-ARCHIVED", ArchivedAt = DateTime.UtcNow };
        _db.AddRange(quote, tender);
        _db.SaveChanges();
        var row = Queue(status: ApprovalEmail.NeedsAction);
        (row.RefEntityType, row.RefEntityId) = (entityType, entityType == "Tender" ? tender.Id : quote.Id);
        _db.SaveChanges();

        var refused = await Assert.ThrowsAsync<RecordArchiveException>(
            () => _sut.ResendAsync(row.Id, CancellationToken.None));

        Assert.Equal(RecordArchiving.ArchivedCode, refused.Code);
        Assert.Equal(ApprovalEmail.NeedsAction, row.Status);
    }

    [Fact]
    public async Task ChangedAddress_InvalidAddress_AndStuckSending_AreNotSent()
    {
        var changed = Queue("old@nicon.vn");
        var invalid = Queue("not-an-address");
        var stuck = Queue(attempted: DateTime.UtcNow.AddMinutes(-11), status: ApprovalEmail.Sending);

        await _sut.SendDueAsync(CancellationToken.None);

        Assert.Equal((ApprovalEmail.NeedsAction, ApprovalEmailService.ErrChanged), (changed.Status, changed.LastErrorCode));
        Assert.Equal((ApprovalEmail.NeedsAction, ApprovalEmailService.ErrInvalid), (invalid.Status, invalid.LastErrorCode));
        Assert.Equal((ApprovalEmail.NeedsAction, ApprovalEmailService.ErrUnknown), (stuck.Status, stuck.LastErrorCode));
        _mail.Verify(m => m.SendEmailWithCcAsync(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CopiedPersonWhoIsLockedOrChangedAddress_IsDroppedFromTheCcAndListedAsSkipped()
    {
        var role = await _db.Roles.SingleAsync();
        ApplicationUser Person(string name, string email, bool active, string phone) =>
            new() { FullName = name, Email = email, PhoneNumber = phone, PasswordHash = "x", RoleEntity = role, IsActive = active };
        _db.AddRange(Person("Bình", "binh@nicon.vn", true, "0900000002"), Person("Chi", "chi@nicon.vn", false, "0900000003"));
        await _db.SaveChangesAsync();
        var row = Queue();
        row.CcEmailsJson = """["binh@nicon.vn","chi@nicon.vn","cu@nicon.vn"]""";
        await _db.SaveChangesAsync();

        await _sut.SendDueAsync(CancellationToken.None);

        Assert.Equal((ApprovalEmail.Sent, """["binh@nicon.vn"]"""), (row.Status, row.CcEmailsJson));
        Assert.Equal(["Chi", "cu@nicon.vn"], JsonSerializer.Deserialize<JsonElement[]>(row.SkippedCcJson)!
            .Select(person => person.GetProperty("name").GetString()).Order(StringComparer.Ordinal));
        _mail.Verify(m => m.SendEmailWithCcAsync("an@nicon.vn",
            It.Is<IReadOnlyCollection<string>>(cc => cc.Single() == "binh@nicon.vn"), "s", "b", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task LegacyMaterialRequest_OnlyEmailsApproversWithViewAndProjectAccess(bool onProject, bool canView)
    {
        Template(true, ProcurementEmails.RequestRequested);
        var approve = new Permission { Module = "proc.material-requests", Action = "approve" };
        var view = new Permission { Module = "proc.material-requests", Action = "view" };
        var board = new Permission { Module = "approval.material-requests", Action = "over-limit" };
        ApplicationUser Approver(string name, params Permission[] grants) => new()
        {
            Email = $"{name}@nicon.vn",
            RoleEntity = new Role
            {
                Code = name,
                Name = name,
                RolePermissions = grants.Select(p => new RolePermission { Permission = p }).ToList(),
            },
        };
        var eligible = Approver("eligible", approve, board, view);
        var outsider = canView ? Approver("outsider", approve, board, view) : Approver("outsider", approve, board);
        _db.AddRange(eligible, outsider);
        await _db.SaveChangesAsync();
        var project = new OperationalProject
        {
            ProjectManagerUserId = eligible.Id,
            CreatedByUserId = onProject ? outsider.Id : _user,
        };
        _db.Add(project);
        await _db.SaveChangesAsync();
        var emails = new ProcurementEmails(_db, _sut, new PermissionService(_db),
            TestHttpContext.ServedFrom("https://nicon.example.test"), NullLogger<ProcurementEmails>.Instance);

        await emails.EnqueueRequestRequestsAsync(new MaterialRequest
        {
            Id = 1,
            OperationalProjectId = project.Id,
            SiteRequesterUserId = _user,
            RequiresBoardApproval = true,
        }, default);

        var row = Assert.Single(_db.ApprovalEmails.Local);
        Assert.Equal(eligible.Id, row.ToUserId);
        Assert.DoesNotContain(outsider.Email, row.CcEmailsJson);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MaterialRequest_CopiesOnlyDelegatesWhoCanView(bool canView)
    {
        Template(true, ProcurementEmails.RequestRequested);
        var role = new Role { Code = "MR_DELEGATE", Name = "Delegate" };
        if (canView)
            role.RolePermissions.Add(new RolePermission { Permission = new Permission { Module = "proc.material-requests", Action = "view" } });
        var approver = new ApplicationUser { Email = "approver@nicon.vn", RoleEntity = role };
        var deputy = new ApplicationUser { Email = "delegate@nicon.vn", RoleEntity = role };
        _db.ApprovalDelegations.Add(new ApprovalDelegation
        {
            DelegatorUser = approver,
            DelegateUser = deputy,
            StartDate = DateOnly.MinValue,
            EndDate = DateOnly.MaxValue,
        });
        await _db.SaveChangesAsync();

        await _sut.EnqueueGroupRequestAsync(ProcurementEmails.RequestRequested, ProcurementEmails.RequestRefType,
            1, [approver.Id], _user, new HashSet<int> { _user },
            new() { ["senderName"] = "An", ["requestCode"] = "MR1", ["projectName"] = "Site" },
            "https://nicon.example.test/mr/1", default);

        var row = Assert.Single(_db.ApprovalEmails.Local);
        Assert.Equal(canView, JsonSerializer.Deserialize<string[]>(row.CcEmailsJson)!.Contains(deputy.Email));
    }

    [Fact]
    public async Task MissingProjectManager_NamesOnlyThePmInEveryLanguage()
    {
        var emails = new ProcurementEmails(_db, _sut, new PermissionService(_db),
            TestHttpContext.ServedFrom("https://nicon.example.test"), NullLogger<ProcurementEmails>.Instance);
        var error = await Assert.ThrowsAsync<ApprovalNoDeciderException>(() =>
            emails.EnsureRequestDecidersAsync(new MaterialRequest { SiteRequesterUserId = _user }, default));

        using var stream = typeof(AppDbContext).Assembly.GetManifestResourceStream(
            "nihomebackend.Data.Seeds.i18n.approval-email-queue.json")!;
        using var doc = JsonDocument.Parse(stream);
        var label = doc.RootElement.EnumerateArray().Single(item => item.GetProperty("key").GetString() == error.RoleLabelKey);
        Assert.Contains(label.GetProperty("vi").GetString()!, error.Message);
        foreach (var (language, board) in new[] { ("vi", "Ban Giám đốc"), ("en", "Board"), ("zh", "董事会"), ("ja", "取締役会") })
        {
            var text = label.GetProperty(language).GetString()!;
            Assert.Contains("PM", text);
            Assert.DoesNotContain(board, text);
        }
    }

    private void Template(bool enabled, string code = "contract.review-requested")
    {
        var definition = ApprovalEmailCatalog.Find(code)!;
        _db.ApprovalEmailTemplates.Add(new ApprovalEmailTemplate
        {
            Code = definition.Code,
            Enabled = enabled,
            SubjectVi = definition.DefaultSubject,
            BodyVi = definition.DefaultBody,
            RowVersion = [1],
        });
        _db.SaveChanges();
    }

    [Fact]
    public async Task Preview_IsTheRowThatIsQueued()
    {
        Template(enabled: true);
        var values = new Dictionary<string, string> { ["senderName"] = "Bình", ["contractNumber"] = "HD-01" };

        var preview = await _sut.PreviewRequestAsync("contract.review-requested", "Contract", 1, _user, _user,
            new HashSet<int>(), values, "https://nihome.example/admin/contracts/1", CancellationToken.None);
        await _sut.EnqueueRequestAsync("contract.review-requested", "Contract", 1, _user, _user,
            new HashSet<int>(), values, "https://nihome.example/admin/contracts/1", CancellationToken.None);
        await _db.SaveChangesAsync();

        var queued = Assert.Single(_db.ApprovalEmails);
        Assert.NotNull(preview);
        Assert.Equal((preview.ToEmail, preview.CcEmailsJson, preview.Subject, preview.Body),
            (queued.ToEmail, queued.CcEmailsJson, queued.Subject, queued.Body));
        Assert.Contains("HD-01", queued.Body);
    }

    [Fact]
    public async Task SwitchedOff_PreviewsNothing_AndQueuesNothing()
    {
        Template(enabled: false);

        var preview = await _sut.PreviewRequestAsync("contract.review-requested", "Contract", 1, _user, _user,
            new HashSet<int>(), [], "https://nihome.example/admin/contracts/1", CancellationToken.None);
        await _sut.EnqueueResultAsync("contract.review-requested", "Contract", 1, _user, [_user], [],
            "https://nihome.example/admin/contracts/1", CancellationToken.None);
        await _db.SaveChangesAsync();

        Assert.Null(preview);
        Assert.Empty(_db.ApprovalEmails);
    }

    [Fact]
    public async Task Cancelled_IsNeverSent_NorResent()
    {
        var row = Queue(status: ApprovalEmail.Cancelled);

        await _sut.SendDueAsync(CancellationToken.None);

        Assert.Equal(ApprovalEmail.Cancelled, row.Status);
        await Assert.ThrowsAsync<ApprovalEmailException>(() => _sut.ResendAsync(row.Id, CancellationToken.None));
        _mail.Verify(m => m.SendEmailWithCcAsync(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RevokedDelegation_StopsTheDelegateRow()
    {
        var row = Queue();
        row.DelegationId = 77;
        _db.SaveChanges();

        await _sut.SendDueAsync(CancellationToken.None);

        Assert.Equal((ApprovalEmail.NeedsAction, ApprovalEmailService.ErrChanged), (row.Status, row.LastErrorCode));
    }
}
