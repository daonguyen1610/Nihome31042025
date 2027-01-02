using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

public class RbacSeederTests : IDisposable
{
    private readonly AppDbContext _db;

    public RbacSeederTests()
    {
        _db = DbContextFactory.Create();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public void HrGrants_AreSeededAfterAnInterruptedStartup_AndStayRevokedAfterAnAdminEdit()
    {
        using var db = DbContextFactory.CreateRelational(new InterruptAfterCatalog());
        Assert.Throws<InvalidOperationException>(() => RbacSeeder.Seed(db));
        db.ChangeTracker.Clear();
        Assert.Empty(db.Permissions.Where(x => x.Module == "hr.requests").ToList());

        RbacSeeder.Seed(db);
        var grant = db.RolePermissions.Single(x => x.Role.Code == "SALE" &&
            x.Permission.Module == "hr.requests" && x.Permission.Action == "create");
        db.RolePermissions.Remove(grant);
        db.SaveChanges();

        RbacSeeder.Seed(db);
        Assert.Empty(db.RolePermissions.Where(x => x.Role.Code == "SALE" &&
            x.Permission.Module == "hr.requests" && x.Permission.Action == "create").ToList());
        Assert.Single(db.RolePermissions.Where(x => x.Role.Code == "SALE" &&
            x.Permission.Module == "hr.requests" && x.Permission.Action == "view").ToList());
    }

    [Fact]
    public void ApprovedLeaveCorrection_DefaultsToHrOnceOnUpgrade()
    {
        RbacSeeder.Seed(_db);
        RolePermission[] BusinessGrants(int permissionId) => _db.RolePermissions
            .Where(x => x.PermissionId == permissionId && !x.Role.IsSystem).Include(x => x.Role).ToArray();
        var original = _db.Permissions.Single(p => p.Module == "hr.leave" && p.Action == "manage-approved");
        Assert.Equal("HR", Assert.Single(BusinessGrants(original.Id)).Role.Code);
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(x => x.PermissionId == original.Id));
        _db.RoleGroupPermissions.RemoveRange(_db.RoleGroupPermissions.Where(x => x.PermissionId == original.Id));
        _db.Permissions.Remove(original);
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        var upgraded = _db.Permissions.Single(p => p.Module == "hr.leave" && p.Action == "manage-approved");
        var hrGrant = Assert.Single(BusinessGrants(upgraded.Id));
        Assert.Equal("HR", hrGrant.Role.Code);
        _db.RolePermissions.Remove(hrGrant);
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        Assert.Empty(BusinessGrants(upgraded.Id));
    }

    private sealed class InterruptAfterCatalog : SaveChangesInterceptor
    {
        private bool interrupted;

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            if (!interrupted && eventData.Context!.ChangeTracker.Entries<Permission>()
                    .Any(x => x.Entity.Module == "hr.requests" && x.State == EntityState.Unchanged))
            {
                interrupted = true;
                throw new InvalidOperationException("Interrupted after saving the permission catalog.");
            }

            return result;
        }
    }

    [Fact]
    public void TwoFactor_ReseedRestoresSystemGrantsAndPreservesBoardRevocation()
    {
        RbacSeeder.Seed(_db);
        var permission = _db.Permissions.Single(p => p.Module == TwoFactorPermissions.Module && p.Action == "required");
        IQueryable<RolePermission> Grants() => _db.RolePermissions.Where(rp => rp.PermissionId == permission.Id);

        Assert.Equal(new[] { "ADMIN", "BGD", "SUPER_ADMIN" }, Grants().Select(rp => rp.Role.Code).OrderBy(code => code).ToArray());
        _db.RolePermissions.RemoveRange(Grants());
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        Assert.Equal(new[] { "ADMIN", "SUPER_ADMIN" }, Grants().Select(rp => rp.Role.Code).OrderBy(code => code).ToArray());
    }

    [Fact]
    public void Upgrade_CopiesSiteArchiveRightsToCustomRoles_AndRetiresHseDelete()
    {
        RbacSeeder.Seed(_db);
        // Put the database back to how it was before the six site record types could be archived.
        var added = _db.Permissions.Where(item => (item.Module == "construction.punch" || item.Module == "construction.qs") &&
            (item.Action == "archive" || item.Action == "restore")).ToList();
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(item => added.Contains(item.Permission)));
        _db.Permissions.RemoveRange(added);
        var custom = new Role { Code = "SITE_CLERK", Name = "Site clerk", IsActive = true };
        _db.AddRange(custom,
            new Permission { Module = "construction.hse", Action = "delete" },
            new RolePermission { Role = custom, Permission = _db.Permissions.Single(x => x.Module == "construction.punch" && x.Action == "manage") },
            new RolePermission { Role = custom, Permission = _db.Permissions.Single(x => x.Module == "construction.qs" && x.Action == "create") });
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        var granted = _db.RolePermissions.Where(item => item.RoleId == custom.Id)
            .Select(item => item.Permission.Module + ":" + item.Permission.Action).ToList();
        foreach (var expected in new[] { "construction.punch:archive", "construction.punch:restore",
            "construction.qs:archive", "construction.qs:restore" })
            Assert.Contains(expected, granted);
        Assert.DoesNotContain(granted, item => item.EndsWith(":purge"));
        Assert.DoesNotContain(_db.Permissions, item => item.Module == "construction.hse" && item.Action == "delete");
    }

    [Fact]
    public void SalesArchive_GoesToWhoeverManages_AndPurgeOnlyToSystemRoles()
    {
        RbacSeeder.Seed(_db);

        foreach (var module in new[] { "crm.leads", "crm.opportunities", "crm.quotes" })
        {
            string[] Holders(string action) => _db.RolePermissions
                .Where(item => item.Permission.Module == module && item.Permission.Action == action)
                .Select(item => item.Role.Code).Distinct().OrderBy(code => code).ToArray();

            Assert.Contains("SALE", Holders("archive"));
            Assert.Equal(Holders("manage"), Holders("archive"));
            Assert.Equal(Holders("manage"), Holders("restore"));
            Assert.Equal(new[] { "ADMIN", "SUPER_ADMIN" }, Holders("purge"));
        }
    }

    [Fact]
    public void PermanentDesignDeletion_ExcludesOrdinaryDefaultsAndCorrectsExistingLeadGrant()
    {
        RbacSeeder.Seed(_db);
        var permission = _db.Permissions.Single(item => item.Module == "design.records" && item.Action == "hard-delete");
        // The head of Thiết kế is DEPT_HEAD with the DESIGN department (N-05).
        var lead = _db.Roles.Single(item => item.Code == "DEPT_HEAD");
        var design = _db.RoleGroups.Single(item => item.Code == "DESIGN").Id;
        Assert.DoesNotContain(_db.RolePermissions, item => item.PermissionId == permission.Id &&
            item.Role.Code == "DEPT_HEAD");
        // ADMIN holds it too (owner decision 2026-12-20), so ADMIN can delete a project that has design records.
        foreach (var code in new[] { "BGD", "SUPER_ADMIN", "ADMIN" })
            Assert.Contains(_db.RolePermissions, item => item.PermissionId == permission.Id && item.Role.Code == code);

        var custom = new Role { Code = "NICON_DIRECTOR", Name = "NICON director", IsActive = true };
        _db.Add(custom);
        _db.RolePermissions.AddRange(
            new RolePermission { RoleId = lead.Id, PermissionId = permission.Id, RoleGroupId = design },
            new RolePermission { Role = custom, PermissionId = permission.Id });
        _db.SaveChanges();
        RbacSeeder.Seed(_db);
        RbacSeeder.Seed(_db);

        Assert.DoesNotContain(_db.RolePermissions, item => item.RoleId == lead.Id && item.PermissionId == permission.Id);
        Assert.Contains(_db.RolePermissions, item => item.RoleId == custom.Id && item.PermissionId == permission.Id);
        Assert.Contains(_db.RolePermissions, item => item.RoleId == lead.Id && item.RoleGroupId == design &&
            item.Permission.Module == "design.projects" && item.Permission.Action == "manage");
    }

    /// <summary>
    /// F-11 is a one-time data migration (KpiManageRevoke). A restart re-runs the seeder, which must
    /// keep a KPI configuration grant that an administrator gave later, even when the audit log that
    /// recorded the revoke has been deleted by retention.
    /// </summary>
    [Fact]
    public void Restart_KeepsAKpiConfigurationGrantGivenByAnAdministrator()
    {
        RbacSeeder.Seed(_db);
        var manage = _db.Permissions.Single(item => item.Module == "analytics.kpi" && item.Action == "manage");
        var accountant = _db.Roles.Single(item => item.Code == "ACCOUNTANT").Id;
        var head = _db.Roles.Single(item => item.Code == "DEPT_HEAD").Id;
        var crm = _db.RoleGroups.Single(item => item.Code == "CRM").Id;
        _db.RolePermissions.AddRange(
            new RolePermission { RoleId = accountant, PermissionId = manage.Id },
            new RolePermission { RoleId = head, PermissionId = manage.Id, RoleGroupId = crm });
        _db.AuditLogs.RemoveRange(_db.AuditLogs);
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        Assert.Contains(_db.RolePermissions, item => item.RoleId == accountant && item.PermissionId == manage.Id);
        Assert.Contains(_db.RolePermissions, item => item.RoleId == head && item.RoleGroupId == crm && item.PermissionId == manage.Id);
    }

    [Theory]
    [InlineData("people.directory", "view")]
    [InlineData("content.entity-translations", "manage")]
    [InlineData("hr.requests", "create")]
    public void NewStaffRight_BackfillsBusinessRolesAndTemplatesOnce_AndKeepsRevocation(string module, string action)
    {
        RbacSeeder.Seed(_db);
        // An existing installation from before the right existed.
        var existing = _db.Permissions.Where(x => x.Module == module).ToList();
        var ids = existing.Select(x => x.Id).ToList();
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(x => ids.Contains(x.PermissionId)));
        _db.RoleGroupPermissions.RemoveRange(_db.RoleGroupPermissions.Where(x => ids.Contains(x.PermissionId)));
        _db.Permissions.RemoveRange(existing);
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        var permission = _db.Permissions.Single(x => x.Module == module && x.Action == action);
        foreach (var role in _db.Roles.Where(x => !x.IsSystem).ToList())
            Assert.Contains(_db.RolePermissions, x => x.RoleId == role.Id && x.PermissionId == permission.Id);
        foreach (var group in _db.RoleGroups.ToList())
            Assert.Contains(_db.RoleGroupPermissions, x => x.RoleGroupId == group.Id && x.PermissionId == permission.Id);
        var user = _db.Roles.Single(x => x.Code == SystemRoleCodes.User);
        Assert.DoesNotContain(_db.RolePermissions, x => x.RoleId == user.Id && x.PermissionId == permission.Id);
        // Every department head, not only the one whose set already matched.
        var head = _db.Roles.Single(x => x.Code == "DEPT_HEAD");
        foreach (var group in _db.RoleGroups.ToList())
            Assert.Contains(_db.RolePermissions, x =>
                x.RoleId == head.Id && x.PermissionId == permission.Id && x.RoleGroupId == group.Id);

        var warehouse = _db.Roles.Single(x => x.Code == "WAREHOUSE");
        _db.RolePermissions.Remove(_db.RolePermissions.Single(x => x.RoleId == warehouse.Id && x.PermissionId == permission.Id));
        _db.SaveChanges();
        RbacSeeder.Seed(_db);
        Assert.DoesNotContain(_db.RolePermissions, x => x.RoleId == warehouse.Id && x.PermissionId == permission.Id);
    }

    [Fact]
    public void HrGetsMyWorkOnce_AndKeepsItsRevocation()
    {
        RbacSeeder.Seed(_db);
        var hr = _db.Roles.Single(x => x.Code == "HR");
        var myWork = _db.Permissions.Single(x => x.Module == "work.packages" && x.Action == "view");
        var grant = _db.RolePermissions.Single(x => x.RoleId == hr.Id && x.PermissionId == myWork.Id);

        _db.RolePermissions.Remove(grant);
        _db.SaveChanges();
        RbacSeeder.Seed(_db);

        Assert.DoesNotContain(_db.RolePermissions, x => x.RoleId == hr.Id && x.PermissionId == myWork.Id);
    }

    [Fact]
    public void NewLegalTemplatePermissionsBackfillExistingRolesOnceAndPreserveRevocation()
    {
        RbacSeeder.Seed(_db);
        var permissionIds = _db.Permissions.Where(x => x.Module == "permit.templates").Select(x => x.Id).ToList();
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(x => permissionIds.Contains(x.PermissionId)));
        _db.RoleGroupPermissions.RemoveRange(_db.RoleGroupPermissions.Where(x => permissionIds.Contains(x.PermissionId)));
        _db.Permissions.RemoveRange(_db.Permissions.Where(x => permissionIds.Contains(x.Id)));
        _db.SaveChanges();
        RbacSeeder.Seed(_db);
        var pm = _db.Roles.Single(x => x.Code == "PM");
        var legal = _db.Roles.Single(x => x.Code == "LEGAL_OFFICER");
        var publish = _db.Permissions.Single(x => x.Module == "permit.templates" && x.Action == "publish");
        var manage = _db.Permissions.Single(x => x.Module == "permit.templates" && x.Action == "manage");
        Assert.Contains(_db.RolePermissions, x => x.RoleId == pm.Id && x.PermissionId == publish.Id);
        Assert.Contains(_db.RolePermissions, x => x.RoleId == legal.Id && x.PermissionId == manage.Id);
        Assert.DoesNotContain(_db.RolePermissions, x => x.RoleId == legal.Id && x.PermissionId == publish.Id);
        _db.RolePermissions.Remove(_db.RolePermissions.Single(x => x.RoleId == pm.Id && x.PermissionId == publish.Id));
        _db.SaveChanges();
        RbacSeeder.Seed(_db);
        Assert.DoesNotContain(_db.RolePermissions, x => x.RoleId == pm.Id && x.PermissionId == publish.Id);
    }

    [Theory]
    [InlineData("construction.acceptance")]
    [InlineData("construction.asbuilt")]
    [InlineData("construction.handover")]
    [InlineData("construction.tasks")]
    [InlineData("construction.punch")]
    [InlineData("construction.hse")]
    [InlineData("crm.customers")]
    public void Seed_GrantsArchiveWithManage_AndPurgeOnlyToAdministrators(string module)
    {
        RbacSeeder.Seed(_db);

        List<string> RolesWith(string action) => _db.RolePermissions
            .Where(x => x.Permission.Module == module && x.Permission.Action == action)
            .Select(x => x.Role.Code).OrderBy(x => x).ToList();

        Assert.Equal(["ADMIN", "SUPER_ADMIN"], RolesWith("purge"));
        Assert.Equal(RolesWith("manage"), RolesWith("archive"));
        Assert.Equal(RolesWith("manage"), RolesWith("restore"));
    }

    // These modules have no manage action: whoever writes or reviews the record may archive it (005-construction FR-077).
    [Theory]
    [InlineData("construction.qa-qc")]
    [InlineData("construction.resource-request")]
    [InlineData("construction.qs")]
    public void Seed_GrantsArchiveToAuthorsAndReviewers_AndPurgeOnlyToAdministrators(string module)
    {
        RbacSeeder.Seed(_db);

        List<string> RolesWith(params string[] actions) => _db.RolePermissions
            .Where(x => x.Permission.Module == module && actions.Contains(x.Permission.Action))
            .Select(x => x.Role.Code).Distinct().OrderBy(x => x).ToList();

        Assert.Equal(["ADMIN", "SUPER_ADMIN"], RolesWith("purge"));
        Assert.Equal(RolesWith("create", "cm-review"), RolesWith("archive"));
        Assert.Equal(RolesWith("create", "cm-review"), RolesWith("restore"));
    }

    [Fact]
    public void ConstructionHead_ReceivesTaskRightsOnce_AndRevocationsSurviveReseeding()
    {
        RbacSeeder.Seed(_db);
        string[] actions = ["archive", "manage", "restore"];
        var grants = _db.RolePermissions.Where(x => x.Role.Code == "DEPT_HEAD" &&
            x.RoleGroup!.Code == "CONSTRUCTION" && x.Permission.Module == "construction.tasks" &&
            actions.Contains(x.Permission.Action));

        Assert.Equal(actions, grants.Select(x => x.Permission.Action).OrderBy(x => x).ToList());
        _db.RolePermissions.RemoveRange(grants);
        _db.SaveChanges();
        RbacSeeder.Seed(_db);

        Assert.Empty(grants);
    }

    // FR-024a – HSE (#883): the construction head reviews, the PM no longer does, and a revocation stays.
    [Fact]
    public void HseReviewGrants_BelongToTheConstructionHead_AndStayRevoked()
    {
        RbacSeeder.Seed(_db);

        List<RolePermission> Grants(string action) => _db.RolePermissions
            .Where(x => x.Permission.Module == "construction.hse" && x.Permission.Action == action).ToList();
        var pm = _db.Roles.Single(x => x.Code == "PM").Id;
        var head = _db.Roles.Single(x => x.Code == "DEPT_HEAD").Id;
        var construction = _db.RoleGroups.Single(x => x.Code == "CONSTRUCTION").Id;

        foreach (var action in new[] { "confirm", "close" })
        {
            Assert.DoesNotContain(Grants(action), x => x.RoleId == pm);
            Assert.Contains(Grants(action), x => x.RoleId == head && x.RoleGroupId == construction);
        }

        _db.RolePermissions.RemoveRange(Grants("confirm").Where(x => x.RoleId == head));
        _db.SaveChanges();
        RbacSeeder.Seed(_db);

        Assert.DoesNotContain(Grants("confirm"), x => x.RoleId == head);
    }

    [Fact]
    public void SitePaymentRequests_GrantBothSiteRolesAndKeepRevocation()
    {
        RbacSeeder.Seed(_db);
        var roleIds = _db.Roles.Where(role => role.Code == "SITE_QS" || role.Code == "SITE_COMMANDER")
            .Select(role => role.Id).ToList();
        var permission = _db.Permissions.Single(item => item.Module == "finance.payments" && item.Action == "request");
        var grants = _db.RolePermissions.Where(item => roleIds.Contains(item.RoleId) && item.PermissionId == permission.Id);
        var defaults = grants.ToList();
        Assert.Equal(2, defaults.Count);
        Assert.All(defaults, grant => Assert.Null(grant.RoleGroupId));

        _db.RolePermissions.RemoveRange(defaults);
        _db.SaveChanges();
        RbacSeeder.Seed(_db);

        Assert.Empty(grants);
    }

    [Fact]
    public void SiteQsWorkPlanView_IsSeededOnceAndStaysRevoked()
    {
        RbacSeeder.Seed(_db);
        var role = _db.Roles.Single(item => item.Code == "SITE_QS");
        var grants = _db.RolePermissions.Include(item => item.Permission).Where(item => item.RoleId == role.Id &&
            item.Permission.Module == "construction.rolling-plans");
        var grant = Assert.Single(grants.ToList());
        Assert.Equal("view", grant.Permission.Action);
        Assert.Null(grant.RoleGroupId);

        _db.RolePermissions.Remove(grant);
        _db.SaveChanges();
        RbacSeeder.Seed(_db);

        Assert.Empty(grants.ToList());
    }

    // FR-024a (#894): withdrawing a stuck QS batch goes to Phòng CM and the PM once, and a revocation stays.
    [Fact]
    public void QsManageGrant_ReachesExistingDatabasesOnce_AndStaysRevoked()
    {
        RbacSeeder.Seed(_db);
        List<RolePermission> Grants() => _db.RolePermissions
            .Where(x => x.Permission.Module == "construction.qs" && x.Permission.Action == "manage").ToList();
        var pm = _db.Roles.Single(x => x.Code == "PM").Id;
        var head = _db.Roles.Single(x => x.Code == "DEPT_HEAD").Id;
        Assert.Contains(Grants(), x => x.RoleId == pm);
        Assert.Contains(Grants(), x => x.RoleId == head);

        _db.RolePermissions.RemoveRange(Grants().Where(x => x.RoleId == pm));
        _db.SaveChanges();
        RbacSeeder.Seed(_db);

        Assert.DoesNotContain(Grants(), x => x.RoleId == pm);
    }

    [Fact]
    public void LinkQuoteProject_GrantsSalesOnUpgradeAndKeepsRevocation()
    {
        RbacSeeder.Seed(_db);
        var sale = _db.Roles.Single(role => role.Code == "SALE");
        var oldPermission = _db.Permissions.Single(p => p.Module == "crm.quotes" && p.Action == "link-project");
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(grant => grant.PermissionId == oldPermission.Id));
        _db.RoleGroupPermissions.RemoveRange(_db.RoleGroupPermissions.Where(grant => grant.PermissionId == oldPermission.Id));
        _db.Permissions.Remove(oldPermission);
        _db.SaveChanges();

        RbacSeeder.Seed(_db);
        var upgradedPermission = _db.Permissions.Single(p => p.Module == "crm.quotes" && p.Action == "link-project");
        var grants = _db.RolePermissions.Where(grant => grant.RoleId == sale.Id && grant.PermissionId == upgradedPermission.Id);
        _db.RolePermissions.Remove(Assert.Single(grants));
        _db.SaveChanges();

        RbacSeeder.Seed(_db);
        Assert.Empty(grants);
    }

    [Fact]
    public void DownstreamContractGrant_SeedsForSupplyAndSupplyHeadOnce()
    {
        RbacSeeder.Seed(_db);
        var permission = _db.Permissions.Single(p => p.Module == "crm.contracts" && p.Action == "manage.downstream");
        var supply = _db.Roles.Single(role => role.Code == "PROCUREMENT");
        var head = _db.Roles.Single(role => role.Code == "DEPT_HEAD");
        var supplyGroup = _db.RoleGroups.Single(group => group.Code == "PROCUREMENT");
        var supplyGrants = _db.RolePermissions.Where(grant => grant.PermissionId == permission.Id &&
            !grant.Role.IsSystem).ToArray();
        Assert.Equal(2, supplyGrants.Length);
        Assert.Contains(supplyGrants, grant => grant.RoleId == supply.Id && grant.RoleGroupId == null);
        Assert.Contains(supplyGrants, grant => grant.RoleId == head.Id && grant.RoleGroupId == supplyGroup.Id);

        _db.RolePermissions.RemoveRange(supplyGrants);
        _db.SaveChanges();
        RbacSeeder.Seed(_db);

        Assert.False(_db.RolePermissions.Any(grant => grant.PermissionId == permission.Id && !grant.Role.IsSystem));
    }

    [Fact]
    public void HseView_ReachesAccountantOnceWhenFineApprovalIsDiscovered()
    {
        RbacSeeder.Seed(_db);
        var accountant = _db.Roles.Single(x => x.Code == "ACCOUNTANT").Id;
        var view = _db.Permissions.Single(x => x.Module == "construction.hse" && x.Action == "view").Id;
        var approve = _db.Permissions.Single(x => x.Module == "construction.hse" && x.Action == "fine.approve");
        var grants = _db.RolePermissions.Where(x => x.RoleId == accountant && x.PermissionId == view);

        _db.RolePermissions.Remove(grants.Single());
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(x => x.PermissionId == approve.Id));
        _db.RoleGroupPermissions.RemoveRange(_db.RoleGroupPermissions.Where(x => x.PermissionId == approve.Id));
        _db.Permissions.Remove(approve);
        _db.SaveChanges();

        RbacSeeder.Seed(_db);
        _db.RolePermissions.Remove(grants.Single());
        _db.SaveChanges();
        RbacSeeder.Seed(_db);
        Assert.Empty(grants);
    }

    [Fact]
    public void PermitExemptionApproval_ReachesExistingDatabasesOnce()
    {
        RbacSeeder.Seed(_db);
        var approve = _db.Permissions.Single(x => x.Module == "permit.exemptions" && x.Action == "approve");
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(x => x.PermissionId == approve.Id));
        _db.RoleGroupPermissions.RemoveRange(_db.RoleGroupPermissions.Where(x => x.PermissionId == approve.Id));
        _db.Permissions.Remove(approve);
        _db.SaveChanges();

        RbacSeeder.Seed(_db);
        var board = _db.Roles.Single(x => x.Code == "BGD");
        var added = _db.Permissions.Single(x => x.Module == "permit.exemptions" && x.Action == "approve");
        var grant = _db.RolePermissions.Single(x => x.RoleId == board.Id && x.PermissionId == added.Id);

        _db.RolePermissions.Remove(grant);
        _db.SaveChanges();
        RbacSeeder.Seed(_db);
        Assert.DoesNotContain(_db.RolePermissions, x => x.RoleId == board.Id && x.PermissionId == added.Id);
    }

    [Fact]
    public void Seed_PopulatesEntireCatalog()
    {
        RbacSeeder.Seed(_db);

        var expected = PermissionCatalog.Resolve(RbacSeedData.Default.BaseCatalog);
        Assert.Equal(expected.Count, _db.Permissions.Count());
        foreach (var entry in expected)
        {
            Assert.Single(_db.Permissions.Where(p => p.Module == entry.Module && p.Action == entry.Action));
        }
    }

    [Fact]
    public void Seed_CreatesSystemAndBusinessRoles()
    {
        RbacSeeder.Seed(_db);

        Assert.Contains(_db.Roles, r => r.Code == SystemRoleCodes.SuperAdmin && r.IsSystem);
        Assert.Contains(_db.Roles, r => r.Code == SystemRoleCodes.Admin && r.IsSystem);
        Assert.Contains(_db.Roles, r => r.Code == SystemRoleCodes.User && r.IsSystem);

        foreach (var br in RbacSeedData.Default.BusinessRoles)
        {
            Assert.Single(_db.Roles.Where(r => r.Code == br.Code && !r.IsSystem));
        }
    }

    [Fact]
    public void Seed_PreservesEditedDepartmentOrder()
    {
        RbacSeeder.Seed(_db);
        var group = _db.RoleGroups.Single(item => item.Code == "DESIGN");
        group.SortOrder = 47;
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        Assert.Equal(47, _db.RoleGroups.Single(item => item.Code == "DESIGN").SortOrder);
    }

    [Fact]
    public void Seed_AssignsBusinessRolesToConfiguredNiconGroups()
    {
        RbacSeeder.Seed(_db);
        var groupByRole = _db.Roles.Include(role => role.RoleGroup)
            .Where(role => !role.IsSystem)
            .ToDictionary(role => role.Code, role => role.RoleGroup == null ? null : role.RoleGroup.Code);

        Assert.Equal("CRM", groupByRole["SALE"]);
        Assert.Equal("CONSTRUCTION", groupByRole["LEGAL_OFFICER"]);
        Assert.Equal("DESIGN", groupByRole["DESIGN_MANAGER"]);
        Assert.Null(groupByRole["DEPT_HEAD"]);
        Assert.Equal("CONSTRUCTION", groupByRole["SITE_QS"]);
        Assert.Equal("CONSTRUCTION", groupByRole["TENDER_QS"]);
        Assert.Equal("PROCUREMENT", groupByRole["WAREHOUSE"]);
        Assert.Equal("PROCUREMENT", groupByRole["PROCUREMENT"]);
        Assert.Equal("FINANCE", groupByRole["ACCOUNTANT"]);
        Assert.Equal("HR", groupByRole["HR"]);
        Assert.Null(groupByRole["BGD"]);
        Assert.All(_db.Roles.Where(role => !role.IsSystem), role => Assert.True(role.InitialGroupSeeded));
    }

    [Fact]
    public void Seed_HrGroupAndRoleDoNotInheritFinancePermissions()
    {
        RbacSeeder.Seed(_db);

        var hrGroup = _db.RoleGroups.Single(group => group.Code == "HR");
        var hrRole = _db.Roles.Single(role => role.Code == "HR");
        var groupCodes = _db.RoleGroupPermissions
            .Where(item => item.RoleGroupId == hrGroup.Id)
            .Select(item => item.Permission.Module + "." + item.Permission.Action)
            .ToList();
        var roleCodes = _db.RolePermissions
            .Where(item => item.RoleId == hrRole.Id)
            .Select(item => item.Permission.Module + "." + item.Permission.Action)
            .ToList();

        Assert.Contains("recruitment.applications.view", groupCodes);
        Assert.Contains("recruitment.applications.manage", roleCodes);
        Assert.DoesNotContain(groupCodes, code => code.StartsWith("finance."));
        Assert.DoesNotContain(roleCodes, code => code.StartsWith("finance."));
    }

    [Fact]
    public void Seed_PreservesAdministratorRoleGroupChangesAfterInitialAssignment()
    {
        RbacSeeder.Seed(_db);
        var sale = _db.Roles.Single(role => role.Code == "SALE");
        sale.RoleGroupId = null;
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        Assert.Null(_db.Roles.Single(role => role.Code == "SALE").RoleGroupId);
        Assert.True(sale.InitialGroupSeeded);
    }

    [Fact]
    public void Seed_RepairsMissingInitialRoleGroupExactlyOnce()
    {
        RbacSeeder.Seed(_db);
        var sale = _db.Roles.Single(role => role.Code == "SALE");
        sale.RoleGroupId = null;
        sale.InitialGroupSeeded = false;
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        Assert.Equal("CRM", _db.RoleGroups.Single(group => group.Id == sale.RoleGroupId).Code);
        Assert.True(sale.InitialGroupSeeded);
    }

    [Fact]
    public void Seed_SuperAdminAlwaysGetsEveryPermission()
    {
        RbacSeeder.Seed(_db);
        var sa = _db.Roles.Single(r => r.Code == SystemRoleCodes.SuperAdmin);

        Assert.Equal(_db.Permissions.Count(), _db.RolePermissions.Count(rp => rp.RoleId == sa.Id));
    }

    [Fact]
    public void Seed_ProjectReportPermissionsMatchApprovedRoleMatrix()
    {
        RbacSeeder.Seed(_db);
        var permissionCodesByRole = _db.Roles.ToDictionary(
            role => role.Code,
            role => _db.RolePermissions.Where(item => item.RoleId == role.Id)
                .Select(item => item.Permission.Module + "." + item.Permission.Action)
                .ToHashSet());

        foreach (var roleCode in new[] { "SUPER_ADMIN", "ADMIN", "BGD", "ACCOUNTANT" })
        {
            Assert.Contains("reports.projects.view", permissionCodesByRole[roleCode]);
            Assert.Contains("reports.projects.export", permissionCodesByRole[roleCode]);
        }
        Assert.Contains("reports.projects.view", permissionCodesByRole["PM"]);
        Assert.DoesNotContain("reports.projects.export", permissionCodesByRole["PM"]);
        foreach (var roleCode in new[] { "SALE", "ARCHITECT", "LEGAL_OFFICER", "SITE_QS", "TENDER_QS", "WAREHOUSE" })
        {
            Assert.DoesNotContain("reports.projects.view", permissionCodesByRole[roleCode]);
            Assert.DoesNotContain("reports.projects.export", permissionCodesByRole[roleCode]);
        }
    }

    [Fact]
    public void Seed_TopsUpNewlyDeclaredBusinessRolePermissions_ButPreservesAdminGrants()
    {
        // Boot 1 — seed the whole default matrix.
        RbacSeeder.Seed(_db);

        var sale = _db.Roles.Single(r => r.Code == "SALE");
        var originalDeclared = _db.RolePermissions
            .Where(rp => rp.RoleId == sale.Id)
            .Select(rp => rp.PermissionId)
            .ToList();
        Assert.NotEmpty(originalDeclared);

        // Simulate an admin GRANT of a permission the SALE defaults don't include.
        // pick any permission the role does not currently have.
        var extra = _db.Permissions
            .First(p => !originalDeclared.Contains(p.Id));
        _db.RolePermissions.Add(new RolePermission
        {
            RoleId = sale.Id,
            PermissionId = extra.Id,
            CreatedAt = DateTime.UtcNow,
        });

        // Simulate the catalog + defaults being extended between boots. The
        // reseed should top up any newly-declared permission that this role's
        // pattern would match, while NEVER removing the admin's manual grant.
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        var afterReseed = _db.RolePermissions.Where(rp => rp.RoleId == sale.Id)
            .Select(rp => rp.PermissionId)
            .ToList();

        // (a) the admin's manual grant survives the reseed.
        Assert.Contains(extra.Id, afterReseed);
        // (b) every originally-declared permission is still present.
        foreach (var id in originalDeclared)
        {
            Assert.Contains(id, afterReseed);
        }
        // (c) the flag stays true — first-seed already happened.
        Assert.True(_db.Roles.Single(r => r.Id == sale.Id).InitialPermissionsSeeded);
    }

    [Fact]
    public void Seed_InitialBusinessRolePermissionsRepairsPartialStateWithoutDuplicates()
    {
        RbacSeeder.Seed(_db);
        var sale = _db.Roles.Single(role => role.Code == "SALE");
        var existing = _db.RolePermissions.Where(item => item.RoleId == sale.Id).ToList();
        Assert.True(existing.Count > 1);
        _db.RolePermissions.RemoveRange(existing.Skip(1));
        sale.InitialPermissionsSeeded = false;
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        var allCodes = PermissionCatalog.Resolve(RbacSeedData.Default.BaseCatalog)
            .Select(entry => entry.Code)
            .ToList();
        Assert.Equal(ExpectedCount("SALE", allCodes), _db.RolePermissions.Count(item => item.RoleId == sale.Id));
        Assert.Equal(
            _db.RolePermissions.Count(item => item.RoleId == sale.Id),
            _db.RolePermissions.Where(item => item.RoleId == sale.Id).Select(item => item.PermissionId).Distinct().Count());
        Assert.True(sale.InitialPermissionsSeeded);
    }

    [Fact]
    public void Seed_SystemRolePermissionsAreRestoredOnEveryBoot()
    {
        RbacSeeder.Seed(_db);

        foreach (var code in new[] { SystemRoleCodes.SuperAdmin, SystemRoleCodes.Admin, SystemRoleCodes.User })
        {
            var role = _db.Roles.Single(r => r.Code == code);
            var perms = _db.RolePermissions.Where(rp => rp.RoleId == role.Id).ToList();
            Assert.NotEmpty(perms);
            _db.RolePermissions.RemoveRange(perms);
        }
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        var allCodes = PermissionCatalog.Resolve(RbacSeedData.Default.BaseCatalog).Select(e => e.Code).ToList();
        foreach (var (code, expectedCount) in new[]
        {
            (SystemRoleCodes.SuperAdmin, allCodes.Count),
            (SystemRoleCodes.Admin, ExpectedCount(SystemRoleCodes.Admin, allCodes)),
            (SystemRoleCodes.User, ExpectedCount(SystemRoleCodes.User, allCodes)),
        })
        {
            var role = _db.Roles.Single(r => r.Code == code);
            Assert.Equal(expectedCount, _db.RolePermissions.Count(rp => rp.RoleId == role.Id));
        }
    }

    [Fact]
    public void Seed_AdminPicksUpNewCatalogCodesAddedAfterInitialSeed()
    {
        RbacSeeder.Seed(_db);
        var admin = _db.Roles.Single(r => r.Code == SystemRoleCodes.Admin);
        var beforeCount = _db.RolePermissions.Count(rp => rp.RoleId == admin.Id);

        // Simulate the catalog growing between boots: a new module/action that
        // matches ADMIN's `**` pattern (and is not in its deny list) appears.
        var extended = RbacSeedData.Default;
        var expandedCatalog = extended.BaseCatalog
            .Append(new PermissionCatalog.Entry("synthetic", "manage", "rbac.perm.synthetic.manage"))
            .ToList();
        var grown = new RbacSeedData.Bundle(
            expandedCatalog,
            extended.BusinessRoles,
            extended.RolePermissions,
            extended.RoleGroups);

        RbacSeeder.Seed(_db, assemblies: null, seedData: grown);

        Assert.Equal(beforeCount + 1, _db.RolePermissions.Count(rp => rp.RoleId == admin.Id));
    }

    [Fact]
    public void Seed_IsIdempotent()
    {
        RbacSeeder.Seed(_db);
        var roleCount = _db.Roles.Count();
        var permCount = _db.Permissions.Count();
        var rpCount = _db.RolePermissions.Count();

        RbacSeeder.Seed(_db);

        Assert.Equal(roleCount, _db.Roles.Count());
        Assert.Equal(permCount, _db.Permissions.Count());
        Assert.Equal(rpCount, _db.RolePermissions.Count());
    }

    [Fact]
    public void Seed_BackfillsUserRoleEntityIdFromEnum()
    {
        _db.Users.Add(new ApplicationUser
        {
            PhoneNumber = "0900000001",
            FullName = "Alice",
            PasswordHash = "x",
            Role = UserRole.SUPER_ADMIN,
        });
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        var alice = _db.Users.Single(u => u.PhoneNumber == "0900000001");
        var saRoleId = _db.Roles.Single(r => r.Code == SystemRoleCodes.SuperAdmin).Id;
        Assert.Equal(saRoleId, alice.RoleEntityId);
    }

    [Fact]
    public void Seed_DoesNotOverwriteExistingUserRoleEntityId()
    {
        RbacSeeder.Seed(_db);
        var custom = _db.Roles.Single(r => r.Code == "SALE");
        _db.Users.Add(new ApplicationUser
        {
            PhoneNumber = "0900000002",
            FullName = "Bob",
            PasswordHash = "x",
            Role = UserRole.USER,
            RoleEntityId = custom.Id,
        });
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        Assert.Equal(custom.Id, _db.Users.Single(u => u.PhoneNumber == "0900000002").RoleEntityId);
    }

    [Fact]
    public void Seed_PicksUpNewlyAddedCatalogEntriesOnRerun()
    {
        _db.Permissions.Add(new Permission { Module = "dashboard", Action = "view", IsActive = true });
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        Assert.Equal(PermissionCatalog.Resolve(RbacSeedData.Default.BaseCatalog).Count, _db.Permissions.Count());
    }

    [Theory]
    [InlineData("approval.material-requests.over-limit", "BGD")]
    [InlineData("proc.purchasing.be-buyer", "PROCUREMENT")]
    [InlineData("finance.payments.be-accountant", "ACCOUNTANT")]
    [InlineData("operations.all-design-records.manage", "")]
    [InlineData("permit.all-checklists.manage", "")]
    [InlineData("permit.exemptions.approve", "BGD")]
    [InlineData("approval.delegations.manage-all", "")]
    [InlineData("work.packages.manage-all", "")]
    public void Seed_SensitiveRights_GoOnlyToTheRolesThatHadThemByName(string code, string businessRole)
    {
        RbacSeeder.Seed(_db);

        var holders = _db.RolePermissions
            .Where(item => item.Permission.Module + "." + item.Permission.Action == code)
            .Select(item => item.Role.Code).Distinct().ToList();

        // A wildcard such as proc.material-requests.* must never hand one of these out by accident.
        var expected = new[] { "SUPER_ADMIN", "ADMIN", businessRole }.Where(role => role.Length > 0);
        Assert.Equal(expected.Order(), holders.Order());
    }

    [Fact]
    public void WorkRights_ReachSiteStaffAndPriceApproversOnce_WithoutArchiveForTheSite()
    {
        RbacSeeder.Seed(_db);

        Assert.Equal(new[] { "progress", "verify", "view" }, WorkRights("SITE_COMMANDER"));
        Assert.Equal(new[] { "progress", "view" }, WorkRights("SITE_QAQC"));
        foreach (var expected in new[] { "approve-price", "archive", "restore" })
            Assert.Contains(expected, WorkRights("PM"));
        // Only the Procurement head approves prices; archive follows manage, never progress alone.
        Assert.Contains("approve-price", WorkRights("DEPT_HEAD", "PROCUREMENT"));
        Assert.DoesNotContain("approve-price", WorkRights("DEPT_HEAD", "CONSTRUCTION"));
        Assert.Contains("archive", WorkRights("DEPT_HEAD", "CONSTRUCTION"));
        Assert.DoesNotContain("archive", WorkRights("ARCHITECT"));
        Assert.DoesNotContain("restore", WorkRights("ARCHITECT"));
        Assert.Equal(new[] { "ADMIN", "SUPER_ADMIN" }, _db.RolePermissions
            .Where(item => item.Permission.Module == "work.packages" && item.Permission.Action == "purge")
            .Select(item => item.Role.Code).OrderBy(code => code).ToArray());
        // Every role that got archive and restore from manage, plus the site staff, has an audit row.
        Assert.Equal(new[]
            {
                "ACCOUNTANT", "DEPT_HEAD", "DESIGN_MANAGER", "LEGAL_OFFICER", "PM", "PROCUREMENT", "SALE",
                "SITE_COMMANDER", "SITE_QAQC",
            }, _db.AuditLogs
            .Where(item => item.Action == "rbac.role.permissions.update" && item.ActorType == "system")
            .Select(item => item.ResourceId!).Distinct().OrderBy(code => code).ToArray());

        // Revoked afterwards: a restart does not grant it again.
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(item => item.Role.Code == "SITE_QAQC" &&
            item.Permission.Module == "work.packages"));
        _db.SaveChanges();
        RbacSeeder.Seed(_db);

        Assert.Empty(WorkRights("SITE_QAQC"));
    }

    [Fact]
    public void WorkRights_AnAdminRemoved_AreNotGrantedByTheUpgrade()
    {
        var earlier = DateTime.UtcNow.AddDays(-3);
        void Edit(int day, string metadata) => _db.AuditLogs.Add(new AuditLog
        {
            AuditId = Guid.NewGuid().ToString("N"),
            CreatedAt = earlier.AddDays(day),
            Action = "rbac.role.permissions.update",
            ResourceType = "rbac.role",
            ResourceId = "SITE_COMMANDER",
            Message = "Updated permissions",
            MetadataJson = metadata,
        });
        Edit(0, """{"added":[],"removed":["work.packages.view","work.packages.progress"]}""");
        // Given back later, so the upgrade may grant it.
        Edit(1, """{"added":["work.packages.progress"],"removed":[]}""");
        // An unrelated later edit does not undo the removal of view.
        Edit(2, """{"added":["dashboard.view"],"removed":[]}""");
        // The startup pass gives PM its manage right back, but the upgrade adds no archive or restore from it.
        _db.AuditLogs.Add(new AuditLog
        {
            AuditId = Guid.NewGuid().ToString("N"),
            CreatedAt = earlier,
            Action = "rbac.role.permissions.update",
            ResourceType = "rbac.role",
            ResourceId = "PM",
            Message = "Updated permissions",
            MetadataJson = """{"added":[],"removed":["work.packages.manage"]}""",
        });
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        Assert.Equal(new[] { "progress", "verify" }, WorkRights("SITE_COMMANDER"));
        Assert.DoesNotContain("archive", WorkRights("PM"));
        Assert.DoesNotContain("restore", WorkRights("PM"));
    }

    private string[] WorkRights(string role, string? department = null) => _db.RolePermissions
        .Where(item => item.Role.Code == role && item.Permission.Module == "work.packages" &&
            (department == null || item.RoleGroup!.Code == department))
        .Select(item => item.Permission.Action).OrderBy(action => action).ToArray();

    private static int ExpectedCount(string roleCode, IReadOnlyList<string> allCodes)
    {
        var defaults = RbacSeedData.Default.RolePermissions[roleCode];
        return PermissionCatalog.ExpandPatterns(defaults.Patterns, allCodes, defaults.Deny).Count;
    }

    [Fact]
    public void Seed_GivesHumanResourcesItsOwnWorkOnce()
    {
        RbacSeeder.Seed(_db);
        IQueryable<RolePermission> Progress() => _db.RolePermissions.Where(grant =>
            grant.Role.Code == "HR" && grant.Permission.Module == "work.packages" && grant.Permission.Action == "progress");
        Assert.Single(Progress());

        _db.RolePermissions.RemoveRange(Progress());
        _db.SaveChanges();
        RbacSeeder.Seed(_db);

        Assert.Empty(Progress());
    }
}
