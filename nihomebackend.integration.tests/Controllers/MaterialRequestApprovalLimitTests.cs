using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;
using NihomeBackend.Data;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// Limit A of the NICON approval matrix (section 6): a material request up to it is approved by the
/// project's PM; above it, or while A is blank, by BGĐ. Admin sets the limit; Cung ứng raises and sends
/// the request.
/// </summary>
public sealed partial class MaterialRequestApprovalLimitTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string LimitUrl = "/api/site-settings/procurement-limit";
    private const decimal UnitPrice = 1_000_000m;
    // Above every request these tests raise, so the PM decides.
    private const decimal HighLimit = 1_000_000_000m;

    [Fact]
    public async Task WithLimitA_ThePmApprovesARequestWithinIt_AndOnlyBgdApprovesOneAboveIt()
    {
        try
        {
            (await AdminSetsLimitAsync(100_000_000m)).StatusCode.Should().Be(HttpStatusCode.OK);
            var fixture = await SeedProjectAsync();

            var within = await SendRequestAsync(fixture, 100m);
            within.GetProperty("requiresBoardApproval").GetBoolean().Should().BeFalse();
            within.GetProperty("approvalLimit").GetDecimal().Should().Be(100_000_000m);
            within.GetProperty("requestedAmount").GetDecimal().Should().Be(100_000_000m);
            within.GetProperty("unpricedLineCount").GetInt32().Should().Be(0);
            var (pm, bgd) = await WithDbAsync(async db =>
                (await PendingApprovalFixture.UserIdAsync(db, "PM"), await PendingApprovalFixture.UserIdAsync(db, "BGD")));
            (await NotifiedAsync(Id(within))).Should().Contain(pm).And.NotContain(bgd, "the PM decides a request within limit A");
            (await EmailedAsync(Id(within), ProcurementEmails.RequestRequested)).Should().Contain(pm).And.NotContain(bgd, "only the selected PM receives the within-limit request");
            using (var higherRole = await DecideAsync("BGD", fixture, within))
                higherRole.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await DecideAsync("PM", fixture, within)).StatusCode.Should().Be(HttpStatusCode.OK);

            var above = await SendRequestAsync(fixture, 150m);
            above.GetProperty("requiresBoardApproval").GetBoolean().Should().BeTrue();
            (await NotifiedAsync(Id(above))).Should().Contain(bgd).And.NotContain(pm, "BGĐ decides a request above limit A");
            (await EmailedAsync(Id(above), ProcurementEmails.RequestRequested)).Should().Contain(bgd).And.NotContain(pm);
            (await PmSeesAsync(Id(above))).Should().BeFalse("only BGĐ decides a request above limit A");
            (await DetailAsync("PM", fixture, Id(above))).GetProperty("canDecide").GetBoolean().Should().BeFalse();
            using (var refused = await DecideAsync("PM", fixture, above))
            {
                refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
                (await refused.Content.ReadAsStringAsync()).Should().Contain("RESOURCE_APPROVAL_WRONG_DECIDER");
            }
            (await DetailAsync("BGD", fixture, Id(above))).GetProperty("canDecide").GetBoolean().Should().BeTrue();
            using (var approved = await DecideAsync("BGD", fixture, above))
                (await ReadJsonAsync(approved)).GetProperty("status").GetString().Should().Be("Approved");
            (await EmailedAsync(Id(above), ProcurementEmails.RequestApproved, withCc: false)).Should().Equal(fixture.ProcurementUserId);
        }
        finally
        {
            await AdminSetsLimitAsync(null);
        }
    }

    [Fact]
    public async Task ARequestOnUnpricedBoqLines_CountsZero_NamesTheLines_AndStaysWithThePm()
    {
        try
        {
            (await AdminSetsLimitAsync(1m)).StatusCode.Should().Be(HttpStatusCode.OK);
            var fixture = await SeedProjectAsync();
            await WithDbAsync(async db =>
            {
                var line = await db.ProjectBoqLines.SingleAsync(item => item.Id == fixture.BoqLineId);
                line.PriceMissing = true;
                line.BudgetUnitPrice = 0m;
                await db.SaveChangesAsync();
            });

            var sent = await SendRequestAsync(fixture, 50m);

            sent.GetProperty("requestedAmount").GetDecimal().Should().Be(0m);
            sent.GetProperty("unpricedLineCount").GetInt32().Should().Be(1);
            sent.GetProperty("requiresBoardApproval").GetBoolean().Should().BeFalse("limit A compares the request value, and it is 0 (FR-047)");
            (await DetailAsync("PM", fixture, Id(sent))).GetProperty("unpricedLineCount").GetInt32().Should().Be(1);
        }
        finally
        {
            await AdminSetsLimitAsync(null);
        }
    }

    [Fact]
    public async Task LegacySubmission_ExcludesOutsiderFromNotificationsAndEmailIncludingCc()
    {
        (await AdminSetsLimitAsync(null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var fixture = await SeedProjectAsync();
        var draft = await DraftRequestAsync(fixture, 10m);
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var eligible = await PendingApprovalFixture.UserIdAsync(db, "BGD");
        string[] codes = ["proc.material-requests.view", "proc.material-requests.approve", ApprovalDecisionRules.OverLimitPermission];
        var grants = await db.Permissions.Where(p => codes.Contains(p.Module + RbacConventions.CodeSeparator + p.Action)).ToListAsync();
        var outsider = new ApplicationUser
        {
            Email = "mr-outsider@nicon.vn",
            PhoneNumber = "0900911911",
            PasswordHash = "unused",
            RoleEntity = new Role
            {
                Code = "MR_OUTSIDER",
                Name = "MR outsider",
                RolePermissions = grants.Select(p => new RolePermission { Permission = p }).ToList(),
            },
        };
        db.Users.Add(outsider);
        await db.SaveChangesAsync();
        var http = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var previous = http.HttpContext;
        try
        {
            var permissions = scope.ServiceProvider.GetRequiredService<IPermissionService>();
            (await permissions.FilterByRolePermissionsAsync([outsider.Id], codes)).Should().Contain(outsider.Id);
            http.HttpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            http.HttpContext.Request.Scheme = "https";
            http.HttpContext.Request.Host = new HostString("nicon.example.test");
            await scope.ServiceProvider.GetRequiredService<IProcurementService>().SubmitLegacyConstructionMaterialRequestAsync(
                fixture.ProjectId, Id(draft), new ProcurementTransitionRequest { RowVersion = Version(draft) }, fixture.ProcurementUserId);

            (await NotifiedAsync(Id(draft))).Should().Contain(eligible).And.NotContain(outsider.Id);
            (await EmailedAsync(Id(draft), ProcurementEmails.RequestRequested)).Should().Contain(eligible).And.NotContain(outsider.Id);
        }
        finally
        {
            http.HttpContext = previous;
            await SetActiveAsync([outsider.Id], false);
        }
    }

    [Fact]
    public async Task WithoutLimitA_BgdApprovesEveryRequest()
    {
        (await AdminSetsLimitAsync(null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var fixture = await SeedProjectAsync();

        var request = await SendRequestAsync(fixture, 400m);

        // The PM manages material requests but may not be named the buyer.
        await LoginAsync("PROCUREMENT");
        var buyers = await ReadJsonAsync(
            await Client.GetAsync($"/api/operational-projects/{fixture.ProjectId}/procurement/buyers"));
        buyers.EnumerateArray().Select(item => item.GetProperty("userId").GetInt32())
            .Should().Equal(fixture.ProcurementUserId);
        // The person picker shows the role and the department under each name.
        buyers[0].GetProperty("roleCode").GetString().Should().Be("PROCUREMENT");
        await LoginAsync("HR");
        (await Client.GetAsync($"/api/operational-projects/{fixture.ProjectId}/procurement/buyers"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        request.GetProperty("requiresBoardApproval").GetBoolean().Should().BeTrue();
        request.GetProperty("approvalLimit").ValueKind.Should().Be(JsonValueKind.Null);
        using (var refused = await DecideAsync("PM", fixture, request))
            (await refused.Content.ReadAsStringAsync()).Should().Contain("RESOURCE_APPROVAL_WRONG_DECIDER");
        using var approved = await DecideAsync("BGD", fixture, request);
        (await ReadJsonAsync(approved)).GetProperty("status").GetString().Should().Be("Approved");
    }

    [Fact]
    public async Task AnApproverWithoutEmail_BlocksTheSend_AndKeepsTheDraft()
    {
        (await AdminSetsLimitAsync(HighLimit)).StatusCode.Should().Be(HttpStatusCode.OK);
        var fixture = await SeedProjectAsync();
        var pm = await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, "PM"));
        var email = await SetEmailAsync(pm, "");
        try
        {
            var draft = await DraftRequestAsync(fixture, 10m);
            using var blocked = await SubmitAsync(fixture, draft);

            blocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(blocked);
            body.GetProperty("code").GetString().Should().Be("APPROVAL_EMAIL_MISSING");
            body.GetProperty("people").EnumerateArray().Select(x => x.GetProperty("userId").GetInt32()).Should().Contain(pm);
            (await StatusAsync(Id(draft))).Should().Be(MaterialRequestStatus.Draft);
            (await EmailedAsync(Id(draft), ProcurementEmails.RequestRequested)).Should().BeEmpty();
        }
        finally
        {
            await SetEmailAsync(pm, email);
            await AdminSetsLimitAsync(null);
        }
    }

    [Fact]
    public async Task AboveLimitA_WithNoActiveBoardMember_TheSendIsBlocked()
    {
        (await AdminSetsLimitAsync(1_000_000m)).StatusCode.Should().Be(HttpStatusCode.OK);
        var fixture = await SeedProjectAsync();
        // Every holder of the right: BGĐ and the system roles, which hold every permission.
        var board = await WithDbAsync(async db => (await new PermissionService(db)
            .ActiveHoldersAsync(db, ApprovalDecisionRules.OverLimitPermission)).ToList());
        await SetActiveAsync(board, false);
        try
        {
            var draft = await DraftRequestAsync(fixture, 150m);
            using var blocked = await SubmitAsync(fixture, draft);

            blocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(blocked);
            body.GetProperty("code").GetString().Should()
                .BeOneOf("RESOURCE_APPROVAL_CANDIDATE_REQUIRED", "APPROVAL_RECIPIENT_LOCKED");
            (await StatusAsync(Id(draft))).Should().Be(MaterialRequestStatus.Draft);
        }
        finally
        {
            await SetActiveAsync(board, true);
            await AdminSetsLimitAsync(null);
        }
    }

    [Fact]
    public async Task Cancel_EmailsTheRequester_AndTheDecidersOnlyWhenTheRequesterWithdrawsASentRequest()
    {
        (await AdminSetsLimitAsync(HighLimit)).StatusCode.Should().Be(HttpStatusCode.OK);
        try
        {
            var fixture = await SeedProjectAsync();
            var pm = await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, "PM"));

            var draft = await DraftRequestAsync(fixture, 5m);
            using (var cancelled = await CancelAsync(fixture, draft))
                cancelled.StatusCode.Should().Be(HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync());
            (await EmailedAsync(Id(draft), ProcurementEmails.RequestCancelled)).Should().BeEmpty("the requester cancelled their own draft");

            var sent = await SendRequestAsync(fixture, 5m);
            using (var cancelled = await CancelAsync(fixture, sent))
                cancelled.StatusCode.Should().Be(HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync());
            (await EmailedAsync(Id(sent), ProcurementEmails.RequestCancelled)).Should().Contain([fixture.ProcurementUserId, pm]);
        }
        finally
        {
            await AdminSetsLimitAsync(null);
        }
    }

    [Fact]
    public async Task SiteCheckReturn_SavesTheReason_AndAllowsTheOwnerToResubmit()
    {
        (await AdminSetsLimitAsync(HighLimit)).StatusCode.Should().Be(HttpStatusCode.OK);
        try
        {
            var fixture = await SeedProjectAsync();
            var draft = await DraftRequestAsync(fixture, 10m);
            using var submit = await SubmitAsync(fixture, draft);
            submit.StatusCode.Should().Be(HttpStatusCode.OK, await submit.Content.ReadAsStringAsync());
            var pending = await ReadJsonAsync(submit);
            var path = $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{Id(draft)}/site-check";
            using (var selfCheck = await PostAsync(path, new { approved = true, rowVersion = Version(pending) }))
                selfCheck.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            await LoginAsync("SITE_COMMANDER");
            using (var missingReason = await PostAsync(path, new { approved = false, rowVersion = Version(pending) }))
                missingReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var returned = await PostAsync(path,
                new { approved = false, reason = "Recheck the quantity", rowVersion = Version(pending) });
            returned.StatusCode.Should().Be(HttpStatusCode.OK, await returned.Content.ReadAsStringAsync());
            var result = await ReadJsonAsync(returned);
            result.GetProperty("status").GetString().Should().Be("ReturnedForRevision");
            result.GetProperty("decisionReason").GetString().Should().Be("Recheck the quantity");
            await LoginAsync("PROCUREMENT");
            using var resubmitted = await SubmitAsync(fixture, result);
            resubmitted.StatusCode.Should().Be(HttpStatusCode.OK, await resubmitted.Content.ReadAsStringAsync());
            (await ReadJsonAsync(resubmitted)).GetProperty("status").GetString().Should().Be("PendingSiteCheck");
        }
        finally
        {
            await AdminSetsLimitAsync(null);
        }
    }

    [Fact]
    public async Task WithLimitAZero_AnyPricedRequestGoesToBgd()
    {
        try
        {
            (await AdminSetsLimitAsync(0m)).StatusCode.Should().Be(HttpStatusCode.OK);
            var fixture = await SeedProjectAsync();

            var sent = await SendRequestAsync(fixture, 1m);

            sent.GetProperty("requiresBoardApproval").GetBoolean().Should().BeTrue();
            sent.GetProperty("approvalLimit").GetDecimal().Should().Be(0m);
        }
        finally
        {
            await AdminSetsLimitAsync(null);
        }
    }

    [Fact]
    public async Task APartlyUnpricedRequest_ComparesThePricedLines_AndCountsTheOthers()
    {
        try
        {
            (await AdminSetsLimitAsync(HighLimit)).StatusCode.Should().Be(HttpStatusCode.OK);
            var fixture = await SeedProjectAsync();
            var unpriced = await WithDbAsync(async db =>
            {
                var revisionId = await db.ProjectBoqLines.Where(x => x.Id == fixture.BoqLineId)
                    .Select(x => x.ProjectBoqRevisionId).SingleAsync();
                var line = new ProjectBoqLine
                {
                    ProjectBoqRevisionId = revisionId,
                    ItemCode = "SAND",
                    Description = "Cát vàng",
                    Unit = "m3",
                    ApprovedQuantity = 100m,
                    PriceMissing = true,
                };
                db.ProjectBoqLines.Add(line);
                await db.SaveChangesAsync();
                return line.Id;
            });
            await LoginAsync("PROCUREMENT");
            using var created = await PostAsync($"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests", new
            {
                responsibleSiteUserId = fixture.ProcurementUserId,
                assignedProcurementUserId = fixture.ProcurementUserId,
                requiredAt = DateTime.UtcNow.AddDays(30),
                lines = new[]
                {
                    new { projectBoqLineId = fixture.BoqLineId, requestedQuantity = 2m },
                    new { projectBoqLineId = unpriced, requestedQuantity = 5m },
                },
            });
            created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
            using var submitted = await SubmitAsync(fixture, await ReadJsonAsync(created));
            submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
            var sent = await ReadJsonAsync(submitted);

            sent.GetProperty("requestedAmount").GetDecimal().Should().Be(2m * UnitPrice);
            sent.GetProperty("unpricedLineCount").GetInt32().Should().Be(1);
            sent.GetProperty("requiresBoardApproval").GetBoolean().Should().BeFalse();
        }
        finally
        {
            await AdminSetsLimitAsync(null);
        }
    }

    [Fact]
    public async Task ASelectedPmWhoIsReplaced_CanNoLongerDecide_AndAChangeOfAKeepsTheBranch()
    {
        try
        {
            (await AdminSetsLimitAsync(HighLimit)).StatusCode.Should().Be(HttpStatusCode.OK);
            var fixture = await SeedProjectAsync();
            // A team membership keeps the project open to the PM after someone else takes it over.
            var pm = await WithDbAsync(async db =>
            {
                var userId = await PendingApprovalFixture.UserIdAsync(db, "PM");
                db.OperationalProjectMembers.Add(new OperationalProjectMember
                {
                    OperationalProjectId = fixture.ProjectId,
                    UserId = userId,
                    Position = "Former PM",
                    StartedAt = DateTime.UtcNow.AddMinutes(-1),
                    CreatedByUserId = userId,
                    UpdatedByUserId = userId,
                });
                await db.SaveChangesAsync();
                return userId;
            });
            var draft = await DraftRequestAsync(fixture, 10m);
            using var submitted = await SubmitAsync(fixture, draft);
            submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
            var pending = await ReadJsonAsync(submitted);
            var siteCheck = $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{Id(draft)}/site-check";

            await SetProjectManagerAsync(fixture, fixture.ProcurementUserId);
            await LoginAsync("SITE_COMMANDER");
            using (var refused = await PostAsync(siteCheck, new { approved = true, rowVersion = Version(pending) }))
                (await refused.Content.ReadAsStringAsync()).Should().Contain("RESOURCE_APPROVAL_DECIDER_INVALID");
            (await StatusAsync(Id(draft))).Should().Be(MaterialRequestStatus.PendingSiteCheck);

            // The branch was fixed at submission, so lowering A afterwards does not send it to BGĐ.
            await SetProjectManagerAsync(fixture, pm);
            (await AdminSetsLimitAsync(1m)).StatusCode.Should().Be(HttpStatusCode.OK);
            await LoginAsync("SITE_COMMANDER");
            using var checkedAtSite = await PostAsync(siteCheck, new { approved = true, rowVersion = Version(pending) });
            checkedAtSite.StatusCode.Should().Be(HttpStatusCode.OK, await checkedAtSite.Content.ReadAsStringAsync());
            var sent = await ReadJsonAsync(checkedAtSite);
            sent.GetProperty("requiresBoardApproval").GetBoolean().Should().BeFalse();
            (await PmSeesAsync(Id(draft))).Should().BeTrue();

            await SetProjectManagerAsync(fixture, fixture.ProcurementUserId);
            (await PmSeesAsync(Id(draft))).Should().BeFalse();
            (await DetailAsync("PM", fixture, Id(draft))).GetProperty("canDecide").GetBoolean().Should().BeFalse();
            using var denied = await DecideAsync("PM", fixture, sent);
            (await denied.Content.ReadAsStringAsync()).Should().Contain("RESOURCE_APPROVAL_WRONG_DECIDER");
        }
        finally
        {
            await AdminSetsLimitAsync(null);
        }
    }

    [Theory]
    [InlineData(1_000_000_000, null)]
    [InlineData(1_000_000, "MATERIAL_REQUEST_BOARD_ONLY")]
    [InlineData(null, "BOARD_APPROVAL_LIMIT_UNSET")]
    public async Task ARequestSentBeforeApprovalChains_KeepsTheGroupFixedAtSubmission(int? limit, string? pmRefusal)
    {
        try
        {
            (await AdminSetsLimitAsync(limit)).StatusCode.Should().Be(HttpStatusCode.OK);
            var fixture = await SeedProjectAsync();
            var sent = await SendRequestAsync(fixture, 10m);
            await WithDbAsync(async db =>
            {
                var request = await db.MaterialRequests.SingleAsync(x => x.Id == Id(sent));
                request.ApprovalStepsJson = null;
                await db.SaveChangesAsync();
                return true;
            });
            var legacy = await DetailAsync("PM", fixture, Id(sent));

            using var byPm = await DecideAsync("PM", fixture, legacy);

            if (pmRefusal is null)
            {
                byPm.StatusCode.Should().Be(HttpStatusCode.OK, await byPm.Content.ReadAsStringAsync());
                return;
            }
            (await byPm.Content.ReadAsStringAsync()).Should().Contain(pmRefusal);
            using var byBoard = await DecideAsync("BGD", fixture, legacy);
            byBoard.StatusCode.Should().Be(HttpStatusCode.OK, await byBoard.Content.ReadAsStringAsync());
        }
        finally
        {
            await AdminSetsLimitAsync(null);
        }
    }

    private Task SetProjectManagerAsync(Fixture fixture, int userId) => WithDbAsync(async db =>
    {
        (await db.OperationalProjects.SingleAsync(x => x.Id == fixture.ProjectId)).ProjectManagerUserId = userId;
        await db.SaveChangesAsync();
        return true;
    });

    private Task<string> SetEmailAsync(int userId, string email) => WithDbAsync(async db =>
    {
        var user = await db.Users.SingleAsync(u => u.Id == userId);
        var before = user.Email;
        user.Email = email;
        await db.SaveChangesAsync();
        return before;
    });

    private Task SetActiveAsync(IReadOnlyCollection<int> userIds, bool active) => WithDbAsync(async db =>
    {
        foreach (var user in await db.Users.Where(u => userIds.Contains(u.Id)).ToListAsync()) user.IsActive = active;
        await db.SaveChangesAsync();
        return true;
    });

    [Theory]
    [InlineData(-1)]
    [InlineData(100.5)]
    public async Task ALimitThatIsNegativeOrHasDecimals_IsRefusedWithCode(decimal limit)
    {
        using var response = await AdminSetsLimitAsync(limit);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("PROCUREMENT_LIMIT_INVALID");
    }

    private async Task<HttpResponseMessage> AdminSetsLimitAsync(decimal? limit)
    {
        await LoginAsync("ADMIN");
        return await Client.PutAsJsonAsync(LimitUrl, new { limit });
    }

    private sealed record Fixture(int ProjectId, int ProcurementUserId, int BoqLineId);

    private Task<Fixture> SeedProjectAsync() => WithDbAsync(async db =>
    {
        var pm = await PendingApprovalFixture.UserIdAsync(db, "PM");
        var procurement = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
        var customer = new Customer { Type = CustomerType.Company, Name = "Limit A customer", SourceCode = "referral" };
        var project = new OperationalProject
        {
            Code = $"PJ-LA-{Guid.NewGuid():N}"[..28],
            Name = "Nhà xưởng hạn mức A",
            Customer = customer,
            ProjectManagerUserId = pm,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        var commander = await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER");
        db.OperationalProjectMembers.AddRange(new[] { procurement, commander }.Select(id => new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = id,
            Position = "Project team",
            StartedAt = DateTime.UtcNow.AddMinutes(-1),
            CreatedByUserId = pm,
            UpdatedByUserId = pm,
        }));
        db.CmScheduleBaselines.Add(new CmScheduleBaseline
        {
            OperationalProjectId = project.Id,
            SiteManagerUserId = commander,
            Status = "Published",
            Version = 1,
        });
        WorkflowConfigSeeder.Seed(db);
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = project.Id,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = DateTime.UtcNow,
            PreparedByUserId = pm,
            Lines = [new ProjectBoqLine
            {
                ItemCode = "STEEL",
                Description = "Thép kết cấu",
                Unit = "tấn",
                ApprovedQuantity = 1_000m,
                BudgetUnitPrice = UnitPrice,
                Amount = 1_000m * UnitPrice,
            }],
        };
        db.ProjectBoqRevisions.Add(revision);
        await db.SaveChangesAsync();
        return new Fixture(project.Id, procurement, revision.Lines.Single().Id);
    });

    private async Task<JsonElement> SendRequestAsync(Fixture fixture, decimal quantity)
    {
        var draft = await DraftRequestAsync(fixture, quantity);
        var path = $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{Id(draft)}";
        using var submitted = await SubmitAsync(fixture, draft);
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        var pending = await ReadJsonAsync(submitted);
        pending.GetProperty("status").GetString().Should().Be("PendingSiteCheck");
        var finalRole = pending.GetProperty("requiresBoardApproval").GetBoolean() ? "BGD" : "PM";
        using (var blocked = await DecideAsync(finalRole, fixture, pending))
            blocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await LoginAsync("SITE_COMMANDER");
        using var checkedAtSite = await PostAsync($"{path}/site-check", new { approved = true, rowVersion = Version(pending) });
        checkedAtSite.StatusCode.Should().Be(HttpStatusCode.OK, await checkedAtSite.Content.ReadAsStringAsync());
        var result = await ReadJsonAsync(checkedAtSite);
        result.GetProperty("status").GetString().Should().Be("Submitted");
        await LoginAsync("PROCUREMENT");
        return result;
    }

    private async Task<JsonElement> DraftRequestAsync(Fixture fixture, decimal quantity, int days = 30)
    {
        await LoginAsync("PROCUREMENT");
        using var created = await PostAsync($"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests", new
        {
            responsibleSiteUserId = fixture.ProcurementUserId,
            assignedProcurementUserId = fixture.ProcurementUserId,
            requiredAt = DateTime.UtcNow.AddDays(days),
            lines = new[] { new { projectBoqLineId = fixture.BoqLineId, requestedQuantity = quantity } },
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        return await ReadJsonAsync(created);
    }

    private async Task<HttpResponseMessage> SubmitAsync(Fixture fixture, JsonElement draft, string? reason = null)
    {
        var selected = await WithDbAsync(async db =>
        {
            var limit = await SiteSettingsService.GetProcurementApprovalLimitAsync(db, CancellationToken.None);
            var over = ApprovalDecisionRules.RequiresBoardApproval(draft.GetProperty("requestedAmount").GetDecimal(), limit);
            return new[]
            {
                await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER"),
                await PendingApprovalFixture.UserIdAsync(db, over ? "BGD" : "PM"),
            };
        });
        return await PostAsync(
            $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{Id(draft)}/submit",
            new { rowVersion = Version(draft), approverUserIds = selected, reason });
    }

    private Task<HttpResponseMessage> CancelAsync(Fixture fixture, JsonElement request) => PostAsync(
        $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{Id(request)}/cancel",
        new { rowVersion = Version(request), reason = "Công trường đổi biện pháp thi công" });

    private Task<MaterialRequestStatus> StatusAsync(int id) => WithDbAsync(db =>
        db.MaterialRequests.AsNoTracking().Where(x => x.Id == id).Select(x => x.Status).SingleAsync());

    private async Task<HttpResponseMessage> DecideAsync(string role, Fixture fixture, JsonElement request)
    {
        await LoginAsync(role);
        return await PostAsync(
            $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{Id(request)}/decision",
            new { approved = true, rowVersion = Version(request) });
    }

    private async Task<JsonElement> DetailAsync(string role, Fixture fixture, int id)
    {
        await LoginAsync(role);
        return await ReadJsonAsync(await Client.GetAsync(
            $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{id}"));
    }

    private async Task<bool> PmSeesAsync(int id)
    {
        await LoginAsync("PM");
        var body = await ReadJsonAsync(await Client.GetAsync("/api/my-work/approvals"));
        return body.GetProperty("items").EnumerateArray().Any(item =>
            item.GetProperty("source").GetString() == PendingApprovalSources.MaterialRequest && item.GetProperty("id").GetInt32() == id);
    }

    private Task<List<int>> NotifiedAsync(int requestId) => WithDbAsync(db => db.Notifications.AsNoTracking()
        .Where(item => item.RefEntityId == requestId && item.TemplateCode == "procurement.material-request.submitted")
        .Select(item => item.UserId).ToListAsync());

    /// <summary>Who the emails of <paramref name="code"/> reach; with <paramref name="withCc"/> the copied people count too.</summary>
    private Task<List<int>> EmailedAsync(int requestId, string code, bool withCc = true) => WithDbAsync(async db =>
    {
        var emails = await db.ApprovalEmails.AsNoTracking()
            .Where(item => item.RefEntityType == ProcurementEmails.RequestRefType && item.RefEntityId == requestId && item.TemplateCode == code)
            .ToListAsync();
        return withCc ? await UsersReachedAsync(db, emails) : emails.Select(item => item.ToUserId).ToList();
    });

    private static int Id(JsonElement json) => json.GetProperty("id").GetInt32();
    private static string Version(JsonElement json) => json.GetProperty("rowVersion").GetString()!;

    private async Task<HttpResponseMessage> PostAsync(string url, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }
}
