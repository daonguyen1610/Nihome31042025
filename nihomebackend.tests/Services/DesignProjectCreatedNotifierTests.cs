using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class DesignProjectCreatedNotifierTests : IDisposable
{
    private readonly NihomeBackend.Data.AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<INotificationService> _notifications = new();
    private readonly Mock<IPermissionService> _permissions = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task NotifyAsync_TellsNamedPeopleAndPermissionHoldersOnceAndSkipsTheCreator()
    {
        _db.OperationalProjectMembers.AddRange(
            new OperationalProjectMember { DesignProjectId = 31, User = new ApplicationUser { Id = 4, IsActive = true } },
            new OperationalProjectMember { DesignProjectId = 31, User = new ApplicationUser { Id = 5, IsActive = true } },
            new OperationalProjectMember { DesignProjectId = 31, User = new ApplicationUser { Id = 6, IsActive = false } },
            new OperationalProjectMember { DesignProjectId = 32, User = new ApplicationUser { Id = 7, IsActive = true } },
            new OperationalProjectMember { DesignProjectId = 31, User = new ApplicationUser { Id = 8, IsActive = true }, EndedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();
        _permissions.Setup(item => item.FilterByRolePermissionAsync(
                It.IsAny<IReadOnlyCollection<int>>(), DesignProjectGrants.ReceiveNew, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<int> { 5, 9 });
        var sut = new DesignProjectCreatedNotifier(_db, _notifications.Object, _permissions.Object,
            NullLogger<DesignProjectCreatedNotifier>.Instance);
        var dossier = new DesignProjectResponse { Id = 31, ProjectCode = "DP-2026-031", Name = "Thiết kế kho lạnh", ProjectManagerUserId = 9 };

        await sut.NotifyAsync(dossier, createdByUserId: 9, opportunityName: "Cơ hội kho lạnh");

        _notifications.Verify(n => n.NotifyManyFromTemplateAsync(
            It.Is<IEnumerable<int>>(ids => ids.Order().SequenceEqual(new[] { 4, 5 })),
            DesignProjectCreatedNotifier.Template,
            It.Is<IDictionary<string, string>>(data => data["projectCode"] == "DP-2026-031" && data["opportunityName"] == "Cơ hội kho lạnh"),
            "DesignProject", 31, "/admin/design-projects/31", "vi"), Times.Once());
    }
}
