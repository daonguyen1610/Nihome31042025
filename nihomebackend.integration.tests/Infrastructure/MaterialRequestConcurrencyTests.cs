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
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Infrastructure;

public sealed class MaterialRequestConcurrencyTests
{
    [SqlEvidenceTheory]
    [InlineData(10, 1)]
    [InlineData(5, 2)]
    [InlineData(6, 1)]
    public async Task TwoSubmissionsForTheLastTenUnits_ReserveOnlyWhatFits(int quantity, int accepted)
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        {
            InitialCatalog = $"NiconMrRace_{Guid.NewGuid():N}",
            Pooling = false
        };
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using var db = new AppDbContext(options);
        try
        {
            await db.Database.EnsureCreatedAsync();
            var (drafts, commander, pm) = await SeedDraftsAsync(db, quantity);
            var gate = new ConcurrentSubmissions();
            await using var factory = new NihomeWebApplicationFactory();
            await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<AppDbContext>();
                services.AddDbContext<AppDbContext>(o => o.UseSqlServer(connection.ConnectionString).AddInterceptors(gate));
            }));
            using var client = host.CreateClient();
            await AuthTestHelper.AuthenticateAsync(client, c => AuthTestHelper.LoginAsRoleAsync(c, "PROCUREMENT"));
            async Task<HttpStatusCode> Submit(MaterialRequest draft)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post,
                    $"/api/operational-projects/{draft.OperationalProjectId}/procurement/material-requests/{draft.Id}/submit");
                request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                request.Content = JsonContent.Create(new
                {
                    rowVersion = Convert.ToBase64String(draft.RowVersion),
                    approverUserIds = new[] { commander, pm }
                });
                using var response = await client.SendAsync(request);
                if (response.StatusCode == HttpStatusCode.BadRequest)
                {
                    var error = await response.Content.ReadFromJsonAsync<JsonElement>();
                    // #740: the second request sees the reservation and is asked to confirm the split.
                    error.GetProperty("code").GetString().Should().Be(BoqExcess.ConfirmRequiredCode);
                    error.GetProperty("params").GetProperty("rows")[0].GetProperty("itemCode").GetString().Should().Be("STEEL");
                }
                return response.StatusCode;
            }

            var results = await Task.WhenAll(drafts.Select(Submit));
            gate.BothStarted.Should().BeTrue();
            results.Count(status => status == HttpStatusCode.OK).Should().Be(accepted);
            results.Count(status => status == HttpStatusCode.BadRequest).Should().Be(2 - accepted);
            var saved = await db.MaterialRequests.AsNoTracking().ToListAsync();
            saved.Count(x => x.Status == MaterialRequestStatus.PendingSiteCheck).Should().Be(accepted);
            saved.Count(x => x.Status == MaterialRequestStatus.Draft).Should().Be(2 - accepted);

            var winner = drafts[Array.IndexOf(results, HttpStatusCode.OK)];
            (await Submit(winner)).Should().Be(HttpStatusCode.OK);
            (await db.MaterialRequestLines.Where(x => x.MaterialRequest.Status == MaterialRequestStatus.PendingSiteCheck)
                .SumAsync(x => x.RequestedQuantity)).Should().Be(quantity * accepted);

            if (quantity != 6) return;
            // The loser confirms the split: four go on, two wait.
            var loser = drafts[Array.IndexOf(results, HttpStatusCode.BadRequest)];
            using var split = new HttpRequestMessage(HttpMethod.Post,
                $"/api/operational-projects/{loser.OperationalProjectId}/procurement/material-requests/{loser.Id}/submit");
            split.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            split.Content = JsonContent.Create(new
            {
                rowVersion = Convert.ToBase64String(loser.RowVersion),
                approverUserIds = new[] { commander, pm },
                confirmedBoqSplit = new[] { new { boqLineId = loser.Lines.Single().ProjectBoqLineId, sent = 4m } }
            });
            (await client.SendAsync(split)).StatusCode.Should().Be(HttpStatusCode.OK);
            var lines = await db.MaterialRequestLines.AsNoTracking()
                .Select(x => new { x.MaterialRequest.Status, x.RequestedQuantity }).ToListAsync();
            lines.Where(x => x.Status == MaterialRequestStatus.PendingSiteCheck).Sum(x => x.RequestedQuantity).Should().Be(10m);
            lines.Where(x => x.Status == MaterialRequestStatus.Draft).Sum(x => x.RequestedQuantity).Should().Be(2m);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    internal static async Task<(List<MaterialRequest> Drafts, int Commander, int Pm)> SeedDraftsAsync(
        AppDbContext db, int quantity)
    {
        TestDataSeeder.Seed(db);
        WorkflowConfigSeeder.Seed(db);
        // Limit A above both drafts, so the PM decides.
        (await db.SiteSettings.SingleAsync()).ProcurementApprovalLimit = 1_000_000_000m;
        var pm = await PendingApprovalFixture.UserIdAsync(db, "PM");
        var buyer = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
        var commander = await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER");
        var project = new OperationalProject
        {
            Code = "PJ-MR-RACE",
            Name = "Nhà xưởng",
            Customer = new Customer { Name = "Chủ đầu tư" },
            ProjectManagerUserId = pm
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        db.OperationalProjectMembers.AddRange(new[] { buyer, commander }.Select(id => new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = id,
            Position = "Project team",
            StartedAt = DateTime.UtcNow.AddDays(-1),
            CreatedByUserId = pm,
            UpdatedByUserId = pm
        }));
        db.CmScheduleBaselines.Add(new CmScheduleBaseline
        {
            OperationalProjectId = project.Id,
            SiteManagerUserId = commander,
            Status = "Published",
            Version = 1
        });
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = project.Id,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
            PreparedByUserId = pm,
            ApprovedAt = DateTime.UtcNow
        };
        var line = new ProjectBoqLine
        {
            ProjectBoqRevision = revision,
            ItemCode = "STEEL",
            Unit = "kg",
            ApprovedQuantity = 10m,
            BudgetUnitPrice = 1000m
        };
        var drafts = new[] { "MR-1", "MR-2" }.Select(code => new MaterialRequest
        {
            OperationalProjectId = project.Id,
            Code = code,
            SiteRequesterUserId = buyer,
            ResponsibleSiteUserId = commander,
            AssignedProcurementUserId = buyer,
            RequiredAt = DateTime.UtcNow.AddDays(30), // outside the late-notice window
            Lines = [new MaterialRequestLine { ProjectBoqLine = line, RequestedQuantity = quantity }]
        }).ToList();
        db.MaterialRequests.AddRange(drafts);
        await db.SaveChangesAsync();
        return (drafts, commander, pm);
    }

    // Start both reservations before either request can read the available quantity.
    private sealed class ConcurrentSubmissions : DbTransactionInterceptor
    {
        private readonly TaskCompletionSource _bothStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _started;
        public bool BothStarted => _bothStarted.Task.IsCompletedSuccessfully;

        public override async ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection,
            TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
        {
            if (result.IsolationLevel != IsolationLevel.Serializable) return result;
            if (Interlocked.Increment(ref _started) == 2) _bothStarted.TrySetResult();
            await _bothStarted.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            return result;
        }
    }
}
