namespace NihomeBackend.Infrastructure;

/// <summary>
/// Folders under wwwroot that visitors must never open by URL. Their files are
/// served by API endpoints that check who is asking.
/// </summary>
public static class PrivateFiles
{
    private static readonly string[] PrivateFolders =
    [
        "/files/quotes",
        "/files/customers",
        "/files/contracts",
        "/files/capability",
        "/files/tenders",
        "/files/business-documents",
        "/files/design",
        "/files/survey-media",
        "/files/project-documents",
        "/images/upload/documents",
    ];

    /// <summary>
    /// The path as the file system reads it: repeated slashes count once, backslashes
    /// separate folders, and Windows ignores dots and spaces at the end of a name.
    /// </summary>
    public static string Normalize(string path) =>
        "/" + string.Join('/', path.Split('/', '\\').Select(name => name.TrimEnd('.', ' ')).Where(name => name.Length > 0));

    public static bool IsPrivate(string path)
    {
        // "..": another way to reach a private folder. "~": a Windows short name such as BUSINE~1.
        if (path.Split('/', '\\').Any(name => name.Trim() == "..")) return true;
        var normalized = Normalize(path);
        if (normalized.Contains('~') &&
            (IsInside(normalized, "/files") || IsInside(normalized, "/images"))) return true;
        return PrivateFolders.Any(folder => IsInside(normalized, folder));
    }

    private static bool IsInside(string path, string folder) =>
        new PathString(path).StartsWithSegments(folder, StringComparison.OrdinalIgnoreCase);
}
