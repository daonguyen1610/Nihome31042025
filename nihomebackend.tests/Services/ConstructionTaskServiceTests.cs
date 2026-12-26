using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>
/// Unit coverage for the NIH-141 Gantt / Construction Task service:
/// CRUD validation, auto task-code allocation, predecessor cycle
/// detection, planned-vs-actual date rules, overdue flag on list, and
/// hard-delete dependency cleanup.
/// </summary>
public class ConstructionTaskServiceTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly ConstructionTaskService _sut;
    private readonly int _userId;
    private readonly int _projectId;
    private readonly int _otherProjectId;

    public ConstructionTaskServiceTests()
    {
        _db = DbContextFactory.Create();
        // No view-all permission: people reach the Project only through its team.
        _sut = new ConstructionTaskService(_db, NullLogger<ConstructionTaskService>.Instance,
            new ProjectAccessService(_db, new PermissionService(_db)));

        var user = new ApplicationUser
        {
            PhoneNumber = "0900000141",
            FullName = "Gantt Tester",
            Email = "gantt.test@example.com",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        _db.Users.Add(user);

        var customer = new Customer { Name = "GanttCo", Type = CustomerType.Company };
        _db.Customers.Add(customer);
        _db.SaveChanges();

        var operationalA = new OperationalProject { Code = "OP-GANTT-A", Name = "Gantt operational A", CustomerId = customer.Id };
        var operationalB = new OperationalProject { Code = "OP-GANTT-B", Name = "Gantt operational B", CustomerId = customer.Id };
        _db.OperationalProjects.AddRange(operationalA, operationalB);
        _db.SaveChanges();

        var project = new DesignProject
        {
            ProjectCode = "DP-2026-GANTT-A",
            Name = "Gantt fixture A",
            CustomerId = customer.Id,
            OperationalProjectId = operationalA.Id,
            CurrentStage = DesignProjectStage.ShopDrawing,
        };
        var other = new DesignProject
        {
            ProjectCode = "DP-2026-GANTT-B",
            Name = "Gantt fixture B",
            CustomerId = customer.Id,
            OperationalProjectId = operationalB.Id,
            CurrentStage = DesignProjectStage.ShopDrawing,
        };
        _db.DesignProjects.AddRange(project, other);
        _db.SaveChanges();

        _userId = user.Id;
        _projectId = project.Id;
        _otherProjectId = other.Id;
    }

    private CreateConstructionTaskRequest Req(string? name = null, DateOnly? start = null, DateOnly? end = null, int? projectId = null)
        => new()
        {
            DesignProjectId = projectId ?? _projectId,
            Name = name ?? "Task",
            PlannedStart = start ?? new DateOnly(2026, 6, 1),
            PlannedEnd = end ?? new DateOnly(2026, 6, 10),
        };

    [Fact]
    public async Task Owner_must_be_able_to_see_the_project()
    {
        var request = Req("Đổ bê tông sàn");
        request.OwnerUserId = _userId;

        var refused = await Assert.ThrowsAsync<ConstructionProjectKeyException>(() => _sut.CreateAsync(request, _userId));
        _db.OperationalProjects.Single(x => x.Code == "OP-GANTT-A").ProjectManagerUserId = _userId;
        await _db.SaveChangesAsync();

        Assert.Equal(ConstructionProjectKey.AssigneeOutsideProjectCode, refused.Code);
        Assert.Equal("ownerUserId", refused.Field);
        Assert.Equal(_userId, (await _sut.CreateAsync(request, _userId)).OwnerUserId);
    }

    [Theory]
    [InlineData("ended", false)]
    [InlineData("future", false)]
    [InlineData("inactive", false)]
    [InlineData("active", false)]
    [InlineData("ended", true)]
    [InlineData("future", true)]
    [InlineData("inactive", true)]
    [InlineData("active", true)]
    public async Task PublishedBaseline_progress_requires_current_active_site_member(string membership, bool fullUpdate)
    {
        var task = await _sut.CreateAsync(Req("Thi công móng nhà máy Long An"), _userId);
        // The task belongs to its dossier's Project for good (Q-16), so the baseline sits on that Project.
        var project = await _db.OperationalProjects.SingleAsync(x => x.Id == task.OperationalProjectId);
        _db.CmScheduleBaselines.Add(new CmScheduleBaseline
        {
            OperationalProject = project,
            Version = 1,
            Status = "Published",
            SiteManagerUserId = _userId,
        });
        _db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProject = project,
            UserId = _userId,
            Position = "Chỉ huy trưởng",
            StartedAt = DateTime.UtcNow.AddDays(membership == "future" ? 1 : -1),
            EndedAt = membership == "ended" ? DateTime.UtcNow : null,
        });
        (await _db.Users.SingleAsync(x => x.Id == _userId)).IsActive = membership != "inactive";
        await _db.SaveChangesAsync();
        var request = new UpdateConstructionTaskProgressRequest { ProgressPercent = 20 };
        async Task ReportAsync()
        {
            if (fullUpdate)
                await _sut.UpdateAsync(task.Id, new UpdateConstructionTaskRequest
                {
                    Name = task.Name,
                    PlannedStart = task.PlannedStart,
                    PlannedEnd = task.PlannedEnd,
                    ProgressPercent = 20,
                    Status = nameof(ConstructionTaskStatus.InProgress),
                }, _userId);
            else
                await _sut.UpdateProgressAsync(task.Id, request, _userId);
        }

        if (membership == "active")
        {
            await ReportAsync();
            var updated = await _db.ConstructionTasks.SingleAsync(x => x.Id == task.Id);
            Assert.Equal(20, updated.ProgressPercent);
            Assert.Equal(_userId, updated.ProgressReportedByUserId);
        }
        else
        {
            await Assert.ThrowsAsync<ConstructionTaskOperationException>(ReportAsync);
            var unchanged = await _db.ConstructionTasks.SingleAsync(x => x.Id == task.Id);
            Assert.Equal(0, unchanged.ProgressPercent);
            Assert.Null(unchanged.ProgressReportedAt);
            Assert.Null(unchanged.ProgressReportedByUserId);
        }
    }

    [Fact]
    public async Task CreateAsync_allocates_sequential_task_code_when_blank()
    {
        var t1 = await _sut.CreateAsync(Req("Task A"), _userId);
        var t2 = await _sut.CreateAsync(Req("Task B"), _userId);
        var t3 = await _sut.CreateAsync(Req("Task C"), _userId);

        Assert.Equal("T-001", t1.TaskCode);
        Assert.Equal("T-002", t2.TaskCode);
        Assert.Equal("T-003", t3.TaskCode);
    }

    [Fact]
    public async Task CreateAsync_writes_the_project_of_the_dossier()
    {
        var created = await _sut.CreateAsync(Req("Task A"), _userId);

        var row = await _db.ConstructionTasks.SingleAsync(item => item.Id == created.Id);
        Assert.Equal(_projectId, row.DesignProjectId);
        Assert.Equal(
            (await _db.DesignProjects.FindAsync(_projectId))!.OperationalProjectId, row.OperationalProjectId);
    }

    [Fact]
    public async Task CreateAsync_rejects_a_dossier_without_a_project()
    {
        (await _db.DesignProjects.FindAsync(_projectId))!.OperationalProjectId = null;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<DesignProjectWithoutProjectException>(() =>
            _sut.CreateAsync(Req("Task A"), _userId));
        Assert.Empty(_db.ConstructionTasks);
    }

    [Fact]
    public async Task CreateAsync_rejects_blank_name()
    {
        var req = Req(name: "   ");
        await Assert.ThrowsAsync<ConstructionTaskOperationException>(() => _sut.CreateAsync(req, _userId));
    }

    [Fact]
    public async Task CreateAsync_rejects_end_before_start()
    {
        var req = Req(start: new DateOnly(2026, 6, 10), end: new DateOnly(2026, 6, 5));
        await Assert.ThrowsAsync<ConstructionTaskOperationException>(() => _sut.CreateAsync(req, _userId));
    }

    [Fact]
    public async Task CreateAsync_rejects_unknown_project()
    {
        var req = Req(projectId: 999_999);
        var missing = await Assert.ThrowsAsync<ConstructionProjectKeyException>(() => _sut.CreateAsync(req, _userId));
        Assert.Equal(ConstructionProjectKey.DossierNotFoundCode, missing.Code);
    }

    [Fact]
    public async Task CreateAsync_rejects_duplicate_taskcode_in_project()
    {
        await _sut.CreateAsync(new CreateConstructionTaskRequest
        {
            DesignProjectId = _projectId,
            TaskCode = "CUSTOM-1",
            Name = "One",
            PlannedStart = new DateOnly(2026, 6, 1),
            PlannedEnd = new DateOnly(2026, 6, 2),
        }, _userId);

        await Assert.ThrowsAsync<ConstructionTaskOperationException>(() => _sut.CreateAsync(new CreateConstructionTaskRequest
        {
            DesignProjectId = _projectId,
            TaskCode = "CUSTOM-1",
            Name = "Two",
            PlannedStart = new DateOnly(2026, 7, 1),
            PlannedEnd = new DateOnly(2026, 7, 2),
        }, _userId));
    }

    [Fact]
    public async Task CreateAsync_links_task_to_published_project_milestone()
    {
        var designProject = await _db.DesignProjects.SingleAsync(item => item.Id == _projectId);
        var operationalProject = new OperationalProject
        {
            Code = "PJ-2026-0141",
            Name = "Gantt schedule fixture",
            CustomerId = designProject.CustomerId,
        };
        _db.OperationalProjects.Add(operationalProject);
        await _db.SaveChangesAsync();
        designProject.OperationalProjectId = operationalProject.Id;
        var node = new ProjectScheduleNode { Id = Guid.NewGuid(), OperationalProjectId = operationalProject.Id };
        var revision = new ProjectScheduleRevision
        {
            OperationalProjectId = operationalProject.Id,
            Version = 1,
            Status = ProjectScheduleRevisionStatus.Published,
            CreatedByUserId = _userId,
            Items =
            [
                new ProjectScheduleItem
                {
                    Node = node,
                    WbsCode = "1.2",
                    Title = "Thi công phần kết cấu",
                    PlannedStart = new DateOnly(2026, 6, 1),
                    PlannedEnd = new DateOnly(2026, 6, 30),
                },
            ],
        };
        _db.ProjectScheduleRevisions.Add(revision);
        await _db.SaveChangesAsync();

        var request = Req(start: new DateOnly(2026, 6, 10), end: new DateOnly(2026, 6, 20));
        request.ProjectScheduleNodeId = node.Id;
        var response = await _sut.CreateAsync(request, _userId);

        Assert.Equal(node.Id, response.ProjectScheduleNodeId);
    }

    [Fact]
    public async Task CreateAsync_rejects_construction_dates_outside_published_milestone()
    {
        var designProject = await _db.DesignProjects.SingleAsync(item => item.Id == _projectId);
        var operationalProject = new OperationalProject
        {
            Code = "PJ-2026-0142",
            Name = "Gantt schedule fixture",
            CustomerId = designProject.CustomerId,
        };
        _db.OperationalProjects.Add(operationalProject);
        await _db.SaveChangesAsync();
        designProject.OperationalProjectId = operationalProject.Id;
        var node = new ProjectScheduleNode { Id = Guid.NewGuid(), OperationalProjectId = operationalProject.Id };
        _db.ProjectScheduleRevisions.Add(new ProjectScheduleRevision
        {
            OperationalProjectId = operationalProject.Id,
            Version = 1,
            Status = ProjectScheduleRevisionStatus.Published,
            CreatedByUserId = _userId,
            Items =
            [
                new ProjectScheduleItem
                {
                    Node = node,
                    WbsCode = "1.2",
                    Title = "Thi công phần kết cấu",
                    PlannedStart = new DateOnly(2026, 6, 1),
                    PlannedEnd = new DateOnly(2026, 6, 30),
                },
            ],
        });
        await _db.SaveChangesAsync();

        var request = Req(start: new DateOnly(2026, 5, 25), end: new DateOnly(2026, 6, 20));
        request.ProjectScheduleNodeId = node.Id;

        await Assert.ThrowsAsync<ConstructionTaskOperationException>(() => _sut.CreateAsync(request, _userId));
    }

    [Fact]
    public async Task CreateAsync_accepts_predecessors_and_persists_edges()
    {
        var a = await _sut.CreateAsync(Req("A"), _userId);
        var b = await _sut.CreateAsync(new CreateConstructionTaskRequest
        {
            DesignProjectId = _projectId,
            Name = "B",
            PlannedStart = new DateOnly(2026, 6, 11),
            PlannedEnd = new DateOnly(2026, 6, 15),
            PredecessorTaskIds = new List<int> { a.Id },
        }, _userId);

        var loaded = await _sut.GetAsync(b.Id);
        Assert.NotNull(loaded);
        Assert.Single(loaded!.Predecessors);
        Assert.Equal(a.Id, loaded.Predecessors[0].PredecessorTaskId);
        Assert.Equal("T-001", loaded.Predecessors[0].PredecessorTaskCode);
    }

    [Fact]
    public async Task SetPredecessorsAsync_rejects_cross_project_edge()
    {
        var a = await _sut.CreateAsync(Req("A"), _userId);
        var b = await _sut.CreateAsync(Req("B", projectId: _otherProjectId), _userId);
        await Assert.ThrowsAsync<ConstructionTaskOperationException>(() =>
            _sut.SetPredecessorsAsync(a.Id, new SetConstructionTaskPredecessorsRequest
            {
                PredecessorTaskIds = new List<int> { b.Id },
            }, _userId));
    }

    [Fact]
    public async Task SetPredecessorsAsync_detects_cycles()
    {
        var a = await _sut.CreateAsync(Req("A"), _userId);
        var b = await _sut.CreateAsync(Req("B"), _userId);
        // A -> B is fine
        await _sut.SetPredecessorsAsync(b.Id, new SetConstructionTaskPredecessorsRequest
        {
            PredecessorTaskIds = new List<int> { a.Id },
        }, _userId);
        // B -> A would close the loop
        await Assert.ThrowsAsync<ConstructionTaskOperationException>(() =>
            _sut.SetPredecessorsAsync(a.Id, new SetConstructionTaskPredecessorsRequest
            {
                PredecessorTaskIds = new List<int> { b.Id },
            }, _userId));
    }

    [Fact]
    public async Task SetPredecessorsAsync_no_op_when_set_is_identical()
    {
        // Re-submitting the same predecessor set must NOT delete + re-add
        // the join rows — otherwise every "Save" click on the detail sheet
        // would churn the audit log even when nothing changed.
        var a = await _sut.CreateAsync(Req("A"), _userId);
        var b = await _sut.CreateAsync(new CreateConstructionTaskRequest
        {
            DesignProjectId = _projectId,
            Name = "B",
            PlannedStart = new DateOnly(2026, 6, 11),
            PlannedEnd = new DateOnly(2026, 6, 15),
            PredecessorTaskIds = new List<int> { a.Id },
        }, _userId);
        var edgeIdBefore = (await _db.ConstructionTaskDependencies
            .FirstAsync(d => d.TaskId == b.Id && d.PredecessorTaskId == a.Id)).Id;

        await _sut.SetPredecessorsAsync(b.Id, new SetConstructionTaskPredecessorsRequest
        {
            PredecessorTaskIds = new List<int> { a.Id },
        }, _userId);

        // Same primary key => the row was not re-created.
        var edgeIdAfter = (await _db.ConstructionTaskDependencies
            .FirstAsync(d => d.TaskId == b.Id && d.PredecessorTaskId == a.Id)).Id;
        Assert.Equal(edgeIdBefore, edgeIdAfter);
        Assert.Equal(1, await _db.ConstructionTaskDependencies.CountAsync(d => d.TaskId == b.Id));
    }

    [Fact]
    public async Task UpdateAsync_rejects_progress_out_of_range()
    {
        var a = await _sut.CreateAsync(Req(), _userId);
        var body = new UpdateConstructionTaskRequest
        {
            Name = "A",
            PlannedStart = a.PlannedStart,
            PlannedEnd = a.PlannedEnd,
            ProgressPercent = 150,
            Status = "InProgress",
        };
        await Assert.ThrowsAsync<ConstructionTaskOperationException>(() =>
            _sut.UpdateAsync(a.Id, body, _userId));
    }

    [Theory]
    [InlineData("OnHold", ConstructionTaskStatus.OnHold)]
    [InlineData("WaitingForDepartment", ConstructionTaskStatus.WaitingForDepartment)]
    public async Task UpdateAsync_preserves_supported_paused_statuses(
        string requestedStatus,
        ConstructionTaskStatus expectedStatus)
    {
        var task = await _sut.CreateAsync(Req("Paused task"), _userId);
        var body = new UpdateConstructionTaskRequest
        {
            Name = task.Name,
            PlannedStart = task.PlannedStart,
            PlannedEnd = task.PlannedEnd,
            ProgressPercent = 25,
            Status = requestedStatus,
        };

        var updated = await _sut.UpdateAsync(task.Id, body, _userId);

        Assert.NotNull(updated);
        Assert.Equal(expectedStatus.ToString(), updated!.Status);
    }

    [Fact]
    public async Task UpdateAsync_auto_completes_when_progress_100_and_actual_end_set()
    {
        var a = await _sut.CreateAsync(Req(), _userId);
        var body = new UpdateConstructionTaskRequest
        {
            Name = "A",
            PlannedStart = a.PlannedStart,
            PlannedEnd = a.PlannedEnd,
            ActualStart = new DateOnly(2026, 6, 1),
            ActualEnd = new DateOnly(2026, 6, 5),
            ProgressPercent = 100,
            Status = "InProgress",
        };
        var updated = await _sut.UpdateAsync(a.Id, body, _userId);
        Assert.NotNull(updated);
        Assert.Equal("Completed", updated!.Status);
    }

    [Fact]
    public async Task UpdateAsync_auto_completes_and_backfills_actual_end_when_missing()
    {
        // 100% progress with no explicit actualEnd => service fills
        // actualEnd = today so the Gantt/status can never disagree.
        var a = await _sut.CreateAsync(Req(), _userId);
        var body = new UpdateConstructionTaskRequest
        {
            Name = "A",
            PlannedStart = a.PlannedStart,
            PlannedEnd = a.PlannedEnd,
            ActualStart = new DateOnly(2026, 6, 1),
            ActualEnd = null,
            ProgressPercent = 100,
            Status = "InProgress",
        };
        var updated = await _sut.UpdateAsync(a.Id, body, _userId);
        Assert.NotNull(updated);
        Assert.Equal("Completed", updated!.Status);
        Assert.NotNull(updated.ActualEnd);
    }

    [Fact]
    public async Task UpdateAsync_auto_starts_when_actual_start_set_on_planned_task()
    {
        var a = await _sut.CreateAsync(Req(), _userId);
        var body = new UpdateConstructionTaskRequest
        {
            Name = "A",
            PlannedStart = a.PlannedStart,
            PlannedEnd = a.PlannedEnd,
            ActualStart = new DateOnly(2026, 6, 1),
            ProgressPercent = 20,
            Status = "Planned",
        };
        var updated = await _sut.UpdateAsync(a.Id, body, _userId);
        Assert.Equal("InProgress", updated!.Status);
    }

    [Fact]
    public async Task ListAsync_flags_overdue_and_reports_status_counts()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        // Overdue: planned end 10 days ago, still in progress.
        await _sut.CreateAsync(new CreateConstructionTaskRequest
        {
            DesignProjectId = _projectId,
            Name = "Late",
            PlannedStart = today.AddDays(-20),
            PlannedEnd = today.AddDays(-10),
        }, _userId);
        var late = await _db.ConstructionTasks.OrderByDescending(t => t.Id).FirstAsync();
        late.Status = ConstructionTaskStatus.InProgress;
        late.ProgressPercent = 50;
        await _db.SaveChangesAsync();

        // On-time completed
        await _sut.CreateAsync(new CreateConstructionTaskRequest
        {
            DesignProjectId = _projectId,
            Name = "Done",
            PlannedStart = today.AddDays(-15),
            PlannedEnd = today.AddDays(-5),
        }, _userId);
        var done = await _db.ConstructionTasks.OrderByDescending(t => t.Id).FirstAsync();
        done.Status = ConstructionTaskStatus.Completed;
        done.ProgressPercent = 100;
        done.ActualStart = today.AddDays(-15);
        done.ActualEnd = today.AddDays(-7);
        await _db.SaveChangesAsync();

        var listAll = await _sut.ListAsync(new ConstructionTaskListParams { DesignProjectId = _projectId });
        Assert.Equal(2, listAll.Total);
        Assert.Equal(1, listAll.OverdueCount);
        Assert.Equal(1, listAll.StatusCounts["InProgress"]);
        Assert.Equal(1, listAll.StatusCounts["Completed"]);

        var overdueOnly = await _sut.ListAsync(new ConstructionTaskListParams
        {
            DesignProjectId = _projectId,
            OverdueOnly = true,
        });
        Assert.Single(overdueOnly.Items);
        Assert.True(overdueOnly.Items[0].IsOverdue);
        Assert.Equal("Late", overdueOnly.Items[0].Name);
    }

    [Fact]
    public async Task ListAsync_counts_every_view_under_the_active_filters()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var (name, endsInDays) in new[] { ("Slab late", -5), ("Slab next", 5), ("Column late", -5) })
            await _sut.CreateAsync(new CreateConstructionTaskRequest
            {
                DesignProjectId = _projectId,
                Name = name,
                PlannedStart = today.AddDays(-10),
                PlannedEnd = today.AddDays(endsInDays),
            }, _userId);

        var list = await _sut.ListAsync(new ConstructionTaskListParams
        {
            DesignProjectId = _projectId,
            Search = "Slab",
            OverdueOnly = true,
        });

        Assert.Equal("Slab late", Assert.Single(list.Items).Name);
        Assert.Equal(2, list.StatusCounts["Planned"]);
        Assert.Equal(1, list.OverdueCount);
    }

    [Fact]
    public async Task ListAsync_search_matches_code_name_wbs()
    {
        await _sut.CreateAsync(new CreateConstructionTaskRequest
        {
            DesignProjectId = _projectId,
            Name = "Đào móng",
            Wbs = "1.2.3",
            TaskCode = "FN-01",
            PlannedStart = new DateOnly(2026, 6, 1),
            PlannedEnd = new DateOnly(2026, 6, 5),
        }, _userId);
        await _sut.CreateAsync(new CreateConstructionTaskRequest
        {
            DesignProjectId = _projectId,
            Name = "MEP rough-in",
            PlannedStart = new DateOnly(2026, 6, 6),
            PlannedEnd = new DateOnly(2026, 6, 10),
        }, _userId);

        var byName = await _sut.ListAsync(new ConstructionTaskListParams { DesignProjectId = _projectId, Search = "MEP" });
        Assert.Single(byName.Items);

        var byWbs = await _sut.ListAsync(new ConstructionTaskListParams { DesignProjectId = _projectId, Search = "1.2" });
        Assert.Single(byWbs.Items);

        var byCode = await _sut.ListAsync(new ConstructionTaskListParams { DesignProjectId = _projectId, Search = "FN-" });
        Assert.Single(byCode.Items);
    }

    [Fact]
    public async Task DeleteAsync_removes_incident_edges_nulls_acceptance_and_preserves_other_rows()
    {
        var a = await _sut.CreateAsync(Req("A"), _userId);
        var b = await _sut.CreateAsync(new CreateConstructionTaskRequest
        {
            DesignProjectId = _projectId,
            Name = "B",
            PlannedStart = new DateOnly(2026, 6, 11),
            PlannedEnd = new DateOnly(2026, 6, 15),
            PredecessorTaskIds = new List<int> { a.Id },
        }, _userId);
        var acceptance = new AcceptanceRecord
        {
            DesignProjectId = _projectId,
            ConstructionTaskId = a.Id,
            AcceptanceCode = "A-TASK-001",
            Title = "Task acceptance",
            AcceptanceDate = new DateOnly(2026, 6, 5),
            Status = AcceptanceStatus.Approved,
        };
        _db.AcceptanceRecords.Add(acceptance);
        await _db.SaveChangesAsync();

        Assert.True(await _sut.DeleteAsync(a.Id));
        Assert.False(await _db.ConstructionTasks.AnyAsync(task => task.Id == a.Id));
        Assert.True(await _db.ConstructionTasks.AnyAsync(task => task.Id == b.Id));
        Assert.False(await _db.ConstructionTaskDependencies.AnyAsync(edge =>
            edge.TaskId == a.Id || edge.PredecessorTaskId == a.Id));
        Assert.Null((await _db.AcceptanceRecords.SingleAsync(record => record.Id == acceptance.Id)).ConstructionTaskId);
        Assert.True(await _db.DesignProjects.AnyAsync(project => project.Id == _projectId));
        Assert.True(await _db.Users.AnyAsync(user => user.Id == _userId));
    }

    [Fact]
    public async Task BulkDeleteAsync_deletes_whole_dependency_chain_when_all_selected()
    {
        // Chain A -> B -> C plus isolated D and a missing id. The service
        // should collapse the internal edges and drop the three chained
        // rows, while still surfacing the missing-id failure so the caller
        // knows part of their input never existed.
        var a = await _sut.CreateAsync(Req("A"), _userId);
        var b = await _sut.CreateAsync(new CreateConstructionTaskRequest
        {
            DesignProjectId = _projectId,
            Name = "B",
            PlannedStart = new DateOnly(2026, 6, 11),
            PlannedEnd = new DateOnly(2026, 6, 15),
            PredecessorTaskIds = new List<int> { a.Id },
        }, _userId);
        var c = await _sut.CreateAsync(new CreateConstructionTaskRequest
        {
            DesignProjectId = _projectId,
            Name = "C",
            PlannedStart = new DateOnly(2026, 6, 16),
            PlannedEnd = new DateOnly(2026, 6, 20),
            PredecessorTaskIds = new List<int> { b.Id },
        }, _userId);
        var d = await _sut.CreateAsync(Req("D"), _userId);

        var response = await _sut.BulkDeleteAsync(new[] { a.Id, b.Id, c.Id, d.Id, 999 });
        Assert.Equal(5, response.Requested);
        Assert.Equal(4, response.Deleted);
        Assert.Single(response.Failures);
        Assert.Contains(response.Failures, f => f.Id == 999);
        Assert.False(await _db.ConstructionTasks.AnyAsync(t => t.Id == a.Id));
        Assert.False(await _db.ConstructionTaskDependencies.AnyAsync());
    }

    [Fact]
    public async Task BulkDeleteAsync_removes_external_edges_and_preserves_unselected_tasks()
    {
        var a = await _sut.CreateAsync(Req("A"), _userId);
        var b = await _sut.CreateAsync(new CreateConstructionTaskRequest
        {
            DesignProjectId = _projectId,
            Name = "B",
            PlannedStart = new DateOnly(2026, 6, 11),
            PlannedEnd = new DateOnly(2026, 6, 15),
            PredecessorTaskIds = new List<int> { a.Id },
        }, _userId);

        var response = await _sut.BulkDeleteAsync(new[] { a.Id, 999 });
        Assert.Equal(2, response.Requested);
        Assert.Equal(1, response.Deleted);
        var failure = Assert.Single(response.Failures);
        Assert.Equal(999, failure.Id);
        Assert.True(await _db.ConstructionTasks.AnyAsync(t => t.Id == b.Id));
        Assert.False(await _db.ConstructionTasks.AnyAsync(t => t.Id == a.Id));
        Assert.False(await _db.ConstructionTaskDependencies.AnyAsync());
    }

    [Fact]
    public async Task BulkDeleteAsync_rejects_empty_input()
    {
        await Assert.ThrowsAsync<ConstructionTaskOperationException>(() => _sut.BulkDeleteAsync(Array.Empty<int>()));
    }

    [Fact]
    public async Task UpdateProgressAsync_updates_and_transitions_status()
    {
        var a = await _sut.CreateAsync(Req(), _userId);
        var body = new UpdateConstructionTaskProgressRequest
        {
            ProgressPercent = 100,
            ActualStart = new DateOnly(2026, 6, 1),
            ActualEnd = new DateOnly(2026, 6, 8),
            Status = "InProgress",
        };
        var updated = await _sut.UpdateProgressAsync(a.Id, body, _userId);
        Assert.Equal(100, updated!.ProgressPercent);
        Assert.Equal("Completed", updated.Status);
    }

    [Fact]
    public async Task UpdateProgressAsync_completion_never_auto_ends_before_actual_start()
    {
        var task = await _sut.CreateAsync(Req(), _userId);
        var businessDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);

        var updated = await _sut.UpdateProgressAsync(task.Id, new UpdateConstructionTaskProgressRequest
        {
            ProgressPercent = 100,
            ActualStart = businessDate,
            Status = nameof(ConstructionTaskStatus.InProgress),
        }, _userId);

        Assert.Equal("Completed", updated!.Status);
        Assert.Equal(businessDate, updated.ActualEnd);
    }

    // Q-16 step 2: a task belongs to a Project; its design dossier is an optional source.
    private int ProjectOf(int dossierId) => _db.DesignProjects.Single(x => x.Id == dossierId).OperationalProjectId!.Value;

    [Fact]
    public async Task CreateAsync_on_the_project_alone_takes_the_next_project_code_and_no_dossier()
    {
        await _sut.CreateAsync(Req("Từ hồ sơ thiết kế"), _userId);
        var request = Req("Chỉ theo Dự án");
        request.DesignProjectId = null;
        request.OperationalProjectId = ProjectOf(_projectId);

        var created = await _sut.CreateAsync(request, _userId);

        Assert.Equal("T-002", created.TaskCode);
        Assert.Null(created.DesignProjectId);
        Assert.Equal(ProjectOf(_projectId), created.OperationalProjectId);
    }

    [Fact]
    public async Task CreateAsync_refuses_a_dossier_of_another_project_and_a_request_without_any_project()
    {
        var otherDossier = Req();
        otherDossier.OperationalProjectId = ProjectOf(_projectId);
        otherDossier.DesignProjectId = _otherProjectId;
        var noProject = Req();
        noProject.DesignProjectId = null;

        var other = await Assert.ThrowsAsync<ConstructionProjectKeyException>(() => _sut.CreateAsync(otherDossier, _userId));
        var missing = await Assert.ThrowsAsync<ConstructionProjectKeyException>(() => _sut.CreateAsync(noProject, _userId));

        Assert.Equal(ConstructionProjectKey.OtherProjectCode, other.Code);
        Assert.Equal(ConstructionProjectKey.ProjectRequiredCode, missing.Code);
        Assert.Empty(_db.ConstructionTasks);
    }

    [Fact]
    public async Task Progress_stays_with_the_site_manager_after_the_dossier_is_unlinked()
    {
        var task = await _sut.CreateAsync(Req(), _userId);
        (await _db.ConstructionTasks.SingleAsync(x => x.Id == task.Id)).DesignProjectId = null;
        _db.CmScheduleBaselines.Add(new CmScheduleBaseline
        {
            OperationalProjectId = task.OperationalProjectId,
            Version = 1,
            Status = "Published",
            SiteManagerUserId = _userId + 1000,
        });
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ConstructionTaskOperationException>(() =>
            _sut.UpdateProgressAsync(task.Id, new UpdateConstructionTaskProgressRequest { ProgressPercent = 20 }, _userId));
    }

    [Fact]
    public async Task Predecessor_must_belong_to_the_same_project()
    {
        var task = await _sut.CreateAsync(Req("A"), _userId);
        var elsewhere = await _sut.CreateAsync(Req("B", projectId: _otherProjectId), _userId);

        await Assert.ThrowsAsync<ConstructionTaskOperationException>(() => _sut.SetPredecessorsAsync(task.Id,
            new SetConstructionTaskPredecessorsRequest { PredecessorTaskIds = [elsewhere.Id] }, _userId));
    }

    [Fact]
    public void CmScheduleScope_still_matches_after_the_source_dossier_is_cleared()
    {
        var nodeId = Guid.NewGuid();
        var task = new ConstructionTask { Id = 5, DesignProjectId = null, ProjectScheduleNodeId = nodeId, TaskCode = "T-001" };
        var line = new CmScheduleLine(5, 40, nodeId, "T-001", "Móng", default, default, default, default, 100, true, [], false);

        Assert.True(CmScheduleScope.Matches([line], [task]));
    }

    [Fact]
    public async Task Priority_is_set_by_a_manager_and_filters_the_list()
    {
        var urgent = await _sut.CreateAsync(Req("A"), _userId);
        await _sut.CreateAsync(Req("B"), _userId);
        Assert.Equal("Medium", urgent.Priority);
        var request = new SetTaskPriorityRequest { Priority = "Urgent", Reason = "Đổ bê tông sớm một ngày" };

        await Assert.ThrowsAsync<ConstructionTaskOperationException>(() =>
            _sut.SetPriorityAsync(urgent.Id, request, _userId, callerCanManage: false));
        await Assert.ThrowsAsync<ConstructionTaskOperationException>(() => _sut.SetPriorityAsync(
            urgent.Id, new SetTaskPriorityRequest { Priority = "Urgent" }, _userId, callerCanManage: true));
        var saved = await _sut.SetPriorityAsync(urgent.Id, request, _userId, callerCanManage: true);
        var change = Assert.Single(await _sut.GetPriorityHistoryAsync(urgent.Id));
        Assert.Equal(("Medium", "Urgent", "Đổ bê tông sớm một ngày"), (change.FromPriority, change.ToPriority, change.Reason));

        Assert.Equal("Urgent", saved!.Priority);
        var list = await _sut.ListAsync(new ConstructionTaskListParams { Priority = "High,Urgent" });
        Assert.Equal(urgent.Id, Assert.Single(list.Items).Id);
    }

    public void Dispose() => _db.Dispose();
}
