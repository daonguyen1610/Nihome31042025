using NihomeBackend.Data;

namespace NihomeBackend.Services;

/// <summary>The code of a new department work package: the company year and a random part.</summary>
public static class WorkPackageCode
{
    public static async Task<string> NewAsync(AppDbContext db, CancellationToken ct) =>
        $"WP-{await DisplaySettings.YearAsync(db, ct)}-{Guid.NewGuid():N}"[..20].ToUpperInvariant();
}
