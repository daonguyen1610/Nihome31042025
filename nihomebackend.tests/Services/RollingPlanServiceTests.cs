using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
namespace nihomebackend.tests.Services;
/// <summary>The two-week look-ahead plan of the site team (spec 005, User Story 10).</summary>
public sealed class RollingPlanServiceTests : IDisposable
{
    private const int Project = 1, SiteManager = 5, Engineer = 6, Outsider = 99;
    private readonly AppDbContext _db;
    private readonly ClockStub _clock = new(new DateTimeOffset(2026, 12, 7, 3, 0, 0, TimeSpan.Zero));
    private readonly Mock<IProjectAccessService> _access = new();
    private readonly RollingPlanService _sut;
    private int _concrete, _steel, _later;
    public RollingPlanServiceTests()
    {
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _db.Database.EnsureCreated();
        _access.Setup(x => x.GetConstructionAssigneeIdsAsync(Project, It.IsAny<CancellationToken>(), It.IsAny<string?>()))
            .ReturnsAsync(new HashSet<int> { SiteManager, Engineer });
        _sut = new RollingPlanService(_db, _access.Object, _clock);
        _db.SiteSettings.Add(new SiteSettings { CmScheduleDelayThresholdPercent = 5m });
        Seed();
    }
    public void Dispose() => _db.Dispose();
    [Fact]
    public async Task Prefill_ListsWindowTasks_AndNotTheOnesAfterIt()
    {
        var prefill = await _sut.PrefillAsync(Project, Monday, default);
        Assert.Equal([_concrete, _steel], prefill.Lines.Select(x => x.TaskId).ToArray());
        Assert.DoesNotContain(prefill.Lines, x => x.TaskId == _later);
        Assert.Equal(5m, prefill.ThresholdPercent);
    }
    [Fact]
    public async Task Create_SavesOnePlanForTheCurrentWeek_AndRejectsAnotherForTheSameWeek()
    {
        var plan = await _sut.CreateAsync(Project, Request(Monday, Line(_concrete, 60, 85)), Engineer, default);
        Assert.Equal(Monday, plan.WeekStart);
        Assert.False(plan.IsClosed);
        var error = await Assert.ThrowsAsync<RollingPlanException>(() => _sut.CreateAsync(Project, Request(Monday, Line(_steel, 10, 20)), Engineer, default));
        Assert.Equal(RollingPlanCodes.Exists, error.Code);
        Assert.Equal(1, await _db.RollingPlans.CountAsync());
    }
    [Theory]
    [InlineData(7)]
    [InlineData(-7)]
    [InlineData(2)]
    public async Task Create_OnlyForTheMondayOfTheCurrentWeek(int offsetDays)
    {
        var error = await Assert.ThrowsAsync<RollingPlanException>(() => _sut.CreateAsync(Project, Request(Monday.AddDays(offsetDays), Line(_concrete, 60, 85)), Engineer, default));
        Assert.Equal(RollingPlanCodes.WeekInvalid, error.Code);
        Assert.Empty(_db.RollingPlans);
    }
    [Fact]
    public async Task Create_WithoutAPublishedSchedule_IsRejected()
    {
        _db.CmScheduleBaselines.RemoveRange(_db.CmScheduleBaselines);
        await _db.SaveChangesAsync();
        var error = await Assert.ThrowsAsync<RollingPlanException>(() => _sut.CreateAsync(Project, Request(Monday, Line(_concrete, 60, 85)), Engineer, default));
        Assert.Equal(RollingPlanCodes.NoBaseline, error.Code);
    }
    [Theory]
    [InlineData(-1, 50)]
    [InlineData(50, 101)]
    public async Task Create_RejectsPercentOutsideZeroToHundred(decimal week1, decimal week2)
    {
        var error = await Assert.ThrowsAsync<RollingPlanException>(() => _sut.CreateAsync(Project, Request(Monday, Line(_concrete, week1, week2)), Engineer, default));
        Assert.Equal(RollingPlanCodes.LineInvalid, error.Code);
        Assert.Contains("expectedWeek", error.Field);
    }
    [Fact]
    public async Task Create_RejectsATaskOutsideTheSchedule_AndAnOutsiderInCharge()
    {
        var stranger = Line(12345, 10, 20);
        var notInSchedule = await Assert.ThrowsAsync<RollingPlanException>(() => _sut.CreateAsync(Project, Request(Monday, stranger), Engineer, default));
        Assert.Equal(RollingPlanCodes.LineInvalid, notInSchedule.Code);
        var outsider = Line(_concrete, 10, 20); outsider.ResponsibleUserId = Outsider;
        var error = await Assert.ThrowsAsync<ConstructionProjectKeyException>(() => _sut.CreateAsync(Project, Request(Monday, outsider), Engineer, default));
        Assert.Equal(ConstructionProjectKey.AssigneeOutsideProjectCode, error.Code);
        Assert.Empty(_db.RollingPlans);
    }
    [Fact]
    public async Task Deviation_IsActualMinusExpected_AndOnlyBeyondTheThresholdIsLate()
    {
        var plan = await _sut.CreateAsync(Project, Request(Monday, Line(_concrete, 60, 85), Line(_steel, 60, 85)), Engineer, default);
        Report(_concrete, 45, SiteManager); Report(_steel, 56, SiteManager);
        var read = (await _sut.GetAsync(Project, plan.Id, default))!;
        var concrete = read.Lines.Single(x => x.TaskId == _concrete);
        Assert.Equal(-15m, concrete.Deviation); Assert.True(concrete.IsLate); Assert.True(concrete.NeedsCause);
        var steel = read.Lines.Single(x => x.TaskId == _steel);
        Assert.Equal(-4m, steel.Deviation); Assert.False(steel.IsLate);
    }
    [Fact]
    public async Task Deviation_NoReportFromTheSiteManager_IsNoDataAndNotLate()
    {
        var plan = await _sut.CreateAsync(Project, Request(Monday, Line(_concrete, 60, 85)), Engineer, default);
        Report(_concrete, 10, Engineer);
        var line = (await _sut.GetAsync(Project, plan.Id, default))!.Lines.Single();
        Assert.False(line.HasActual); Assert.Null(line.Deviation); Assert.False(line.IsLate);
    }
    [Fact]
    public async Task CancelledTask_IsNeverLate()
    {
        var plan = await _sut.CreateAsync(Project, Request(Monday, Line(_concrete, 60, 85)), Engineer, default);
        Report(_concrete, 0, SiteManager);
        _db.ConstructionTasks.Single(x => x.Id == _concrete).Status = ConstructionTaskStatus.Cancelled;
        await _db.SaveChangesAsync();
        var line = (await _sut.GetAsync(Project, plan.Id, default))!.Lines.Single();
        Assert.True(line.IsCancelledTask); Assert.False(line.IsLate);
    }
    [Fact]
    public async Task Update_KeepsLineIds_AddsAndRemovesLines()
    {
        var plan = await _sut.CreateAsync(Project, Request(Monday, Line(_concrete, 60, 85)), Engineer, default);
        var kept = plan.Lines.Single().Id;
        var updated = (await _sut.UpdateAsync(Project, plan.Id, new RollingPlanUpdateRequest { Lines = [Line(_concrete, 70, 90), Line(_steel, 20, 40)] }, Engineer, default))!;
        Assert.Equal(2, updated.Lines.Count);
        Assert.Equal(kept, updated.Lines.Single(x => x.TaskId == _concrete).Id);
        Assert.Equal(70m, updated.Lines.Single(x => x.TaskId == _concrete).ExpectedWeek1Percent);
        var trimmed = (await _sut.UpdateAsync(Project, plan.Id, new RollingPlanUpdateRequest { Lines = [Line(_concrete, 70, 90)] }, Engineer, default))!;
        Assert.Equal([_concrete], trimmed.Lines.Select(x => x.TaskId));
    }
    [Fact]
    public async Task Update_ALineWithLoggedChanges_CannotBeRemoved()
    {
        var plan = await _sut.CreateAsync(Project, Request(Monday, Line(_concrete, 60, 85), Line(_steel, 10, 20)), Engineer, default);
        await _sut.UpdateAsync(Project, plan.Id, new RollingPlanUpdateRequest { Lines = [Line(_concrete, 70, 85), Line(_steel, 10, 20)] }, Engineer, default);
        var error = await Assert.ThrowsAsync<RollingPlanException>(() => _sut.UpdateAsync(Project, plan.Id, new RollingPlanUpdateRequest { Lines = [Line(_steel, 10, 20)] }, Engineer, default));
        Assert.Equal(RollingPlanCodes.LineLocked, error.Code);
        Assert.Equal(2, await _db.RollingPlanLines.CountAsync());
    }
    [Fact]
    public async Task Update_APlanOfAnotherProject_IsNotFound()
    {
        var plan = await _sut.CreateAsync(Project, Request(Monday, Line(_concrete, 60, 85)), Engineer, default);
        Assert.Null(await _sut.UpdateAsync(Project + 1, plan.Id, new RollingPlanUpdateRequest { Lines = [Line(_concrete, 70, 90)] }, Engineer, default));
    }
    [Fact]
    public async Task NewWeek_FreezesTheActualAndTheThreshold_SoLaterChangesDoNotMoveThePastWeek()
    {
        var plan = await _sut.CreateAsync(Project, Request(Monday, Line(_concrete, 60, 85)), Engineer, default);
        Report(_concrete, 45, SiteManager);
        _clock.Set(Monday.AddDays(7));
        var closed = (await _sut.GetAsync(Project, plan.Id, default))!;
        Assert.True(closed.IsClosed); Assert.Equal(45, closed.Lines.Single().ActualPercent);
        Report(_concrete, 100, SiteManager);
        _db.SiteSettings.Single().CmScheduleDelayThresholdPercent = 50m;
        await _db.SaveChangesAsync();
        var again = (await _sut.GetAsync(Project, plan.Id, default))!;
        Assert.Equal(45, again.Lines.Single().ActualPercent);
        Assert.Equal(5m, again.ThresholdPercent);
        Assert.True(again.Lines.Single().IsLate);
        var frozenAt = (await _db.RollingPlans.AsNoTracking().SingleAsync()).FrozenAt;
        await _sut.FreezeDueAsync(null, default);
        Assert.Equal(frozenAt, (await _db.RollingPlans.AsNoTracking().SingleAsync()).FrozenAt);
    }
    [Fact]
    public async Task ClosedPlan_CannotBeEdited()
    {
        var plan = await _sut.CreateAsync(Project, Request(Monday, Line(_concrete, 60, 85)), Engineer, default);
        _clock.Set(Monday.AddDays(7));
        var error = await Assert.ThrowsAsync<RollingPlanException>(() => _sut.UpdateAsync(Project, plan.Id, new RollingPlanUpdateRequest { Lines = [Line(_concrete, 70, 90)] }, Engineer, default));
        Assert.Equal(RollingPlanCodes.Closed, error.Code);
        Assert.Equal(60m, (await _db.RollingPlanLines.AsNoTracking().SingleAsync()).ExpectedWeek1Percent);
    }
    [Fact]
    public async Task NextWeek_NeedsTheCauseOfEveryLateLine_AndTheCauseCanBeAddedUntilThenextPlanExists()
    {
        var plan = await _sut.CreateAsync(Project, Request(Monday, Line(_concrete, 60, 85), Line(_steel, 60, 85)), Engineer, default);
        Report(_concrete, 45, SiteManager); Report(_steel, 58, SiteManager);
        var nextMonday = Monday.AddDays(7);
        _clock.Set(nextMonday);
        var blocked = await Assert.ThrowsAsync<RollingPlanException>(() => _sut.CreateAsync(Project, Request(nextMonday, Line(_concrete, 70, 90)), Engineer, default));
        Assert.Equal(RollingPlanCodes.CauseRequired, blocked.Code);
        var lateLine = (await _sut.GetAsync(Project, plan.Id, default))!;
        Assert.Equal([_concrete], lateLine.Lines.Where(x => x.NeedsCause).Select(x => x.TaskId));
        var notLate = await Assert.ThrowsAsync<RollingPlanException>(() => _sut.SetLateCauseAsync(Project, plan.Id, lateLine.Lines.Single(x => x.TaskId == _steel).Id, new RollingPlanLateCauseRequest { LateCause = "x" }, Engineer, default));
        Assert.Equal(RollingPlanCodes.CauseNotAllowed, notLate.Code);
        var saved = (await _sut.SetLateCauseAsync(Project, plan.Id, lateLine.Lines.Single(x => x.TaskId == _concrete).Id, new RollingPlanLateCauseRequest { LateCause = "Mưa kéo dài" }, Engineer, default))!;
        Assert.Equal("Mưa kéo dài", saved.Lines.Single(x => x.TaskId == _concrete).LateCause);
        var line = await _db.RollingPlanLines.AsNoTracking().SingleAsync(x => x.TaskId == _concrete);
        Assert.Equal(Engineer, line.LateCauseByUserId); Assert.NotNull(line.LateCauseAt);
        await _sut.CreateAsync(Project, Request(nextMonday, Line(_concrete, 70, 90)), Engineer, default);
        var afterNextPlan = await Assert.ThrowsAsync<RollingPlanException>(() => _sut.SetLateCauseAsync(Project, plan.Id, line.Id, new RollingPlanLateCauseRequest { LateCause = "Đổi ý" }, Engineer, default));
        Assert.Equal(RollingPlanCodes.CauseNotAllowed, afterNextPlan.Code);
    }
    [Fact]
    public async Task Prefill_CarriesUnfinishedTasksOfThePreviousPlan()
    {
        await _sut.CreateAsync(Project, Request(Monday, Line(_concrete, 60, 85)), Engineer, default);
        _clock.Set(Monday.AddDays(7));
        var prefill = await _sut.PrefillAsync(Project, Monday.AddDays(7), default);
        Assert.Contains(prefill.Lines, x => x.TaskId == _concrete && x.CarriedOver);
    }
    private static readonly DateOnly Monday = new(2026, 12, 7);
    private static RollingPlanCreateRequest Request(DateOnly week, params RollingPlanLineRequest[] lines) => new() { WeekStart = week, Lines = [.. lines] };
    private RollingPlanLineRequest Line(int taskId, decimal week1, decimal week2) =>
        new() { TaskId = taskId, ResponsibleUserId = Engineer, ExpectedWeek1Percent = week1, ExpectedWeek2Percent = week2 };
    private void Report(int taskId, int percent, int reporter)
    {
        var task = _db.ConstructionTasks.Single(x => x.Id == taskId);
        task.ProgressPercent = percent; task.ProgressReportedAt = DateTime.UtcNow; task.ProgressReportedByUserId = reporter;
        _db.SaveChanges();
    }
    private List<CmScheduleLine> Lines(int shiftDays = 0) =>
    [
        new(_concrete, null, Guid.NewGuid(), "1.1", "Đổ bê tông sàn", Monday, Monday.AddDays(5), Monday.AddDays(shiftDays), Monday.AddDays(5 + shiftDays), 50, true, []),
        new(_steel, null, Guid.NewGuid(), "1.2", "Lắp cốt thép", Monday.AddDays(2), Monday.AddDays(9), Monday.AddDays(2 + shiftDays), Monday.AddDays(9 + shiftDays), 50, true, []),
        new(_later, null, Guid.NewGuid(), "1.3", "Hoàn thiện", Monday.AddDays(20), Monday.AddDays(30), Monday.AddDays(20 + shiftDays), Monday.AddDays(30 + shiftDays), 0, true, []),
    ];
    private void Seed()
    {
        ConstructionTask Task(string code, string name) => new() { OperationalProjectId = Project, TaskCode = code, Name = name, Wbs = code };
        var tasks = new[] { Task("1.1", "Đổ bê tông sàn"), Task("1.2", "Lắp cốt thép"), Task("1.3", "Hoàn thiện") };
        _db.ConstructionTasks.AddRange(tasks);
        _db.SaveChanges();
        (_concrete, _steel, _later) = (tasks[0].Id, tasks[1].Id, tasks[2].Id);
        _db.CmScheduleBaselines.Add(new CmScheduleBaseline
        {
            OperationalProjectId = Project,
            Version = 1,
            Status = "Published",
            SiteManagerUserId = SiteManager,
            ItemsJson = JsonSerializer.Serialize(Lines()),
        });
        _db.SaveChanges();
    }
    private sealed class ClockStub(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Set(DateOnly day) => _now = new DateTimeOffset(day.Year, day.Month, day.Day, 3, 0, 0, TimeSpan.Zero);
    }
}
