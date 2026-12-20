using NihomeBackend.Models;

namespace NihomeBackend.Services.HardDelete;

/// <summary>Shared steps of the plan services that turn a stored file path into a <see cref="HardDeleteItemKind.LocalFile"/> delete.</summary>
internal static class HardDeletePathPlanning
{
    /// <summary>The managed path, or null when the stored path is unsafe or outside the managed roots.</summary>
    public static string? TryValidateManagedPath(this IHardDeleteFileService files, string storedPath)
    {
        try { return files.ValidateManagedPath(storedPath.Trim()); }
        catch (HardDeleteFileException) { return null; }
    }

    public static void AddLocalFile(this List<HardDeleteItemDefinition> definitions, string path)
    {
        if (definitions.Any(item => item.ActionIdentifier == path)) return;
        definitions.Add(new HardDeleteItemDefinition(HardDeleteItemKind.LocalFile, path, definitions.Count));
    }
}
