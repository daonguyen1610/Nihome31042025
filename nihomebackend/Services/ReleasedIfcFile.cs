using System.Security.Cryptography;

namespace NihomeBackend.Services;

public static class ReleasedIfcFile
{
    public const string ChangedCode = "IFC_RELEASED_FILE_CHANGED";
    public const string ChangedMessage = "Tệp không khớp hồ sơ đã phát hành. Liên hệ Thiết kế kiểm tra phiên bản IFC.";

    /// <summary>
    /// Returns a private copy of the drawing when it still matches the released checksum, so a later
    /// source replacement cannot alter the bytes between verification and the end of the response.
    /// </summary>
    public static async Task<FileStream?> OpenVerifiedAsync(string path, string? releasedSha256, CancellationToken ct)
    {
        var copy = new FileStream(Path.GetTempFileName(), FileMode.Open, FileAccess.ReadWrite,
            FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        try
        {
            await using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            await source.CopyToAsync(copy, ct);
            copy.Position = 0;
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(copy, ct));
            if (string.Equals(hash, releasedSha256, StringComparison.OrdinalIgnoreCase))
            {
                copy.Position = 0;
                return copy;
            }
        }
        catch
        {
            await copy.DisposeAsync();
            throw;
        }
        await copy.DisposeAsync();
        return null;
    }
}
