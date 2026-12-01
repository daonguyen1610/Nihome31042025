using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>NICON PH-08 / TC-M16: BCH raises an RFI, the named member answers, the requester closes or asks again.</summary>
public sealed class RfiServiceTests : IDisposable
{
    private const int Site = 1, Designer = 2, Outsider = 3, Pm = 4;
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<INotificationService> _notifications = new();
    private readonly RfiService _sut;
    private int _projectId;

    public RfiServiceTests()
    {
        _sut = new RfiService(_db, _notifications.Object, NullLogger<RfiService>.Instance);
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
    public async Task OnlyTheResponderAnswers_ThenTheRequesterClosesOrAsksAgain()
    {
        var rfi = await _sut.CreateAsync(_projectId, Draft(Designer), Site, default);
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.AnswerAsync(_projectId, rfi.Id, Message("Tôi trả lời thay", rfi), Pm, default));

        rfi = (await _sut.AnswerAsync(_projectId, rfi.Id, Message("Dùng thép D16 theo bản vẽ KC-05 Rev 02.", rfi), Designer, default))!;
        Assert.Equal("Answered", rfi.Status);
        Assert.NotNull(rfi.AnsweredAt);
        _notifications.Verify(x => x.NotifyFromTemplateAsync(Site, RfiService.AnsweredTemplate,
            It.IsAny<IDictionary<string, string>>(), nameof(Rfi), rfi.Id, It.IsAny<string>(), "vi"), Times.Once);

        // The responder cannot close or ask again; the requester does.
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.CloseAsync(_projectId, rfi.Id, Message(null, rfi), Designer, default));
        rfi = (await _sut.FollowUpAsync(_projectId, rfi.Id, Message("Cột trục C cũng vậy?", rfi), Site, default))!;
        Assert.Equal("Open", rfi.Status);
        rfi = (await _sut.AnswerAsync(_projectId, rfi.Id, Message("Đúng, cột trục C cũng D16.", rfi), Designer, default))!;
        rfi = (await _sut.CloseAsync(_projectId, rfi.Id, Message(null, rfi), Site, default))!;

        Assert.Equal("Closed", rfi.Status);
        Assert.Equal(["Question", "Answer", "FollowUp", "Answer"], rfi.Entries.Select(x => x.Kind));
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.AnswerAsync(_projectId, rfi.Id, Message("Trả lời muộn", rfi), Designer, default));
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
        Assert.Equal([Site, Designer, Pm], responders.Select(x => x.UserId).Order());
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
