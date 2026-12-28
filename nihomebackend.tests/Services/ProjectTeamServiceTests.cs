using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class ProjectTeamServiceTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IProjectAccessService> _access = new();
    private readonly ProjectTeamService _service;
    private readonly int _projectId;
    private readonly int _otherProjectId;
    private readonly int _callerId;
    private readonly int _managerUserId;
    private readonly int _memberUserId;
    private readonly int _otherUserId;
    private readonly int _inactiveUserId;

    public ProjectTeamServiceTests()
    {
        var caller = AddUser("0901000001", "Caller");
        var manager = AddUser("0901000002", "Manager");
        var member = AddUser("0901000003", "Member");
        var other = AddUser("0901000004", "Other");
        var inactive = AddUser("0901000005", "Inactive", false);
        var customer = new Customer
        {
            Name = "Project team customer",
            Type = CustomerType.Company,
            SourceCode = "referral",
        };
        _db.Customers.Add(customer);
        _db.MasterDataOptions.AddRange(
            new MasterDataOption
            {
                Category = "design_discipline",
                Code = "architecture",
                Name = "Architecture",
                IsActive = true,
            },
            new MasterDataOption
            {
                Category = "design_discipline",
                Code = "structure",
                Name = "Structure",
                IsActive = true,
            });
        _db.SaveChanges();
        var project = AddProject(customer.Id, "PJ-TEAM-1", manager.Id);
        var otherProject = AddProject(customer.Id, "PJ-TEAM-2", manager.Id);

        _callerId = caller.Id;
        _managerUserId = manager.Id;
        _memberUserId = member.Id;
        _otherUserId = other.Id;
        _inactiveUserId = inactive.Id;
        _projectId = project.Id;
        _otherProjectId = otherProject.Id;
        _access.Setup(value => value.CanManageTeamAsync(_callerId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _access.Setup(value => value.CanViewOperationalProjectAsync(_callerId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _service = new ProjectTeamService(_db, _access.Object);
    }

    [Fact]
    public async Task AddMemberAsync_MultiRoleAndReporting_ReturnsCompleteTeam()
    {
        var manager = await AddMemberAsync(_managerUserId, "Project Manager", Role("ProjectManager"));
        var member = await AddMemberAsync(
            _memberUserId,
            "Lead Architect",
            Role("Architect", "Discipline", "architecture"),
            Role("DesignLead", "Module", "Design"),
            reportsToMemberId: manager.Id);

        var team = await _service.GetAsync(_projectId, _callerId);

        Assert.NotNull(team);
        Assert.True(team.CanManage);
        Assert.Equal(manager.Id, member.ReportsToMemberId);
        Assert.Equal("Manager", member.ReportsToName);
        Assert.Equal(2, member.Roles.Count);
        Assert.Equal(2, team.Members.Count);
        Assert.Contains(team.RoleDefinitions, role => role.Code == "DesignLead" && role.CanManageTeam);
        Assert.Contains("Design", team.ModuleOptions);
        Assert.Contains("architecture", team.DisciplineOptions);
    }

    [Fact]
    public async Task AddMemberAsync_InvalidScopeValue_IsRejected()
    {
        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            AddMemberAsync(
                _memberUserId,
                "Architect",
                Role("Architect", "Discipline", "not-a-discipline")));
    }

    [Fact]
    public async Task DesignLeadership_FromTeam_UpdatesProjectAndRejectsSecondHolder()
    {
        var operational = await _db.OperationalProjects.FindAsync(_projectId);
        var design = new DesignProject
        {
            OperationalProjectId = _projectId,
            CustomerId = operational!.CustomerId,
            ProjectCode = "DP-TEAM-SYNC",
            Name = "NICON – Nhà xưởng An Phú",
        };
        _db.DesignProjects.Add(design);
        await _db.SaveChangesAsync();
        _access.Setup(value => value.CanManageDesignProjectAsync(_callerId, design.Id,
                It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(true);

        var managerRequest = Member(_managerUserId, "Chủ nhiệm thiết kế",
            Role("ProjectManager", "Module", "Design"));
        managerRequest.DesignProjectId = design.Id;
        var manager = await _service.AddMemberAsync(_projectId, managerRequest, _callerId);
        Assert.Equal(_managerUserId, (await _db.DesignProjects.FindAsync(design.Id))!.ProjectManagerUserId);

        var duplicate = Member(_otherUserId, "Chủ nhiệm thiết kế khác",
            Role("ProjectManager", "Module", "Design"));
        duplicate.DesignProjectId = design.Id;
        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.AddMemberAsync(_projectId, duplicate, _callerId));
        Assert.Equal(_managerUserId, (await _db.DesignProjects.FindAsync(design.Id))!.ProjectManagerUserId);

        var architectRequest = Member(_otherUserId, "Kiến trúc sư",
            Role("Architect", "Module", "Design"));
        architectRequest.DesignProjectId = design.Id;
        var architect = await _service.AddMemberAsync(_projectId, architectRequest, _callerId);
        Assert.Equal(_managerUserId, (await _db.DesignProjects.FindAsync(design.Id))!.ProjectManagerUserId);
        architectRequest.RowVersion = architect.RowVersion;
        architectRequest.Position = "Kiến trúc sư trưởng";
        await _service.UpdateMemberAsync(_projectId, architect.Id, architectRequest, _callerId);
        Assert.Equal(_managerUserId, (await _db.DesignProjects.FindAsync(design.Id))!.ProjectManagerUserId);

        var changed = Member(_managerUserId, "Kiến trúc sư", Role("Architect", "Module", "Design"));
        changed.DesignProjectId = design.Id;
        changed.RowVersion = manager.RowVersion;
        await _service.UpdateMemberAsync(_projectId, manager.Id, changed, _callerId);
        Assert.Null((await _db.DesignProjects.FindAsync(design.Id))!.ProjectManagerUserId);
    }

    [Fact]
    public async Task GetAsync_AccountActivationControlsEligibilityWithoutEndingMembership()
    {
        var member = await AddMemberAsync(_memberUserId, "NICON – Design coordinator", Role("Architect"));
        var user = await _db.Users.FindAsync(_memberUserId);
        user!.IsActive = false;
        await _db.SaveChangesAsync();

        var inactive = (await _service.GetAsync(_projectId, _callerId))!.Members.Single(item => item.Id == member.Id);
        Assert.True(inactive.IsActive);
        Assert.False(inactive.IsUserActive);
        Assert.Null(inactive.EndedAt);
        Assert.Equal(_memberUserId, inactive.UserId);

        user.IsActive = true;
        await _db.SaveChangesAsync();
        var reactivated = (await _service.GetAsync(_projectId, _callerId))!.Members.Single(item => item.Id == member.Id);
        Assert.True(reactivated.IsActive);
        Assert.True(reactivated.IsUserActive);
    }

    [Fact]
    public async Task AddAssignmentAsync_CanonicalizesValuesAndRejectsUnknownCodes()
    {
        var member = await AddMemberAsync(_memberUserId, "Architect", Role("Architect"));
        var canonical = Assignment("DES-CANONICAL", member.Id);
        canonical.Module = "design";
        canonical.Discipline = "Architecture";
        var unknownModule = Assignment("DES-BAD-MODULE", member.Id);
        unknownModule.Module = "Unknown";
        var unknownDiscipline = Assignment("DES-BAD-DISCIPLINE", member.Id);
        unknownDiscipline.Discipline = "Unknown";

        var created = await _service.AddAssignmentAsync(_projectId, canonical, _callerId);

        Assert.Equal("Design", created.Module);
        Assert.Equal("architecture", created.Discipline);
        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.AddAssignmentAsync(_projectId, unknownModule, _callerId));
        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.AddAssignmentAsync(_projectId, unknownDiscipline, _callerId));
    }

    [Fact]
    public async Task AddAssignmentAsync_ParallelAssignmentsKeepDistinctKpiIdentity()
    {
        var member = await AddMemberAsync(_memberUserId, "Architect", Role("Architect"));

        var first = await _service.AddAssignmentAsync(
            _projectId,
            Assignment("DES-ARCH-01", member.Id, parallelGroup: "DESIGN-SPRINT-1"),
            _callerId);
        var second = await _service.AddAssignmentAsync(
            _projectId,
            Assignment("DES-ARCH-02", member.Id, parallelGroup: "DESIGN-SPRINT-1"),
            _callerId);

        Assert.Equal($"{_projectId}:DES-ARCH-01:{member.Id}", first.KpiIdentity);
        Assert.Equal($"{_projectId}:DES-ARCH-02:{member.Id}", second.KpiIdentity);
        Assert.NotEqual(first.KpiIdentity, second.KpiIdentity);
        Assert.Equal(2, (await _service.GetAsync(_projectId, _callerId))!.Assignments.Count);
    }

    [Fact]
    public async Task UpdateMemberAsync_MemberWithoutRoles_CanStillBeEnded()
    {
        var member = await AddMemberAsync(_memberUserId, "Architect", Role("Architect"));
        _db.OperationalProjectMemberRoles.RemoveRange(_db.OperationalProjectMemberRoles.Where(x => x.MemberId == member.Id));
        await _db.SaveChangesAsync();
        var request = new UpsertOperationalProjectMemberRequest
        {
            UserId = _memberUserId,
            Position = "Architect",
            StartedAt = member.StartedAt,
            RowVersion = member.RowVersion,
        };
        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.UpdateMemberAsync(_projectId, member.Id, request, _callerId));

        request.EndedAt = member.StartedAt.AddDays(1);
        var ended = await _service.UpdateMemberAsync(_projectId, member.Id, request, _callerId);

        Assert.False(ended!.IsActive);
    }

    [Fact]
    public async Task UpdateMemberAsync_AppendsImmutableHistorySnapshots()
    {
        var created = await AddMemberAsync(_memberUserId, "Architect", Role("Architect"));
        var firstHistory = Assert.Single((await _service.GetHistoryAsync(_projectId, _callerId))!);
        var originalSnapshot = firstHistory.SnapshotJson;
        var request = Member(_memberUserId, "Senior Architect", Role("DesignLead"));
        request.RowVersion = created.RowVersion;

        await _service.UpdateMemberAsync(_projectId, created.Id, request, _callerId);

        var history = (await _service.GetHistoryAsync(_projectId, _callerId))!;
        Assert.Equal(2, history.Count);
        Assert.Contains(history, item => item.Action == "Created" && item.SnapshotJson == originalSnapshot);
        Assert.Contains(history, item => item.Action == "Updated" && item.SnapshotJson.Contains("Senior Architect"));
    }

    [Fact]
    public async Task AddMemberAsync_DuplicateActiveMembership_IsRejected()
    {
        await AddMemberAsync(_memberUserId, "Architect", Role("Architect"));

        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            AddMemberAsync(_memberUserId, "Architect again", Role("Architect")));
    }

    [Fact]
    public async Task AddAssignmentAsync_DuplicateWorkAndAssignee_IsRejected()
    {
        var member = await AddMemberAsync(_memberUserId, "Architect", Role("Architect"));
        await _service.AddAssignmentAsync(_projectId, Assignment("DES-01", member.Id), _callerId);

        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.AddAssignmentAsync(_projectId, Assignment("DES-01", member.Id), _callerId));
    }

    [Theory]
    [InlineData("Project", "Architecture")]
    [InlineData("Module", null)]
    [InlineData("Discipline", null)]
    [InlineData("Invalid", null)]
    public async Task AddMemberAsync_InvalidRoleScope_IsRejected(string scope, string? scopeValue)
    {
        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            AddMemberAsync(_memberUserId, "Architect", Role("Architect", scope, scopeValue)));
    }

    [Fact]
    public async Task AddMemberAsync_InvalidDateOrInactiveUser_IsRejected()
    {
        var invalidDate = Member(_memberUserId, "Architect", Role("Architect"));
        invalidDate.EndedAt = invalidDate.StartedAt.AddDays(-1);

        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.AddMemberAsync(_projectId, invalidDate, _callerId));
        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            AddMemberAsync(_inactiveUserId, "Inactive", Role("Observer")));
    }

    [Fact]
    public async Task UpdateMemberAsync_SelfManager_IsRejected()
    {
        var member = await AddMemberAsync(_memberUserId, "Architect", Role("Architect"));
        var request = Member(_memberUserId, "Architect", Role("Architect"));
        request.ReportsToMemberId = member.Id;
        request.RowVersion = member.RowVersion;

        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.UpdateMemberAsync(_projectId, member.Id, request, _callerId));
    }

    [Fact]
    public async Task UpdateMemberAsync_CrossProjectManager_IsRejected()
    {
        var member = await AddMemberAsync(_memberUserId, "Architect", Role("Architect"));
        var manager = await AddMemberAsync(
            _managerUserId,
            "Other PM",
            Role("ProjectManager"),
            projectId: _otherProjectId);
        var request = Member(_memberUserId, "Architect", Role("Architect"));
        request.ReportsToMemberId = manager.Id;
        request.RowVersion = member.RowVersion;

        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.UpdateMemberAsync(_projectId, member.Id, request, _callerId));
    }

    [Fact]
    public async Task UpdateMemberAsync_ReportingCycle_IsRejected()
    {
        var first = await AddMemberAsync(_managerUserId, "Manager", Role("ProjectManager"));
        var second = await AddMemberAsync(
            _memberUserId,
            "Architect",
            Role("Architect"),
            reportsToMemberId: first.Id);
        var request = Member(_managerUserId, "Manager", Role("ProjectManager"));
        request.ReportsToMemberId = second.Id;
        request.RowVersion = first.RowVersion;

        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.UpdateMemberAsync(_projectId, first.Id, request, _callerId));
    }

    [Fact]
    public async Task UpdateMemberAsync_ChangingUserIdentity_IsRejected()
    {
        var member = await AddMemberAsync(_memberUserId, "Architect", Role("Architect"));
        var request = Member(_otherUserId, "Architect", Role("Architect"));
        request.RowVersion = member.RowVersion;

        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.UpdateMemberAsync(_projectId, member.Id, request, _callerId));
    }

    [Fact]
    public async Task UpdateMemberAsync_EndingMemberWithActiveDependencies_IsRejected()
    {
        var manager = await AddMemberAsync(_managerUserId, "Manager", Role("ProjectManager"));
        var member = await AddMemberAsync(
            _memberUserId,
            "Architect",
            Role("Architect"),
            reportsToMemberId: manager.Id);
        await _service.AddAssignmentAsync(
            _projectId,
            Assignment("DES-ACTIVE", member.Id, manager.Id),
            _callerId);
        var request = Member(_managerUserId, "Manager", Role("ProjectManager"));
        request.EndedAt = DateTime.UtcNow;
        request.RowVersion = manager.RowVersion;

        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.UpdateMemberAsync(_projectId, manager.Id, request, _callerId));
    }

    [Fact]
    public async Task AddAssignmentAsync_EndedOrCrossProjectMemberAndInvalidDates_AreRejected()
    {
        var ended = await AddMemberAsync(
            _memberUserId,
            "Former Architect",
            Role("Architect"),
            endedAt: DateTime.UtcNow);
        var crossProject = await AddMemberAsync(
            _otherUserId,
            "Other Architect",
            Role("Architect"),
            projectId: _otherProjectId);
        var invalidDates = Assignment("DES-DATE", ended.Id);
        invalidDates.PlannedStart = DateTime.UtcNow;
        invalidDates.PlannedEnd = invalidDates.PlannedStart.Value.AddDays(-1);

        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.AddAssignmentAsync(_projectId, Assignment("DES-ENDED", ended.Id), _callerId));
        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.AddAssignmentAsync(_projectId, Assignment("DES-CROSS", crossProject.Id), _callerId));
        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.AddAssignmentAsync(_projectId, invalidDates, _callerId));
    }

    [Fact]
    public async Task AddAssignmentAsync_AssigneeCannotManageOwnWork()
    {
        var member = await AddMemberAsync(_memberUserId, "Architect", Role("Architect"));

        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.AddAssignmentAsync(
                _projectId,
                Assignment("DES-SELF-MANAGED", member.Id, member.Id),
                _callerId));
    }

    [Fact]
    public async Task UpdateAssignmentAsync_TerminalAssignment_IsImmutable()
    {
        var member = await AddMemberAsync(_memberUserId, "Architect", Role("Architect"));
        var request = Assignment("DES-DONE", member.Id);
        request.Status = "Completed";
        var assignment = await _service.AddAssignmentAsync(_projectId, request, _callerId);
        var update = Assignment("DES-DONE", member.Id);
        update.RowVersion = assignment.RowVersion;

        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.UpdateAssignmentAsync(_projectId, assignment.Id, update, _callerId));
    }

    [Fact]
    public async Task UpdateAssignmentAsync_WorkKey_IsImmutable()
    {
        var firstMember = await AddMemberAsync(_memberUserId, "Architect", Role("Architect"));
        var assignment = await _service.AddAssignmentAsync(
            _projectId, Assignment("DES-STABLE", firstMember.Id), _callerId);
        var changedWorkKey = Assignment("DES-CHANGED", firstMember.Id);
        changedWorkKey.RowVersion = assignment.RowVersion;

        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.UpdateAssignmentAsync(_projectId, assignment.Id, changedWorkKey, _callerId));

        var persisted = await _db.OperationalProjectAssignments.FindAsync(assignment.Id);
        Assert.Equal("DES-STABLE", persisted!.WorkKey);
        Assert.Equal(firstMember.Id, persisted.AssigneeMemberId);
    }

    [Fact]
    public async Task UpdateMemberAsync_InvalidRowVersionToken_IsRejected()
    {
        var member = await AddMemberAsync(_memberUserId, "Architect", Role("Architect"));
        var request = Member(_memberUserId, "Architect", Role("Architect"));
        request.RowVersion = "not-base64";

        await Assert.ThrowsAsync<CrmConcurrencyTokenException>(() =>
            _service.UpdateMemberAsync(_projectId, member.Id, request, _callerId));
    }

    [Fact]
    public async Task AddAssignmentAsync_SubtaskUnderRootAssignment_IsPersistedWithParent()
    {
        var designId = await AddDesignProjectAsync("DP-SUBTASK");
        var member = await AddDesignMemberAsync(designId, _memberUserId, "Architect");
        var root = await _service.AddAssignmentAsync(
            _projectId, DesignAssignment("DES-ROOT", member.Id, designId), _callerId);

        var childRequest = DesignAssignment("DES-CHILD", member.Id, designId);
        childRequest.ParentAssignmentId = root.Id;
        var child = await _service.AddAssignmentAsync(_projectId, childRequest, _callerId);

        Assert.Equal(root.Id, child.ParentAssignmentId);
        var persisted = await _db.OperationalProjectAssignments.AsNoTracking()
            .SingleAsync(item => item.Id == child.Id);
        Assert.Equal(root.Id, persisted.ParentAssignmentId);
    }

    [Fact]
    public async Task AddAssignmentAsync_Subtask_RejectsSelfSecondLevelTerminalAndForeignParent()
    {
        var designId = await AddDesignProjectAsync("DP-SUBTASK-GUARD");
        var member = await AddDesignMemberAsync(designId, _memberUserId, "Architect");
        var root = await _service.AddAssignmentAsync(
            _projectId, DesignAssignment("DES-ROOT-GUARD", member.Id, designId), _callerId);

        var selfParent = DesignAssignment("DES-ROOT-GUARD", member.Id, designId);
        selfParent.RowVersion = root.RowVersion;
        selfParent.ParentAssignmentId = root.Id;
        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.UpdateAssignmentAsync(_projectId, root.Id, selfParent, _callerId));

        var childRequest = DesignAssignment("DES-CHILD-GUARD", member.Id, designId);
        childRequest.ParentAssignmentId = root.Id;
        var child = await _service.AddAssignmentAsync(_projectId, childRequest, _callerId);

        var grandChildRequest = DesignAssignment("DES-GRANDCHILD-GUARD", member.Id, designId);
        grandChildRequest.ParentAssignmentId = child.Id;
        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.AddAssignmentAsync(_projectId, grandChildRequest, _callerId));

        var secondRoot = await _service.AddAssignmentAsync(
            _projectId, DesignAssignment("DES-ROOT-2-GUARD", member.Id, designId), _callerId);
        var promoteParent = DesignAssignment("DES-ROOT-GUARD", member.Id, designId);
        promoteParent.RowVersion = root.RowVersion;
        promoteParent.ParentAssignmentId = secondRoot.Id;
        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.UpdateAssignmentAsync(_projectId, root.Id, promoteParent, _callerId));

        var completedRequest = DesignAssignment("DES-ROOT-DONE", member.Id, designId);
        completedRequest.Status = "Completed";
        var completedRoot = await _service.AddAssignmentAsync(_projectId, completedRequest, _callerId);
        var lateChild = DesignAssignment("DES-LATE-CHILD", member.Id, designId);
        lateChild.ParentAssignmentId = completedRoot.Id;
        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.AddAssignmentAsync(_projectId, lateChild, _callerId));

        var foreignMember = await AddMemberAsync(
            _memberUserId, "Architect", Role("Architect"), projectId: _otherProjectId);
        var foreignRoot = await _service.AddAssignmentAsync(
            _otherProjectId, Assignment("DES-FOREIGN-ROOT", foreignMember.Id), _callerId);
        var crossProjectChild = DesignAssignment("DES-CROSS-CHILD", member.Id, designId);
        crossProjectChild.ParentAssignmentId = foreignRoot.Id;
        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.AddAssignmentAsync(_projectId, crossProjectChild, _callerId));
    }

    [Fact]
    public async Task UpdateAssignmentAsync_Reassign_PreservesParentAssignmentId()
    {
        var designId = await AddDesignProjectAsync("DP-SUBTASK-REASSIGN");
        var member = await AddDesignMemberAsync(designId, _memberUserId, "Architect");
        var replacementMember = await AddDesignMemberAsync(designId, _otherUserId, "Architect");
        var root = await _service.AddAssignmentAsync(
            _projectId, DesignAssignment("DES-ROOT-REASSIGN", member.Id, designId), _callerId);
        var childRequest = DesignAssignment("DES-CHILD-REASSIGN", member.Id, designId);
        childRequest.ParentAssignmentId = root.Id;
        var child = await _service.AddAssignmentAsync(_projectId, childRequest, _callerId);
        // The in-memory provider does not generate rowversion values; seed one so the
        // transfer path can validate the concurrency token like SQL Server does.
        var childEntity = await _db.OperationalProjectAssignments.SingleAsync(item => item.Id == child.Id);
        childEntity.RowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        await _db.SaveChangesAsync();

        var reassign = DesignAssignment("DES-CHILD-REASSIGN", replacementMember.Id, designId);
        reassign.RowVersion = Convert.ToBase64String(childEntity.RowVersion);
        var replacement = await _service.UpdateAssignmentAsync(
            _projectId, child.Id, reassign, _callerId);

        Assert.NotNull(replacement);
        Assert.Equal(child.Id, replacement!.PreviousAssignmentId);
        Assert.Equal(root.Id, replacement.ParentAssignmentId);
    }

    [Fact]
    public async Task UpdateAssignmentAsync_ReassignRoot_RepointsSubtasksToReplacement()
    {
        var designId = await AddDesignProjectAsync("DP-SUBTASK-REASSIGN-ROOT");
        var member = await AddDesignMemberAsync(designId, _memberUserId, "Architect");
        var replacementMember = await AddDesignMemberAsync(designId, _otherUserId, "Architect");
        var root = await _service.AddAssignmentAsync(
            _projectId, DesignAssignment("DES-ROOT-MOVED", member.Id, designId), _callerId);
        var childRequest = DesignAssignment("DES-CHILD-MOVED", member.Id, designId);
        childRequest.ParentAssignmentId = root.Id;
        var child = await _service.AddAssignmentAsync(_projectId, childRequest, _callerId);
        var rootEntity = await _db.OperationalProjectAssignments.SingleAsync(item => item.Id == root.Id);
        rootEntity.RowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        await _db.SaveChangesAsync();

        var reassign = DesignAssignment("DES-ROOT-MOVED", replacementMember.Id, designId);
        reassign.RowVersion = Convert.ToBase64String(rootEntity.RowVersion);
        var replacement = await _service.UpdateAssignmentAsync(
            _projectId, root.Id, reassign, _callerId);

        var persistedChild = await _db.OperationalProjectAssignments.AsNoTracking()
            .SingleAsync(item => item.Id == child.Id);
        Assert.Equal(replacement!.Id, persistedChild.ParentAssignmentId);
    }

    [Fact]
    public async Task DesignLeads_KeepPrimaryUntilRetired_ThenPromoteNextActiveLead()
    {
        var designId = await AddDesignProjectAsync("DP-MULTI-LEAD");
        var primaryRequest = Member(_memberUserId, "Chủ trì kiến trúc",
            Role("DesignLead", "Module", "Design"));
        primaryRequest.DesignProjectId = designId;
        var primary = await _service.AddMemberAsync(_projectId, primaryRequest, _callerId);
        Assert.Equal(_memberUserId, await DesignLeadUserIdAsync(designId));

        var additionalRequest = Member(_otherUserId, "Chủ trì cơ điện",
            Role("DesignLead", "Module", "Design"));
        additionalRequest.DesignProjectId = designId;
        await _service.AddMemberAsync(_projectId, additionalRequest, _callerId);
        Assert.Equal(_memberUserId, await DesignLeadUserIdAsync(designId));

        var retirePrimary = Member(_memberUserId, "Chủ trì kiến trúc",
            Role("DesignLead", "Module", "Design"));
        retirePrimary.DesignProjectId = designId;
        retirePrimary.RowVersion = primary.RowVersion;
        retirePrimary.EndedAt = DateTime.UtcNow;
        await _service.UpdateMemberAsync(_projectId, primary.Id, retirePrimary, _callerId);

        Assert.Equal(_otherUserId, await DesignLeadUserIdAsync(designId));
    }

    [Fact]
    public async Task GetAsync_DesignMemberWithoutExplicitRow_FallsBackToRoleDefaults()
    {
        var designId = await AddDesignProjectAsync("DP-DEFAULT-MATRIX");
        var added = await AddDesignMemberAsync(designId, _memberUserId, "Kiến trúc sư");

        var row = await _db.DesignProjectMemberPermissions.SingleAsync(item => item.MemberId == added.Id);
        _db.DesignProjectMemberPermissions.Remove(row);
        await _db.SaveChangesAsync();
        _access.Setup(value => value.CanViewDesignProjectAsync(
                _callerId, designId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var team = await _service.GetAsync(_projectId, _callerId, designProjectId: designId);
        var member = Assert.Single(team!.Members, item => item.Id == added.Id);
        Assert.NotNull(member.DesignPermissions);
        Assert.True(member.DesignPermissions!.CanView);
        Assert.True(member.DesignPermissions.CanCreate);
        Assert.True(member.DesignPermissions.CanUpdate);
        Assert.False(member.DesignPermissions.CanDelete);
    }

    [Theory]
    [InlineData("SiteEngineer", true, true, false)]
    [InlineData("QuantitySurveyor", true, true, false)]
    [InlineData("Observer", false, false, false)]
    public async Task AddMemberAsync_DesignDossierMember_GetsDefaultRightsByRole(
        string roleCode, bool canCreate, bool canUpdate, bool canDelete)
    {
        var designId = await AddDesignProjectAsync($"DP-DEFAULT-{roleCode}");
        var request = Member(_memberUserId, "Thành viên", Role(roleCode));
        request.DesignProjectId = designId;

        var added = await _service.AddMemberAsync(_projectId, request, _callerId);

        Assert.True(added.DesignPermissions!.CanView);
        Assert.Equal(canCreate, added.DesignPermissions.CanCreate);
        Assert.Equal(canUpdate, added.DesignPermissions.CanUpdate);
        Assert.Equal(canDelete, added.DesignPermissions.CanDelete);
    }

    [Fact]
    public async Task UpdateMemberPermissionsAsync_DesignOwner_IsRejected()
    {
        var designId = await AddDesignProjectAsync("DP-OWNER-LOCK");
        var added = await AddDesignMemberAsync(designId, _memberUserId, "Kiến trúc sư");
        var designProject = await _db.DesignProjects.SingleAsync(item => item.Id == designId);
        designProject.DesignLeadUserId = _memberUserId;
        await _db.SaveChangesAsync();
        _access.Setup(value => value.CanManageDesignProjectTeamAsync(
                _callerId, designId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await Assert.ThrowsAsync<ProjectTeamOperationException>(() =>
            _service.UpdateMemberPermissionsAsync(
                _projectId,
                added.Id,
                new UpdateDesignProjectMemberPermissionsRequest { CanView = true },
                _callerId));
    }

    private async Task<int> AddDesignProjectAsync(string code)
    {
        var operational = await _db.OperationalProjects.FindAsync(_projectId);
        var design = new DesignProject
        {
            OperationalProjectId = _projectId,
            CustomerId = operational!.CustomerId,
            ProjectCode = code,
            Name = $"Design project {code}",
        };
        _db.DesignProjects.Add(design);
        await _db.SaveChangesAsync();
        return design.Id;
    }

    private async Task<NihomeBackend.Models.DTOs.Responses.OperationalProjectMemberResponse>
        AddDesignMemberAsync(int designProjectId, int userId, string position)
    {
        var request = Member(userId, position, Role("Architect", "Module", "Design"));
        request.DesignProjectId = designProjectId;
        return await _service.AddMemberAsync(_projectId, request, _callerId);
    }

    private async Task<int?> DesignLeadUserIdAsync(int designProjectId) =>
        await _db.DesignProjects.AsNoTracking()
            .Where(item => item.Id == designProjectId)
            .Select(item => item.DesignLeadUserId)
            .SingleAsync();

    private static UpsertOperationalProjectAssignmentRequest DesignAssignment(
        string workKey,
        int assigneeMemberId,
        int designProjectId)
    {
        var request = Assignment(workKey, assigneeMemberId);
        request.DesignProjectId = designProjectId;
        return request;
    }

    private async Task<NihomeBackend.Models.DTOs.Responses.OperationalProjectMemberResponse> AddMemberAsync(
        int userId,
        string position,
        ProjectMemberRoleRequest role,
        ProjectMemberRoleRequest? secondRole = null,
        int? reportsToMemberId = null,
        DateTime? endedAt = null,
        int? projectId = null)
    {
        var roles = secondRole is null ? new List<ProjectMemberRoleRequest> { role } : [role, secondRole];
        var request = Member(userId, position, roles.ToArray());
        request.ReportsToMemberId = reportsToMemberId;
        request.EndedAt = endedAt;
        return await _service.AddMemberAsync(projectId ?? _projectId, request, _callerId);
    }

    private static UpsertOperationalProjectMemberRequest Member(
        int userId,
        string position,
        params ProjectMemberRoleRequest[] roles) => new()
        {
            UserId = userId,
            Position = position,
            StartedAt = DateTime.UtcNow.AddDays(-1),
            Roles = roles.ToList(),
        };

    private static ProjectMemberRoleRequest Role(
        string roleCode,
        string scope = "Project",
        string? scopeValue = null) => new()
        {
            RoleCode = roleCode,
            Scope = scope,
            ScopeValue = scopeValue,
        };

    private static UpsertOperationalProjectAssignmentRequest Assignment(
        string workKey,
        int assigneeMemberId,
        int? managerMemberId = null,
        string? parallelGroup = null) => new()
        {
            WorkKey = workKey,
            Title = $"Assignment {workKey}",
            Module = "Design",
            Discipline = "Architecture",
            ParallelGroup = parallelGroup,
            AssigneeMemberId = assigneeMemberId,
            ManagerMemberId = managerMemberId,
            Status = "Planned",
        };

    private ApplicationUser AddUser(string phone, string name, bool isActive = true)
    {
        var user = new ApplicationUser
        {
            PhoneNumber = phone,
            FullName = name,
            Email = $"{phone}@nihome.test",
            PasswordHash = "test",
            IsActive = isActive,
        };
        _db.Users.Add(user);
        _db.SaveChanges();
        return user;
    }

    private OperationalProject AddProject(int customerId, string code, int projectManagerUserId)
    {
        var project = new OperationalProject
        {
            Code = code,
            Name = code,
            CustomerId = customerId,
            ProjectManagerUserId = projectManagerUserId,
            CreatedByUserId = _callerId == 0 ? null : _callerId,
        };
        _db.OperationalProjects.Add(project);
        _db.SaveChanges();
        return project;
    }

    public void Dispose() => _db.Dispose();
}
