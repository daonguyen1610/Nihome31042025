using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>Gates 6 and 7 of a project (#529) through the API, with the default role grants.</summary>
public sealed class ProjectClosureControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task PmSubmitsAndPicksTheDirector_DirectorApproves_WarrantyDeadlineIsSet()
    {
        var (projectId, bgdUserId) = await SeedAsync(handedOver: true);
        var path = $"/api/operational-projects/{projectId}/closure";

        // A role without the submit right cannot send the gate.
        await LoginAsync("SALE");
        using (var denied = await PostAsync($"{path}/submit", new { approverUserId = bgdUserId })) denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("PM");
        var state = await ReadJsonAsync(await Client.GetAsync(path));
        state.GetProperty("missing").GetArrayLength().Should().Be(0);
        state.GetProperty("canSubmit").GetBoolean().Should().BeTrue();
        var approvers = await ReadJsonAsync(await Client.GetAsync($"{path}/approvers"));
        approvers.EnumerateArray().Select(x => x.GetProperty("userId").GetInt32()).Should().Contain(bgdUserId);

        var submitted = await ReadJsonAsync(await PostAsync($"{path}/submit", new { approverUserId = bgdUserId, note = "Đã bàn giao đủ." }));
        var gate = submitted.GetProperty("pending");
        gate.GetProperty("approverUserId").GetInt32().Should().Be(bgdUserId);
        using (var twice = await PostAsync($"{path}/submit", new { approverUserId = bgdUserId }))
        {
            twice.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await twice.Content.ReadAsStringAsync()).Should().Contain("CLOSURE_GATE_ALREADY_OPEN");
        }

        // The submitter does not decide their own request.
        var id = gate.GetProperty("id").GetInt32();
        using (var self = await PostAsync($"{path}/{id}/decision", new { approve = true, rowVersion = Version(gate) }))
            self.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.BadRequest);

        await LoginAsync("BGD");
        var approved = await ReadJsonAsync(await PostAsync($"{path}/{id}/decision", new { approve = true, rowVersion = Version(gate) }));
        approved.GetProperty("pending").ValueKind.Should().Be(JsonValueKind.Null);
        var expected = DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(12);
        DateOnly.Parse(approved.GetProperty("warrantyEndsOn").GetString()!).Should().BeOnOrAfter(expected.AddDays(-1)).And.BeOnOrBefore(expected.AddDays(1));
    }

    [Fact]
    public async Task TheEmailsFollowTheSteps_RequestToTheDirector_ThenTheResultToThePm()
    {
        var (projectId, bgdUserId) = await SeedAsync(handedOver: true);
        var path = $"/api/operational-projects/{projectId}/closure";
        var pmUserId = await WithDbAsync(async db => (await db.OperationalProjects.SingleAsync(x => x.Id == projectId)).ProjectManagerUserId!.Value);

        await LoginAsync("PM");
        var gate = (await ReadJsonAsync(await PostAsync($"{path}/submit", new { approverUserId = bgdUserId }))).GetProperty("pending");
        var id = gate.GetProperty("id").GetInt32();
        var request = await WithDbAsync(db => db.ApprovalEmails.AsNoTracking()
            .SingleAsync(x => x.RefEntityType == ProjectClosureEmails.RefType && x.RefEntityId == id && x.ToUserId == bgdUserId));
        request.TemplateCode.Should().Be(ProjectClosureEmails.Requested);
        request.ToUserId.Should().Be(bgdUserId);

        await LoginAsync("BGD");
        (await PostAsync($"{path}/{id}/decision", new { approve = true, rowVersion = Version(gate) })).EnsureSuccessStatusCode();
        var result = await WithDbAsync(db => db.ApprovalEmails.AsNoTracking()
            .SingleAsync(x => x.RefEntityType == ProjectClosureEmails.RefType && x.RefEntityId == id && x.Kind == ApprovalEmail.KindResult && x.ToUserId == pmUserId));
        result.TemplateCode.Should().Be(ProjectClosureEmails.Approved);
        result.ToUserId.Should().Be(pmUserId);
    }

    [Fact]
    public async Task SubmitToALockedApprover_IsRefusedNamingThemAndStoresNothing()
    {
        var (projectId, bgdUserId) = await SeedAsync(handedOver: true);
        var path = $"/api/operational-projects/{projectId}/closure";
        async Task SetActiveAsync(bool active) => await WithDbAsync(async db =>
        {
            (await db.Users.SingleAsync(x => x.Id == bgdUserId)).IsActive = active;
            await db.SaveChangesAsync();
            return true;
        });
        await LoginAsync("PM");
        await SetActiveAsync(false);
        try
        {
            using var refused = await PostAsync($"{path}/submit", new { approverUserId = bgdUserId });

            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(refused);
            body.GetProperty("code").GetString().Should().Be("APPROVAL_RECIPIENT_LOCKED");
            body.GetProperty("people").EnumerateArray().Select(x => x.GetProperty("userId").GetInt32()).Should().Equal(bgdUserId);
            (await WithDbAsync(db => db.ProjectClosureGates.CountAsync(x => x.OperationalProjectId == projectId))).Should().Be(0);
        }
        finally
        {
            await SetActiveAsync(true);
        }
    }

    [Fact]
    public async Task SubmitToAnApproverWithoutAnEmail_IsRefusedNamingThemAndStoresNothing()
    {
        var (projectId, bgdUserId) = await SeedAsync(handedOver: true);
        var path = $"/api/operational-projects/{projectId}/closure";
        var email = await WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(x => x.Id == bgdUserId);
            var old = user.Email;
            user.Email = "";
            await db.SaveChangesAsync();
            return old;
        });
        try
        {
            await LoginAsync("PM");
            using var refused = await PostAsync($"{path}/submit", new { approverUserId = bgdUserId });

            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(refused);
            body.GetProperty("code").GetString().Should().Be("APPROVAL_EMAIL_MISSING");
            body.GetProperty("people").EnumerateArray().Select(x => x.GetProperty("userId").GetInt32()).Should().Equal(bgdUserId);
            (await WithDbAsync(db => db.ProjectClosureGates.CountAsync(x => x.OperationalProjectId == projectId))).Should().Be(0);
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                (await db.Users.SingleAsync(x => x.Id == bgdUserId)).Email = email;
                await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task AnOpenPurchaseContract_BlocksGate6UntilItIsSettled()
    {
        var (projectId, bgdUserId) = await SeedAsync(handedOver: true);
        var number = UniqueSlug("HDM-BG").ToUpperInvariant();
        var contractId = await WithDbAsync(async db =>
        {
            var sale = await db.Contracts.SingleAsync(x => x.OperationalProjectId == projectId);
            var purchase = new Contract
            {
                ContractNumber = number,
                CustomerId = sale.CustomerId,
                OperationalProjectId = projectId,
                Direction = ContractDirection.Downstream,
                Type = ContractType.Supply,
                Status = ContractStatus.InProgress,
            };
            db.Contracts.Add(purchase);
            await db.SaveChangesAsync();
            return purchase.Id;
        });
        var path = $"/api/operational-projects/{projectId}/closure";

        await LoginAsync("PM");
        using (var refused = await PostAsync($"{path}/submit", new { approverUserId = bgdUserId }))
        {
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(refused);
            body.GetProperty("code").GetString().Should().Be("CLOSURE_CONDITIONS_NOT_MET");
            body.GetProperty("missing").EnumerateArray()
                .Should().Contain(item => item.GetProperty("linkUrl").GetString() != null);
        }
        var state = await ReadJsonAsync(await Client.GetAsync(path));
        var row = state.GetProperty("missing").EnumerateArray().Single();
        row.GetProperty("code").GetString().Should().Be("purchaseContractNotSettled");
        row.GetProperty("reference").GetString().Should().Be(number);
        row.GetProperty("linkUrl").GetString().Should().Be($"/admin/contracts/{contractId}");

        await WithDbAsync(async db =>
        {
            (await db.Contracts.SingleAsync(x => x.Id == contractId)).Status = ContractStatus.Settled;
            await db.SaveChangesAsync();
        });
        var submitted = await ReadJsonAsync(await PostAsync($"{path}/submit", new { approverUserId = bgdUserId }));
        var gate = submitted.GetProperty("pending");

        await LoginAsync("BGD");
        var approved = await ReadJsonAsync(await PostAsync(
            $"{path}/{gate.GetProperty("id").GetInt32()}/decision", new { approve = true, rowVersion = Version(gate) }));
        approved.GetProperty("pending").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task SubmitWithMissingHandover_IsRefusedAndNamesNothingPending()
    {
        var (projectId, bgdUserId) = await SeedAsync(handedOver: false);
        var path = $"/api/operational-projects/{projectId}/closure";

        await LoginAsync("PM");
        var state = await ReadJsonAsync(await Client.GetAsync(path));
        state.GetProperty("missing").EnumerateArray().Select(x => x.GetProperty("code").GetString()).Should().Contain("handoverMissing");
        using var refused = await PostAsync($"{path}/submit", new { approverUserId = bgdUserId });
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("CLOSURE_CONDITIONS_NOT_MET");
        (await WithDbAsync(db => db.ProjectClosureGates.CountAsync(x => x.OperationalProjectId == projectId))).Should().Be(0);
    }

    [Fact]
    public async Task Submit_RefusesAnApproverWhoDoesNotHoldTheApprovePermission()
    {
        var (projectId, _) = await SeedAsync(handedOver: true);
        var salePhone = TestDataSeeder.BusinessRolePhonesByCode["SALE"];
        var saleUserId = await WithDbAsync(db => db.Users.Where(x => x.PhoneNumber == salePhone).Select(x => x.Id).SingleAsync());

        await LoginAsync("PM");
        using var refused = await PostAsync($"/api/operational-projects/{projectId}/closure/submit", new { approverUserId = saleUserId });

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("CLOSURE_APPROVER_INVALID");
        (await WithDbAsync(db => db.ProjectClosureGates.CountAsync(x => x.OperationalProjectId == projectId))).Should().Be(0);
    }

    [Fact]
    public async Task Return_NeedsAReason_ThenThePmSubmitsAgain_AndAStaleVersionConflicts()
    {
        var (projectId, bgdUserId) = await SeedAsync(handedOver: true);
        var path = $"/api/operational-projects/{projectId}/closure";
        await LoginAsync("PM");
        var gate = (await ReadJsonAsync(await PostAsync($"{path}/submit", new { approverUserId = bgdUserId }))).GetProperty("pending");
        var id = gate.GetProperty("id").GetInt32();

        await LoginAsync("BGD");
        using (var stale = await PostAsync($"{path}/{id}/decision", new { approve = true, rowVersion = Convert.ToBase64String(new byte[8]) }))
            stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using (var noReason = await PostAsync($"{path}/{id}/decision", new { approve = false, rowVersion = Version(gate) }))
        {
            noReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await noReason.Content.ReadAsStringAsync()).Should().Contain("CLOSURE_REASON_REQUIRED");
        }
        var returned = await ReadJsonAsync(await PostAsync($"{path}/{id}/decision",
            new { approve = false, note = "Thiếu biên bản nghiệm thu.", rowVersion = Version(gate) }));
        returned.GetProperty("pending").ValueKind.Should().Be(JsonValueKind.Null);

        await LoginAsync("PM");
        var again = await ReadJsonAsync(await Client.GetAsync(path));
        again.GetProperty("canSubmit").GetBoolean().Should().BeTrue();
        var resubmitted = await ReadJsonAsync(await PostAsync($"{path}/submit", new { approverUserId = bgdUserId }));
        resubmitted.GetProperty("pending").GetProperty("id").GetInt32().Should().NotBe(id);
    }

    [Fact]
    public async Task ARoleWithoutTheApprovePermission_CannotDecide()
    {
        var (projectId, bgdUserId) = await SeedAsync(handedOver: true);
        var path = $"/api/operational-projects/{projectId}/closure";
        await LoginAsync("PM");
        var gate = (await ReadJsonAsync(await PostAsync($"{path}/submit", new { approverUserId = bgdUserId }))).GetProperty("pending");

        await LoginAsync("SALE");
        using var denied = await PostAsync($"{path}/{gate.GetProperty("id").GetInt32()}/decision", new { approve = true, rowVersion = Version(gate) });

        denied.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.ProjectClosureGates.SingleAsync(x => x.OperationalProjectId == projectId))).Status
            .Should().Be(ProjectClosureGateStatus.Pending);
    }

    [Fact]
    public async Task TheDirectorsDelegate_ApprovesForThem_AndTheDecisionIsRecordedForTheDirector()
    {
        var (projectId, bgdUserId) = await SeedAsync(handedOver: true);
        var path = $"/api/operational-projects/{projectId}/closure";
        var delegateId = await WithDbAsync(db => db.Users.Where(x => x.RoleEntity!.Code == "ADMIN").Select(x => x.Id).FirstAsync());
        var today = await WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));

        await LoginAsync("BGD");
        using (var created = await Client.PostAsJsonAsync("/api/approval-delegations", new
        {
            delegateUserId = delegateId,
            startDate = today,
            endDate = today.AddDays(2),
            sources = new[] { PendingApprovalSources.ProjectClosure },
            reason = "Đi công tác",
        }))
            created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());

        await LoginAsync("PM");
        var gate = (await ReadJsonAsync(await PostAsync($"{path}/submit", new { approverUserId = bgdUserId }))).GetProperty("pending");
        var id = gate.GetProperty("id").GetInt32();

        await LoginAsync("ADMIN");
        var approved = await ReadJsonAsync(await PostAsync($"{path}/{id}/decision", new { approve = true, rowVersion = Version(gate) }));
        approved.GetProperty("pending").ValueKind.Should().Be(JsonValueKind.Null);
        var row = await WithDbAsync(db => db.ProjectClosureGates.SingleAsync(x => x.Id == id));
        row.DecidedByUserId.Should().Be(bgdUserId, "the decision is recorded for the director the delegate stood in for");
    }

    [Fact]
    public async Task WarrantyMonthsOutsideTheRange_AreRejectedByTheContractApi()
    {
        await LoginAsync("SALE");
        using var response = await Client.PostAsJsonAsync("/api/contracts", new { warrantyMonths = 130 });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("từ 0 đến 120");
    }

    [Fact]
    public async Task Gate7_PmSubmitsWithLessons_DirectorApproves_ProjectCompletes_ThenOnlyAnApproverReopens()
    {
        var (projectId, bgdUserId) = await SeedClosableAsync(warrantyEnded: true);
        var path = $"/api/operational-projects/{projectId}/closure";

        await LoginAsync("PM");
        var state = await ReadJsonAsync(await Client.GetAsync($"{path}?gate=ProjectClose"));
        state.GetProperty("missing").GetArrayLength().Should().Be(0);
        state.GetProperty("canSubmit").GetBoolean().Should().BeTrue();

        using (var noLessons = await PostAsync($"{path}/submit", new { gate = "ProjectClose", approverUserId = bgdUserId }))
        {
            noLessons.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await noLessons.Content.ReadAsStringAsync()).Should().Contain("CLOSURE_LESSONS_REQUIRED");
        }
        var gate = (await ReadJsonAsync(await PostAsync($"{path}/submit",
            new { gate = "ProjectClose", approverUserId = bgdUserId, lessonsLearned = "Bê tông móng cần thử mẫu sớm." }))).GetProperty("pending");
        (await WithDbAsync(db => db.OperationalProjects.SingleAsync(x => x.Id == projectId))).Status
            .Should().Be(OperationalProjectStatus.Active, "the project closes only when the director approves");

        await LoginAsync("BGD");
        var approved = await ReadJsonAsync(await PostAsync($"{path}/{gate.GetProperty("id").GetInt32()}/decision",
            new { approve = true, rowVersion = Version(gate) }));
        approved.GetProperty("projectStatus").GetString().Should().Be("Completed");
        var closed = await WithDbAsync(db => db.OperationalProjects.SingleAsync(x => x.Id == projectId));
        closed.Status.Should().Be(OperationalProjectStatus.Completed);
        closed.CompletedAt.Should().NotBeNull();

        var rowVersion = (await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{projectId}"))).GetProperty("rowVersion").GetString();
        await LoginAsync("SALE");
        using (var denied = await PostAsync($"/api/operational-projects/{projectId}/reopen", new { reason = "Muốn sửa lại", rowVersion }))
            denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("BGD");
        var reopened = await ReadJsonAsync(await PostAsync($"/api/operational-projects/{projectId}/reopen",
            new { reason = "Chủ đầu tư giao thêm hạng mục", rowVersion }));
        reopened.GetProperty("status").GetString().Should().Be("Active");
        await LoginAsync("PM");
        (await ReadJsonAsync(await Client.GetAsync($"{path}?gate=ProjectClose"))).GetProperty("canSubmit").GetBoolean()
            .Should().BeTrue("a reopened project can be closed again");
    }

    [Fact]
    public async Task Gate7_WhileTheWarrantyRuns_IsRefusedAndNothingIsStored()
    {
        var (projectId, bgdUserId) = await SeedClosableAsync(warrantyEnded: false);
        var path = $"/api/operational-projects/{projectId}/closure";

        await LoginAsync("PM");
        var state = await ReadJsonAsync(await Client.GetAsync($"{path}?gate=ProjectClose"));
        state.GetProperty("missing").EnumerateArray().Select(x => x.GetProperty("code").GetString()).Should().Contain("warrantyNotOver");
        using var refused = await PostAsync($"{path}/submit",
            new { gate = "ProjectClose", approverUserId = bgdUserId, lessonsLearned = "Bài học." });

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("CLOSURE_CONDITIONS_NOT_MET");
        (await WithDbAsync(db => db.ProjectClosureGates.CountAsync(x => x.OperationalProjectId == projectId && x.Gate == ProjectClosureGateKind.ProjectClose))).Should().Be(0);
    }

    [Fact]
    public async Task WarrantyReminderDays_AreSavedByAdmin_RangeIsEnforced_AndOthersCannotChangeThem()
    {
        await LoginAsync("ADMIN");
        (await ReadJsonAsync(await Client.GetAsync("/api/site-settings/warranty-reminder"))).GetProperty("days").GetInt32().Should().Be(30);
        (await ReadJsonAsync(await Client.PutAsJsonAsync("/api/site-settings/warranty-reminder", new { days = 45 })))
            .GetProperty("days").GetInt32().Should().Be(45);
        foreach (var days in new[] { 0, 366 })
        {
            using var refused = await Client.PutAsJsonAsync("/api/site-settings/warranty-reminder", new { days });
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should().Contain("WARRANTY_REMINDER_DAYS_INVALID");
        }
        (await ReadJsonAsync(await Client.GetAsync("/api/site-settings/warranty-reminder"))).GetProperty("days").GetInt32().Should().Be(45);

        await LoginAsync("PM");
        using var forbidden = await Client.PutAsJsonAsync("/api/site-settings/warranty-reminder", new { days = 10 });
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Gate7_RefusesEachSideThatStillOwes_ThenPassesOnceBothAreLiquidated()
    {
        var (projectId, bgdUserId) = await SeedClosableAsync(warrantyEnded: true);
        var (saleId, purchaseId) = await WithDbAsync(async db =>
        {
            var sale = await db.Contracts.SingleAsync(x => x.OperationalProjectId == projectId);
            sale.Status = ContractStatus.Settled;
            var purchase = new Contract
            {
                ContractNumber = UniqueSlug("HDM-BG").ToUpperInvariant(),
                CustomerId = sale.CustomerId,
                OperationalProjectId = projectId,
                Direction = ContractDirection.Downstream,
                Type = ContractType.Supply,
                Status = ContractStatus.Settled,
            };
            db.Contracts.Add(purchase);
            await db.SaveChangesAsync();
            db.ContractPaymentMilestones.AddRange(
                new ContractPaymentMilestone { ContractId = sale.Id, Order = 1, Name = "Đợt cuối" },
                new ContractPaymentMilestone { ContractId = purchase.Id, Order = 1, Name = "Đợt cuối" });
            await db.SaveChangesAsync();
            return (sale.Id, purchase.Id);
        });
        var path = $"/api/operational-projects/{projectId}/closure";
        var submit = new { gate = "ProjectClose", approverUserId = bgdUserId, lessonsLearned = "Chốt công nợ sớm." };
        async Task<string?[]> RefusedCodesAsync()
        {
            using var refused = await PostAsync($"{path}/submit", submit);
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should().Contain("CLOSURE_CONDITIONS_NOT_MET");
            var state = await ReadJsonAsync(await Client.GetAsync($"{path}?gate=ProjectClose"));
            return state.GetProperty("missing").EnumerateArray().Select(x => x.GetProperty("code").GetString()).ToArray();
        }
        async Task LiquidateAsync(int contractId) => await WithDbAsync(async db =>
        {
            (await db.ContractPaymentMilestones.SingleAsync(x => x.ContractId == contractId)).Status = PaymentMilestoneStatus.Paid;
            (await db.Contracts.SingleAsync(x => x.Id == contractId)).Status = ContractStatus.Liquidated;
            await db.SaveChangesAsync();
            return true;
        });

        await LoginAsync("PM");
        (await RefusedCodesAsync()).Should().Equal("receivableOpen", "payableOpen", "contractNotLiquidated", "contractNotLiquidated");
        await LiquidateAsync(saleId);
        (await RefusedCodesAsync()).Should().Equal("payableOpen", "contractNotLiquidated");
        await LiquidateAsync(purchaseId);

        using var accepted = await PostAsync($"{path}/submit", submit);
        accepted.StatusCode.Should().Be(HttpStatusCode.OK, await accepted.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ADossierTheClientReturns_BlocksGate6UntilItIsCorrectedAndHandedOver()
    {
        var (projectId, bgdUserId) = await SeedAsync(handedOver: false);
        var code = UniqueSlug("BG").ToUpperInvariant();
        var handoverId = await WithDbAsync(async db =>
        {
            var pmId = (await db.OperationalProjects.SingleAsync(x => x.Id == projectId)).ProjectManagerUserId!.Value;
            db.AcceptanceRecords.Add(new AcceptanceRecord
            {
                OperationalProjectId = projectId,
                AcceptanceCode = UniqueSlug("NT").ToUpperInvariant(),
                Title = "Nghiệm thu từng phần",
                Status = AcceptanceStatus.Approved,
                CreatedByUserId = pmId,
                UpdatedByUserId = pmId,
            });
            var record = new HandoverRecord
            {
                OperationalProjectId = projectId,
                HandoverCode = code,
                Title = "Bàn giao nhà xưởng",
                ResponsibleUserId = pmId,
                Status = HandoverStatus.ReadyForHandover,
                CommissioningCompleted = true,
                CommissioningNotes = "Chạy thử liên động đạt.",
                ChecklistCompleted = true,
                Signatories = "[\"Chủ đầu tư\"]",
                CreatedByUserId = pmId,
                UpdatedByUserId = pmId,
            };
            db.HandoverRecords.Add(record);
            await db.SaveChangesAsync();
            return record.Id;
        });
        var path = $"/api/operational-projects/{projectId}/closure";
        var handover = $"/api/handover-records/{handoverId}";

        await LoginAsync("SALE");
        using (var denied = await PostAsync($"{handover}/status", new { status = "ReturnedByClient", note = "Thiếu biên bản" }))
            denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("PM");
        using (var noReason = await PostAsync($"{handover}/status", new { status = "ReturnedByClient" }))
        {
            noReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await noReason.Content.ReadAsStringAsync()).Should().Contain("HANDOVER_RETURN_REASON_REQUIRED");
        }
        (await PostAsync($"{handover}/status", new { status = "ReturnedByClient", note = "Thiếu biên bản khu B" }))
            .EnsureSuccessStatusCode();

        var blocked = (await ReadJsonAsync(await Client.GetAsync(path))).GetProperty("missing").EnumerateArray()
            .Single(x => x.GetProperty("code").GetString() == "handoverReturned");
        blocked.GetProperty("reference").GetString().Should().Be(code);
        blocked.GetProperty("linkUrl").GetString().Should().Be("/admin/construction/handover");
        using (var refused = await PostAsync($"{path}/submit", new { approverUserId = bgdUserId }))
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await PostAsync($"{handover}/status", new { status = "ReadyForHandover" })).EnsureSuccessStatusCode();
        using (var completed = await PostAsync($"{handover}/complete", new { status = "HandedOver" }))
            completed.StatusCode.Should().Be(HttpStatusCode.OK, await completed.Content.ReadAsStringAsync());

        (await ReadJsonAsync(await Client.GetAsync(path))).GetProperty("missing").GetArrayLength().Should().Be(0);
        using var submitted = await PostAsync($"{path}/submit", new { approverUserId = bgdUserId });
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
    }

    private async Task<HttpResponseMessage> PostAsync(string url, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private static string Version(JsonElement json) => json.GetProperty("rowVersion").GetString()!;

    /// <summary>A project whose gate 6 is approved, so only gate 7 is left.</summary>
    private async Task<(int ProjectId, int BgdUserId)> SeedClosableAsync(bool warrantyEnded)
    {
        var (projectId, bgdUserId) = await SeedAsync(handedOver: true);
        var today = await WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));
        await WithDbAsync(async db =>
        {
            var pmId = (await db.OperationalProjects.SingleAsync(x => x.Id == projectId)).ProjectManagerUserId!.Value;
            (await db.Contracts.SingleAsync(x => x.OperationalProjectId == projectId)).Status = ContractStatus.Liquidated;
            db.ProjectClosureGates.Add(new ProjectClosureGate
            {
                OperationalProjectId = projectId,
                Gate = ProjectClosureGateKind.HandoverSettlement,
                Status = ProjectClosureGateStatus.Approved,
                SubmittedByUserId = pmId,
                ApproverUserId = bgdUserId,
                DecidedByUserId = bgdUserId,
                DecidedAt = DateTime.UtcNow,
                WarrantyEndsOn = warrantyEnded ? today.AddDays(-1) : today.AddDays(30),
            });
            await db.SaveChangesAsync();
        });
        return (projectId, bgdUserId);
    }

    private Task<(int ProjectId, int BgdUserId)> SeedAsync(bool handedOver) => WithDbAsync(async db =>
    {
        var pmPhone = TestDataSeeder.BusinessRolePhonesByCode["PM"];
        var bgdPhone = TestDataSeeder.BusinessRolePhonesByCode["BGD"];
        var pm = await db.Users.SingleAsync(x => x.PhoneNumber == pmPhone);
        var bgd = await db.Users.SingleAsync(x => x.PhoneNumber == bgdPhone);
        var customer = new Customer
        {
            Name = "Closure customer",
            Type = CustomerType.Company,
            SourceCode = "referral",
            Contacts = [new() { FullName = "Closure contact", Phone = "0912345678", IsPrimary = true }],
        };
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-BG").ToUpperInvariant(),
            Name = "Nhà xưởng bàn giao",
            Customer = customer,
            ProjectManagerUserId = pm.Id,
            Status = OperationalProjectStatus.Active,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        db.Contracts.Add(new Contract
        {
            ContractNumber = UniqueSlug("HD-BG").ToUpperInvariant(),
            CustomerId = customer.Id,
            OperationalProjectId = project.Id,
            Direction = ContractDirection.Upstream,
            Type = ContractType.Construction,
            Status = ContractStatus.Settled,
            WarrantyMonths = 12,
        });
        var categoryIds = await db.AsBuiltDocumentCategories.Where(x => x.IsRequired && x.IsActive).Select(x => x.Id).ToListAsync();
        db.AsBuiltDocuments.AddRange(categoryIds.Select(categoryId => new AsBuiltDocument
        {
            OperationalProjectId = project.Id,
            DocumentCode = UniqueSlug("AB-BG").ToUpperInvariant(),
            Title = "Hồ sơ hoàn công",
            CategoryId = categoryId,
            Status = AsBuiltStatus.Approved,
            CreatedByUserId = pm.Id,
            UpdatedByUserId = pm.Id,
        }));
        if (handedOver)
            db.HandoverRecords.Add(new HandoverRecord
            {
                OperationalProjectId = project.Id,
                HandoverCode = UniqueSlug("BG").ToUpperInvariant(),
                Status = HandoverStatus.HandedOver,
            });
        await db.SaveChangesAsync();
        return (project.Id, bgd.Id);
    });
}
