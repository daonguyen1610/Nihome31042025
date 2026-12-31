using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>NICON PH-09 / M-08: the site asks for extra days, the PM of the project decides, the baseline stays put.</summary>
public sealed class ScheduleExtensionServiceTests : IDisposable
{
    private const int Site = 1, Pm = 2, OtherPm = 3;
    private static readonly DateTime ContractEnd = new(2027, 6, 30);
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly Mock<IProjectDocumentService> _documents = new();
    private readonly HashSet<long> _unreadable = [];
    private readonly ScheduleExtensionService _sut;
    private int _projectId, _taskId;

    public ScheduleExtensionServiceTests()
    {
        _permissions.Setup(x => x.HasAsync(It.IsIn(Pm, OtherPm), ScheduleExtensionService.ApprovePermission, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _documents.Setup(x => x.ListAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int projectId, int _, bool _, CancellationToken _) => _db.ProjectDocuments
                .Where(x => x.OperationalProjectId == projectId && !_unreadable.Contains(x.Id))
                .Select(x => new ProjectDocumentResponse { Id = x.Id }).ToList());
        _sut = new ScheduleExtensionService(_db, _permissions.Object, _documents.Object);
        Seed();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task SevenDays_GoToThePmOfTheProject_AndApprovalLeavesTheTaskUntouched()
    {
        var request = await SubmittedAsync(7);
        Assert.Equal("GH-01", request.Code);
        Assert.Equal("Submitted", request.Status);
        Assert.Equal(Pm, request.ApproverUserId);
        Assert.Equal(new DateOnly(2027, 3, 8), request.NewEnd);
        Assert.Contains(await _db.Notifications.ToListAsync(), x => x.UserId == Pm && x.Module == ScheduleExtensionService.Module);

        request = (await _sut.DecideAsync(_projectId, request.Id, Decision(true, request.RowVersion), Pm, default))!;

        Assert.Equal("Approved", request.Status);
        // The baseline moves only when Phòng CM creates a new version that picks this request.
        Assert.Equal(new DateOnly(2027, 3, 1), (await _db.ConstructionTasks.SingleAsync()).PlannedEnd);
        Assert.Contains(await _db.Notifications.ToListAsync(), x => x.UserId == Site && x.Title == "scheduleExtension.notice.approved");
    }

    [Fact]
    public async Task OnlyThePmOfThisProjectDecides_AndTheRequesterNever()
    {
        var request = await SubmittedAsync(7);

        var other = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.DecideAsync(_projectId, request.Id, Decision(true, request.RowVersion), OtherPm, default));
        Assert.Contains("PM của dự án", other.Message);
        var self = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.DecideAsync(_projectId, request.Id, Decision(true, request.RowVersion), Site, default));
        Assert.Contains("Người lập", self.Message);
        Assert.Equal("Submitted", (await _sut.GetAsync(_projectId, request.Id, default))!.Status);
    }

    [Fact]
    public async Task Return_NeedsAReason_AndTheRequesterCanSendItAgain()
    {
        var request = await SubmittedAsync(7);
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.DecideAsync(_projectId, request.Id, Decision(false, request.RowVersion), Pm, default));

        request = (await _sut.DecideAsync(_projectId, request.Id, Decision(false, request.RowVersion, "Thiếu biên bản mưa"), Pm, default))!;
        Assert.Equal("Returned", request.Status);
        Assert.Equal("Thiếu biên bản mưa", request.DecisionNote);

        request = (await _sut.SubmitAsync(_projectId, request.Id, request.RowVersion, Site, default))!;
        Assert.Equal("Submitted", request.Status);
        Assert.Null(request.DecisionNote);
    }

    [Fact]
    public async Task NewDateAfterContractEnd_RaisesAWarning_WithoutBlockingApproval()
    {
        var request = await SubmittedAsync(130);
        Assert.True(request.ExceedsContractEnd);
        Assert.Equal(DateOnly.FromDateTime(ContractEnd), request.ContractEndDate);

        request = (await _sut.DecideAsync(_projectId, request.Id, Decision(true, request.RowVersion), Pm, default))!;
        Assert.Equal("Approved", request.Status);

        Assert.False((await SubmittedAsync(7)).ExceedsContractEnd);
    }

    [Fact]
    public async Task SubmitIsBlocked_WhenThePmHasNoApproveRight_AndNamesThePermission()
    {
        _permissions.Setup(x => x.HasAsync(Pm, ScheduleExtensionService.ApprovePermission, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var draft = await _sut.CreateAsync(_projectId, Draft(7), Site, default);

        var blocked = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.SubmitAsync(_projectId, draft.Id, draft.RowVersion, Site, default));
        Assert.Contains(ScheduleExtensionService.ApprovePermission, blocked.Message);
        Assert.Equal("Draft", (await _sut.GetAsync(_projectId, draft.Id, default))!.Status);
    }

    [Fact]
    public async Task RequesterWhoIsThePm_CannotSendTheirOwnRequest()
    {
        var draft = await _sut.CreateAsync(_projectId, Draft(7), Pm, default);
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.SubmitAsync(_projectId, draft.Id, draft.RowVersion, Pm, default));
    }

    [Theory]
    [InlineData("Unknown")]
    [InlineData("")]
    public async Task UnknownCause_IsRefused(string cause)
    {
        var request = Draft(7);
        request.Cause = cause;
        await Assert.ThrowsAsync<ConstructionOperationException>(() => _sut.CreateAsync(_projectId, request, Site, default));
    }

    [Fact]
    public async Task EvidenceAndTask_MustBelongToTheProject()
    {
        var foreignDocument = Draft(7);
        foreignDocument.EvidenceDocumentIds = [999];
        await Assert.ThrowsAsync<ConstructionOperationException>(() => _sut.CreateAsync(_projectId, foreignDocument, Site, default));

        var foreignTask = Draft(7);
        foreignTask.ConstructionTaskId = _taskId + 100;
        await Assert.ThrowsAsync<ConstructionOperationException>(() => _sut.CreateAsync(_projectId, foreignTask, Site, default));
    }

    [Fact]
    public async Task EvidenceTheRequesterCannotRead_IsRefused()
    {
        var document = new ProjectDocument { OperationalProjectId = _projectId, OriginalFileName = "hop-dong.pdf" };
        _db.ProjectDocuments.Add(document);
        await _db.SaveChangesAsync();
        _unreadable.Add(document.Id);
        var form = Draft(7);
        form.EvidenceDocumentIds = [document.Id];

        await Assert.ThrowsAsync<ConstructionOperationException>(() => _sut.CreateAsync(_projectId, form, Site, default));

        Assert.Empty(await _db.ScheduleExtensionRequests.ToListAsync());
    }

    [Fact]
    public async Task PmChangedWhileWaiting_TheNewPmIsShownAsApprover()
    {
        var request = await SubmittedAsync(7);
        (await _db.OperationalProjects.SingleAsync()).ProjectManagerUserId = OtherPm;
        await _db.SaveChangesAsync();

        var waiting = (await _sut.GetAsync(_projectId, request.Id, default))!;

        Assert.Equal(OtherPm, waiting.ApproverUserId);
        Assert.Equal($"User {OtherPm}", waiting.ApproverName);
        Assert.Equal(OtherPm, Assert.Single(await _sut.ListAsync(_projectId, default)).ApproverUserId);
    }

    [Fact]
    public async Task ReturnedRequestMovedToAnotherTask_ShowsThatTasksEnd()
    {
        var request = await SubmittedAsync(7);
        request = (await _sut.DecideAsync(_projectId, request.Id, Decision(false, request.RowVersion, "Sai công việc"), Pm, default))!;
        var other = new ConstructionTask
        {
            OperationalProjectId = _projectId,
            TaskCode = "T-02",
            Name = "Lắp dựng cột",
            PlannedStart = new DateOnly(2027, 3, 1),
            PlannedEnd = new DateOnly(2027, 4, 1),
        };
        _db.ConstructionTasks.Add(other);
        await _db.SaveChangesAsync();
        var edit = Draft(7);
        edit.ConstructionTaskId = other.Id;
        edit.RowVersion = request.RowVersion;

        request = (await _sut.UpdateAsync(_projectId, request.Id, edit, Site, default))!;

        Assert.Equal(new DateOnly(2027, 4, 1), request.TaskPlannedEnd);
        Assert.Equal(new DateOnly(2027, 4, 8), request.NewEnd);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SubmitIsRefused_WhenTheTaskOrTheEvidenceIsGoneSinceSaving(bool taskCancelled)
    {
        var document = new ProjectDocument { OperationalProjectId = _projectId, OriginalFileName = "bien-ban-mua.pdf" };
        _db.ProjectDocuments.Add(document);
        await _db.SaveChangesAsync();
        var form = Draft(7);
        form.EvidenceDocumentIds = [document.Id];
        var draft = await _sut.CreateAsync(_projectId, form, Site, default);
        if (taskCancelled) (await _db.ConstructionTasks.SingleAsync()).Status = ConstructionTaskStatus.Cancelled;
        else document.DeletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.SubmitAsync(_projectId, draft.Id, draft.RowVersion, Site, default));

        Assert.Equal("Draft", (await _sut.GetAsync(_projectId, draft.Id, default))!.Status);
        Assert.Empty(await _db.Notifications.ToListAsync());
    }

    [Fact]
    public async Task TaskCancelledAfterSubmit_CanBeReturnedButNotApproved()
    {
        var request = await SubmittedAsync(7);
        (await _db.ConstructionTasks.SingleAsync()).Status = ConstructionTaskStatus.Cancelled;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.DecideAsync(_projectId, request.Id, Decision(true, request.RowVersion), Pm, default));
        var returned = await _sut.DecideAsync(_projectId, request.Id, Decision(false, request.RowVersion, "Công việc đã hủy"), Pm, default);

        Assert.Equal("Returned", returned!.Status);
    }

    [Fact]
    public async Task ExplanationTooShortAfterTrimming_IsRefused()
    {
        var request = Draft(7);
        request.Explanation = "Mưa          ";

        await Assert.ThrowsAsync<ConstructionOperationException>(() => _sut.CreateAsync(_projectId, request, Site, default));
    }

    [Fact]
    public async Task EvidenceAlreadyAttached_IsKept_WhenTheRequesterCanNoLongerReadIt()
    {
        var document = new ProjectDocument { OperationalProjectId = _projectId, OriginalFileName = "bien-ban.pdf" };
        _db.ProjectDocuments.Add(document);
        await _db.SaveChangesAsync();
        var form = Draft(7);
        form.EvidenceDocumentIds = [document.Id];
        var draft = await _sut.CreateAsync(_projectId, form, Site, default);
        _unreadable.Add(document.Id);
        form.ExtraDays = 9;
        form.RowVersion = draft.RowVersion;

        var saved = await _sut.UpdateAsync(_projectId, draft.Id, form, Site, default);

        Assert.Equal(9, saved!.ExtraDays);
    }

    private async Task<NihomeBackend.Models.DTOs.Responses.ScheduleExtensionResponse> SubmittedAsync(int days)
    {
        var draft = await _sut.CreateAsync(_projectId, Draft(days), Site, default);
        return (await _sut.SubmitAsync(_projectId, draft.Id, draft.RowVersion, Site, default))!;
    }

    private ScheduleExtensionUpsertRequest Draft(int days) => new()
    {
        ConstructionTaskId = _taskId,
        ExtraDays = days,
        Cause = nameof(ScheduleExtensionCause.Weather),
        Explanation = "Mưa kéo dài, không đổ bê tông được.",
    };

    private static ScheduleExtensionDecisionRequest Decision(bool approved, string rowVersion, string? note = null) =>
        new() { Approved = approved, Note = note, RowVersion = rowVersion };

    private void Seed()
    {
        foreach (var id in new[] { Site, Pm, OtherPm })
            _db.Users.Add(new ApplicationUser { Id = id, PhoneNumber = $"090000000{id}", FullName = $"User {id}", IsActive = true });
        var customer = new Customer { Name = "Cơ khí Hòa Bình", Type = CustomerType.Company, SourceCode = "referral" };
        var project = new OperationalProject { Code = "PJ-GH", Name = "Nhà xưởng", Customer = customer, ProjectManagerUserId = Pm };
        _db.OperationalProjects.Add(project);
        _db.SaveChanges();
        _db.Contracts.Add(new Contract
        {
            ContractNumber = "HD-GH-01",
            CustomerId = customer.Id,
            OperationalProjectId = project.Id,
            Direction = ContractDirection.Upstream,
            Status = ContractStatus.InProgress,
            SignedDate = DateTime.UtcNow.AddDays(-30),
            EndDate = ContractEnd,
            Value = 1_000_000_000m,
        });
        var task = new ConstructionTask
        {
            OperationalProjectId = project.Id,
            TaskCode = "T-01",
            Name = "Đổ bê tông móng",
            PlannedStart = new DateOnly(2027, 1, 1),
            PlannedEnd = new DateOnly(2027, 3, 1),
        };
        _db.ConstructionTasks.Add(task);
        _db.SaveChanges();
        _projectId = project.Id;
        _taskId = task.Id;
    }
}
