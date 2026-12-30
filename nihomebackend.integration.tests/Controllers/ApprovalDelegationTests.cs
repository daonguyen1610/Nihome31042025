using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Data;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// Ủy quyền duyệt (Bộ quy trình NICON, "Ủy quyền khi vắng mặt"; N-06): a PM who is away lets another PM
/// decide for them in a date range, under the PM's own limit A, and the history says "duyệt thay".
/// The seeded test data has one PM, so each test adds the two PMs it needs; Cung ứng sends the requests.
/// </summary>
public sealed class ApprovalDelegationTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Url = "/api/approval-delegations";
    private const decimal UnitPrice = 1_000_000m;

    [Fact]
    public async Task DelegateDecidesARequestWithinLimitA_ForTheAwayPm_AndTheHistoryShowsDuyetThay()
    {
        try
        {
            await LoginAsRoleAsync("ADMIN");
            (await Client.PutAsJsonAsync("/api/site-settings/procurement-limit", new { limit = 100_000_000m }))
                .StatusCode.Should().Be(HttpStatusCode.OK);
            var away = await NewPmAsync("Ngô Văn Hải");
            var standIn = await NewPmAsync("Trương Đức Minh");
            var fixture = await SeedProjectAsync(away.Id);
            var today = await TodayAsync();

            await LoginAsync(away);
            using (var created = await Client.PostAsJsonAsync(Url, new
            {
                delegateUserId = standIn.Id,
                startDate = today,
                endDate = today.AddDays(2),
                sources = new[] { PendingApprovalSources.MaterialRequest },
                reason = "Nghỉ phép năm",
            }))
            {
                created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
                var body = await ReadJsonAsync(created);
                body.GetProperty("status").GetString().Should().Be("Active");
            }
            (await NotificationsAsync(standIn.Id, ApprovalDelegationService.CreatedTemplate)).Should().Be(1);

            var within = await SendRequestAsync(fixture, 50m);
            var above = await SendRequestAsync(fixture, 150m);

            await LoginAsync(standIn);
            var pending = (await ReadJsonAsync(await Client.GetAsync("/api/my-work/approvals")))
                .GetProperty("items").EnumerateArray()
                .Where(item => item.GetProperty("source").GetString() == PendingApprovalSources.MaterialRequest)
                .ToList();
            pending.Should().ContainSingle(item => item.GetProperty("id").GetInt32() == Id(within))
                .Which.GetProperty("onBehalfOfUserName").GetString().Should().Be(away.Name);
            pending.Should().NotContain(item => item.GetProperty("id").GetInt32() == Id(above),
                "a PM's delegate decides only within the PM's limit A");

            await DetailAsync(fixture, Id(within));
            var onBehalf = await ReadJsonAsync(await Client.GetAsync($"{Url}/on-behalf"));
            onBehalf.EnumerateArray().Should().ContainSingle(item => item.GetProperty("recordId").GetInt32() == Id(within))
                .Which.GetProperty("delegatorName").GetString().Should().Be(away.Name);
            using (var otherWrite = await PostAsync($"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests", new
            {
                responsibleSiteUserId = fixture.ProcurementUserId,
                assignedProcurementUserId = fixture.ProcurementUserId,
                requiredAt = DateTime.UtcNow.AddDays(30),
                lines = new[] { new { projectBoqLineId = fixture.BoqLineId, requestedQuantity = 1m } },
            }))
                otherWrite.StatusCode.Should().Be(HttpStatusCode.NotFound,
                    "the delegation opens the project for reading and deciding, not for other changes");

            using (var approved = await DecideAsync(fixture, within))
            {
                approved.StatusCode.Should().Be(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync());
                var body = await ReadJsonAsync(approved);
                body.GetProperty("status").GetString().Should().Be("Approved");
                body.GetProperty("approvedByUserId").GetInt32().Should().Be(away.Id, "the decision is the away PM's, made by the delegate");
            }
            var history = await ReadJsonAsync(await Client.GetAsync(
                $"{Url}/uses?source={PendingApprovalSources.MaterialRequest}&recordId={Id(within)}"));
            var use = history.EnumerateArray().Should().ContainSingle().Subject;
            use.GetProperty("delegateName").GetString().Should().Be(standIn.Name);
            use.GetProperty("delegatorName").GetString().Should().Be(away.Name);
            use.GetProperty("action").GetString().Should().Be(ApprovalDelegationActions.Approve);
            (await UsesAsync(Id(within))).Should().Be(1);

            using (var refused = await DecideAsync(fixture, above))
                refused.StatusCode.Should().Be(HttpStatusCode.NotFound,
                    "above limit A the request is not the away PM's to decide, so the delegate does not reach it");
            (await StatusAsync(Id(above))).Should().Be(MaterialRequestStatus.Submitted);
            (await UsesAsync(Id(above))).Should().Be(0, "a refused decision leaves no on-behalf record");

            var list = await ReadJsonAsync(await Client.GetAsync(Url));
            list.GetProperty("hasMore").GetBoolean().Should().BeFalse();
            var listed = list.GetProperty("items").EnumerateArray().Single().GetProperty("uses").EnumerateArray().Single();
            listed.GetProperty("recordCode").GetString().Should().NotBeNullOrEmpty("the page names the request by its code");
            listed.GetProperty("linkUrl").GetString().Should().EndWith($"/material-requests/{Id(within)}");

            // Once nothing of the project waits for the away PM, the delegate no longer opens it.
            (await Client.GetAsync($"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{Id(within)}"))
                .StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        finally
        {
            await LoginAsRoleAsync("ADMIN");
            await Client.PutAsJsonAsync("/api/site-settings/procurement-limit", new { limit = (decimal?)null });
        }
    }

    [Fact]
    public async Task DelegateIsRefused_BeforeTheStartDate_AndAfterTheDelegationIsRevoked()
    {
        var away = await NewPmAsync("Lê Quang Vinh");
        var standIn = await NewPmAsync("Phạm Thị Hồng");
        var fixture = await SeedProjectAsync(away.Id);
        var today = await TodayAsync();
        var request = await SendRequestAsync(fixture, 10m);

        await LoginAsync(away);
        var upcoming = await CreateAsync(standIn.Id, today.AddDays(1), today.AddDays(3));
        upcoming.GetProperty("status").GetString().Should().Be("Upcoming");

        await LoginAsync(standIn);
        (await PendingIdsAsync()).Should().NotContain(Id(request), "the delegation has not started yet");
        using (var early = await DecideAsync(fixture, request))
            early.StatusCode.Should().Be(HttpStatusCode.NotFound, "without a running delegation the project is not the delegate's");

        await LoginAsync(away);
        (await Client.PostAsync($"{Url}/{Id(upcoming)}/revoke", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var running = await CreateAsync(standIn.Id, today, today);
        (await Client.PostAsync($"{Url}/{Id(running)}/revoke", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await NotificationsAsync(standIn.Id, ApprovalDelegationService.RevokedTemplate)).Should().Be(2);

        await LoginAsync(standIn);
        (await PendingIdsAsync()).Should().NotContain(Id(request), "a revoked delegation ends at once");
        using (var late = await DecideAsync(fixture, request))
            late.StatusCode.Should().Be(HttpStatusCode.NotFound, "a revoked delegation ends at once");
        (await StatusAsync(Id(request))).Should().Be(MaterialRequestStatus.Submitted);
        (await UsesAsync(Id(request))).Should().Be(0);
    }

    [Fact]
    public async Task CreatingADelegation_RefusesEachBrokenRuleWithItsCode()
    {
        var away = await NewPmAsync("Đỗ Minh Tuấn");
        var standIn = await NewPmAsync("Vũ Thị Lan");
        var third = await NewPmAsync("Hoàng Văn Nam");
        var bgd = await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, "BGD"));
        var today = await TodayAsync();

        await LoginAsync(away);
        await RefusedAsync(new { delegateUserId = away.Id, startDate = today, endDate = today, reason = "Nghỉ phép" }, "DELEGATION_DELEGATE_INVALID");
        await RefusedAsync(new { delegateUserId = bgd, startDate = today, endDate = today, reason = "Nghỉ phép" }, "DELEGATION_PERMISSION_MISMATCH");
        await RefusedAsync(new { delegateUserId = standIn.Id, startDate = today.AddDays(-1), endDate = today, reason = "Nghỉ phép" }, "DELEGATION_START_IN_PAST");
        await RefusedAsync(new { delegateUserId = standIn.Id, startDate = today.AddDays(2), endDate = today.AddDays(1), reason = "Nghỉ phép" }, "DELEGATION_END_BEFORE_START");
        await RefusedAsync(new { delegateUserId = standIn.Id, startDate = today, endDate = today, sources = new[] { PendingApprovalSources.DesignReview }, reason = "Nghỉ phép" }, "DELEGATION_SCOPE_INVALID");
        await RefusedAsync(new { delegateUserId = standIn.Id, startDate = today, endDate = today, reason = "  " }, "DELEGATION_REASON_REQUIRED");
        await RefusedAsync(new { delegatorUserId = third.Id, delegateUserId = standIn.Id, startDate = today, endDate = today, reason = "Nghỉ phép" },
            "DELEGATION_NOT_ALLOWED", HttpStatusCode.Forbidden);

        var first = await CreateAsync(standIn.Id, today, today.AddDays(3), [PendingApprovalSources.MaterialRequest]);
        await RefusedAsync(new { delegateUserId = third.Id, startDate = today.AddDays(1), endDate = today.AddDays(2), reason = "Công tác" }, "DELEGATION_OVERLAP");
        // Another kind of approval in the same days does not overlap.
        await CreateAsync(third.Id, today.AddDays(1), today.AddDays(2), [PendingApprovalSources.VariationOrder]);

        await LoginAsync(standIn);
        await RefusedAsync(new { delegateUserId = third.Id, startDate = today, endDate = today, reason = "Ốm" }, "DELEGATION_REDELEGATION");
        // The delegate hands on only what they do not decide for someone else: another kind of approval is theirs to delegate.
        await CreateAsync(third.Id, today, today, [PendingApprovalSources.VariationOrder]);
        (await Client.PostAsync($"{Url}/{Id(first)}/revoke", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden,
            "only the delegator or an administrator revokes");

        await LoginAsRoleAsync("ADMIN");
        using (var onBehalf = await Client.PostAsJsonAsync(Url, new
        {
            delegatorUserId = third.Id,
            delegateUserId = away.Id,
            startDate = today.AddDays(10),
            endDate = today.AddDays(11),
            reason = "Nghỉ phép do quản trị nhập",
        }))
        {
            onBehalf.StatusCode.Should().Be(HttpStatusCode.OK, await onBehalf.Content.ReadAsStringAsync());
            (await ReadJsonAsync(onBehalf)).GetProperty("delegatorName").GetString().Should().Be(third.Name);
        }
        (await Client.PostAsync($"{Url}/{Id(first)}/revoke", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        using var again = await Client.PostAsync($"{Url}/{Id(first)}/revoke", null);
        again.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await again.Content.ReadAsStringAsync()).Should().Contain("DELEGATION_NOT_REVOCABLE");

        await WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == third.Id);
            user.IsActive = false;
            await db.SaveChangesAsync();
        });
        await RefusedAsync(new { delegatorUserId = third.Id, delegateUserId = away.Id, startDate = today.AddDays(20), endDate = today.AddDays(20), reason = "Nghỉ" },
            "DELEGATION_DELEGATOR_INVALID");
    }

    [Fact]
    public async Task OnlyAnAdministrator_ListsOrCreatesForOthers_AndAPmSeesOnlyTheirOwn()
    {
        var away = await NewPmAsync("Đinh Quốc Bảo");
        var standIn = await NewPmAsync("Lại Thu Hà");
        var outsider = await NewPmAsync("Kiều Văn Sơn");
        var today = await TodayAsync();

        await LoginAsync(away);
        var created = await CreateAsync(standIn.Id, today.AddDays(1), today.AddDays(1));
        (await Client.GetAsync($"{Url}/delegators")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync(outsider);
        var list = await ReadJsonAsync(await Client.GetAsync(Url));
        list.GetProperty("canManageAll").GetBoolean().Should().BeFalse();
        list.GetProperty("items").EnumerateArray().Should().NotContain(item => item.GetProperty("id").GetInt32() == Id(created));
        (await Client.PostAsync($"{Url}/{Id(created)}/revoke", null)).StatusCode.Should().Be(HttpStatusCode.NotFound,
            "a person outside the delegation does not learn it exists");

        await LoginAsRoleAsync("ADMIN");
        var all = await ReadJsonAsync(await Client.GetAsync(Url));
        all.GetProperty("canManageAll").GetBoolean().Should().BeTrue();
        all.GetProperty("items").EnumerateArray().Should().Contain(item => item.GetProperty("id").GetInt32() == Id(created));
        (await Client.GetAsync($"{Url}/delegators")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CandidatesAndDelegators_NameTheRoleOfEachPerson()
    {
        var away = await NewPmAsync("Phan Quốc Hùng");
        var standIn = await NewPmAsync("Lê Thu Trang");

        await LoginAsync(away);
        var candidates = await ReadJsonAsync(await Client.GetAsync($"{Url}/candidates"));
        candidates.EnumerateArray().Single(item => item.GetProperty("id").GetInt32() == standIn.Id)
            .GetProperty("roleName").GetString().Should().NotBeNullOrWhiteSpace();

        await LoginAsRoleAsync("ADMIN");
        var delegators = await ReadJsonAsync(await Client.GetAsync($"{Url}/delegators"));
        delegators.EnumerateArray().Should().NotBeEmpty()
            .And.OnlyContain(item => !string.IsNullOrWhiteSpace(item.GetProperty("roleName").GetString()));
        delegators.EnumerateArray().Should().Contain(item => item.GetProperty("canHandleComplaints").GetBoolean())
            .And.Contain(item => !item.GetProperty("canHandleComplaints").GetBoolean());
    }

    [Fact]
    public async Task TheDelegateWhoSentTheRequest_CannotDecideIt_ForTheAwayPm()
    {
        var away = await NewPmAsync("Tạ Minh Khoa");
        var standIn = await NewPmAsync("Ông Thị Mai");
        var fixture = await SeedProjectAsync(away.Id);
        var today = await TodayAsync();
        var request = await SendRequestAsync(fixture, 10m);
        await WithDbAsync(async db =>
        {
            (await db.MaterialRequests.SingleAsync(item => item.Id == Id(request))).SiteRequesterUserId = standIn.Id;
            await db.SaveChangesAsync();
        });

        await LoginAsync(away);
        await CreateAsync(standIn.Id, today, today);

        await LoginAsync(standIn);
        (await PendingIdsAsync()).Should().NotContain(Id(request), "nobody decides a request they made, also not for someone else");
        using (var refused = await DecideAsync(fixture, request))
            refused.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(Id(request))).Should().Be(MaterialRequestStatus.Submitted);
    }

    [Fact]
    public async Task TheDelegateWhoSentTheCmSchedule_CannotDecideIt_ForTheAwayPm()
    {
        var away = await NewPmAsync("Đỗ Văn Lâm");
        var standIn = await NewPmAsync("Phạm Thu Hà");
        var fixture = await SeedProjectAsync(away.Id);
        var today = await TodayAsync();
        var (sentByStandIn, sentByOther) = await WithDbAsync(async db =>
        {
            CmScheduleBaseline Pending(int version, int sender) => new()
            {
                OperationalProjectId = fixture.ProjectId,
                Status = "PendingApproval",
                Version = version,
                SiteManagerUserId = fixture.SiteCommanderId,
                ApproverUserId = away.Id,
                CreatedByUserId = fixture.BgdId,
                SubmittedByUserId = sender,
            };
            var own = Pending(2, standIn.Id);
            var other = Pending(3, fixture.BgdId);
            db.CmScheduleBaselines.AddRange(own, other);
            await db.SaveChangesAsync();
            return ((own.Id, RowVersion: CrmConcurrency.Encode(own.RowVersion)),
                (other.Id, RowVersion: CrmConcurrency.Encode(other.RowVersion)));
        });

        await LoginAsync(away);
        await CreateAsync(standIn.Id, today, today);

        await LoginAsync(standIn);
        var waiting = (await ReadJsonAsync(await Client.GetAsync("/api/my-work/approvals"))).GetProperty("items")
            .EnumerateArray()
            .Where(item => item.GetProperty("source").GetString() == PendingApprovalSources.CmSchedule)
            .Select(Id)
            .ToList();
        waiting.Should().Contain(sentByOther.Id).And.NotContain(sentByStandIn.Id, "the sender never reviews, also not for the PM");
        Task<HttpResponseMessage> RejectAsync((int Id, string RowVersion) baseline) => PostAsync(
            $"/api/operational-projects/{fixture.ProjectId}/construction/schedule/baselines/{baseline.Id}/decision",
            new { approve = false, note = "Thiếu mốc nghiệm thu móng", rowVersion = baseline.RowVersion });
        using var refused = await RejectAsync(sentByStandIn);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("CM_SCHEDULE_independentReview");
        using var accepted = await RejectAsync(sentByOther);
        accepted.StatusCode.Should().Be(HttpStatusCode.OK, await accepted.Content.ReadAsStringAsync());
    }

    private sealed record Person(int Id, string Name, string Phone);

    /// <summary>Another PM of the construction department, signing in with the seeded password.</summary>
    private async Task<Person> NewPmAsync(string name)
    {
        var departmentId = await WithDbAsync(async db => (await db.Roles.SingleAsync(item => item.Code == "PM")).RoleGroupId);
        return await NewUserAsync("PM", name, departmentId);
    }

    private Task<Person> NewUserAsync(string roleCode, string name, int? departmentRoleGroupId) => WithDbAsync(async db =>
    {
        var role = await db.Roles.SingleAsync(item => item.Code == roleCode);
        var phone = "09" + Random.Shared.Next(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var user = new ApplicationUser
        {
            PhoneNumber = phone,
            FullName = name,
            Email = $"pm.{Guid.NewGuid():N}@nihome.test",
            RoleEntityId = role.Id,
            DepartmentRoleGroupId = departmentRoleGroupId,
            IsActive = true,
        };
        user.PasswordHash = new PasswordService().Hash(user, TestDataSeeder.DefaultPassword);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return new Person(user.Id, name, phone);
    });

    private sealed record Fixture(int ProjectId, int ProcurementUserId, int BoqLineId, int SiteCommanderId, int PmId, int BgdId);

    private Task<Fixture> SeedProjectAsync(int pmUserId) => WithDbAsync(async db =>
    {
        // A blank limit A sends every request to BGĐ; a test that sets its own A keeps it.
        (await db.SiteSettings.SingleAsync()).ProcurementApprovalLimit ??= 1_000_000_000m;
        var procurement = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
        var project = new OperationalProject
        {
            Code = PendingApprovalFixture.Unique("PJ-UQ"),
            Name = "Nhà xưởng Bình Dương giai đoạn 2",
            Customer = await PendingApprovalFixture.CustomerAsync(db),
            ProjectManagerUserId = pmUserId,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        var commander = await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER");
        var bgd = await PendingApprovalFixture.UserIdAsync(db, "BGD");
        db.OperationalProjectMembers.AddRange(new[] { procurement, commander }.Select(id => new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = id,
            Position = "Project team",
            StartedAt = DateTime.UtcNow,
            CreatedByUserId = pmUserId,
            UpdatedByUserId = pmUserId,
        }));
        db.CmScheduleBaselines.Add(new CmScheduleBaseline
        {
            OperationalProjectId = project.Id,
            Status = "Published",
            Version = 1,
            SiteManagerUserId = commander,
        });
        WorkflowConfigSeeder.Seed(db);
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = project.Id,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = DateTime.UtcNow,
            PreparedByUserId = pmUserId,
            Lines = [new ProjectBoqLine
            {
                ItemCode = "STEEL",
                Description = "Thép kết cấu nhà xưởng",
                Unit = "tấn",
                ApprovedQuantity = 1_000m,
                BudgetUnitPrice = UnitPrice,
                Amount = 1_000m * UnitPrice,
            }],
        };
        db.ProjectBoqRevisions.Add(revision);
        await db.SaveChangesAsync();
        return new Fixture(project.Id, procurement, revision.Lines.Single().Id, commander, pmUserId, bgd);
    });

    private async Task<JsonElement> SendRequestAsync(Fixture fixture, decimal quantity)
    {
        await LoginAsRoleAsync("PROCUREMENT");
        var path = $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests";
        using var created = await PostAsync(path, new
        {
            responsibleSiteUserId = fixture.ProcurementUserId,
            assignedProcurementUserId = fixture.ProcurementUserId,
            requiredAt = DateTime.UtcNow.AddDays(30),
            lines = new[] { new { projectBoqLineId = fixture.BoqLineId, requestedQuantity = quantity } },
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var draft = await ReadJsonAsync(created);
        var limit = await WithDbAsync(db => SiteSettingsService.GetProcurementApprovalLimitAsync(db, CancellationToken.None));
        var approver = limit.HasValue && quantity * UnitPrice > limit.Value ? fixture.BgdId : fixture.PmId;
        var requestPath = $"{path}/{Id(draft)}";
        using var submitted = await PostAsync(requestPath + "/submit",
            new { rowVersion = Version(draft), approverUserIds = new[] { fixture.SiteCommanderId, approver } });
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        var pending = await ReadJsonAsync(submitted);
        await LoginAsRoleAsync("SITE_COMMANDER");
        using var checkedAtSite = await PostAsync(requestPath + "/site-check", new { approved = true, rowVersion = Version(pending) });
        checkedAtSite.StatusCode.Should().Be(HttpStatusCode.OK, await checkedAtSite.Content.ReadAsStringAsync());
        return await ReadJsonAsync(checkedAtSite);
    }

    private Task<HttpResponseMessage> DecideAsync(Fixture fixture, JsonElement request) => PostAsync(
        $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{Id(request)}/decision",
        new { approved = true, rowVersion = Version(request) });

    private async Task<JsonElement> DetailAsync(Fixture fixture, int id)
    {
        using var response = await Client.GetAsync($"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{id}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, "the delegate opens the away PM's project while the delegation runs");
        return await ReadJsonAsync(response);
    }

    private async Task<List<int>> PendingIdsAsync() =>
        (await ReadJsonAsync(await Client.GetAsync("/api/my-work/approvals"))).GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("source").GetString() == PendingApprovalSources.MaterialRequest)
            .Select(item => item.GetProperty("id").GetInt32()).ToList();

    private async Task<JsonElement> CreateAsync(int delegateUserId, DateOnly start, DateOnly end, string[]? sources = null)
    {
        using var response = await Client.PostAsJsonAsync(Url, new
        {
            delegateUserId,
            startDate = start,
            endDate = end,
            sources = sources ?? [],
            reason = "Nghỉ phép năm",
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await ReadJsonAsync(response);
    }

    private async Task RefusedAsync(object body, string code, HttpStatusCode status = HttpStatusCode.BadRequest)
    {
        using var response = await Client.PostAsJsonAsync(Url, body);
        response.StatusCode.Should().Be(status, code);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be(code);
    }

    private Task<DateOnly> TodayAsync() => WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));

    private Task<int> NotificationsAsync(int userId, string template) => WithDbAsync(db =>
        db.Notifications.AsNoTracking().CountAsync(item => item.UserId == userId && item.TemplateCode == template));

    private Task<int> UsesAsync(int requestId) => WithDbAsync(db => db.ApprovalDelegationUses.AsNoTracking()
        .CountAsync(item => item.Source == PendingApprovalSources.MaterialRequest && item.RecordId == requestId));

    private Task<MaterialRequestStatus> StatusAsync(int requestId) => WithDbAsync(db =>
        db.MaterialRequests.AsNoTracking().Where(item => item.Id == requestId).Select(item => item.Status).SingleAsync());

    private static int Id(JsonElement json) => json.GetProperty("id").GetInt32();
    private static string Version(JsonElement json) => json.GetProperty("rowVersion").GetString()!;

    private async Task<HttpResponseMessage> PostAsync(string url, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private async Task LoginAsRoleAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private async Task LoginAsync(Person person)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client,
            client => AuthTestHelper.LoginAsync(client, person.Phone, TestDataSeeder.DefaultPassword));
    }
}
