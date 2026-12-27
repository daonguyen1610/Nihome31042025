using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Data;

/// <summary>
/// One-time conversion to the 16 roles of NICON N-05 (PRD v2 section 4). Runs on every startup and
/// does nothing once no retired role is left:
///   1. Department heads (SALES_MANAGER, DESIGN_LEAD, PROCUREMENT_MANAGER and, where an
///      administrator created them, CM_MANAGER, V_DESIGN_MANAGER) become DEPT_HEAD of their
///      department. Their current grants, administrator edits included, are copied to that
///      department's DEPT_HEAD set.
///   2. DESIGN becomes ARCHITECT (with the ARCHITECT permissions) and CIVIL_ENGINEER becomes SITE_QAQC.
///   3. QS becomes SITE_QS for a user who is a QS in an active project team, otherwise TENDER_QS.
///   4. Approval steps that name a retired role (workflow configuration, quotes and contracts in
///      progress) are rewritten, a department head as <c>DEPT_HEAD:&lt;department&gt;</c>.
///   5. The retired roles are removed.
/// A role not in this mapping is left as it is for an administrator to reassign.
/// </summary>
public static class RbacRoleConsolidation
{
    private static readonly (string Legacy, string Department)[] Heads =
    [
        (LegacyRbacRoleCodes.SalesManager, RoleGroupCodes.Crm),
        (LegacyRbacRoleCodes.DesignLead, RoleGroupCodes.Design),
        (LegacyRbacRoleCodes.ProcurementManager, RoleGroupCodes.Procurement),
        (LegacyRbacRoleCodes.CmManager, RoleGroupCodes.Construction),
        (LegacyRbacRoleCodes.ViceDesignManager, RoleGroupCodes.Design),
    ];

    private static readonly (string Legacy, string Target)[] Renames =
    [
        (LegacyRbacRoleCodes.Design, RbacRoleCodes.Architect),
        (LegacyRbacRoleCodes.CivilEngineer, RbacRoleCodes.SiteQaQc),
    ];

    /// <summary>How a retired role is named in a stored approval step.</summary>
    public static readonly IReadOnlyDictionary<string, string> StepRoleMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [LegacyRbacRoleCodes.SalesManager] = RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Crm),
            [LegacyRbacRoleCodes.DesignLead] = RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Design),
            [LegacyRbacRoleCodes.ProcurementManager] = RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Procurement),
            [LegacyRbacRoleCodes.CmManager] = RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Construction),
            [LegacyRbacRoleCodes.ViceDesignManager] = RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Design),
            [LegacyRbacRoleCodes.Design] = RbacRoleCodes.Architect,
            [LegacyRbacRoleCodes.CivilEngineer] = RbacRoleCodes.SiteQaQc,
            [LegacyRbacRoleCodes.QuantitySurveyor] = RbacRoleCodes.TenderQs,
        };

    private static readonly string[] StepRoleProperties = ["approverRoleCode", "roleCode"];

    /// <summary>Applies the conversion; returns one line per change for the startup log.</summary>
    public static IReadOnlyList<string> Apply(AppDbContext db)
    {
        var log = new List<string>();
        var roles = db.Roles.ToDictionary(r => r.Code, StringComparer.OrdinalIgnoreCase);
        var groups = db.RoleGroups.ToDictionary(g => g.Code, g => g.Id, StringComparer.OrdinalIgnoreCase);
        if (!roles.TryGetValue(RbacRoleCodes.DepartmentHead, out var head)) return log;

        foreach (var (legacy, department) in Heads)
        {
            if (!roles.TryGetValue(legacy, out var old) || !groups.TryGetValue(department, out var groupId)) continue;
            var copied = CopyGrants(db, old.Id, head.Id, groupId);
            log.Add($"Role {legacy}: {copied} grant(s) copied to {RbacRoleCodes.DepartmentHead} ({department}).");
            foreach (var user in db.Users.Where(u => u.RoleEntityId == old.Id).ToList())
            {
                Move(db, user, head.Id, groupId);
                log.Add($"User {user.Id} ({user.PhoneNumber}): {legacy} -> {RbacRoleCodes.DepartmentHead} ({department}).");
            }
            Retire(db, old, log);
        }

        foreach (var (legacy, target) in Renames)
        {
            if (!roles.TryGetValue(legacy, out var old) || !roles.TryGetValue(target, out var next)) continue;
            foreach (var user in db.Users.Where(u => u.RoleEntityId == old.Id).ToList())
            {
                user.RoleEntityId = next.Id;
                log.Add($"User {user.Id} ({user.PhoneNumber}): {legacy} -> {target}.");
            }
            Retire(db, old, log);
        }

        if (roles.TryGetValue(LegacyRbacRoleCodes.QuantitySurveyor, out var qs) &&
            roles.TryGetValue(RbacRoleCodes.SiteQs, out var siteQs) &&
            roles.TryGetValue(RbacRoleCodes.TenderQs, out var tenderQs))
        {
            var onSite = db.OperationalProjectMembers
                .Where(m => m.EndedAt == null && m.Roles.Any(r => r.EndedAt == null &&
                    r.RoleCode == ProjectTeamRoleCode.QuantitySurveyor))
                .Select(m => m.UserId).Distinct().ToHashSet();
            foreach (var user in db.Users.Where(u => u.RoleEntityId == qs.Id).ToList())
            {
                var target = onSite.Contains(user.Id) ? siteQs : tenderQs;
                user.RoleEntityId = target.Id;
                log.Add($"User {user.Id} ({user.PhoneNumber}): {LegacyRbacRoleCodes.QuantitySurveyor} -> {target.Code}.");
            }
            Retire(db, qs, log);
        }

        log.AddRange(RewriteStepRoles(db));
        // A retired role code is renamed on archived quotes too.
        using var archived = db.AllowArchivedChanges();
        if (db.ChangeTracker.HasChanges()) db.SaveChanges();
        return log;
    }

    /// <summary>Rewrites a stored step list; returns null when nothing named a retired role.</summary>
    public static string? RewriteSteps(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        JsonNode? root;
        try { root = JsonNode.Parse(json); }
        catch (JsonException) { return null; }
        if (root is not JsonArray steps) return null;
        var changed = false;
        foreach (var step in steps.OfType<JsonObject>())
            foreach (var property in step.ToList())
            {
                if (!StepRoleProperties.Contains(property.Key, StringComparer.OrdinalIgnoreCase) ||
                    property.Value is not JsonValue value || !value.TryGetValue<string>(out var code) ||
                    !StepRoleMap.TryGetValue(code, out var next)) continue;
                step[property.Key] = next;
                changed = true;
            }
        return changed ? steps.ToJsonString() : null;
    }

    private static IEnumerable<string> RewriteStepRoles(AppDbContext db)
    {
        var legacy = StepRoleMap.Keys.ToList();
        bool Mentions(string? json) => json is not null && legacy.Any(code => json.Contains($"\"{code}\"", StringComparison.OrdinalIgnoreCase));
        // A step has no project team to tell site QS from tender QS, so QS becomes TENDER_QS; say so.
        string QsNote(string? json) => json is not null &&
            json.Contains($"\"{LegacyRbacRoleCodes.QuantitySurveyor}\"", StringComparison.OrdinalIgnoreCase)
            ? $" A step that named {LegacyRbacRoleCodes.QuantitySurveyor} now names {RbacRoleCodes.TenderQs}; change it to {RbacRoleCodes.SiteQs} if it meant the site QS."
            : "";

        foreach (var workflow in db.WorkflowConfigs.ToList().Where(w => Mentions(w.StepsJson)))
            if (RewriteSteps(workflow.StepsJson) is { } next)
            {
                var note = QsNote(workflow.StepsJson);
                workflow.StepsJson = next;
                yield return $"Workflow {workflow.Module}/{workflow.Action}: approval steps renamed.{note}";
            }
        foreach (var quote in db.Quotes.Where(q => q.ApprovalStepsJson != null).ToList().Where(q => Mentions(q.ApprovalStepsJson)))
            if (RewriteSteps(quote.ApprovalStepsJson) is { } next)
            {
                var note = QsNote(quote.ApprovalStepsJson);
                quote.ApprovalStepsJson = next;
                yield return $"Quote {quote.Id}: approval steps renamed.{note}";
            }
        foreach (var contract in db.Contracts.Where(c => c.ReviewStepsJson != null).ToList().Where(c => Mentions(c.ReviewStepsJson)))
            if (RewriteSteps(contract.ReviewStepsJson) is { } next)
            {
                var note = QsNote(contract.ReviewStepsJson);
                contract.ReviewStepsJson = next;
                yield return $"Contract {contract.Id}: review steps renamed.{note}";
            }
    }

    private static int CopyGrants(AppDbContext db, int fromRoleId, int headId, int groupId)
    {
        var existing = db.RolePermissions.Where(rp => rp.RoleId == headId && rp.RoleGroupId == groupId)
            .Select(rp => rp.PermissionId).ToHashSet();
        // Two retired roles can map to the same department (DESIGN_LEAD and V_DESIGN_MANAGER); the
        // first one's copies are not saved yet, so the query above does not see them.
        existing.UnionWith(db.RolePermissions.Local
            .Where(rp => rp.RoleId == headId && rp.RoleGroupId == groupId)
            .Select(rp => rp.PermissionId));
        var copies = db.RolePermissions.Where(rp => rp.RoleId == fromRoleId && rp.RoleGroupId == null)
            .Select(rp => rp.PermissionId).ToList()
            .Where(existing.Add)
            .Select(id => new RolePermission { RoleId = headId, PermissionId = id, RoleGroupId = groupId, CreatedAt = DateTime.UtcNow })
            .ToList();
        db.RolePermissions.AddRange(copies);
        return copies.Count;
    }

    private static void Move(AppDbContext db, ApplicationUser user, int roleId, int groupId)
    {
        user.RoleEntityId = roleId;
        user.DepartmentRoleGroupId = groupId;
        // DEPT_HEAD has no role group; mark the department as set so the save keeps it.
        db.Entry(user).Property(u => u.DepartmentRoleGroupId).IsModified = true;
    }

    private static void Retire(AppDbContext db, Role role, List<string> log)
    {
        db.Roles.Remove(role);
        log.Add($"Role {role.Code} removed (NICON N-05).");
    }
}
