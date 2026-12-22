using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// #740: from 95% of a BOQ item the site QS records how much is still needed to finish it. A reminder
/// only. The BOQ holds 100 units.
/// </summary>
public sealed class BoqForecastControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private sealed record Fixture(int ProjectId, int UserId, int RevisionId, int LineId);

    [Fact]
    public async Task TheSiteQs_RecordsFrom95Percent_AndSeesByHowMuchTheItemWillGoOver()
    {
        var fixture = await SeedAsync();
        await UseAsync(fixture.LineId, 94.99m);
        await LoginAsync("SITE_QS");
        await RefusedAsync(await RecordAsync(fixture, 10m, 94.99m), "BOQ_FORECAST_NOT_APPLICABLE");

        await UseAsync(fixture.LineId, 0.01m);
        (await ForecastAsync(fixture, fixture.RevisionId)).GetProperty("due").GetBoolean().Should().BeTrue();
        using var first = await RecordAsync(fixture, 10m, 95m);
        first.StatusCode.Should().Be(HttpStatusCode.Created, await first.Content.ReadAsStringAsync());
        (await ReadJsonAsync(first)).GetProperty("over").GetDecimal().Should().Be(5m);

        using var second = await RecordAsync(fixture, 4m, 95m);
        var forecast = await ReadJsonAsync(second);
        forecast.GetProperty("over").ValueKind.Should().Be(JsonValueKind.Null);
        forecast.GetProperty("due").GetBoolean().Should().BeFalse();

        var history = await ReadJsonAsync(await Client.GetAsync($"{Url(fixture)}/boq-forecasts?itemCode=STEEL"));
        history.EnumerateArray().Select(row => row.GetProperty("quantity").GetDecimal()).Should().Equal(4m, 10m);
    }

    [Fact]
    public async Task AForecast_Lapses_WhenTheItemUsesMoreThanExpected_OrItsBoqChanges()
    {
        var fixture = await SeedAsync();
        await UseAsync(fixture.LineId, 96m);
        await LoginAsync("SITE_QS");
        using (var recorded = await RecordAsync(fixture, 2m, 96m))
            recorded.StatusCode.Should().Be(HttpStatusCode.Created, await recorded.Content.ReadAsStringAsync());
        (await ForecastAsync(fixture, fixture.RevisionId)).GetProperty("due").GetBoolean().Should().BeFalse();

        await UseAsync(fixture.LineId, 3m);
        (await ForecastAsync(fixture, fixture.RevisionId)).GetProperty("due").GetBoolean().Should().BeTrue();

        // A variation order on another item leaves this one's forecast alone.
        using (var again = await RecordAsync(fixture, 1m, 99m))
            again.StatusCode.Should().Be(HttpStatusCode.Created, await again.Content.ReadAsStringAsync());
        var (unchanged, _) = await ReviseAsync(fixture, steel: 100m, sand: 20m);
        (await ForecastAsync(fixture, unchanged)).GetProperty("due").GetBoolean().Should().BeFalse();

        // A variation order on this item hides the request until it reaches 95% of the new quantity.
        var (raised, raisedLine) = await ReviseAsync(fixture, steel: 110m, sand: 20m);
        var hidden = await ForecastAsync(fixture, raised);
        hidden.GetProperty("applies").GetBoolean().Should().BeFalse();
        hidden.GetProperty("latest").GetProperty("quantity").GetDecimal().Should().Be(1m);
        await UseAsync(raisedLine, 5.5m);
        (await ForecastAsync(fixture, raised)).GetProperty("due").GetBoolean().Should().BeTrue();

        // A page left open on the old figures is refused and told where the BOQ is now.
        using var stale = await RecordAsync(fixture, 7m, 99m);
        var problem = await ReadJsonAsync(stale);
        problem.GetProperty("code").GetString().Should().Be("BOQ_FORECAST_STALE");
        problem.GetProperty("params").GetProperty("used").GetDecimal().Should().Be(104.5m);
        problem.GetProperty("params").GetProperty("approved").GetDecimal().Should().Be(110m);
        problem.GetProperty("params").GetProperty("revisionId").GetInt32().Should().Be(raised);
    }

    [Fact]
    public async Task OnlyAHolderOfThePermission_OnAnOpenProjectTheyCanSee_Records()
    {
        var fixture = await SeedAsync();
        await UseAsync(fixture.LineId, 96m);
        foreach (var role in new[] { "SITE_COMMANDER", "PROCUREMENT", "PM" })
        {
            await LoginAsync(role);
            using var refused = await RecordAsync(fixture, 1m, 96m);
            refused.StatusCode.Should().Be(HttpStatusCode.Forbidden, role);
        }

        await LoginAsync("SALE");
        using (var hidden = await Client.GetAsync($"{Url(fixture)}/boq-forecasts?itemCode=STEEL"))
            hidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("SITE_QS");
        var other = await SeedAsync(withSiteQs: false);
        using (var missing = await RecordAsync(other, 1m, 0m))
            missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await RefusedAsync(await RecordAsync(fixture, null, 96m), "BOQ_FORECAST_QUANTITY_INVALID");
        await RefusedAsync(await RecordAsync(fixture, -1m, 96m), "BOQ_FORECAST_QUANTITY_INVALID");
        await RefusedAsync(await RecordAsync(fixture, 0.0000001m, 96m), "BOQ_FORECAST_QUANTITY_INVALID");

        // The same request sent twice records once.
        var key = Guid.NewGuid().ToString();
        using (var sent = await RecordAsync(fixture, 0m, 96m, key))
            sent.StatusCode.Should().Be(HttpStatusCode.Created, await sent.Content.ReadAsStringAsync());
        using (var replayed = await RecordAsync(fixture, 0m, 96m, key))
            replayed.StatusCode.Should().Be(HttpStatusCode.Created, await replayed.Content.ReadAsStringAsync());
        (await CountAsync(fixture.ProjectId)).Should().Be(1);

        // Someone who has left the project gets no cached answer either.
        await EndSiteQsAsync(fixture.ProjectId, DateTime.UtcNow.AddSeconds(-1));
        using (var gone = await RecordAsync(fixture, 0m, 96m, key))
            gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await EndSiteQsAsync(fixture.ProjectId, null);

        await LoginAsync("SUPER_ADMIN");
        var impact = await ReadJsonAsync(await Client.GetAsync(
            $"/api/operational-projects/{fixture.ProjectId}/deletion-impact"));
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "operations.boqForecasts");

        await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(x => x.Id == fixture.ProjectId);
            project.Status = OperationalProjectStatus.Completed;
            await db.SaveChangesAsync();
        });
        await LoginAsync("SITE_QS");
        await RefusedAsync(await RecordAsync(fixture, 1m, 96m), "PROCUREMENT_PROJECT_CLOSED");
        (await CountAsync(fixture.ProjectId)).Should().Be(1);
    }

    [Fact]
    public async Task TheFiguresSeen_TheItem_AndTheRange_AreChecked()
    {
        var fixture = await SeedAsync();
        await UseAsync(fixture.LineId, 96m);
        await LoginAsync("SITE_QS");
        await RefusedAsync(await RecordAsync(fixture, 1m, 96m, itemCode: "GONE"), "BOQ_FORECAST_LINE_NOT_CURRENT");
        await RefusedAsync(await RecordAsync(fixture, 1m, 96m, unit: "kg"), "BOQ_FORECAST_STALE");
        await RefusedAsync(await RecordAsync(fixture, 1m, 96.001m), "BOQ_FORECAST_STALE");
        await RefusedAsync(await RecordAsync(fixture, 1_000_000_000_000m, 96m), "BOQ_FORECAST_QUANTITY_INVALID");
        using (var largest = await RecordAsync(fixture, 999_999_999_999.999999m, 96.0005m))
            largest.StatusCode.Should().Be(HttpStatusCode.Created, await largest.Content.ReadAsStringAsync());

        var other = await SeedAsync(withSiteQs: false);
        using (var hidden = await Client.GetAsync($"{Url(other)}/boq-forecasts?itemCode=STEEL"))
            hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // A closed project asks for nothing and keeps its history readable.
        await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(x => x.Id == fixture.ProjectId);
            project.Status = OperationalProjectStatus.Cancelled;
            await db.SaveChangesAsync();
        });
        (await ForecastAsync(fixture, fixture.RevisionId)).GetProperty("applies").GetBoolean().Should().BeFalse();
        var history = await ReadJsonAsync(await Client.GetAsync($"{Url(fixture)}/boq-forecasts?itemCode=STEEL"));
        history.GetArrayLength().Should().Be(1);
    }

    private Task EndSiteQsAsync(int projectId, DateTime? endedAt) => WithDbAsync(async db =>
    {
        var siteQs = await PendingApprovalFixture.UserIdAsync(db, "SITE_QS");
        var member = await db.OperationalProjectMembers.SingleAsync(
            x => x.OperationalProjectId == projectId && x.UserId == siteQs);
        member.EndedAt = endedAt;
        return await db.SaveChangesAsync();
    });

    private static string Url(Fixture fixture) => $"/api/operational-projects/{fixture.ProjectId}/procurement";

    private async Task<HttpResponseMessage> RecordAsync(
        Fixture fixture, decimal? quantity, decimal seenUsed, string? key = null,
        string itemCode = "STEEL", string unit = "tấn")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Url(fixture)}/boq-forecasts")
        {
            Content = JsonContent.Create(new
            {
                itemCode,
                quantity,
                seenUsed,
                seenApproved = 100m,
                seenUnit = unit,
            }),
        };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private async Task RefusedAsync(HttpResponseMessage response, string code)
    {
        using (response)
        {
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
            (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be(code);
        }
    }

    private async Task<JsonElement> ForecastAsync(Fixture fixture, int revisionId)
    {
        var boq = await ReadJsonAsync(await Client.GetAsync($"{Url(fixture)}/boq-revisions/{revisionId}"));
        return boq.GetProperty("lines").EnumerateArray()
            .Single(line => line.GetProperty("itemCode").GetString() == "STEEL").GetProperty("forecast").Clone();
    }

    private Task<int> CountAsync(int projectId) => WithDbAsync(db =>
        db.ProjectBoqForecasts.CountAsync(x => x.OperationalProjectId == projectId));

    /// <summary>A sent material request is what makes a BOQ line count as used.</summary>
    private Task UseAsync(int lineId, decimal quantity) => WithDbAsync(async db =>
    {
        var line = await db.ProjectBoqLines.Include(x => x.ProjectBoqRevision).SingleAsync(x => x.Id == lineId);
        var userId = line.ProjectBoqRevision.PreparedByUserId;
        db.MaterialRequests.Add(new MaterialRequest
        {
            OperationalProjectId = line.ProjectBoqRevision.OperationalProjectId,
            Code = $"MR-{Guid.NewGuid():N}"[..20],
            Status = MaterialRequestStatus.Submitted,
            SiteRequesterUserId = userId,
            ResponsibleSiteUserId = userId,
            AssignedProcurementUserId = userId,
            RequiredAt = DateTime.UtcNow.AddDays(5),
            Lines = [new MaterialRequestLine { ProjectBoqLineId = lineId, RequestedQuantity = quantity }],
        });
        return await db.SaveChangesAsync();
    });

    private static ProjectBoqLine Line(string code, decimal quantity) => new()
    {
        ItemCode = code,
        Description = code,
        Unit = "tấn",
        ApprovedQuantity = quantity,
    };

    /// <summary>The next approved revision, as an approved variation order leaves it.</summary>
    private Task<(int RevisionId, int SteelLineId)> ReviseAsync(Fixture fixture, decimal steel, decimal sand) =>
        WithDbAsync(async db =>
        {
            var number = await db.ProjectBoqRevisions.CountAsync(x => x.OperationalProjectId == fixture.ProjectId) + 1;
            var revision = new ProjectBoqRevision
            {
                OperationalProjectId = fixture.ProjectId,
                RevisionNumber = number,
                Status = ProjectBoqRevisionStatus.Approved,
                ApprovedAt = DateTime.UtcNow,
                PreparedByUserId = fixture.UserId,
                Lines = [Line("STEEL", steel), Line("SAND", sand)],
            };
            db.ProjectBoqRevisions.Add(revision);
            await db.SaveChangesAsync();
            return (revision.Id, revision.Lines.Single(x => x.ItemCode == "STEEL").Id);
        });

    private Task<Fixture> SeedAsync(bool withSiteQs = true) => WithDbAsync(async db =>
    {
        var pm = await PendingApprovalFixture.UserIdAsync(db, "PM");
        var members = new List<int>
        {
            await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT"),
            await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER"),
        };
        if (withSiteQs) members.Add(await PendingApprovalFixture.UserIdAsync(db, "SITE_QS"));
        var project = new OperationalProject
        {
            Code = $"PJ-FC-{Guid.NewGuid():N}"[..28],
            Name = "Nhà xưởng dự báo",
            Customer = new Customer { Type = CustomerType.Company, Name = "Forecast customer", SourceCode = "referral" },
            ProjectManagerUserId = pm,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        db.OperationalProjectMembers.AddRange(members.Select(id => new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = id,
            Position = "Project team",
            StartedAt = DateTime.UtcNow.AddMinutes(-1),
            CreatedByUserId = pm,
            UpdatedByUserId = pm,
        }));
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = project.Id,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = DateTime.UtcNow.AddMinutes(-5),
            PreparedByUserId = pm,
            Lines = [Line("STEEL", 100m), Line("SAND", 10m)],
        };
        db.ProjectBoqRevisions.Add(revision);
        await db.SaveChangesAsync();
        return new Fixture(project.Id, pm, revision.Id, revision.Lines.Single(x => x.ItemCode == "STEEL").Id);
    });

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }
}
