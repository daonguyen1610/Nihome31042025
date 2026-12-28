using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.IntegrationTests.Infrastructure;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>BB-13 meeting minutes, their tasks and the weekly summary (QT-08 step 5), with the default role grants.</summary>
public sealed class ProjectMeetingsControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task PmRecordsMinutes_AssignsATask_LinkedBothWays_AndAResendMakesNoSecondTask()
    {
        var seed = await SeedAsync();
        await LoginAsync("PM");
        var minute = await CreateAsync(seed.ProjectId, "Chốt bản vẽ mặt bằng tầng 1", "Kiểm tra tiến độ cốp pha");
        var conclusion = minute.GetProperty("conclusions")[0];
        var url = TaskUrl(seed.ProjectId, minute.GetProperty("id").GetInt32(), conclusion.GetProperty("id").GetInt32());
        var body = new { assigneeUserId = seed.ArchitectId, confirmerUserId = seed.PmId, dueOn = Day(7) };

        var first = await ReadJsonAsync(await PostAsync(url, body));
        var second = await ReadJsonAsync(await PostAsync(url, body));

        var task = first.GetProperty("conclusions")[0].GetProperty("task");
        var taskId = task.GetProperty("taskId").GetInt32();
        var packageId = task.GetProperty("workPackageId").GetInt32();
        task.GetProperty("dueOn").GetString().Should().Be(Day(7));
        second.GetProperty("conclusions")[0].GetProperty("task").GetProperty("taskId").GetInt32().Should().Be(taskId);
        (await WithDbAsync(db => db.DepartmentWorkTasks.CountAsync(x => x.WorkPackage.OperationalProjectId == seed.ProjectId)))
            .Should().Be(1);
        (await WithDbAsync(db => db.Notifications.AnyAsync(x => x.UserId == seed.ArchitectId && x.RefEntityId == taskId)))
            .Should().BeTrue("the assignee is told about the new task");

        var package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        var source = package.GetProperty("tasks")[0].GetProperty("meetingSource");
        source.GetProperty("minuteId").GetInt32().Should().Be(minute.GetProperty("id").GetInt32());
        source.GetProperty("operationalProjectId").GetInt32().Should().Be(seed.ProjectId);
        source.GetProperty("confirmers").GetArrayLength().Should().BePositive("the task editor offers the Project team");
        (await WithDbAsync(db => db.DepartmentWorkPackageHistory
                .Where(x => x.WorkPackageId == packageId).Select(x => x.SnapshotJson).ToListAsync()))
            .Should().NotBeEmpty().And.OnlyContain(json => !json.Contains("\"Id\":" + seed.PmId + ",\"Name\""));
    }

    [Fact]
    public async Task EditingKeepsHistory_LocksAConclusionThatHasATask_AndRefusesAStaleVersion()
    {
        var seed = await SeedAsync();
        await LoginAsync("PM");
        var minute = await CreateAsync(seed.ProjectId, "Đặt vật tư đợt 2", "Nghiệm thu móng");
        var minuteId = minute.GetProperty("id").GetInt32();
        var first = minute.GetProperty("conclusions")[0].GetProperty("id").GetInt32();
        var second = minute.GetProperty("conclusions")[1].GetProperty("id").GetInt32();
        var withTask = await ReadJsonAsync(await PostAsync(TaskUrl(seed.ProjectId, minuteId, first),
            new { assigneeUserId = seed.ArchitectId, confirmerUserId = seed.PmId, dueOn = Day(3) }));
        var url = $"{Path(seed.ProjectId)}/{minuteId}";
        object Edit(string firstText, string secondText, string rowVersion) => new
        {
            meetingDate = Day(0),
            title = "Họp tuần đã sửa",
            conclusions = new[] { new { id = first, text = firstText }, new { id = second, text = secondText } },
            rowVersion,
        };

        using (var locked = await Client.PutAsJsonAsync(url, Edit("Đổi nội dung", "Nghiệm thu móng", Version(withTask))))
        {
            locked.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await locked.Content.ReadAsStringAsync()).Should().Contain("MEETING_CONCLUSION_LOCKED");
        }
        using var saved = await Client.PutAsJsonAsync(url, Edit("Đặt vật tư đợt 2", "Nghiệm thu móng và giằng", Version(withTask)));
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var updated = await ReadJsonAsync(saved);
        updated.GetProperty("title").GetString().Should().Be("Họp tuần đã sửa");
        updated.GetProperty("history")[0].GetProperty("before").GetProperty("conclusions")[1].GetString()
            .Should().Be("Nghiệm thu móng");

        using var stale = await Client.PutAsJsonAsync(url, Edit("Đặt vật tư đợt 2", "Ghi đè", Version(withTask)));
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task PeopleOutsideTheProject_CannotReadOrWrite()
    {
        var seed = await SeedAsync();

        await LoginAsync("SITE_QS");
        using (var hidden = await Client.GetAsync(Path(seed.ProjectId))) hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using (var hidden = await Client.GetAsync($"{Path(seed.ProjectId)}/weekly-summary"))
            hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // A team member without the manage permission reads but does not write.
        await LoginAsync("ARCHITECT");
        (await ReadJsonAsync(await Client.GetAsync(Path(seed.ProjectId)))).GetProperty("canManage").GetBoolean().Should().BeFalse();
        (await PostAsync(Path(seed.ProjectId), Minutes("Không được ghi"), HttpStatusCode.Forbidden)).Dispose();

        // Holding the permission and seeing every Project is not enough without a place on the team.
        await LoginAsync("ADMIN");
        using var refused = await PostAsync(Path(seed.ProjectId), Minutes("Không được ghi"), HttpStatusCode.Forbidden);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("MEETING_NOT_ON_TEAM");
    }

    [Fact]
    public async Task APersonOutsideTheTeam_CannotBeGivenATask()
    {
        var seed = await SeedAsync();
        await LoginAsync("PM");
        var minute = await CreateAsync(seed.ProjectId, "Chốt mẫu gạch");

        using var refused = await PostAsync(
            TaskUrl(seed.ProjectId, minute.GetProperty("id").GetInt32(), minute.GetProperty("conclusions")[0].GetProperty("id").GetInt32()),
            new { assigneeUserId = seed.OutsiderId, confirmerUserId = seed.PmId, dueOn = Day(3) }, HttpStatusCode.BadRequest);

        (await refused.Content.ReadAsStringAsync()).Should().Contain("MEETING_ASSIGNEE_INVALID");
    }

    [Fact]
    public async Task AWeekWithNothingSendsNoNotice_AndOverdueWorkIsReportedOncePerWeek()
    {
        var seed = await SeedAsync();
        await LoginAsync("PM");
        var empty = await ReadJsonAsync(await Client.GetAsync($"{Path(seed.ProjectId)}/weekly-summary"));
        empty.GetProperty("completed").GetArrayLength().Should().Be(0);
        empty.GetProperty("overdue").GetArrayLength().Should().Be(0);
        empty.GetProperty("pendingApprovals").GetArrayLength().Should().Be(0);

        var monday = WeeklySummaryService.MondayOf(DateOnly.FromDateTime(DateTime.UtcNow)).AddDays(7);
        // 03:00 UTC is 10:00 in the default Vietnam time zone, after the default 07:00.
        DateTime At(DateOnly day) => day.ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc);
        await SendAsync(At(monday));
        (await NoticesAsync(seed)).Should().Be(0);

        var minute = await CreateAsync(seed.ProjectId, "Nộp hồ sơ xin phép");
        await ReadJsonAsync(await PostAsync(
            TaskUrl(seed.ProjectId, minute.GetProperty("id").GetInt32(), minute.GetProperty("conclusions")[0].GetProperty("id").GetInt32()),
            new { assigneeUserId = seed.ArchitectId, confirmerUserId = seed.PmId, dueOn = Day(0) }));

        await SendAsync(At(monday));
        (await NoticesAsync(seed)).Should().Be(0, "this week was already judged");
        await SendAsync(At(monday.AddDays(7)));
        await SendAsync(At(monday.AddDays(8)));
        (await NoticesAsync(seed)).Should().Be(1);
    }

    [Fact]
    public async Task ATaskAssignedByATeamMember_IsLedByThePm_KeepsHistory_AndItsConfirmerStaysOrComesFromTheTeam()
    {
        var seed = await SeedAsync();
        await WithDbAsync(async db =>
        {
            var phone = TestDataSeeder.BusinessRolePhonesByCode["DESIGN_MANAGER"];
            var designManager = await db.Users.SingleAsync(x => x.PhoneNumber == phone);
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = seed.ProjectId,
                UserId = designManager.Id,
                Position = "Trưởng nhóm thiết kế",
                StartedAt = DateTime.UtcNow.AddDays(-1),
                CreatedByUserId = seed.PmId,
                UpdatedByUserId = seed.PmId,
            });
            // The PM confirms from another department than the assignee's.
            var architectGroup = (await db.Users.SingleAsync(x => x.Id == seed.ArchitectId)).DepartmentRoleGroupId;
            (await db.Users.SingleAsync(x => x.Id == seed.PmId)).DepartmentRoleGroupId =
                await db.RoleGroups.Where(x => x.Id != architectGroup).Select(x => x.Id).FirstAsync();
            await db.SaveChangesAsync();
        });
        await LoginAsync("DESIGN_MANAGER");
        var (packageId, taskId) = await AssignAsync(seed, "Phát hành mặt đứng", Day(5));

        (await WithDbAsync(db => db.DepartmentWorkPackages.Where(x => x.Id == packageId).Select(x => x.LeadUserId).SingleAsync()))
            .Should().Be(seed.PmId);
        (await WithDbAsync(db => db.DepartmentWorkPackageHistory.Where(x => x.WorkPackageId == packageId)
            .Select(x => x.EntityType + " " + x.Action).ToListAsync())).Should().BeEquivalentTo("Package Created", "Task Created");

        await LoginAsync("PM");
        var task = (await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"))).GetProperty("tasks")[0];
        using (var refused = await UpdateTaskAsync(packageId, task, seed.OutsiderId))
        {
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should().Contain("đội ngũ Dự án");
        }
        using var saved = await UpdateTaskAsync(packageId, task, seed.PmId);
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        (await ReadJsonAsync(saved)).GetProperty("id").GetInt32().Should().Be(taskId);
    }

    [Fact]
    public async Task SiteStaff_TakeTheirMeetingTasks_AndTheSiteCommanderConfirms()
    {
        var seed = await SeedAsync();
        var (qaqcId, commanderId) = await WithDbAsync(async db =>
        {
            var group = await db.RoleGroups.Where(x => x.Code == "CONSTRUCTION").Select(x => x.Id).SingleAsync();
            var ids = new List<int>();
            foreach (var role in new[] { "SITE_QAQC", "SITE_COMMANDER" })
            {
                var phone = TestDataSeeder.BusinessRolePhonesByCode[role];
                var user = await db.Users.SingleAsync(x => x.PhoneNumber == phone);
                user.DepartmentRoleGroupId = group;
                db.OperationalProjectMembers.Add(new OperationalProjectMember
                {
                    OperationalProjectId = seed.ProjectId,
                    UserId = user.Id,
                    Position = role,
                    StartedAt = DateTime.UtcNow.AddDays(-1),
                    CreatedByUserId = seed.PmId,
                    UpdatedByUserId = seed.PmId,
                });
                ids.Add(user.Id);
            }
            await db.SaveChangesAsync();
            return (ids[0], ids[1]);
        });
        await LoginAsync("PM");
        var (packageId, taskId) = await AssignAsync(seed, "Nghiệm thu cốt thép móng", Day(3), qaqcId);
        await AssignAsync(seed, "Dọn mặt bằng tập kết vật tư", Day(3), commanderId);
        var task = (await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"))).GetProperty("tasks")
            .EnumerateArray().Single(x => x.GetProperty("id").GetInt32() == taskId);
        using (var saved = await UpdateTaskAsync(packageId, task, commanderId))
            saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());

        async Task<JsonElement> ReadTaskAsync() =>
            (await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"))).GetProperty("tasks")
                .EnumerateArray().Single(x => x.GetProperty("id").GetInt32() == taskId);

        await LoginAsync("SITE_QAQC");
        using (var request = new HttpRequestMessage(HttpMethod.Put, $"/api/work-packages/{packageId}/tasks/{taskId}/progress")
        {
            Content = JsonContent.Create(new { status = "Completed", progressPercent = 100, rowVersion = Version(await ReadTaskAsync()) }),
        })
        {
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var reported = await Client.SendAsync(request);
            reported.StatusCode.Should().Be(HttpStatusCode.OK, await reported.Content.ReadAsStringAsync());
        }

        await LoginAsync("SITE_COMMANDER");
        var verified = await ReadJsonAsync(await PostAsync($"/api/work-packages/{packageId}/tasks/{taskId}/verify",
            new { confirm = true, rowVersion = Version(await ReadTaskAsync()) }));
        verified.GetProperty("status").GetString().Should().Be("Verified");
    }

    [Fact]
    public async Task CompletedLastWeek_CountsTheSubtask_NotItsParent()
    {
        var seed = await SeedAsync();
        await LoginAsync("PM");
        var (packageId, taskId) = await AssignAsync(seed, "Lắp đặt cốt thép sàn", Day(1));
        var lastWeek = WeeklySummaryService.MondayOf(DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)))
            .AddDays(-5).ToDateTime(new TimeOnly(5, 0), DateTimeKind.Utc);
        var subtaskId = await WithDbAsync(async db =>
        {
            var parent = await db.DepartmentWorkTasks.SingleAsync(x => x.Id == taskId);
            var subtask = new DepartmentWorkTask
            {
                WorkPackageId = packageId,
                ParentTaskId = taskId,
                WbsCode = "BB-01.1",
                Title = "Nghiệm thu cốt thép",
                DepartmentRoleGroupId = parent.DepartmentRoleGroupId,
                AssigneeUserId = seed.ArchitectId,
                Status = WorkTaskStatus.Completed,
                CompletedAt = lastWeek,
                PlannedStart = parent.PlannedStart,
                PlannedEnd = parent.PlannedEnd,
                CreatedByUserId = seed.PmId,
                UpdatedByUserId = seed.PmId,
            };
            db.DepartmentWorkTasks.Add(subtask);
            parent.Status = WorkTaskStatus.Completed;
            parent.CompletedAt = lastWeek;
            await db.SaveChangesAsync();
            return subtask.Id;
        });

        var summary = await ReadJsonAsync(await Client.GetAsync($"{Path(seed.ProjectId)}/weekly-summary"));

        summary.GetProperty("completed").EnumerateArray().Select(x => x.GetProperty("taskId").GetInt32())
            .Should().Equal(subtaskId);
    }

    [Fact]
    public async Task APendingApprovalWithoutTheProjectCode_IsInTheSummaryOfItsProject()
    {
        var seed = await SeedAsync();
        var reviewId = await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(x => x.Id == seed.ProjectId);
            // A design review is listed under the design dossier code, not the Project code.
            var design = new DesignProject
            {
                OperationalProjectId = project.Id,
                ProjectCode = UniqueSlug("DP-BB").ToUpperInvariant(),
                Name = "Thiết kế nhà xưởng",
                CustomerId = project.CustomerId,
                ProjectManagerUserId = seed.ArchitectId,
                CurrentStage = DesignProjectStage.Concept,
            };
            db.DesignProjects.Add(design);
            await db.SaveChangesAsync();
            var review = new DesignReview
            {
                DesignProjectId = design.Id,
                Stage = DesignReviewStage.Concept,
                RevisionNumber = 1,
                Title = "Review nội bộ Concept R01",
                Status = DesignReviewStatus.InternalReview,
                DesignManagerUserId = seed.ArchitectId,
                InternalSubmittedAt = DateTime.UtcNow,
                CreatedByUserId = seed.ArchitectId,
                UpdatedByUserId = seed.ArchitectId,
                Recipients = [new DesignReviewRecipient { UserId = seed.PmId }],
            };
            db.DesignReviews.Add(review);
            await db.SaveChangesAsync();
            return review.Id;
        });
        await LoginAsync("PM");

        var summary = await ReadJsonAsync(await Client.GetAsync($"{Path(seed.ProjectId)}/weekly-summary"));

        summary.GetProperty("pendingApprovals").EnumerateArray().Select(x => x.GetProperty("id").GetInt32())
            .Should().Equal(reviewId);
    }

    [Theory]
    [InlineData("pastDue", "MEETING_DUE_INVALID")]
    [InlineData("samePerson", "MEETING_SAME_PERSON")]
    [InlineData("confirmer", "MEETING_CONFIRMER_INVALID")]
    public async Task ATaskWithAWrongValue_IsRefused(string wrong, string code)
    {
        var seed = await SeedAsync();
        await LoginAsync("PM");
        var minute = await CreateAsync(seed.ProjectId, "Chốt mẫu cửa");
        var body = new
        {
            assigneeUserId = seed.ArchitectId,
            confirmerUserId = wrong switch
            {
                "samePerson" => seed.ArchitectId,
                "confirmer" => seed.OutsiderId,
                _ => seed.PmId,
            },
            dueOn = Day(wrong == "pastDue" ? -1 : 3),
        };

        using var refused = await PostAsync(
            TaskUrl(seed.ProjectId, minute.GetProperty("id").GetInt32(), minute.GetProperty("conclusions")[0].GetProperty("id").GetInt32()),
            body, HttpStatusCode.BadRequest);

        (await refused.Content.ReadAsStringAsync()).Should().Contain(code);
    }

    [Fact]
    public async Task AClosedProject_KeepsItsMinutesReadOnly()
    {
        var seed = await SeedAsync();
        await WithDbAsync(async db =>
        {
            (await db.OperationalProjects.SingleAsync(x => x.Id == seed.ProjectId)).Status = OperationalProjectStatus.Completed;
            await db.SaveChangesAsync();
        });
        await LoginAsync("PM");

        using var refused = await PostAsync(Path(seed.ProjectId), Minutes("Không được ghi"), HttpStatusCode.Conflict);

        (await refused.Content.ReadAsStringAsync()).Should().Contain("MEETING_PROJECT_CLOSED");
        (await ReadJsonAsync(await Client.GetAsync(Path(seed.ProjectId)))).GetProperty("canManage").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task TheSendTime_IsChangedOnlyByAnAdmin_AndMovesTheNotice()
    {
        const string url = "/api/site-settings/weekly-summary-time";
        var seed = await SeedAsync();
        await LoginAsync("PM");
        await AssignAsync(seed, "Nộp bảng khối lượng", Day(0));
        using (var forbidden = await Client.PutAsJsonAsync(url, new { time = "23:00" }))
            forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("ADMIN");
        using (var invalid = await Client.PutAsJsonAsync(url, new { time = "25:00" }))
        {
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await invalid.Content.ReadAsStringAsync()).Should().Contain("WEEKLY_SUMMARY_TIME_INVALID");
        }
        // Three weeks ahead, so the task is overdue and no other test has judged that week.
        var monday = WeeklySummaryService.MondayOf(DateOnly.FromDateTime(DateTime.UtcNow)).AddDays(21)
            .ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc);
        using (var later = await Client.PutAsJsonAsync(url, new { time = "23:00" }))
            later.StatusCode.Should().Be(HttpStatusCode.OK, await later.Content.ReadAsStringAsync());
        await SendAsync(monday);
        (await NoticesAsync(seed)).Should().Be(0, "10:00 is before the saved time");

        using (var earlier = await Client.PutAsJsonAsync(url, new { time = "07:00" }))
            earlier.StatusCode.Should().Be(HttpStatusCode.OK, await earlier.Content.ReadAsStringAsync());
        await SendAsync(monday);
        (await NoticesAsync(seed)).Should().Be(1);
    }

    [Fact]
    public async Task DeletingTheProject_RemovesItsMinutesAndTheirTasks()
    {
        var seed = await SeedAsync();
        await LoginAsync("PM");
        var (packageId, _) = await AssignAsync(seed, "Dọn mặt bằng", Day(2));
        await LoginAsync("SUPER_ADMIN");
        var url = $"/api/operational-projects/{seed.ProjectId}";
        var project = await ReadJsonAsync(await Client.GetAsync(url));
        var impact = await ReadJsonAsync(await Client.GetAsync($"{url}/deletion-impact"));
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "operations.meetingMinutes" &&
            item.GetProperty("action").GetString() == "Delete" &&
            item.GetProperty("count").GetInt32() == 1);

        using var request = new HttpRequestMessage(HttpMethod.Delete, url)
        {
            Content = JsonContent.Create(new
            {
                planToken = impact.GetProperty("planToken").GetString(),
                confirmation = impact.GetProperty("requiredConfirmation").GetString(),
                rowVersion = Version(project),
            }),
        };
        request.Headers.IfMatch.ParseAdd($"\"{Version(project)}\"");
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var deleted = await Client.SendAsync(request);

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent, await deleted.Content.ReadAsStringAsync());
        (await WithDbAsync(db => db.ProjectMeetingMinutes.AnyAsync(x => x.OperationalProjectId == seed.ProjectId)))
            .Should().BeFalse();
        (await WithDbAsync(db => db.DepartmentWorkTasks.AnyAsync(x => x.WorkPackageId == packageId))).Should().BeFalse();
    }

    [Fact]
    public async Task WithAReleasedSchedule_TheTaskNeedsAWbsItem_AndAReasonWhenItEndsAfterIt()
    {
        var seed = await SeedAsync();
        var today = DateOnly.Parse(Day(0));
        var node = await WithDbAsync(db => ScheduleFrameFixture.PublishAsync(
            db, seed.ProjectId, seed.PmId, today.AddDays(-5), today.AddDays(5)));
        await LoginAsync("PM");
        var minute = await CreateAsync(seed.ProjectId, "Ép cọc đại trà");
        var url = TaskUrl(seed.ProjectId, minute.GetProperty("id").GetInt32(),
            minute.GetProperty("conclusions")[0].GetProperty("id").GetInt32());
        object Body(Guid? projectScheduleNodeId, string? scheduleOverrunReason = null) => new
        {
            assigneeUserId = seed.ArchitectId,
            confirmerUserId = seed.PmId,
            dueOn = Day(7),
            projectScheduleNodeId,
            scheduleOverrunReason,
        };

        var noItem = await PostAsync(url, Body(null), HttpStatusCode.BadRequest);
        (await noItem.Content.ReadAsStringAsync()).Should().Contain("MEETING_SCHEDULE_ITEM_INVALID");
        var noReason = await PostAsync(url, Body(node), HttpStatusCode.BadRequest);
        (await noReason.Content.ReadAsStringAsync()).Should().Contain("SCHEDULE_OVERRUN_REASON_REQUIRED");
        await PostAsync(url, Body(node, "Chờ máy ép cọc về công trường"));

        (await WithDbAsync(db => db.DepartmentWorkTasks.SingleAsync(x => x.WorkPackage.OperationalProjectId == seed.ProjectId)))
            .ProjectScheduleNodeId.Should().Be(node);
    }

    private async Task<(int PackageId, int TaskId)> AssignAsync(
        Seed seed, string conclusion, string dueOn, int? assigneeUserId = null)
    {
        var minute = await CreateAsync(seed.ProjectId, conclusion);
        var response = await ReadJsonAsync(await PostAsync(
            TaskUrl(seed.ProjectId, minute.GetProperty("id").GetInt32(), minute.GetProperty("conclusions")[0].GetProperty("id").GetInt32()),
            new { assigneeUserId = assigneeUserId ?? seed.ArchitectId, confirmerUserId = seed.PmId, dueOn }));
        var task = response.GetProperty("conclusions")[0].GetProperty("task");
        return (task.GetProperty("workPackageId").GetInt32(), task.GetProperty("taskId").GetInt32());
    }

    private async Task<HttpResponseMessage> UpdateTaskAsync(int packageId, JsonElement task, int approverUserId)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Put, $"/api/work-packages/{packageId}/tasks/{task.GetProperty("id").GetInt32()}")
        {
            Content = JsonContent.Create(new
            {
                wbsCode = task.GetProperty("wbsCode").GetString(),
                title = "Phát hành mặt đứng đã sửa",
                assigneeUserId = task.GetProperty("assigneeUserId").GetInt32(),
                approverUserId,
                plannedStart = task.GetProperty("plannedStart").GetString(),
                plannedEnd = task.GetProperty("plannedEnd").GetString(),
                rowVersion = Version(task),
            }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private sealed record Seed(int ProjectId, int PmId, int ArchitectId, int OutsiderId);

    private Task<Seed> SeedAsync() => WithDbAsync(async db =>
    {
        Task<ApplicationUser> UserAsync(string role)
        {
            var phone = TestDataSeeder.BusinessRolePhonesByCode[role];
            return db.Users.SingleAsync(x => x.PhoneNumber == phone);
        }
        var pm = await UserAsync("PM");
        var architect = await UserAsync("ARCHITECT");
        var outsider = await UserAsync("SITE_QS");
        // A work task needs the department group of its people, which a business user has in the real data.
        var groupId = await db.RoleGroups.Select(x => x.Id).FirstAsync();
        pm.DepartmentRoleGroupId ??= groupId;
        architect.DepartmentRoleGroupId ??= groupId;
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-BB").ToUpperInvariant(),
            Name = "Nhà xưởng họp tuần",
            Customer = new Customer
            {
                Name = "Meeting customer",
                Type = CustomerType.Company,
                SourceCode = "referral",
                Contacts = [new() { FullName = "Meeting contact", Phone = "0912345678", IsPrimary = true }],
            },
            ProjectManagerUserId = pm.Id,
            Status = OperationalProjectStatus.Active,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = architect.Id,
            Position = "Kiến trúc sư",
            StartedAt = DateTime.UtcNow.AddDays(-1),
            CreatedByUserId = pm.Id,
            UpdatedByUserId = pm.Id,
        });
        await db.SaveChangesAsync();
        return new Seed(project.Id, pm.Id, architect.Id, outsider.Id);
    });

    private async Task SendAsync(DateTime utcNow)
    {
        using var scope = Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IWeeklySummaryService>().SendDueAsync(utcNow);
    }

    private Task<int> NoticesAsync(Seed seed) => WithDbAsync(db => db.Notifications.CountAsync(x =>
        x.UserId == seed.PmId && x.TemplateCode == WeeklySummaryService.TemplateCode && x.RefEntityId == seed.ProjectId));

    private static string Path(int projectId) => $"/api/operational-projects/{projectId}/meetings";

    private static string TaskUrl(int projectId, int minuteId, int conclusionId) =>
        $"{Path(projectId)}/{minuteId}/conclusions/{conclusionId}/task";

    private static string Day(int offset) => DateTime.UtcNow.AddHours(7).AddDays(offset).ToString("yyyy-MM-dd");

    private static string Version(JsonElement json) => json.GetProperty("rowVersion").GetString()!;

    private static object Minutes(params string[] conclusions) => new
    {
        meetingDate = Day(0),
        title = "Họp tuần công trường",
        attendees = "PM, kiến trúc sư",
        conclusions = conclusions.Select(text => new { text }).ToArray(),
    };

    private async Task<JsonElement> CreateAsync(int projectId, params string[] conclusions) =>
        await ReadJsonAsync(await PostAsync(Path(projectId), Minutes(conclusions)));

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
}
