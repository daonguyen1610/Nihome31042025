using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Services.Audit;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Data;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.IntegrationTests.Infrastructure;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// M-05: a customer milestone can be tied to the design stage whose signed BB-02 opens it;
/// one milestone per stage, customer contracts only.
/// </summary>
public sealed class ContractMilestoneDesignStageTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private async Task<Contract> ContractAsync(ContractDirection direction)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        return await WithDbAsync(async db =>
        {
            var owner = await db.Users.FirstAsync(x => x.PhoneNumber == "0911000003");
            var customer = new Customer { Name = "Công ty Nội thất Thành Đạt " + Guid.NewGuid().ToString("N"), OwnerUserId = owner.Id };
            Vendor? vendor = null;
            if (direction == ContractDirection.Downstream)
            {
                vendor = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = "NCC-" + Guid.NewGuid().ToString("N")[..8], CompanyName = "Công ty Thiết bị Điện Đông Á", VendorType = VendorType.Supplier, CreatedByUserId = owner.Id };
                db.Add(vendor);
            }
            var contract = new Contract
            {
                ContractNumber = "HD-TK-" + Guid.NewGuid().ToString("N")[..10],
                Customer = customer,
                Vendor = vendor,
                OwnerUserId = owner.Id,
                Direction = direction,
                Type = direction == ContractDirection.Upstream ? ContractType.DesignAndBuild : ContractType.Supply,
                Status = ContractStatus.Draft,
                Value = 1_200_000_000m,
            };
            db.Add(contract);
            await db.SaveChangesAsync();
            return contract;
        });
    }

    private async Task<HttpResponseMessage> PutScheduleAsync(Contract contract, params string?[] stages)
    {
        var detail = await ReadJsonAsync(await Client.GetAsync(
            $"/api/contracts/{contract.Id}?direction={contract.Direction}"));
        return await Client.PutAsJsonAsync($"/api/contracts/{contract.Id}/milestones", new
        {
            rowVersion = detail.GetProperty("rowVersion").GetString(),
            paymentMilestones = stages.Select((stage, index) => new
            {
                order = index + 1,
                name = index == 0 ? "Đợt 1 - Tạm ứng" : $"Đợt {index + 1} - Nghiệm thu thiết kế",
                percentValue = 100m / stages.Length,
                status = "Pending",
                opensOnDesignStage = stage,
            }).ToArray(),
        });
    }

    [Fact]
    public async Task CustomerMilestone_IsTiedToOneDesignStageAndReturnsIt()
    {
        var contract = await ContractAsync(ContractDirection.Upstream);

        using var saved = await PutScheduleAsync(contract, null, "BasicDesign");

        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var milestones = (await ReadJsonAsync(saved)).GetProperty("paymentMilestones");
        milestones[1].GetProperty("opensOnDesignStage").GetString().Should().Be("BasicDesign");
        milestones[1].GetProperty("openedAt").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);

        using var duplicate = await PutScheduleAsync(contract, "BasicDesign", "BasicDesign");
        duplicate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(duplicate)).GetProperty("code").GetString().Should().Be("MILESTONE_DESIGN_STAGE_DUPLICATE");
    }

    [Fact]
    public async Task PurchaseMilestone_CannotWaitForADesignAcceptance()
    {
        var contract = await ContractAsync(ContractDirection.Downstream);

        using var rejected = await PutScheduleAsync(contract, "ShopDrawing");

        rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(rejected)).GetProperty("code").GetString().Should().Be("MILESTONE_DESIGN_STAGE_INVALID");
        (await WithDbAsync(db => db.ContractPaymentMilestones.CountAsync(item => item.ContractId == contract.Id)))
            .Should().Be(0);
    }

    [SqlEvidenceFact]
    public async Task HttpCreate_SerializesTwoWritersAtReadCommitted_AndAuditsAfterCommit()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        {
            InitialCatalog = $"NiconDesignHttp_{Guid.NewGuid():N}",
            Pooling = false,
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options;
        await using var db = new AppDbContext(options);
        try
        {
            await db.Database.EnsureCreatedAsync();
            TestDataSeeder.Seed(db);
            var customer = new Customer { Name = "Concurrent design customer" };
            var project = new OperationalProject { Customer = customer, Code = "DESIGN-HTTP", Name = "Concurrent design project" };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            var auditTransactions = new ConcurrentQueue<(string Action, bool InTransaction)>();
            var locks = new ProjectLockIsolation();
            await using var host = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<AppDbContext>();
                services.RemoveAll<IAuditLogger>();
                services.AddDbContext<AppDbContext>(o => o.UseSqlServer(connection).AddInterceptors(locks));
                services.AddSingleton<IAuditLogger>(scope =>
                    new CommitObserver(scope.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>(), auditTransactions));
            }));
            using var client = host.CreateClient();
            await AuthTestHelper.AuthenticateAsync(client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
            var body = new { customerId = customer.Id, operationalProjectId = project.Id };
            var key = Guid.NewGuid().ToString("N");
            var responses = await Task.WhenAll(
                DesignProjectCreateFixture.PostAsync(client, body, key),
                DesignProjectCreateFixture.PostAsync(client, body));
            foreach (var response in responses)
            {
                using (response)
                    response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
            }
            using var replay = await DesignProjectCreateFixture.PostAsync(client, body, key);
            replay.StatusCode.Should().Be(HttpStatusCode.Created);
            replay.Headers.GetValues("Idempotency-Replayed").Should().Contain("true");
            locks.Levels.Should().Equal(IsolationLevel.ReadCommitted, IsolationLevel.ReadCommitted);
            auditTransactions.Should().Equal(("design-project.create", false), ("design-project.create", false));
            var dossiers = await db.DesignProjects.Where(item => item.OperationalProjectId == project.Id).ToListAsync();
            dossiers.Should().HaveCount(2);

            var dossier = dossiers[0];
            dossier.CurrentStage = DesignProjectStage.ShopDrawing;
            var drawing = new ShopDrawing
            {
                DesignProjectId = dossier.Id,
                DrawingCode = "KT-SD-001",
                Title = "Approved drawing",
                ConstructionItem = "Structure",
                DisciplineCode = "structure",
                Status = ShopDrawingStatus.Approved,
            };
            db.ShopDrawings.Add(drawing);
            var userId = UserIdOf(client);
            var milestone = new ContractPaymentMilestone
            {
                Contract = new Contract
                {
                    OperationalProjectId = project.Id,
                    CustomerId = customer.Id,
                    ContractNumber = "DESIGN-HTTP-BB02",
                    Direction = ContractDirection.Upstream,
                    Status = ContractStatus.InProgress,
                    OwnerUserId = userId,
                },
                Order = 1,
                Name = "Signed design acceptance",
                OpensOnDesignStage = DesignReviewStage.ShopDrawing,
            };
            db.ContractPaymentMilestones.Add(milestone);
            await db.SaveChangesAsync();

            ProjectDocument Document(string? slot, string name) => new()
            {
                OperationalProjectId = project.Id,
                SourceRecordId = drawing.Id,
                SourceEntityType = nameof(ShopDrawing),
                SourceSlot = slot,
                SourceModule = ProjectDocumentSourceModule.Design,
                Category = ProjectDocumentCategory.DesignShopDrawing,
                OriginalFileName = name,
                LocalPath = $"/files/design-http/{name}",
                ContentType = "application/pdf",
                SyncStatus = ProjectDocumentSyncStatus.Synced,
                Sha256 = new string('a', 64),
            };
            var primary = Document("file", "drawing.pdf");
            var signature = Document(null, "signed.pdf");
            db.ProjectDocuments.AddRange(primary, signature);
            await db.SaveChangesAsync();

            using var stageRequest = new HttpRequestMessage(HttpMethod.Post,
                $"/api/design-projects/{dossier.Id}/reviews/complete-stage")
            {
                Content = JsonContent.Create(new
                {
                    stage = "ShopDrawing",
                    decision = "ClientApproved",
                    files = new[] { new { primary.Id, primary.Sha256 } },
                    clientAcceptanceDocumentId = signature.Id,
                    clientAcceptanceSignedBy = "Client",
                    clientAcceptanceSignedAt = DateTime.UtcNow.AddDays(-1),
                }),
            };
            stageRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var completed = await client.SendAsync(stageRequest);
            completed.StatusCode.Should().Be(HttpStatusCode.OK, await completed.Content.ReadAsStringAsync());
            auditTransactions.Should().ContainSingle(item => item.Action == "design-review.complete-stage" && !item.InTransaction);
            (await db.Notifications.CountAsync(item => item.TemplateCode == DesignAcceptanceMilestoneService.TemplateCode &&
                item.RefEntityId == milestone.Id && item.UserId == userId)).Should().Be(1);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class ProjectLockIsolation : DbCommandInterceptor
    {
        public ConcurrentQueue<IsolationLevel> Levels { get; } = new();

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("sp_getapplock", StringComparison.Ordinal) &&
                command.Parameters.Cast<DbParameter>().Any(parameter =>
                    parameter.Value is string resource && resource.StartsWith("operational-project:mutation:", StringComparison.Ordinal)))
                Levels.Enqueue(command.Transaction!.IsolationLevel);
            return ValueTask.FromResult(result);
        }
    }

    private sealed class CommitObserver(Microsoft.AspNetCore.Http.IHttpContextAccessor http,
        ConcurrentQueue<(string Action, bool InTransaction)> transactions) : IAuditLogger
    {
        public void Log(string action, string resourceType, string? resourceId, string message) { }

        public void Log(AuditEvent value)
        {
            if (value.Status == AuditStatus.Success && value.Action is "design-project.create" or "design-review.complete-stage")
            {
                var db = http.HttpContext!.RequestServices.GetRequiredService<AppDbContext>();
                transactions.Enqueue((value.Action, db.Database.CurrentTransaction is not null));
            }
        }
    }

    [SqlEvidenceFact]
    public static async Task ConcurrentLegacyAndDirectApprovals_OnlyOpenOneMilestone()
    {
        await WithSqlFixtureAsync(async (options, fixture) =>
        {
            await using var legacyDb = new AppDbContext(options);
            await using var directDb = new AppDbContext(options);
            var legacy = ReviewService(legacyDb);
            var direct = ReviewService(directDb);
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task RecordLegacyAsync()
            {
                await start.Task;
                await legacy.RecordClientDecisionAsync(fixture.LegacyProject, fixture.LegacyReview,
                    new RecordDesignClientDecisionRequest
                    {
                        RowVersion = fixture.RowVersion,
                        Decision = "ClientApproved",
                        ClientAcceptanceDocumentId = fixture.LegacySignature,
                        ClientAcceptanceSignedBy = "Client",
                        ClientAcceptanceSignedAt = DateTime.UtcNow.AddDays(-1),
                    }, fixture.UserId, default);
            }
            async Task RecordDirectAsync()
            {
                await start.Task;
                await direct.CompleteStageAsync(fixture.DirectProject, fixture.DirectDecision(), fixture.UserId, default);
            }
            var both = Task.WhenAll(RecordLegacyAsync(), RecordDirectAsync());
            start.SetResult();
            await both;
            await using var verify = new AppDbContext(options);
            var approved = await verify.DesignReviews.Where(item => item.Status == DesignReviewStatus.ClientApproved)
                .Select(item => item.Id).ToListAsync();
            approved.Should().HaveCount(2);
            var milestone = await verify.ContractPaymentMilestones.SingleAsync();
            approved.Should().Contain(milestone.OpenedByDesignReviewId!.Value);
            milestone.OpenedAt.Should().NotBeNull();
            var directReview = await verify.DesignReviews.SingleAsync(item => item.DesignProjectId == fixture.DirectProject);
            var repeat = fixture.DirectDecision();
            repeat.LatestNonDraftReviewId = directReview.Id;
            var reused = await direct.CompleteStageAsync(fixture.DirectProject, repeat, fixture.UserId, default);
            reused!.ReusedReview.Should().BeTrue();
            reused.Review.Id.Should().Be(directReview.Id);
            var stillOpen = await verify.ContractPaymentMilestones.AsNoTracking().SingleAsync();
            stillOpen.OpenedByDesignReviewId.Should().Be(milestone.OpenedByDesignReviewId);
            stillOpen.OpenedAt.Should().Be(milestone.OpenedAt);
        });
    }

    [SqlEvidenceFact]
    public static async Task FailureAfterSavingMilestone_RollsBackDecisionAndOpening()
    {
        await WithSqlFixtureAsync(async (options, fixture) =>
        {
            await using var writer = new AppDbContext(options);
            var failure = new FailAfterOpening(writer);
            await Assert.ThrowsAsync<InvalidOperationException>(() => ReviewService(writer, failure)
                .CompleteStageAsync(fixture.DirectProject, fixture.DirectDecision(), fixture.UserId, default));
            await using var verify = new AppDbContext(options);
            (await verify.DesignReviews.AnyAsync(item => item.DesignProjectId == fixture.DirectProject)).Should().BeFalse();
            (await verify.ContractPaymentMilestones.SingleAsync()).OpenedAt.Should().BeNull();
            failure.NotificationCalled.Should().BeFalse();
        });
    }

    private static DesignReviewService ReviewService(AppDbContext db, IDesignAcceptanceMilestoneService? milestones = null)
    {
        var permissions = new PermissionService(db);
        var access = new ProjectAccessService(db, permissions);
        var notifications = new NotificationService(db, null!, null!, NullLogger<NotificationService>.Instance);
        return new DesignReviewService(db, new ConceptDossierService(db, permissions, access), access, notifications,
            NullLogger<DesignReviewService>.Instance, null!, null!, permissions,
            milestones ?? new DesignAcceptanceMilestoneService(db, notifications, NullLogger<DesignAcceptanceMilestoneService>.Instance));
    }

    private sealed class FailAfterOpening(AppDbContext db) : IDesignAcceptanceMilestoneService
    {
        public bool NotificationCalled { get; private set; }

        public async Task<IReadOnlyList<OpenedDesignMilestone>> OpenAsync(
            DesignReview review, int operationalProjectId, CancellationToken ct)
        {
            var inner = new DesignAcceptanceMilestoneService(db, null!, NullLogger<DesignAcceptanceMilestoneService>.Instance);
            var opened = await inner.OpenAsync(review, operationalProjectId, ct);
            opened.Should().ContainSingle();
            await db.SaveChangesAsync(ct);
            throw new InvalidOperationException("Injected failure before commit.");
        }

        public Task NotifyAsync(IReadOnlyList<OpenedDesignMilestone> opened, CancellationToken ct)
        {
            NotificationCalled = true;
            return Task.CompletedTask;
        }
    }

    private sealed record SqlFixture(int UserId, int LegacyProject, int LegacyReview, string RowVersion,
        long LegacySignature, int DirectProject, long DirectFile, long DirectSignature)
    {
        public CompleteDesignStageRequest DirectDecision() => new()
        {
            Stage = "ShopDrawing",
            Decision = "ClientApproved",
            Files = [new CompleteDesignStageFile(DirectFile, new string('a', 64))],
            ClientAcceptanceDocumentId = DirectSignature,
            ClientAcceptanceSignedBy = "Client",
            ClientAcceptanceSignedAt = DateTime.UtcNow.AddDays(-1),
        };
    }

    private static async Task WithSqlFixtureAsync(Func<DbContextOptions<AppDbContext>, SqlFixture, Task> test)
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        {
            InitialCatalog = $"NiconDesignDecision_{Guid.NewGuid():N}",
            Pooling = false,
        };
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using var db = new AppDbContext(options);
        try
        {
            await db.Database.EnsureCreatedAsync();
            var role = new Role { Code = "TEST_DESIGN_APPROVER", Name = "Test design approver", IsActive = true };
            foreach (var (module, action) in new[] { ("design.shop", "approve"), ("operations.projects", "view.all") })
                role.RolePermissions.Add(new RolePermission
                {
                    Permission = new Permission { Module = module, Action = action, IsActive = true },
                });
            var user = new ApplicationUser { PhoneNumber = "0911000011", FullName = "Design lead", RoleEntity = role, IsActive = true };
            var customer = new Customer { Name = "Design acceptance customer" };
            var root = new OperationalProject { Customer = customer, Code = "DESIGN-DECISION", Name = "Design acceptance" };
            db.AddRange(user, root);
            await db.SaveChangesAsync();
            var contract = new Contract
            {
                OperationalProjectId = root.Id,
                CustomerId = customer.Id,
                Direction = ContractDirection.Upstream,
                ContractNumber = "BB02-TEST",
                Status = ContractStatus.InProgress,
                OwnerUserId = user.Id,
            };
            db.ContractPaymentMilestones.Add(new ContractPaymentMilestone
            {
                Contract = contract,
                Order = 1,
                Name = "BB-02 milestone",
                Status = PaymentMilestoneStatus.Pending,
                OpensOnDesignStage = DesignReviewStage.ShopDrawing,
            });
            async Task<(int ProjectId, ProjectDocument File, ProjectDocument Signature)> AddDossierAsync(string code)
            {
                var dossier = new DesignProject
                {
                    OperationalProjectId = root.Id,
                    CustomerId = customer.Id,
                    ProjectCode = code,
                    Name = code,
                    DesignLeadUserId = user.Id,
                    ProjectManagerUserId = user.Id,
                    CurrentStage = DesignProjectStage.ShopDrawing,
                };
                var drawing = new ShopDrawing
                {
                    DesignProject = dossier,
                    DrawingCode = code,
                    Title = code,
                    ConstructionItem = "Structure",
                    DisciplineCode = "structure",
                    Status = ShopDrawingStatus.Approved,
                };
                db.Add(drawing);
                await db.SaveChangesAsync();
                ProjectDocument Document(string? slot) => new()
                {
                    OperationalProjectId = root.Id,
                    SourceRecordId = drawing.Id,
                    SourceEntityType = nameof(ShopDrawing),
                    Category = ProjectDocumentCategory.DesignShopDrawing,
                    SourceModule = ProjectDocumentSourceModule.Design,
                    SourceSlot = slot,
                    OriginalFileName = slot is null ? "Signed BB-02.pdf" : "Drawing.pdf",
                    LocalPath = $"/files/{code}-{slot}.pdf",
                    ContentType = "application/pdf",
                    Sha256 = new string('a', 64),
                    SyncStatus = ProjectDocumentSyncStatus.Synced,
                };
                var file = Document("file");
                var signature = Document(null);
                db.AddRange(file, signature);
                await db.SaveChangesAsync();
                return (dossier.Id, file, signature);
            }

            var legacy = await AddDossierAsync("LEGACY");
            var direct = await AddDossierAsync("DIRECT");
            var review = new DesignReview
            {
                DesignProjectId = legacy.ProjectId,
                DesignManagerUserId = user.Id,
                Stage = DesignReviewStage.ShopDrawing,
                RevisionNumber = 1,
                Title = "Existing review",
                Status = DesignReviewStatus.SubmittedToClient,
                CreatedByUserId = user.Id,
                UpdatedByUserId = user.Id,
                ClientSubmittedAt = DateTime.UtcNow,
                Documents = [new DesignReviewDocument
                {
                    ProjectDocumentId = legacy.File.Id, SourceEntityTypeSnapshot = nameof(ShopDrawing),
                    SourceRecordIdSnapshot = legacy.File.SourceRecordId!.Value, Sha256Snapshot = legacy.File.Sha256,
                }],
            };
            db.Add(review);
            await db.SaveChangesAsync();
            await test(options, new(user.Id, legacy.ProjectId, review.Id, Convert.ToBase64String(review.RowVersion),
                legacy.Signature.Id, direct.ProjectId, direct.File.Id, direct.Signature.Id));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
