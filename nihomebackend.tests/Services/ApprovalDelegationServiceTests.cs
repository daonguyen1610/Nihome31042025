using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class ApprovalDelegationServiceTests
{
    [Fact]
    public async Task HrDecision_RollsBackWhenRevocationWinsAfterTheDelegationLookup()
    {
        await using var db = DbContextFactory.CreateRelational();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(db.Database.GetDbConnection()).Options;
        var role = new Role { Code = "HR", Name = "HCNS", IsActive = true };
        db.RolePermissions.Add(new RolePermission
        {
            Role = role,
            Permission = new Permission { Module = "hr.requests", Action = "view", IsActive = true },
        });
        ApplicationUser Colleague(string phone) => new()
        {
            PhoneNumber = phone,
            Email = $"{phone}@nicon.vn",
            RoleEntity = role,
            IsActive = true,
        };
        var requester = Colleague("0911111131");
        var approver = Colleague("0911111132");
        var delegateUser = Colleague("0911111133");
        db.Users.AddRange(requester, approver, delegateUser);
        await db.SaveChangesAsync();

        var today = await DisplaySettings.TodayAsync(db, CancellationToken.None);
        var delegation = new ApprovalDelegation
        {
            DelegatorUserId = approver.Id,
            DelegateUserId = delegateUser.Id,
            CreatedByUserId = approver.Id,
            StartDate = today,
            EndDate = today,
            Sources = PendingApprovalSources.HrRequest,
            Reason = "Nghỉ phép",
        };
        var request = new HrRequest
        {
            Code = "NS-2026-0001",
            Type = HrRequestType.Recruitment,
            Status = HrRequestStatus.Pending,
            RequesterUserId = requester.Id,
            CurrentApproverUserId = approver.Id,
            StepsJson = QuoteApprovalChain.Write([new QuoteApprovalStep(1, "HCNS duyệt",
                new ApproverRule(["HR"], []).Key, 24, approver.Id, "HCNS", DateTime.UtcNow, null)]),
        };
        db.AddRange(delegation, request);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var permissions = new PermissionService(db);
        var pending = new PendingApprovalService(db, permissions, null!, null!, null!);
        var hr = new HrRequestService(db, permissions, new NoOpNotificationService(), new MyWorkService(db, permissions), new ProjectAccessService(db, permissions), pending,
            null!, new NoOpAuditLogger(), NullLogger<HrRequestService>.Instance);
        var service = new ApprovalDelegationService(db, pending, permissions, null!, new NoOpAuditLogger(),
            NullLogger<ApprovalDelegationService>.Instance, null!, hr, new ProjectAccessService(db, permissions));

        await Assert.ThrowsAsync<CrmConcurrencyException>(() => service.DecideAsync(delegateUser.Id,
            PendingApprovalSources.HrRequest, request.Id, ApprovalDelegationActions.Approve, async actor =>
            {
                Assert.Equal(approver.Id, actor);
                await using var revoker = new SqliteAppDbContext(options);
                var revoked = await revoker.ApprovalDelegations.SingleAsync(x => x.Id == delegation.Id);
                revoked.RevokedAt = DateTime.UtcNow;
                await revoker.SaveChangesAsync();
                return await hr.DecideAsync(request.Id, new HrDecisionRequest
                {
                    Action = HrDecisionAction.Approve,
                    RowVersion = CrmConcurrency.Encode(request.RowVersion),
                }, actor, delegateUser.Id);
            }));

        db.ChangeTracker.Clear();
        Assert.NotNull(await db.ApprovalDelegations.Select(x => x.RevokedAt).SingleAsync());
        Assert.Equal(HrRequestStatus.Pending, await db.HrRequests.Select(x => x.Status).SingleAsync());
        Assert.Empty(await db.HrRequestEvents.ToListAsync());
        Assert.Empty(await db.ApprovalDelegationUses.ToListAsync());
    }

    [Fact]
    public async Task QsDecision_RollsBackWhenRevocationWinsAfterTheDelegationLookup()
    {
        await using var db = DbContextFactory.CreateRelational();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(db.Database.GetDbConnection()).Options;
        var role = new Role { Code = "QS_REVIEWER", Name = "QS reviewer", IsActive = true };
        db.RolePermissions.AddRange(new[] { "view", "cm-review" }.Select(action => new RolePermission
        {
            Role = role,
            Permission = new Permission { Module = "construction.qs", Action = action, IsActive = true },
        }));
        ApplicationUser Colleague(string phone) => new()
        {
            PhoneNumber = phone,
            Email = $"{phone}@nicon.vn",
            RoleEntity = role,
            IsActive = true,
        };
        var author = Colleague("0911111131");
        var approver = Colleague("0911111132");
        var delegateUser = Colleague("0911111133");
        db.Users.AddRange(author, approver, delegateUser);
        await db.SaveChangesAsync();
        var project = new OperationalProject { Code = "PJ-QS", Name = "QS project", CreatedByUserId = approver.Id };
        db.Add(project);
        await db.SaveChangesAsync();

        var today = await DisplaySettings.TodayAsync(db, CancellationToken.None);
        var delegation = new ApprovalDelegation
        {
            DelegatorUserId = approver.Id,
            DelegateUserId = delegateUser.Id,
            CreatedByUserId = approver.Id,
            StartDate = today,
            EndDate = today,
            Sources = PendingApprovalSources.QsBatch,
            Reason = "Nghỉ phép",
        };
        var batch = new ConstructionQsBatch
        {
            OperationalProjectId = project.Id,
            ContractId = 1,
            Code = "QS-0001",
            Status = ConstructionReviewStatus.PendingCmReview,
            CreatedByUserId = author.Id,
            LastEditedByUserId = author.Id,
            ApprovalStepsJson = QuoteApprovalChain.Write([
                new(1, "CM check", new ApproverRule([role.Code], []).Key, 24, approver.Id, "CM", DateTime.UtcNow, null),
                new(2, "PM approval", DefaultApproverRules.ProjectManager.Key, 48, author.Id, "PM", null, null),
            ]),
        };
        db.AddRange(delegation, batch);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var permissions = new PermissionService(db);
        var pending = new PendingApprovalService(db, permissions, null!, null!, null!);
        var operations = new ConstructionOperationsService(db, null!, permissions, ProjectDocumentsFake.Readable());
        var service = new ApprovalDelegationService(db, pending, permissions, null!, new NoOpAuditLogger(),
            NullLogger<ApprovalDelegationService>.Instance, null!, null!, new ProjectAccessService(db, permissions));

        await Assert.ThrowsAsync<CrmConcurrencyException>(() => service.DecideAsync(delegateUser.Id,
            PendingApprovalSources.QsBatch, batch.Id, ApprovalDelegationActions.Return, async actor =>
            {
                Assert.Equal(approver.Id, actor);
                await using var revoker = new SqliteAppDbContext(options);
                var revoked = await revoker.ApprovalDelegations.SingleAsync(x => x.Id == delegation.Id);
                revoked.RevokedAt = DateTime.UtcNow;
                await revoker.SaveChangesAsync();
                return await operations.DecideQsAsync(project.Id, batch.Id, new CmDecisionRequest
                {
                    Approved = false,
                    Reason = "Check quantities",
                    RowVersion = CrmConcurrency.Encode(batch.RowVersion),
                }, actor, CancellationToken.None, callerUserId: delegateUser.Id);
            }));

        db.ChangeTracker.Clear();
        var stored = await db.ConstructionQsBatches.SingleAsync();
        Assert.Equal(ConstructionReviewStatus.PendingCmReview, stored.Status);
        Assert.Null(stored.ApprovalHistoryJson);
        Assert.NotNull(await db.ApprovalDelegations.Select(x => x.RevokedAt).SingleAsync());
        Assert.Empty(await db.ApprovalDelegationUses.ToListAsync());
    }

    [Fact]
    public async Task CmScheduleDecision_RollsBackWhenRevocationWinsAfterTheDelegationLookup()
    {
        await using var db = DbContextFactory.CreateRelational();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(db.Database.GetDbConnection()).Options;
        var role = new Role { Code = "PM_REVIEWER", Name = "PM reviewer", IsActive = true };
        db.RolePermissions.Add(new RolePermission
        {
            Role = role,
            Permission = new Permission { Module = "construction.cm-preparation", Action = "view", IsActive = true },
        });
        ApplicationUser Colleague(string phone) => new()
        {
            PhoneNumber = phone,
            Email = $"{phone}@nicon.vn",
            RoleEntity = role,
            IsActive = true,
        };
        var author = Colleague("0911111141");
        var approver = Colleague("0911111142");
        var delegateUser = Colleague("0911111143");
        db.Users.AddRange(author, approver, delegateUser);
        await db.SaveChangesAsync();
        var project = new OperationalProject
        {
            Code = "PJ-CM",
            Name = "CM project",
            CreatedByUserId = approver.Id,
            ProjectManagerUserId = approver.Id,
        };
        db.Add(project);
        await db.SaveChangesAsync();

        var today = await DisplaySettings.TodayAsync(db, CancellationToken.None);
        var delegation = new ApprovalDelegation
        {
            DelegatorUserId = approver.Id,
            DelegateUserId = delegateUser.Id,
            CreatedByUserId = approver.Id,
            StartDate = today,
            EndDate = today,
            Sources = PendingApprovalSources.CmSchedule,
            Reason = "Nghỉ phép",
        };
        var baseline = new CmScheduleBaseline
        {
            OperationalProjectId = project.Id,
            Version = 1,
            Status = "PendingApproval",
            ApproverUserId = approver.Id,
            CreatedByUserId = author.Id,
            SubmittedByUserId = author.Id,
        };
        db.AddRange(delegation, baseline);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var permissions = new PermissionService(db);
        var pending = new PendingApprovalService(db, permissions, null!, null!, null!);
        var service = new ApprovalDelegationService(db, pending, permissions, null!, new NoOpAuditLogger(),
            NullLogger<ApprovalDelegationService>.Instance, null!, null!, new ProjectAccessService(db, permissions));

        await Assert.ThrowsAsync<CrmConcurrencyException>(() => service.DecideAsync(delegateUser.Id,
            PendingApprovalSources.CmSchedule, baseline.Id, ApprovalDelegationActions.Reject, async actor =>
            {
                Assert.Equal(approver.Id, actor);
                await using var revoker = new SqliteAppDbContext(options);
                var revoked = await revoker.ApprovalDelegations.SingleAsync(x => x.Id == delegation.Id);
                revoked.RevokedAt = DateTime.UtcNow;
                await revoker.SaveChangesAsync();
                var row = await db.CmScheduleBaselines.SingleAsync();
                row.Status = "Rejected";
                await CrmConcurrency.SaveChangesAsync(db, CancellationToken.None);
                return row;
            }));

        db.ChangeTracker.Clear();
        Assert.Equal("PendingApproval", await db.CmScheduleBaselines.Select(x => x.Status).SingleAsync());
        Assert.NotNull(await db.ApprovalDelegations.Select(x => x.RevokedAt).SingleAsync());
        Assert.Empty(await db.ApprovalDelegationUses.ToListAsync());
    }

    [Fact]
    public async Task Candidates_AreNobody_WhenTheDelegatorHoldsNoApprovalRight()
    {
        using var db = DbContextFactory.Create();
        var viewer = new Role { Code = "VIEWER", Name = "Chỉ xem" };
        var delegator = new ApplicationUser
        {
            FullName = "Nguoi nghi",
            Email = "nghi@nicon.vn",
            PhoneNumber = "0911111101",
            RoleEntity = viewer,
            IsActive = true,
        };
        var colleague = new ApplicationUser
        {
            FullName = "Dong nghiep",
            Email = "dn@nicon.vn",
            PhoneNumber = "0911111102",
            RoleEntity = viewer,
            IsActive = true,
        };
        db.Users.AddRange(delegator, colleague);
        await db.SaveChangesAsync();
        var service = new ApprovalDelegationService(db, null!, new PermissionService(db), null!, null!,
            NullLogger<ApprovalDelegationService>.Instance, null!, null!, null!);

        var candidates = await service.CandidatesAsync(delegator.Id, null, CancellationToken.None);

        Assert.Empty(candidates);
    }
}
