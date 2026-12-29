using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Tests.Services;

public class DurableHardDeleteStarterTests
{
    [Fact]
    public async Task A_failure_after_the_operation_is_committed_still_returns_its_id()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var request = new CreateHardDeleteOperationRequest("Customer", "7", "Khách", "plan", "CUSTOMER-7", "1", []);
        var created = new HardDeleteOperationResult(Guid.NewGuid(), default, false, false, null, null);
        var operations = new Mock<IHardDeleteOperationService>();
        operations.Setup(x => x.CreateAsync(request, default)).ReturnsAsync(created);
        operations.Setup(x => x.ProcessAsync(created.OperationId, default, null)).ThrowsAsync(new IOException("busy"));

        var result = await DurableHardDeleteStarter.StartAsync(
            db, operations.Object, () => Task.FromResult<string?>("plan"), _ => request, default);

        Assert.Equal(created.OperationId, result!.OperationId);
    }
}
