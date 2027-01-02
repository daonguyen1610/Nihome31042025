using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>001 FR-100 and FR-101 on SQL Server: cancelling a project and writing to it take turns.</summary>
public sealed class ProjectCancellationConcurrencyTests
{
    [SqlEvidenceTheory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public Task CancelAndWrite_TakeTurnsInEitherOrder(bool cancelFirst, bool createContract) => RunAsync(async race =>
    {
        Task<HttpResponseMessage> WriteAsync() =>
            createContract ? race.CreateContractAsync() : race.SubmitAsync();

        Task<HttpResponseMessage> cancel, write;
        await using (await race.HoldProjectLockAsync())
        {
            // SQL Server grants the lock in the order the two requests ask for it.
            if (cancelFirst)
            {
                cancel = race.CancelAsync();
                await race.WaitForWaitersAsync(1);
                write = WriteAsync();
            }
            else
            {
                write = WriteAsync();
                await race.WaitForWaitersAsync(1);
                cancel = race.CancelAsync();
            }
            await race.WaitForWaitersAsync(2);
        }

        using var winner = cancelFirst ? await cancel : await write;
        using var loser = cancelFirst ? await write : await cancel;

        winner.StatusCode.Should().Be(!cancelFirst && createContract ? HttpStatusCode.Created : HttpStatusCode.OK,
            await winner.Content.ReadAsStringAsync());
        loser.StatusCode.Should().Be(HttpStatusCode.BadRequest, await loser.Content.ReadAsStringAsync());
        var blockedWrite = createContract ? "PROJECT_CANCELLED_CONTRACT" : "PROJECT_CANCELLED_RECORD_ACTION";
        (await loser.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should()
            .Be(cancelFirst ? blockedWrite : "PROJECT_CANCEL_BLOCKED");
    });

    [SqlEvidenceFact]
    public Task CreateContract_WhenTheCustomerGainsASecondProjectWhileWaiting_IsAConflict() => RunAsync(async race =>
    {
        Task<HttpResponseMessage> write;
        await using (await race.HoldProjectLockAsync())
        {
            write = race.CreateContractAsync(inferProject: true);
            await race.WaitForWaitersAsync(1);
            await race.AddSecondProjectAsync();
        }

        using var response = await write;
        response.StatusCode.Should().Be(HttpStatusCode.Conflict, await response.Content.ReadAsStringAsync());
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should()
            .Be("crm_concurrency_conflict");
    });

    [SqlEvidenceTheory]
    [InlineData(true)]
    [InlineData(false)]
    public Task PurchaseLineEditAndReviewSubmit_SerializeBeforeCheckingTheBoq(bool editFirst) => RunAsync(async race =>
    {
        var (edit, submit) = await race.PurchaseLineAndReviewAsync();
        Task<HttpResponseMessage> first, second;
        await using (await race.HoldProjectLockAsync())
        {
            first = editFirst ? edit() : submit();
            await race.WaitForWaitersAsync(1);
            second = editFirst ? submit() : edit();
            await race.WaitForWaitersAsync(2);
        }

        using var accepted = await first;
        using var blocked = await second;
        accepted.StatusCode.Should().Be(HttpStatusCode.OK, await accepted.Content.ReadAsStringAsync());
        blocked.StatusCode.Should().Be(HttpStatusCode.BadRequest, await blocked.Content.ReadAsStringAsync());
        if (editFirst)
            (await blocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should()
                .Be("CONTRACT_BOQ_CEILING_EXCEEDED");
    });

    [SqlEvidenceFact]
    public Task Cancel_WhileTheProjectStaysLocked_IsAConflict() => RunAsync(async race =>
    {
        await using var held = await race.HoldProjectLockAsync();

        using var response = await race.CancelAsync();

        response.StatusCode.Should().Be(HttpStatusCode.Conflict, await response.Content.ReadAsStringAsync());
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should()
            .Be("crm_concurrency_conflict");
    });

    private static async Task RunAsync(Func<Race, Task> test)
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        {
            InitialCatalog = $"NiconCancelRace_{Guid.NewGuid():N}",
            Pooling = false
        }.ConnectionString;
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options);
        try
        {
            await db.Database.EnsureCreatedAsync();
            var (drafts, commander, pm) = await MaterialRequestConcurrencyTests.SeedDraftsAsync(db, 10);
            await using var factory = new NihomeWebApplicationFactory();
            await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<AppDbContext>();
                services.AddDbContext<AppDbContext>(o => o.UseSqlServer(connection));
            }));
            using var buyer = host.CreateClient();
            await AuthTestHelper.AuthenticateAsync(buyer, c => AuthTestHelper.LoginAsRoleAsync(c, "PROCUREMENT"));
            using var manager = host.CreateClient();
            await AuthTestHelper.AuthenticateAsync(manager, c => AuthTestHelper.LoginAsRoleAsync(c, "PM"));
            using var seller = host.CreateClient();
            await AuthTestHelper.AuthenticateAsync(seller, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
            var sellerId = await PendingApprovalFixture.UserIdAsync(db, "SALE");
            var customerId = await db.OperationalProjects.Where(x => x.Id == drafts[0].OperationalProjectId)
                .Select(x => x.CustomerId).SingleAsync();
            await test(new Race(connection, drafts[0], [commander, pm], buyer, manager, seller, sellerId, customerId));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class Race(string connection, MaterialRequest draft, int[] approvers, HttpClient buyer,
        HttpClient manager, HttpClient seller, int sellerId, int customerId)
    {
        /// <summary>Takes the project lock on its own session; closing the connection releases it.</summary>
        public async Task<SqlConnection> HoldProjectLockAsync()
        {
            var session = new SqlConnection(connection);
            await session.OpenAsync();
            var transaction = (SqlTransaction)await session.BeginTransactionAsync();
            await using var command = new SqlCommand(
                "EXEC sys.sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction'",
                session, transaction);
            command.Parameters.AddWithValue("@resource", $"operational-project:mutation:{draft.OperationalProjectId}");
            await command.ExecuteNonQueryAsync();
            return session;
        }

        public async Task WaitForWaitersAsync(int count)
        {
            await using var session = new SqlConnection(connection);
            await session.OpenAsync();
            await using var command = new SqlCommand(
                "SELECT COUNT(*) FROM sys.dm_tran_locks WHERE resource_type = 'APPLICATION' " +
                "AND request_status = 'WAIT' AND resource_database_id = DB_ID()", session);
            for (var attempt = 0; attempt < 100; attempt++)
            {
                if ((int)(await command.ExecuteScalarAsync())! >= count) return;
                await Task.Delay(100);
            }
            throw new TimeoutException($"Fewer than {count} requests reached the project lock.");
        }

        public async Task<HttpResponseMessage> CancelAsync()
        {
            var url = $"/api/operational-projects/{draft.OperationalProjectId}";
            var current = await manager.GetFromJsonAsync<JsonElement>(url);
            return await manager.PutAsJsonAsync(url, new
            {
                name = current.GetProperty("name").GetString(),
                customerId = current.GetProperty("customerId").GetInt32(),
                projectManagerUserId = current.GetProperty("projectManagerUserId").GetInt32(),
                status = "Cancelled",
                reason = "Chủ đầu tư dừng dự án",
                rowVersion = current.GetProperty("rowVersion").GetString(),
            });
        }

        public async Task<HttpResponseMessage> SubmitAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post,
                $"/api/operational-projects/{draft.OperationalProjectId}/procurement/material-requests/{draft.Id}/submit");
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            request.Content = JsonContent.Create(new
            {
                rowVersion = Convert.ToBase64String(draft.RowVersion),
                approverUserIds = approvers
            });
            return await buyer.SendAsync(request);
        }

        public async Task<(Func<Task<HttpResponseMessage>> Edit, Func<Task<HttpResponseMessage>> Submit)>
            PurchaseLineAndReviewAsync()
        {
            await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(connection).Options);
            var buyerId = draft.AssignedProcurementUserId;
            var headId = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:PROCUREMENT");
            var settings = await db.SiteSettings.SingleAsync();
            settings.ContractBoqCeilingMode = BoqCeilingMode.Block;
            (await db.Customers.SingleAsync(item => item.Id == customerId)).Type = CustomerType.Individual;
            var vendor = new Vendor
            {
                VendorCode = "RACE-SUPPLIER",
                CompanyName = "Approved supplier",
                VendorType = VendorType.Supplier,
                ApprovedAt = DateTime.UtcNow,
                IsActive = true,
                CreatedByUserId = buyerId,
            };
            var contract = new Contract
            {
                ContractNumber = "HD-RACE",
                CustomerId = customerId,
                Vendor = vendor,
                OperationalProjectId = draft.OperationalProjectId,
                OwnerUserId = buyerId,
                Direction = ContractDirection.Downstream,
                Type = ContractType.Supply,
                Value = 4_000m,
            };
            var line = new ContractLine
            {
                Contract = contract,
                ProjectBoqLineId = draft.Lines.Single().ProjectBoqLineId,
                ProcurementOwnerUserId = buyerId,
                Quantity = 4,
                NegotiatedUnitPrice = 1000,
            };
            db.ContractLines.Add(line);
            await db.SaveChangesAsync();

            async Task<HttpResponseMessage> Edit()
            {
                using var request = new HttpRequestMessage(HttpMethod.Put,
                    $"/api/operational-projects/{draft.OperationalProjectId}/procurement/contract-lines/{line.Id}");
                request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                request.Content = JsonContent.Create(new
                {
                    contractId = contract.Id,
                    projectBoqLineId = line.ProjectBoqLineId,
                    procurementOwnerUserId = buyerId,
                    quantity = 11,
                    negotiatedUnitPrice = 1000,
                    rowVersion = Convert.ToBase64String(line.RowVersion),
                });
                return await buyer.SendAsync(request);
            }

            Task<HttpResponseMessage> Submit() => buyer.PostAsJsonAsync($"/api/contracts/{contract.Id}/review/submit",
                new
                {
                    rowVersion = Convert.ToBase64String(contract.RowVersion),
                    reviewerUserIds = Array.Empty<int>(),
                    approverUserIds = new[] { headId, approvers[1] },
                });

            return (Edit, Submit);
        }

        public Task<HttpResponseMessage> CreateContractAsync(bool inferProject = false) =>
            seller.PostAsJsonAsync("/api/contracts", new
            {
                customerId,
                ownerUserId = sellerId,
                operationalProjectId = inferProject ? (int?)null : draft.OperationalProjectId,
                direction = "Upstream",
                type = "DesignAndBuild",
                status = "Draft",
                value = 1_000_000,
            });

        public async Task AddSecondProjectAsync()
        {
            await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options);
            db.OperationalProjects.Add(new OperationalProject
            {
                Code = "PJ-ALTERNATE",
                Name = "Nhà kho cùng khách hàng",
                CustomerId = customerId,
            });
            await db.SaveChangesAsync();
        }
    }
}
