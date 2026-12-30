using Moq;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace nihomebackend.tests.Helpers;

public static class ProjectDocumentsFake
{
    /// <summary>A document service under which everyone reads ids 1 to 2000 except the hidden ones.</summary>
    public static IProjectDocumentService Readable(params long[] hidden)
    {
        var documents = new Mock<IProjectDocumentService>();
        documents.Setup(x => x.ListAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Enumerable.Range(1, 2000).Select(id => new ProjectDocumentResponse { Id = id })
                .Where(x => !hidden.Contains(x.Id)).ToList());
        return documents.Object;
    }
}
