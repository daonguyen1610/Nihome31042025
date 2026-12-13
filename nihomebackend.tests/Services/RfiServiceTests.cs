using ClosedXML.Excel;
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

/// <summary>NICON PH-08 / TC-M16: BCH raises an RFI, the named member answers, the requester closes or asks again.</summary>
public sealed class RfiServiceTests : IDisposable
{
    private const int Site = 1, Designer = 2, Outsider = 3, Pm = 4, DesignHead = 6, Architect = 7;
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<INotificationService> _notifications = new();
    private readonly Mock<IProjectAccessService> _access = new();
    private readonly Mock<IProjectTeamService> _team = new();
    private readonly RfiService _sut;
    private int _projectId;

    public RfiServiceTests()
    {
        _sut = new RfiService(_db, _notifications.Object, _access.Object, _team.Object, new PermissionService(_db), NullLogger<RfiService>.Instance);
        Seed();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Create_NumbersPerProject_AndNotifiesTheResponder()
    {
        var first = await _sut.CreateAsync(_projectId, Draft(Designer), Site, default);
        var second = await _sut.CreateAsync(_projectId, Draft(Pm), Site, default);

        Assert.Equal("RFI-01", first.Code);
        Assert.Equal("RFI-02", second.Code);
        Assert.Equal("Open", first.Status);
        Assert.Equal("Question", first.Entries.Single().Kind);
        _notifications.Verify(x => x.NotifyFromTemplateAsync(Designer, RfiService.AssignedTemplate,
            It.Is<IDictionary<string, string>>(d => d["rfiCode"] == "RFI-01"), nameof(Rfi), first.Id,
            It.Is<string>(link => link.Contains("rfiId=")), "vi"), Times.Once);
    }

    [Theory]
    [InlineData(Outsider)]
    [InlineData(Site)]
    public async Task Create_RespondersAreOtherMembersOfTheProject(int responder)
    {
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.CreateAsync(_projectId, Draft(responder), Site, default));
    }

    [Fact]
    public async Task Create_RejectsADatePassed()
    {
        var draft = Draft(Designer);
        draft.RequiredBy = DateTime.UtcNow.Date.AddDays(-2);
        await Assert.ThrowsAsync<ConstructionOperationException>(() => _sut.CreateAsync(_projectId, draft, Site, default));
    }

    [Fact]
    public async Task OnlyTheResponderOrTheDesignHeadAnswers_ThenAnyoneWithTheCreatePermissionClosesOrAsksAgain()
    {
        var rfi = await _sut.CreateAsync(_projectId, Draft(Designer), Site, default);
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.AnswerAsync(_projectId, rfi.Id, Message("Tôi trả lời thay", rfi), Pm, default));

        rfi = (await _sut.AnswerAsync(_projectId, rfi.Id, Message("Dùng thép D16 theo bản vẽ KC-05 Rev 02.", rfi), Designer, default))!;
        Assert.Equal("Answered", rfi.Status);
        Assert.NotNull(rfi.AnsweredAt);
        _notifications.Verify(x => x.NotifyFromTemplateAsync(Site, RfiService.AnsweredTemplate,
            It.IsAny<IDictionary<string, string>>(), nameof(Rfi), rfi.Id, It.IsAny<string>(), "vi"), Times.Once);

        // Who may ask again or close is the controller's construction.rfis.create permission, not the requester.
        rfi = (await _sut.FollowUpAsync(_projectId, rfi.Id, Message("Cột trục C cũng vậy?", rfi), Pm, default))!;
        Assert.Equal("Open", rfi.Status);
        rfi = (await _sut.AnswerAsync(_projectId, rfi.Id, Message("Đúng, cột trục C cũng D16.", rfi), Designer, default))!;
        rfi = (await _sut.CloseAsync(_projectId, rfi.Id, Message(null, rfi), Pm, default))!;

        Assert.Equal("Closed", rfi.Status);
        Assert.Equal(["Question", "Answer", "FollowUp", "Answer"], rfi.Entries.Select(x => x.Kind));
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.AnswerAsync(_projectId, rfi.Id, Message("Trả lời muộn", rfi), Designer, default));
    }

    [Fact]
    public async Task TheDesignHead_AnswersAnRfiAssignedToADesigner_ButAnotherMemberStillCannot()
    {
        var rfi = await _sut.CreateAsync(_projectId, Draft(Designer), Site, default);
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.AnswerAsync(_projectId, rfi.Id, Message("Tôi trả lời thay", rfi), Pm, default));

        var answered = await _sut.AnswerAsync(_projectId, rfi.Id, Message("TBP trả lời khi KTS vắng.", rfi), DesignHead, default);

        Assert.Equal("Answered", answered!.Status);
    }

    [Fact]
    public async Task OpenRfi_PastItsDate_IsOverdue()
    {
        var rfi = await _sut.CreateAsync(_projectId, Draft(Designer), Site, default);
        var entity = await _db.Rfis.FindAsync(rfi.Id);
        entity!.RequiredBy = DateTime.UtcNow.Date.AddDays(-3);
        await _db.SaveChangesAsync();

        Assert.True((await _sut.ListAsync(_projectId, default)).Single().Overdue);
    }

    [Fact]
    public async Task Responders_AreActiveMembersAndThePm()
    {
        var responders = await _sut.GetRespondersAsync(_projectId, default);
        Assert.Equal([Site, Designer, Pm], responders.Members.Select(x => x.UserId).Order());
        Assert.Equal(DesignHead, responders.DesignHead?.UserId);
    }

    [Fact]
    public async Task TheQueueOwner_IgnoresSystemRoles_WhichHoldEveryPermission()
    {
        var admin = new Role { Code = "ADMIN", Name = "Admin", IsSystem = true };
        _db.Roles.Add(admin);
        _db.SaveChanges();
        _db.Grant(admin, null, "construction.rfis.assign");
        _db.Users.Add(new ApplicationUser { Id = 90, PhoneNumber = "0900000090", IsActive = true, RoleEntityId = admin.Id });
        _db.SaveChanges();

        var responders = await _sut.GetRespondersAsync(_projectId, default);

        Assert.Equal(DesignHead, responders.DesignHead?.UserId);
    }

    [Fact]
    public async Task ToDesign_WaitsInTheHeadsQueue_UntilTheHeadAssignsSomeone()
    {
        // Góp ý v2 §7 câu 3: no designer in the team yet, so the design department head assigns one.
        var draft = Draft(0);
        draft.RouteToDesignHead = true;
        var rfi = await _sut.CreateAsync(_projectId, draft, Site, default);

        Assert.True(rfi.AwaitingAssignment);
        Assert.Equal(DesignHead, rfi.AssignedToUserId);
        _notifications.Verify(x => x.NotifyFromTemplateAsync(DesignHead, RfiService.QueuedTemplate,
            It.IsAny<IDictionary<string, string>>(), nameof(Rfi), rfi.Id, "/admin/construction/rfis/queue", "vi"), Times.Once);
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.AnswerAsync(_projectId, rfi.Id, Message("Trả lời luôn", rfi), DesignHead, default));
        var queue = await _sut.ListQueueAsync(DesignHead, default);
        Assert.Equal("RFI-01", queue.Single().Code);

        // The architect is outside the project team, so the head's assignment adds them to it.
        _access.Setup(x => x.CanViewOperationalProjectAsync(Architect, _projectId, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var assigned = await _sut.AssignAsync(rfi.Id, new RfiAssignRequest { UserId = Architect, RowVersion = queue[0].RowVersion }, DesignHead, default);

        Assert.False(assigned!.AwaitingAssignment);
        Assert.Equal(Architect, assigned.AssignedToUserId);
        _team.Verify(x => x.AddMemberAsync(_projectId, It.Is<UpsertOperationalProjectMemberRequest>(r =>
            r.UserId == Architect && r.Roles.Single().RoleCode == "Architect"), DesignHead, It.IsAny<CancellationToken>(), true), Times.Once);
        _notifications.Verify(x => x.NotifyFromTemplateAsync(Architect, RfiService.AssignedTemplate,
            It.IsAny<IDictionary<string, string>>(), nameof(Rfi), rfi.Id, It.IsAny<string>(), "vi"), Times.Once);
        Assert.Empty(await _sut.ListQueueAsync(DesignHead, default));
    }

    [Fact]
    public async Task OnlyTheHead_AssignsQueuedRfis_ToSomeoneOfDesign()
    {
        var draft = Draft(0);
        draft.RouteToDesignHead = true;
        var rfi = await _sut.CreateAsync(_projectId, draft, Site, default);
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.AssignAsync(rfi.Id, new RfiAssignRequest { UserId = Architect, RowVersion = rfi.RowVersion }, Pm, default));
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.AssignAsync(rfi.Id, new RfiAssignRequest { UserId = Outsider, RowVersion = rfi.RowVersion }, DesignHead, default));
    }

    [Fact]
    public async Task Register_ShowsAQueuedRfi_AsWaitingForTheDesignHead()
    {
        var draft = Draft(0);
        draft.RouteToDesignHead = true;
        await _sut.CreateAsync(_projectId, draft, Site, default);
        var documents = new Mock<IProjectDocumentService>();
        documents.Setup(x => x.UploadAsync(_projectId, It.Is<ProjectDocumentUploadRequest>(r =>
                r.Category == ProjectDocumentCategory.ConstructionPreparation), Site, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProjectDocumentResponse { Id = 9 });

        var export = await new RfiRegisterExportService(_db, documents.Object).ExportAsync(_projectId, Site, default);

        using var workbook = new XLWorkbook(new MemoryStream(export.Content));
        Assert.Equal("Phòng Thiết kế (chờ TBP Trưởng phòng TK phân người)", workbook.Worksheet(1).Cell(7, 6).GetString());
        Assert.Equal(9, export.DocumentId);
    }

    private static RfiCreateRequest Draft(int responder) => new()
    {
        IssuingUnit = "NICON",
        WorkItem = "Kết cấu cột tầng 1",
        Subject = "Đường kính thép chủ cột C3",
        Question = "Bản vẽ KC-05 ghi D16, bảng thống kê ghi D18. Dùng loại nào?",
        RequiredBy = DateTime.UtcNow.Date.AddDays(3),
        AssignedToUserId = responder,
    };

    private static RfiMessageRequest Message(string? text, RfiResponse rfi) => new() { Text = text, RowVersion = rfi.RowVersion };

    private void Seed()
    {
        foreach (var id in new[] { Site, Designer, Outsider, Pm })
            _db.Users.Add(new ApplicationUser { Id = id, PhoneNumber = $"090000000{id}", FullName = $"User {id}", IsActive = true });
        var design = new RoleGroup { Code = RoleGroupCodes.Design, LabelKey = "rbac.group.design" };
        _db.RoleGroups.Add(design);
        _db.SaveChanges();
        // NICON N-05: the head of Thiết kế is DEPT_HEAD with the Design department.
        var manager = new Role { Code = "DEPT_HEAD", Name = "Trưởng bộ phận", GrantsByDepartment = true };
        var architect = new Role { Code = "ARCHITECT", Name = "Architect", RoleGroupId = design.Id };
        _db.Roles.AddRange(manager, architect);
        _db.SaveChanges();
        _db.Grant(manager, design.Id, "construction.rfis.assign", "construction.rfis.answer");
        _db.Grant(architect, null, "construction.rfis.answer");
        _db.Users.Add(new ApplicationUser { Id = DesignHead, PhoneNumber = "0900000006", FullName = "Trưởng phòng TK", IsActive = true, RoleEntityId = manager.Id, DepartmentRoleGroupId = design.Id });
        _db.Users.Add(new ApplicationUser { Id = Architect, PhoneNumber = "0900000007", FullName = "KTS", IsActive = true, RoleEntityId = architect.Id });
        var customer = new Customer { Name = "Chủ đầu tư", Type = CustomerType.Company, SourceCode = "referral" };
        var project = new OperationalProject { Code = "PJ-RFI", Name = "Nhà xưởng", Customer = customer, ProjectManagerUserId = Pm };
        _db.OperationalProjects.Add(project);
        _db.SaveChanges();
        foreach (var (user, position) in new[] { (Site, "CHT"), (Designer, "KTS") })
            _db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = user,
                Position = position,
                StartedAt = DateTime.UtcNow.AddDays(-10),
            });
        _db.SaveChanges();
        _projectId = project.Id;
    }
}
