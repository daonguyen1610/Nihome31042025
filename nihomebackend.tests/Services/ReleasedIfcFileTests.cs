using System.Security.Cryptography;
using NihomeBackend.Services;

namespace NihomeBackend.Tests.Services;

public class ReleasedIfcFileTests
{
    [Fact]
    public async Task VerifiedCopy_KeepsReleasedBytes_AfterTheSourceIsReplaced()
    {
        var path = Path.GetTempFileName();
        try
        {
            var released = "NICON released IFC"u8.ToArray();
            await File.WriteAllBytesAsync(path, released);
            var sha = Convert.ToHexString(SHA256.HashData(released)).ToLowerInvariant();

            await using var copy = await ReleasedIfcFile.OpenVerifiedAsync(path, sha, default);
            await File.WriteAllTextAsync(path, "replaced");

            var read = new MemoryStream();
            await copy!.CopyToAsync(read);
            Assert.Equal(released, read.ToArray());
            Assert.Null(await ReleasedIfcFile.OpenVerifiedAsync(path, sha, default));
            Assert.Null(await ReleasedIfcFile.OpenVerifiedAsync(path, null, default));
        }
        finally { File.Delete(path); }
    }
}
