using NihomeBackend.Infrastructure;

namespace nihomebackend.tests.Infrastructure;

public class PrivateFilesTests
{
    [Theory]
    [InlineData("/files/design/basic/a.pdf")]
    [InlineData("/files//design/basic/a.pdf")]
    [InlineData("//FILES/Design/a.pdf")]
    [InlineData("/files/design./a.pdf")]
    [InlineData("/files\\design\\a.pdf")]
    [InlineData("/files/cv\\..\\design/a.pdf")]
    [InlineData("/files/BUSINE~1/permits/a.pdf")]
    [InlineData("/images/upload/documents/id-card.jpg")]
    public void IsPrivate_CoversEveryWayToWriteAPrivatePath(string path) =>
        Assert.True(PrivateFiles.IsPrivate(path));

    [Theory]
    [InlineData("/")]
    [InlineData("/files/cv/brochure.pdf")]
    [InlineData("/files/designs/a.pdf")]
    [InlineData("/images/upload/about/a.jpg")]
    [InlineData("/admin/projects")]
    public void IsPrivate_LeavesPublicPathsOpen(string path) =>
        Assert.False(PrivateFiles.IsPrivate(path));
}
