using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>Equipment management (#524) against a real SQL Server: column limits, unique indexes and two people at once.</summary>
public sealed class EquipmentSqlTests
{
    [SqlEvidenceFact]
    public async Task ACalibrationWithALongDescription_CompletesAndKeepsTheConditionInTheLog()
    {
        await using var fixture = await EquipmentDatabase.CreateAsync();
        await using var db = fixture.Context();
        var (equipment, requests, _) = fixture.Services(db);
        var machine = (await equipment.CreateAsync(NewMachine("TD-SQL-1", fixture.SiteUser, EquipmentKind.Surveying), fixture.SiteUser, default)).Item.Id;

        var raised = (await requests.CreateAsync(machine, new EquipmentRequestCreateRequest { Kind = EquipmentRequestKind.Calibration, Description = new string('a', 1000) }, fixture.SiteUser, default))!.Requests.Single();
        var accepted = (await requests.AcceptAsync(raised.Id, new EquipmentVersionRequest { RowVersion = raised.RowVersion }, fixture.Buyer, default))!.Requests.Single();
        await requests.CompleteAsync(raised.Id, new EquipmentRequestCompleteRequest { ConditionAfter = "Đạt", RowVersion = accepted.RowVersion }, fixture.SiteUser, default);

        await using var check = fixture.Context();
        (await check.EquipmentServiceLogs.SingleAsync()).Note.Should().Be("Đạt");
        (await check.Equipment.SingleAsync()).Status.Should().Be(EquipmentStatus.Active);
    }

    [SqlEvidenceFact]
    public async Task ATransferAndARepairRaisedAtTheSameMoment_LeaveOnlyOneOfThem()
    {
        await using var fixture = await EquipmentDatabase.CreateAsync();
        await using var setup = fixture.Context();
        var machine = (await fixture.Services(setup).Equipment.CreateAsync(NewMachine("MTC-SQL-2", fixture.SiteUser), fixture.SiteUser, default)).Item.Id;
        var barrier = new BothArrive();
        await using var left = fixture.Context(barrier);
        await using var right = fixture.Context(barrier);

        var results = await Task.WhenAll(
            Attempt(() => fixture.Services(left).Transfers.CreateAsync(machine, new EquipmentTransferCreateRequest { ToProjectId = fixture.ProjectId, ConfirmerUserId = fixture.Buyer }, fixture.SiteUser, default)),
            Attempt(() => fixture.Services(right).Requests.CreateAsync(machine, new EquipmentRequestCreateRequest { Kind = EquipmentRequestKind.Repair, Description = "Hỏng" }, fixture.SiteUser, default)));

        results.Count(x => x is null).Should().Be(1);
        var refusal = results.Single(x => x is not null)!;
        (refusal is EquipmentException || refusal is CrmConcurrencyException).Should().BeTrue();
        await using var check = fixture.Context();
        (await check.EquipmentTransfers.CountAsync() + await check.EquipmentServiceRequests.CountAsync()).Should().Be(1);
    }

    [SqlEvidenceFact]
    public async Task TwoMachinesRegisteredWithTheSameCodeAtOnce_GiveOneAndTheDuplicateCode()
    {
        await using var fixture = await EquipmentDatabase.CreateAsync();
        var barrier = new BothArrive();
        await using var left = fixture.Context(barrier);
        await using var right = fixture.Context(barrier);

        var results = await Task.WhenAll(
            Attempt(() => fixture.Services(left).Equipment.CreateAsync(NewMachine("MTC-SQL-3", fixture.SiteUser), fixture.SiteUser, default)),
            Attempt(() => fixture.Services(right).Equipment.CreateAsync(NewMachine("mtc-sql-3", fixture.SiteUser), fixture.SiteUser, default)));

        results.Count(x => x is null).Should().Be(1);
        results.Single(x => x is not null).Should().BeOfType<EquipmentException>().Which.Code.Should().Be("EQUIPMENT_CODE_DUPLICATE");
    }

    [SqlEvidenceFact]
    public async Task TwoMachinesRenamedToTheSameCodeAtOnce_GiveOneAndTheDuplicateCode()
    {
        await using var fixture = await EquipmentDatabase.CreateAsync();
        await using var setup = fixture.Context();
        var register = fixture.Services(setup).Equipment;
        var first = (await register.CreateAsync(NewMachine("MTC-SQL-4", fixture.SiteUser), fixture.SiteUser, default)).Item;
        var second = (await register.CreateAsync(NewMachine("MTC-SQL-5", fixture.SiteUser), fixture.SiteUser, default)).Item;
        var barrier = new BothArrive();
        await using var left = fixture.Context(barrier);
        await using var right = fixture.Context(barrier);

        var results = await Task.WhenAll(
            Attempt(() => fixture.Services(left).Equipment.UpdateAsync(first.Id, Renamed("MTC-SQL-6", fixture.SiteUser, first.RowVersion), fixture.SiteUser, default)),
            Attempt(() => fixture.Services(right).Equipment.UpdateAsync(second.Id, Renamed("MTC-SQL-6", fixture.SiteUser, second.RowVersion), fixture.SiteUser, default)));

        results.Count(x => x is null).Should().Be(1);
        results.Single(x => x is not null).Should().BeOfType<EquipmentException>().Which.Code.Should().Be("EQUIPMENT_CODE_DUPLICATE");
    }

    private static EquipmentUpdateRequest Renamed(string code, int holder, string rowVersion) =>
        new() { Code = code, Name = "Máy đổi mã", HolderUserId = holder, RowVersion = rowVersion };

    private static EquipmentCreateRequest NewMachine(string code, int holder, EquipmentKind kind = EquipmentKind.Machinery) =>
        new() { Code = code, Name = $"Thiết bị {code}", Kind = kind, HolderUserId = holder, ServiceCycleMonths = 12, NextServiceDueOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30) };

    /// <summary>Runs one action; null when it worked, the refusal when it did not.</summary>
    private static async Task<Exception?> Attempt(Func<Task> action)
    {
        try { await action(); return null; }
        catch (Exception error) when (error is EquipmentException or CrmConcurrencyException) { return error; }
    }

    /// <summary>Holds both saves until both are ready, so the two people really act at the same moment.</summary>
    private sealed class BothArrive : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource bothReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int arrivals;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries().Any(x => x.State is EntityState.Added or EntityState.Modified
                && x.Entity is EquipmentTransfer or EquipmentServiceRequest or Equipment))
            {
                if (Interlocked.Increment(ref arrivals) >= 2) bothReady.TrySetResult();
                await bothReady.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }
            return result;
        }
    }

    /// <summary>Everyone holds every right, so the tests are about the data and not the role grants.</summary>
    private sealed class AllowAll : IPermissionService
    {
        public Task<IReadOnlySet<string>> GetForUserAsync(int userId, CancellationToken ct = default) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());
        public Task<IReadOnlySet<int>> FilterByRolePermissionAsync(IReadOnlyCollection<int> userIds, string permissionCode, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<int>>(userIds.ToHashSet());
        public Task<IReadOnlySet<int>> FilterByRolePermissionsAsync(IReadOnlyCollection<int> userIds, IReadOnlyCollection<string> permissionCodes, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<int>>(userIds.ToHashSet());
        public Task<IReadOnlySet<int>> FilterByApproverRuleAsync(IReadOnlyCollection<int> userIds, ApproverRule rule, IReadOnlyCollection<string> recordPermissions, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<int>>(userIds.ToHashSet());
        public Task<bool> HasAsync(int userId, string permissionCode, CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class EquipmentDatabase(string connection) : IAsyncDisposable
    {
        private const string Prefix = "NiconEquipmentSql_";
        public int SiteUser { get; private set; }
        public int Buyer { get; private set; }
        public int ProjectId { get; private set; }

        public AppDbContext Context(IInterceptor? interceptor = null)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection);
            if (interceptor is not null) options.AddInterceptors(interceptor);
            return new(options.Options);
        }

        public (IEquipmentService Equipment, IEquipmentRequestService Requests, IEquipmentTransferService Transfers) Services(AppDbContext db)
        {
            var permissions = new AllowAll();
            var equipment = new EquipmentService(db, permissions);
            return (equipment, new EquipmentRequestService(db, permissions, equipment), new EquipmentTransferService(db, permissions, equipment));
        }

        public static async Task<EquipmentDatabase> CreateAsync()
        {
            var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
            { InitialCatalog = Prefix + Guid.NewGuid().ToString("N"), Pooling = false };
            var fixture = new EquipmentDatabase(builder.ConnectionString);
            try
            {
                await using var db = fixture.Context();
                await db.Database.EnsureCreatedAsync();
                var siteUser = new ApplicationUser { PhoneNumber = "0911000019", FullName = "Chỉ huy trưởng", Email = "chht@nicon.vn", IsActive = true, Role = UserRole.ADMIN };
                var buyer = new ApplicationUser { PhoneNumber = "0911000016", FullName = "Cung ứng", Email = "cungung@nicon.vn", IsActive = true, Role = UserRole.ADMIN };
                var customer = new Customer { Name = "Chủ đầu tư thiết bị" };
                db.AddRange(siteUser, buyer, customer, new SiteSettings());
                await db.SaveChangesAsync();
                var project = new OperationalProject { Code = "PJ-EQ-SQL", Name = "Công trường thiết bị", CustomerId = customer.Id, Status = OperationalProjectStatus.Active };
                db.OperationalProjects.Add(project);
                await db.SaveChangesAsync();
                fixture.SiteUser = siteUser.Id;
                fixture.Buyer = buyer.Id;
                fixture.ProjectId = project.Id;
                return fixture;
            }
            catch { await fixture.DisposeAsync(); throw; }
        }

        public async ValueTask DisposeAsync()
        {
            var catalog = new SqlConnectionStringBuilder(connection).InitialCatalog;
            if (!catalog.StartsWith(Prefix, StringComparison.Ordinal) || !Guid.TryParseExact(catalog[Prefix.Length..], "N", out _))
                throw new InvalidOperationException("Refusing cleanup outside the generated equipment test database.");
            await using var db = Context();
            await db.Database.EnsureDeletedAsync();
        }
    }
}
