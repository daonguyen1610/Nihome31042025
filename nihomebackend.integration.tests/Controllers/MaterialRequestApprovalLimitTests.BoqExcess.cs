using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>#740: a request over the remaining BOQ quantity is split; the excess waits for a variation order.</summary>
public sealed partial class MaterialRequestApprovalLimitTests
{
    [Fact]
    public async Task ARequestOverTheBoq_IsSplitOnceTheSubmitterConfirmsTheNumbers()
    {
        // Between the sent part and the whole request: the PM can approve only if the sent part is valued alone.
        (await AdminSetsLimitAsync(1_100m * UnitPrice)).StatusCode.Should().Be(HttpStatusCode.OK);
        var fixture = await SeedProjectAsync();
        var draft = await DraftRequestAsync(fixture, 1_200m);
        var path = $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests";

        var rows = await ReadJsonAsync(await Client.GetAsync($"{path}/{Id(draft)}/boq-excess"));
        var row = rows.EnumerateArray().Single();
        row.GetProperty("sent").GetDecimal().Should().Be(1_000m);
        row.GetProperty("waiting").GetDecimal().Should().Be(200m);

        foreach (var confirmed in new decimal?[] { null, 400m })
        {
            using var refused = await SubmitExcessAsync(fixture, draft, confirmed);
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(refused);
            body.GetProperty("code").GetString().Should().Be(BoqExcess.ConfirmRequiredCode);
            body.GetProperty("params").GetProperty("rows")[0].GetProperty("sent").GetDecimal().Should().Be(1_000m);
        }
        (await StatusAsync(Id(draft))).Should().Be(MaterialRequestStatus.Draft);
        (await ProjectRequestsAsync(fixture)).Should().ContainSingle();

        using var submitted = await SubmitExcessAsync(fixture, draft, 1_000m);
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        var sent = await ReadJsonAsync(submitted);
        sent.GetProperty("status").GetString().Should().Be("PendingSiteCheck");
        sent.GetProperty("lines")[0].GetProperty("requestedQuantity").GetDecimal().Should().Be(1_000m);
        sent.GetProperty("requestedAmount").GetDecimal().Should().Be(1_000m * UnitPrice);

        var waiting = (await ProjectRequestsAsync(fixture)).Single(x => x.Id != Id(draft));
        waiting.Status.Should().Be(MaterialRequestStatus.Draft);
        waiting.Lines.Single().RequestedQuantity.Should().Be(200m);
        var waitingDetail = await DetailAsync("PROCUREMENT", fixture, waiting.Id);
        waitingDetail.GetProperty("waitingForVariation").GetBoolean().Should().BeTrue();
        waitingDetail.GetProperty("waitingSourceCode").GetString().Should().Be(sent.GetProperty("code").GetString());

        var told = await RedAsync(waiting.Id);
        var (pm, commander) = await WithDbAsync(async db =>
            (await PendingApprovalFixture.UserIdAsync(db, "PM"), await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER")));
        told.Should().Contain([pm, commander, fixture.ProcurementUserId]).And.OnlyHaveUniqueItems();
        (await WithDbAsync(db => db.Notifications.AsNoTracking()
            .Where(x => x.TemplateCode == BoqLimitNotices.OrangeTemplate && x.RefEntityId == fixture.BoqLineId)
            .Select(x => x.UserId).ToListAsync())).Should().NotIntersectWith(told);

        // Nothing is left: the waiting request stays a draft, asks for no approver and repeats no notice.
        await LoginAsync("PROCUREMENT");
        var again = waitingDetail;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var held = await SubmitExcessAsync(fixture, again, 0m, withApprovers: false);
            held.StatusCode.Should().Be(HttpStatusCode.OK, await held.Content.ReadAsStringAsync());
            again = await ReadJsonAsync(held);
            again.GetProperty("status").GetString().Should().Be("Draft");
            again.GetProperty("waitingForVariation").GetBoolean().Should().BeTrue();
        }
        (await ProjectRequestsAsync(fixture)).Should().HaveCount(2);
        (await RedAsync(waiting.Id)).Should().BeEquivalentTo(told);
    }

    [Fact]
    public async Task ReturnedSiteMaterialRequest_KeepsItsProposalWhenResubmittedAndSplit()
    {
        (await AdminSetsLimitAsync(HighLimit)).StatusCode.Should().Be(HttpStatusCode.OK);
        try
        {
            var fixture = await SeedProjectAsync();
            var draft = await DraftRequestAsync(fixture, 900m);
            using var submitted = await SubmitAsync(fixture, draft);
            submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
            var pending = await ReadJsonAsync(submitted);
            var proposalId = await WithDbAsync(async db =>
            {
                var proposal = new ConstructionResourceRequest
                {
                    Lines = [new ConstructionResourceRequestLine { ProjectBoqLineId = fixture.BoqLineId, Quantity = 900m, Unit = "tấn" }],
                    OperationalProjectId = fixture.ProjectId,
                    Code = "RR-SPLIT-SOURCE",
                    Type = ConstructionResourceType.Material,
                    Status = ConstructionReviewStatus.MaterialRequestSubmitted,
                    HandoffEntityType = "MaterialRequest",
                    HandoffEntityId = Id(draft),
                    WbsCode = "Materials",
                    Reason = "Site request",
                    NeedByDate = DateTime.UtcNow.AddDays(30),
                    CreatedByUserId = fixture.ProcurementUserId,
                };
                db.ConstructionResourceRequests.Add(proposal);
                await db.SaveChangesAsync();
                return proposal.Id;
            });
            var path = $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{Id(draft)}";
            await LoginAsync("SITE_COMMANDER");
            using var returned = await PostAsync($"{path}/site-check",
                new { approved = false, reason = "Recheck the quantity", rowVersion = Version(pending) });
            returned.StatusCode.Should().Be(HttpStatusCode.OK, await returned.Content.ReadAsStringAsync());

            await LoginAsync("PROCUREMENT");
            using var update = new HttpRequestMessage(HttpMethod.Put, path)
            {
                Content = JsonContent.Create(new
                {
                    responsibleSiteUserId = fixture.ProcurementUserId,
                    assignedProcurementUserId = fixture.ProcurementUserId,
                    requiredAt = DateTime.UtcNow.AddDays(30),
                    rowVersion = Version(await ReadJsonAsync(returned)),
                    lines = new[] { new { projectBoqLineId = fixture.BoqLineId, requestedQuantity = 1_200m } },
                }),
            };
            update.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var updated = await Client.SendAsync(update);
            updated.StatusCode.Should().Be(HttpStatusCode.OK, await updated.Content.ReadAsStringAsync());
            using var resubmitted = await SubmitExcessAsync(fixture, await ReadJsonAsync(updated), 1_000m);
            resubmitted.StatusCode.Should().Be(HttpStatusCode.OK, await resubmitted.Content.ReadAsStringAsync());
            var waiting = (await ProjectRequestsAsync(fixture)).Single(request => request.Id != Id(draft));
            waiting.Lines.Single().RequestedQuantity.Should().Be(200m);

            var hidden = await DetailAsync("PROCUREMENT", fixture, waiting.Id);
            hidden.GetProperty("fromSiteProposal").GetBoolean().Should().BeTrue();
            hidden.GetProperty("siteProposalId").ValueKind.Should().Be(JsonValueKind.Null);
            var visible = await DetailAsync("SUPER_ADMIN", fixture, waiting.Id);
            visible.GetProperty("siteProposalId").GetInt32().Should().Be(proposalId);
            visible.GetProperty("siteProposalCode").GetString().Should().Be("RR-SPLIT-SOURCE");

            await WithDbAsync(async db =>
            {
                var line = await db.ProjectBoqLines.SingleAsync(x => x.Id == fixture.BoqLineId);
                line.ApprovedQuantity = 1_200m;
                await db.SaveChangesAsync();
            });
            await LoginAsync("PROCUREMENT");
            using var submittedSplit = await SubmitExcessAsync(fixture, hidden, confirmedSent: null);
            submittedSplit.StatusCode.Should().Be(HttpStatusCode.OK, await submittedSplit.Content.ReadAsStringAsync());
            var split = await ReadJsonAsync(submittedSplit);
            split.GetProperty("status").GetString().Should().Be("PendingSiteCheck");
            split.GetProperty("waitingForVariation").GetBoolean().Should().BeFalse();
            (await DetailAsync("SUPER_ADMIN", fixture, waiting.Id))
                .GetProperty("siteProposalId").GetInt32().Should().Be(proposalId);
        }
        finally
        {
            await AdminSetsLimitAsync(null);
        }
    }

    [Fact]
    public async Task OnlyTheLineOverTheBoq_IsSplit()
    {
        (await AdminSetsLimitAsync(HighLimit)).StatusCode.Should().Be(HttpStatusCode.OK);
        var fixture = await SeedProjectAsync();
        var pipeId = await WithDbAsync(async db =>
        {
            var steel = await db.ProjectBoqLines.SingleAsync(x => x.Id == fixture.BoqLineId);
            var pipe = new ProjectBoqLine
            {
                ProjectBoqRevisionId = steel.ProjectBoqRevisionId,
                ItemCode = "PIPE-740",
                Unit = "m",
                ApprovedQuantity = 10m,
                BudgetUnitPrice = UnitPrice,
            };
            db.ProjectBoqLines.Add(pipe);
            await db.SaveChangesAsync();
            return pipe.Id;
        });
        await LoginAsync("PROCUREMENT");
        var requests = $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests";
        using var created = await PostAsync(requests, new
        {
            responsibleSiteUserId = fixture.ProcurementUserId,
            assignedProcurementUserId = fixture.ProcurementUserId,
            requiredAt = DateTime.UtcNow.AddDays(30),
            lines = new[]
            {
                new { projectBoqLineId = fixture.BoqLineId, requestedQuantity = 500m },
                new { projectBoqLineId = pipeId, requestedQuantity = 15m },
            },
        });
        var draft = await ReadJsonAsync(created);
        var approvers = await WithDbAsync(async db => new[]
        {
            await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER"),
            await PendingApprovalFixture.UserIdAsync(db, "PM"),
        });

        using var submitted = await PostAsync($"{requests}/{Id(draft)}/submit", new
        {
            rowVersion = Version(draft),
            approverUserIds = approvers,
            confirmedBoqSplit = new[] { new { boqLineId = pipeId, sent = 10m } },
        });

        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        var all = await ProjectRequestsAsync(fixture);
        all.Single(x => x.Id == Id(draft)).Lines.Select(x => (x.ProjectBoqLineId, x.RequestedQuantity))
            .Should().BeEquivalentTo([(fixture.BoqLineId, 500m), (pipeId, 10m)]);
        all.Single(x => x.Id != Id(draft)).Lines.Select(x => (x.ProjectBoqLineId, x.RequestedQuantity))
            .Should().Equal((pipeId, 5m));
    }

    [Fact]
    public async Task ABoqLineWithNothingApproved_IsRefusedOnSave()
    {
        var fixture = await SeedProjectAsync();
        await WithDbAsync(async db =>
        {
            (await db.ProjectBoqLines.SingleAsync(x => x.Id == fixture.BoqLineId)).ApprovedQuantity = 0m;
            return await db.SaveChangesAsync();
        });
        await LoginAsync("PROCUREMENT");
        using var created = await PostAsync($"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests", new
        {
            responsibleSiteUserId = fixture.ProcurementUserId,
            assignedProcurementUserId = fixture.ProcurementUserId,
            requiredAt = DateTime.UtcNow.AddDays(30),
            lines = new[] { new { projectBoqLineId = fixture.BoqLineId, requestedQuantity = 1m } },
        });

        created.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await created.Content.ReadAsStringAsync()).Should().Contain(BoqLimitRules.NotSelectableCode);
    }

    private async Task<HttpResponseMessage> SubmitExcessAsync(
        Fixture fixture, JsonElement draft, decimal? confirmedSent, bool withApprovers = true, string? reason = null)
    {
        var approvers = await WithDbAsync(async db => new[]
        {
            await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER"),
            await PendingApprovalFixture.UserIdAsync(db, "PM"),
        });
        return await PostAsync(
            $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{Id(draft)}/submit",
            new
            {
                rowVersion = Version(draft),
                approverUserIds = withApprovers ? approvers : null,
                reason,
                confirmedBoqSplit = confirmedSent is null
                    ? null
                    : new[] { new { boqLineId = fixture.BoqLineId, sent = confirmedSent.Value } },
            });
    }

    private Task<List<MaterialRequest>> ProjectRequestsAsync(Fixture fixture) => WithDbAsync(db => db.MaterialRequests
        .AsNoTracking().Include(x => x.Lines).Where(x => x.OperationalProjectId == fixture.ProjectId).ToListAsync());

    private Task<List<int>> RedAsync(int requestId) => WithDbAsync(db => db.Notifications.AsNoTracking()
        .Where(x => x.TemplateCode == BoqLimitNotices.RedTemplate && x.RefEntityId == requestId)
        .Select(x => x.UserId).ToListAsync());
}
