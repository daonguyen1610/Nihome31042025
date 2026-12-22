using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

/// <summary>NICON PH-07 / TC-M04: BCH plans, submits, gets approval, distributes and recalls site shop drawings.</summary>
public sealed class SiteSubmittalServiceTests : IDisposable
{
    private const int Site = 1, Designer = 2, Outsider = 3, Pm = 4, Accountant = 5;
    private readonly FailingDb _db;
    private readonly Mock<INotificationService> _notifications = new();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly Mock<IRfiService> _rfis = new();
    private readonly Mock<IBusinessDocumentStorageService> _storage = new();
    private readonly List<string> _deleted = [];
    private readonly SiteSubmittalService _sut;
    private readonly DateOnly _today;
    private int _projectId;

    public SiteSubmittalServiceTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        _db = new FailingDb(options);
        _db.Database.EnsureCreated();
        _today = DateOnly.FromDateTime(DisplaySettings.TodayIn(DisplaySettings.ZoneAsync(_db, default).Result));
        // The accountant is a project member whose role cannot open the register.
        _rfis.Setup(x => x.GetRespondersAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(
            new RfiRespondersResponse(
                [new(Site, "Chỉ huy trưởng", "CHT"), new(Designer, "KTS", "KTS"), new(Pm, "PM", "PM"), new(Accountant, "Kế toán", "KT")], null));
        _permissions.Setup(x => x.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(), SiteSubmittalService.ViewPermission, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string _, CancellationToken _) => (IReadOnlySet<int>)ids.Where(id => id != Accountant).ToHashSet());
        _storage.Setup(x => x.StoreAsync(It.IsAny<IFormFile?>(), BusinessDocumentArea.SiteSubmittals, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IFormFile? file, BusinessDocumentArea _, CancellationToken _) => new BusinessDocumentUploadResponse
            {
                Path = $"/files/business-documents/site-submittals/{Guid.NewGuid():N}.pdf",
                OriginalFileName = file!.FileName,
                FileSize = file.Length,
                ContentType = "application/pdf",
            });
        _storage.Setup(x => x.Delete(It.IsAny<string?>(), BusinessDocumentArea.SiteSubmittals)).Callback((string? path, BusinessDocumentArea _) => _deleted.Add(path!)).Returns(true);
        _sut = new SiteSubmittalService(_db, _notifications.Object, _permissions.Object, _rfis.Object, _storage.Object, NullLogger<SiteSubmittalService>.Instance);
        Seed();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Create_NumbersPerProject_AndShowsTheDaysLate()
    {
        var late = await _sut.CreateAsync(_projectId, Plan(_today.AddDays(-5)), Site, default);
        var onTime = await _sut.CreateAsync(_projectId, Plan(_today.AddDays(3)), Site, default);
        var today = await _sut.CreateAsync(_projectId, Plan(_today), Site, default);

        Assert.Equal([1, 2, 3], new[] { late.Number, onTime.Number, today.Number });
        Assert.Equal("Planned", late.Status);
        Assert.Equal(5, late.LateDays);
        Assert.Equal(0, onTime.LateDays);
        Assert.Equal(0, today.LateDays);
        Assert.Equal([5, 0, 0], (await _sut.ListAsync(_projectId, default)).Select(x => x.LateDays));
    }

    [Theory]
    [InlineData(SiteSubmittalStatus.Planned, 4, 0, 4)]
    [InlineData(SiteSubmittalStatus.Submitted, 4, 2, 2)]
    [InlineData(SiteSubmittalStatus.ChangesRequested, 4, 2, 2)]
    [InlineData(SiteSubmittalStatus.Submitted, 4, 0, 0)]
    [InlineData(SiteSubmittalStatus.ChangesRequested, 4, 0, 0)]
    [InlineData(SiteSubmittalStatus.Approved, 4, 2, 0)]
    [InlineData(SiteSubmittalStatus.Distributed, 4, 2, 0)]
    [InlineData(SiteSubmittalStatus.Recalled, 4, 2, 0)]
    [InlineData(SiteSubmittalStatus.Cancelled, 4, 2, 0)]
    public void LateDays_FollowsTheStatus(SiteSubmittalStatus status, int plannedDaysAgo, int requiredDaysAgo, int expected)
    {
        var today = new DateTime(2026, 12, 6);
        var row = new SiteSubmittal
        {
            Status = status,
            PlannedSubmitDate = today.AddDays(-plannedDaysAgo),
            ApprovalRequiredDate = today.AddDays(-requiredDaysAgo),
        };

        Assert.Equal(expected, SiteSubmittalService.LateDays(row, today));
    }

    [Fact]
    public async Task SubmitChangesResubmitApprove_KeepsEveryRoundWithItsFileAndOpinion()
    {
        var row = await _sut.CreateAsync(_projectId, Plan(_today.AddDays(-1)), Site, default);
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row), Site, default))!;
        Assert.Equal("Submitted", row.Status);
        row = (await _sut.RequestChangesAsync(_projectId, row.Id, new() { ReviewComment = "Thêm chi tiết neo", ReviewedAt = _today, RowVersion = row.RowVersion }, default))!;
        Assert.Equal("ChangesRequested", row.Status);
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row), Site, default))!;
        row = (await _sut.ApproveAsync(_projectId, row.Id, Approve(row), default))!;

        Assert.Equal("Approved", row.Status);
        Assert.NotNull(row.ActualApprovalDate);
        Assert.Equal([1, 2], row.Submissions.Select(x => x.Round));
        Assert.Equal("Thêm chi tiết neo", row.Submissions[0].ReviewComment);
        Assert.All(row.Submissions, x => Assert.False(string.IsNullOrEmpty(x.FileName)));
        Assert.Null(row.Submissions[0].ApprovedFileName);
        Assert.NotNull(row.Submissions[1].ApprovedFileName);
    }

    [Fact]
    public async Task SubmittingAgainAfterARecall_StartsANewRound_AndClearsTheOldApprovalDate()
    {
        var row = await ApprovedAsync();
        row = (await _sut.DistributeAsync(_projectId, row.Id, Distribute(row, Designer), Site, default))!;
        row = (await _sut.RecallAsync(_projectId, row.Id, Reason(row, "Có Rev mới"), Site, default))!;
        Assert.Equal("Recalled", row.Status);
        Assert.Equal(0, row.LateDays);

        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row), Site, default))!;

        Assert.Equal("Submitted", row.Status);
        Assert.Null(row.ActualApprovalDate);
        Assert.Equal(2, row.Submissions.Count);
        Assert.Equal("Có Rev mới", row.Submissions[0].RecallReason);
    }

    [Fact]
    public async Task Transitions_OutOfOrder_AreRefusedWithAStatusCode()
    {
        var planned = await _sut.CreateAsync(_projectId, Plan(_today.AddDays(2)), Site, default);
        await AssertCode(SiteSubmittalCodes.StatusInvalid, _sut.ApproveAsync(_projectId, planned.Id, Approve(planned), default));
        await AssertCode(SiteSubmittalCodes.StatusInvalid, _sut.RequestChangesAsync(_projectId, planned.Id, new() { ReviewComment = "x", ReviewedAt = _today, RowVersion = planned.RowVersion }, default));
        await AssertCode(SiteSubmittalCodes.StatusInvalid, _sut.DistributeAsync(_projectId, planned.Id, Distribute(planned, Designer), Site, default));
        await AssertCode(SiteSubmittalCodes.StatusInvalid, _sut.RecallAsync(_projectId, planned.Id, Reason(planned, "x"), Site, default));

        var approved = await ApprovedAsync();
        await AssertCode(SiteSubmittalCodes.StatusInvalid, _sut.RecallAsync(_projectId, approved.Id, Reason(approved, "Chưa phân phối"), Site, default));
        await AssertCode(SiteSubmittalCodes.StatusInvalid, _sut.CancelAsync(_projectId, approved.Id, Reason(approved, "Đã trình"), Site, default));
        await AssertCode(SiteSubmittalCodes.StatusInvalid, _sut.SubmitAsync(_projectId, approved.Id, Submit(approved), Site, default));
    }

    [Fact]
    public async Task Submit_RequiresTheFileTheDatesAndTheRecipientInTheirRange()
    {
        var row = await _sut.CreateAsync(_projectId, Plan(_today), Site, default);

        var noFile = Submit(row);
        noFile.File = null;
        await AssertCode(SiteSubmittalCodes.FileRequired, _sut.SubmitAsync(_projectId, row.Id, noFile, Site, default), "file");

        var future = Submit(row);
        future.SubmittedDate = _today.AddDays(1);
        await AssertCode(SiteSubmittalCodes.DateInvalid, _sut.SubmitAsync(_projectId, row.Id, future, Site, default), "submittedDate");

        var requiredBeforeSubmitted = Submit(row);
        requiredBeforeSubmitted.ApprovalRequiredDate = _today.AddDays(-2);
        await AssertCode(SiteSubmittalCodes.DateInvalid, _sut.SubmitAsync(_projectId, row.Id, requiredBeforeSubmitted, Site, default), "approvalRequiredDate");

        var noRequired = Submit(row);
        noRequired.ApprovalRequiredDate = null;
        await AssertCode(SiteSubmittalCodes.FieldRequired, _sut.SubmitAsync(_projectId, row.Id, noRequired, Site, default), "approvalRequiredDate");

        var noRecipient = Submit(row);
        noRecipient.Recipient = " ";
        await AssertCode(SiteSubmittalCodes.FieldRequired, _sut.SubmitAsync(_projectId, row.Id, noRecipient, Site, default), "recipient");
        Assert.Empty((await _sut.GetAsync(_projectId, row.Id, default))!.Submissions);
    }

    [Fact]
    public async Task Review_NeedsTheOpinionTheConfirmedCopyAndADayInRange()
    {
        var row = await _sut.CreateAsync(_projectId, Plan(_today), Site, default);
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row, _today.AddDays(-3)), Site, default))!;

        await AssertCode(SiteSubmittalCodes.FieldRequired, _sut.RequestChangesAsync(_projectId, row.Id, new() { ReviewedAt = _today, RowVersion = row.RowVersion }, default), "reviewComment");
        await AssertCode(SiteSubmittalCodes.DateInvalid, _sut.RequestChangesAsync(_projectId, row.Id, new() { ReviewComment = "x", ReviewedAt = _today.AddDays(-4), RowVersion = row.RowVersion }, default), "reviewedAt");
        var noCopy = Approve(row);
        noCopy.ApprovedFile = null;
        await AssertCode(SiteSubmittalCodes.FileRequired, _sut.ApproveAsync(_projectId, row.Id, noCopy, default), "file");
    }

    [Fact]
    public async Task Distribute_ChecksTheMembershipAndTheRegisterPermission()
    {
        var row = await ApprovedAsync();

        await AssertCode(SiteSubmittalCodes.FieldRequired, _sut.DistributeAsync(_projectId, row.Id, Distribute(row), Site, default), "recipientUserIds");
        await AssertCode(SiteSubmittalCodes.MemberInvalid, _sut.DistributeAsync(_projectId, row.Id, Distribute(row, Outsider), Site, default), "recipientUserIds");
        await AssertCode(SiteSubmittalCodes.RecipientNoAccess, _sut.DistributeAsync(_projectId, row.Id, Distribute(row, Designer, Accountant), Site, default), "recipientUserIds");
        Assert.Equal("Approved", (await _sut.GetAsync(_projectId, row.Id, default))!.Status);
        _notifications.Verify(x => x.NotifyFromTemplateAsync(It.IsAny<int>(), SiteSubmittalService.DistributedTemplate, It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Members_MarksWhoCanOpenTheRegister()
    {
        var members = await _sut.GetMembersAsync(_projectId, default);

        Assert.False(members.Single(x => x.UserId == Accountant).CanReceive);
        Assert.All(members.Where(x => x.UserId != Accountant), x => Assert.True(x.CanReceive));
    }

    [Fact]
    public async Task AddingRecipientsLater_NotifiesOnlyTheNewOnes()
    {
        var row = await ApprovedAsync();
        row = (await _sut.DistributeAsync(_projectId, row.Id, Distribute(row, Designer), Site, default))!;
        row = (await _sut.DistributeAsync(_projectId, row.Id, Distribute(row, Designer, Pm), Site, default))!;

        Assert.Equal("Distributed", row.Status);
        Assert.Equal([Designer, Pm], row.Submissions.Single().Recipients.Select(x => x.UserId).Order());
        VerifyNotified(Designer, SiteSubmittalService.DistributedTemplate, Times.Once());
        VerifyNotified(Pm, SiteSubmittalService.DistributedTemplate, Times.Once());
        await AssertCode(SiteSubmittalCodes.RecipientAlreadyReceived, _sut.DistributeAsync(_projectId, row.Id, Distribute(row, Designer, Pm), Site, default), "recipientUserIds");
    }

    [Fact]
    public async Task Recall_NotifiesEveryRecipient_AndALaterDistributionDoesNotOverwriteIt()
    {
        var row = await ApprovedAsync();
        row = (await _sut.DistributeAsync(_projectId, row.Id, Distribute(row, Designer, Pm), Site, default))!;
        await AssertCode(SiteSubmittalCodes.FieldRequired, _sut.RecallAsync(_projectId, row.Id, Reason(row, " "), Site, default), "reason");
        row = (await _sut.RecallAsync(_projectId, row.Id, Reason(row, "Rev cũ"), Pm, default))!;

        VerifyNotified(Designer, SiteSubmittalService.RecalledTemplate, Times.Once());
        VerifyNotified(Pm, SiteSubmittalService.RecalledTemplate, Times.Once());
        Assert.Equal("Rev cũ", row.Submissions[0].RecallReason);
        Assert.Equal("User 4", row.Submissions[0].RecalledByName);

        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row), Site, default))!;
        row = (await _sut.ApproveAsync(_projectId, row.Id, Approve(row), default))!;
        row = (await _sut.DistributeAsync(_projectId, row.Id, Distribute(row, Site), Pm, default))!;

        Assert.Equal(2, row.Submissions.Count);
        Assert.Equal([Designer, Pm], row.Submissions[0].Recipients.Select(x => x.UserId).Order());
        Assert.Equal("Rev cũ", row.Submissions[0].RecallReason);
        Assert.Equal([Site], row.Submissions[1].Recipients.Select(x => x.UserId));
        Assert.Null(row.Submissions[1].RecallReason);
    }

    [Fact]
    public async Task IssuedByTheOwner_GoesStraightToApproved_AndIsNeverSubmittedAgain()
    {
        var row = await _sut.CreateIssuedAsync(_projectId, Issued("Owner"), Site, default);

        Assert.Equal("Approved", row.Status);
        Assert.Equal("Owner", row.Source);
        Assert.Null(row.PlannedSubmitDate);
        Assert.Equal(_today, row.ActualApprovalDate);
        Assert.Equal("Issued", row.Submissions.Single().Kind);
        await AssertCode(SiteSubmittalCodes.StatusInvalid, _sut.SubmitAsync(_projectId, row.Id, Submit(row), Site, default));

        row = (await _sut.DistributeAsync(_projectId, row.Id, Distribute(row, Designer), Site, default))!;
        row = (await _sut.RecallAsync(_projectId, row.Id, Reason(row, "CĐT phát hành bản mới"), Site, default))!;
        await AssertCode(SiteSubmittalCodes.IssuedNotResubmittable, _sut.SubmitAsync(_projectId, row.Id, Submit(row), Site, default));
    }

    [Fact]
    public async Task AnIssuedDrawing_CannotBeDatedInTheFuture_OrCarryAnOverlongFileName()
    {
        var future = Issued("Owner");
        future.ReceivedDate = _today.AddDays(1);
        await AssertCode(SiteSubmittalCodes.DateInvalid, _sut.CreateIssuedAsync(_projectId, future, Site, default), "receivedDate");
        var longName = Issued("Owner");
        longName.File = FileOf(new string('a', 300) + ".pdf");
        await AssertCode(SiteSubmittalCodes.FileInvalid, _sut.CreateIssuedAsync(_projectId, longName, Site, default), "file");
        Assert.Empty(await _sut.ListAsync(_projectId, default));
    }

    [Fact]
    public async Task Sources_AreCheckedOnBothWays()
    {
        await AssertCode(SiteSubmittalCodes.SourceInvalid, _sut.CreateIssuedAsync(_projectId, Issued("Nicon"), Site, default), "source");
        var owner = Plan(_today);
        owner.Source = "Owner";
        await AssertCode(SiteSubmittalCodes.SourceInvalid, _sut.CreateAsync(_projectId, owner, Site, default), "source");
        var issued = Issued("Consultant");
        issued.File = null;
        await AssertCode(SiteSubmittalCodes.FileRequired, _sut.CreateIssuedAsync(_projectId, issued, Site, default), "file");
        Assert.Empty(await _sut.ListAsync(_projectId, default));
    }

    [Fact]
    public async Task Cancel_IsOnlyForAPlannedRow_NeedsAReason_AndStopsTheLateCount()
    {
        var row = await _sut.CreateAsync(_projectId, Plan(_today.AddDays(-9)), Site, default);
        Assert.Equal(9, row.LateDays);
        await AssertCode(SiteSubmittalCodes.FieldRequired, _sut.CancelAsync(_projectId, row.Id, Reason(row, null), Site, default), "reason");

        row = (await _sut.CancelAsync(_projectId, row.Id, Reason(row, "Lập nhầm"), Site, default))!;

        Assert.Equal("Cancelled", row.Status);
        Assert.Equal("Lập nhầm", row.CancelReason);
        Assert.Equal(0, row.LateDays);
        Assert.Single(await _sut.ListAsync(_projectId, default));
        await AssertCode(SiteSubmittalCodes.StatusInvalid, _sut.SubmitAsync(_projectId, row.Id, Submit(row), Site, default));
    }

    [Fact]
    public async Task Update_ChangesThePlanWhilePlanned_ThenOnlyTheNoteAndTheResponsible()
    {
        var row = await _sut.CreateAsync(_projectId, Plan(_today.AddDays(2)), Site, default);
        row = (await _sut.UpdateAsync(_projectId, row.Id, Edit(row, "Lan can tầng 2", Pm), default))!;
        Assert.Equal("Lan can tầng 2", row.WorkItem);
        Assert.Equal(Pm, row.ResponsibleUserId);

        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row), Site, default))!;
        row = (await _sut.UpdateAsync(_projectId, row.Id, Edit(row, row.WorkItem, Designer, "Ghi chú mới"), default))!;
        Assert.Equal(Designer, row.ResponsibleUserId);
        Assert.Equal("Ghi chú mới", row.Note);
        await AssertCode(SiteSubmittalCodes.StatusInvalid, _sut.UpdateAsync(_projectId, row.Id, Edit(row, "Đổi tên sau khi trình", Designer), default));
        await AssertCode(SiteSubmittalCodes.MemberInvalid, _sut.UpdateAsync(_projectId, row.Id, Edit(row, row.WorkItem, Outsider), default), "responsibleUserId");
    }

    [Fact]
    public async Task Create_RequiresAWorkItemAPlanDateAndAMemberAsResponsible()
    {
        var noWork = Plan(_today);
        noWork.WorkItem = " ";
        await AssertCode(SiteSubmittalCodes.FieldRequired, _sut.CreateAsync(_projectId, noWork, Site, default), "workItem");
        var noPlan = Plan(_today);
        noPlan.PlannedSubmitDate = null;
        await AssertCode(SiteSubmittalCodes.FieldRequired, _sut.CreateAsync(_projectId, noPlan, Site, default), "plannedSubmitDate");
        var outsider = Plan(_today);
        outsider.ResponsibleUserId = Outsider;
        await AssertCode(SiteSubmittalCodes.MemberInvalid, _sut.CreateAsync(_projectId, outsider, Site, default), "responsibleUserId");

        // The contract start date is optional and may fall after the planned submit date.
        var created = await _sut.CreateAsync(_projectId, Plan(_today), Site, default);
        Assert.Null(created.ContractStartDate);
        var later = Plan(_today);
        later.ContractStartDate = _today.AddDays(30);
        Assert.Equal(_today.AddDays(30), (await _sut.CreateAsync(_projectId, later, Site, default)).ContractStartDate);
    }

    [Fact]
    public async Task ClosedProject_IsReadOnly()
    {
        var row = await _sut.CreateAsync(_projectId, Plan(_today), Site, default);
        (await _db.OperationalProjects.SingleAsync()).Status = OperationalProjectStatus.Completed;
        await _db.SaveChangesAsync();

        await AssertCode(SiteSubmittalCodes.ProjectClosed, _sut.CreateAsync(_projectId, Plan(_today), Site, default));
        await AssertCode(SiteSubmittalCodes.ProjectClosed, _sut.SubmitAsync(_projectId, row.Id, Submit(row), Site, default));
        Assert.NotNull(await _sut.GetAsync(_projectId, row.Id, default));
        Assert.Single(await _sut.ListAsync(_projectId, default));
    }

    [Fact]
    public async Task AFileSavedBeforeTheDatabaseFails_IsDeleted()
    {
        var row = await _sut.CreateAsync(_projectId, Plan(_today), Site, default);
        _db.Fail = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.SubmitAsync(_projectId, row.Id, Submit(row), Site, default));

        Assert.Single(_deleted);
        _storage.Verify(x => x.StoreAsync(It.IsAny<IFormFile?>(), BusinessDocumentArea.SiteSubmittals, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task BadFile_IsReportedWithItsOwnCode()
    {
        _storage.Setup(x => x.StoreAsync(It.IsAny<IFormFile?>(), BusinessDocumentArea.SiteSubmittals, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BusinessDocumentStorageException("Unsupported file type."));
        var row = await _sut.CreateAsync(_projectId, Plan(_today), Site, default);

        await AssertCode(SiteSubmittalCodes.FileInvalid, _sut.SubmitAsync(_projectId, row.Id, Submit(row), Site, default), "file");
    }

    [Fact]
    public async Task GetFile_OnlyForARoundOfTheRowInTheProject()
    {
        var row = await ApprovedAsync();
        var round = row.Submissions.Single();
        _storage.Setup(x => x.GetContent(BusinessDocumentArea.SiteSubmittals, It.IsAny<string>()))
            .Returns(new ManagedDocumentContent("/tmp/x.pdf", "x.pdf", "application/pdf"));
        var otherProject = await AddProjectAsync("PJ-KHAC");

        Assert.NotNull(await _sut.GetFileAsync(_projectId, row.Id, round.Id, false, default));
        Assert.NotNull(await _sut.GetFileAsync(_projectId, row.Id, round.Id, true, default));
        Assert.Null(await _sut.GetFileAsync(otherProject, row.Id, round.Id, false, default));
        Assert.Null(await _sut.GetFileAsync(_projectId, row.Id + 99, round.Id, false, default));
        Assert.Null(await _sut.GetFileAsync(_projectId, row.Id, round.Id + 99, false, default));
        var planned = await _sut.CreateAsync(_projectId, Plan(_today), Site, default);
        Assert.Null(await _sut.GetFileAsync(_projectId, planned.Id, round.Id, false, default));
    }

    private async Task<SiteSubmittalResponse> ApprovedAsync()
    {
        var row = await _sut.CreateAsync(_projectId, Plan(_today.AddDays(-1)), Site, default);
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row), Site, default))!;
        return (await _sut.ApproveAsync(_projectId, row.Id, Approve(row), default))!;
    }

    private static async Task AssertCode(string code, Task action, string? field = null)
    {
        var error = await Assert.ThrowsAsync<SiteSubmittalException>(() => action);
        Assert.Equal(code, error.Code);
        if (field is not null) Assert.Equal(field, error.Field);
    }

    private void VerifyNotified(int user, string template, Times times) => _notifications.Verify(x => x.NotifyFromTemplateAsync(
        user, template, It.IsAny<IDictionary<string, string>>(), nameof(SiteSubmittal), It.IsAny<int?>(), It.IsAny<string?>(), "vi"), times);

    private SiteSubmittalCreateRequest Plan(DateOnly planned) => new()
    {
        WorkItem = "Bản vẽ lan can kính",
        Source = "Nicon",
        PlannedSubmitDate = planned,
        ResponsibleUserId = Site,
    };

    private SiteSubmittalUpdateRequest Edit(SiteSubmittalResponse row, string workItem, int responsible, string? note = null) => new()
    {
        WorkItem = workItem,
        Source = row.Source,
        ContractStartDate = row.ContractStartDate,
        PlannedSubmitDate = row.PlannedSubmitDate,
        ResponsibleUserId = responsible,
        Note = note,
        RowVersion = row.RowVersion,
    };

    private SiteSubmittalIssuedRequest Issued(string source) => new()
    {
        WorkItem = "Bản vẽ kết cấu do CĐT phát hành",
        Source = source,
        ReceivedDate = _today,
        Issuer = "Chủ đầu tư",
        ResponsibleUserId = Site,
        File = FileOf("ket-cau.pdf"),
    };

    private SiteSubmittalSubmitRequest Submit(SiteSubmittalResponse row, DateOnly? submitted = null) => new()
    {
        SubmittedDate = submitted ?? _today,
        Recipient = "Tư vấn giám sát",
        ApprovalRequiredDate = (submitted ?? _today).AddDays(7),
        File = FileOf("lan-can.pdf"),
        RowVersion = row.RowVersion,
    };

    private SiteSubmittalApproveRequest Approve(SiteSubmittalResponse row) => new()
    {
        ReviewedAt = _today,
        ApprovedFile = FileOf("lan-can-da-ky.pdf"),
        RowVersion = row.RowVersion,
    };

    private static SiteSubmittalDistributeRequest Distribute(SiteSubmittalResponse row, params int[] users) =>
        new() { RecipientUserIds = [.. users], RowVersion = row.RowVersion };

    private static SiteSubmittalReasonRequest Reason(SiteSubmittalResponse row, string? reason) => new() { Reason = reason, RowVersion = row.RowVersion };

    private static IFormFile FileOf(string name)
    {
        var file = new Mock<IFormFile>();
        file.SetupGet(x => x.FileName).Returns(name);
        file.SetupGet(x => x.Length).Returns(1024);
        return file.Object;
    }

    private async Task<int> AddProjectAsync(string code)
    {
        var customer = new Customer { Name = $"Chủ đầu tư {code}", Type = CustomerType.Company, SourceCode = "referral" };
        var project = new OperationalProject { Code = code, Name = "Dự án", Customer = customer, ProjectManagerUserId = Pm };
        _db.OperationalProjects.Add(project);
        await _db.SaveChangesAsync();
        return project.Id;
    }

    private void Seed()
    {
        foreach (var id in new[] { Site, Designer, Outsider, Pm, Accountant })
            _db.Users.Add(new ApplicationUser { Id = id, PhoneNumber = $"090000000{id}", FullName = $"User {id}", IsActive = true });
        _db.SaveChanges();
        _projectId = AddProjectAsync("PJ-SD").Result;
    }

    /// <summary>An AppDbContext whose saves can be made to fail, to prove a stored file does not stay behind.</summary>
    private sealed class FailingDb(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        public bool Fail { get; set; }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default) =>
            Fail ? throw new InvalidOperationException("The database is unavailable.") : base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
}
