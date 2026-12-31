using System.Reflection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>
/// Two people create overlapping delegations for one approver at the same moment: the application lock
/// lets one through and the other sees the first and is refused, so a record never has two deciders.
/// </summary>
public sealed class ApprovalDelegationConcurrencyTests
{
    [SqlEvidenceFact]
    public async Task SimultaneousOverlappingCreates_SaveOneAndRefuseTheOther()
    {
        await using var fixture = await DelegationDatabase.CreateAsync();
        var barrier = new HoldFirstInsert();
        await using var left = fixture.Context(barrier);
        await using var right = fixture.Context(barrier);
        var today = await DisplaySettings.TodayAsync(left, CancellationToken.None);

        var outcomes = await Task.WhenAll(
            TryCreateAsync(left, fixture.DelegatorId, fixture.FirstDelegateId, today),
            TryCreateAsync(right, fixture.DelegatorId, fixture.SecondDelegateId, today));

        outcomes.Should().ContainSingle(code => code == null);
        outcomes.Should().ContainSingle(code => code == "DELEGATION_OVERLAP");
        await using var check = fixture.Context();
        (await check.ApprovalDelegations.CountAsync()).Should().Be(1);
    }

    private static async Task<string?> TryCreateAsync(AppDbContext db, int delegatorId, int delegateId, DateOnly today)
    {
        var permissions = new PermissionService(db);
        var service = new ApprovalDelegationService(db,
            new PendingApprovalService(db, permissions, Unused<IQuoteApprovalEmailService>(), new DesignApprovalInboxService(db),
                new BoqComparisonService(db)),
            permissions, Unused<INotificationService>(), Unused<IAuditLogger>(),
            NullLogger<ApprovalDelegationService>.Instance, Unused<IProjectComplaintService>(), Unused<IHrRequestService>(),
            new ProjectAccessService(db, permissions));
        try
        {
            await service.CreateAsync(delegatorId, new CreateApprovalDelegationRequest
            {
                DelegateUserId = delegateId,
                StartDate = today,
                EndDate = today.AddDays(2),
                Reason = "Nghỉ phép năm",
            });
            return null;
        }
        catch (ApprovalDelegationException exception)
        {
            return exception.Code;
        }
    }

    /// <summary>A dependency the create path does not call; a call returns the default value.</summary>
    private static T Unused<T>() where T : class => DispatchProxy.Create<T, UnusedProxy>();

    public class UnusedProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.ReturnType == typeof(Task) ? Task.CompletedTask : null;
    }

    /// <summary>
    /// Holds the first delegation insert until a second one arrives or two seconds pass, so two creates
    /// that both passed the overlap check would both save. With the lock the second waits instead.
    /// </summary>
    private sealed class HoldFirstInsert : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource second = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int arrivals;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<ApprovalDelegation>().Any(entry => entry.State == EntityState.Added))
            {
                if (Interlocked.Increment(ref arrivals) >= 2) second.TrySetResult();
                else await Task.WhenAny(second.Task, Task.Delay(TimeSpan.FromSeconds(2), cancellationToken));
            }
            return result;
        }
    }

    private sealed class DelegationDatabase(string connection) : IAsyncDisposable
    {
        private const string Prefix = "NiconDelegationConcurrency_";
        public int DelegatorId { get; private set; }
        public int FirstDelegateId { get; private set; }
        public int SecondDelegateId { get; private set; }

        public AppDbContext Context(IInterceptor? interceptor = null)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection);
            if (interceptor is not null) options.AddInterceptors(interceptor);
            return new(options.Options);
        }

        public static async Task<DelegationDatabase> CreateAsync()
        {
            var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
            {
                InitialCatalog = Prefix + Guid.NewGuid().ToString("N"),
                Pooling = false,
            };
            var fixture = new DelegationDatabase(builder.ConnectionString);
            try
            {
                await using var db = fixture.Context();
                await db.Database.EnsureCreatedAsync();
                var role = new Role { Code = "PM", Name = "Project Manager", IsActive = true };
                db.RolePermissions.Add(new RolePermission
                {
                    Role = role,
                    Permission = new Permission { Module = "construction.schedule-extensions", Action = "approve" },
                });
                await db.SaveChangesAsync();
                ApplicationUser Pm(string phone, string name) => new()
                {
                    PhoneNumber = phone,
                    FullName = name,
                    Email = $"{phone}@nihome.test",
                    RoleEntityId = role.Id,
                    IsActive = true,
                };
                var delegator = Pm("0911000101", "Ngô Văn Hải");
                var first = Pm("0911000102", "Trương Đức Minh");
                var second = Pm("0911000103", "Phạm Thị Hồng");
                db.AddRange(delegator, first, second, new SiteSettings());
                await db.SaveChangesAsync();
                fixture.DelegatorId = delegator.Id;
                fixture.FirstDelegateId = first.Id;
                fixture.SecondDelegateId = second.Id;
                return fixture;
            }
            catch
            {
                await fixture.DisposeAsync();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            var catalog = new SqlConnectionStringBuilder(connection).InitialCatalog;
            if (!catalog.StartsWith(Prefix, StringComparison.Ordinal) || !Guid.TryParseExact(catalog[Prefix.Length..], "N", out _))
                throw new InvalidOperationException("Refusing cleanup outside the generated delegation test database.");
            await using var db = Context();
            await db.Database.EnsureDeletedAsync();
        }
    }
}
