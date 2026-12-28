using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>NICON PH-12 / Q-06 through the API, with the default role grants.</summary>
public sealed class ProjectComplaintsControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Path = "/api/complaints";

    [Fact]
    public async Task EmployeeFiles_BoardAssignsThePm_PmClosesWithTheCustomersConfirmation()
    {
        var (projectId, pmUserId) = await SeedAsync();

        await LoginAsync("SITE_QAQC");
        var created = await ReadJsonAsync(await PostAsync(Path, new
        {
            operationalProjectId = projectId,
            kind = "Complaint",
            content = "Khách báo thấm tường tầng 2 sau mưa.",
            receivedOn = DateTime.UtcNow.ToString("yyyy-MM-dd"),
        }, HttpStatusCode.Created));
        var id = created.GetProperty("id").GetInt32();
        created.GetProperty("status").GetString().Should().Be("New");

        (await WithDbAsync(db => db.Notifications.AsNoTracking().AnyAsync(x =>
            x.RefEntityType == nameof(ProjectComplaint) && x.RefEntityId == id && x.Title == "complaint.notice.created")))
            .Should().BeTrue("the board is told a ticket waits for a handler");

        // Someone outside the ticket, with no view right, does not see it.
        await LoginAsync("WAREHOUSE");
        (await ReadJsonAsync(await Client.GetAsync(Path))).GetArrayLength().Should().Be(0);
        using (var hidden = await Client.GetAsync($"{Path}/{id}")) hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // A role without the assign right cannot give the ticket away.
        await LoginAsync("SALE");
        (await PostAsync($"{Path}/{id}/assign", new { assigneeUserId = pmUserId, rowVersion = Version(created) },
            HttpStatusCode.Forbidden)).Dispose();

        await LoginAsync("BGD");
        var assigned = await ReadJsonAsync(await PostAsync($"{Path}/{id}/assign", new { assigneeUserId = pmUserId, rowVersion = Version(created) }));
        assigned.GetProperty("status").GetString().Should().Be("Assigned");
        assigned.GetProperty("assigneeUserId").GetInt32().Should().Be(pmUserId);

        await LoginAsync("PM");
        var resolved = await ReadJsonAsync(await PostAsync($"{Path}/{id}/resolution", new
        {
            mode = "FixPlan",
            note = "Sửa lại lớp chống thấm tường tầng 2.",
            taskAssigneeUserId = pmUserId,
            taskDueOn = DateTime.UtcNow.AddDays(7).ToString("yyyy-MM-dd"),
            rowVersion = Version(assigned),
        }));
        resolved.GetProperty("status").GetString().Should().Be("InProgress");
        resolved.GetProperty("tasks")[0].GetProperty("step").GetString().Should().Be("FixPlan");
        using (var people = await Client.GetAsync($"{Path}/{id}/task-people"))
        {
            people.StatusCode.Should().Be(HttpStatusCode.OK);
            (await ReadJsonAsync(people)).EnumerateArray().Select(x => x.GetProperty("userId").GetInt32()).Should().Contain(pmUserId);
        }

        using (var early = await PostAsync($"{Path}/{id}/close", new { isJustified = true, rowVersion = Version(resolved) },
            HttpStatusCode.BadRequest))
            (await early.Content.ReadAsStringAsync()).Should().Contain("COMPLAINT_CONFIRMATION_MISSING");

        var closed = await ReadJsonAsync(await PostAsync($"{Path}/{id}/close", new
        {
            customerConfirmationNote = "Khách đã ký biên bản nghiệm thu sửa chữa.",
            customerConfirmedOn = DateTime.UtcNow.ToString("yyyy-MM-dd"),
            isJustified = true,
            improvementDueOn = DateTime.UtcNow.AddDays(30).ToString("yyyy-MM-dd"),
            rowVersion = Version(resolved),
        }));
        closed.GetProperty("status").GetString().Should().Be("Closed");
        closed.GetProperty("tasks").EnumerateArray().Select(x => x.GetProperty("step").GetString())
            .Should().BeEquivalentTo("FixPlan", "Improvement");
        closed.GetProperty("improvement").GetProperty("ownerUserId").GetInt32().Should().Be(pmUserId);
        using (var incomplete = await Client.PutAsJsonAsync($"{Path}/{id}/improvement", new { cause = "Sơn lót sai loại", prevention = "Kiểm vật tư", done = true }))
        {
            incomplete.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await incomplete.Content.ReadAsStringAsync()).Should().Contain("COMPLAINT_IMPROVEMENT_INCOMPLETE");
        }
        using var saved = await Client.PutAsJsonAsync($"{Path}/{id}/improvement", new
        {
            cause = "Sơn lót sai loại",
            prevention = "Kiểm vật tư trước khi thi công",
            effectivenessNote = "Không có khiếu nại thấm mới sau 2 mùa mưa.",
            dueOn = DateTime.UtcNow.AddDays(30).ToString("yyyy-MM-dd"),
            done = true,
        });
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        var improvement = (await ReadJsonAsync(saved)).GetProperty("improvement");
        improvement.GetProperty("doneAt").ValueKind.Should().NotBe(JsonValueKind.Null);
        improvement.GetProperty("dueOn").ValueKind.Should().Be(JsonValueKind.String);
    }

    [Fact]
    public async Task Files_AreForTheAuthorAndTheHandler_StaleVersionsAreRefused_AndTheBoardCanReopen()
    {
        var (projectId, pmUserId) = await SeedAsync();
        await LoginAsync("SITE_QAQC");
        var created = await ReadJsonAsync(await PostAsync(Path, new
        {
            operationalProjectId = projectId,
            kind = "Warranty",
            content = "Khách báo cửa sổ tầng 3 kẹt khi mở.",
            receivedOn = DateTime.UtcNow.ToString("yyyy-MM-dd"),
        }, HttpStatusCode.Created));
        var id = created.GetProperty("id").GetInt32();
        using (var form = PdfForm("Photo"))
            (await Client.PostAsync($"{Path}/{id}/files", form)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await WithDbAsync(db => db.ProjectDocuments.AsNoTracking().AnyAsync(x =>
            x.SourceModule == ProjectDocumentSourceModule.Complaint && x.SourceRecordId == id
            && x.Category == ProjectDocumentCategory.Handover && x.SyncStatus == ProjectDocumentSyncStatus.Pending)))
            .Should().BeTrue("the photo is queued for the Drive folder 08_BanGiao_BaoHanh");
        var withFile = await ReadJsonAsync(await Client.GetAsync($"{Path}/{id}"));
        var fileId = withFile.GetProperty("files")[0].GetProperty("id").GetInt32();
        using (var download = await Client.GetAsync($"{Path}/{id}/files/{fileId}")) download.StatusCode.Should().Be(HttpStatusCode.OK);
        await LoginAsync("WAREHOUSE");
        using (var other = await Client.GetAsync($"{Path}/{id}/files/{fileId}")) other.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using (var form = PdfForm("Photo"))
            (await Client.PostAsync($"{Path}/{id}/files", form)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        await LoginAsync("BGD");
        var stale = Version(withFile);
        var assigned = await ReadJsonAsync(await PostAsync($"{Path}/{id}/assign", new { assigneeUserId = pmUserId, rowVersion = stale }));
        (await PostAsync($"{Path}/{id}/assign", new { assigneeUserId = pmUserId, rowVersion = stale }, HttpStatusCode.Conflict)).Dispose();

        await LoginAsync("PM");
        var resolved = await ReadJsonAsync(await PostAsync($"{Path}/{id}/resolution", new
        {
            mode = "WrittenReply",
            note = "Đã hẹn khách ngày 20 để chỉnh bản lề.",
            rowVersion = Version(assigned),
        }));
        var closed = await ReadJsonAsync(await PostAsync($"{Path}/{id}/close", new
        {
            customerConfirmationNote = "Khách xác nhận qua điện thoại.",
            customerConfirmedOn = DateTime.UtcNow.ToString("yyyy-MM-dd"),
            isJustified = false,
            rowVersion = Version(resolved),
        }));
        await LoginAsync("BGD");
        var reopened = await ReadJsonAsync(await PostAsync($"{Path}/{id}/reopen", new
        {
            reason = "Khách báo lại cửa vẫn kẹt.",
            rowVersion = Version(closed),
        }));
        reopened.GetProperty("status").GetString().Should().Be("Assigned");
    }

    [Theory]
    [InlineData(false, "complaint-delegation")]
    [InlineData(true, "mixed-delegation")]
    public async Task ComplaintDelegationNotices_MatchTheGrantedAndRevokedScope(bool mixed, string template)
    {
        var away = await NewPmAsync("Ngô Văn Hải");
        var standIn = await NewPmAsync("Trương Đức Minh");
        var today = await WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));
        await LoginPersonAsync(away.Phone);
        using var created = await Client.PostAsJsonAsync("/api/approval-delegations", new
        {
            delegateUserId = standIn.Id,
            startDate = today,
            endDate = today.AddDays(2),
            sources = mixed
                ? new[] { PendingApprovalSources.Complaint, PendingApprovalSources.MaterialRequest }
                : new[] { PendingApprovalSources.Complaint },
            reason = "Nghỉ phép năm",
        });
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();
        using var revoked = await Client.PostAsJsonAsync($"/api/approval-delegations/{id}/revoke", new { });
        revoked.StatusCode.Should().Be(HttpStatusCode.OK);

        var notices = await WithDbAsync(db => db.Notifications.AsNoTracking()
            .Where(x => x.UserId == standIn.Id && x.RefEntityType == "ApprovalDelegation" && x.RefEntityId == id)
            .OrderBy(x => x.Id).ToListAsync());
        notices.Select(x => x.TemplateCode).Should().Equal($"{template}.created", $"{template}.revoked");
        notices.Should().OnlyContain(x => x.LinkUrl == "/admin/complaints");
    }

    [Fact]
    public async Task APmsDelegate_ClosesTheOverdueTicketInTheirPlace_AfterOneReminderEach()
    {
        var (projectId, _) = await SeedAsync();
        var away = await NewPmAsync("Ngô Văn Hải");
        var standIn = await NewPmAsync("Trương Đức Minh");
        var today = await WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));
        var warrantyDays = await WithDbAsync(async db => (await db.SiteSettings.AsNoTracking().SingleAsync()).WarrantyHandlingDays);
        try
        {
            await LoginAsync("ADMIN");
            (await Client.PutAsJsonAsync("/api/site-settings/complaint-handling-days/Warranty", new { days = 3 }))
                .StatusCode.Should().Be(HttpStatusCode.OK);
            (await Client.PutAsJsonAsync("/api/site-settings/complaint-handling-days/Warranty", new { days = 366 }))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);

            await LoginAsync("SITE_QAQC");
            var created = await ReadJsonAsync(await PostAsync(Path, new
            {
                operationalProjectId = projectId,
                kind = "Warranty",
                content = "Khách báo cửa sổ tầng 3 kẹt khi mở.",
                receivedOn = today.AddDays(-10),
            }, HttpStatusCode.Created));
            var id = created.GetProperty("id").GetInt32();
            created.GetProperty("isOverdue").GetBoolean().Should().BeTrue();
            created.GetProperty("lateEntryDays").GetInt32().Should().Be(10);
            await LoginAsync("BGD");
            (await PostAsync($"{Path}/{id}/assign", new { assigneeUserId = away.Id, rowVersion = Version(created) })).Dispose();

            // The QA/QC author cannot handle tickets, so nobody can hand that right on for them.
            var author = await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, "SITE_QAQC"));
            await LoginAsync("ADMIN");
            using (var refused = await Client.PostAsJsonAsync("/api/approval-delegations", new
            {
                delegatorUserId = author,
                delegateUserId = standIn.Id,
                startDate = today,
                endDate = today.AddDays(2),
                sources = new[] { PendingApprovalSources.Complaint },
                reason = "Nghỉ phép năm",
            }))
                (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("DELEGATION_DELEGATOR_NOT_HANDLER");

            await LoginPersonAsync(away.Phone);
            using (var listed = await Client.GetAsync("/api/approval-delegations/candidates"))
                (await ReadJsonAsync(listed)).EnumerateArray().Single(x => x.GetProperty("id").GetInt32() == standIn.Id)
                    .GetProperty("canHandleComplaints").GetBoolean().Should().BeTrue();
            using (var delegated = await Client.PostAsJsonAsync("/api/approval-delegations", new
            {
                delegateUserId = standIn.Id,
                startDate = today,
                endDate = today.AddDays(2),
                sources = new[] { PendingApprovalSources.Complaint },
                reason = "Nghỉ phép năm",
            }))
                delegated.StatusCode.Should().Be(HttpStatusCode.OK, await delegated.Content.ReadAsStringAsync());

            // The hosted worker may have run while the ticket was still unassigned.
            await WithDbAsync(async db =>
            {
                (await db.ProjectComplaints.SingleAsync(x => x.Id == id)).OverdueReminderSentAt = null;
                db.Notifications.RemoveRange(await db.Notifications
                    .Where(x => x.Title == ComplaintOverdueReminderService.NoticeTitleKey && x.RefEntityId == id)
                    .ToListAsync());
                return await db.SaveChangesAsync();
            });
            for (var pass = 0; pass < 2; pass++)
            {
                using var scope = Factory.Services.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ComplaintOverdueReminderService>().NotifyDueAsync(default);
            }
            var reminded = await WithDbAsync(db => db.Notifications.AsNoTracking()
                .Where(x => x.Title == ComplaintOverdueReminderService.NoticeTitleKey && x.RefEntityId == id)
                .Select(x => x.UserId).ToListAsync());
            reminded.Should().BeEquivalentTo(new[] { away.Id, standIn.Id });

            await LoginPersonAsync(standIn.Phone);
            var seen = await ReadJsonAsync(await Client.GetAsync($"{Path}/{id}"));
            seen.GetProperty("onBehalfOfName").GetString().Should().Be("Ngô Văn Hải");
            var resolved = await ReadJsonAsync(await PostAsync($"{Path}/{id}/resolution", new
            {
                mode = "WrittenReply",
                note = "Đã hẹn khách ngày 20 để chỉnh bản lề.",
                rowVersion = Version(seen),
            }));
            var closed = await ReadJsonAsync(await PostAsync($"{Path}/{id}/close", new
            {
                customerConfirmationNote = "Khách xác nhận qua điện thoại.",
                customerConfirmedOn = today,
                isJustified = true,
                rowVersion = Version(resolved),
            }));
            closed.GetProperty("status").GetString().Should().Be("Closed");
            (await WithDbAsync(db => db.ApprovalDelegationUses.AsNoTracking()
                    .Where(x => x.Source == PendingApprovalSources.Complaint && x.RecordId == id)
                    .OrderBy(x => x.Id).Select(x => x.Action).ToListAsync()))
                .Should().Equal("resolve", "close");
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                (await db.SiteSettings.SingleAsync()).WarrantyHandlingDays = warrantyDays;
                await db.SaveChangesAsync();
            });
        }
    }

    private async Task LoginPersonAsync(string phone)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client,
            client => AuthTestHelper.LoginAsync(client, phone, TestDataSeeder.DefaultPassword));
    }

    private Task<(int Id, string Phone)> NewPmAsync(string name) => WithDbAsync(async db =>
    {
        var role = await db.Roles.SingleAsync(x => x.Code == "PM");
        var user = new ApplicationUser
        {
            PhoneNumber = "09" + Random.Shared.Next(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture),
            FullName = name,
            Email = $"pm.{Guid.NewGuid():N}@nihome.test",
            RoleEntityId = role.Id,
            DepartmentRoleGroupId = role.RoleGroupId,
            IsActive = true,
        };
        user.PasswordHash = new PasswordService().Hash(user, TestDataSeeder.DefaultPassword);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user.Id, user.PhoneNumber);
    });

    private static MultipartFormDataContent PdfForm(string kind)
    {
        var form = new MultipartFormDataContent { { new StringContent(kind), "kind" } };
        var file = new ByteArrayContent("%PDF-1.4 complaint photo"u8.ToArray());
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "anh.pdf");
        return form;
    }

    private async Task<HttpResponseMessage> PostAsync(string url, object body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync());
        return response;
    }

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private static string Version(JsonElement json) => json.GetProperty("rowVersion").GetString()!;

    private Task<(int ProjectId, int PmUserId)> SeedAsync() => WithDbAsync(async db =>
    {
        var pmPhone = TestDataSeeder.BusinessRolePhonesByCode["PM"];
        var pm = await db.Users.SingleAsync(x => x.PhoneNumber == pmPhone);
        // A work task needs the department group of its people, which a business user has in the real data.
        pm.DepartmentRoleGroupId ??= await db.RoleGroups.Select(x => x.Id).FirstAsync();
        var customer = new Customer
        {
            Name = "Complaint customer",
            Type = CustomerType.Company,
            SourceCode = "referral",
            Contacts = [new() { FullName = "Complaint contact", Phone = "0912345678", IsPrimary = true }],
        };
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-KN").ToUpperInvariant(),
            Name = "Nhà xưởng khiếu nại",
            Customer = customer,
            ProjectManagerUserId = pm.Id,
            Status = OperationalProjectStatus.Completed,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        return (project.Id, pm.Id);
    });
}
