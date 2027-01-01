using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using static NihomeBackend.IntegrationTests.Infrastructure.KpiTestRequests;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>Which of a person's records each KPI indicator counts in August 2026 (PRD v2 section 6).</summary>
public class KpiIndicatorTests : IntegrationTestBase, IDisposable
{
    private readonly IServiceScope scope;
    private readonly AppDbContext db;
    private readonly OperationalProject project;
    private readonly DesignProject design;

    public KpiIndicatorTests(NihomeWebApplicationFactory factory) : base(factory)
    {
        scope = Factory.Services.CreateScope();
        db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = new Customer { Type = CustomerType.Company, Name = "Công ty Tân Phát", SourceCode = "referral" };
        project = new OperationalProject { Code = $"PJ-{Guid.NewGuid():N}"[..20], Name = "Nhà xưởng Tân Phát", Customer = customer, ProjectManagerUserId = UserId("PM") };
        design = new DesignProject { OperationalProject = project, ProjectCode = project.Code, Name = "Thiết kế nhà xưởng", Customer = customer };
        db.AddRange(customer, project, design);
        db.SaveChanges();
    }

    public void Dispose() => scope.Dispose();

    [Fact]
    public async Task ScheduleEvidenceKeepsTheScoredSnapshotAfterTheManagerLosesProjectAccess()
    {
        const string code = "TEST_PROJECT_SCHEDULE_DELAY";
        var pm = UserId("PM");
        var positionId = await db.KpiPositionRoles.Where(role => role.RoleCode == "PM")
            .Select(role => role.KpiPositionId).SingleAsync();
        db.KpiDefinitions.Add(new KpiDefinition
        {
            Code = code,
            KpiPositionId = positionId,
            SourceModule = "M4",
            MetricCode = "ProjectScheduleDelay",
            Weight = 0.1m,
            TargetValue = 5m,
            EffectiveFrom = Day(8, 1),
        });
        var snapshot = new ProjectScheduleProgressSnapshot
        {
            OperationalProjectId = project.Id,
            Revision = new ProjectScheduleRevision
            {
                OperationalProjectId = project.Id,
                Version = 1,
                Status = ProjectScheduleRevisionStatus.Published,
            },
            ProjectManagerUserId = pm,
            AsOfDate = new DateOnly(2026, 8, 31),
            PlanPercent = 100m,
            ActualPercent = 60m,
            DelayPercent = 40m,
        };
        db.ProjectScheduleProgressSnapshots.Add(snapshot);
        await db.SaveChangesAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));

        using var calculated = await CalculateAsync(Client, 2026, 8, pm);
        calculated.IsSuccessStatusCode.Should().BeTrue(await calculated.Content.ReadAsStringAsync());
        var before = await ReadJsonAsync(calculated);
        before.GetProperty("openableScheduleProjectIds").EnumerateArray().Select(item => item.GetInt32())
            .Should().Contain(project.Id);
        var scoredEvidence = Score(before, code).GetProperty("evidenceJson").GetString()!;
        using var evidence = JsonDocument.Parse(scoredEvidence);
        var record = evidence.RootElement.GetProperty("Records").EnumerateArray().Single();
        record.GetProperty("Id").GetInt32().Should().Be(snapshot.Id);
        record.GetProperty("ScheduleSnapshot").GetProperty("DelayPercent").GetDecimal().Should().Be(40m);

        project.ProjectManagerUserId = UserId("BGD");
        await db.SaveChangesAsync();
        using var history = await Client.GetAsync($"/api/kpi/dashboard?year=2026&month=8&userId={pm}");
        history.IsSuccessStatusCode.Should().BeTrue(await history.Content.ReadAsStringAsync());
        var after = await ReadJsonAsync(history);
        after.GetProperty("openableScheduleProjectIds").GetArrayLength().Should().Be(0);
        Score(after, code).GetProperty("evidenceJson").GetString().Should().Be(scoredEvidence);
    }

    [Fact]
    public async Task FirstResponse_ForALeadNobodyAnswered_CountsOnlyUntilTheMonthEnds()
    {
        // 17:00 on 31 August in Vietnam; the month ends 7 hours later.
        db.Leads.Add(new Lead
        {
            Name = "Chị Lan",
            CompanyName = "Công ty May Phú Khang",
            SourceCode = "referral",
            OwnerUserId = UserId("SALE"),
            CreatedAt = new DateTime(2026, 8, 31, 10, 0, 0, DateTimeKind.Utc),
        });
        await db.SaveChangesAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));

        var response = await CalculateAsync(Client, 2026, 8, UserId("SALE"));

        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
        using var evidence = JsonDocument.Parse(
            Score(await ReadJsonAsync(response), "SALES_FIRST_RESPONSE").GetProperty("evidenceJson").GetString()!);
        evidence.RootElement.GetProperty("Records").EnumerateArray()
            .Single(item => item.GetProperty("Name").GetString() == "Công ty May Phú Khang")
            .GetProperty("Value").GetDecimal().Should().Be(7m);
    }

    [Fact]
    public async Task SiteTasks_DueInTheMonth_CountAsOnTimeWhenFinishedByTheirDeadline()
    {
        db.ConstructionTasks.AddRange(
            Task("On time", new(2026, 8, 10), new(2026, 8, 10)),
            Task("Late", new(2026, 8, 12), new(2026, 8, 13)),
            Task("Never finished", new(2026, 8, 20), null),
            Task("Due in September", new(2026, 9, 1), new(2026, 8, 30)),
            Task("Someone else", new(2026, 8, 10), new(2026, 8, 30), UserId("BGD")));

        await AssertRecordsAsync("SITE_COMMANDER", "CHT_WBS_ON_TIME", ("On time", 1), ("Late", 0), ("Never finished", 0));
    }

    [Fact]
    public async Task PunchItems_GiveDaysToClose_ToTheProjectManagerAndToTheAssignee()
    {
        var other = new DesignProject { OperationalProject = new OperationalProject { Code = "PJ-2", Name = "Khác", CustomerId = project.CustomerId, ProjectManagerUserId = UserId("BGD") }, ProjectCode = "DA-2", Name = "Khác", CustomerId = project.CustomerId };
        db.PunchItems.AddRange(
            Punch("Nứt sàn", design, UserId("BGD"), 3),
            Punch("Thấm mái", other, UserId("SITE_QAQC"), 5));

        await AssertRecordsAsync("PM", "PM_PUNCH_CLOSE_DAYS", ("Nứt sàn", 3));
        await AssertRecordsAsync("SITE_QAQC", "QAQC_PUNCH_DAYS", ("Thấm mái", 5));
    }

    [Fact]
    public async Task HseRemediation_IsOnTimeWhenClosedByItsDeadline()
    {
        db.HseViolations.AddRange(
            Violation("Thiếu dây an toàn", closed: Day(8, 12)),
            Violation("Lan can tạm", closed: Day(8, 16)),
            Violation("Chưa xử lý", closed: null));

        await AssertRecordsAsync("SITE_COMMANDER", "CHT_HSE_COMPLIANCE", ("Thiếu dây an toàn", 1), ("Lan can tạm", 0), ("Chưa xử lý", 0));

        HseViolation Violation(string category, DateTime? closed) => new()
        {
            OperationalProjectId = project.Id,
            Code = category,
            OfflineClientId = category,
            Category = category,
            ResponsibleSiteUserId = UserId("SITE_COMMANDER"),
            ConfirmedAt = Day(8, 10),
            RemediationDeadline = Day(8, 15),
            ClosedAt = closed,
            Status = closed is null ? HseViolationStatus.Confirmed : HseViolationStatus.Closed,
        };
    }

    [Fact]
    public async Task QualityDossiers_AreDueWhenTheirWorkEndsInThePublishedSchedule()
    {
        var node = new ProjectScheduleNode { Id = Guid.NewGuid(), OperationalProjectId = project.Id };
        db.Add(node);
        db.ProjectScheduleItems.AddRange(
            Item(1, ProjectScheduleRevisionStatus.Published, new(2026, 7, 31)),
            Item(2, ProjectScheduleRevisionStatus.Published, new(2026, 8, 14)),
            Item(3, ProjectScheduleRevisionStatus.Draft, new(2026, 9, 14)));
        db.QaQcDossiers.AddRange(
            Dossier("Nghiệm thu móng", Day(8, 14)),
            Dossier("Nghiệm thu cột", Day(8, 15)));

        await AssertRecordsAsync("SITE_QAQC", "QAQC_QUALITY_DOSSIER", ("Nghiệm thu móng", 1), ("Nghiệm thu cột", 0));

        ProjectScheduleItem Item(int version, ProjectScheduleRevisionStatus status, DateOnly end) => new()
        {
            Revision = new ProjectScheduleRevision { OperationalProjectId = project.Id, Version = version, Status = status },
            Node = node,
            WbsCode = "1.1",
            Title = "Móng",
            PlannedEnd = end,
        };
        QaQcDossier Dossier(string title, DateTime submitted) => new()
        {
            OperationalProjectId = project.Id,
            Code = title,
            Title = title,
            ProjectScheduleNode = node,
            CreatedByUserId = UserId("SITE_QAQC"),
            SubmittedAt = submitted,
        };
    }

    [Fact]
    public async Task QuantityClaims_FollowTheirPaymentMilestoneAndTheirReviewTime()
    {
        var milestone = new ContractPaymentMilestone { ContractId = 1, Name = "Đợt 2", DueDate = Day(8, 20) };
        db.Add(milestone);
        await db.SaveChangesAsync();
        db.ConstructionQsBatches.AddRange(
            Batch("Khối lượng đợt 2", ConstructionQsDirection.Upstream, Day(8, 21), null),
            Batch("Thầu phụ thép", ConstructionQsDirection.Downstream, Day(8, 1), Day(8, 5)));

        // Two approvals: the dispatch date and the PM approval count, not the CM check.
        var dispatched = Batch("Đợt PM duyệt đã gửi", ConstructionQsDirection.Upstream, Day(8, 25), Day(8, 26));
        Approve(dispatched, "[]", "QsOwnerDispatchRecorded", Day(8, 19));
        var subcontractor = Batch("Thầu phụ bê tông", ConstructionQsDirection.Downstream, Day(8, 1), Day(8, 3));
        Approve(subcontractor, "[]", "QsPmApproved", Day(8, 8));
        // Approved before dispatch was recorded: the later recording is not when it was sent.
        var legacy = Batch("Đợt duyệt luồng cũ", ConstructionQsDirection.Upstream, Day(8, 18), Day(8, 19));
        Approve(legacy, null, "QsOwnerDispatchRecorded", Day(8, 28));
        db.ConstructionQsBatches.AddRange(dispatched, subcontractor, legacy);

        await AssertRecordsAsync("SITE_QS", "SITEQS_OWNER_QS_ON_TIME",
            ("Khối lượng đợt 2", 0), ("Đợt PM duyệt đã gửi", 1), ("Đợt duyệt luồng cũ", 1));
        await AssertRecordsAsync("SITE_QS", "SITEQS_SUBCONTRACTOR_REVIEW", ("Thầu phụ thép", 4), ("Thầu phụ bê tông", 7));

        void Approve(ConstructionQsBatch batch, string? steps, string state, DateTime at)
        {
            batch.Status = ConstructionReviewStatus.CmApproved;
            batch.ApprovalStepsJson = steps;
            batch.ApprovalHistoryJson = JsonSerializer.Serialize(
                new[] { new ResourceApprovalHistoryItem(UserId("SITE_QS"), state, null, at) },
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
        }

        ConstructionQsBatch Batch(string name, ConstructionQsDirection direction, DateTime submitted, DateTime? reviewed) => new()
        {
            OperationalProjectId = project.Id,
            Code = name,
            Description = name,
            Direction = direction,
            ContractPaymentMilestoneId = direction == ConstructionQsDirection.Upstream ? milestone.Id : null,
            CreatedByUserId = UserId("SITE_QS"),
            SubmittedAt = submitted,
            CmReviewedAt = reviewed,
        };
    }

    [Fact]
    public async Task Permits_MeasureDeadlineFirstSubmissionAndStoredOriginal()
    {
        var clean = Permit("fire", issued: Day(8, 10));
        var returned = Permit("construction", issued: Day(8, 18));
        returned.History.Add(new PermitChecklistHistory { ToStatus = PermitStatus.NeedMoreDocs, Action = "status", ChangedByUserId = UserId("LEGAL_OFFICER") });
        db.AddRange(clean, returned);
        await db.SaveChangesAsync();
        db.ProjectDocuments.Add(new ProjectDocument
        {
            OperationalProjectId = project.Id,
            SourceEntityType = nameof(PermitChecklistItem),
            SourceSlot = "issuedPermit",
            SourceRecordId = returned.Id,
            DriveFileId = "drive-1",
            LocalPath = "permits/gpxd.pdf",
            OriginalFileName = "gpxd.pdf",
        });

        await AssertRecordsAsync("LEGAL_OFFICER", "LEGAL_PERMIT_ON_TIME", "Code", ("fire", 1), ("construction", 0));
        await AssertRecordsAsync("LEGAL_OFFICER", "LEGAL_FIRST_SUBMISSION", "Code", ("fire", 1), ("construction", 0));
        await AssertRecordsAsync("LEGAL_OFFICER", "LEGAL_ORIGINALS_SCANNED", "Code", ("fire", 0), ("construction", 1));

        PermitChecklistItem Permit(string type, DateTime issued) => new()
        {
            OperationalProjectId = project.Id,
            PermitTypeCode = type,
            OwnerUserId = UserId("LEGAL_OFFICER"),
            TargetDeadline = Day(8, 15),
            IssuedAt = issued,
            Status = PermitStatus.Issued,
        };
    }

    [Fact]
    public async Task KpiLocks_AreOnTimeWhenThePreviousMonthIsLockedByTheConfiguredDay()
    {
        db.KpiPeriods.AddRange(
            new KpiPeriod { Year = 2026, Month = 7, UserId = UserId("HR"), LockedAt = Day(8, 5) },
            new KpiPeriod { Year = 2026, Month = 7, UserId = UserId("BGD"), LockedAt = Day(8, 6) });

        await AssertRecordsAsync("HR", "HR_KPI_LOCK_ON_TIME", ("HR Tester", 1), ("BGD Tester", 0));
    }

    [Fact]
    public async Task FirstPassDrawings_OnlyCountRevisionsCausedByTheDesigner()
    {
        var approvedBefore = Drawing(3, "Mặt đứng");
        approvedBefore.ApprovedAt = Day(7, 18);
        db.BasicDesignDocs.AddRange(Drawing(1, "Mặt bằng"), Drawing(2, "Mặt cắt"), approvedBefore);
        db.DrawingRevisions.AddRange(Revision(1, "client-request"), Revision(2, "internal-error"));

        await AssertRecordsAsync("ARCHITECT", "DESIGN_FIRST_PASS", ("Mặt bằng", 1), ("Mặt cắt", 0));

        BasicDesignDoc Drawing(int id, string title) => new()
        {
            Id = id,
            DesignProjectId = design.Id,
            DisciplineCode = "architecture",
            DocumentCode = $"KT-0{id}",
            Title = title,
            OwnerUserId = UserId("ARCHITECT"),
            Status = BasicDesignDocStatus.InternallyApproved,
            ApprovedAt = Day(8, 18),
            UpdatedAt = Day(8, 18),
        };
        static DrawingRevision Revision(int drawing, string reason) => new()
        {
            TargetType = DrawingRevisionTargetType.BasicDesignDoc,
            TargetId = drawing,
            RevisionNumber = 1,
            ReasonCode = reason,
        };
    }

    [Fact]
    public async Task TenderWinRate_IncludesQuotesTheCustomerDecided()
    {
        var opportunity = new Opportunity { Name = "Showroom Minh Long", CustomerId = project.CustomerId };
        db.Quotes.AddRange(
            Quote("BG-1", QuoteStatus.CustomerApproved),
            Quote("BG-2", QuoteStatus.Rejected),
            Quote("BG-3", QuoteStatus.SentToCustomer),
            Quote("BG-4", QuoteStatus.Expired),
            StandaloneLost());

        Quote StandaloneLost()
        {
            var standalone = Quote("BG-FILE-LOST", QuoteStatus.Rejected);
            standalone.Method = QuoteMethod.File;
            standalone.Opportunity = null;
            return standalone;
        }

        await AssertRecordsAsync("TENDER_QS", "TENDER_WIN_RATE", "Code", ("BG-1", 1), ("BG-2", 0), ("BG-FILE-LOST", 0));

        Quote Quote(string code, QuoteStatus status) => new()
        {
            Code = code,
            Opportunity = opportunity,
            CustomerId = project.CustomerId,
            OwnerUserId = UserId("TENDER_QS"),
            Status = status,
            ClosedAt = status == QuoteStatus.SentToCustomer ? null : Day(8, 9),
        };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellingLastSignedContractRemovesQuoteFromOpenKpiButKeepsLockedEvidence(bool locked)
    {
        var userId = UserId("TENDER_QS");
        var quote = new Quote
        {
            Code = "BG-REOPEN",
            CustomerId = project.CustomerId,
            OwnerUserId = userId,
            Method = QuoteMethod.File,
            Status = QuoteStatus.CustomerApproved,
            ClosedAt = Day(8, 9),
            ValidUntil = DateTime.UtcNow.AddDays(10),
        };
        var contract = new Contract
        {
            ContractNumber = "KPI-CONTRACT",
            CustomerId = project.CustomerId,
            Quote = quote,
            Status = ContractStatus.Signed,
            SignedDate = Day(8, 9),
        };
        db.Contracts.Add(contract);
        await AssertRecordsAsync("TENDER_QS", "TENDER_WIN_RATE", "Code", ("BG-REOPEN", 1));
        if (locked)
        {
            var period = await db.KpiPeriods.SingleAsync(item => item.Year == 2026 && item.Month == 8 && item.UserId == userId);
            period.LockedAt = Day(9, 1);
            await db.SaveChangesAsync();
        }

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var current = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{contract.Id}"));
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/contracts/{contract.Id}/cancel-signed")
        {
            Content = JsonContent.Create(new
            {
                reason = "Customer cancelled the contract.",
                rowVersion = current.GetProperty("rowVersion").GetString(),
            }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        (await Client.SendAsync(request)).EnsureSuccessStatusCode();

        if (!locked)
        {
            await AssertRecordsAsync("TENDER_QS", "TENDER_WIN_RATE", "Code");
            return;
        }
        var dashboard = await ReadJsonAsync(await Client.GetAsync($"/api/kpi/dashboard?year=2026&month=8&userId={userId}"));
        Score(dashboard, "TENDER_WIN_RATE").GetProperty("evidenceJson").GetString().Should().Contain("BG-REOPEN");
    }

    private int UserId(string role) => db.Users
        .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[role]).Select(user => user.Id).Single();

    private Task AssertRecordsAsync(string role, string indicator, params (string Name, int Value)[] expected) =>
        AssertRecordsAsync(role, indicator, "Name", expected);

    /// <summary>Calculates the person's month and compares the records the indicator shows as evidence.</summary>
    private async Task AssertRecordsAsync(string role, string indicator, string label, params (string Name, int Value)[] expected)
    {
        await db.SaveChangesAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
        var response = await CalculateAsync(Client, 2026, 8, UserId(role));
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
        using var evidence = JsonDocument.Parse(
            Score(await ReadJsonAsync(response), indicator).GetProperty("evidenceJson").GetString()!);
        evidence.RootElement.GetProperty("Records").EnumerateArray()
            .Select(item => (item.GetProperty(label).GetString(), (int)item.GetProperty("Value").GetDecimal()))
            .Should().BeEquivalentTo(expected);
    }

    private static DateTime Day(int month, int day) => new(2026, month, day, 3, 0, 0, DateTimeKind.Utc);

    private ConstructionTask Task(string name, DateOnly due, DateOnly? done, int? owner = null) => new()
    {
        DesignProjectId = design.Id,
        OperationalProjectId = design.OperationalProjectId!.Value,
        TaskCode = name,
        Name = name,
        PlannedStart = new DateOnly(2026, 8, 1),
        PlannedEnd = due,
        ActualEnd = done,
        OwnerUserId = owner ?? UserId("SITE_COMMANDER"),
    };

    private static PunchItem Punch(string title, DesignProject project, int assignee, int days) => new()
    {
        DesignProject = project,
        OperationalProject = project.OperationalProject!,
        PunchCode = title,
        Title = title,
        AssigneeUserId = assignee,
        Status = PunchStatus.Verified,
        CreatedAt = Day(8, 10),
        VerifiedAt = Day(8, 10 + days),
    };
}
