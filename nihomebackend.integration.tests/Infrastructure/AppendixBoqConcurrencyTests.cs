using System.Data;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.IntegrationTests.Infrastructure;

public sealed class AppendixBoqConcurrencyTests
{
    [SqlEvidenceTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ArchivingAppendix_PreventsNewBoqReference(bool update, bool concurrent)
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        {
            InitialCatalog = $"NiconAppendixBoq_{Guid.NewGuid():N}",
            Pooling = false,
        }.ConnectionString;
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options);
        try
        {
            await db.Database.EnsureCreatedAsync();
            TestDataSeeder.Seed(db);
            var buyerId = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
            var pmId = await PendingApprovalFixture.UserIdAsync(db, "PM");
            var project = new OperationalProject
            {
                Code = "PJ-APPENDIX-BOQ",
                Name = "Warehouse extension",
                Customer = new Customer { Name = "Warehouse owner" },
                ProjectManagerUserId = pmId,
            };
            var contract = new Contract
            {
                ContractNumber = "HD-APPENDIX-BOQ",
                Customer = project.Customer,
                OperationalProject = project,
                Direction = ContractDirection.Upstream,
                Type = ContractType.DesignAndBuild,
                Status = ContractStatus.Signed,
                SignedDate = DateTime.UtcNow.AddDays(-1),
                Value = 500_000m,
            };
            var appendix = new ContractAppendix
            {
                Contract = contract,
                VoNumber = 1,
                Title = "Extra foundations",
                Reason = "Revised scope",
                Status = ContractAppendixStatus.Approved,
                ValueDelta = 100_000m,
            };
            db.ContractAppendices.Add(appendix);
            await db.SaveChangesAsync();
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = buyerId,
                Position = "Procurement",
                StartedAt = DateTime.UtcNow.AddDays(-1),
                CreatedByUserId = pmId,
                UpdatedByUserId = pmId,
            });
            await db.SaveChangesAsync();

            var archiveCommit = new BeforeArchiveCommit();
            var sourceCheck = new BoqSourceCheck();
            await using var factory = new NihomeWebApplicationFactory();
            await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<AppDbContext>();
                services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connection)
                    .AddInterceptors(archiveCommit, sourceCheck));
            }));
            using var crm = host.CreateClient();
            using var procurement = host.CreateClient();
            await AuthTestHelper.AuthenticateAsync(crm, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
            await AuthTestHelper.AuthenticateAsync(procurement, c => AuthTestHelper.LoginAsRoleAsync(c, "PROCUREMENT"));

            var boqUrl = $"/api/operational-projects/{project.Id}/procurement/boq-revisions";
            var payload = new ProjectBoqRevisionRequest
            {
                UpstreamContractId = contract.Id,
                Lines =
                [
                    new()
                    {
                        ItemCode = "CONCRETE",
                        Description = "Foundation concrete",
                        Unit = "m3",
                        ApprovedQuantity = 10m,
                        BudgetUnitPrice = 1000m,
                    },
                ],
            };
            async Task<HttpResponseMessage> SaveBoqAsync(HttpMethod method, string url)
            {
                using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(payload) };
                request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                return await procurement.SendAsync(request);
            }

            var revisionId = 0;
            if (update)
            {
                using var draft = await SaveBoqAsync(HttpMethod.Post, boqUrl);
                draft.StatusCode.Should().Be(HttpStatusCode.Created, await draft.Content.ReadAsStringAsync());
                var body = await draft.Content.ReadFromJsonAsync<JsonElement>();
                revisionId = body.GetProperty("id").GetInt32();
                payload.RowVersion = body.GetProperty("rowVersion").GetString();
                payload.Lines[0].ApprovedQuantity = 20m;
            }

            payload.SourceContractAppendixId = appendix.Id;
            // Hold the archive write open until the BOQ reaches source validation.
            if (!concurrent) archiveCommit.Release.TrySetResult();
            var archive = crm.PostAsJsonAsync($"/api/contracts/{contract.Id}/appendices/{appendix.Id}/archive",
                new { reason = "Scope withdrawn" });
            Task<HttpResponseMessage> save;
            try
            {
                if (concurrent)
                    await archiveCommit.Reached.Task.WaitAsync(TimeSpan.FromSeconds(20));
                else
                    (await archive).StatusCode.Should().Be(HttpStatusCode.NoContent);

                save = update
                    ? SaveBoqAsync(HttpMethod.Put, $"{boqUrl}/{revisionId}")
                    : SaveBoqAsync(HttpMethod.Post, boqUrl);
                if (concurrent)
                {
                    var isolation = await sourceCheck.Reached.Task.WaitAsync(TimeSpan.FromSeconds(20));
                    isolation.Should().Be(IsolationLevel.Serializable);
                    save.IsCompleted.Should().BeFalse();
                }
            }
            finally
            {
                archiveCommit.Release.TrySetResult();
            }

            using var archived = await archive;
            archived.StatusCode.Should().Be(HttpStatusCode.NoContent, await archived.Content.ReadAsStringAsync());
            using var refused = await save;
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest, await refused.Content.ReadAsStringAsync());
            (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("message").GetString().Should().StartWith("VO ");

            (await db.ContractAppendices.AsNoTracking().SingleAsync(item => item.Id == appendix.Id))
                .Status.Should().Be(ContractAppendixStatus.Archived);
            var revisions = await db.ProjectBoqRevisions.AsNoTracking().Include(item => item.Lines)
                .Where(item => item.OperationalProjectId == project.Id).ToListAsync();
            revisions.Should().HaveCount(update ? 1 : 0);
            if (update)
            {
                var unchanged = revisions.Single();
                unchanged.SourceContractAppendixId.Should().BeNull();
                Convert.ToBase64String(unchanged.RowVersion).Should().Be(payload.RowVersion);
                unchanged.Lines.Single().ApprovedQuantity.Should().Be(10m);
            }
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class BeforeArchiveCommit : SaveChangesInterceptor
    {
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<ContractAppendix>()
                .Any(entry => entry.Entity.Status == ContractAppendixStatus.Archived) && Reached.TrySetResult())
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            return result;
        }
    }

    private sealed class BoqSourceCheck : DbCommandInterceptor
    {
        public TaskCompletionSource<IsolationLevel?> Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("EXISTS", StringComparison.Ordinal) &&
                command.CommandText.Contains("[contract_appendices]", StringComparison.Ordinal))
                Reached.TrySetResult(command.Transaction?.IsolationLevel);
            return ValueTask.FromResult(result);
        }
    }
}
