using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>Shared by the QA/QC list and the handover readiness check, so both name the same gaps.</summary>
internal static class RequiredQaQcTemplates
{
    /// <summary>(Project, template code) pairs that have a dossier accepted internally or further.</summary>
    public static async Task<HashSet<(int ProjectId, string Code)>> CoveredAsync(
        AppDbContext db, IReadOnlyCollection<int> projectIds, CancellationToken ct) =>
        (await db.QaQcDossiers.AsNoTracking()
            .Where(x => projectIds.Contains(x.OperationalProjectId) && x.ArchivedAt == null &&
                (x.Status == QaQcDossierStatus.InternallyAccepted || x.Status == QaQcDossierStatus.PendingOwner ||
                 x.Status == QaQcDossierStatus.OwnerAccepted))
            .Select(x => new { x.OperationalProjectId, x.QaQcTemplate.Code })
            .Distinct().ToListAsync(ct))
        .Select(x => (x.OperationalProjectId, x.Code)).ToHashSet();
}
