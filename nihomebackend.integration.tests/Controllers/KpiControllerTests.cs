using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using static NihomeBackend.IntegrationTests.Infrastructure.KpiTestRequests;

namespace NihomeBackend.IntegrationTests.Controllers;

public class KpiControllerTests : IntegrationTestBase
{
    public KpiControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Calculate_UsesVersionedConfigurationEvidenceReviewAndLockedSnapshots()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var saleUserId = await SeedSalesDataAsync();

        var configuration = await ReadJsonAsync(await Client.GetAsync("/api/kpi/configuration"));
        configuration.GetProperty("positions").GetArrayLength().Should().Be(11);
        var sales = Position(configuration, "SALES");
        sales.GetProperty("roleCodes").EnumerateArray().Select(item => item.GetString()).Should().Equal("SALE");
        var eligibleUsers = await ReadJsonAsync(await Client.GetAsync("/api/kpi/eligible-users"));
        eligibleUsers.EnumerateArray().Should().Contain(item =>
            item.GetProperty("userId").GetInt32() == saleUserId &&
            item.GetProperty("positionCode").GetString() == "SALES");
        eligibleUsers.EnumerateArray().Should().NotContain(item =>
            item.GetProperty("roleCode").GetString() == "SUPER_ADMIN" ||
            item.GetProperty("roleCode").GetString() == "WAREHOUSE");

        var invalidWeight = await Client.PutAsJsonAsync($"/api/kpi/positions/{sales.GetProperty("id").GetInt32()}",
            PositionBody(sales, new Dictionary<string, IndicatorChange> { ["SALES_REVENUE"] = new(Weight: 0.7m) }));
        invalidWeight.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(invalidWeight)).GetProperty("code").GetString().Should().Be("KPI_WEIGHT_TOTAL_INVALID");

        using var firstCalculate = await CalculateAsync(Client, 2026, 8, saleUserId);
        firstCalculate.EnsureSuccessStatusCode();
        var firstDashboard = await ReadJsonAsync(firstCalculate);
        var conversion = Score(firstDashboard, "SALES_CONVERSION");
        conversion.GetProperty("rawValue").GetDecimal().Should().Be(50m);
        conversion.GetProperty("numerator").GetDecimal().Should().Be(1m);
        conversion.GetProperty("denominator").GetDecimal().Should().Be(2m);
        // Seeded targets are empty: the value is measured but not scored until the administrator sets one.
        conversion.GetProperty("status").GetString().Should().Be("MissingConfiguration");
        conversion.GetProperty("evidenceJson").GetString().Should().Contain("Records").And.Contain("TARGET_REQUIRED");
        Score(firstDashboard, "SALES_REVENUE").GetProperty("status").GetString().Should().Be("MissingConfiguration");
        firstDashboard.GetProperty("lockBlockers").EnumerateArray().Select(item => item.GetString())
            .Should().Contain("KPI_LOCK_MISSING_CONFIGURATION");
        var period = await WithDbAsync(db => db.KpiPeriods.AsNoTracking()
            .SingleAsync(item => item.Year == 2026 && item.Month == 8 && item.UserId == saleUserId));
        period.PeriodStartUtc.Should().Be(new DateTime(2026, 7, 31, 17, 0, 0, DateTimeKind.Utc));
        period.PeriodEndUtc.Should().Be(new DateTime(2026, 8, 31, 17, 0, 0, DateTimeKind.Utc));

        var updatePosition = await Client.PutAsJsonAsync($"/api/kpi/positions/{sales.GetProperty("id").GetInt32()}",
            PositionBody(sales, new Dictionary<string, IndicatorChange>
            {
                ["SALES_CONVERSION"] = new(Target: 25m),
                ["SALES_REVENUE"] = new(Target: 200_000_000m, Threshold: 60m),
                ["SALES_FIRST_RESPONSE"] = new(Target: 24m),
            }));
        updatePosition.EnsureSuccessStatusCode();
        var updatedSales = await ReadJsonAsync(updatePosition);
        Indicator(updatedSales, "SALES_REVENUE").GetProperty("version").GetInt32()
            .Should().Be(Indicator(sales, "SALES_REVENUE").GetProperty("version").GetInt32() + 1);

        using var recalculatedResponse = await CalculateAsync(Client, 2026, 8, saleUserId);
        recalculatedResponse.EnsureSuccessStatusCode();
        var recalculated = await ReadJsonAsync(recalculatedResponse);
        var revenueScore = Score(recalculated, "SALES_REVENUE");
        revenueScore.GetProperty("rawValue").GetDecimal().Should().Be(100_000_000m);
        revenueScore.GetProperty("score").GetDecimal().Should().Be(50m);
        // 50% against a 25% target scores 200, capped at the configured 120.
        Score(recalculated, "SALES_CONVERSION").GetProperty("score").GetDecimal().Should().Be(120m);
        // 2 hours against 24 (0 points at 48) is also capped.
        Score(recalculated, "SALES_FIRST_RESPONSE").GetProperty("score").GetDecimal().Should().Be(120m);
        recalculated.GetProperty("quantitativeScore").GetDecimal().Should().Be(92m);
        recalculated.GetProperty("quantitativeSharePercent").GetInt32().Should().Be(70);
        recalculated.GetProperty("totalScore").ValueKind.Should().Be(JsonValueKind.Null);
        recalculated.GetProperty("lockBlockers").EnumerateArray().Select(item => item.GetString())
            .Should().Equal("KPI_LOCK_REVIEW_MISSING");

        async Task ValidateProcurementAndMaterialMetricsAsync()
        {
            await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
            var users = await WithDbAsync(async db =>
            {
                var procurementUserId = await db.Users
                    .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PROCUREMENT"])
                    .Select(user => user.Id).SingleAsync();
                var pmUserId = await db.Users
                    .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
                    .Select(user => user.Id).SingleAsync();
                var tenderUserId = await db.Users
                    .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["TENDER_QS"])
                    .Select(user => user.Id).SingleAsync();
                var siteCommanderUserId = await db.Users
                    .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SITE_COMMANDER"])
                    .Select(user => user.Id).SingleAsync();
                var customer = new Customer { Type = CustomerType.Company, Name = "KPI Procurement Customer", SourceCode = "referral" };
                var vendor = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = $"KPI-{Guid.NewGuid():N}"[..20], CompanyName = "KPI Supplier", VendorType = VendorType.Supplier, CreatedByUserId = procurementUserId };
                db.AddRange(customer, vendor);
                await db.SaveChangesAsync();
                var project = new OperationalProject { Code = $"PJ-KPI-PROC-{Guid.NewGuid():N}"[..32], Name = "KPI Procurement", CustomerId = customer.Id, ProjectManagerUserId = pmUserId };
                db.OperationalProjects.Add(project);
                await db.SaveChangesAsync();
                var tender = new Tender
                {
                    Code = $"TD-KPI-{Guid.NewGuid():N}"[..24],
                    Name = "KPI Tender",
                    CustomerId = customer.Id,
                    OperationalProjectId = project.Id,
                    SubmissionDeadline = new DateTime(2026, 7, 1),
                    InvitationReceivedAt = new DateTime(2026, 6, 1),
                    InvitationSource = "Cổng đấu thầu quốc gia",
                    InvitationReceivedByUserId = tenderUserId,
                    PreparerUserId = tenderUserId,
                    Status = TenderStatus.Won,
                    ClosedAt = new DateTime(2026, 8, 25, 0, 0, 0, DateTimeKind.Utc),
                };
                db.Tenders.Add(tender);
                await db.SaveChangesAsync();
                var estimate = new TenderEstimateRevision
                {
                    TenderId = tender.Id,
                    VersionNumber = 1,
                    Status = TenderEstimateRevisionStatus.Approved,
                    Currency = "VND",
                    CostSubtotal = 10_000m,
                    BidSubtotal = 11_000m,
                    GrandBidTotal = 11_000m,
                    SourceFileName = "kpi.xlsx",
                    SourceSha256 = new string('a', 64),
                    ImportedByUserId = tenderUserId,
                    ImportedAt = new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc),
                    ApprovedByUserId = pmUserId,
                    ApprovedAt = new DateTime(2026, 7, 2, 0, 0, 0, DateTimeKind.Utc),
                };
                db.TenderEstimateRevisions.Add(estimate);
                await db.SaveChangesAsync();
                var roleGroupId = await db.RoleGroups.Where(item => item.IsActive)
                    .OrderBy(item => item.Id).Select(item => item.Id).FirstAsync();
                var financeReview = new DepartmentWorkPackage
                {
                    Code = $"WP-KPI-{Guid.NewGuid():N}"[..20].ToUpperInvariant(),
                    Kind = WorkPackageKind.Project,
                    Purpose = WorkPackagePurpose.FinanceTenderReview,
                    Name = "KPI tender finance review",
                    OperationalProjectId = project.Id,
                    SourceTenderId = tender.Id,
                    DepartmentRoleGroupId = roleGroupId,
                    LeadUserId = pmUserId,
                    Status = WorkPackageStatus.Completed,
                    CreatedByUserId = pmUserId,
                    UpdatedByUserId = pmUserId,
                    FinanceReview = new DepartmentFinanceReview
                    {
                        Status = FinanceReviewStatus.Approved,
                        CreatedByUserId = pmUserId,
                        UpdatedByUserId = pmUserId,
                    },
                };
                db.DepartmentWorkPackages.Add(financeReview);
                await db.SaveChangesAsync();
                db.TenderSubmissions.Add(new TenderSubmission
                {
                    TenderId = tender.Id,
                    Sequence = 1,
                    SubmittedAt = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc),
                    SubmittedByUserId = tenderUserId,
                    ApprovedEstimateRevisionId = estimate.Id,
                    FinanceReviewWorkPackageId = financeReview.Id,
                    SubmissionChannel = "Cổng đấu thầu quốc gia",
                });
                await db.SaveChangesAsync();
                var waitingTender = new Tender
                {
                    Code = $"TD-KPI-WAIT-{Guid.NewGuid():N}"[..28],
                    Name = "KPI Tender Awaiting Result",
                    CustomerId = customer.Id,
                    OperationalProjectId = project.Id,
                    InvitationReceivedAt = new DateTime(2026, 7, 1),
                    InvitationSource = "Email khách hàng",
                    InvitationReceivedByUserId = tenderUserId,
                    SubmissionDeadline = new DateTime(2026, 8, 20),
                    PreparerUserId = tenderUserId,
                    Status = TenderStatus.Submitted,
                };
                db.Tenders.Add(waitingTender);
                await db.SaveChangesAsync();
                var waitingEstimate = new TenderEstimateRevision
                {
                    TenderId = waitingTender.Id,
                    VersionNumber = 1,
                    Status = TenderEstimateRevisionStatus.Approved,
                    Currency = "VND",
                    SourceFileName = "waiting.xlsx",
                    SourceSha256 = new string('b', 64),
                    ImportedByUserId = tenderUserId,
                    ImportedAt = new DateTime(2026, 8, 2, 0, 0, 0, DateTimeKind.Utc),
                };
                var waitingFinance = new DepartmentWorkPackage
                {
                    Code = $"WP-KPI-W-{Guid.NewGuid():N}"[..20].ToUpperInvariant(),
                    Kind = WorkPackageKind.Project,
                    Purpose = WorkPackagePurpose.FinanceTenderReview,
                    Name = "KPI waiting tender finance review",
                    OperationalProjectId = project.Id,
                    SourceTenderId = waitingTender.Id,
                    DepartmentRoleGroupId = roleGroupId,
                    LeadUserId = pmUserId,
                    Status = WorkPackageStatus.Completed,
                    CreatedByUserId = pmUserId,
                    UpdatedByUserId = pmUserId,
                    FinanceReview = new DepartmentFinanceReview
                    {
                        Status = FinanceReviewStatus.Approved,
                        CreatedByUserId = pmUserId,
                        UpdatedByUserId = pmUserId,
                    },
                };
                db.AddRange(waitingEstimate, waitingFinance);
                await db.SaveChangesAsync();
                db.TenderSubmissions.Add(new TenderSubmission
                {
                    TenderId = waitingTender.Id,
                    Sequence = 1,
                    SubmittedAt = new DateTime(2026, 8, 2, 0, 0, 0, DateTimeKind.Utc),
                    SubmittedByUserId = tenderUserId,
                    ApprovedEstimateRevisionId = waitingEstimate.Id,
                    FinanceReviewWorkPackageId = waitingFinance.Id,
                    SubmissionChannel = "Email",
                });
                await db.SaveChangesAsync();
                var boq = new ProjectBoqRevision
                {
                    OperationalProjectId = project.Id,
                    RevisionNumber = 1,
                    Status = ProjectBoqRevisionStatus.Approved,
                    Currency = "VND",
                    CostTotal = 10_000m,
                    PreparedByUserId = procurementUserId,
                    ApprovedByUserId = pmUserId,
                    ApprovedAt = new DateTime(2026, 7, 25, 0, 0, 0, DateTimeKind.Utc),
                    SourceTenderEstimateRevisionId = estimate.Id,
                    Lines = [new ProjectBoqLine { ItemCode = "MAT-1", Description = "Material", Unit = "kg", ApprovedQuantity = 100m, BudgetUnitPrice = 100m, Amount = 10_000m }],
                };
                db.ProjectBoqRevisions.Add(boq);
                await db.SaveChangesAsync();
                project.FinalProjectBoqRevisionId = boq.Id;
                project.Status = OperationalProjectStatus.Completed;
                project.CompletedAt = new DateTime(2026, 8, 28, 0, 0, 0, DateTimeKind.Utc);
                var contract = new Contract
                {
                    ContractNumber = $"HD-KPI-PROC-{Guid.NewGuid():N}"[..30],
                    CustomerId = customer.Id,
                    VendorId = vendor.Id,
                    OperationalProjectId = project.Id,
                    Direction = ContractDirection.Downstream,
                    Type = ContractType.Supply,
                    Status = ContractStatus.Signed,
                    SignedDate = new DateTime(2026, 8, 5, 0, 0, 0, DateTimeKind.Utc),
                    Value = 9_000m,
                };
                db.Contracts.Add(contract);
                await db.SaveChangesAsync();
                db.ContractLines.Add(new ContractLine { ContractId = contract.Id, ProjectBoqLineId = boq.Lines[0].Id, ProcurementOwnerUserId = procurementUserId, Quantity = 100m, NegotiatedUnitPrice = 90m });
                db.MaterialRequests.Add(new MaterialRequest
                {
                    OperationalProjectId = project.Id,
                    Code = "MR-KPI-1",
                    SiteRequesterUserId = pmUserId,
                    ResponsibleSiteUserId = siteCommanderUserId,
                    AssignedProcurementUserId = procurementUserId,
                    RequiredAt = new DateTime(2026, 8, 10, 0, 0, 0, DateTimeKind.Utc),
                    Status = MaterialRequestStatus.Fulfilled,
                    ApprovedAt = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc),
                    FulfilledAt = new DateTime(2026, 8, 2, 0, 0, 0, DateTimeKind.Utc),
                    Lines = [new MaterialRequestLine { ProjectBoqLineId = boq.Lines[0].Id, RequestedQuantity = 100m }],
                });
                db.WarehouseIssues.Add(new WarehouseIssue
                {
                    OperationalProjectId = project.Id,
                    Code = "WI-KPI-0",
                    ResponsibleSiteUserId = pmUserId,
                    IssuedByUserId = procurementUserId,
                    IssuedAt = new DateTime(2026, 7, 28, 0, 0, 0, DateTimeKind.Utc),
                    PostedAt = new DateTime(2026, 7, 28, 1, 0, 0, DateTimeKind.Utc),
                    PostedByUserId = procurementUserId,
                    Status = WarehouseLedgerStatus.Posted,
                    Lines = [new WarehouseIssueLine { ProjectBoqLineId = boq.Lines[0].Id, IssuedQuantity = 60m }],
                });
                db.WarehouseIssues.Add(new WarehouseIssue
                {
                    OperationalProjectId = project.Id,
                    Code = "WI-KPI-1",
                    ResponsibleSiteUserId = siteCommanderUserId,
                    IssuedByUserId = procurementUserId,
                    IssuedAt = new DateTime(2026, 8, 8, 0, 0, 0, DateTimeKind.Utc),
                    PostedAt = new DateTime(2026, 8, 8, 1, 0, 0, DateTimeKind.Utc),
                    PostedByUserId = procurementUserId,
                    Status = WarehouseLedgerStatus.Posted,
                    Lines = [new WarehouseIssueLine { ProjectBoqLineId = boq.Lines[0].Id, IssuedQuantity = 60m }],
                });
                db.VendorRatings.Add(new VendorRating
                {
                    OperationalProjectId = project.Id,
                    ContractId = contract.Id,
                    VendorId = vendor.Id,
                    VersionNumber = 1,
                    Status = VendorRatingStatus.Approved,
                    ProcurementOwnerUserId = procurementUserId,
                    QualityScore = 80m,
                    ScheduleScore = 80m,
                    CostScore = 80m,
                    HseScore = 80m,
                    OverallScore = 80m,
                    PreparedByUserId = procurementUserId,
                    ApprovedByUserId = pmUserId,
                    ApprovedAt = new DateTime(2026, 8, 20, 0, 0, 0, DateTimeKind.Utc),
                });
                var targets = new Dictionary<string, decimal>
                {
                    ["PROCUREMENT_COST"] = 10m,
                    ["PROCUREMENT_ON_TIME"] = 48m,
                    ["PROCUREMENT_VENDOR_RATING"] = 80m,
                    ["SITE_MATERIAL_WASTE"] = 20m,
                    ["TENDER_ESTIMATE_ACCURACY"] = 100m,
                };
                foreach (var definition in await db.KpiDefinitions.Where(item => targets.Keys.Contains(item.Code)).ToListAsync())
                    definition.TargetValue = targets[definition.Code];
                await db.SaveChangesAsync();
                return new { procurementUserId, siteCommanderUserId, tenderUserId };
            });

            using var procurementResponse = await SendWithIdempotencyAsync(HttpMethod.Post, "/api/kpi/calculate", new { year = 2026, month = 8, userId = users.procurementUserId });
            procurementResponse.EnsureSuccessStatusCode();
            var procurement = await ReadJsonAsync(procurementResponse);
            var procurementScores = procurement.GetProperty("scores").EnumerateArray().ToList();
            procurementScores.Single(item => item.GetProperty("code").GetString() == "PROCUREMENT_COST").GetProperty("score").GetDecimal().Should().Be(100m);
            procurementScores.Single(item => item.GetProperty("code").GetString() == "PROCUREMENT_ON_TIME").GetProperty("rawValue").GetDecimal().Should().Be(24m);
            procurementScores.Single(item => item.GetProperty("code").GetString() == "PROCUREMENT_VENDOR_RATING").GetProperty("score").GetDecimal().Should().Be(100m);

            using var siteResponse = await SendWithIdempotencyAsync(HttpMethod.Post, "/api/kpi/calculate", new { year = 2026, month = 8, userId = users.siteCommanderUserId });
            siteResponse.EnsureSuccessStatusCode();
            var site = await ReadJsonAsync(siteResponse);
            var wasteScore = site.GetProperty("scores").EnumerateArray().Single(item => item.GetProperty("code").GetString() == "SITE_MATERIAL_WASTE");
            // 60 in July and 60 in August against an allowance of 100 for the whole project.
            wasteScore.GetProperty("rawValue").GetDecimal().Should().Be(20m);
            wasteScore.GetProperty("score").GetDecimal().Should().Be(100m);

            using var tenderResponse = await SendWithIdempotencyAsync(HttpMethod.Post, "/api/kpi/calculate", new { year = 2026, month = 8, userId = users.tenderUserId });
            tenderResponse.EnsureSuccessStatusCode();
            var tenderDashboard = await ReadJsonAsync(tenderResponse);
            var accuracy = tenderDashboard.GetProperty("scores").EnumerateArray().Single(item => item.GetProperty("code").GetString() == "TENDER_ESTIMATE_ACCURACY");
            accuracy.GetProperty("score").GetDecimal().Should().Be(100m);
            var winRate = tenderDashboard.GetProperty("scores").EnumerateArray()
                .Single(item => item.GetProperty("code").GetString() == "TENDER_WIN_RATE");
            // One won, one still waiting for a result: the undecided one is not a loss.
            winRate.GetProperty("rawValue").GetDecimal().Should().Be(100m);
        }
        await ValidateProcurementAndMaterialMetricsAsync();
        (await WithDbAsync(db => db.Notifications.CountAsync(item =>
            item.UserId == saleUserId && item.Module == "analytics.kpi" &&
            item.RefEntityType == "KpiPeriod"))).Should().Be(1);

        // The head of Kinh doanh scores the manager part; heads have no lock permission.
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var headView = await ReadJsonAsync(await Client.GetAsync($"/api/kpi/dashboard?year=2026&month=8&userId={saleUserId}"));
        headView.GetProperty("canReview").GetBoolean().Should().BeTrue();
        headView.GetProperty("criteria").GetArrayLength().Should().Be(5);
        var reviewed = await Client.PutAsJsonAsync("/api/kpi/periods/2026/8/review", ReviewBody(configuration, saleUserId, 80m));
        reviewed.EnsureSuccessStatusCode();
        var reviewedBody = await ReadJsonAsync(reviewed);
        reviewedBody.GetProperty("managerScore").GetDecimal().Should().Be(80m);
        reviewedBody.GetProperty("totalScore").GetDecimal().Should().Be(88.4m);
        reviewedBody.GetProperty("lockBlockers").GetArrayLength().Should().Be(0);
        (await Client.PostAsJsonAsync("/api/kpi/periods/2026/8/lock", new
        {
            userId = saleUserId,
            note = "Chốt KPI tháng 8",
            rowVersion = reviewedBody.GetProperty("periodRowVersion").GetString(),
        })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "HR"));
        var locked = await Client.PostAsJsonAsync("/api/kpi/periods/2026/8/lock", new
        {
            userId = saleUserId,
            note = "Chốt KPI tháng 8",
            rowVersion = reviewedBody.GetProperty("periodRowVersion").GetString(),
        });
        locked.EnsureSuccessStatusCode();
        var lockedBody = await ReadJsonAsync(locked);
        lockedBody.GetProperty("periodStatus").GetString().Should().Be("Locked");
        lockedBody.GetProperty("lockNote").GetString().Should().Be("Chốt KPI tháng 8");
        lockedBody.GetProperty("lockedByName").GetString().Should().NotBeNullOrWhiteSpace();

        // Later configuration changes reach open months only; the locked month keeps its snapshot and share.
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var newerTarget = await Client.PutAsJsonAsync($"/api/kpi/positions/{sales.GetProperty("id").GetInt32()}",
            PositionBody(updatedSales, new Dictionary<string, IndicatorChange>
            {
                ["SALES_REVENUE"] = new(Target: 50_000_000m, Threshold: 30m),
            }));
        newerTarget.EnsureSuccessStatusCode();
        var settings = (await ReadJsonAsync(await Client.GetAsync("/api/kpi/configuration"))).GetProperty("settings");
        (await Client.PutAsJsonAsync("/api/kpi/settings", SettingsBody(settings, share: 60))).EnsureSuccessStatusCode();
        var lockedDashboard = await ReadJsonAsync(await Client.GetAsync(
            $"/api/kpi/dashboard?year=2026&month=8&userId={saleUserId}"));
        var lockedRevenue = Score(lockedDashboard, "SALES_REVENUE");
        lockedRevenue.GetProperty("targetValue").GetDecimal().Should().Be(200_000_000m);
        lockedRevenue.GetProperty("weight").GetDecimal().Should().Be(0.4m);
        lockedRevenue.GetProperty("minimumAcceptableScore").GetDecimal().Should().Be(60m);
        lockedRevenue.GetProperty("definitionVersion").GetInt32()
            .Should().Be(Indicator(updatedSales, "SALES_REVENUE").GetProperty("version").GetInt32());
        lockedDashboard.GetProperty("quantitativeSharePercent").GetInt32().Should().Be(70);
        lockedDashboard.GetProperty("totalScore").GetDecimal().Should().Be(88.4m);

        var export = await Client.GetAsync($"/api/kpi/export?year=2026&month=8&userId={saleUserId}");
        export.EnsureSuccessStatusCode();
        export.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        (await export.Content.ReadAsStringAsync()).Should().Contain("SALES_CONVERSION").And.Contain("88.4");

        using var blockedRecalculation = await CalculateAsync(Client, 2026, 8, saleUserId);
        blockedRecalculation.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(blockedRecalculation)).GetProperty("code").GetString().Should().Be("KPI_PERIOD_LOCKED");
        (await WithDbAsync(db => db.KpiScoreSnapshots.CountAsync(item =>
            item.KpiPeriod.Year == 2026 && item.KpiPeriod.Month == 8 && item.UserId == saleUserId)))
            .Should().Be(3);

        // An open month of the same person follows the new share at once.
        using var september = await CalculateAsync(Client, 2026, 9, saleUserId);
        september.EnsureSuccessStatusCode();
        (await ReadJsonAsync(september)).GetProperty("quantitativeSharePercent").GetInt32().Should().Be(60);
        settings = (await ReadJsonAsync(await Client.GetAsync("/api/kpi/configuration"))).GetProperty("settings");
        (await Client.PutAsJsonAsync("/api/kpi/settings", SettingsBody(settings, share: 70))).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Dashboard_OtherUserRequiresViewAll()
    {
        var saleUserId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SALE"])
            .Select(user => user.Id)
            .SingleAsync());
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));

        (await Client.GetAsync($"/api/kpi/dashboard?year=2026&month=8&userId={saleUserId + 1}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Calculate_DesignAndSiteMetrics_UsesOperationalSourcesAndKeepsMissingSourcesExplicit()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var users = await WithDbAsync(async db =>
        {
            var designUserId = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["ARCHITECT"])
                .Select(user => user.Id).SingleAsync();
            var pmUserId = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
                .Select(user => user.Id).SingleAsync();
            var qaqcUserId = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SITE_QAQC"])
                .Select(user => user.Id).SingleAsync();
            var customer = new Customer { Type = CustomerType.Individual, Name = "KPI Project Customer", SourceCode = "marketing" };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            var project = new OperationalProject { Code = $"PJ-KPI-{Guid.NewGuid():N}"[..24], Name = "KPI Project", CustomerId = customer.Id, ProjectManagerUserId = pmUserId };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            var designProject = new DesignProject
            {
                OperationalProjectId = project.Id,
                ProjectCode = $"DP-KPI-{Guid.NewGuid():N}"[..24],
                Name = "KPI Design",
                CustomerId = customer.Id,
                StartDate = new DateTime(2026, 8, 1),
                Deadline = new DateTime(2026, 9, 30),
                ProjectManagerUserId = pmUserId,
                DesignLeadUserId = designUserId,
            };
            var designMember = new OperationalProjectMember { OperationalProjectId = project.Id, UserId = designUserId, Position = "Designer", StartedAt = DateTime.UtcNow, CreatedByUserId = pmUserId, UpdatedByUserId = pmUserId };
            db.AddRange(designProject, designMember);
            await db.SaveChangesAsync();
            var phase = new DesignSchedulePhase { OperationalProjectId = project.Id, DesignProjectId = designProject.Id, Code = DesignSchedulePhaseCode.Concept, PlannedStart = new DateOnly(2026, 8, 1), PlannedEnd = new DateOnly(2026, 8, 20), ActualStart = new DateOnly(2026, 8, 1), ActualEnd = new DateOnly(2026, 8, 19), Status = DesignScheduleStatus.Completed, Weight = 100, CreatedByUserId = pmUserId, UpdatedByUserId = pmUserId };
            db.DesignSchedulePhases.Add(phase);
            await db.SaveChangesAsync();
            db.DesignScheduleTasks.Add(new DesignScheduleTask { OperationalProjectId = project.Id, DesignProjectId = designProject.Id, PhaseId = phase.Id, Code = "KPI-DES-1", Name = "Issue drawing", DepartmentCode = "design", AssigneeMemberId = designMember.Id, PlannedStart = new DateOnly(2026, 8, 1), PlannedEnd = new DateOnly(2026, 8, 15), ActualStart = new DateOnly(2026, 8, 1), ActualEnd = new DateOnly(2026, 8, 14), Status = DesignScheduleStatus.Completed, Weight = 100, CreatedByUserId = pmUserId, UpdatedByUserId = pmUserId });
            var basicDoc = new BasicDesignDoc { DesignProjectId = designProject.Id, DisciplineCode = "architecture", DocumentCode = "KPI-BD-1", Title = "First pass", OwnerUserId = designUserId, Status = BasicDesignDocStatus.InternallyApproved, ApprovedAt = new DateTime(2026, 8, 18, 0, 0, 0, DateTimeKind.Utc), CreatedAt = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc), UpdatedAt = new DateTime(2026, 8, 18, 0, 0, 0, DateTimeKind.Utc) };
            db.BasicDesignDocs.Add(basicDoc);
            await db.SaveChangesAsync();
            db.ConstructionTasks.Add(new ConstructionTask { DesignProjectId = designProject.Id, OperationalProjectId = project.Id, TaskCode = "KPI-SITE-1", Name = "Site work", PlannedStart = new DateOnly(2026, 8, 1), PlannedEnd = new DateOnly(2026, 8, 10), ActualStart = new DateOnly(2026, 8, 1), ActualEnd = new DateOnly(2026, 8, 11), OwnerUserId = pmUserId, Status = ConstructionTaskStatus.Completed, ProgressPercent = 100 });
            db.CmProgressSnapshots.Add(new CmProgressSnapshot { OperationalProjectId = project.Id, Baseline = new CmScheduleBaseline { OperationalProjectId = project.Id }, AsOfDate = new DateOnly(2026, 8, 28), PlanPercent = 60m, ActualPercent = 50m });
            // The customer changed the brief: not the designer's error.
            db.DrawingRevisions.Add(new DrawingRevision { TargetType = DrawingRevisionTargetType.BasicDesignDoc, TargetId = basicDoc.Id, RevisionNumber = 1, ReasonCode = "client-request", Note = "Khách đổi mặt bằng tầng 2", CreatedByUserId = pmUserId });
            db.PunchItems.Add(new PunchItem { CreatedAt = new DateTime(2026, 8, 16, 0, 0, 0, DateTimeKind.Utc), DesignProjectId = designProject.Id, OperationalProjectId = project.Id, PunchCode = "KPI-P-1", Title = "Design error", RootCause = PunchRootCause.Design, ResponsibleDesignUserId = designUserId, RootCauseConfirmedAt = new DateTime(2026, 8, 21, 0, 0, 0, DateTimeKind.Utc), RootCauseConfirmedByUserId = pmUserId, Status = PunchStatus.Verified, VerifiedAt = new DateTime(2026, 8, 21, 0, 0, 0, DateTimeKind.Utc), VerifiedByUserId = pmUserId });
            db.AcceptanceRecords.Add(new AcceptanceRecord { DesignProjectId = designProject.Id, AcceptanceCode = "KPI-ACC-1", Title = "First acceptance", AcceptanceDate = new DateOnly(2026, 8, 20), Status = AcceptanceStatus.Approved, ApprovedAt = new DateTime(2026, 8, 20, 0, 0, 0, DateTimeKind.Utc), CreatedByUserId = qaqcUserId, RevisionCount = 0 });
            // Archived after a rework: it would halve the first-pass rate if it still counted (FR-075).
            db.AcceptanceRecords.Add(new AcceptanceRecord { DesignProjectId = designProject.Id, AcceptanceCode = "KPI-ACC-2", Title = "Filed by mistake", AcceptanceDate = new DateOnly(2026, 8, 21), Status = AcceptanceStatus.Approved, ApprovedAt = new DateTime(2026, 8, 21, 0, 0, 0, DateTimeKind.Utc), CreatedByUserId = qaqcUserId, RevisionCount = 1, ArchivedAt = new DateTime(2026, 8, 22, 0, 0, 0, DateTimeKind.Utc) });
            var targets = new Dictionary<string, decimal>
            {
                ["DESIGN_ON_TIME"] = 100m,
                ["DESIGN_FIRST_PASS"] = 100m,
                ["DESIGN_SITE_ERRORS"] = 1m,
                ["SITE_PROGRESS"] = 10m,
                ["PM_PUNCH_CLOSE_DAYS"] = 5m,
                ["SITE_FIRST_ACCEPTANCE"] = 100m,
            };
            foreach (var definition in await db.KpiDefinitions.Where(item => targets.Keys.Contains(item.Code)).ToListAsync())
                definition.TargetValue = targets[definition.Code];
            await db.SaveChangesAsync();
            return new { designUserId, pmUserId, qaqcUserId };
        });

        using var designResponse = await SendWithIdempotencyAsync(HttpMethod.Post, "/api/kpi/calculate", new { year = 2026, month = 8, userId = users.designUserId });
        designResponse.EnsureSuccessStatusCode();
        var design = await ReadJsonAsync(designResponse);
        design.GetProperty("scores").EnumerateArray().Single(item => item.GetProperty("code").GetString() == "DESIGN_ON_TIME").GetProperty("score").GetDecimal().Should().Be(100m);
        design.GetProperty("scores").EnumerateArray().Single(item => item.GetProperty("code").GetString() == "DESIGN_FIRST_PASS").GetProperty("score").GetDecimal().Should().Be(100m);
        var designErrors = design.GetProperty("scores").EnumerateArray().Single(item => item.GetProperty("code").GetString() == "DESIGN_SITE_ERRORS");
        designErrors.GetProperty("status").GetString().Should().Be("Available");
        designErrors.GetProperty("rawValue").GetDecimal().Should().Be(1m);

        using var siteResponse = await SendWithIdempotencyAsync(HttpMethod.Post, "/api/kpi/calculate", new { year = 2026, month = 8, userId = users.pmUserId });
        siteResponse.EnsureSuccessStatusCode();
        var site = await ReadJsonAsync(siteResponse);
        // S-curve: planned 60%, actual 50%.
        Score(site, "SITE_PROGRESS").GetProperty("rawValue").GetDecimal().Should().Be(10m);
        Score(site, "SITE_PROGRESS").GetProperty("score").GetDecimal().Should().Be(100m);
        Score(site, "PM_PUNCH_CLOSE_DAYS").GetProperty("rawValue").GetDecimal().Should().Be(5m);
        // Indicators without a source stay visible and their weight goes to the indicators that have data.
        Score(site, "PM_COST_VS_BUDGET").GetProperty("status").GetString().Should().Be("SourceUnavailable");
        site.GetProperty("scores").EnumerateArray().Where(item => item.GetProperty("status").GetString() == "Available")
            .Sum(item => item.GetProperty("effectiveWeight").GetDecimal()).Should().Be(1m);
        site.GetProperty("quantitativeScore").GetDecimal().Should().Be(100m);
        site.GetProperty("totalScore").ValueKind.Should().Be(JsonValueKind.Null);

        using var qaqcResponse = await CalculateAsync(Client, 2026, 8, users.qaqcUserId);
        qaqcResponse.EnsureSuccessStatusCode();
        Score(await ReadJsonAsync(qaqcResponse), "SITE_FIRST_ACCEPTANCE").GetProperty("score").GetDecimal().Should().Be(100m);
    }

    [Fact]
    public async Task Calculate_AccountingCollection_UsesDueMonthAndResponsibleAccountant()
    {
        await AuthTestHelper.AuthenticateAsync(
            Client,
            client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var accountantUserId = await WithDbAsync(async db =>
        {
            (await db.KpiDefinitions.SingleAsync(item => item.Code == "ACCOUNTING_COLLECTION")).TargetValue = 100m;
            var accountantId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["ACCOUNTANT"])
                .Select(user => user.Id)
                .SingleAsync();
            var saleUserId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SALE"])
                .Select(user => user.Id)
                .SingleAsync();
            var customer = new Customer { Type = CustomerType.Individual, Name = "KPI Receivable Customer", SourceCode = "referral" };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            var contract = new Contract
            {
                ContractNumber = $"HD-KPI-AR-{Guid.NewGuid():N}"[..30],
                CustomerId = customer.Id,
                Direction = ContractDirection.Upstream,
                Type = ContractType.Design,
                Status = ContractStatus.InProgress,
                Value = 100_000_000m,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            db.ContractPaymentMilestones.AddRange(
                new ContractPaymentMilestone
                {
                    ContractId = contract.Id,
                    Order = 1,
                    Name = "Paid on time",
                    PercentValue = 50m,
                    DueDate = new DateTime(2026, 8, 15),
                    ActualPaymentDate = new DateTime(2026, 8, 15),
                    ResponsibleAccountantUserId = accountantId,
                    Status = PaymentMilestoneStatus.Paid,
                },
                new ContractPaymentMilestone
                {
                    ContractId = contract.Id,
                    Order = 2,
                    Name = "Overdue unpaid",
                    PercentValue = 40m,
                    DueDate = new DateTime(2026, 8, 20),
                    ResponsibleAccountantUserId = accountantId,
                    Status = PaymentMilestoneStatus.Requested,
                },
                new ContractPaymentMilestone
                {
                    ContractId = contract.Id,
                    Order = 3,
                    Name = "Different owner",
                    PercentValue = 10m,
                    DueDate = new DateTime(2026, 8, 25),
                    ActualPaymentDate = new DateTime(2026, 8, 25),
                    ResponsibleAccountantUserId = saleUserId,
                    Status = PaymentMilestoneStatus.Paid,
                });
            await db.SaveChangesAsync();
            return accountantId;
        });

        using var response = await SendWithIdempotencyAsync(
            HttpMethod.Post,
            "/api/kpi/calculate",
            new { year = 2026, month = 8, userId = accountantUserId });
        response.EnsureSuccessStatusCode();
        var dashboard = await ReadJsonAsync(response);
        var collection = dashboard.GetProperty("scores").EnumerateArray()
            .Single(item => item.GetProperty("code").GetString() == "ACCOUNTING_COLLECTION");
        collection.GetProperty("status").GetString().Should().Be("Available");
        collection.GetProperty("numerator").GetInt32().Should().Be(1);
        collection.GetProperty("denominator").GetInt32().Should().Be(2);
        collection.GetProperty("score").GetDecimal().Should().Be(50m);
    }

    [Fact]
    public async Task Calculate_AccountingPayments_CountsRequestsPaidInTheirRun()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var accountantUserId = await WithDbAsync(async db =>
        {
            (await db.KpiDefinitions.SingleAsync(item => item.Code == "ACCOUNTING_PAYMENT_SPEED")).TargetValue = 100m;
            var accountantId = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["ACCOUNTANT"])
                .Select(user => user.Id).SingleAsync();
            var otherUserId = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SALE"])
                .Select(user => user.Id).SingleAsync();
            var customer = new Customer { Type = CustomerType.Company, Name = "Payment KPI Customer", SourceCode = "referral" };
            var vendor = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = $"KPI-{Guid.NewGuid():N}"[..16], CompanyName = "Payment KPI Vendor", VendorType = VendorType.Supplier };
            db.AddRange(customer, vendor);
            await db.SaveChangesAsync();
            var contract = new Contract
            {
                ContractNumber = $"HD-KPI-PAY-{Guid.NewGuid():N}"[..30],
                CustomerId = customer.Id,
                VendorId = vendor.Id,
                Direction = ContractDirection.Downstream,
                Type = ContractType.Supply,
                Status = ContractStatus.InProgress,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            db.PaymentRequests.AddRange(
                // Checked Thursday 30 July: in the run paid Tuesday 4 August. Paid that day.
                PaidRequest("PAY-KPI-1", "KPI-INV-1", contract.Id, vendor.Id, accountantId,
                    new DateTime(2026, 7, 30, 3, 0, 0, DateTimeKind.Utc), new DateTime(2026, 8, 4, 3, 0, 0, DateTimeKind.Utc)),
                // Checked Saturday 8 August: joins the run paid Tuesday 18 August. Paid a day late.
                PaidRequest("PAY-KPI-2", "KPI-INV-2", contract.Id, vendor.Id, accountantId,
                    new DateTime(2026, 8, 8, 3, 0, 0, DateTimeKind.Utc), new DateTime(2026, 8, 19, 3, 0, 0, DateTimeKind.Utc)),
                // Checked Saturday 29 August: due in September.
                PaidRequest("PAY-KPI-3", "KPI-INV-3", contract.Id, vendor.Id, accountantId,
                    new DateTime(2026, 8, 29, 3, 0, 0, DateTimeKind.Utc), new DateTime(2026, 8, 31, 3, 0, 0, DateTimeKind.Utc)),
                PaidRequest("PAY-KPI-4", "KPI-INV-4", contract.Id, vendor.Id, otherUserId,
                    new DateTime(2026, 8, 3, 3, 0, 0, DateTimeKind.Utc), new DateTime(2026, 8, 11, 3, 0, 0, DateTimeKind.Utc)));
            await db.SaveChangesAsync();
            return accountantId;
        });

        using var response = await SendWithIdempotencyAsync(HttpMethod.Post, "/api/kpi/calculate",
            new { year = 2026, month = 8, userId = accountantUserId });
        response.EnsureSuccessStatusCode();
        var score = (await ReadJsonAsync(response)).GetProperty("scores").EnumerateArray()
            .Single(item => item.GetProperty("code").GetString() == "ACCOUNTING_PAYMENT_SPEED");
        score.GetProperty("status").GetString().Should().Be("Available");
        score.GetProperty("rawValue").GetDecimal().Should().Be(50m);
        score.GetProperty("score").GetDecimal().Should().Be(50m);
    }

    [Fact]
    public async Task Calculate_AccountingAccuracy_CountsOriginalPostCloseCorrectionOnceAfterReversal()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        var accountantUserId = await WithDbAsync(async db =>
        {
            (await db.KpiDefinitions.SingleAsync(item => item.Code == "ACCOUNTING_ACCURACY")).TargetValue = 1m;
            var accountantId = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["ACCOUNTANT"])
                .Select(user => user.Id).SingleAsync();
            var otherUserId = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SALE"])
                .Select(user => user.Id).SingleAsync();
            var pmId = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
                .Select(user => user.Id).SingleAsync();
            var customer = new Customer { Type = CustomerType.Company, Name = "Correction KPI Customer", SourceCode = "referral" };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-KPI-AC-{Guid.NewGuid():N}"[..30],
                Name = "Correction KPI Project",
                CustomerId = customer.Id,
                ProjectManagerUserId = pmId,
            };
            var accountingPeriod = new AccountingPeriod
            {
                Year = 2031,
                Month = 6,
                PeriodStartUtc = new DateTime(2031, 5, 31, 17, 0, 0, DateTimeKind.Utc),
                PeriodEndUtc = new DateTime(2031, 6, 30, 17, 0, 0, DateTimeKind.Utc),
                Status = AccountingPeriodStatus.Closed,
                ClosedAt = new DateTime(2031, 7, 2),
                CloseReason = "June close",
            };
            db.AddRange(project, accountingPeriod);
            await db.SaveChangesAsync();
            var original = Correction("AC-KPI-1", project.Id, accountingPeriod.Id, accountantId,
                AccountingCorrectionStatus.Reversed, new DateTime(2026, 7, 31, 17, 0, 0, DateTimeKind.Utc));
            var differentOwner = Correction("AC-KPI-2", project.Id, accountingPeriod.Id, otherUserId,
                AccountingCorrectionStatus.Approved, new DateTime(2026, 8, 5, 0, 0, 0, DateTimeKind.Utc));
            var endBoundary = Correction("AC-KPI-3", project.Id, accountingPeriod.Id, accountantId,
                AccountingCorrectionStatus.Approved, new DateTime(2026, 8, 31, 17, 0, 0, DateTimeKind.Utc));
            db.AddRange(original, differentOwner, endBoundary);
            await db.SaveChangesAsync();
            db.AccountingCorrections.Add(new AccountingCorrection
            {
                Code = "AC-KPI-REV",
                OperationalProjectId = project.Id,
                AccountingPeriodId = accountingPeriod.Id,
                SourceEntityType = nameof(Contract),
                SourceEntityId = 1,
                ReasonCode = "REVERSAL",
                OriginalValue = 90m,
                CorrectedValue = 100m,
                ResponsibleAccountantUserId = accountantId,
                RecordedByUserId = accountantId,
                Status = AccountingCorrectionStatus.Approved,
                ApprovedAt = new DateTime(2026, 8, 10, 0, 0, 0, DateTimeKind.Utc),
                ReversalOfCorrectionId = original.Id,
            });
            await db.SaveChangesAsync();
            return accountantId;
        });

        using var response = await SendWithIdempotencyAsync(HttpMethod.Post, "/api/kpi/calculate",
            new { year = 2026, month = 8, userId = accountantUserId });
        response.EnsureSuccessStatusCode();
        var score = (await ReadJsonAsync(response)).GetProperty("scores").EnumerateArray()
            .Single(item => item.GetProperty("code").GetString() == "ACCOUNTING_ACCURACY");
        score.GetProperty("status").GetString().Should().Be("Available");
        score.GetProperty("rawValue").GetDecimal().Should().Be(1m);
        score.GetProperty("score").GetDecimal().Should().Be(100m);
    }

    private static PaymentRequest PaidRequest(
        string code,
        string invoice,
        int contractId,
        int vendorId,
        int accountantId,
        DateTime validatedAt,
        DateTime paidAt) => new()
        {
            Code = code,
            ContractId = contractId,
            VendorId = vendorId,
            SupplierInvoiceNumber = invoice,
            InvoiceDate = DateOnly.FromDateTime(validatedAt),
            InvoiceAmount = 100m,
            Status = PaymentRequestStatus.Paid,
            ReceivedAt = validatedAt.AddDays(-1),
            ValidatedAt = validatedAt,
            AssignedAccountantUserId = accountantId,
            PaidAt = paidAt,
            PaidByUserId = accountantId,
            CreatedByUserId = accountantId,
        };

    private static AccountingCorrection Correction(
        string code,
        int projectId,
        int periodId,
        int accountantId,
        AccountingCorrectionStatus status,
        DateTime approvedAt) => new()
        {
            Code = code,
            OperationalProjectId = projectId,
            AccountingPeriodId = periodId,
            SourceEntityType = nameof(Contract),
            SourceEntityId = 1,
            ReasonCode = "AMOUNT_ERROR",
            OriginalValue = 100m,
            CorrectedValue = 90m,
            ResponsibleAccountantUserId = accountantId,
            RecordedByUserId = accountantId,
            Status = status,
            ApprovedAt = approvedAt,
        };

    private async Task<int> SeedSalesDataAsync()
    {
        return await WithDbAsync(async db =>
        {
            var saleUserId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SALE"])
                .Select(user => user.Id)
                .SingleAsync();
            var customer = new Customer
            {
                Type = CustomerType.Individual,
                Name = "KPI Customer",
                SourceCode = "marketing",
                OwnerUserId = saleUserId,
            };
            db.Customers.Add(customer);
            db.Leads.AddRange(
                new Lead
                {
                    Name = "Converted KPI Lead",
                    SourceCode = "marketing",
                    OwnerUserId = saleUserId,
                    Status = LeadStatus.Converted,
                    ConvertedAt = new DateTime(2026, 8, 15, 1, 0, 0, DateTimeKind.Utc),
                    CreatedAt = new DateTime(2026, 8, 1, 1, 0, 0, DateTimeKind.Utc),
                },
                new Lead
                {
                    Name = "Open KPI Lead",
                    SourceCode = "marketing",
                    OwnerUserId = saleUserId,
                    Status = LeadStatus.Contacted,
                    CreatedAt = new DateTime(2026, 8, 2, 1, 0, 0, DateTimeKind.Utc),
                },
                new Lead
                {
                    Name = "Next local month KPI Lead",
                    SourceCode = "marketing",
                    OwnerUserId = saleUserId,
                    Status = LeadStatus.Converted,
                    ConvertedAt = new DateTime(2026, 8, 31, 17, 0, 0, DateTimeKind.Utc),
                    CreatedAt = new DateTime(2026, 8, 31, 17, 0, 0, DateTimeKind.Utc),
                });
            await db.SaveChangesAsync();
            var scoreableLeads = await db.Leads
                .Where(item => item.OwnerUserId == saleUserId &&
                    item.CreatedAt >= new DateTime(2026, 7, 31, 17, 0, 0, DateTimeKind.Utc) &&
                    item.CreatedAt < new DateTime(2026, 8, 31, 17, 0, 0, DateTimeKind.Utc))
                .ToListAsync();
            foreach (var lead in scoreableLeads)
            {
                db.LeadActivities.Add(new LeadActivity
                {
                    LeadId = lead.Id,
                    Type = LeadActivityType.Call,
                    Content = "KPI response",
                    CreatedByUserId = saleUserId,
                    CreatedAt = lead.CreatedAt.AddHours(2),
                });
            }
            await db.SaveChangesAsync();
            var vendor = new Vendor
            {
                ApprovedAt = DateTime.UtcNow,
                VendorCode = $"KPI-{Guid.NewGuid():N}"[..20],
                CompanyName = "KPI downstream vendor",
                VendorType = VendorType.SubContractor,
                CreatedByUserId = saleUserId,
            };
            db.Vendors.Add(vendor);
            await db.SaveChangesAsync();
            var closedAt = new DateTime(2026, 8, 20, 1, 0, 0, DateTimeKind.Utc);
            var won = new Opportunity { Name = "Nhà xưởng Tân Phát giai đoạn 2", CustomerId = customer.Id, OwnerUserId = saleUserId, Stage = OpportunityStage.Won, ClosedAt = closedAt };
            db.Opportunities.AddRange(won,
                new Opportunity { Name = "Showroom Minh Long", CustomerId = customer.Id, OwnerUserId = saleUserId, Stage = OpportunityStage.Lost, ClosedAt = closedAt },
                new Opportunity { Name = "Văn phòng Hòa Bình", CustomerId = customer.Id, OwnerUserId = saleUserId, Stage = OpportunityStage.Negotiation });
            await db.SaveChangesAsync();
            var contractOwnerId = await db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
                .Select(user => user.Id).SingleAsync();
            // Revenue belongs to the salesperson of the opportunity, not to whoever manages the contract.
            db.Contracts.AddRange(new Contract
            {
                ContractNumber = $"HD-KPI-{Guid.NewGuid():N}"[..30],
                CustomerId = customer.Id,
                OwnerUserId = contractOwnerId,
                OpportunityId = won.Id,
                Direction = ContractDirection.Upstream,
                Type = ContractType.Design,
                Status = ContractStatus.Signed,
                SignedDate = new DateTime(2026, 8, 20, 1, 0, 0, DateTimeKind.Utc),
                Value = 100_000_000m,
            }, new Contract
            {
                ContractNumber = $"HD-KPI-{Guid.NewGuid():N}"[..30],
                CustomerId = customer.Id,
                VendorId = vendor.Id,
                OwnerUserId = saleUserId,
                Direction = ContractDirection.Downstream,
                Type = ContractType.Subcontract,
                Status = ContractStatus.Signed,
                SignedDate = new DateTime(2026, 8, 21, 1, 0, 0, DateTimeKind.Utc),
                Value = 900_000_000m,
            });
            await db.SaveChangesAsync();
            return saleUserId;
        });
    }

    private async Task<HttpResponseMessage> SendWithIdempotencyAsync(HttpMethod method, string url, object payload)
    {
        using var request = new HttpRequestMessage(method, url)
        {
            Content = JsonContent.Create(payload),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }
}
