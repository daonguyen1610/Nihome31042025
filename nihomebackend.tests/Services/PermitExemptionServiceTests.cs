using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class PermitExemptionServiceTests : IDisposable
{
    private const int Legal = 11, Board = 12, Viewer = 13;
    private const string View = "permit.checklists.view";
    private const string Manage = "permit.checklists.manage";
    private const string Approve = "permit.exemptions.approve";
    private const string ProjectView = "operations.projects.view";
    private const string Reason = "Công trình thuộc diện miễn giấy phép.";
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly PermitExemptionService _sut;
    private readonly PermitChecklistItem _permit = new() { OperationalProjectId = 1, PermitTypeCode = "gpxd", IsRequired = true };

    public PermitExemptionServiceTests()
    {
        _db.Users.AddRange(new ApplicationUser { Id = Legal, FullName = "Pháp lý" },
            new ApplicationUser { Id = Board, FullName = "Giám đốc" }, new ApplicationUser { Id = Viewer });
        _db.OperationalProjects.Add(new OperationalProject { Id = 1, ProjectManagerUserId = Board, CreatedByUserId = Legal });
        _db.OperationalProjectMembers.Add(new OperationalProjectMember { OperationalProjectId = 1, UserId = Viewer });
        _db.PermitChecklistItems.Add(_permit);
        _db.SaveChanges();
        Grant(Legal, ProjectView, View, Manage);
        Grant(Board, ProjectView, View, Approve);
        Grant(Viewer, ProjectView, View);
        _sut = new(_db, _permissions.Object, new ProjectAccessService(_db, _permissions.Object));
    }

    public void Dispose() => _db.Dispose();

    private void Grant(int user, params string[] codes)
    {
        _permissions.Setup(x => x.GetForUserAsync(user, It.IsAny<CancellationToken>())).ReturnsAsync(codes.ToHashSet());
        _permissions.Setup(x => x.HasAsync(user, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int _, string code, CancellationToken _) => codes.Contains(code));
    }

    private async Task<int> RequestAsync() =>
        (await _sut.RequestAsync(_permit.Id, $" {Reason} ", Legal))!.Exemption!.Id;

    private static async Task Refused(string code, Func<Task> run, int status = 400)
    {
        var error = await Assert.ThrowsAsync<PermitExemptionException>(run);
        Assert.Equal("PERMIT_EXEMPTION_" + code, error.Code);
        Assert.Equal(status, error.Status);
        Assert.NotEmpty(error.Message);
    }

    [Fact]
    public async Task Approval_and_revocation_preserve_the_decision_and_allow_a_new_request()
    {
        var initial = await _sut.GetAsync(_permit.Id, Legal);
        Assert.Null(initial!.Exemption);
        Assert.True(initial.CanRequest);
        var id = await RequestAsync();
        var pending = await _sut.GetAsync(_permit.Id, Board);
        Assert.True(pending!.CanApprove);
        Assert.False(pending.CanRevoke);
        Assert.Equal(Reason, pending.Exemption!.Reason);
        Assert.Equal("Pháp lý", pending.Exemption.RequestedByName);
        await Refused("ALREADY_OPEN", () => _sut.RequestAsync(_permit.Id, Reason, Legal), 409);
        await Refused("NOT_PENDING", () => _sut.DecideAsync(_permit.Id, id + 1, true, null, Board));
        await Refused("NOT_OPEN", () => _sut.RevokeAsync(_permit.Id, id + 1, null, Legal));

        var approved = await _sut.DecideAsync(_permit.Id, id, true, " Đã kiểm tra ", Board);
        Assert.True(approved!.CanRevoke);
        Assert.False(approved.CanApprove);
        Assert.Equal("Approved", approved.Exemption!.Status);
        Assert.Equal("Giám đốc", approved.Exemption.DecidedByName);
        await Refused("ALREADY_OPEN", () => _sut.RequestAsync(_permit.Id, Reason, Legal), 409);
        await Refused("NOT_PENDING", () => _sut.DecideAsync(_permit.Id, id, false, "Lý do", Board));
        var revoked = await _sut.RevokeAsync(_permit.Id, id, " Đã đổi phạm vi ", Legal);
        Assert.True(revoked!.CanRequest);
        Assert.Equal("Revoked", revoked.Exemption!.Status);
        Assert.Equal("Đã kiểm tra", revoked.Exemption.DecisionNote);
        Assert.Equal("Đã đổi phạm vi", revoked.Exemption.RevokeNote);
        Assert.Equal("Pháp lý", revoked.Exemption.RevokedByName);
        await Refused("NOT_OPEN", () => _sut.RevokeAsync(_permit.Id, id, Reason, Legal));
        Assert.NotEqual(id, await RequestAsync());
        Assert.Equal(new[] { "ExemptionRequested", "ExemptionApproved", "ExemptionRevoked", "ExemptionRequested" },
            _db.PermitChecklistHistory.OrderBy(x => x.Id).Select(x => x.Action));
        Assert.All(_db.PermitChecklistHistory, x => Assert.Equal(x.FromStatus, x.ToStatus));
    }

    [Fact]
    public async Task Only_a_manager_can_withdraw_pending_and_rejection_requires_a_note()
    {
        var id = await RequestAsync();
        await Refused("FORBIDDEN", () => _sut.RevokeAsync(_permit.Id, id, Reason, Board), 403);
        var withdrawn = await _sut.RevokeAsync(_permit.Id, id, null, Legal);
        Assert.True(withdrawn!.CanRequest);
        Assert.Null(withdrawn.Exemption!.DecidedAt);
        Assert.NotNull(withdrawn.Exemption.RevokedAt);
        var next = await RequestAsync();
        await Refused("NOT_PENDING", () => _sut.DecideAsync(_permit.Id, id, true, null, Board));
        var rejected = await _sut.DecideAsync(_permit.Id, next, false, "Thiếu căn cứ", Board);
        Assert.Equal("Rejected", rejected!.Exemption!.Status);
        Assert.Equal("Thiếu căn cứ", rejected.Exemption.DecisionNote);
        Assert.True((await _sut.GetAsync(_permit.Id, Legal))!.CanRequest);
        Assert.Contains(_db.PermitChecklistHistory, x => x.Action == "ExemptionWithdrawn");
        Assert.Contains(_db.PermitChecklistHistory, x => x.Action == "ExemptionRejected");
    }

    [Fact]
    public async Task Validates_length_and_required_notes_before_mutating_any_row()
    {
        string?[] invalid = [null, "", "  ", new string('x', 2001)];
        foreach (var value in invalid)
            await Refused("REASON_REQUIRED", () => _sut.RequestAsync(_permit.Id, value, Legal));
        Assert.Empty(_db.PermitExemptions);
        var pending = await _sut.RequestAsync(_permit.Id, new string('x', 2000), Legal);
        var id = pending!.Exemption!.Id;
        foreach (var value in invalid)
            await Refused("REASON_REQUIRED", () => _sut.DecideAsync(_permit.Id, id, false, value, Board));
        await Refused("REASON_REQUIRED", () => _sut.DecideAsync(_permit.Id, id, true, invalid[^1], Board));
        await _sut.DecideAsync(_permit.Id, id, true, null, Board);
        foreach (var value in invalid)
            await Refused("REASON_REQUIRED", () => _sut.RevokeAsync(_permit.Id, id, value, Board));
        Assert.Equal(PermitExemptionStatus.Approved, _db.PermitExemptions.Single().Status);
        Assert.Null(_db.PermitExemptions.Single().RevokedAt);
        Assert.Equal(2, await _db.PermitChecklistHistory.CountAsync());
    }

    [Fact]
    public async Task Optional_permit_only_gates_a_project_with_no_required_permit_and_expiry_is_inclusive()
    {
        _permit.IsRequired = false;
        var required = new PermitChecklistItem { OperationalProjectId = 1, IsRequired = true, PermitTypeCode = "pccc" };
        _db.PermitChecklistItems.Add(required);
        await _db.SaveChangesAsync();
        Assert.False((await _sut.GetAsync(_permit.Id, Legal))!.GatesStart);
        await Refused("NOT_GATING", () => _sut.RequestAsync(_permit.Id, Reason, Legal));
        required.IsRequired = false;
        _permit.Status = PermitStatus.Issued;
        var today = await DisplaySettings.TodayAsync(_db, default);
        _permit.ExpiresAt = today.ToDateTime(TimeOnly.MinValue);
        await _db.SaveChangesAsync();
        var valid = await _sut.GetAsync(_permit.Id, Legal);
        Assert.True(valid!.GatesStart);
        Assert.False(valid.CanRequest);
        await Refused("NOT_NEEDED", () => _sut.RequestAsync(_permit.Id, Reason, Legal));
        _permit.ExpiresAt = today.AddDays(-1).ToDateTime(TimeOnly.MinValue);
        await _db.SaveChangesAsync();
        await RequestAsync();
    }

    [Fact]
    public async Task Requester_and_current_permit_owner_cannot_decide_even_with_permission()
    {
        Grant(Legal, ProjectView, View, Manage, Approve);
        var id = await RequestAsync();
        Assert.False((await _sut.GetAsync(_permit.Id, Legal))!.CanApprove);
        await Refused("SELF_APPROVAL", () => _sut.DecideAsync(_permit.Id, id, true, null, Legal), 403);
        _permit.OwnerUserId = Board;
        await _db.SaveChangesAsync();
        Assert.False((await _sut.GetAsync(_permit.Id, Board))!.CanApprove);
        await Refused("SELF_APPROVAL", () => _sut.DecideAsync(_permit.Id, id, false, Reason, Board), 403);
        _permit.WorkTask = new DepartmentWorkTask { AssigneeUserId = Viewer };
        await _db.SaveChangesAsync();
        Assert.True((await _sut.GetAsync(_permit.Id, Board))!.CanApprove);
        _permit.WorkTask.AssigneeUserId = Board;
        _permit.OwnerUserId = Legal;
        await _db.SaveChangesAsync();
        await Refused("SELF_APPROVAL", () => _sut.DecideAsync(_permit.Id, id, true, null, Board), 403);
        Assert.Single(_db.PermitChecklistHistory);
    }

    [Fact]
    public async Task View_alone_never_grants_a_write_and_hidden_projects_are_not_found()
    {
        await Refused("FORBIDDEN", () => _sut.RequestAsync(_permit.Id, Reason, Viewer), 403);
        var id = await RequestAsync();
        var state = await _sut.GetAsync(_permit.Id, Viewer);
        Assert.False(state!.CanApprove || state.CanRequest || state.CanRevoke);
        await Refused("FORBIDDEN", () => _sut.DecideAsync(_permit.Id, id, true, null, Viewer), 403);
        await Refused("FORBIDDEN", () => _sut.RevokeAsync(_permit.Id, id, Reason, Viewer), 403);
        Assert.Null(await _sut.GetAsync(_permit.Id, 99));
        Assert.Null(await _sut.RequestAsync(_permit.Id, Reason, 99));
        Assert.Null(await _sut.DecideAsync(_permit.Id, id, true, null, 99));
        Assert.Null(await _sut.RevokeAsync(_permit.Id, id, Reason, 99));
        Assert.Single(_db.PermitChecklistHistory);
    }

    [Fact]
    public async Task Inbox_requires_both_views_and_approval_and_observes_project_scope_and_authorship()
    {
        var id = await RequestAsync();
        var inbox = new PendingApprovalService(_db, _permissions.Object, Mock.Of<IQuoteApprovalEmailService>(),
            new DesignApprovalInboxService(_db));
        Task<List<PendingApprovalService.Entry>> Entries(int userId) =>
            inbox.WaitingForAsync(userId, [PendingApprovalSources.PermitExemption], default);
        var item = Assert.Single(await Entries(Board));
        Assert.Equal(id, item.Key);
        Assert.Equal(_permit.OperationalProjectId, item.ProjectId);
        Assert.Equal(Legal, item.SubmittedByUserId);
        Grant(Legal, ProjectView, View, Approve);
        Assert.Empty(await Entries(Legal));
        Assert.Empty(await Entries(Viewer));
        Grant(Board, Approve, View);
        Assert.Empty(await Entries(Board));
        Grant(Board, Approve, ProjectView);
        Assert.Empty(await Entries(Board));
        Grant(99, Approve, ProjectView, View);
        Assert.Empty(await Entries(99));
        Grant(99, Approve, ProjectView, View, "operations.projects.view.all");
        Assert.Single(await Entries(99));
        _permit.OwnerUserId = 99;
        await _db.SaveChangesAsync();
        Assert.Empty(await Entries(99));
    }

    [Fact]
    public async Task Only_the_latest_preparation_freezes_all_actions_after_start()
    {
        _db.ConstructionPreparations.AddRange(
            new ConstructionPreparation { OperationalProjectId = 1, Version = 1, Status = ConstructionPreparationStatus.InConstruction },
            new ConstructionPreparation { OperationalProjectId = 1, Version = 2 });
        await _db.SaveChangesAsync();
        var id = await RequestAsync();
        _db.ConstructionPreparations.Single(x => x.Version == 2).Status = ConstructionPreparationStatus.InConstruction;
        await _db.SaveChangesAsync();
        Assert.False((await _sut.GetAsync(_permit.Id, Board))!.CanApprove);
        Assert.False((await _sut.GetAsync(_permit.Id, Legal))!.CanRevoke);
        await Refused("STARTED", () => _sut.RequestAsync(_permit.Id, Reason, Legal), 409);
        await Refused("STARTED", () => _sut.DecideAsync(_permit.Id, id, true, null, Board), 409);
        await Refused("STARTED", () => _sut.RevokeAsync(_permit.Id, id, Reason, Legal), 409);
        Assert.Single(_db.PermitChecklistHistory);
    }
}
