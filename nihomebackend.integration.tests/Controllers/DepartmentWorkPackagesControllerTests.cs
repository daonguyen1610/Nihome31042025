using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class DepartmentWorkPackagesControllerTests(NihomeWebApplicationFactory factory)
    : IntegrationTestBase(factory)
{
    [Fact]
    public async Task List_WithoutAuthentication_IsUnauthorized()
    {
        (await Client.GetAsync("/api/work-packages")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Client.GetAsync("/api/work-packages/departments")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Departments_WithoutViewPermission_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsCustomerAsync);
        (await Client.GetAsync("/api/work-packages/departments")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TaskLifecycle_WithoutItsOwnRights_IsForbidden()
    {
        // Site staff update progress, but hold none of archive, restore and purge.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_QAQC"));
        const string task = "/api/work-packages/1/tasks/1";
        var body = new { rowVersion = Convert.ToBase64String(new byte[8]) };

        (await SendAsync(HttpMethod.Delete, task, body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Post, $"{task}/restore", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync($"{task}/deletion-impact")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Delete, $"{task}/permanent", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task StaffRole_CanViewButCannotLoadAssignmentOptionsOrCreateInternalPackage()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ARCHITECT"));

        (await Client.GetAsync("/api/work-packages")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.GetAsync("/api/work-packages/options")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var departmentsResponse = await Client.GetAsync("/api/work-packages/departments");
        departmentsResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var departments = await ReadJsonAsync(departmentsResponse);
        departments.EnumerateArray().Should().NotBeEmpty();
        foreach (var department in departments.EnumerateArray())
        {
            department.TryGetProperty("labelKey", out _).Should().BeTrue();
            department.TryGetProperty("users", out _).Should().BeFalse();
            department.TryGetProperty("vendors", out _).Should().BeFalse();
            department.TryGetProperty("baselinePermissions", out _).Should().BeFalse();
        }
        var create = await SendAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Internal",
            name = "Nhân viên tự tạo nhóm nội bộ",
            departmentRoleGroupId = 1,
            leadUserId = 1,
        });
        create.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GeneralProjectPackage_CanBeAssignedToAnyActiveDepartment()
    {
        var seed = await SeedProjectScopeAsync();
        var receiving = await WithDbAsync(async db => await db.Users.AsNoTracking()
            .Where(user => user.IsActive && user.RoleEntity != null && user.RoleEntity.IsActive &&
                user.RoleEntity.RoleGroup != null && user.RoleEntity.RoleGroup.IsActive &&
                user.RoleEntity.RoleGroup.Code != "PROCUREMENT" && user.RoleEntity.RoleGroup.Code != "FINANCE" &&
                user.RoleEntity.RolePermissions.Any(permission => permission.Permission.IsActive &&
                    permission.Permission.Module == "work.packages" && permission.Permission.Action == "assign"))
            .Select(user => new { GroupId = user.RoleEntity!.RoleGroupId, LeadId = user.Id })
            .FirstAsync());

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var response = await SendAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Project",
            purpose = "General",
            name = "Phối hợp hồ sơ dự án NICON",
            operationalProjectId = seed.ProjectId,
            departmentRoleGroupId = receiving.GroupId,
            leadUserId = receiving.LeadId,
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var package = await ReadJsonAsync(response);
        package.GetProperty("departmentRoleGroupId").GetInt32().Should().Be(receiving.GroupId);
        package.GetProperty("operationalProjectId").GetInt32().Should().Be(seed.ProjectId);
    }

    [Fact]
    public async Task CompletingParent_RequiresConfirmationAndCompletesItsOpenSubtasks()
    {
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var packageResponse = await SendAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Project",
            purpose = "General",
            name = "Rà soát điều kiện hợp đồng dự án NICON",
            operationalProjectId = seed.ProjectId,
            departmentRoleGroupId = seed.DepartmentGroupId,
            leadUserId = seed.DepartmentLeadId,
        });
        packageResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var package = await ReadJsonAsync(packageResponse);
        var packageId = package.GetProperty("id").GetInt32();

        async Task<System.Text.Json.JsonElement> AddTaskAsync(string wbs, string title, int? parentId = null)
        {
            var response = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
            {
                parentTaskId = parentId,
                wbsCode = wbs,
                title,
                assigneeUserId = seed.DepartmentStaffId,
                approverUserId = seed.DepartmentLeadId,
                plannedStart = "2026-11-23T00:00:00Z",
                plannedEnd = "2026-11-25T00:00:00Z",
            });
            response.StatusCode.Should().Be(HttpStatusCode.Created);
            return await ReadJsonAsync(response);
        }

        var parent = await AddTaskAsync("FIN-01", "Rà soát điều kiện thanh toán");
        var child = await AddTaskAsync("FIN-01.1", "Đối chiếu điều khoản thanh toán", parent.GetProperty("id").GetInt32());
        var invalidHierarchyDependency = await SendAsync(HttpMethod.Post,
            $"/api/work-packages/{packageId}/tasks", new
            {
                parentTaskId = parent.GetProperty("id").GetInt32(),
                wbsCode = "FIN-01.2",
                title = "Kiểm tra điều khoản bảo lãnh",
                assigneeUserId = seed.DepartmentStaffId,
                approverUserId = seed.DepartmentLeadId,
                plannedStart = "2026-11-23T00:00:00Z",
                plannedEnd = "2026-11-25T00:00:00Z",
                predecessorTaskIds = new[] { parent.GetProperty("id").GetInt32() },
            });
        invalidHierarchyDependency.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(invalidHierarchyDependency)).GetProperty("code").GetString()
            .Should().Be("WORK_TASK_HIERARCHY_DEPENDENCY_INVALID");
        package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        parent = package.GetProperty("tasks").EnumerateArray().Single(item =>
            item.GetProperty("id").GetInt32() == parent.GetProperty("id").GetInt32());
        var active = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}", new
        {
            name = package.GetProperty("name").GetString(),
            status = "Active",
            rowVersion = package.GetProperty("rowVersion").GetString(),
        }, package.GetProperty("rowVersion").GetString());
        active.StatusCode.Should().Be(HttpStatusCode.OK);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        var startedChild = await SendAsync(HttpMethod.Put,
            $"/api/work-packages/{packageId}/tasks/{child.GetProperty("id").GetInt32()}/progress", new
            {
                status = "InProgress",
                progressPercent = 25,
                rowVersion = child.GetProperty("rowVersion").GetString(),
            }, child.GetProperty("rowVersion").GetString());
        startedChild.StatusCode.Should().Be(HttpStatusCode.OK);
        package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        parent = package.GetProperty("tasks").EnumerateArray().Single(item =>
            item.GetProperty("id").GetInt32() == parent.GetProperty("id").GetInt32());
        var missingConfirmation = await SendAsync(HttpMethod.Put,
            $"/api/work-packages/{packageId}/tasks/{parent.GetProperty("id").GetInt32()}/progress", new
            {
                status = "Completed",
                progressPercent = 100,
                rowVersion = parent.GetProperty("rowVersion").GetString(),
            }, parent.GetProperty("rowVersion").GetString());
        missingConfirmation.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var missingConfirmationBody = await ReadJsonAsync(missingConfirmation);
        missingConfirmationBody.GetProperty("code").GetString()
            .Should().Be("WORK_TASK_SUBTASK_CONFIRMATION_REQUIRED");

        var completed = await SendAsync(HttpMethod.Put,
            $"/api/work-packages/{packageId}/tasks/{parent.GetProperty("id").GetInt32()}/progress", new
            {
                status = "Completed",
                progressPercent = 100,
                confirmSubtasksCompletion = true,
                rowVersion = parent.GetProperty("rowVersion").GetString(),
            }, parent.GetProperty("rowVersion").GetString());
        completed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(completed)).GetProperty("status").GetString().Should().Be("Completed");
        var saved = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        var tasks = saved.GetProperty("tasks").EnumerateArray().ToDictionary(item => item.GetProperty("id").GetInt32());
        tasks[child.GetProperty("id").GetInt32()].GetProperty("status").GetString().Should().Be("Completed");
        tasks[parent.GetProperty("id").GetInt32()].GetProperty("canComplete").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task DisablingParentTask_DisablesRestoresAndCanPermanentlyDeleteItsSubtree()
    {
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var packageResponse = await SendAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Project",
            purpose = "General",
            name = "Rà soát điều kiện thanh toán dự án NICON",
            operationalProjectId = seed.ProjectId,
            departmentRoleGroupId = seed.DepartmentGroupId,
            leadUserId = seed.DepartmentLeadId,
        });
        packageResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var packageId = (await ReadJsonAsync(packageResponse)).GetProperty("id").GetInt32();

        async Task<System.Text.Json.JsonElement> AddTaskAsync(string wbs, string title, int? parentId = null)
        {
            var response = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
            {
                parentTaskId = parentId,
                wbsCode = wbs,
                title,
                assigneeUserId = seed.DepartmentStaffId,
                approverUserId = seed.DepartmentLeadId,
                plannedStart = "2026-11-23T00:00:00Z",
                plannedEnd = "2026-11-25T00:00:00Z",
            });
            response.StatusCode.Should().Be(HttpStatusCode.Created);
            return await ReadJsonAsync(response);
        }

        var parent = await AddTaskAsync("FIN-20", "Rà soát điều kiện thanh toán");
        var child = await AddTaskAsync("FIN-20.1", "Đối chiếu điều khoản", parent.GetProperty("id").GetInt32());
        var taskId = parent.GetProperty("id").GetInt32();
        var childId = child.GetProperty("id").GetInt32();
        var details = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        parent = details.GetProperty("tasks").EnumerateArray().Single(item => item.GetProperty("id").GetInt32() == taskId);
        var disabled = await SendAsync(HttpMethod.Delete, $"/api/work-packages/{packageId}/tasks/{taskId}", new
        {
            rowVersion = parent.GetProperty("rowVersion").GetString(),
        }, parent.GetProperty("rowVersion").GetString());
        disabled.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await WithDbAsync(async db =>
        {
            (await db.DepartmentWorkTasks.Where(item => item.Id == taskId || item.Id == childId)
                .AllAsync(item => item.Status == WorkTaskStatus.Disabled && item.DisabledRootTaskId == taskId)).Should().BeTrue();
        });

        var disabledDetails = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        parent = disabledDetails.GetProperty("tasks").EnumerateArray().Single(item => item.GetProperty("id").GetInt32() == taskId);
        var restored = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks/{taskId}/restore", new
        {
            rowVersion = parent.GetProperty("rowVersion").GetString(),
        }, parent.GetProperty("rowVersion").GetString());
        restored.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await WithDbAsync(async db =>
        {
            (await db.DepartmentWorkTasks.Where(item => item.Id == taskId || item.Id == childId)
                .AllAsync(item => item.Status == WorkTaskStatus.Planned && item.DisabledAt == null)).Should().BeTrue();
        });

        details = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        parent = details.GetProperty("tasks").EnumerateArray().Single(item => item.GetProperty("id").GetInt32() == taskId);
        disabled = await SendAsync(HttpMethod.Delete, $"/api/work-packages/{packageId}/tasks/{taskId}", new
        {
            rowVersion = parent.GetProperty("rowVersion").GetString(),
        }, parent.GetProperty("rowVersion").GetString());
        disabled.StatusCode.Should().Be(HttpStatusCode.NoContent);
        disabledDetails = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        parent = disabledDetails.GetProperty("tasks").EnumerateArray().Single(item => item.GetProperty("id").GetInt32() == taskId);
        var (attachmentId, permitId) = await WithDbAsync(async db =>
        {
            var attachment = new DepartmentWorkTaskAttachment
            {
                WorkTaskId = childId,
                Path = $"/files/business-documents/work-tasks/{Guid.NewGuid():N}.pdf",
                OriginalFileName = "bien-ban-doi-chieu.pdf",
                FileSize = 100,
                ContentType = "application/pdf",
                CreatedByUserId = seed.DepartmentStaffId,
            };
            var permit = new PermitChecklistItem
            {
                OperationalProjectId = seed.ProjectId,
                WorkTaskId = childId,
                PermitTypeCode = "building-permit",
            };
            db.AddRange(attachment, permit);
            await db.SaveChangesAsync();
            return (attachment.Id, permit.Id);
        });
        var impactResponse = await Client.GetAsync(
            $"/api/work-packages/{packageId}/tasks/{taskId}/deletion-impact");
        impactResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var impact = await ReadJsonAsync(impactResponse);
        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        impact.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("key").GetString() == "workTasks.descendants")
            .GetProperty("count").GetInt32().Should().Be(2);
        var attachmentItem = impact.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("key").GetString() == "workTasks.attachmentFiles");
        attachmentItem.GetProperty("action").GetString().Should().Be("Delete");
        attachmentItem.GetProperty("count").GetInt32().Should().Be(1);

        async Task<HttpResponseMessage> DeletePermanentlyAsync(
            string? confirmation, string? planToken, string? rowVersion) =>
            await SendAsync(HttpMethod.Delete,
                $"/api/work-packages/{packageId}/tasks/{taskId}/permanent",
                new { confirmation, planToken, rowVersion }, rowVersion);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync($"/api/work-packages/{packageId}/tasks/{taskId}/deletion-impact"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await DeletePermanentlyAsync(
            impact.GetProperty("requiredConfirmation").GetString(),
            impact.GetProperty("planToken").GetString(),
            parent.GetProperty("rowVersion").GetString())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));

        await WithDbAsync(async db =>
        {
            db.DepartmentWorkTaskCcUsers.Add(new DepartmentWorkTaskCc
            {
                WorkTaskId = childId,
                UserId = seed.DepartmentLeadId,
            });
            await db.SaveChangesAsync();
        });
        var stalePlan = await DeletePermanentlyAsync(
            impact.GetProperty("requiredConfirmation").GetString(),
            impact.GetProperty("planToken").GetString(),
            parent.GetProperty("rowVersion").GetString());
        stalePlan.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await WithDbAsync(db => db.DepartmentWorkTasks.CountAsync(item => item.Id == taskId || item.Id == childId)))
            .Should().Be(2);

        impact = await ReadJsonAsync(await Client.GetAsync(
            $"/api/work-packages/{packageId}/tasks/{taskId}/deletion-impact"));
        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        disabledDetails = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        parent = disabledDetails.GetProperty("tasks").EnumerateArray()
            .Single(item => item.GetProperty("id").GetInt32() == taskId);
        var wrongConfirmation = await DeletePermanentlyAsync("WRONG",
            impact.GetProperty("planToken").GetString(), parent.GetProperty("rowVersion").GetString());
        wrongConfirmation.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DeletePermanentlyAsync(
            impact.GetProperty("requiredConfirmation").GetString(),
            impact.GetProperty("planToken").GetString(), null))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await WithDbAsync(async db =>
        {
            (await db.DepartmentWorkTasks.CountAsync(item => item.Id == taskId || item.Id == childId))
                .Should().Be(2);
            (await db.DepartmentWorkTasks.Where(item => item.Id == taskId || item.Id == childId)
                .AllAsync(item => item.Status == WorkTaskStatus.Disabled)).Should().BeTrue();
            (await db.DepartmentWorkTaskAttachments.AnyAsync(item => item.Id == attachmentId)).Should().BeTrue();
            (await db.DepartmentWorkTaskCcUsers.AnyAsync(item => item.WorkTaskId == childId)).Should().BeTrue();
            (await db.PermitChecklistItems.Where(item => item.Id == permitId)
                .Select(item => item.WorkTaskId).SingleAsync()).Should().Be(childId);
        });

        disabledDetails = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        parent = disabledDetails.GetProperty("tasks").EnumerateArray()
            .Single(item => item.GetProperty("id").GetInt32() == taskId);
        var deleted = await DeletePermanentlyAsync(
            impact.GetProperty("requiredConfirmation").GetString(),
            impact.GetProperty("planToken").GetString(),
            parent.GetProperty("rowVersion").GetString());
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await WithDbAsync(async db =>
        {
            (await db.DepartmentWorkTasks.AnyAsync(item => item.Id == taskId || item.Id == childId))
                .Should().BeFalse();
            (await db.DepartmentWorkTaskAttachments.AnyAsync(item => item.Id == attachmentId)).Should().BeFalse();
            (await db.DepartmentWorkTaskCcUsers.AnyAsync(item => item.WorkTaskId == childId)).Should().BeFalse();
            (await db.PermitChecklistItems.Where(item => item.Id == permitId)
                .Select(item => item.WorkTaskId).SingleAsync()).Should().BeNull();
            (await db.DepartmentWorkPackages.AnyAsync(item => item.Id == packageId)).Should().BeTrue();
        });
    }

    [Fact]
    public async Task TaskAttachments_FollowTheWorkTaskFileLimitSetInSettings()
    {
        const string settingsPath = "/api/site-settings/upload-limits/workTasks";
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var original = (await ReadJsonAsync(await Client.GetAsync(settingsPath)))
            .GetProperty("maxFileSizeMb").GetInt32();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var packageResponse = await SendAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Project",
            purpose = "General",
            name = "Hồ sơ bản vẽ hoàn công điện nhà xưởng",
            operationalProjectId = seed.ProjectId,
            departmentRoleGroupId = seed.DepartmentGroupId,
            leadUserId = seed.DepartmentLeadId,
        });
        packageResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var packageId = (await ReadJsonAsync(packageResponse)).GetProperty("id").GetInt32();
        var taskResponse = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
        {
            wbsCode = "MEP-02",
            title = "Nộp bản vẽ hoàn công tủ điện",
            assigneeUserId = seed.DepartmentStaffId,
            approverUserId = seed.DepartmentLeadId,
            plannedStart = "2026-10-12T00:00:00Z",
            plannedEnd = "2026-10-30T00:00:00Z",
            ccUserIds = Array.Empty<int>(),
            predecessorTaskIds = Array.Empty<int>(),
        });
        taskResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var taskId = (await ReadJsonAsync(taskResponse)).GetProperty("id").GetInt32();
        async Task<HttpResponseMessage> Upload(int megabytes)
        {
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(new byte[megabytes * 1024 * 1024]), "file", "ban-ve-hoan-cong.pdf");
            using var request = new HttpRequestMessage(HttpMethod.Post,
                $"/api/work-packages/{packageId}/tasks/{taskId}/attachments")
            { Content = form };
            request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString("N"));
            return await Client.SendAsync(request);
        }
        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 1 })).EnsureSuccessStatusCode();

            // The assignee uploads without settings permission but must know the limit.
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
            (await ReadJsonAsync(await Client.GetAsync(settingsPath)))
                .GetProperty("maxFileSizeMb").GetInt32().Should().Be(1);
            var refused = await Upload(2);
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should()
                .Contain("ban-ve-hoan-cong.pdf").And.Contain("vượt giới hạn 1 MB");

            // Raised in Settings, a file above the old fixed 20 MB is accepted.
            await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 30 })).EnsureSuccessStatusCode();
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
            var accepted = await Upload(21);
            accepted.StatusCode.Should().Be(HttpStatusCode.Created, await accepted.Content.ReadAsStringAsync());
        }
        finally
        {
            await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = original })).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task TaskAttachments_RequireScope_StayPrivate_AndPackageDeleteRemovesTheirFiles()
    {
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var packageResponse = await SendAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Project",
            purpose = "General",
            name = "Hồ sơ giao việc lắp đặt điện nhà máy",
            operationalProjectId = seed.ProjectId,
            departmentRoleGroupId = seed.DepartmentGroupId,
            leadUserId = seed.DepartmentLeadId,
        });
        packageResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var packageId = (await ReadJsonAsync(packageResponse)).GetProperty("id").GetInt32();
        var taskResponse = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
        {
            wbsCode = "MEP-01",
            title = "Tập hợp bản vẽ và biên bản vật tư điện",
            assigneeUserId = seed.DepartmentStaffId,
            approverUserId = seed.DepartmentLeadId,
            plannedStart = "2026-10-12T00:00:00Z",
            plannedEnd = "2026-10-30T00:00:00Z",
            ccUserIds = Array.Empty<int>(),
            predecessorTaskIds = Array.Empty<int>(),
        });
        taskResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var taskId = (await ReadJsonAsync(taskResponse)).GetProperty("id").GetInt32();
        var path = $"/api/work-packages/{packageId}/tasks/{taskId}/attachments";

        async Task<HttpResponseMessage> Upload(string name, string contents, string key)
        {
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(contents)), "file", name);
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = form };
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
            return await Client.SendAsync(request);
        }

        var key = Guid.NewGuid().ToString("N");
        var first = await Upload("ban-ve-dien.pdf", "NICON MEP drawing", key);
        first.StatusCode.Should().Be(HttpStatusCode.Created);
        var firstId = (await ReadJsonAsync(first)).GetProperty("id").GetInt64();
        var replay = await Upload("ban-ve-dien.pdf", "NICON MEP drawing", key);
        replay.StatusCode.Should().Be(HttpStatusCode.Created);
        replay.Headers.Contains("Idempotency-Replayed").Should().BeTrue();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        var second = await Upload("bien-ban-vat-tu.xlsx", "NICON material record", Guid.NewGuid().ToString("N"));
        second.StatusCode.Should().Be(HttpStatusCode.Created);
        var secondId = (await ReadJsonAsync(second)).GetProperty("id").GetInt64();
        var listed = await ReadJsonAsync(await Client.GetAsync(path));
        listed.GetArrayLength().Should().Be(2);
        (await Client.GetAsync($"{path}/{firstId}/content")).StatusCode.Should().Be(HttpStatusCode.OK);
        // The assignee may remove an attachment while the package is still open.
        (await Client.DeleteAsync($"{path}/{secondId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Client.GetAsync($"{path}/{secondId}/content")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsCustomerAsync);
        (await Client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync($"{path}/{firstId}/content")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var storedPath = await WithDbAsync(db => db.DepartmentWorkTaskAttachments.AsNoTracking()
            .Where(item => item.Id == firstId).Select(item => item.Path).SingleAsync());
        (await Client.GetAsync(storedPath)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        string fullPath;
        using (var scope = Factory.Services.CreateScope())
        {
            var environment = scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>();
            fullPath = Path.Combine(environment.ContentRootPath, "wwwroot",
                storedPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        }
        File.Exists(fullPath).Should().BeTrue();
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}/deletion-impact"));
        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        (await Upload("invalid.exe", "not an accepted business file", Guid.NewGuid().ToString("N")))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.DepartmentWorkTaskAttachments.CountAsync(item => item.WorkTaskId == taskId)))
            .Should().Be(2);

        var beforeCancel = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        var cancel = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}", new
        {
            name = beforeCancel.GetProperty("name").GetString(),
            status = "Cancelled",
            rowVersion = beforeCancel.GetProperty("rowVersion").GetString(),
        });
        cancel.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Upload("too-late.pdf", "late evidence", Guid.NewGuid().ToString("N")))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.DeleteAsync($"{path}/{firstId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));

        impact = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}/deletion-impact"));
        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        var current = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        var deleted = await SendAsync(HttpMethod.Delete, $"/api/work-packages/{packageId}", new
        {
            planToken = impact.GetProperty("planToken").GetString(),
            confirmation = impact.GetProperty("requiredConfirmation").GetString(),
            rowVersion = current.GetProperty("rowVersion").GetString(),
        });
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.DepartmentWorkTaskAttachments.AnyAsync(item => item.WorkTaskId == taskId)))
            .Should().BeFalse();
        File.Exists(fullPath).Should().BeFalse();
    }

    // NICON 19/11/2026, answer 1: work belongs to the project (PJ) and its
    // phase, never to a contract; only money records carry a contract number.
    [Fact]
    public async Task WorkPackages_AreFiledUnderTheProject_NeverUnderAContract()
    {
        var seed = await SeedProjectScopeAsync();
        var (contractId, legacyId) = await WithDbAsync(async db =>
        {
            var customerId = await db.OperationalProjects.Where(item => item.Id == seed.ProjectId)
                .Select(item => item.CustomerId).SingleAsync();
            var contract = new Contract
            {
                ContractNumber = $"HD-WORK-{Guid.NewGuid():N}"[..20],
                CustomerId = customerId,
                OperationalProjectId = seed.ProjectId,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            // A package linked to a contract before this rule.
            var legacy = new DepartmentWorkPackage
            {
                Code = $"WP-LEGACY-{Guid.NewGuid():N}"[..20],
                Kind = WorkPackageKind.Project,
                Name = "Kế hoạch vật tư theo hợp đồng",
                OperationalProjectId = seed.ProjectId,
                ContractId = contract.Id,
                DepartmentRoleGroupId = seed.DepartmentGroupId,
                LeadUserId = seed.DepartmentLeadId,
                CreatedByUserId = seed.DepartmentLeadId,
                UpdatedByUserId = seed.DepartmentLeadId,
            };
            db.DepartmentWorkPackages.Add(legacy);
            await db.SaveChangesAsync();
            return (contract.Id, legacy.Id);
        });
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));

        foreach (var kind in new[] { "Contract", "Project" })
        {
            var linked = await SendAsync(HttpMethod.Post, "/api/work-packages", new
            {
                kind,
                name = "Điều phối thi công theo hợp đồng",
                operationalProjectId = seed.ProjectId,
                contractId,
                departmentRoleGroupId = seed.DepartmentGroupId,
                leadUserId = seed.DepartmentLeadId,
            });
            linked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await linked.Content.ReadAsStringAsync()).Should().Contain("không gắn với hợp đồng");
        }

        var projectList = await ReadJsonAsync(await Client.GetAsync(
            $"/api/work-packages?kind=Project&operationalProjectId={seed.ProjectId}"));
        projectList.GetProperty("totalCount").GetInt32().Should().Be(1);
        var legacy = projectList.GetProperty("items")[0];
        legacy.GetProperty("id").GetInt32().Should().Be(legacyId);
        legacy.GetProperty("kind").GetString().Should().Be("Project");
        // Old links to the contract list still land on the project list.
        var oldLink = await ReadJsonAsync(await Client.GetAsync(
            $"/api/work-packages?kind=Contract&operationalProjectId={seed.ProjectId}"));
        oldLink.GetProperty("totalCount").GetInt32().Should().Be(1);

        // Saving the old package clears its contract link.
        var saved = await SendAsync(HttpMethod.Put, $"/api/work-packages/{legacyId}", new
        {
            name = legacy.GetProperty("name").GetString(),
            status = "Planned",
            rowVersion = legacy.GetProperty("rowVersion").GetString(),
        }, legacy.GetProperty("rowVersion").GetString());
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        (await WithDbAsync(db => db.DepartmentWorkPackages.Where(item => item.Id == legacyId)
            .Select(item => item.ContractId).SingleAsync())).Should().BeNull();

        var savedJson = await ReadJsonAsync(saved);
        var relinked = await SendAsync(HttpMethod.Put, $"/api/work-packages/{legacyId}", new
        {
            name = savedJson.GetProperty("name").GetString(),
            status = "Planned",
            contractId,
            rowVersion = savedJson.GetProperty("rowVersion").GetString(),
        }, savedJson.GetProperty("rowVersion").GetString());
        relinked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Subtasks_RollUpProgressAndVerificationThroughMultipleLevels()
    {
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var packageResponse = await SendAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Project",
            name = "Lập kế hoạch cung ứng cho nhà máy linh kiện",
            operationalProjectId = seed.ProjectId,
            departmentRoleGroupId = seed.DepartmentGroupId,
            leadUserId = seed.DepartmentLeadId,
        });
        packageResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var workPackage = await ReadJsonAsync(packageResponse);
        var packageId = workPackage.GetProperty("id").GetInt32();

        async Task<System.Text.Json.JsonElement> AddTaskAsync(string wbs, string title, int? parentId = null)
        {
            var response = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
            {
                parentTaskId = parentId,
                wbsCode = wbs,
                title,
                assigneeUserId = seed.DepartmentStaffId,
                approverUserId = seed.DepartmentLeadId,
                plannedStart = "2026-10-12T00:00:00Z",
                plannedEnd = "2026-10-30T00:00:00Z",
            });
            response.StatusCode.Should().Be(HttpStatusCode.Created);
            return await ReadJsonAsync(response);
        }

        var parent = await AddTaskAsync("SUP-01", "Điều phối vật tư nhà máy");
        var duplicateWbs = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
        {
            wbsCode = "sup-01",
            title = "Mã trùng khác kiểu chữ",
            assigneeUserId = seed.DepartmentStaffId,
            approverUserId = seed.DepartmentLeadId,
            plannedStart = "2026-10-12T00:00:00Z",
            plannedEnd = "2026-10-30T00:00:00Z",
        });
        duplicateWbs.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.DepartmentWorkTasks.CountAsync(task => task.WorkPackageId == packageId)))
            .Should().Be(1);

        var missingParent = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
        {
            parentTaskId = int.MaxValue,
            wbsCode = "SUP-MISSING",
            title = "Không có công việc cha trong nhóm",
            assigneeUserId = seed.DepartmentStaffId,
            approverUserId = seed.DepartmentLeadId,
            plannedStart = "2026-10-12T00:00:00Z",
            plannedEnd = "2026-10-30T00:00:00Z",
        });
        missingParent.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var child = await AddTaskAsync("SUP-01.1", "Lập danh mục vật tư", parent.GetProperty("id").GetInt32());
        var leaf = await AddTaskAsync("SUP-01.1.1", "Kiểm tra danh mục vật tư", child.GetProperty("id").GetInt32());
        var sibling = await AddTaskAsync("SUP-01.2", "Đối chiếu tồn kho", parent.GetProperty("id").GetInt32());
        workPackage = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        workPackage.GetProperty("tasks").GetArrayLength().Should().Be(4);
        workPackage.GetProperty("progressPercent").GetInt32().Should().Be(0);
        var activated = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}", new
        {
            name = workPackage.GetProperty("name").GetString(),
            status = "Active",
            rowVersion = workPackage.GetProperty("rowVersion").GetString(),
        }, workPackage.GetProperty("rowVersion").GetString());
        activated.StatusCode.Should().Be(HttpStatusCode.OK);

        var parentProgress = await SendAsync(HttpMethod.Put,
            $"/api/work-packages/{packageId}/tasks/{parent.GetProperty("id").GetInt32()}/progress", new
            {
                status = "InProgress",
                progressPercent = 20,
                rowVersion = parent.GetProperty("rowVersion").GetString(),
            }, parent.GetProperty("rowVersion").GetString());
        parentProgress.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var leafProgress = await SendAsync(HttpMethod.Put,
            $"/api/work-packages/{packageId}/tasks/{leaf.GetProperty("id").GetInt32()}/progress", new
            {
                status = "InProgress",
                progressPercent = 40,
                rowVersion = leaf.GetProperty("rowVersion").GetString(),
            }, leaf.GetProperty("rowVersion").GetString());
        leafProgress.StatusCode.Should().Be(HttpStatusCode.OK);
        var progressedLeaf = await ReadJsonAsync(leafProgress);
        workPackage = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        workPackage.GetProperty("progressPercent").GetInt32().Should().Be(20);
        var tasks = workPackage.GetProperty("tasks").EnumerateArray().ToDictionary(
            item => item.GetProperty("id").GetInt32());
        foreach (var (id, progress) in new[]
        {
            (parent.GetProperty("id").GetInt32(), 20),
            (child.GetProperty("id").GetInt32(), 40),
        })
        {
            tasks[id].GetProperty("progressPercent").GetInt32().Should().Be(progress);
            tasks[id].GetProperty("status").GetString().Should().Be("InProgress");
            tasks[id].GetProperty("hasSubtasks").GetBoolean().Should().BeTrue();
            tasks[id].GetProperty("canUpdateProgress").GetBoolean().Should().BeFalse();
        }
        tasks[leaf.GetProperty("id").GetInt32()].GetProperty("parentTaskId").GetInt32()
            .Should().Be(child.GetProperty("id").GetInt32());

        var completed = await SendAsync(HttpMethod.Put,
            $"/api/work-packages/{packageId}/tasks/{leaf.GetProperty("id").GetInt32()}/progress", new
            {
                status = "Completed",
                progressPercent = 100,
                rowVersion = progressedLeaf.GetProperty("rowVersion").GetString(),
            }, progressedLeaf.GetProperty("rowVersion").GetString());
        completed.StatusCode.Should().Be(HttpStatusCode.OK);
        var completedLeaf = await ReadJsonAsync(completed);
        workPackage = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        tasks = workPackage.GetProperty("tasks").EnumerateArray().ToDictionary(
            item => item.GetProperty("id").GetInt32());
        tasks[child.GetProperty("id").GetInt32()].GetProperty("status").GetString().Should().Be("Completed");
        tasks[parent.GetProperty("id").GetInt32()].GetProperty("status").GetString().Should().Be("InProgress");
        var completedSibling = await SendAsync(HttpMethod.Put,
            $"/api/work-packages/{packageId}/tasks/{sibling.GetProperty("id").GetInt32()}/progress", new
            {
                status = "Completed",
                progressPercent = 100,
                rowVersion = sibling.GetProperty("rowVersion").GetString(),
            }, sibling.GetProperty("rowVersion").GetString());
        completedSibling.StatusCode.Should().Be(HttpStatusCode.OK);
        var siblingReady = await ReadJsonAsync(completedSibling);
        workPackage = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        tasks = workPackage.GetProperty("tasks").EnumerateArray().ToDictionary(
            item => item.GetProperty("id").GetInt32());
        var parentReady = tasks[parent.GetProperty("id").GetInt32()];
        var directParentVerification = await SendAsync(HttpMethod.Post,
            $"/api/work-packages/{packageId}/tasks/{parent.GetProperty("id").GetInt32()}/verify", new
            {
                confirm = true,
                rowVersion = parentReady.GetProperty("rowVersion").GetString(),
            }, parentReady.GetProperty("rowVersion").GetString());
        directParentVerification.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PROCUREMENT"));
        var verified = await SendAsync(HttpMethod.Post,
            $"/api/work-packages/{packageId}/tasks/{leaf.GetProperty("id").GetInt32()}/verify", new
            {
                confirm = true,
                rowVersion = completedLeaf.GetProperty("rowVersion").GetString(),
            }, completedLeaf.GetProperty("rowVersion").GetString());
        verified.StatusCode.Should().Be(HttpStatusCode.OK);
        workPackage = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        tasks = workPackage.GetProperty("tasks").EnumerateArray().ToDictionary(
            item => item.GetProperty("id").GetInt32());
        tasks[parent.GetProperty("id").GetInt32()].GetProperty("status").GetString().Should().Be("Completed");
        var verifiedSibling = await SendAsync(HttpMethod.Post,
            $"/api/work-packages/{packageId}/tasks/{sibling.GetProperty("id").GetInt32()}/verify", new
            {
                confirm = true,
                rowVersion = siblingReady.GetProperty("rowVersion").GetString(),
            }, siblingReady.GetProperty("rowVersion").GetString());
        verifiedSibling.StatusCode.Should().Be(HttpStatusCode.OK);
        workPackage = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        workPackage.GetProperty("tasks").EnumerateArray()
            .All(item => item.GetProperty("status").GetString() == "Verified").Should().BeTrue();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var closedParent = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
        {
            parentTaskId = parent.GetProperty("id").GetInt32(),
            wbsCode = "SUP-LATE",
            title = "Bổ sung sau khi cha đã kết thúc",
            assigneeUserId = seed.DepartmentStaffId,
            approverUserId = seed.DepartmentLeadId,
            plannedStart = "2026-10-12T00:00:00Z",
            plannedEnd = "2026-10-30T00:00:00Z",
        });
        closedParent.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Subtask_CannotAttachToKpiParent()
    {
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var created = await SendAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Project",
            name = "Theo dõi KPI vật tư nhà máy",
            operationalProjectId = seed.ProjectId,
            departmentRoleGroupId = seed.DepartmentGroupId,
            leadUserId = seed.DepartmentLeadId,
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var packageId = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();
        var parent = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
        {
            wbsCode = "KPI-01",
            title = "Báo cáo KPI cung ứng",
            assigneeUserId = seed.DepartmentStaffId,
            approverUserId = seed.DepartmentLeadId,
            kpiDefinitionId = seed.KpiDefinitionId,
            plannedStart = "2026-10-12T00:00:00Z",
            plannedEnd = "2026-10-30T00:00:00Z",
        });
        parent.StatusCode.Should().Be(HttpStatusCode.Created);
        var parentId = (await ReadJsonAsync(parent)).GetProperty("id").GetInt32();
        var child = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
        {
            parentTaskId = parentId,
            wbsCode = "KPI-01.1",
            title = "Phần việc không được tính KPI hai lần",
            assigneeUserId = seed.DepartmentStaffId,
            approverUserId = seed.DepartmentLeadId,
            plannedStart = "2026-10-12T00:00:00Z",
            plannedEnd = "2026-10-30T00:00:00Z",
        });
        child.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var workPackage = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        workPackage.GetProperty("tasks").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task ProjectPackage_FollowsDepartmentAssignmentProgressAndIndependentKpiVerification()
    {
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));

        var packageResponse = await SendAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Project",
            name = "Chuẩn bị vật tư thi công",
            operationalProjectId = seed.ProjectId,
            departmentRoleGroupId = seed.DepartmentGroupId,
            leadUserId = seed.DepartmentLeadId,
            plannedStart = "2026-10-12T00:00:00Z",
            plannedEnd = "2026-10-30T00:00:00Z",
        });
        packageResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var package = await ReadJsonAsync(packageResponse);
        var packageId = package.GetProperty("id").GetInt32();

        var taskResponse = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
        {
            wbsCode = "SUP-01",
            title = "Lập kế hoạch cung ứng vật tư",
            assigneeUserId = seed.DepartmentStaffId,
            approverUserId = seed.DepartmentLeadId,
            kpiDefinitionId = seed.KpiDefinitionId,
            plannedStart = "2026-10-12T00:00:00Z",
            plannedEnd = "2026-10-18T00:00:00Z",
            ccUserIds = Array.Empty<int>(),
            predecessorTaskIds = Array.Empty<int>(),
        });
        taskResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var task = await ReadJsonAsync(taskResponse);
        var taskId = task.GetProperty("id").GetInt32();
        package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));

        var activated = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}", new
        {
            name = package.GetProperty("name").GetString(),
            status = "Active",
            plannedStart = package.GetProperty("plannedStart").GetString(),
            plannedEnd = package.GetProperty("plannedEnd").GetString(),
            rowVersion = package.GetProperty("rowVersion").GetString(),
        }, package.GetProperty("rowVersion").GetString());
        activated.StatusCode.Should().Be(HttpStatusCode.OK);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        var reported = await ReportProgressAsync(packageId, task, "InProgress", 40);
        var firstCompletion = await ReportProgressAsync(packageId, reported, "Completed", 100);

        // Returned by the confirmer: the server restores the percent the assignee had reported.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PROCUREMENT"));
        var returnedResponse = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks/{taskId}/verify", new
        {
            confirm = false,
            reason = "Thiếu biên bản giao nhận",
            rowVersion = firstCompletion.GetProperty("rowVersion").GetString(),
        }, firstCompletion.GetProperty("rowVersion").GetString());
        returnedResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var returned = await ReadJsonAsync(returnedResponse);
        returned.GetProperty("progressPercent").GetInt32().Should().Be(40);

        // Reopened by the assignee: a percent sent by the client does not replace the stored one.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        var secondCompletion = await ReportProgressAsync(packageId, returned, "Completed", 100);
        var reopened = await ReportProgressAsync(packageId, secondCompletion, "InProgress", 99);
        reopened.GetProperty("progressPercent").GetInt32().Should().Be(40);
        var completedTask = await ReportProgressAsync(packageId, reopened, "Completed", 100);

        var selfVerify = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks/{taskId}/verify", new
        {
            confirm = true,
            rowVersion = completedTask.GetProperty("rowVersion").GetString(),
        }, completedTask.GetProperty("rowVersion").GetString());
        selfVerify.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PROCUREMENT"));
        var verified = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks/{taskId}/verify", new
        {
            confirm = true,
            rowVersion = completedTask.GetProperty("rowVersion").GetString(),
        }, completedTask.GetProperty("rowVersion").GetString());
        verified.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(verified)).GetProperty("status").GetString().Should().Be("Verified");

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var noKpiResponse = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
        {
            wbsCode = "SUP-02",
            title = "Kiểm tra biên bản giao vật tư",
            assigneeUserId = seed.DepartmentStaffId,
            approverUserId = seed.DepartmentLeadId,
            plannedStart = "2026-10-19T00:00:00Z",
            plannedEnd = "2026-10-20T00:00:00Z",
            ccUserIds = Array.Empty<int>(),
            predecessorTaskIds = Array.Empty<int>(),
        });
        noKpiResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var noKpiTask = await ReadJsonAsync(noKpiResponse);
        var noKpiTaskId = noKpiTask.GetProperty("id").GetInt32();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        var noKpiCompleted = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}/tasks/{noKpiTaskId}/progress", new
        {
            status = "Completed",
            progressPercent = 100,
            rowVersion = noKpiTask.GetProperty("rowVersion").GetString(),
        }, noKpiTask.GetProperty("rowVersion").GetString());
        noKpiCompleted.StatusCode.Should().Be(HttpStatusCode.OK);
        var completedNoKpiTask = await ReadJsonAsync(noKpiCompleted);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        var prematureClosure = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}", new
        {
            name = package.GetProperty("name").GetString(),
            status = "Completed",
            plannedStart = package.GetProperty("plannedStart").GetString(),
            plannedEnd = package.GetProperty("plannedEnd").GetString(),
            rowVersion = package.GetProperty("rowVersion").GetString(),
        }, package.GetProperty("rowVersion").GetString());
        prematureClosure.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PROCUREMENT"));
        var noKpiVerified = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks/{noKpiTaskId}/verify", new
        {
            confirm = true,
            rowVersion = completedNoKpiTask.GetProperty("rowVersion").GetString(),
        }, completedNoKpiTask.GetProperty("rowVersion").GetString());
        noKpiVerified.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(noKpiVerified)).GetProperty("status").GetString().Should().Be("Verified");

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        var closed = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}", new
        {
            name = package.GetProperty("name").GetString(),
            status = "Completed",
            plannedStart = package.GetProperty("plannedStart").GetString(),
            plannedEnd = package.GetProperty("plannedEnd").GetString(),
            rowVersion = package.GetProperty("rowVersion").GetString(),
        }, package.GetProperty("rowVersion").GetString());
        closed.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TenderPlan_TaskWithoutKpi_FollowsIndependentVerificationAndCompletionPipeline()
    {
        var seed = await SeedProjectScopeAsync();
        var tenderId = await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(item => item.Id == seed.ProjectId);
            var adminId = project.ProjectManagerUserId!.Value;
            var tender = new Tender
            {
                Code = $"TD-WP-{Guid.NewGuid():N}"[..20].ToUpperInvariant(),
                Name = "Gói thầu nhà máy NICON có kế hoạch liên phòng",
                CustomerId = project.CustomerId,
                OperationalProjectId = project.Id,
                PreparerUserId = adminId,
                SubmissionDeadline = DateTime.UtcNow.Date.AddDays(30),
                InvitationReceivedAt = DateTime.UtcNow.Date.AddDays(-1),
                InvitationSource = "Email khách hàng",
                InvitationReceivedByUserId = adminId,
                CreatedByUserId = adminId,
                UpdatedByUserId = adminId,
            };
            db.Tenders.Add(tender);
            await db.SaveChangesAsync();
            return tender.Id;
        });
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));

        var packageResponse = await SendAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Project",
            purpose = "TenderPlanning",
            name = "Chuẩn bị hồ sơ pháp lý dự thầu",
            operationalProjectId = seed.ProjectId,
            sourceTenderId = tenderId,
            departmentRoleGroupId = seed.DepartmentGroupId,
            leadUserId = seed.DepartmentLeadId,
            plannedStart = DateTime.UtcNow.Date,
            plannedEnd = DateTime.UtcNow.Date.AddDays(14),
        });
        packageResponse.StatusCode.Should().Be(HttpStatusCode.Created, await packageResponse.Content.ReadAsStringAsync());
        var package = await ReadJsonAsync(packageResponse);
        var packageId = package.GetProperty("id").GetInt32();

        var taskResponse = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
        {
            wbsCode = "TD-PL-01",
            title = "Rà soát hồ sơ pháp lý theo HSMT",
            assigneeUserId = seed.DepartmentStaffId,
            approverUserId = seed.DepartmentLeadId,
            plannedStart = DateTime.UtcNow.Date,
            plannedEnd = DateTime.UtcNow.Date.AddDays(7),
            ccUserIds = Array.Empty<int>(),
            predecessorTaskIds = Array.Empty<int>(),
        });
        taskResponse.StatusCode.Should().Be(HttpStatusCode.Created, await taskResponse.Content.ReadAsStringAsync());
        var task = await ReadJsonAsync(taskResponse);
        var taskId = task.GetProperty("id").GetInt32();
        package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));

        var activated = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}", new
        {
            name = package.GetProperty("name").GetString(),
            status = "Active",
            plannedStart = package.GetProperty("plannedStart").GetString(),
            plannedEnd = package.GetProperty("plannedEnd").GetString(),
            rowVersion = package.GetProperty("rowVersion").GetString(),
        }, package.GetProperty("rowVersion").GetString());
        activated.StatusCode.Should().Be(HttpStatusCode.OK);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        var completed = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}/tasks/{taskId}/progress", new
        {
            status = "Completed",
            progressPercent = 100,
            rowVersion = task.GetProperty("rowVersion").GetString(),
        }, task.GetProperty("rowVersion").GetString());
        completed.StatusCode.Should().Be(HttpStatusCode.OK);
        var completedTask = await ReadJsonAsync(completed);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PROCUREMENT"));
        var verified = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks/{taskId}/verify", new
        {
            confirm = true,
            rowVersion = completedTask.GetProperty("rowVersion").GetString(),
        }, completedTask.GetProperty("rowVersion").GetString());
        verified.StatusCode.Should().Be(HttpStatusCode.OK, await verified.Content.ReadAsStringAsync());

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        var closed = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}", new
        {
            name = package.GetProperty("name").GetString(),
            status = "Completed",
            plannedStart = package.GetProperty("plannedStart").GetString(),
            plannedEnd = package.GetProperty("plannedEnd").GetString(),
            rowVersion = package.GetProperty("rowVersion").GetString(),
        }, package.GetProperty("rowVersion").GetString());

        closed.StatusCode.Should().Be(HttpStatusCode.OK, await closed.Content.ReadAsStringAsync());
        (await ReadJsonAsync(closed)).GetProperty("status").GetString().Should().Be("Completed");
    }

    [Fact]
    public async Task InternalPackage_RejectsKpiOnItsTasks()
    {
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var packageResponse = await SendAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Internal",
            name = "Đào tạo an toàn kho",
            departmentRoleGroupId = seed.DepartmentGroupId,
            leadUserId = seed.DepartmentLeadId,
        });
        packageResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var packageId = (await ReadJsonAsync(packageResponse)).GetProperty("id").GetInt32();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PROCUREMENT"));
        var response = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
        {
            wbsCode = "IN-01",
            title = "Soạn tài liệu đào tạo",
            departmentRoleGroupId = seed.DepartmentGroupId,
            assigneeUserId = seed.DepartmentStaffId,
            approverUserId = seed.DepartmentLeadId,
            kpiDefinitionId = seed.KpiDefinitionId,
            ccUserIds = Array.Empty<int>(),
            predecessorTaskIds = Array.Empty<int>(),
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Công việc nội bộ không tính KPI.");
    }

    [Fact]
    public async Task InternalPackage_RejectsProjectReference()
    {
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));

        var response = await SendAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Internal",
            name = "Đào tạo nội bộ",
            operationalProjectId = seed.ProjectId,
            departmentRoleGroupId = seed.DepartmentGroupId,
            leadUserId = seed.DepartmentLeadId,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.DepartmentWorkPackages.AnyAsync(item => item.Name == "Đào tạo nội bộ")))
            .Should().BeFalse();
    }

    [Fact]
    public async Task Administrator_CannotLinkPackageToOpportunityFromAnotherProject()
    {
        var seed = await SeedProjectScopeAsync();
        var opportunityId = await WithDbAsync(async db =>
        {
            var adminId = await db.Users.Where(item => item.RoleEntity != null && item.RoleEntity.Code == "SUPER_ADMIN")
                .Select(item => item.Id).SingleAsync();
            var customer = new Customer
            {
                Name = $"NICON Other Project {Guid.NewGuid():N}",
                Type = CustomerType.Company,
                SourceCode = "referral",
            };
            var otherProject = new OperationalProject
            {
                Code = $"WP-OTHER-{Guid.NewGuid():N}"[..24].ToUpperInvariant(),
                Name = "Dự án khác",
                Customer = customer,
                ProjectManagerUserId = adminId,
            };
            var opportunity = new Opportunity
            {
                Name = "Cơ hội thuộc dự án khác",
                Customer = customer,
                OperationalProject = otherProject,
                OwnerUserId = adminId,
                Stage = OpportunityStage.Qualification,
            };
            db.Add(opportunity);
            await db.SaveChangesAsync();
            return opportunity.Id;
        });
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));

        var response = await SendAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Project",
            name = "Nhóm việc sai dự án",
            operationalProjectId = seed.ProjectId,
            sourceOpportunityId = opportunityId,
            departmentRoleGroupId = seed.DepartmentGroupId,
            leadUserId = seed.DepartmentLeadId,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.DepartmentWorkPackages.AnyAsync(item => item.Name == "Nhóm việc sai dự án")))
            .Should().BeFalse();
    }

    [Fact]
    public async Task CompletedPackage_ReopensWithoutRevokingVerifiedTasksOrFinanceApproval()
    {
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var packageId = await SeedLifecyclePackageAsync(seed, WorkPackageStatus.Completed);
        var before = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        var reopened = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}", new
        {
            name = before.GetProperty("name").GetString(),
            status = "Active",
            rowVersion = before.GetProperty("rowVersion").GetString(),
        });
        reopened.StatusCode.Should().Be(HttpStatusCode.OK);
        var after = await ReadJsonAsync(reopened);
        after.GetProperty("status").GetString().Should().Be("Active");
        after.GetProperty("completedAt").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        after.GetProperty("tasks")[0].GetProperty("status").GetString().Should().Be("Verified");
        after.GetProperty("financeReview").GetProperty("status").GetString().Should().Be("Approved");
        (await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
        {
            wbsCode = "SUP-REOPEN",
            title = "Bổ sung kiểm tra vật tư sau mở lại",
            assigneeUserId = seed.DepartmentStaffId,
            approverUserId = seed.DepartmentLeadId,
            plannedStart = "2026-10-23T00:00:00Z",
            plannedEnd = "2026-10-24T00:00:00Z",
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        (await WithDbAsync(db => db.DepartmentWorkPackageHistory.AnyAsync(item => item.WorkPackageId == packageId && item.Action == "Reopened"))).Should().BeTrue();
        var stale = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}", new
        {
            name = "Không được ghi đè",
            status = "Active",
            rowVersion = before.GetProperty("rowVersion").GetString(),
        });
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CancelledPackage_CannotReopen()
    {
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var id = await SeedLifecyclePackageAsync(seed, WorkPackageStatus.Cancelled);
        var package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{id}"));
        (await SendAsync(HttpMethod.Put, $"/api/work-packages/{id}", new
        { name = "Không mở lại nhóm đã hủy", status = "Active", rowVersion = package.GetProperty("rowVersion").GetString() }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.DepartmentWorkPackages.Where(item => item.Id == id).Select(item => item.Status).SingleAsync())).Should().Be(WorkPackageStatus.Cancelled);
    }

    [Fact]
    public async Task HardDelete_RemovesOwnedGraphUnlinksPermitAndPreservesProject()
    {
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var id = await SeedLifecyclePackageAsync(seed, WorkPackageStatus.Completed);
        var taskId = await WithDbAsync(db => db.DepartmentWorkTasks.Where(item => item.WorkPackageId == id).Select(item => item.Id).SingleAsync());
        var permitId = await WithDbAsync(async db =>
        {
            var permit = new PermitChecklistItem { OperationalProjectId = seed.ProjectId, WorkTaskId = taskId, PermitTypeCode = "building-permit" };
            db.PermitChecklistItems.Add(permit);
            db.DepartmentWorkTaskCcUsers.Add(new DepartmentWorkTaskCc { WorkTaskId = taskId, UserId = seed.DepartmentLeadId });
            await db.SaveChangesAsync();
            return permit.Id;
        });
        var package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{id}"));
        var impactResponse = await Client.GetAsync($"/api/work-packages/{id}/deletion-impact");
        impactResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var impact = await ReadJsonAsync(impactResponse);
        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        impact.GetProperty("items").EnumerateArray().Should().Contain(item => item.GetProperty("key").GetString() == "workPackages.permits" && item.GetProperty("action").GetString() == "Unlink");
        // A status word such as Approved says nothing to the person, so the finance review lists no example.
        impact.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("key").GetString() == "workPackages.financeReview")
            .GetProperty("examples").GetArrayLength().Should().Be(0);
        // The permit type is a code (building-permit), not a name a person reads.
        impact.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("key").GetString() == "workPackages.permits")
            .GetProperty("examples").GetArrayLength().Should().Be(0);
        var delete = await SendAsync(HttpMethod.Delete, $"/api/work-packages/{id}", new
        { planToken = impact.GetProperty("planToken").GetString(), confirmation = impact.GetProperty("requiredConfirmation").GetString(), rowVersion = package.GetProperty("rowVersion").GetString() });
        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.DepartmentWorkPackages.AnyAsync(item => item.Id == id))).Should().BeFalse();
        (await WithDbAsync(db => db.DepartmentWorkTasks.AnyAsync(item => item.WorkPackageId == id))).Should().BeFalse();
        (await WithDbAsync(db => db.DepartmentFinanceReviews.AnyAsync(item => item.WorkPackageId == id))).Should().BeFalse();
        (await WithDbAsync(db => db.DepartmentWorkTaskCcUsers.AnyAsync(item => item.WorkTaskId == taskId))).Should().BeFalse();
        (await WithDbAsync(db => db.PermitChecklistItems.Where(item => item.Id == permitId).Select(item => item.WorkTaskId).SingleAsync())).Should().BeNull();
        (await WithDbAsync(db => db.OperationalProjects.AnyAsync(item => item.Id == seed.ProjectId))).Should().BeTrue();
    }

    [Theory]
    [InlineData("confirmation")]
    [InlineData("changed-plan")]
    [InlineData("stale-version")]
    [InlineData("missing-version")]
    [InlineData("file-blocker")]
    public async Task HardDelete_RejectionPreservesRootAndDependencies(string scenario)
    {
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var id = await SeedLifecyclePackageAsync(seed, WorkPackageStatus.Completed);
        if (scenario == "file-blocker") await WithDbAsync(async db =>
        {
            db.ProjectDocuments.Add(new ProjectDocument { OperationalProjectId = seed.ProjectId, SourceEntityType = "DepartmentWorkPackage", SourceRecordId = id, OriginalFileName = "bien-ban.pdf", LocalPath = "/files/project-documents/pending.pdf" });
            await db.SaveChangesAsync();
        });
        var package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{id}"));
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{id}/deletion-impact"));
        if (scenario == "changed-plan") await WithDbAsync(async db =>
        {
            var taskId = await db.DepartmentWorkTasks.Where(item => item.WorkPackageId == id).Select(item => item.Id).SingleAsync();
            db.DepartmentWorkTaskCcUsers.Add(new DepartmentWorkTaskCc { WorkTaskId = taskId, UserId = seed.DepartmentLeadId });
            await db.SaveChangesAsync();
        });
        var response = await SendAsync(HttpMethod.Delete, $"/api/work-packages/{id}", new
        {
            planToken = impact.GetProperty("planToken").GetString(),
            confirmation = scenario == "confirmation" ? "WRONG" : impact.GetProperty("requiredConfirmation").GetString(),
            rowVersion = scenario == "missing-version" ? null : scenario == "stale-version" ? Convert.ToBase64String(new byte[8]) : package.GetProperty("rowVersion").GetString(),
        });
        response.StatusCode.Should().Be(scenario is "changed-plan" or "stale-version" ? HttpStatusCode.Conflict : HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.DepartmentWorkPackages.AnyAsync(item => item.Id == id))).Should().BeTrue();
        (await WithDbAsync(db => db.DepartmentWorkTasks.CountAsync(item => item.WorkPackageId == id))).Should().Be(1);
        (await WithDbAsync(db => db.DepartmentFinanceReviews.CountAsync(item => item.WorkPackageId == id))).Should().Be(1);
    }

    [Fact]
    public async Task HardDelete_AndReopen_RequireManagementPermission()
    {
        var seed = await SeedProjectScopeAsync();
        var id = await SeedLifecyclePackageAsync(seed, WorkPackageStatus.Completed);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "WAREHOUSE"));
        (await Client.GetAsync($"/api/work-packages/{id}/deletion-impact")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Delete, $"/api/work-packages/{id}", new { planToken = new string('a', 64), confirmation = "WP", rowVersion = Convert.ToBase64String(new byte[8]) })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Put, $"/api/work-packages/{id}", new { name = "Mở lại trái quyền", status = "Active", rowVersion = Convert.ToBase64String(new byte[8]) })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.DepartmentWorkPackages.AnyAsync(item => item.Id == id))).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HardDelete_UsedPricingEvidenceBlocksAndPreservesQuotation(bool snapshot)
    {
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var id = await SeedLifecyclePackageAsync(seed, WorkPackageStatus.Completed);
        var quoteId = await WithDbAsync(async db =>
        {
            var customerId = await db.OperationalProjects.Where(item => item.Id == seed.ProjectId).Select(item => item.CustomerId).SingleAsync();
            var quote = new Quote
            {
                Code = $"QT-NICON-{id}",
                OperationalProjectId = seed.ProjectId,
                CustomerId = customerId,
                Opportunity = new Opportunity { Name = "Cung cấp vật tư công trường NICON", CustomerId = customerId, OperationalProjectId = seed.ProjectId }
            };
            var vendor = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = $"NCC-NICON-{id}", CompanyName = "Nhà cung cấp vật tư NICON", CreatedByUserId = seed.DepartmentStaffId };
            db.AddRange(quote, vendor);
            await db.SaveChangesAsync();
            var offer = new ProcurementInputPriceOffer
            {
                WorkPackageId = id,
                VendorId = vendor.Id,
                SupplierReference = "NICON-STEEL-REVIEW",
                ValidUntil = DateTime.UtcNow.AddDays(30),
                Status = InputPriceOfferStatus.Approved,
                CreatedByUserId = seed.DepartmentStaffId,
                UpdatedByUserId = seed.DepartmentStaffId
            };
            db.ProcurementInputPriceOffers.Add(offer);
            await db.SaveChangesAsync();
            if (snapshot) db.QuoteVersionSnapshots.Add(new QuoteVersionSnapshot { QuoteId = quote.Id, VersionNumber = 999, InputPriceOfferId = offer.Id });
            else quote.InputPriceOfferId = offer.Id;
            await db.SaveChangesAsync();
            return quote.Id;
        });
        var package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{id}"));
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{id}/deletion-impact"));
        impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        (await SendAsync(HttpMethod.Delete, $"/api/work-packages/{id}", new
        { planToken = impact.GetProperty("planToken").GetString(), confirmation = impact.GetProperty("requiredConfirmation").GetString(), rowVersion = package.GetProperty("rowVersion").GetString() }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Quotes.AnyAsync(item => item.Id == quoteId))).Should().BeTrue();
        (await WithDbAsync(db => db.ProcurementInputPriceOffers.AnyAsync(item => item.WorkPackageId == id))).Should().BeTrue();
    }

    [Theory]
    [InlineData("sent-quote")]
    [InlineData("submission")]
    [InlineData("legal-activation")]
    public async Task HardDelete_ConsumedApprovalEvidenceRemainsProtected(string kind)
    {
        var seed = await SeedProjectScopeAsync();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        var id = await SeedLifecyclePackageAsync(seed, WorkPackageStatus.Completed);
        await WithDbAsync(async db =>
        {
            var package = await db.DepartmentWorkPackages.SingleAsync(item => item.Id == id);
            var customerId = await db.OperationalProjects.Where(item => item.Id == seed.ProjectId).Select(item => item.CustomerId).SingleAsync();
            if (kind == "sent-quote")
            {
                var quote = new Quote
                {
                    Code = $"QT-SENT-{id}",
                    Status = QuoteStatus.SentToCustomer,
                    OperationalProjectId = seed.ProjectId,
                    CustomerId = customerId,
                    Opportunity = new Opportunity { Name = "Báo giá vật tư đã gửi", CustomerId = customerId, OperationalProjectId = seed.ProjectId }
                };
                db.Quotes.Add(quote); await db.SaveChangesAsync();
                package.SourceQuoteId = quote.Id; package.Purpose = WorkPackagePurpose.FinanceCommercialReview;
            }
            else if (kind == "submission")
            {
                var tender = new Tender
                {
                    Code = $"TD-NICON-{id}",
                    Name = "Hồ sơ nhà máy NICON",
                    CustomerId = customerId,
                    OperationalProjectId = seed.ProjectId,
                    InvitationReceivedByUserId = seed.DepartmentLeadId
                };
                db.Tenders.Add(tender); await db.SaveChangesAsync();
                package.SourceTenderId = tender.Id; package.Purpose = WorkPackagePurpose.TenderPlanning;
                db.TenderSubmissions.Add(new TenderSubmission
                {
                    TenderId = tender.Id,
                    Sequence = 1,
                    SubmittedAt = DateTime.UtcNow,
                    SubmittedByUserId = seed.DepartmentLeadId,
                    FinanceReviewWorkPackageId = id,
                    SubmissionChannel = "Customer portal"
                });
            }
            else
            {
                var contract = new Contract { ContractNumber = $"HD-NICON-{id}", CustomerId = customerId, OperationalProjectId = seed.ProjectId };
                db.Contracts.Add(contract); await db.SaveChangesAsync();
                db.ContractLegalActivations.Add(new ContractLegalActivation
                {
                    ContractId = contract.Id,
                    OperationalProjectId = seed.ProjectId,
                    WorkPackageId = id,
                    ConfigurationJson = "{}",
                    ActivatedByUserId = seed.DepartmentLeadId
                });
            }
            await db.SaveChangesAsync();
        });
        var packageResponse = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{id}"));
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{id}/deletion-impact"));
        impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        (await SendAsync(HttpMethod.Delete, $"/api/work-packages/{id}", new
        {
            planToken = impact.GetProperty("planToken").GetString(),
            confirmation = impact.GetProperty("requiredConfirmation").GetString(),
            rowVersion = packageResponse.GetProperty("rowVersion").GetString()
        }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.DepartmentWorkPackages.AnyAsync(item => item.Id == id))).Should().BeTrue();
        (await WithDbAsync(db => db.DepartmentFinanceReviews.AnyAsync(item => item.WorkPackageId == id))).Should().BeTrue();
    }

    [Fact]
    public async Task ManagerOutsidePackageScope_CannotPreviewDeleteOrReopen()
    {
        var seed = await SeedProjectScopeAsync();
        var id = await SeedLifecyclePackageAsync(seed, WorkPackageStatus.Completed);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync($"/api/work-packages/{id}/deletion-impact")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Delete, $"/api/work-packages/{id}", new { planToken = new string('a', 64), confirmation = "WP", rowVersion = Convert.ToBase64String(new byte[8]) })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Put, $"/api/work-packages/{id}", new { name = "Mở lại ngoài phạm vi", status = "Active", rowVersion = Convert.ToBase64String(new byte[8]) })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await WithDbAsync(db => db.DepartmentWorkPackages.AnyAsync(item => item.Id == id))).Should().BeTrue();
    }

    [Fact]
    public async Task TaskEndingAfterItsMasterItem_NeedsAReason_KeepsHistoryAndNotifies()
    {
        var seed = await SeedProjectScopeAsync();
        Task<int> UserAsync(string roleCode) => WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[roleCode])
            .Select(user => user.Id).SingleAsync());
        var (headId, managerId, saleId) = (await UserAsync("DEPT_HEAD:PROCUREMENT"), await UserAsync("PM"), await UserAsync("SALE"));
        var (packageId, nodeId) = await WithDbAsync(async db =>
        {
            (await db.OperationalProjects.SingleAsync(item => item.Id == seed.ProjectId)).ProjectManagerUserId = managerId;
            var node = await ScheduleFrameFixture.PublishAsync(
                db, seed.ProjectId, saleId, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 20));
            var package = new DepartmentWorkPackage
            {
                Code = $"WP-FRAME-{Guid.NewGuid():N}"[..24],
                Name = "Cung ứng cọc móng",
                OperationalProjectId = seed.ProjectId,
                DepartmentRoleGroupId = seed.DepartmentGroupId,
                LeadUserId = headId,
                Status = WorkPackageStatus.Active,
                CreatedByUserId = headId,
                UpdatedByUserId = headId,
            };
            db.DepartmentWorkPackages.Add(package);
            await db.SaveChangesAsync();
            return (package.Id, node);
        });
        object Body(string end, string? reason, string? rowVersion = null) => new
        {
            wbsCode = "SUP-01",
            title = "Giao cọc bê tông",
            assigneeUserId = seed.DepartmentStaffId,
            approverUserId = seed.DepartmentLeadId,
            projectScheduleNodeId = nodeId,
            plannedStart = "2026-11-05T00:00:00Z",
            plannedEnd = end,
            scheduleOverrunReason = reason,
            rowVersion,
        };
        var tasksPath = $"/api/work-packages/{packageId}/tasks";
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:PROCUREMENT"));

        var refused = await SendAsync(HttpMethod.Post, tasksPath, Body("2026-11-25T00:00:00Z", null));
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest, await refused.Content.ReadAsStringAsync());
        var error = await ReadJsonAsync(refused);
        error.GetProperty("code").GetString().Should().Be("SCHEDULE_OVERRUN_REASON_REQUIRED");
        error.GetProperty("params").GetProperty("daysOver").GetInt32().Should().Be(5);
        (await WithDbAsync(db => db.DepartmentWorkTasks.AnyAsync(item => item.WorkPackageId == packageId))).Should().BeFalse();

        var created = await SendAsync(HttpMethod.Post, tasksPath, Body("2026-11-25T00:00:00Z", "Nhà máy cọc giao chậm"));
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var task = await ReadJsonAsync(created);
        var taskId = task.GetProperty("id").GetInt32();
        task.GetProperty("scheduleFrame").GetProperty("overrunState").GetString().Should().Be("OverrunExplained");

        var rowVersion = task.GetProperty("rowVersion").GetString();
        var unexplained = await SendAsync(HttpMethod.Put, $"{tasksPath}/{taskId}",
            Body("2026-11-28T00:00:00Z", null, rowVersion), rowVersion);
        unexplained.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var tooLong = await SendAsync(HttpMethod.Put, $"{tasksPath}/{taskId}",
            Body("2026-11-28T00:00:00Z", new string('a', 501), rowVersion), rowVersion);
        tooLong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var extended = await SendAsync(HttpMethod.Put, $"{tasksPath}/{taskId}",
            Body("2026-11-28T00:00:00Z", "Chờ kiểm định lô cọc", rowVersion), rowVersion);
        extended.StatusCode.Should().Be(HttpStatusCode.OK, await extended.Content.ReadAsStringAsync());

        var history = await ReadJsonAsync(await Client.GetAsync($"{tasksPath}/{taskId}/schedule-overruns"));
        history.EnumerateArray().Select(row => row.GetProperty("daysOver").GetInt32()).Should().Equal(8, 5);
        var notified = await WithDbAsync(db => db.Notifications
            .Where(item => item.TemplateCode == "project.schedule.overrun" && item.RefEntityId == seed.ProjectId)
            .Select(item => item.UserId).ToListAsync());
        notified.Should().Contain([managerId, saleId]).And.NotContain(headId);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ARCHITECT"));
        (await Client.GetAsync($"{tasksPath}/{taskId}/schedule-overruns")).StatusCode
            .Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
    }

    private Task<int> SeedLifecyclePackageAsync((int ProjectId, int DepartmentGroupId, int DepartmentLeadId, int DepartmentStaffId, int KpiDefinitionId) seed, WorkPackageStatus status) => WithDbAsync(async db =>
    {
        var admin = await db.Users.Where(item => item.RoleEntity != null && item.RoleEntity.Code == "SUPER_ADMIN").Select(item => item.Id).SingleAsync();
        var package = new DepartmentWorkPackage
        {
            Code = $"WP-REVIEW-{Guid.NewGuid():N}",
            Name = "Rà soát giao nhận vật tư NICON",
            OperationalProjectId = seed.ProjectId,
            DepartmentRoleGroupId = seed.DepartmentGroupId,
            LeadUserId = seed.DepartmentLeadId,
            Status = status,
            CreatedByUserId = admin,
            UpdatedByUserId = admin,
            CompletedAt = status == WorkPackageStatus.Completed ? DateTime.UtcNow : null,
            FinanceReview = new DepartmentFinanceReview { Status = FinanceReviewStatus.Approved, CreatedByUserId = admin, UpdatedByUserId = admin, ReviewedByUserId = seed.DepartmentLeadId, ReviewedAt = DateTime.UtcNow },
            Tasks = [new DepartmentWorkTask
            {
                WbsCode = "SUP-01",
                Title = "Xác nhận giao nhận vật tư",
                DepartmentRoleGroupId = seed.DepartmentGroupId,
                AssigneeUserId = seed.DepartmentStaffId,
                ApproverUserId = seed.DepartmentLeadId,
                KpiDefinitionId = seed.KpiDefinitionId,
                Status = WorkTaskStatus.Verified,
                ProgressPercent = 100,
                VerifiedByUserId = seed.DepartmentLeadId,
                VerifiedAt = DateTime.UtcNow,
                PlannedStart = DateTime.UtcNow,
                PlannedEnd = DateTime.UtcNow.AddDays(1),
                CreatedByUserId = admin,
                UpdatedByUserId = admin
            }],
        };
        db.DepartmentWorkPackages.Add(package);
        await db.SaveChangesAsync();
        return package.Id;
    });

    private async Task<JsonElement> ReportProgressAsync(int packageId, JsonElement task, string status, int percent)
    {
        var rowVersion = task.GetProperty("rowVersion").GetString();
        var response = await SendAsync(
            HttpMethod.Put,
            $"/api/work-packages/{packageId}/tasks/{task.GetProperty("id").GetInt32()}/progress",
            new { status, progressPercent = percent, rowVersion },
            rowVersion);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await ReadJsonAsync(response);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object body, string? etag = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString("N"));
        if (!string.IsNullOrWhiteSpace(etag)) request.Headers.TryAddWithoutValidation("If-Match", $"\"{etag}\"");
        return await Client.SendAsync(request);
    }

    private Task<(int ProjectId, int DepartmentGroupId, int DepartmentLeadId, int DepartmentStaffId, int KpiDefinitionId)> SeedProjectScopeAsync() =>
        WithDbAsync(async db =>
        {
            var departmentGroupId = await db.RoleGroups.Where(item => item.Code == "PROCUREMENT").Select(item => item.Id).SingleAsync();
            var departmentLeadId = await db.Users.Where(item => item.RoleEntity != null && item.RoleEntity.Code == "PROCUREMENT")
                .Select(item => item.Id).SingleAsync();
            var departmentStaffId = await db.Users.Where(item => item.RoleEntity != null && item.RoleEntity.Code == "WAREHOUSE")
                .Select(item => item.Id).SingleAsync();
            var adminId = await db.Users.Where(item => item.RoleEntity != null && item.RoleEntity.Code == "SUPER_ADMIN")
                .Select(item => item.Id).SingleAsync();
            var customer = new Customer
            {
                Name = $"NICON Work Package Client {Guid.NewGuid():N}",
                Type = CustomerType.Company,
                SourceCode = "referral",
            };
            var project = new OperationalProject
            {
                Code = $"WP-{Guid.NewGuid():N}"[..20].ToUpperInvariant(),
                Name = "Nhà máy sản xuất linh kiện",
                Customer = customer,
                ProjectManagerUserId = adminId,
            };
            // Kho has no KPI by default; the administrator maps the role to a position first.
            var position = await db.KpiPositions.SingleOrDefaultAsync(item => item.Code == "WAREHOUSE")
                ?? new KpiPosition
                {
                    Code = "WAREHOUSE",
                    NameKey = "kpi.position.WAREHOUSE",
                    Roles = [new KpiPositionRole { RoleCode = "WAREHOUSE" }],
                };
            var definition = new KpiDefinition
            {
                Code = $"WAREHOUSE-WORK-{Guid.NewGuid():N}"[..30],
                KpiPosition = position,
                NameKey = "kpi.definition.WAREHOUSE_VERIFIED_WORK",
                SourceModule = "WORK",
                MetricCode = "VerifiedWorkTaskCount",
                Weight = .1m,
                TargetValue = 1m,
                IsActive = true,
                CreatedByUserId = adminId,
                UpdatedByUserId = adminId,
            };
            db.AddRange(project, definition);
            await db.SaveChangesAsync();
            return (project.Id, departmentGroupId, departmentLeadId, departmentStaffId, definition.Id);
        });
}
