using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>NICON PH-12 / Q-06: any employee files a ticket, the board picks a handler, the handler closes it once the customer confirms.</summary>
public sealed class ProjectComplaintServiceTests : IDisposable
{
    private const int Author = 1, Board = 2, Pm = 3, OtherPm = 4, Stranger = 5;
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly Mock<IProjectAccessService> _access = new();
    private readonly Mock<IBusinessDocumentStorageService> _storage = new();
    private readonly Mock<IProjectDocumentStagingService> _documents = new();
    private readonly HashSet<(int User, string Code)> _grants =
    [
        (Board, ProjectComplaintService.AssignPermission), (Board, ProjectComplaintService.ViewAllPermission),
        (Pm, ProjectComplaintService.HandlePermission), (OtherPm, ProjectComplaintService.HandlePermission),
    ];
    private readonly ProjectComplaintService _sut;
    private int _projectId;

    public ProjectComplaintServiceTests()
    {
        _permissions.Setup(x => x.HasAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int user, string code, CancellationToken _) => _grants.Contains((user, code)));
        _permissions.Setup(x => x.FilterByRolePermissionAsync(
                It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string code, CancellationToken _) =>
                (IReadOnlySet<int>)ids.Where(id => _grants.Contains((id, code))).ToHashSet());
        _access.Setup(x => x.GetAccessibleOperationalProjectIdsAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlySet<int>)new HashSet<int>());
        _storage.Setup(x => x.StoreAsync(It.IsAny<IFormFile?>(), BusinessDocumentArea.Complaints, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BusinessDocumentUploadResponse
            {
                Path = "/files/business-documents/complaints/a.pdf",
                OriginalFileName = "xac-nhan.pdf",
                FileSize = 10,
                ContentType = "application/pdf",
            });
        _documents.Setup(x => x.StageExistingManagedFileAsync(
                It.IsAny<int>(), It.IsAny<ProjectDocumentCategory>(), It.IsAny<ProjectDocumentSourceModule>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<int?>(),
                It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProjectDocument());
        _sut = new ProjectComplaintService(_db, _permissions.Object, _access.Object, _storage.Object, _documents.Object,
            new ComplaintWorkTaskService(_db));
        Seed();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Create_ByAnEmployeeOutsideTheTeam_IsSeenOnlyByTheAuthorAndTheBoard_AndNotifiesTheBoard()
    {
        var created = await NewAsync();

        Assert.Equal("PJ-KN/KN-01", created.Code);
        Assert.Equal("Cơ khí Hòa Bình", created.CustomerName);
        Assert.Equal("New", created.Status);
        Assert.Single(await _sut.ListAsync(Author, null, null, default));
        Assert.Single(await _sut.ListAsync(Board, null, null, default));
        Assert.Empty(await _sut.ListAsync(Stranger, null, null, default));
        Assert.Null(await _sut.GetAsync(Stranger, created.Id, default));
        var notices = await _db.Notifications.ToListAsync();
        Assert.Equal([Board], notices.Select(x => x.UserId));
        Assert.All(notices, x => Assert.Equal("complaint.notice.created", x.Title));
    }

    [Fact]
    public async Task AProjectTeamMember_WithTheViewRight_SeesTheTicketsOfTheirProjectOnly()
    {
        var created = await NewAsync();
        _grants.Add((Stranger, ProjectComplaintService.ViewPermission));
        Assert.Empty(await _sut.ListAsync(Stranger, null, null, default));

        _access.Setup(x => x.GetAccessibleOperationalProjectIdsAsync(Stranger, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlySet<int>)new HashSet<int> { _projectId });

        Assert.Equal([created.Id], (await _sut.ListAsync(Stranger, null, null, default)).Select(x => x.Id));
    }

    [Fact]
    public async Task Create_RejectsAFutureDateAndAShortContent()
    {
        var future = await Assert.ThrowsAsync<ProjectComplaintException>(() => _sut.CreateAsync(
            Draft(receivedOn: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3))), Author, default));
        Assert.Equal("COMPLAINT_RECEIVED_DATE_INVALID", future.Code);
        var shortText = await Assert.ThrowsAsync<ProjectComplaintException>(() => _sut.CreateAsync(
            Draft(content: "thấm"), Author, default));
        Assert.Equal("COMPLAINT_CONTENT_SHORT", shortText.Code);
    }

    [Fact]
    public async Task Assign_NeverPicksTheAuthorOrSomeoneWithoutTheHandleRight()
    {
        var created = await NewAsync();

        var self = await Assert.ThrowsAsync<ProjectComplaintException>(() =>
            _sut.AssignAsync(created.Id, Assign(Author, created), Board, default));
        Assert.Equal("COMPLAINT_ASSIGNEE_IS_AUTHOR", self.Code);
        var nobody = await Assert.ThrowsAsync<ProjectComplaintException>(() =>
            _sut.AssignAsync(created.Id, Assign(Stranger, created), Board, default));
        Assert.Equal("COMPLAINT_ASSIGNEE_NOT_HANDLER", nobody.Code);
        Assert.Equal("New", (await _sut.GetAsync(Board, created.Id, default))!.Status);
    }

    [Fact]
    public async Task Assign_WhenNobodyHoldsTheHandleRight_NamesThePermissionAdminMustGrant()
    {
        _grants.RemoveWhere(x => x.Code == ProjectComplaintService.HandlePermission);
        var created = await NewAsync();

        var error = await Assert.ThrowsAsync<ProjectComplaintException>(() =>
            _sut.AssignAsync(created.Id, Assign(Pm, created), Board, default));

        Assert.Equal("COMPLAINT_NO_HANDLER", error.Code);
        Assert.DoesNotContain(ProjectComplaintService.HandlePermission, error.Message);
    }

    [Fact]
    public async Task Assign_WhenOnlyTheAuthorHoldsTheHandleRight_IsTheSameAsNoHandler()
    {
        _grants.RemoveWhere(x => x.Code == ProjectComplaintService.HandlePermission);
        _grants.Add((Author, ProjectComplaintService.HandlePermission));
        var created = await NewAsync();

        var error = await Assert.ThrowsAsync<ProjectComplaintException>(() =>
            _sut.AssignAsync(created.Id, Assign(Author, created), Board, default));

        Assert.Equal("COMPLAINT_NO_HANDLER", error.Code);
    }

    [Fact]
    public async Task OnlyTheAssignedHandlerRecordsAndCloses()
    {
        var created = await AssignedAsync();

        // Another handler cannot even see a ticket that was given to someone else.
        Assert.Null(await _sut.RecordResolutionAsync(created.Id, Resolution(created), OtherPm, default));
        var author = await Assert.ThrowsAsync<ProjectComplaintException>(() =>
            _sut.RecordResolutionAsync(created.Id, Resolution(created), Author, default));
        Assert.Equal("COMPLAINT_NOT_HANDLER", author.Code);

        var resolved = (await _sut.RecordResolutionAsync(created.Id, Resolution(created), Pm, default))!;
        Assert.Equal("InProgress", resolved.Status);
        Assert.Equal("FixPlan", resolved.ResolutionMode);
    }

    [Fact]
    public async Task Close_NeedsTheCustomersConfirmationAndAConclusion()
    {
        var resolved = await ResolvedAsync();

        var noConfirmation = await Assert.ThrowsAsync<ProjectComplaintException>(() =>
            _sut.CloseAsync(resolved.Id, Close(resolved, note: null), Pm, default));
        Assert.Equal("COMPLAINT_CONFIRMATION_MISSING", noConfirmation.Code);
        var beforeReceived = await Assert.ThrowsAsync<ProjectComplaintException>(() =>
            _sut.CloseAsync(resolved.Id, Close(resolved, confirmedOn: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-10)), Pm, default));
        Assert.Equal("COMPLAINT_CONFIRMED_DATE_INVALID", beforeReceived.Code);
        var noDate = await Assert.ThrowsAsync<ProjectComplaintException>(() =>
            _sut.CloseAsync(resolved.Id, new ComplaintCloseRequest
            { CustomerConfirmationNote = "Khách đã ký", IsJustified = true, RowVersion = resolved.RowVersion }, Pm, default));
        Assert.Equal("COMPLAINT_CONFIRMED_DATE_INVALID", noDate.Code);
        var noConclusion = await Assert.ThrowsAsync<ProjectComplaintException>(() =>
            _sut.CloseAsync(resolved.Id, Close(resolved, justified: null), Pm, default));
        Assert.Equal("COMPLAINT_CONCLUSION_MISSING", noConclusion.Code);
        Assert.Equal("InProgress", (await _sut.GetAsync(Pm, resolved.Id, default))!.Status);
    }

    [Fact]
    public async Task Close_WithAConfirmationFileAlone_Works()
    {
        var resolved = await ResolvedAsync();
        var file = new Mock<IFormFile>();
        resolved = (await _sut.AddFileAsync(resolved.Id, "CustomerConfirmation", file.Object, Pm, default))!;

        var closed = (await _sut.CloseAsync(resolved.Id, Close(resolved, note: null, justified: false), Pm, default))!;

        Assert.Equal("Closed", closed.Status);
        Assert.False(closed.IsJustified);
        Assert.Null(closed.Improvement);
    }

    [Fact]
    public async Task Close_AJustifiedComplaint_CreatesOneImprovementTask_EvenAfterReopening()
    {
        var resolved = await ResolvedAsync();

        var closed = (await _sut.CloseAsync(resolved.Id, Close(resolved), Pm, default))!;
        Assert.Equal("Closed", closed.Status);
        Assert.Equal(Pm, closed.Improvement!.OwnerUserId);

        var reopened = (await _sut.ReopenAsync(closed.Id, new ComplaintReopenRequest { Reason = "Khách báo thấm lại", RowVersion = closed.RowVersion }, Pm, default))!;
        Assert.Equal("Assigned", reopened.Status);
        Assert.Null(reopened.IsJustified);
        Assert.Contains(reopened.Events, x => x.Note == "Khách báo thấm lại");
        reopened = (await _sut.RecordResolutionAsync(reopened.Id, Resolution(reopened), Pm, default))!;
        closed = (await _sut.CloseAsync(reopened.Id, Close(reopened), Pm, default))!;

        Assert.Equal(1, await _db.ProjectComplaintImprovements.CountAsync());
    }

    [Fact]
    public async Task FixPlan_NeedsAPersonFromTheTeamAndADueDate_AndBecomesAWorkTask()
    {
        var created = await _sut.CreateAsync(Draft(), Author, default);
        created = (await _sut.AssignAsync(created.Id, Assign(Pm, created), Board, default))!;
        var noPerson = Resolution(created);
        noPerson.TaskAssigneeUserId = null;
        Assert.Equal("COMPLAINT_FIX_TASK_MISSING",
            (await Assert.ThrowsAsync<ProjectComplaintException>(() => _sut.RecordResolutionAsync(created.Id, noPerson, Pm, default))).Code);
        var stranger = Resolution(created);
        stranger.TaskAssigneeUserId = Stranger;
        Assert.Equal("COMPLAINT_FIX_TASK_PERSON_INVALID",
            (await Assert.ThrowsAsync<ProjectComplaintException>(() => _sut.RecordResolutionAsync(created.Id, stranger, Pm, default))).Code);
        var toTeam = Resolution(created);
        toTeam.TaskAssigneeUserId = Author;
        var resolved = (await _sut.RecordResolutionAsync(created.Id, toTeam, Pm, default))!;
        var task = await _db.DepartmentWorkTasks.SingleAsync();
        Assert.Equal(Author, task.AssigneeUserId);
        Assert.Equal(Pm, task.ApproverUserId);
        Assert.Equal(ComplaintTaskStep.FixPlan, task.SourceComplaintStep);
        Assert.Equal(task.Id, Assert.Single(resolved.Tasks).TaskId);
        Assert.Contains(await _db.Notifications.ToListAsync(), x => x.UserId == Author && x.Title == "complaint.notice.task");
        // Recording the plan again updates the open task instead of adding another.
        resolved = (await _sut.RecordResolutionAsync(resolved.Id, Resolution(resolved), Pm, default))!;
        task = await _db.DepartmentWorkTasks.SingleAsync();
        Assert.Equal(Pm, task.AssigneeUserId);
        Assert.Null(task.ApproverUserId);
    }
    [Fact]
    public async Task ImprovementTask_FollowsTheCloserAndIsCompletedWhenTheImprovementIsDone()
    {
        var resolved = await ResolvedAsync();
        var noDue = Close(resolved);
        noDue.ImprovementDueOn = null;
        Assert.Equal("COMPLAINT_IMPROVEMENT_DUE_INVALID",
            (await Assert.ThrowsAsync<ProjectComplaintException>(() => _sut.CloseAsync(resolved.Id, noDue, Pm, default))).Code);
        var closed = (await _sut.CloseAsync(resolved.Id, Close(resolved), Pm, default))!;
        var task = await _db.DepartmentWorkTasks.SingleAsync(x => x.SourceComplaintStep == ComplaintTaskStep.Improvement);
        Assert.Equal(Pm, task.AssigneeUserId);
        Assert.Equal(Today().AddDays(14), DateOnly.FromDateTime(task.PlannedEnd));
        Assert.Equal(2, closed.Tasks.Count);
        await _sut.SaveImprovementAsync(closed.Id, new ComplaintImprovementRequest
        {
            Cause = "Lớp chống thấm mỏng",
            Prevention = "Kiểm tra độ dày",
            EffectivenessNote = "Đã kiểm tra sau 2 tuần",
            DueOn = Today().AddDays(14),
            Done = true,
        }, Pm, default);
        task = await _db.DepartmentWorkTasks.SingleAsync(x => x.SourceComplaintStep == ComplaintTaskStep.Improvement);
        Assert.Equal(WorkTaskStatus.Completed, task.Status);
        Assert.Equal(100, task.ProgressPercent);
    }
    [Fact]
    public async Task FixTask_IsCancelledByAWrittenReply_AndFollowsAReassignedHandler()
    {
        var created = await _sut.CreateAsync(Draft(), Author, default);
        created = (await _sut.AssignAsync(created.Id, Assign(Pm, created), Board, default))!;
        var plan = Resolution(created);
        plan.TaskAssigneeUserId = Author;
        var resolved = (await _sut.RecordResolutionAsync(created.Id, plan, Pm, default))!;
        resolved = (await _sut.AssignAsync(resolved.Id, Assign(OtherPm, resolved), Board, default))!;
        Assert.Equal(OtherPm, (await _db.DepartmentWorkTasks.SingleAsync()).ApproverUserId);
        var reply = Resolution(resolved);
        reply.Mode = "WrittenReply";
        reply.TaskAssigneeUserId = null;
        reply.TaskDueOn = null;
        await _sut.RecordResolutionAsync(resolved.Id, reply, OtherPm, default);
        Assert.Equal(WorkTaskStatus.Cancelled, (await _db.DepartmentWorkTasks.SingleAsync()).Status);
    }
    [Fact]
    public async Task ImprovementTask_FinishedInMyWork_IsNotRepeatedWhenTheImprovementIsSavedAgain()
    {
        var resolved = await ResolvedAsync();
        var closed = (await _sut.CloseAsync(resolved.Id, Close(resolved), Pm, default))!;
        var task = await _db.DepartmentWorkTasks.SingleAsync(x => x.SourceComplaintStep == ComplaintTaskStep.Improvement);
        task.Status = WorkTaskStatus.Completed;
        await _db.SaveChangesAsync();
        await _sut.SaveImprovementAsync(closed.Id, new ComplaintImprovementRequest { Cause = "Nguyên nhân", DueOn = Today().AddDays(20) }, Pm, default);
        Assert.Equal(1, await _db.DepartmentWorkTasks.CountAsync(x => x.SourceComplaintStep == ComplaintTaskStep.Improvement));
    }
    [Fact]
    public async Task FixTask_NeedsADueDateThatIsNotInThePast()
    {
        var created = await _sut.CreateAsync(Draft(), Author, default);
        created = (await _sut.AssignAsync(created.Id, Assign(Pm, created), Board, default))!;
        var plan = Resolution(created);
        plan.TaskDueOn = Today().AddDays(-1);
        Assert.Equal("COMPLAINT_FIX_TASK_DUE_INVALID",
            (await Assert.ThrowsAsync<ProjectComplaintException>(() => _sut.RecordResolutionAsync(created.Id, plan, Pm, default))).Code);
    }
    [Fact]
    public async Task Warranty_NeverGetsAnImprovementTask()
    {
        var created = await _sut.CreateAsync(Draft(kind: "Warranty"), Author, default);
        created = (await _sut.AssignAsync(created.Id, Assign(Pm, created), Board, default))!;
        created = (await _sut.RecordResolutionAsync(created.Id, Resolution(created), Pm, default))!;

        var closed = (await _sut.CloseAsync(created.Id, Close(created), Pm, default))!;

        Assert.Null(closed.Improvement);
    }

    [Fact]
    public async Task Improvement_CanBeMarkedDoneOnlyWithCausePreventionAndEffectivenessCheck_ByItsOwner()
    {
        var resolved = await ResolvedAsync();
        var closed = (await _sut.CloseAsync(resolved.Id, Close(resolved), Pm, default))!;

        var incomplete = await Assert.ThrowsAsync<ProjectComplaintException>(() => _sut.SaveImprovementAsync(
            closed.Id, new ComplaintImprovementRequest { Cause = "Sơn lót sai", Prevention = "Kiểm vật tư", Done = true }, Pm, default));
        Assert.Equal("COMPLAINT_IMPROVEMENT_INCOMPLETE", incomplete.Code);
        var early = await Assert.ThrowsAsync<ProjectComplaintException>(() => _sut.SaveImprovementAsync(
            closed.Id, new ComplaintImprovementRequest { DueOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-30) }, Pm, default));
        Assert.Equal("COMPLAINT_IMPROVEMENT_DUE_INVALID", early.Code);
        Assert.Null(await _sut.SaveImprovementAsync(
            closed.Id, new ComplaintImprovementRequest { Cause = "a", Prevention = "b" }, OtherPm, default));

        var done = (await _sut.SaveImprovementAsync(closed.Id, new ComplaintImprovementRequest
        {
            Cause = "Sơn lót sai loại",
            Prevention = "Kiểm vật tư trước khi thi công",
            EffectivenessNote = "Không có khiếu nại thấm mới sau 2 mùa mưa.",
            DueOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30),
            Done = true,
        }, Pm, default))!;
        Assert.NotNull(done.Improvement!.DoneAt);
        Assert.Equal("Không có khiếu nại thấm mới sau 2 mùa mưa.", done.Improvement.EffectivenessNote);
        Assert.NotNull(done.Improvement.DueOn);
        Assert.True(done.Improvement.CanEdit);

        // Saving a done task again (a typo fix) keeps it done and still needs all the texts.
        var again = (await _sut.SaveImprovementAsync(closed.Id, new ComplaintImprovementRequest
        { Cause = "Sơn lót sai loại vật tư", Prevention = "Kiểm vật tư", EffectivenessNote = "Đã kiểm", Done = false }, Pm, default))!;
        Assert.NotNull(again.Improvement!.DoneAt);
        var blanked = await Assert.ThrowsAsync<ProjectComplaintException>(() => _sut.SaveImprovementAsync(
            closed.Id, new ComplaintImprovementRequest { Cause = "Sơn lót sai", Done = false }, Pm, default));
        Assert.Equal("COMPLAINT_IMPROVEMENT_INCOMPLETE", blanked.Code);
    }

    [Fact]
    public async Task Reopen_IsForTheAssignedHandlerOfAClosedTicket()
    {
        var resolved = await ResolvedAsync();
        var request = new ComplaintReopenRequest { Reason = "Khách báo lại", RowVersion = resolved.RowVersion };

        var open = await Assert.ThrowsAsync<ProjectComplaintException>(() => _sut.ReopenAsync(resolved.Id, request, Pm, default));
        Assert.Equal("COMPLAINT_NOT_CLOSED", open.Code);
        var closed = (await _sut.CloseAsync(resolved.Id, Close(resolved), Pm, default))!;
        request.RowVersion = closed.RowVersion;
        Assert.Null(await _sut.ReopenAsync(closed.Id, request, OtherPm, default));
        var author = await Assert.ThrowsAsync<ProjectComplaintException>(() => _sut.ReopenAsync(closed.Id, request, Author, default));
        Assert.Equal("COMPLAINT_NOT_HANDLER", author.Code);
    }

    [Fact]
    public async Task Reopen_ByTheAssigner_WhenTheHandlerLostTheRight_LetsTheTicketMoveOn()
    {
        var resolved = await ResolvedAsync();
        var closed = (await _sut.CloseAsync(resolved.Id, Close(resolved), Pm, default))!;
        _grants.Remove((Pm, ProjectComplaintService.HandlePermission));
        var reason = new ComplaintReopenRequest { Reason = "Khách báo thấm lại", RowVersion = closed.RowVersion };

        var stranger = await Assert.ThrowsAsync<ProjectComplaintException>(() => _sut.ReopenAsync(closed.Id, reason, Author, default));
        Assert.Equal("COMPLAINT_NOT_HANDLER", stranger.Code);
        var reopened = (await _sut.ReopenAsync(closed.Id, reason, Board, default))!;
        Assert.Equal("Assigned", reopened.Status);
        reopened = (await _sut.AssignAsync(reopened.Id, Assign(OtherPm, reopened), Board, default))!;
        Assert.Equal(OtherPm, reopened.AssigneeUserId);
    }

    [Fact]
    public async Task Reopen_KeepsTheFirstAnswerAndConfirmationInTheHistory()
    {
        var resolved = await ResolvedAsync();
        var closed = (await _sut.CloseAsync(resolved.Id, Close(resolved, note: "Khách đã ký biên bản"), Pm, default))!;

        var reopened = (await _sut.ReopenAsync(closed.Id,
            new ComplaintReopenRequest { Reason = "Khách báo thấm lại", RowVersion = closed.RowVersion }, Pm, default))!;

        Assert.Null(reopened.ResolutionNote);
        Assert.Null(reopened.CustomerConfirmationNote);
        Assert.Contains(reopened.Events, x => x.Note == "Sửa lại lớp chống thấm tường tầng 2.");
        Assert.Contains(reopened.Events, x => x.Note == "Khách đã ký biên bản");
    }

    [Fact]
    public async Task Close_AfterReopeningAndReassigning_HandsTheImprovementToTheNewCloser()
    {
        var resolved = await ResolvedAsync();
        var closed = (await _sut.CloseAsync(resolved.Id, Close(resolved), Pm, default))!;
        var reopened = (await _sut.ReopenAsync(closed.Id,
            new ComplaintReopenRequest { Reason = "Khách báo thấm lại", RowVersion = closed.RowVersion }, Pm, default))!;
        reopened = (await _sut.AssignAsync(reopened.Id, Assign(OtherPm, reopened), Board, default))!;
        var plan = Resolution(reopened);
        plan.TaskAssigneeUserId = OtherPm;
        reopened = (await _sut.RecordResolutionAsync(reopened.Id, plan, OtherPm, default))!;

        closed = (await _sut.CloseAsync(reopened.Id, Close(reopened), OtherPm, default))!;

        Assert.Equal(OtherPm, closed.Improvement!.OwnerUserId);
        Assert.Equal(OtherPm, (await _db.DepartmentWorkTasks.SingleAsync(x => x.SourceComplaintStep == ComplaintTaskStep.Improvement)).AssigneeUserId);
        Assert.Equal(1, await _db.ProjectComplaintImprovements.CountAsync());
    }

    [Fact]
    public async Task Create_TakesTodayFromTheAdminDisplayTimeZone()
    {
        _db.SiteSettings.Add(new SiteSettings { DisplayTimeZoneId = "Pacific/Kiritimati" });
        await _db.SaveChangesAsync();
        var today = await DisplaySettings.TodayAsync(_db, default);

        Assert.Equal("New", (await _sut.CreateAsync(Draft(receivedOn: today), Author, default)).Status);
        var tomorrow = await Assert.ThrowsAsync<ProjectComplaintException>(() =>
            _sut.CreateAsync(Draft(receivedOn: today.AddDays(1)), Author, default));
        Assert.Equal("COMPLAINT_RECEIVED_DATE_INVALID", tomorrow.Code);
    }

    [Fact]
    public async Task ShortReplyAndShortReopenReason_AreRefusedWithAReadableCode()
    {
        var assigned = await AssignedAsync();
        var shortReply = Resolution(assigned);
        shortReply.Note = " a ";
        var reply = await Assert.ThrowsAsync<ProjectComplaintException>(() => _sut.RecordResolutionAsync(assigned.Id, shortReply, Pm, default));
        Assert.Equal("COMPLAINT_NOTE_SHORT", reply.Code);

        var resolved = (await _sut.RecordResolutionAsync(assigned.Id, Resolution(assigned), Pm, default))!;
        var closed = (await _sut.CloseAsync(resolved.Id, Close(resolved), Pm, default))!;
        var reason = await Assert.ThrowsAsync<ProjectComplaintException>(() => _sut.ReopenAsync(
            closed.Id, new ComplaintReopenRequest { Reason = "  ", RowVersion = closed.RowVersion }, Pm, default));
        Assert.Equal("COMPLAINT_REASON_SHORT", reason.Code);
    }

    [Fact]
    public async Task Close_AfterReopening_NeedsANewConfirmation_NotTheOldFile()
    {
        var resolved = await ResolvedAsync();
        resolved = (await _sut.AddFileAsync(resolved.Id, "CustomerConfirmation", new Mock<IFormFile>().Object, Pm, default))!;
        var closed = (await _sut.CloseAsync(resolved.Id, Close(resolved, note: null), Pm, default))!;
        await Task.Delay(20);
        var reopened = (await _sut.ReopenAsync(closed.Id, new ComplaintReopenRequest { Reason = "Khách báo thấm lại", RowVersion = closed.RowVersion }, Pm, default))!;
        reopened = (await _sut.RecordResolutionAsync(reopened.Id, Resolution(reopened), Pm, default))!;

        var oldFileOnly = await Assert.ThrowsAsync<ProjectComplaintException>(() =>
            _sut.CloseAsync(reopened.Id, Close(reopened, note: null), Pm, default));
        Assert.Equal("COMPLAINT_CONFIRMATION_MISSING", oldFileOnly.Code);

        await Task.Delay(20);
        reopened = (await _sut.AddFileAsync(reopened.Id, "CustomerConfirmation", new Mock<IFormFile>().Object, Pm, default))!;
        Assert.Equal("Closed", (await _sut.CloseAsync(reopened.Id, Close(reopened, note: null), Pm, default))!.Status);
    }

    [Fact]
    public async Task References_GiveProjectsOnlyToThoseWhoFile_AndHandlersOnlyToThoseWhoAssign()
    {
        var stranger = await _sut.GetReferencesAsync(Stranger, default);
        Assert.Empty(stranger.Projects);
        Assert.Empty(stranger.Handlers);

        _grants.Add((Author, ProjectComplaintService.Module + ".create"));
        var author = await _sut.GetReferencesAsync(Author, default);
        Assert.Single(author.Projects);
        Assert.Empty(author.Handlers);
        Assert.Equal(2, (await _sut.GetReferencesAsync(Board, default)).Handlers.Count);
    }

    [Fact]
    public async Task Handlers_WithTheSameName_AreToldApartByPhone()
    {
        (await _db.Users.FindAsync(OtherPm))!.FullName = "User 3";
        await _db.SaveChangesAsync();

        var references = await _sut.GetReferencesAsync(Board, default);

        Assert.Equal(["User 3 · 0900000003", "User 3 · 0900000004"], references.Handlers.Select(x => x.Name));
    }

    [Fact]
    public async Task ComplaintUses_FollowTicketVisibility_AndKeepBothParticipantsOwnHistory()
    {
        var assigned = await AssignedAsync();
        var delegation = await DelegateAsync(Pm, OtherPm);
        await _sut.RecordResolutionAsync(assigned.Id, Resolution(assigned), OtherPm, default);
        delegation.RevokedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        var service = new ApprovalDelegationService(_db, null!, _permissions.Object, null!, null!,
            NullLogger<ApprovalDelegationService>.Instance, _sut, null!, _access.Object);
        _grants.Add((Stranger, ProjectComplaintService.ViewPermission));

        Assert.Empty(await service.UsesAsync(Stranger, PendingApprovalSources.Complaint, assigned.Id));
        foreach (var viewer in new[] { Board, Author, Pm, OtherPm })
            Assert.Single(await service.UsesAsync(viewer, PendingApprovalSources.Complaint, assigned.Id));

        _access.Setup(x => x.GetAccessibleOperationalProjectIdsAsync(Stranger, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { _projectId });
        Assert.Single(await service.UsesAsync(Stranger, PendingApprovalSources.Complaint, assigned.Id));
    }

    [Fact]
    public async Task ADelegate_HandlesTheHandlersTicket_AndBothPeopleAreKept()
    {
        var assigned = await AssignedAsync();
        await DelegateAsync(Pm, OtherPm);

        var seen = (await _sut.GetAsync(OtherPm, assigned.Id, default))!;
        Assert.True(seen.CanHandle);
        Assert.Equal("User 3", seen.OnBehalfOfName);
        var resolved = (await _sut.RecordResolutionAsync(assigned.Id, Resolution(seen), OtherPm, default))!;
        var closed = (await _sut.CloseAsync(resolved.Id, Close(resolved), OtherPm, default))!;

        // The handler stays the person behind the ticket: the improvement is theirs, not the delegate's.
        Assert.Equal(Pm, closed.Improvement!.OwnerUserId);
        var fixTask = await _db.DepartmentWorkTasks.SingleAsync(x => x.SourceComplaintStep == ComplaintTaskStep.FixPlan);
        Assert.Null(fixTask.ApproverUserId);
        Assert.Contains(closed.Events, x => x.ToStatus == "Closed" && x.ActorUserId == OtherPm);
        var reopened = (await _sut.ReopenAsync(closed.Id,
            new ComplaintReopenRequest { Reason = "Khách báo lại", RowVersion = closed.RowVersion }, OtherPm, default))!;
        await _sut.AddFileAsync(reopened.Id, "CustomerConfirmation", new Mock<IFormFile>().Object, OtherPm, default);
        var uses = await _db.ApprovalDelegationUses.Include(x => x.ApprovalDelegation).OrderBy(x => x.Id).ToListAsync();
        Assert.Equal(["resolve", "close", "reopen", "upload"], uses.Select(x => x.Action));
        Assert.All(uses, x => Assert.Equal((Pm, OtherPm),
            (x.ApprovalDelegation.DelegatorUserId, x.ApprovalDelegation.DelegateUserId)));
    }

    [Theory]
    [InlineData(null, 0, 2)]
    [InlineData("Quote", 0, 2)]
    [InlineData("Complaint", -3, -1)]
    [InlineData("Complaint", 1, 3)]
    public async Task ADelegation_ThatDoesNotNameTicketsOrIsNotInForce_GivesNothing(string? sources, int from, int to)
    {
        var assigned = await AssignedAsync();
        await DelegateAsync(Pm, OtherPm, sources, from, to);

        Assert.Null(await _sut.GetAsync(OtherPm, assigned.Id, default));
        Assert.Null(await _sut.RecordResolutionAsync(assigned.Id, Resolution(assigned), OtherPm, default));
    }

    [Fact]
    public async Task ARevokedDelegation_EndsTheRightAtOnce()
    {
        var assigned = await AssignedAsync();
        var delegation = await DelegateAsync(Pm, OtherPm);
        delegation.RevokedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        Assert.Null(await _sut.GetAsync(OtherPm, assigned.Id, default));
    }

    [Fact]
    public async Task TheAuthor_NeverHandlesTheirOwnTicket_NotEvenAsADelegate()
    {
        _grants.Add((Author, ProjectComplaintService.HandlePermission));
        var assigned = await AssignedAsync();
        await DelegateAsync(Pm, Author);

        var error = await Assert.ThrowsAsync<ProjectComplaintException>(() =>
            _sut.RecordResolutionAsync(assigned.Id, Resolution(assigned), Author, default));

        Assert.Equal("COMPLAINT_DELEGATE_IS_AUTHOR", error.Code);
    }

    [Fact]
    public async Task ATicketFiledAfterItWasReceived_KeepsItsLateDays_WhenTheTimeZoneChanges()
    {
        var today = await DisplaySettings.TodayAsync(_db, default);
        Assert.Equal(0, (await _sut.CreateAsync(Draft(receivedOn: today), Author, default)).LateEntryDays);
        var late = await _sut.CreateAsync(Draft(receivedOn: today.AddDays(-3)), Author, default);
        Assert.Equal(3, late.LateEntryDays);

        var settings = await _db.SiteSettings.SingleOrDefaultAsync();
        if (settings is null) _db.SiteSettings.Add(settings = new SiteSettings());
        settings.DisplayTimeZoneId = "Pacific/Kiritimati";
        await _db.SaveChangesAsync();

        Assert.Equal(3, (await _sut.GetAsync(Author, late.Id, default))!.LateEntryDays);
    }

    [Fact]
    public async Task TheDeadline_FollowsTheDaysOfTheKind_AndAReopeningCountsFromToday()
    {
        var today = await DisplaySettings.TodayAsync(_db, default);
        Assert.Null((await NewAsync()).DueOn);
        await SetDaysAsync(complaint: 3, warranty: 10);
        Assert.Equal(today.AddDays(10), (await _sut.CreateAsync(Draft("Warranty", receivedOn: today), Author, default)).DueOn);

        var created = await _sut.CreateAsync(Draft(receivedOn: today.AddDays(-5)), Author, default);
        Assert.Equal(today.AddDays(-2), created.DueOn);
        Assert.True(created.IsOverdue);
        var assigned = (await _sut.AssignAsync(created.Id, Assign(Pm, created), Board, default))!;
        var resolved = (await _sut.RecordResolutionAsync(assigned.Id, Resolution(assigned), Pm, default))!;
        var closed = (await _sut.CloseAsync(resolved.Id, Close(resolved), Pm, default))!;
        Assert.False(closed.IsOverdue);
        var reopened = (await _sut.ReopenAsync(closed.Id,
            new ComplaintReopenRequest { Reason = "Khách báo lại", RowVersion = closed.RowVersion }, Pm, default))!;

        Assert.Equal(today.AddDays(3), reopened.DueOn);
        Assert.Equal(today.AddDays(-2), reopened.Events[0].DueOn);
    }

    [Fact]
    public async Task AnOverdueTicket_IsRemindedOncePerRound_AndNotOnceClosed()
    {
        var today = await DisplaySettings.TodayAsync(_db, default);
        await SetDaysAsync(complaint: 1, warranty: 0);
        var created = await _sut.CreateAsync(Draft(receivedOn: today.AddDays(-5)), Author, default);
        var assigned = (await _sut.AssignAsync(created.Id, Assign(Pm, created), Board, default))!;
        await DelegateAsync(Pm, OtherPm);

        Assert.Equal(1, await Reminders().NotifyDueAsync(default));
        Assert.Equal(0, await Reminders().NotifyDueAsync(default));
        Assert.Equal(new[] { Pm, OtherPm }, await RemindedAsync());

        var resolved = (await _sut.RecordResolutionAsync(assigned.Id,
            Resolution((await _sut.GetAsync(Pm, assigned.Id, default))!), Pm, default))!;
        var closed = (await _sut.CloseAsync(resolved.Id, Close(resolved), Pm, default))!;
        (await _db.ProjectComplaints.SingleAsync()).OverdueReminderSentAt = null;
        await _db.SaveChangesAsync();
        Assert.Equal(0, await Reminders().NotifyDueAsync(default));

        await _sut.ReopenAsync(closed.Id, new ComplaintReopenRequest
        { Reason = "Khách báo lại", RowVersion = (await _sut.GetAsync(Pm, closed.Id, default))!.RowVersion }, Pm, default);
        var ticket = await _db.ProjectComplaints.SingleAsync();
        Assert.Null(ticket.OverdueReminderSentAt);
        ticket.DueOn = today.AddDays(-1);
        await _db.SaveChangesAsync();
        Assert.Equal(1, await Reminders().NotifyDueAsync(default));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnOverdueTicketNobodyCanHandle_IsRemindedToTheAssigners(bool handlerLostTheRight)
    {
        var today = await DisplaySettings.TodayAsync(_db, default);
        await SetDaysAsync(complaint: 1, warranty: 0);
        var created = await _sut.CreateAsync(Draft(receivedOn: today.AddDays(-5)), Author, default);
        if (handlerLostTheRight)
        {
            await _sut.AssignAsync(created.Id, Assign(Pm, created), Board, default);
            _grants.Remove((Pm, ProjectComplaintService.HandlePermission));
        }

        Assert.Equal(1, await Reminders().NotifyDueAsync(default));
        Assert.Equal(new[] { Board }, await RemindedAsync());
    }

    private ComplaintOverdueReminderService Reminders() =>
        new(_db, _permissions.Object, NullLogger<ComplaintOverdueReminderService>.Instance);

    private Task<List<int>> RemindedAsync() => _db.Notifications
        .Where(x => x.Title == ComplaintOverdueReminderService.NoticeTitleKey)
        .Select(x => x.UserId).OrderBy(x => x).ToListAsync();

    [Fact]
    public async Task ADelegateWhoFiledTheTicket_IsToldWhoTheyCannotActFor()
    {
        var created = await _sut.CreateAsync(Draft(), Author, default);
        await _sut.AssignAsync(created.Id, Assign(Pm, created), Board, default);
        _grants.Add((Author, ProjectComplaintService.HandlePermission));
        await DelegateAsync(Pm, Author);

        var seen = (await _sut.GetAsync(Author, created.Id, default))!;

        Assert.False(seen.CanHandle);
        Assert.Null(seen.OnBehalfOfName);
        Assert.NotNull(seen.OwnTicketHandlerName);
    }

    private async Task SetDaysAsync(int complaint, int warranty)
    {
        var settings = await _db.SiteSettings.SingleOrDefaultAsync();
        if (settings is null) _db.SiteSettings.Add(settings = new SiteSettings());
        settings.ComplaintHandlingDays = complaint;
        settings.WarrantyHandlingDays = warranty;
        await _db.SaveChangesAsync();
    }

    private async Task<ApprovalDelegation> DelegateAsync(int from, int to, string? sources = "Complaint", int start = 0, int end = 2)
    {
        var today = await DisplaySettings.TodayAsync(_db, default);
        var delegation = new ApprovalDelegation
        {
            DelegatorUserId = from,
            DelegateUserId = to,
            StartDate = today.AddDays(start),
            EndDate = today.AddDays(end),
            Sources = sources,
            Reason = "Nghỉ phép",
            CreatedByUserId = from,
        };
        _db.ApprovalDelegations.Add(delegation);
        await _db.SaveChangesAsync();
        return delegation;
    }

    private async Task<ComplaintResponse> NewAsync() => await _sut.CreateAsync(Draft(), Author, default);

    private async Task<ComplaintResponse> AssignedAsync()
    {
        var created = await NewAsync();
        return (await _sut.AssignAsync(created.Id, Assign(Pm, created), Board, default))!;
    }

    private async Task<ComplaintResponse> ResolvedAsync()
    {
        var assigned = await AssignedAsync();
        return (await _sut.RecordResolutionAsync(assigned.Id, Resolution(assigned), Pm, default))!;
    }

    private ComplaintCreateRequest Draft(string kind = "Complaint", string content = "Khách báo thấm tường tầng 2 sau mưa.", DateOnly? receivedOn = null) => new()
    {
        OperationalProjectId = _projectId,
        Kind = kind,
        Content = content,
        ReceivedOn = receivedOn ?? DateOnly.FromDateTime(DateTime.UtcNow),
    };

    private static ComplaintAssignRequest Assign(int user, ComplaintResponse from) => new() { AssigneeUserId = user, RowVersion = from.RowVersion };

    private static ComplaintResolutionRequest Resolution(ComplaintResponse from) => new()
    {
        Mode = "FixPlan",
        Note = "Sửa lại lớp chống thấm tường tầng 2.",
        TaskAssigneeUserId = Pm,
        TaskDueOn = Today(),
        RowVersion = from.RowVersion,
    };
    // The service compares with today in the display time zone, which leads UTC from 17:00 to midnight UTC.
    private static DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, DisplaySettings.VietnamTimeZone));

    private static ComplaintCloseRequest Close(ComplaintResponse from, string? note = "Khách đã ký biên bản", DateOnly? confirmedOn = default, bool? justified = true) => new()
    {
        CustomerConfirmationNote = note,
        CustomerConfirmedOn = confirmedOn ?? DateOnly.FromDateTime(DateTime.UtcNow),
        IsJustified = justified,
        ImprovementDueOn = Today().AddDays(14),
        RowVersion = from.RowVersion,
    };

    private void Seed()
    {
        var group = new RoleGroup { Code = "TEST", LabelKey = "rbac.group.test" };
        _db.RoleGroups.Add(group);
        _db.SaveChanges();
        foreach (var id in new[] { Author, Board, Pm, OtherPm, Stranger })
            _db.Users.Add(new ApplicationUser
            {
                Id = id,
                PhoneNumber = $"090000000{id}",
                FullName = $"User {id}",
                IsActive = true,
                DepartmentRoleGroupId = group.Id,
            });
        var customer = new Customer { Name = "Cơ khí Hòa Bình", Type = CustomerType.Company, SourceCode = "referral" };
        var project = new OperationalProject { Code = "PJ-KN", Name = "Nhà xưởng", Customer = customer, ProjectManagerUserId = Pm };
        _db.OperationalProjects.Add(project);
        _db.SaveChanges();
        _projectId = project.Id;
        _db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = Author,
            Position = "Site engineer",
            StartedAt = DateTime.UtcNow.AddDays(-30),
        });
        _db.SaveChanges();
    }
}
