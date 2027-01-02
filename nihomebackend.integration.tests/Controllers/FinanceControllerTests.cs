using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class FinanceControllerTests : IntegrationTestBase
{
    public FinanceControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task SitePayment_UploadsAndRevisesEvidenceWithinProjectAndOwnerScope()
    {
        var fixture = await CreateFixtureAsync();
        await AddSitePaymentMemberAsync(fixture.ProjectId, "SITE_QS");
        await MakeSubcontractAsync(fixture.ContractId);
        var qsId = await CreateApprovedDownstreamQsAsync(fixture);
        await Login("SITE_QS");
        var listPath = SitePaymentPath(fixture.ProjectId);
        var draft = await Post(listPath, SitePayment(fixture, qsId));
        var id = draft.GetProperty("id").GetInt32();
        var path = $"{listPath}/{id}";
        var financePath = $"/api/finance/payment-requests/{id}";
        draft.GetProperty("attachments").GetArrayLength().Should().Be(0);
        var listed = await ReadJsonAsync(await Client.GetAsync(listPath));
        listed.EnumerateArray().Should().Contain(row => row.GetProperty("id").GetInt32() == id);

        using var empty = await SendAsync(HttpMethod.Post, $"{path}/submit", new { rowVersion = Version(draft) });
        empty.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        foreach (var action in new[] { "validate", "decision", "pay", "reverse" })
        {
            using var denied = await SendAsync(HttpMethod.Post, $"{financePath}/{action}",
                new { rowVersion = Version(draft), reason = "Site users cannot post finance transitions" });
            denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        var retryKey = Guid.NewGuid();
        var uploaded = await UploadSitePaymentAsync(path, draft, "signed-invoice.pdf", retryKey);
        var retried = await UploadSitePaymentAsync(path, draft, "signed-invoice.pdf", retryKey);
        var evidence = uploaded.GetProperty("attachments")[0];
        var attachmentId = evidence.GetProperty("id").GetInt32();
        var documentId = evidence.GetProperty("projectDocumentId").GetInt64();
        retried.GetProperty("attachments").GetArrayLength().Should().Be(1);
        retried.GetProperty("attachments")[0].GetProperty("id").GetInt32().Should().Be(attachmentId);
        uploaded = await UploadSitePaymentAsync(path, uploaded, "delivery-note.pdf", Guid.NewGuid());
        uploaded.GetProperty("attachments").GetArrayLength().Should().Be(2);
        using var stale = await DeleteSitePaymentAttachmentAsync(path, attachmentId, draft);
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var contentPath = $"{financePath}/attachments/{attachmentId}/content";
        await AssertSitePaymentContentAsync(contentPath, "signed-invoice.pdf");
        await Login("SITE_COMMANDER");
        (await Client.GetAsync(contentPath)).StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
        await AddSitePaymentMemberAsync(fixture.ProjectId, "SITE_COMMANDER");
        (await Client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var wrongOwner = await DeleteSitePaymentAttachmentAsync(path, attachmentId, uploaded);
        wrongOwner.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);

        await Login("PM");
        var documentPath = $"/api/operational-projects/{fixture.ProjectId}/documents/{documentId}";
        (await Client.GetAsync(contentPath)).StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
        (await Client.GetAsync($"{documentPath}/content")).StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
        var documents = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{fixture.ProjectId}/documents"));
        documents.EnumerateArray().Should().NotContain(row => row.GetProperty("id").GetInt64() == documentId);
        (await Client.DeleteAsync(documentPath)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await Login("SITE_QS");
        using var editedResponse = await SendAsync(HttpMethod.Put, path, SitePayment(fixture, qsId, Version(uploaded)));
        editedResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var edited = await ReadJsonAsync(editedResponse);
        edited.GetProperty("attachments").GetArrayLength().Should().Be(2);

        await WithDbAsync(async db =>
        {
            var qs = await db.ConstructionQsBatches.SingleAsync(row => row.Id == qsId);
            qs.IsActiveLineage = false;
            await db.SaveChangesAsync();
        });
        using var staleQs = await SendAsync(HttpMethod.Post, $"{path}/submit", new { rowVersion = Version(edited) });
        staleQs.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(staleQs)).GetProperty("code").GetString().Should().Be("QS_BATCH_INACTIVE");
        await WithDbAsync(async db =>
        {
            var qs = await db.ConstructionQsBatches.SingleAsync(row => row.Id == qsId);
            qs.IsActiveLineage = true;
            await db.SaveChangesAsync();
        });
        var submitted = await Post($"{path}/submit", new { rowVersion = Version(edited) });
        submitted.GetProperty("status").GetString().Should().Be("UnderValidation");
        using var submittedDelete = await DeleteSitePaymentAttachmentAsync(path, attachmentId, submitted);
        submittedDelete.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Conflict);

        await LoginAsAccountantAsync();
        await AssertSitePaymentContentAsync(contentPath, "signed-invoice.pdf");
        var checkedPayment = await TransitionAsync("payment-requests", submitted, "validate");
        checkedPayment.GetProperty("status").GetString().Should().Be("ReadyForApproval");
        await Login("BGD");
        await AssertSitePaymentContentAsync(contentPath, "signed-invoice.pdf");
        var rejected = await Post($"{financePath}/decision",
            new { approved = false, reason = "Please replace the invoice scan", rowVersion = Version(checkedPayment) });
        await LoginAsAccountantAsync();
        var revised = await Post($"{financePath}/revise",
            new { reason = "Requested a replacement scan", rowVersion = Version(rejected) });
        revised.GetProperty("createdByUserId").GetInt32().Should().Be(draft.GetProperty("createdByUserId").GetInt32());
        revised.GetProperty("attachments").GetArrayLength().Should().Be(2);

        await Login("SITE_QS");
        using var removedResponse = await DeleteSitePaymentAttachmentAsync(path, attachmentId, revised);
        removedResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var removed = await ReadJsonAsync(removedResponse);
        removed.GetProperty("attachments").GetArrayLength().Should().Be(1);
        (await Client.GetAsync(contentPath)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await AssertSitePaymentContentAsync($"{contentPath}?revisionNumber=1", "signed-invoice.pdf");
        var resubmitted = await Post($"{path}/submit", new { rowVersion = Version(removed) });
        resubmitted.GetProperty("status").GetString().Should().Be("UnderValidation");
        await LoginAsAccountantAsync();
        await AssertSitePaymentContentAsync($"{contentPath}?revisionNumber=1", "signed-invoice.pdf");
        await Login("PM");
        (await Client.DeleteAsync(documentPath)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(false, "/api/finance/payment-requests/1/attachments/1/content", false)]
    [InlineData(false, "/files/project-documents/1/invoice.pdf", false)]
    [InlineData(false, "/files/finance/invoice.pdf", true)]
    [InlineData(true, "/api/finance/payment-requests/1/attachments/1/content", false)]
    [InlineData(true, "/files/project-documents/1/invoice.pdf", false)]
    [InlineData(true, "/files/finance/invoice.pdf", true)]
    public async Task PaymentJson_CannotAttachInternalContentOrClaimAStoredDocument(bool site, string filePath, bool sendId)
    {
        var fixture = await CreateFixtureAsync();
        await AddSitePaymentMemberAsync(fixture.ProjectId, "SITE_QS");
        await Login(site ? "SITE_QS" : "ACCOUNTANT");
        var path = site ? SitePaymentPath(fixture.ProjectId) : "/api/finance/payment-requests";
        var attachment = new { fileName = "invoice.pdf", filePath, projectDocumentId = sendId ? 123L : (long?)null };
        using var refusedCreate = await SendAsync(HttpMethod.Post, path, SitePayment(fixture, attachments: [attachment]));
        refusedCreate.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var draft = await Post(path, SitePayment(fixture));
        using var refusedUpdate = await SendAsync(HttpMethod.Put, $"{path}/{draft.GetProperty("id").GetInt32()}",
            SitePayment(fixture, rowVersion: Version(draft), attachments: [attachment]));
        refusedUpdate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SitePaymentReferences_ShowOnlyThisProjectsContractsAndThePendingQsStep()
    {
        var fixture = await CreateFixtureAsync();
        var other = await CreateFixtureAsync();
        await AddSitePaymentMemberAsync(fixture.ProjectId, "SITE_QS");
        await AddSitePaymentMemberAsync(other.ProjectId, "SITE_QS");
        await MakeSubcontractAsync(fixture.ContractId);
        var pendingId = await CreateApprovedDownstreamQsAsync(fixture);
        var pendingCode = await WithDbAsync(async db =>
        {
            var qs = await db.ConstructionQsBatches.SingleAsync(row => row.Id == pendingId);
            qs.Status = ConstructionReviewStatus.PendingQsPmApproval;
            await db.SaveChangesAsync();
            return qs.Code;
        });

        await Login("SITE_QS");
        var path = SitePaymentPath(fixture.ProjectId);
        using var response = await Client.GetAsync($"{path}/references");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var references = await ReadJsonAsync(response);
        references.GetProperty("contracts").EnumerateArray().Select(row => row.GetProperty("id").GetInt32())
            .Should().Equal(fixture.ContractId);
        references.GetProperty("qsBatches").GetArrayLength().Should().Be(0);
        var pending = references.GetProperty("pendingQs")[0];
        pending.GetProperty("id").GetInt32().Should().Be(pendingId);
        pending.GetProperty("code").GetString().Should().Be(pendingCode);
        pending.GetProperty("status").GetString().Should().Be("PendingQsPmApproval");

        using var unrelated = await SendAsync(HttpMethod.Post, path, SitePayment(other));
        unrelated.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var awaitingApproval = await SendAsync(HttpMethod.Post, path, SitePayment(fixture, pendingId));
        awaitingApproval.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(awaitingApproval)).GetProperty("code").GetString().Should().Be("QS_PM_APPROVAL_REQUIRED");
    }

    [Fact]
    public async Task ScopedLists_WithoutAuthentication_ReturnUnauthorized()
    {
        (await Client.GetAsync("/api/finance/payment-requests")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Client.GetAsync("/api/finance/periods")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Client.GetAsync("/api/finance/corrections")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CreatePayment_AsSaleWithoutPermission_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));
        using var response = await SendAsync(HttpMethod.Post, "/api/finance/payment-requests", ValidPayment(1, 1, 1));
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(16, false)] // 23:30 on August 1 in Vietnam
    [InlineData(17, true)]  // 00:30 on August 2 in Vietnam
    public async Task PaymentInvoiceDate_UsesVietnamReceiptDayAtUtcMidnightBoundary(int utcHour, bool accepted)
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        var receivedAt = new DateTime(2026, 8, 1, utcHour, 30, 0, DateTimeKind.Utc);

        using var response = await SendAsync(HttpMethod.Post, "/api/finance/payment-requests",
            ValidPayment(fixture.ContractId, fixture.VendorId, fixture.AccountantId,
                invoiceDate: "2026-08-02", receivedAt: receivedAt));

        response.StatusCode.Should().Be(accepted ? HttpStatusCode.Created : HttpStatusCode.BadRequest);
        var count = await WithDbAsync(db => db.PaymentRequests.CountAsync(item =>
            item.ContractId == fixture.ContractId));
        count.Should().Be(accepted ? 1 : 0);
    }

    [Fact]
    public async Task PaymentWorkflow_EnforcesOperationalProjectScope()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        var existingPayment = await CreatePaymentAsync(fixture);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var phone = $"07{Random.Shared.Next(10000000, 99999999)}";
        var scopedUser = await WithDbAsync(async db =>
        {
            var role = new Role
            {
                Code = $"FIN_SCOPE_{suffix}",
                Name = $"Scoped finance {suffix}",
                IsActive = true,
                InitialPermissionsSeeded = true,
            };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
            var permissionIds = await db.Permissions
                .Where(permission =>
                    (permission.Module == "finance.payments" &&
                     (permission.Action == "view" || permission.Action == "manage")) ||
                    (permission.Module == "crm.contracts" && permission.Action == "view"))
                .Select(permission => permission.Id)
                .ToListAsync();
            db.RolePermissions.AddRange(permissionIds.Select(permissionId => new RolePermission
            {
                RoleId = role.Id,
                PermissionId = permissionId,
            }));
            var user = new ApplicationUser
            {
                PhoneNumber = phone,
                FullName = "Scoped finance tester",
                Email = $"finance-scope-{suffix}@nihome.test",
                Role = UserRole.USER,
                RoleEntityId = role.Id,
                IsActive = true,
            };
            user.PasswordHash = new PasswordService().Hash(user, TestDataSeeder.DefaultPassword);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return (RoleId: role.Id, UserId: user.Id);
        });
        var milestoneId = await WithDbAsync(async db =>
        {
            var contract = await db.Contracts.SingleAsync(item => item.Id == fixture.ContractId);
            contract.OwnerUserId = scopedUser.UserId;
            var milestone = new ContractPaymentMilestone
            {
                ContractId = fixture.ContractId,
                Order = 1,
                Name = "Scoped supplier payment",
                PercentValue = 100m,
                Status = PaymentMilestoneStatus.Pending,
            };
            db.ContractPaymentMilestones.Add(milestone);
            await db.SaveChangesAsync();
            return milestone.Id;
        });

        try
        {
            await AuthTestHelper.AuthenticateAsync(
                Client,
                client => AuthTestHelper.LoginAsync(client, phone, TestDataSeeder.DefaultPassword));

            var hiddenReferences = await ReadJsonAsync(await Client.GetAsync("/api/finance/payment-references"));
            hiddenReferences.GetProperty("contracts").EnumerateArray()
                .Should().NotContain(item => item.GetProperty("id").GetInt32() == fixture.ContractId);
            var hiddenList = await ReadJsonAsync(await Client.GetAsync("/api/finance/payment-requests"));
            hiddenList.EnumerateArray().Should().NotContain(item =>
                item.GetProperty("id").GetInt32() == existingPayment.GetProperty("id").GetInt32());
            using var rejectedCreate = await SendAsync(HttpMethod.Post, "/api/finance/payment-requests",
                ValidPayment(fixture.ContractId, fixture.VendorId, fixture.AccountantId));
            rejectedCreate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var rejectedTransition = await SendAsync(
                HttpMethod.Post,
                $"/api/finance/payment-requests/{existingPayment.GetProperty("id").GetInt32()}/submit",
                new { rowVersion = existingPayment.GetProperty("rowVersion").GetString() });
            rejectedTransition.StatusCode.Should().Be(HttpStatusCode.NotFound);
            using var rejectedRevision = await SendAsync(
                HttpMethod.Post,
                $"/api/finance/payment-requests/{existingPayment.GetProperty("id").GetInt32()}/revise",
                new { reason = "Project scope check", rowVersion = existingPayment.GetProperty("rowVersion").GetString() });
            rejectedRevision.StatusCode.Should().Be(HttpStatusCode.NotFound);
            var ownedContract = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{fixture.ContractId}"));
            using var rejectedSchedule = await Client.PutAsJsonAsync(
                $"/api/contracts/{fixture.ContractId}/milestones",
                new
                {
                    rowVersion = ownedContract.GetProperty("rowVersion").GetString(),
                    paymentMilestones = new[]
                    {
                        new
                        {
                            id = milestoneId,
                            order = 1,
                            name = "Unauthorized schedule change",
                            percentValue = 100m,
                            status = "Pending",
                        },
                    },
                });
            rejectedSchedule.StatusCode.Should().Be(HttpStatusCode.NotFound);
            using var rejectedMilestoneStatus = await Client.PatchAsJsonAsync(
                $"/api/contracts/{fixture.ContractId}/milestones/{milestoneId}/status",
                new
                {
                    status = "Requested",
                    responsibleAccountantUserId = fixture.AccountantId,
                    rowVersion = ownedContract.GetProperty("rowVersion").GetString(),
                });
            rejectedMilestoneStatus.StatusCode.Should().Be(HttpStatusCode.NotFound);
            var unchangedMilestone = await WithDbAsync(db => db.ContractPaymentMilestones.AsNoTracking()
                .SingleAsync(item => item.Id == milestoneId));
            unchangedMilestone.Name.Should().Be("Scoped supplier payment");
            unchangedMilestone.Status.Should().Be(PaymentMilestoneStatus.Pending);

            await WithDbAsync(async db =>
            {
                db.OperationalProjectMembers.Add(new OperationalProjectMember
                {
                    OperationalProjectId = fixture.ProjectId,
                    UserId = scopedUser.UserId,
                    Position = "Project accountant",
                    StartedAt = DateTime.UtcNow,
                    CreatedByUserId = scopedUser.UserId,
                    UpdatedByUserId = scopedUser.UserId,
                });
                await db.SaveChangesAsync();
            });

            var visibleReferences = await ReadJsonAsync(await Client.GetAsync("/api/finance/payment-references"));
            visibleReferences.GetProperty("contracts").EnumerateArray()
                .Should().Contain(item => item.GetProperty("id").GetInt32() == fixture.ContractId);
            var visibleList = await ReadJsonAsync(await Client.GetAsync("/api/finance/payment-requests"));
            visibleList.EnumerateArray().Should().Contain(item =>
                item.GetProperty("id").GetInt32() == existingPayment.GetProperty("id").GetInt32());
            using var allowedUpdate = await SendAsync(
                HttpMethod.Put,
                $"/api/finance/payment-requests/{existingPayment.GetProperty("id").GetInt32()}",
                new
                {
                    contractId = fixture.ContractId,
                    vendorId = fixture.VendorId,
                    supplierInvoiceNumber = "INV-2026-002",
                    invoiceDate = "2026-08-01",
                    invoiceAmount = 1000m,
                    currency = "VND",
                    receivedAt = new DateTime(2026, 8, 2, 1, 0, 0, DateTimeKind.Utc),
                    assignedAccountantUserId = fixture.AccountantId,
                    attachments = new[] { new { fileName = "invoice.pdf", filePath = "/files/finance/invoice.pdf" } },
                    rowVersion = existingPayment.GetProperty("rowVersion").GetString(),
                });
            allowedUpdate.StatusCode.Should().Be(HttpStatusCode.OK, await allowedUpdate.Content.ReadAsStringAsync());
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                db.OperationalProjectMembers.RemoveRange(db.OperationalProjectMembers
                    .Where(member => member.UserId == scopedUser.UserId));
                db.Users.RemoveRange(db.Users.Where(user => user.Id == scopedUser.UserId));
                db.RolePermissions.RemoveRange(db.RolePermissions.Where(permission => permission.RoleId == scopedUser.RoleId));
                db.Roles.RemoveRange(db.Roles.Where(role => role.Id == scopedUser.RoleId));
                await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task Validate_OverTheContractValue_IsRefusedWithItsCodeAndChangesNothing()
    {
        var fixture = await CreateFixtureAsync();
        await WithDbAsync(async db =>
        {
            (await db.Contracts.SingleAsync(x => x.Id == fixture.ContractId)).Value = 500m;
            return await db.SaveChangesAsync();
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        var submitted = await TransitionAsync("payment-requests", await CreatePaymentAsync(fixture), "submit");
        var id = submitted.GetProperty("id").GetInt32();

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));
        foreach (var action in new[] { "validate", "pay" })
        {
            using var forbidden = await SendAsync(HttpMethod.Post, $"/api/finance/payment-requests/{id}/{action}",
                new { rowVersion = submitted.GetProperty("rowVersion").GetString() });
            forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));

        using var response = await SendAsync(HttpMethod.Post, $"/api/finance/payment-requests/{id}/validate",
            new { rowVersion = submitted.GetProperty("rowVersion").GetString() });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("code").GetString().Should().Be("PAYMENT_OVER_CONTRACT");
        body.GetProperty("params").GetProperty("excess").GetString().Should().Be("500");
        (await WithDbAsync(db => db.PaymentRequests.AsNoTracking().SingleAsync(x => x.Id == id)))
            .Status.Should().Be(PaymentRequestStatus.UnderValidation);
    }

    [Fact]
    public async Task APaymentOnAQsOverItsContract_IsRefusedWithItsParams_WhileTheQsListWarns()
    {
        var fixture = await CreateFixtureAsync();
        await WithDbAsync(async db =>
        {
            (await db.Contracts.SingleAsync(x => x.Id == fixture.ContractId)).Value = 500m;
            return await db.SaveChangesAsync();
        });
        var qsId = await CreateApprovedDownstreamQsAsync(fixture);

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        using var list = await Client.GetAsync($"/api/operational-projects/{fixture.ProjectId}/construction/qs-batches");
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var excess = (await ReadJsonAsync(list))[0].GetProperty("contractExcess");
        excess.GetProperty("amount").GetDecimal().Should().Be(500m);
        excess.GetProperty("settled").GetBoolean().Should().BeFalse();

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        using var created = await SendAsync(HttpMethod.Post, "/api/finance/payment-requests",
            ValidPayment(fixture.ContractId, fixture.VendorId, fixture.AccountantId, qsBatchId: qsId));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var submitted = await TransitionAsync("payment-requests", await ReadJsonAsync(created), "submit");
        using var response = await SendAsync(HttpMethod.Post,
            $"/api/finance/payment-requests/{submitted.GetProperty("id").GetInt32()}/validate",
            new { rowVersion = submitted.GetProperty("rowVersion").GetString() });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("code").GetString().Should().Be("PAYMENT_OVER_CONTRACT_QS");
        body.GetProperty("params").GetProperty("batch").GetString().Should().StartWith("QS-PAY-");
        body.GetProperty("params").GetProperty("lines").GetString().Should().Be("500 VND");
    }

    [Fact]
    public async Task ApproveAndPay_AfterTheContractShrinks_AreRefusedAndKeepTheStatus()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        var submitted = await TransitionAsync("payment-requests", await CreatePaymentAsync(fixture), "submit");
        var ready = await TransitionAsync("payment-requests", submitted, "validate");
        var id = ready.GetProperty("id").GetInt32();
        var run = await LockRunAsync(ready, "BGD");
        var value = await WithDbAsync(async db => (await db.Contracts.AsNoTracking().SingleAsync(x => x.Id == fixture.ContractId)).Value);
        Task SetValueAsync(decimal amount) => WithDbAsync(async db =>
        {
            (await db.Contracts.SingleAsync(x => x.Id == fixture.ContractId)).Value = amount;
            return await db.SaveChangesAsync();
        });

        await SetValueAsync(500m);
        using (var refusedApproval = await DecideLineAsync(run, ready, "BGD"))
        {
            (await ReadJsonAsync(refusedApproval)).GetProperty("code").GetString().Should().Be("PAYMENT_OVER_CONTRACT");
        }
        (await ReadPaymentAsync(ready)).GetProperty("status").GetString().Should().Be("ReadyForApproval");

        await SetValueAsync(value);
        // The same run: a payment is locked into one run only.
        using (var approval = await DecideLineAsync(run, ready, "BGD"))
        {
            approval.StatusCode.Should().Be(HttpStatusCode.OK, await approval.Content.ReadAsStringAsync());
        }
        var approved = await ReadPaymentAsync(ready);
        await SetValueAsync(500m);
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        using var refusedPay = await SendAsync(HttpMethod.Post, $"/api/finance/payment-requests/{id}/pay",
            new { rowVersion = approved.GetProperty("rowVersion").GetString() });

        (await ReadJsonAsync(refusedPay)).GetProperty("code").GetString().Should().Be("PAYMENT_OVER_CONTRACT");
        (await WithDbAsync(db => db.PaymentRequests.AsNoTracking().SingleAsync(x => x.Id == id)))
            .Status.Should().Be(PaymentRequestStatus.Approved);
    }

    [Fact]
    public async Task ReversePayment_NeedsTheReversalRight_AndHappensOnce()
    {
        var fixture = await CreateFixtureAsync();
        var paidId = await SeedPaidPaymentAsync(fixture);

        async Task<HttpResponseMessage> ReverseAsync(string role)
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
            var rowVersion = await WithDbAsync(async db => CrmConcurrency.Encode(
                (await db.PaymentRequests.AsNoTracking().SingleAsync(x => x.Id == paidId)).RowVersion));
            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/finance/payment-requests/{paidId}/reverse")
            {
                Content = JsonContent.Create(new { reversedOn = "2026-07-20", reason = "Chuyển nhầm tài khoản", rowVersion }),
            };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            return await Client.SendAsync(request);
        }

        (await ReverseAsync("ACCOUNTANT")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var reversed = await ReverseAsync("BGD");
        reversed.StatusCode.Should().Be(HttpStatusCode.OK, await reversed.Content.ReadAsStringAsync());
        (await ReadJsonAsync(reversed)).GetProperty("status").GetString().Should().Be("Reversed");
        var again = await ReverseAsync("BGD");
        (await ReadJsonAsync(again)).GetProperty("code").GetString().Should().Be("PAYMENT_NOT_REVERSIBLE");
    }

    [Fact]
    public async Task ArchiveAppendix_LowersApprovalAndPaymentCeilings_AndPreservesPaidRequests()
    {
        var fixture = await CreateFixtureAsync();
        var paidId = await SeedPaidPaymentAsync(fixture);
        var previousPayment = await WithDbAsync(db => db.PaymentRequests.AsNoTracking().SingleAsync(x => x.Id == paidId));
        await WithDbAsync(async db =>
        {
            (await db.Contracts.SingleAsync(x => x.Id == fixture.ContractId)).Value = 500m;
            await db.SaveChangesAsync();
        });
        Task LoginAsync(string role) => AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
        var appendices = $"/api/contracts/{fixture.ContractId}/appendices";
        await LoginAsync("DEPT_HEAD:CRM");
        using var created = await Client.PostAsJsonAsync(appendices,
            new { title = "Increase supply contract value", reason = "Added materials", valueDelta = 1500m });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var appendixId = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();
        var appendix = $"{appendices}/{appendixId}";
        (await Client.PostAsync(appendix + "/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        await LoginAsync("BGD");
        (await Client.PostAsJsonAsync(appendix + "/approve", new { note = "Approved" })).StatusCode.Should().Be(HttpStatusCode.OK);

        await LoginAsync("ACCOUNTANT");
        var submitted = await TransitionAsync("payment-requests", await CreatePaymentAsync(fixture), "submit");
        var ready = await TransitionAsync("payment-requests", submitted, "validate");
        var paymentRequestId = ready.GetProperty("id").GetInt32();
        await WithDbAsync(async db =>
        {
            // Place the checked request before the weekly cutoff on every test day.
            (await db.PaymentRequests.SingleAsync(item => item.Id == paymentRequestId)).ValidatedAt = DateTime.UtcNow.AddDays(-8);
            await db.SaveChangesAsync();
        });
        ready = await ReadPaymentAsync(ready);
        var board = await ReadJsonAsync(await Client.GetAsync("/api/finance/payment-batches"));
        var cutoffDate = board.GetProperty("openRun").GetProperty("cutoffDate").GetString();
        var approverUserId = await WithDbAsync(db => UserIdAsync(db, "BGD"));
        using var locked = await SendAsync(HttpMethod.Post, "/api/finance/payment-batches", new { cutoffDate, approverUserId });
        locked.StatusCode.Should().Be(HttpStatusCode.OK, await locked.Content.ReadAsStringAsync());
        var batch = await ReadJsonAsync(locked);
        var line = (BatchId: batch.GetProperty("id").GetInt32(), ItemId: batch.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("paymentRequestId").GetInt32() == paymentRequestId).GetProperty("id").GetInt32());

        await LoginAsync("DEPT_HEAD:CRM");
        var reason = new { reason = "Confirm material change" };
        (await Client.PostAsJsonAsync(appendix + "/archive", reason)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var refused = await DecideLineAsync(line, ready, "BGD");
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("PAYMENT_OVER_CONTRACT");
        (await ReadPaymentAsync(ready)).GetProperty("status").GetString().Should().Be("ReadyForApproval");

        await LoginAsync("DEPT_HEAD:CRM");
        (await Client.PostAsync(appendix + "/restore", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        using var approved = await DecideLineAsync(line, ready, "BGD");
        approved.StatusCode.Should().Be(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync());
        var approvedPayment = await ReadPaymentAsync(ready);
        approvedPayment.GetProperty("status").GetString().Should().Be("Approved");
        await WithDbAsync(async db =>
        {
            // The cutoff has passed, so recording payment can reach the ceiling check.
            var run = await db.PaymentBatches.SingleAsync(item => item.Id == line.BatchId);
            run.PayDate = run.CutoffDate;
            await db.SaveChangesAsync();
        });

        await LoginAsync("DEPT_HEAD:CRM");
        (await Client.PostAsJsonAsync(appendix + "/archive", reason)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await LoginAsync("ACCOUNTANT");
        using var refusedPayment = await SendAsync(HttpMethod.Post, $"/api/finance/payment-requests/{paymentRequestId}/pay",
            new { rowVersion = approvedPayment.GetProperty("rowVersion").GetString() });
        refusedPayment.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var paymentError = await ReadJsonAsync(refusedPayment);
        paymentError.GetProperty("code").GetString().Should().Be("PAYMENT_OVER_CONTRACT");
        paymentError.GetProperty("params").GetProperty("ceiling").GetString().Should().Be("500");
        var stillApproved = await WithDbAsync(db => db.PaymentRequests.AsNoTracking().SingleAsync(x => x.Id == paymentRequestId));
        stillApproved.Status.Should().Be(PaymentRequestStatus.Approved);
        stillApproved.PaidAt.Should().BeNull();
        stillApproved.PaidByUserId.Should().BeNull();
        (await WithDbAsync(db => db.PaymentRequests.AsNoTracking().SingleAsync(x => x.Id == paidId)))
            .Should().BeEquivalentTo(previousPayment);

        await LoginAsync("DEPT_HEAD:CRM");
        (await Client.PostAsync(appendix + "/restore", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        await LoginAsync("ACCOUNTANT");
        var paid = await TransitionAsync("payment-requests", approvedPayment, "pay");
        paid.GetProperty("status").GetString().Should().Be("Paid");
        paid.GetProperty("paidByUserId").GetInt32().Should().Be(fixture.AccountantId);
        (await WithDbAsync(db => db.PaymentRequests.AsNoTracking().SingleAsync(x => x.Id == paidId)))
            .Should().BeEquivalentTo(previousPayment);
    }

    [Fact]
    public async Task PaymentLifecycle_EnforcesSelfApprovalAndPaidImmutability()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        var draft = await CreatePaymentAsync(fixture);
        draft.GetProperty("status").GetString().Should().Be("Draft");

        var underValidation = await TransitionAsync("payment-requests", draft, "submit");
        underValidation.GetProperty("submittedByUserId").GetInt32().Should().Be(fixture.AccountantId);
        var ready = await TransitionAsync("payment-requests", underValidation, "validate");
        ready.GetProperty("validatedAt").ValueKind.Should().Be(JsonValueKind.String);

        using var selfApproval = await SendAsync(HttpMethod.Post,
            $"/api/finance/payment-requests/{ready.GetProperty("id").GetInt32()}/decision",
            new { approved = true, rowVersion = ready.GetProperty("rowVersion").GetString() });
        selfApproval.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.PaymentRequests.AsNoTracking().SingleAsync(item => item.Id == ready.GetProperty("id").GetInt32())))
            .Status.Should().Be(PaymentRequestStatus.ReadyForApproval);

        var approved = await ApproveInRunAsync(ready);
        approved.GetProperty("status").GetString().Should().Be("Approved");

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        var paid = await TransitionAsync("payment-requests", approved, "pay");
        paid.GetProperty("status").GetString().Should().Be("Paid");
        paid.GetProperty("paidByUserId").GetInt32().Should().Be(fixture.AccountantId);
        paid.GetProperty("events").EnumerateArray()
            .Select(item => item.GetProperty("toStatus").GetString())
            .Should().Equal("Draft", "UnderValidation", "ReadyForApproval", "Approved", "Paid");

        using var updatePaid = await SendAsync(HttpMethod.Put,
            $"/api/finance/payment-requests/{paid.GetProperty("id").GetInt32()}",
            ValidPayment(fixture.ContractId, fixture.VendorId, fixture.AccountantId, paid.GetProperty("rowVersion").GetString()));
        updatePaid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var cancelPaid = await SendAsync(HttpMethod.Post,
            $"/api/finance/payment-requests/{paid.GetProperty("id").GetInt32()}/cancel",
            new { reason = "Cannot cancel a paid request", rowVersion = paid.GetProperty("rowVersion").GetString() });
        cancelPaid.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.PaymentRequests.AsNoTracking().SingleAsync(item => item.Id == paid.GetProperty("id").GetInt32())))
            .Status.Should().Be(PaymentRequestStatus.Paid);
    }

    [Fact]
    public async Task PaymentCreator_WithApprovalPermission_CannotApproveOwnRequest()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ADMIN"));
        var draft = await CreatePaymentAsync(fixture);

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        var submitted = await TransitionAsync("payment-requests", draft, "submit");
        var ready = await TransitionAsync("payment-requests", submitted, "validate");

        var line = await LockRunAsync(ready, "ADMIN");
        using var response = await DecideLineAsync(line, ready, "ADMIN");
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.PaymentRequests.Include(item => item.Events)
            .SingleAsync(item => item.Id == ready.GetProperty("id").GetInt32())))
            .Should().Match<PaymentRequest>(item => item.Status == PaymentRequestStatus.ReadyForApproval &&
                item.ApprovedByUserId == null && item.Events.Count == 3);

        await ChooseApproverAsync(line.BatchId, "BGD");
        using var approval = await DecideLineAsync(line, ready, "BGD");
        approval.StatusCode.Should().Be(HttpStatusCode.OK, await approval.Content.ReadAsStringAsync());
        (await ReadPaymentAsync(ready)).GetProperty("status").GetString().Should().Be("Approved");
    }

    [Fact]
    public async Task DownstreamQsLink_RoundTripsAndRejectsInvalidOrSupersededEvidence()
    {
        var fixture = await CreateFixtureAsync();
        var qsId = await WithDbAsync(async db =>
        {
            var siteQsUserId = await db.Users.Where(user => user.PhoneNumber ==
                TestDataSeeder.BusinessRolePhonesByCode["SITE_QS"]).Select(user => user.Id).SingleAsync();
            var qs = new ConstructionQsBatch
            {
                OperationalProjectId = fixture.ProjectId,
                ContractId = fixture.ContractId,
                Code = $"QS-PAY-{Guid.NewGuid():N}"[..30],
                Direction = ConstructionQsDirection.Downstream,
                Status = ConstructionReviewStatus.CmApproved,
                RecordState = ConstructionQsRecordState.Active,
                IsActiveLineage = true,
                WbsCode = "STRUCTURE-01",
                PeriodFrom = new DateTime(2026, 8, 1),
                PeriodTo = new DateTime(2026, 8, 31),
                CertifiedAmount = 1_000m,
                Description = "Accepted structural subcontract quantity for August",
                CreatedByUserId = siteQsUserId,
            };
            db.ConstructionQsBatches.Add(qs);
            await db.SaveChangesAsync();
            return qs.Id;
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));

        var references = await ReadJsonAsync(await Client.GetAsync("/api/finance/payment-references"));
        references.GetProperty("qsBatches").EnumerateArray().Should().Contain(item =>
            item.GetProperty("id").GetInt32() == qsId &&
            item.GetProperty("contractId").GetInt32() == fixture.ContractId);
        using var createdResponse = await SendAsync(HttpMethod.Post, "/api/finance/payment-requests",
            ValidPayment(fixture.ContractId, fixture.VendorId, fixture.AccountantId, qsBatchId: qsId));
        createdResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await ReadJsonAsync(createdResponse);
        created.GetProperty("constructionQsBatchId").GetInt32().Should().Be(qsId);
        created.GetProperty("constructionQsCode").GetString().Should().StartWith("QS-PAY-");
        (await WithDbAsync(db => db.PaymentRequests.SingleAsync(item => item.Id == created.GetProperty("id").GetInt32())))
            .ConstructionQsBatchId.Should().Be(qsId);

        await WithDbAsync(async db =>
        {
            var qs = await db.ConstructionQsBatches.FindAsync(qsId);
            qs!.IsActiveLineage = false;
            qs.RecordState = ConstructionQsRecordState.Superseded;
            await db.SaveChangesAsync();
        });
        var submitted = await TransitionAsync("payment-requests", created, "submit");
        using var rejected = await SendAsync(HttpMethod.Post,
            $"/api/finance/payment-requests/{created.GetProperty("id").GetInt32()}/validate",
            new { rowVersion = submitted.GetProperty("rowVersion").GetString() });
        rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.PaymentRequests.SingleAsync(item => item.Id == created.GetProperty("id").GetInt32())))
            .Status.Should().Be(PaymentRequestStatus.UnderValidation);

        await WithDbAsync(async db =>
        {
            var qs = await db.ConstructionQsBatches.FindAsync(qsId);
            qs!.IsActiveLineage = true;
            qs.RecordState = ConstructionQsRecordState.Active;
            await db.SaveChangesAsync();
        });
        var ready = await TransitionAsync("payment-requests", submitted, "validate");
        await WithDbAsync(async db =>
        {
            var qs = await db.ConstructionQsBatches.FindAsync(qsId);
            qs!.IsActiveLineage = false;
            qs.RecordState = ConstructionQsRecordState.Superseded;
            await db.SaveChangesAsync();
        });
        using var blockedApproval = await DecideLineAsync(await LockRunAsync(ready, "BGD"), ready, "BGD");
        blockedApproval.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.PaymentRequests.SingleAsync(item => item.Id == created.GetProperty("id").GetInt32())))
            .Status.Should().Be(PaymentRequestStatus.ReadyForApproval);

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));
        using var forbiddenRevision = await SendAsync(HttpMethod.Post,
            $"/api/finance/payment-requests/{created.GetProperty("id").GetInt32()}/revise",
            new { reason = "QS correction", rowVersion = ready.GetProperty("rowVersion").GetString() });
        forbiddenRevision.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        using var revisedResponse = await SendAsync(HttpMethod.Post,
            $"/api/finance/payment-requests/{created.GetProperty("id").GetInt32()}/revise",
            new { reason = "QS correction", rowVersion = ready.GetProperty("rowVersion").GetString() });
        revisedResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var revised = await ReadJsonAsync(revisedResponse);
        revised.GetProperty("status").GetString().Should().Be("Draft");
        revised.GetProperty("revisionNumber").GetInt32().Should().Be(2);
        revised.GetProperty("revisions").EnumerateArray().Single()
            .GetProperty("constructionQsBatchId").GetInt32().Should().Be(qsId);
    }

    [Fact]
    public async Task DraftPayment_CanReplaceSupersededQsWithoutDuplicatingInvoice()
    {
        var fixture = await CreateFixtureAsync();
        var originalId = await WithDbAsync(async db =>
        {
            var siteQsUserId = await db.Users.Where(user => user.PhoneNumber ==
                TestDataSeeder.BusinessRolePhonesByCode["SITE_QS"]).Select(user => user.Id).SingleAsync();
            var original = new ConstructionQsBatch
            {
                OperationalProjectId = fixture.ProjectId,
                ContractId = fixture.ContractId,
                Code = $"QS-PAY-{Guid.NewGuid():N}"[..30],
                Direction = ConstructionQsDirection.Downstream,
                Status = ConstructionReviewStatus.CmApproved,
                RecordState = ConstructionQsRecordState.Active,
                IsActiveLineage = true,
                WbsCode = "STRUCTURE-01",
                PeriodFrom = new DateTime(2026, 8, 1),
                PeriodTo = new DateTime(2026, 8, 31),
                CertifiedAmount = 1_000m,
                Description = "Accepted subcontract works before correction",
                CreatedByUserId = siteQsUserId,
                Lines = [new ConstructionQsBatchLine
                {
                    ItemCode = "STRUCTURE-CONCRETE",
                    Description = "Concrete works",
                    Unit = "m3",
                    Quantity = 1m,
                    UnitPrice = 1_000m,
                    Amount = 1_000m,
                }],
            };
            db.ConstructionQsBatches.Add(original);
            await db.SaveChangesAsync();
            return original.Id;
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        using var createdResponse = await SendAsync(HttpMethod.Post, "/api/finance/payment-requests",
            ValidPayment(fixture.ContractId, fixture.VendorId, fixture.AccountantId, qsBatchId: originalId));
        createdResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await ReadJsonAsync(createdResponse);

        var replacementId = await WithDbAsync(async db =>
        {
            var siteQsUserId = await db.Users.Where(user => user.PhoneNumber ==
                TestDataSeeder.BusinessRolePhonesByCode["SITE_QS"]).Select(user => user.Id).SingleAsync();
            var original = await db.ConstructionQsBatches.SingleAsync(item => item.Id == originalId);
            original.RecordState = ConstructionQsRecordState.Superseded;
            original.IsActiveLineage = false;
            var replacement = new ConstructionQsBatch
            {
                OperationalProjectId = fixture.ProjectId,
                ContractId = fixture.ContractId,
                Code = $"QS-PAY-{Guid.NewGuid():N}"[..30],
                Direction = ConstructionQsDirection.Downstream,
                Status = ConstructionReviewStatus.CmApproved,
                RecordState = ConstructionQsRecordState.Active,
                IsActiveLineage = true,
                SupersedesBatchId = original.Id,
                AdjustmentKind = ConstructionQsAdjustmentKind.SupersedingCorrection,
                WbsCode = "STRUCTURE-01",
                PeriodFrom = new DateTime(2026, 8, 1),
                PeriodTo = new DateTime(2026, 8, 31),
                CertifiedAmount = 1_100m,
                Description = "Corrected accepted subcontract works",
                CreatedByUserId = siteQsUserId,
                Lines = [new ConstructionQsBatchLine
                {
                    ItemCode = "STRUCTURE-CONCRETE",
                    Description = "Concrete works",
                    Unit = "m3",
                    Quantity = 1m,
                    UnitPrice = 1_100m,
                    Amount = 1_100m,
                }],
            };
            db.ConstructionQsBatches.Add(replacement);
            await db.SaveChangesAsync();
            return replacement.Id;
        });
        using var updatedResponse = await SendAsync(HttpMethod.Put,
            $"/api/finance/payment-requests/{created.GetProperty("id").GetInt32()}",
            ValidPayment(fixture.ContractId, fixture.VendorId, fixture.AccountantId,
                created.GetProperty("rowVersion").GetString(), qsBatchId: replacementId));
        updatedResponse.StatusCode.Should().Be(HttpStatusCode.OK, await updatedResponse.Content.ReadAsStringAsync());
        var updated = await ReadJsonAsync(updatedResponse);
        updated.GetProperty("constructionQsBatchId").GetInt32().Should().Be(replacementId);
        updated.GetProperty("supplierInvoiceNumber").GetString().Should().Be("INV-2026-001");
        (await WithDbAsync(db => db.PaymentRequests.AsNoTracking().SingleAsync(item =>
            item.Id == created.GetProperty("id").GetInt32()))).ConstructionQsBatchId.Should().Be(replacementId);
    }

    [Fact]
    public async Task ApprovedPayment_StaleQsBlocksPayUntilSameRequestRevisionIsApproved()
    {
        var fixture = await CreateFixtureAsync();
        var originalQsId = await CreateApprovedDownstreamQsAsync(fixture);
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        using var createResponse = await SendAsync(HttpMethod.Post, "/api/finance/payment-requests",
            ValidPayment(fixture.ContractId, fixture.VendorId, fixture.AccountantId, qsBatchId: originalQsId));
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var draft = await ReadJsonAsync(createResponse);
        var submitted = await TransitionAsync("payment-requests", draft, "submit");
        var ready = await TransitionAsync("payment-requests", submitted, "validate");
        var approved = await ApproveInRunAsync(ready);
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        using var prematureRevision = await SendAsync(HttpMethod.Post,
            $"/api/finance/payment-requests/{draft.GetProperty("id").GetInt32()}/revise",
            new { reason = "No QS correction", rowVersion = approved.GetProperty("rowVersion").GetString() });
        prematureRevision.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await WithDbAsync(async db =>
        {
            var qs = await db.ConstructionQsBatches.SingleAsync(item => item.Id == originalQsId);
            qs.IsActiveLineage = false;
            qs.RecordState = ConstructionQsRecordState.Superseded;
            await db.SaveChangesAsync();
        });

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        using var blockedPay = await SendAsync(HttpMethod.Post,
            $"/api/finance/payment-requests/{draft.GetProperty("id").GetInt32()}/pay",
            new { rowVersion = approved.GetProperty("rowVersion").GetString() });
        blockedPay.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var unchanged = await WithDbAsync(db => db.PaymentRequests.AsNoTracking().SingleAsync(item =>
            item.Id == draft.GetProperty("id").GetInt32()));
        unchanged.Status.Should().Be(PaymentRequestStatus.Approved);
        unchanged.PaidAt.Should().BeNull();
        (await WithDbAsync(db => db.PaymentRequestEvents.CountAsync(item =>
            item.PaymentRequestId == draft.GetProperty("id").GetInt32()))).Should().Be(4);

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ADMIN"));
        using var revisedResponse = await SendAsync(HttpMethod.Post,
            $"/api/finance/payment-requests/{draft.GetProperty("id").GetInt32()}/revise",
            new { reason = "QS corrected by CM", rowVersion = approved.GetProperty("rowVersion").GetString() });
        revisedResponse.StatusCode.Should().Be(HttpStatusCode.OK, await revisedResponse.Content.ReadAsStringAsync());
        var revised = await ReadJsonAsync(revisedResponse);
        revised.GetProperty("id").GetInt32().Should().Be(draft.GetProperty("id").GetInt32());
        revised.GetProperty("supplierInvoiceNumber").GetString().Should().Be("INV-2026-001");
        revised.GetProperty("revisionNumber").GetInt32().Should().Be(2);
        revised.GetProperty("status").GetString().Should().Be("Draft");
        revised.GetProperty("approvedAt").ValueKind.Should().Be(JsonValueKind.Null);
        var prior = revised.GetProperty("revisions").EnumerateArray().Single();
        prior.GetProperty("revisionNumber").GetInt32().Should().Be(1);
        prior.GetProperty("status").GetString().Should().Be("Approved");
        prior.GetProperty("constructionQsBatchId").GetInt32().Should().Be(originalQsId);
        prior.GetProperty("supplierInvoiceNumber").GetString().Should().Be("INV-2026-001");
        prior.GetProperty("attachments").GetArrayLength().Should().Be(1);

        using var staleRevision = await SendAsync(HttpMethod.Post,
            $"/api/finance/payment-requests/{draft.GetProperty("id").GetInt32()}/revise",
            new { reason = "Duplicate revision", rowVersion = approved.GetProperty("rowVersion").GetString() });
        staleRevision.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var replacementQsId = await CreateApprovedDownstreamQsAsync(fixture, originalQsId);
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        using var updateResponse = await SendAsync(HttpMethod.Put,
            $"/api/finance/payment-requests/{draft.GetProperty("id").GetInt32()}",
            ValidPayment(fixture.ContractId, fixture.VendorId, fixture.AccountantId,
                revised.GetProperty("rowVersion").GetString(), qsBatchId: replacementQsId));
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK, await updateResponse.Content.ReadAsStringAsync());
        var updated = await ReadJsonAsync(updateResponse);
        var resubmitted = await TransitionAsync("payment-requests", updated, "submit");
        var revalidated = await TransitionAsync("payment-requests", resubmitted, "validate");
        var secondLine = await LockRunAsync(revalidated, "ADMIN");
        using var selfApproval = await DecideLineAsync(secondLine, revalidated, "ADMIN");
        selfApproval.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await ChooseApproverAsync(secondLine.BatchId, "BGD");
        using var reapproval = await DecideLineAsync(secondLine, revalidated, "BGD");
        reapproval.StatusCode.Should().Be(HttpStatusCode.OK, await reapproval.Content.ReadAsStringAsync());
        var reapproved = await ReadPaymentAsync(revalidated);
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        var paid = await TransitionAsync("payment-requests", reapproved, "pay");
        paid.GetProperty("status").GetString().Should().Be("Paid");
        paid.GetProperty("revisionNumber").GetInt32().Should().Be(2);
        paid.GetProperty("revisions").EnumerateArray().Single()
            .GetProperty("constructionQsBatchId").GetInt32().Should().Be(originalQsId);
    }

    [Fact]
    public async Task RejectedPayment_CanReviseWithoutReusingInvoiceInAnotherRequest()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        var draft = await CreatePaymentAsync(fixture);
        var submitted = await TransitionAsync("payment-requests", draft, "submit");
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "BGD"));
        var rejected = await TransitionAsync("payment-requests", submitted, "decision", new
        {
            approved = false,
            reason = "Invoice attachment needs correction",
            rowVersion = submitted.GetProperty("rowVersion").GetString(),
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        using var duplicate = await SendAsync(HttpMethod.Post, "/api/finance/payment-requests",
            ValidPayment(fixture.ContractId, fixture.VendorId, fixture.AccountantId));
        duplicate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var revisedResponse = await SendAsync(HttpMethod.Post,
            $"/api/finance/payment-requests/{draft.GetProperty("id").GetInt32()}/revise",
            new { reason = "Correct rejected attachment", rowVersion = rejected.GetProperty("rowVersion").GetString() });
        revisedResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var revised = await ReadJsonAsync(revisedResponse);
        revised.GetProperty("supplierInvoiceNumber").GetString().Should().Be("INV-2026-001");
        revised.GetProperty("revisions").EnumerateArray().Single()
            .GetProperty("status").GetString().Should().Be("Rejected");
        revised.GetProperty("rejectedAt").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("Upstream")]
    [InlineData("Pending")]
    [InlineData("CheckedByCm")]
    [InlineData("OtherContract")]
    public async Task InvalidDownstreamQs_CannotBeLinkedToPayment(string scenario)
    {
        var fixture = await CreateFixtureAsync();
        var qsId = await WithDbAsync(async db =>
        {
            var siteQsUserId = await db.Users.Where(user => user.PhoneNumber ==
                TestDataSeeder.BusinessRolePhonesByCode["SITE_QS"]).Select(user => user.Id).SingleAsync();
            var qs = new ConstructionQsBatch
            {
                OperationalProjectId = fixture.ProjectId,
                ContractId = fixture.ContractId,
                Code = $"QS-BAD-{Guid.NewGuid():N}"[..30],
                Direction = scenario == "Upstream" ? ConstructionQsDirection.Upstream : ConstructionQsDirection.Downstream,
                Status = scenario switch
                {
                    "Pending" => ConstructionReviewStatus.PendingCmReview,
                    "CheckedByCm" => ConstructionReviewStatus.PendingQsPmApproval,
                    _ => ConstructionReviewStatus.CmApproved,
                },
                RecordState = ConstructionQsRecordState.Active,
                IsActiveLineage = true,
                WbsCode = "STRUCTURE-01",
                PeriodFrom = new DateTime(2026, 8, 1),
                PeriodTo = new DateTime(2026, 8, 31),
                CertifiedAmount = 1_000m,
                Description = "Subcontract quantity awaiting validation",
                CreatedByUserId = siteQsUserId,
            };
            db.ConstructionQsBatches.Add(qs);
            await db.SaveChangesAsync();
            return qs.Id;
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        var contractId = scenario == "OtherContract"
            ? await WithDbAsync(async db =>
            {
                var original = await db.Contracts.SingleAsync(item => item.Id == fixture.ContractId);
                var other = new Contract
                {
                    ContractNumber = $"HD-QS-{Guid.NewGuid():N}"[..35],
                    CustomerId = original.CustomerId,
                    OperationalProjectId = fixture.ProjectId,
                    VendorId = fixture.VendorId,
                    Direction = ContractDirection.Downstream,
                    Type = ContractType.Subcontract,
                    Status = ContractStatus.Signed,
                    SignedDate = new DateTime(2026, 7, 1),
                    Value = 100_000m,
                };
                db.Contracts.Add(other);
                await db.SaveChangesAsync();
                return other.Id;
            })
            : fixture.ContractId;
        using var response = await SendAsync(HttpMethod.Post, "/api/finance/payment-requests",
            ValidPayment(contractId, fixture.VendorId, fixture.AccountantId, qsBatchId: qsId));
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        if (scenario is "Pending" or "CheckedByCm")
        {
            (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("QS_PM_APPROVAL_REQUIRED");
            using var references = await Client.GetAsync("/api/finance/payment-references");
            (await ReadJsonAsync(references)).GetProperty("qsBatches").EnumerateArray().Should()
                .NotContain(batch => batch.GetProperty("id").GetInt32() == qsId);
        }
        (await WithDbAsync(db => db.PaymentRequests.CountAsync(item => item.VendorId == fixture.VendorId)))
            .Should().Be(0);
    }

    [Fact]
    public async Task DuplicateSupplierInvoice_PerVendor_IsRejectedWithoutSecondRow()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        await CreatePaymentAsync(fixture);
        using var duplicate = await SendAsync(HttpMethod.Post, "/api/finance/payment-requests",
            ValidPayment(fixture.ContractId, fixture.VendorId, fixture.AccountantId));
        duplicate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.PaymentRequests.CountAsync(item => item.VendorId == fixture.VendorId &&
            item.SupplierInvoiceNumber == "INV-2026-001"))).Should().Be(1);
    }

    [Fact]
    public async Task CreatePayment_WithUpstreamContract_IsRejectedWithoutMutation()
    {
        var fixture = await CreateFixtureAsync();
        var upstreamContractId = await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(item => item.Id == fixture.ProjectId);
            var contract = new Contract
            {
                ContractNumber = $"HD-UP-{Guid.NewGuid():N}"[..20],
                CustomerId = project.CustomerId,
                OperationalProjectId = project.Id,
                Direction = ContractDirection.Upstream,
                Type = ContractType.DesignAndBuild,
                Status = ContractStatus.Signed,
                SignedDate = DateTime.UtcNow.Date,
                Value = 500_000m,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            return contract.Id;
        });
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));

        using var response = await SendAsync(HttpMethod.Post, "/api/finance/payment-requests",
            ValidPayment(upstreamContractId, fixture.VendorId, fixture.AccountantId));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.PaymentRequests.CountAsync(item => item.ContractId == upstreamContractId)))
            .Should().Be(0);
    }

    [Fact]
    public async Task Contract_WithPaymentRequest_CannotBeChangedToUpstream()
    {
        var fixture = await CreateFixtureAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        await CreatePaymentAsync(fixture);
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SUPER_ADMIN"));
        using var detailResponse = await Client.GetAsync($"/api/contracts/{fixture.ContractId}");
        detailResponse.EnsureSuccessStatusCode();
        var detail = await ReadJsonAsync(detailResponse);

        using var update = await Client.PutAsJsonAsync($"/api/contracts/{fixture.ContractId}", new
        {
            contractNumber = detail.GetProperty("contractNumber").GetString(),
            customerId = detail.GetProperty("customerId").GetInt32(),
            operationalProjectId = fixture.ProjectId,
            direction = "Upstream",
            type = "DesignAndBuild",
            status = detail.GetProperty("status").GetString(),
            signedDate = detail.GetProperty("signedDate").GetDateTime(),
            value = detail.GetProperty("value").GetDecimal(),
            rowVersion = detail.GetProperty("rowVersion").GetString(),
        });

        update.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var persisted = await WithDbAsync(db => db.Contracts.AsNoTracking()
            .SingleAsync(item => item.Id == fixture.ContractId));
        persisted.Direction.Should().Be(ContractDirection.Downstream);
        persisted.VendorId.Should().Be(fixture.VendorId);
        persisted.OperationalProjectId.Should().Be(fixture.ProjectId);
        (await WithDbAsync(db => db.PaymentRequests.CountAsync(item => item.ContractId == fixture.ContractId)))
            .Should().Be(1);
    }

    [Fact]
    public async Task PeriodClose_UsesVietnamBoundaries_RequiresSequence_AndCannotReopen()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        using var createdResponse = await SendAsync(HttpMethod.Post, "/api/finance/periods", new { year = 2030, month = 2 });
        createdResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var period = await ReadJsonAsync(createdResponse);
        period.GetProperty("periodStartUtc").GetDateTime().Should().Be(new DateTime(2030, 1, 31, 17, 0, 0, DateTimeKind.Utc));
        period.GetProperty("periodEndUtc").GetDateTime().Should().Be(new DateTime(2030, 2, 28, 17, 0, 0, DateTimeKind.Utc));

        using var prematureClose = await SendAsync(HttpMethod.Post,
            $"/api/finance/periods/{period.GetProperty("id").GetInt32()}/close",
            new { reason = "Month-end close", rowVersion = period.GetProperty("rowVersion").GetString() });
        prematureClose.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.AccountingPeriods.AsNoTracking().SingleAsync(item => item.Id == period.GetProperty("id").GetInt32())))
            .Status.Should().Be(AccountingPeriodStatus.Open);

        var closing = await TransitionAsync("periods", period, "start-closing");
        var closed = await TransitionAsync("periods", closing, "close", new
        {
            reason = "Month-end close completed",
            rowVersion = closing.GetProperty("rowVersion").GetString(),
        });
        closed.GetProperty("status").GetString().Should().Be("Closed");
        using var noReopenRoute = await SendAsync(HttpMethod.Post,
            $"/api/finance/periods/{closed.GetProperty("id").GetInt32()}/reopen",
            new { reason = "Not allowed", rowVersion = closed.GetProperty("rowVersion").GetString() });
        noReopenRoute.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task CorrectionWorkflow_RejectsInvalidTransition_ApprovesAndReversesOnce()
    {
        var fixture = await CreateFixtureAsync();
        var sourcePaymentId = await SeedPaidPaymentAsync(fixture);
        var periodId = await SeedClosedPeriodAsync(2026, 8);
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        using var createdResponse = await SendAsync(HttpMethod.Post, "/api/finance/corrections", new
        {
            operationalProjectId = fixture.ProjectId,
            accountingPeriodId = periodId,
            sourceEntityType = "PaymentRequest",
            sourceEntityId = sourcePaymentId,
            reasonCode = "AMOUNT_ERROR",
            originalValue = 1000m,
            correctedValue = 900m,
            currency = "VND",
            note = "Supplier credit note received",
            responsibleAccountantUserId = fixture.AccountantId,
        });
        createdResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var draft = await ReadJsonAsync(createdResponse);

        using var invalidDecision = await SendAsync(HttpMethod.Post,
            $"/api/finance/corrections/{draft.GetProperty("id").GetInt32()}/decision",
            new { approved = true, rowVersion = draft.GetProperty("rowVersion").GetString() });
        invalidDecision.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.AccountingCorrections.AsNoTracking().SingleAsync(item => item.Id == draft.GetProperty("id").GetInt32())))
            .Status.Should().Be(AccountingCorrectionStatus.Draft);

        var submitted = await TransitionAsync("corrections", draft, "submit");
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "BGD"));
        var approved = await TransitionAsync("corrections", submitted, "decision", new
        {
            approved = true,
            rowVersion = submitted.GetProperty("rowVersion").GetString(),
        });
        var reversal = await TransitionAsync("corrections", approved, "reverse", new
        {
            reason = "Reverse after approved replacement entry",
            rowVersion = approved.GetProperty("rowVersion").GetString(),
        });
        reversal.GetProperty("reversalOfCorrectionId").GetInt32().Should().Be(approved.GetProperty("id").GetInt32());
        reversal.GetProperty("originalValue").GetDecimal().Should().Be(900m);
        reversal.GetProperty("correctedValue").GetDecimal().Should().Be(1000m);
        (await WithDbAsync(db => db.AccountingCorrections.CountAsync(item => item.ReversalOfCorrectionId == approved.GetProperty("id").GetInt32())))
            .Should().Be(1);
    }

    [Fact]
    public async Task Submit_SubcontractPaymentWithoutQs_NeedsAReason_AndKeepsItForTheApprover()
    {
        var fixture = await CreateFixtureAsync();
        await MakeSubcontractAsync(fixture.ContractId);
        await LoginAsAccountantAsync();
        var draft = await CreatePaymentAsync(fixture);
        draft.GetProperty("requiresQs").GetBoolean().Should().BeTrue();
        var path = $"/api/finance/payment-requests/{draft.GetProperty("id").GetInt32()}";

        foreach (var reason in new[] { null, " ab " })
        {
            using var refused = await SendAsync(HttpMethod.Post, path + "/submit",
                new { rowVersion = draft.GetProperty("rowVersion").GetString(), reason });
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("PAYMENT_QS_REASON_REQUIRED");
        }
        (await ReadPaymentAsync(draft)).GetProperty("status").GetString().Should().Be("Draft");

        var submitted = await TransitionAsync("payment-requests", draft, "submit",
            new { rowVersion = draft.GetProperty("rowVersion").GetString(), reason = "Tạm ứng đợt 1" });
        var ready = await TransitionAsync("payment-requests", submitted, "validate");
        ready.GetProperty("noQsReason").GetString().Should().Be("Tạm ứng đợt 1");

        var line = await LockRunAsync(ready, "BGD");
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "BGD"));
        var batch = await ReadJsonAsync(await Client.GetAsync($"/api/finance/payment-batches/{line.BatchId}"));
        var qs = batch.GetProperty("items")[0].GetProperty("qs");
        qs.GetProperty("code").ValueKind.Should().Be(JsonValueKind.Null);
        qs.GetProperty("noQsReason").GetString().Should().Be("Tạm ứng đợt 1");

        // A line of a revision that has since been replaced says nothing.
        await WithDbAsync(async db =>
        {
            var payment = await db.PaymentRequests.SingleAsync(item => item.Id == ready.GetProperty("id").GetInt32());
            payment.RevisionNumber++;
            await db.SaveChangesAsync();
        });
        batch = await ReadJsonAsync(await Client.GetAsync($"/api/finance/payment-batches/{line.BatchId}"));
        batch.GetProperty("items")[0].GetProperty("qs").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Validate_ARequestSentBeforeTheRule_AsksTheAccountantForTheReason()
    {
        var fixture = await CreateFixtureAsync();
        await LoginAsAccountantAsync();
        var submitted = await TransitionAsync("payment-requests", await CreatePaymentAsync(fixture), "submit");
        await MakeSubcontractAsync(fixture.ContractId);
        var path = $"/api/finance/payment-requests/{submitted.GetProperty("id").GetInt32()}/validate";

        using var refused = await SendAsync(HttpMethod.Post, path,
            new { rowVersion = submitted.GetProperty("rowVersion").GetString() });
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("PAYMENT_QS_REASON_REQUIRED");

        var ready = await TransitionAsync("payment-requests", submitted, "validate",
            new { rowVersion = submitted.GetProperty("rowVersion").GetString(), reason = "Giải tỏa bảo lưu" });
        ready.GetProperty("noQsReason").GetString().Should().Be("Giải tỏa bảo lưu");
    }

    [Fact]
    public async Task PendingQsBatch_IsShownButDoesNotBlock_AndArchivedOrReversalOnesAreNot()
    {
        var fixture = await CreateFixtureAsync();
        await MakeSubcontractAsync(fixture.ContractId);
        var pending = await CreateApprovedDownstreamQsAsync(fixture);
        var archived = await CreateApprovedDownstreamQsAsync(fixture);
        var reversal = await CreateApprovedDownstreamQsAsync(fixture);
        var codes = await WithDbAsync(async db =>
        {
            var rows = await db.ConstructionQsBatches.Where(item => item.ContractId == fixture.ContractId).ToListAsync();
            rows.ForEach(item => item.Status = ConstructionReviewStatus.PendingCmReview);
            rows.Single(item => item.Id == archived).ArchivedAt = DateTime.UtcNow;
            rows.Single(item => item.Id == reversal).AdjustmentKind = ConstructionQsAdjustmentKind.Reversal;
            await db.SaveChangesAsync();
            return rows.Where(item => item.Id == pending).Select(item => item.Code).ToList();
        });
        await LoginAsAccountantAsync();
        var draft = await CreatePaymentAsync(fixture);

        var submitted = await TransitionAsync("payment-requests", draft, "submit",
            new { rowVersion = draft.GetProperty("rowVersion").GetString(), reason = "Tạm ứng đợt 1" });

        submitted.GetProperty("pendingQsCodes").EnumerateArray().Select(item => item.GetString())
            .Should().BeEquivalentTo(codes);
    }

    [Fact]
    public async Task ALineWithAQs_ShowsWhatWasAlreadyPaidWithoutOne()
    {
        var fixture = await CreateFixtureAsync();
        await MakeSubcontractAsync(fixture.ContractId);
        await SeedPaidPaymentAsync(fixture);
        var qsId = await CreateApprovedDownstreamQsAsync(fixture);
        await LoginAsAccountantAsync();
        using var created = await SendAsync(HttpMethod.Post, "/api/finance/payment-requests",
            ValidPayment(fixture.ContractId, fixture.VendorId, fixture.AccountantId, qsBatchId: qsId));
        var submitted = await TransitionAsync("payment-requests", await ReadJsonAsync(created), "submit");
        var line = await LockRunAsync(await TransitionAsync("payment-requests", submitted, "validate"), "BGD");

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "BGD"));
        var batch = await ReadJsonAsync(await Client.GetAsync($"/api/finance/payment-batches/{line.BatchId}"));

        var qs = batch.GetProperty("items")[0].GetProperty("qs");
        qs.GetProperty("code").GetString().Should().StartWith("QS-PAY-");
        var total = qs.GetProperty("otherBasisTotals").EnumerateArray().Should().ContainSingle().Subject;
        total.GetProperty("currency").GetString().Should().Be("VND");
        total.GetProperty("amount").GetDecimal().Should().Be(1000m);
    }

    [Fact]
    public async Task ALineWithoutAQs_ShowsPendingBatches_AndWhatWasAlreadyPaidWithOne()
    {
        var fixture = await CreateFixtureAsync();
        await MakeSubcontractAsync(fixture.ContractId);
        var paidQs = await CreateApprovedDownstreamQsAsync(fixture);
        await SeedPaidPaymentAsync(fixture);
        await WithDbAsync(async db =>
        {
            (await db.PaymentRequests.SingleAsync(item => item.ContractId == fixture.ContractId)).ConstructionQsBatchId = paidQs;
            await db.SaveChangesAsync();
        });
        var withCm = await CreateApprovedDownstreamQsAsync(fixture);
        var withPm = await CreateApprovedDownstreamQsAsync(fixture);
        var codes = await WithDbAsync(async db =>
        {
            var cm = await db.ConstructionQsBatches.SingleAsync(item => item.Id == withCm);
            var pm = await db.ConstructionQsBatches.SingleAsync(item => item.Id == withPm);
            cm.Status = ConstructionReviewStatus.PendingCmReview;
            pm.Status = ConstructionReviewStatus.PendingQsPmApproval;
            await db.SaveChangesAsync();
            return new[] { cm.Code, pm.Code };
        });
        await LoginAsAccountantAsync();
        var draft = await CreatePaymentAsync(fixture);
        var submitted = await TransitionAsync("payment-requests", draft, "submit",
            new { rowVersion = draft.GetProperty("rowVersion").GetString(), reason = "Tạm ứng đợt 1" });
        var line = await LockRunAsync(await TransitionAsync("payment-requests", submitted, "validate"), "BGD");

        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "BGD"));
        var batch = await ReadJsonAsync(await Client.GetAsync($"/api/finance/payment-batches/{line.BatchId}"));

        var qs = batch.GetProperty("items")[0].GetProperty("qs");
        qs.GetProperty("pendingCodes").EnumerateArray().Select(item => item.GetString()).Should().BeEquivalentTo(codes);
        var total = qs.GetProperty("otherBasisTotals").EnumerateArray().Should().ContainSingle().Subject;
        total.GetProperty("amount").GetDecimal().Should().Be(1000m);
    }

    private const string ConstructionHead = "DEPT_HEAD:CONSTRUCTION";

    private Task Login(string role) =>
        AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));

    private async Task<JsonElement> Post(string path, object payload)
    {
        using var response = await SendAsync(HttpMethod.Post, path, payload);
        response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Created);
        return await ReadJsonAsync(response);
    }

    private static string? Version(JsonElement row) => row.GetProperty("rowVersion").GetString();

    private async Task<long> Upload(string url, string name)
    {
        using var file = new ByteArrayContent(System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 " + name));
        using var body = new MultipartFormDataContent
        {
            { file, "file", name },
            { new StringContent("0"), "round" },
            { new StringContent("FineDocument"), "kind" },
        };
        using var response = await Client.PostAsync($"{url}/evidence", body);
        response.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(response)).GetProperty("evidence")[0].GetProperty("documentId").GetInt64();
    }

    private async Task<(FinanceFixture Fixture, string Url, string Path, JsonElement Fine)> SubmitFineAsync()
    {
        const string commander = "SITE_COMMANDER";
        var fixture = await CreateFixtureAsync();
        var pm = await WithDbAsync(async db =>
        {
            NihomeBackend.Data.WorkflowConfigSeeder.Seed(db);
            var pmId = await UserIdAsync(db, "PM");
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = fixture.ProjectId,
                UserId = await UserIdAsync(db, commander),
                Position = "Site commander",
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = pmId,
                UpdatedByUserId = pmId,
            });
            await db.SaveChangesAsync();
            return pmId;
        });
        var root = $"/api/operational-projects/{fixture.ProjectId}/hse-violations";
        await Login(commander);
        var draft = await Post(root, new
        {
            offlineClientId = Guid.NewGuid().ToString(),
            occurredAt = DateTime.UtcNow.AddDays(-1),
            location = "Tower A",
            category = "WorkingAtHeight",
            severity = "Low",
            description = "Missing edge protection",
            responsibleSiteUserId = pm,
        });
        var url = $"{root}/{draft.GetProperty("id").GetInt32()}";
        var reported = await Post($"{url}/report", new { rowVersion = Version(draft) });
        await Login(ConstructionHead);
        await Post($"{url}/confirm", new { rowVersion = Version(reported) });

        await Login(commander);
        (await Client.GetAsync($"{url}/fines")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await Login(ConstructionHead);
        var proposal = new
        {
            fixture.ContractId,
            penaltyClause = "Article 8",
            deductionClause = "Article 9",
            maximumAmount = 500m,
            amount = 300m,
            evidenceDocumentId = await Upload(url, "proof.pdf"),
        };
        await Login(commander);
        using var hidden = await Client.GetAsync($"{url}/evidence/{proposal.evidenceDocumentId}/content");
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await Login(ConstructionHead);
        var fine = await Post($"{url}/fines", proposal);
        var path = $"{url}/fines/{fine.GetProperty("id").GetInt32()}";
        using var candidates = await Client.GetAsync($"{path}/approval-candidates");
        (await ReadJsonAsync(candidates)).GetProperty("candidates").EnumerateArray()
            .Should().Contain(x => x.GetProperty("id").GetInt32() == pm);
        using var invalid = await SendAsync(
            HttpMethod.Post,
            $"{path}/submit",
            new
            {
                rowVersion = Version(fine),
                approverUserId = await WithDbAsync(db => UserIdAsync(db, commander)),
            });
        (await ReadJsonAsync(invalid)).GetProperty("code").GetString().Should().Be("HSE_FINE_APPROVER");
        fine = await Post($"{path}/submit", new { rowVersion = Version(fine), approverUserId = pm });
        var decision = new { rowVersion = Version(fine), approved = true };
        using var self = await SendAsync(HttpMethod.Post, $"{path}/decision", decision);
        self.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await Login("PM");
        using var forbidden = await SendAsync(HttpMethod.Post, $"{url}/fines", proposal);
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        return (fixture, url, path, fine);
    }

    private async Task<(FinanceFixture Fixture, string Url, string Path, JsonElement Fine)> EligibleFineAsync()
    {
        var (fixture, url, path, fine) = await SubmitFineAsync();
        fine = await Post($"{path}/decision", new { rowVersion = Version(fine), approved = true });
        await Login(ConstructionHead);
        var notice = await Upload(url, "notice.pdf");
        var consent = await Upload(url, "reply.pdf");
        var today = await WithDbAsync(db => DisplaySettings.TodayAsync(db, default));
        fine = await Post($"{path}/notify", new
        {
            rowVersion = Version(fine),
            notifiedOn = today,
            replyDueOn = today.AddDays(1),
            documentId = notice,
        });
        fine.GetProperty("eligible").GetBoolean().Should().BeFalse();
        using var reused = await SendAsync(
            HttpMethod.Post,
            $"{path}/consent",
            new { rowVersion = Version(fine), documentId = notice });
        (await ReadJsonAsync(reused)).GetProperty("code").GetString().Should().Be("HSE_FINE_CONSENT");
        fine = await Post($"{path}/consent", new { rowVersion = Version(fine), documentId = consent });
        fine.GetProperty("eligible").GetBoolean().Should().BeTrue();

        return (fixture, url, path, fine);
    }

    [Theory]
    [InlineData("decision", "Rejected")]
    [InlineData("cancel", "Cancelled")]
    public async Task HseFine_PendingFineCanBeRejectedOrCancelled(string action, string expected)
    {
        var (_, _, path, fine) = await SubmitFineAsync();
        fine.GetProperty("status").GetString().Should().Be("PendingApproval");
        await Login(action == "cancel" ? ConstructionHead : "PM");

        var result = await Post($"{path}/{action}", new
        {
            rowVersion = Version(fine),
            approved = false,
            reason = "Duplicate fine",
        });

        result.GetProperty("status").GetString().Should().Be(expected);
        result.GetProperty("eligible").GetBoolean().Should().BeFalse();
    }

    private static string BookedToday() => DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task HseFine_SeparateCollectionChecksAvailableBalanceAndReceipt()
    {
        var (_, url, path, fine) = await EligibleFineAsync();
        var receipt = await Upload(url, "receipt.pdf");
        var other = await Upload(url, "second.pdf");
        await LoginAsAccountantAsync();
        fine = await Post($"{path}/collect", new
        {
            rowVersion = Version(fine),
            documentId = receipt,
            amount = 100m,
            bookedOn = BookedToday(),
            reference = "PT-01",
        });
        fine.GetProperty("received").GetDecimal().Should().Be(100m);
        fine.GetProperty("available").GetDecimal().Should().Be(200m);

        async Task Refused(long documentId, decimal amount, string code)
        {
            using var response = await SendAsync(
                HttpMethod.Post,
                $"{path}/collect",
                new { rowVersion = Version(fine), documentId, amount, bookedOn = BookedToday(), reference = "PT-02" });
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be(code);
        }

        await Refused(other, 201m, "HSE_FINE_AMOUNT");
        await Refused(receipt, 100m, "HSE_FINE_RECEIPT_USED");
    }

    [Fact]
    public async Task HseFine_AccountantCollectsBeforeNoticeAndBoardReversesOnlyTheOriginalEntry()
    {
        var (_, url, path, fine) = await SubmitFineAsync();
        fine = await Post($"{path}/decision", new { rowVersion = Version(fine), approved = true });
        await Login(ConstructionHead);
        var receipt = await Upload(url, "receipt.pdf");
        object Collect() => new
        {
            rowVersion = Version(fine),
            documentId = receipt,
            amount = 300m,
            bookedOn = BookedToday(),
            reference = "PT-01",
        };
        using var denied = await SendAsync(HttpMethod.Post, $"{path}/collect", Collect());
        denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsAccountantAsync();
        using var list = await Client.GetAsync($"{url}/fines");
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        fine = await Post($"{path}/collect", Collect());
        fine.GetProperty("status").GetString().Should().Be("Collected");
        var collectionId = fine.GetProperty("events").EnumerateArray().Last().GetProperty("id").GetInt32();
        object Reverse() => new { rowVersion = Version(fine), collectionId, reason = "Wrong receipt", bookedOn = BookedToday() };
        using var forbidden = await SendAsync(HttpMethod.Post, $"{path}/reverse", Reverse());
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await Login("BGD");
        using var history = await Client.GetAsync($"{url}/fines");
        history.StatusCode.Should().Be(HttpStatusCode.OK);
        using var noReason = await SendAsync(
            HttpMethod.Post,
            $"{path}/reverse",
            new { rowVersion = Version(fine), collectionId });
        noReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(noReason)).GetProperty("code").GetString().Should().Be("HSE_FINE_REASON");
        fine = await Post($"{path}/reverse", Reverse());
        fine.GetProperty("received").GetDecimal().Should().Be(0m);
        fine.GetProperty("available").GetDecimal().Should().Be(300m);
        var events = fine.GetProperty("events").EnumerateArray().ToArray();
        events[^2].GetProperty("reversed").GetBoolean().Should().BeTrue();
        events[^1].GetProperty("action").GetString().Should().Be("Reverse");
        events[^1].GetProperty("amount").GetDecimal().Should().Be(-300m);
        events[^1].GetProperty("documentId").GetInt64().Should().Be(receipt);
        events[^1].GetProperty("reason").GetString().Should().Be("Wrong receipt");

        await LoginAsAccountantAsync();
        fine = await Post($"{path}/collect", Collect());
        fine.GetProperty("received").GetDecimal().Should().Be(300m);
        await Login("BGD");
        using var again = await SendAsync(HttpMethod.Post, $"{path}/reverse", Reverse());
        again.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(again)).GetProperty("code").GetString().Should().Be("HSE_FINE_COLLECTION_INVALID");
    }

    [Fact]
    public async Task HseFine_CancelledViolationCannotBeDisputedAgain()
    {
        var (_, url, path, fine) = await EligibleFineAsync();
        fine = await Post($"{path}/dispute", new { rowVersion = Version(fine), reason = "Vendor objects" });
        await Login("PM");
        fine = await Post($"{path}/resolve", new
        {
            rowVersion = Version(fine),
            documentId = await Upload(url, "resolution.pdf"),
            amount = 0m,
        });
        await Login(ConstructionHead);
        using var latest = await Client.GetAsync(url);
        var violation = await ReadJsonAsync(latest);
        var cancelled = await Post(
            $"{url}/cancel",
            new { rowVersion = Version(violation), reason = "Invalid report" });
        cancelled.GetProperty("status").GetString().Should().Be("Cancelled");

        using var response = await SendAsync(
            HttpMethod.Post,
            $"{path}/dispute",
            new { rowVersion = Version(fine), reason = "Second objection" });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("HSE_FINE_STATE");
    }

    [Theory]
    [InlineData(PaymentRequestStatus.ReadyForApproval)]
    [InlineData(PaymentRequestStatus.Approved)]
    [InlineData(PaymentRequestStatus.Paid)]
    public async Task HseFine_DisputeStopsPendingPaymentsOrRefundsPaidExcess(PaymentRequestStatus whenDisputed)
    {
        var (fixture, url, path, fine) = await EligibleFineAsync();
        await Login("DEPT_HEAD:CRM");
        using (var impact = await Client.GetAsync($"/api/contracts/{fixture.ContractId}/deletion-impact"))
            (await ReadJsonAsync(impact)).GetProperty("items").EnumerateArray()
                .Single(x => x.GetProperty("key").GetString() == "construction.hseFines")
                .GetProperty("action").GetString().Should().Be("Block");
        await LoginAsAccountantAsync();
        var submitted = await TransitionAsync("payment-requests", await CreatePaymentAsync(fixture), "submit");
        var ready = await TransitionAsync("payment-requests", submitted, "validate");
        ready.GetProperty("invoiceAmount").GetDecimal().Should().Be(1000m);
        ready.GetProperty("fineDeduction").GetDecimal().Should().Be(300m);
        ready.GetProperty("netAmount").GetDecimal().Should().Be(700m);
        var line = await LockRunAsync(ready, "BGD");
        if (whenDisputed != PaymentRequestStatus.ReadyForApproval)
        {
            (await DecideLineAsync(line, ready, "BGD")).EnsureSuccessStatusCode();
            ready = await ReadPaymentAsync(ready);
        }

        if (whenDisputed == PaymentRequestStatus.Paid)
        {
            await LoginAsAccountantAsync();
            await TransitionAsync("payment-requests", ready, "pay");
        }

        await Login(ConstructionHead);
        using var latest = await Client.GetAsync($"{url}/fines");
        fine = (await ReadJsonAsync(latest))[0];
        fine = await Post($"{path}/dispute", new { rowVersion = Version(fine), reason = "Vendor objects" });
        if (whenDisputed == PaymentRequestStatus.Paid)
        {
            fine.GetProperty("received").GetDecimal().Should().Be(300m);
            await Login("PM");
            var resolution = await Upload(url, "resolution.pdf");
            await Post($"{path}/resolve", new { rowVersion = Version(fine), documentId = resolution, amount = 120m });
            await LoginAsAccountantAsync();
            var next = await Post(
                "/api/finance/payment-requests",
                ValidPayment(fixture.ContractId, fixture.VendorId, fixture.AccountantId, invoiceNumber: "INV-REFUND"));
            var nextSubmitted = await TransitionAsync("payment-requests", next, "submit");
            var refund = await TransitionAsync("payment-requests", nextSubmitted, "validate");
            refund.GetProperty("fineDeduction").GetDecimal().Should().Be(-180m);
            refund.GetProperty("netAmount").GetDecimal().Should().Be(1180m);
            return;
        }
        await LoginAsAccountantAsync();
        using var blocked = whenDisputed == PaymentRequestStatus.Approved
            ? await SendAsync(
                HttpMethod.Post,
                $"/api/finance/payment-requests/{ready.GetProperty("id").GetInt32()}/pay",
                new { rowVersion = Version(ready) })
            : await DecideLineAsync(line, ready, "BGD");
        (await ReadJsonAsync(blocked)).GetProperty("code").GetString().Should().Be("HSE_FINE_RECHECK_REQUIRED");
        await LoginAsAccountantAsync();
        var revised = await TransitionAsync(
            "payment-requests",
            ready,
            "revise",
            new { rowVersion = Version(ready), reason = "Disputed fine" });
        var resubmitted = await TransitionAsync("payment-requests", revised, "submit");
        var checkedAgain = await TransitionAsync("payment-requests", resubmitted, "validate");
        checkedAgain.GetProperty("netAmount").GetDecimal().Should().Be(1000m);
    }

    private Task LoginAsAccountantAsync() =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));

    private static string SitePaymentPath(int projectId) =>
        $"/api/operational-projects/{projectId}/finance/payment-requests";

    private Task AddSitePaymentMemberAsync(int projectId, string roleCode) => WithDbAsync(async db =>
    {
        var pmId = await UserIdAsync(db, "PM");
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = projectId,
            UserId = await UserIdAsync(db, roleCode),
            Position = "Site team",
            StartedAt = DateTime.UtcNow,
            CreatedByUserId = pmId,
            UpdatedByUserId = pmId,
        });
        await db.SaveChangesAsync();
    });

    private static object SitePayment(FinanceFixture fixture, int? qsId = null, string? rowVersion = null,
        object[]? attachments = null) => new
        {
            contractId = fixture.ContractId,
            vendorId = fixture.VendorId,
            supplierInvoiceNumber = "INV-SITE-001",
            invoiceDate = "2026-08-01",
            invoiceAmount = 1000m,
            receivedAt = new DateTime(2026, 8, 2, 1, 0, 0, DateTimeKind.Utc),
            assignedAccountantUserId = fixture.AccountantId,
            constructionQsBatchId = qsId,
            attachments = attachments ?? [],
            rowVersion,
        };

    private async Task<JsonElement> UploadSitePaymentAsync(string path, JsonElement payment, string name, Guid key)
    {
        using var file = new ByteArrayContent(System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 " + name));
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        using var form = new MultipartFormDataContent
        {
            { file, "file", name },
            { new StringContent(key.ToString()), "retryKey" },
            { new StringContent(Version(payment)!), "rowVersion" },
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{path}/attachments") { Content = form };
        request.Headers.Add("Idempotency-Key", key.ToString());
        using var response = await Client.SendAsync(request);
        response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Created);
        return await ReadJsonAsync(response);
    }

    private async Task<HttpResponseMessage> DeleteSitePaymentAttachmentAsync(string path, int attachmentId, JsonElement payment)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{path}/attachments/{attachmentId}");
        request.Headers.Add("If-Match", CrmConcurrency.ToEntityTag(Version(payment)!));
        return await Client.SendAsync(request);
    }

    private async Task AssertSitePaymentContentAsync(string path, string fileName)
    {
        using var response = await Client.GetAsync(path);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/pdf");
        (await response.Content.ReadAsStringAsync()).Should().Be("%PDF-1.4 " + fileName);
    }

    private Task MakeSubcontractAsync(int contractId) => WithDbAsync(async db =>
    {
        (await db.Contracts.SingleAsync(item => item.Id == contractId)).Type = ContractType.Subcontract;
        await db.SaveChangesAsync();
    });

    private async Task<FinanceFixture> CreateFixtureAsync() => await WithDbAsync(async db =>
    {
        var accountantId = await UserIdAsync(db, "ACCOUNTANT");
        var pmId = await UserIdAsync(db, "PM");
        var vendor = new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = $"V-{Guid.NewGuid():N}"[..16],
            CompanyName = "Finance Test Vendor",
            VendorType = VendorType.Supplier,
        };
        var customer = new Customer { Type = CustomerType.Company, Name = "Finance Test Customer", SourceCode = "referral" };
        db.AddRange(vendor, customer);
        await db.SaveChangesAsync();
        var project = new OperationalProject
        {
            Code = $"PJ-FIN-{Guid.NewGuid():N}"[..30],
            Name = "Finance Test Project",
            CustomerId = customer.Id,
            ProjectManagerUserId = pmId,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        var contract = new Contract
        {
            ContractNumber = $"HD-FIN-{Guid.NewGuid():N}"[..30],
            CustomerId = customer.Id,
            VendorId = vendor.Id,
            OperationalProjectId = project.Id,
            Direction = ContractDirection.Downstream,
            Type = ContractType.Supply,
            Status = ContractStatus.InProgress,
            SignedDate = new DateTime(2026, 7, 1),
            Value = 100_000m,
        };
        db.Contracts.Add(contract);
        await db.SaveChangesAsync();
        return new FinanceFixture(project.Id, contract.Id, vendor.Id, accountantId);
    });

    private async Task<JsonElement> CreatePaymentAsync(FinanceFixture fixture)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/finance/payment-requests",
            ValidPayment(fixture.ContractId, fixture.VendorId, fixture.AccountantId));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return await ReadJsonAsync(response);
    }

    private static object ValidPayment(int contractId, int vendorId, int accountantId,
        string? rowVersion = null, int? qsBatchId = null, string invoiceDate = "2026-08-01",
        DateTime? receivedAt = null, string invoiceNumber = "INV-2026-001") => new
        {
            contractId,
            vendorId,
            supplierInvoiceNumber = invoiceNumber,
            invoiceDate,
            invoiceAmount = 1000m,
            currency = "VND",
            receivedAt = receivedAt ?? new DateTime(2026, 8, 2, 1, 0, 0, DateTimeKind.Utc),
            assignedAccountantUserId = accountantId,
            constructionQsBatchId = qsBatchId,
            attachments = new[] { new { fileName = "invoice.pdf", filePath = "/files/finance/invoice.pdf" } },
            rowVersion,
        };

    private async Task<int> SeedPaidPaymentAsync(FinanceFixture fixture) => await WithDbAsync(async db =>
    {
        var payment = new PaymentRequest
        {
            Code = $"PAY-{Guid.NewGuid():N}"[..20],
            ContractId = fixture.ContractId,
            VendorId = fixture.VendorId,
            SupplierInvoiceNumber = $"INV-{Guid.NewGuid():N}"[..25],
            InvoiceDate = new DateOnly(2026, 7, 1),
            InvoiceAmount = 1000m,
            Status = PaymentRequestStatus.Paid,
            ReceivedAt = new DateTime(2026, 7, 1),
            ValidatedAt = new DateTime(2026, 7, 2),
            AssignedAccountantUserId = fixture.AccountantId,
            PaidAt = new DateTime(2026, 7, 5),
            PaidByUserId = fixture.AccountantId,
            CreatedByUserId = fixture.AccountantId,
        };
        db.PaymentRequests.Add(payment);
        await db.SaveChangesAsync();
        return payment.Id;
    });

    private async Task<int> SeedClosedPeriodAsync(int year, int month) => await WithDbAsync(async db =>
    {
        var existing = await db.AccountingPeriods.SingleOrDefaultAsync(item => item.Year == year && item.Month == month);
        if (existing is not null) return existing.Id;
        var period = new AccountingPeriod
        {
            Year = year,
            Month = month,
            PeriodStartUtc = new DateTime(year, month, 1).AddHours(-7),
            PeriodEndUtc = new DateTime(year, month, 1).AddMonths(1).AddHours(-7),
            Status = AccountingPeriodStatus.Closed,
            ClosedAt = DateTime.UtcNow,
            CloseReason = "Test close",
        };
        db.AccountingPeriods.Add(period);
        await db.SaveChangesAsync();
        return period.Id;
    });

    /// <summary>Approval happens line by line in a locked run; BGD is the chosen approver here.</summary>
    private async Task<JsonElement> ApproveInRunAsync(JsonElement ready)
    {
        using var response = await DecideLineAsync(await LockRunAsync(ready, "BGD"), ready, "BGD");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await ReadPaymentAsync(ready);
    }

    private Task<(int BatchId, int ItemId)> LockRunAsync(JsonElement ready, string approverRole) => WithDbAsync(
        async db => await PaymentRunFixture.LockAsync(db, ready.GetProperty("id").GetInt32(),
            await UserIdAsync(db, approverRole)));

    private Task ChooseApproverAsync(int batchId, string approverRole) => WithDbAsync(async db =>
    {
        (await db.PaymentBatches.SingleAsync(batch => batch.Id == batchId)).ApproverUserId =
            await UserIdAsync(db, approverRole);
        await db.SaveChangesAsync();
    });

    private async Task<HttpResponseMessage> DecideLineAsync((int BatchId, int ItemId) line, JsonElement ready,
        string role)
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
        return await SendAsync(HttpMethod.Post,
            $"/api/finance/payment-batches/{line.BatchId}/items/{line.ItemId}/decision",
            new { approved = true, rowVersion = ready.GetProperty("rowVersion").GetString() });
    }

    private async Task<JsonElement> ReadPaymentAsync(JsonElement current)
    {
        using var response = await Client.GetAsync("/api/finance/payment-requests");
        response.EnsureSuccessStatusCode();
        var id = current.GetProperty("id").GetInt32();
        return (await ReadJsonAsync(response)).EnumerateArray()
            .Single(item => item.GetProperty("id").GetInt32() == id);
    }

    private async Task<JsonElement> TransitionAsync(string root, JsonElement current, string action, object? payload = null)
    {
        payload ??= new { rowVersion = current.GetProperty("rowVersion").GetString() };
        using var response = await SendAsync(HttpMethod.Post,
            $"/api/finance/{root}/{current.GetProperty("id").GetInt32()}/{action}", payload);
        response.EnsureSuccessStatusCode();
        return await ReadJsonAsync(response);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object body)
    {
        using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private static Task<int> UserIdAsync(NihomeBackend.Data.AppDbContext db, string roleCode) => db.Users
        .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode.GetValueOrDefault(
            roleCode, TestDataSeeder.AdminPhone))
        .Select(user => user.Id).SingleAsync();

    private Task<int> CreateApprovedDownstreamQsAsync(FinanceFixture fixture, int? supersedesId = null) =>
        WithDbAsync(async db =>
        {
            var qsUserId = await UserIdAsync(db, "SITE_QS");
            var qs = new ConstructionQsBatch
            {
                OperationalProjectId = fixture.ProjectId,
                ContractId = fixture.ContractId,
                Code = $"QS-PAY-{Guid.NewGuid():N}"[..30],
                Direction = ConstructionQsDirection.Downstream,
                Status = ConstructionReviewStatus.CmApproved,
                RecordState = ConstructionQsRecordState.Active,
                IsActiveLineage = true,
                SupersedesBatchId = supersedesId,
                AdjustmentKind = supersedesId.HasValue
                    ? ConstructionQsAdjustmentKind.SupersedingCorrection : ConstructionQsAdjustmentKind.Original,
                WbsCode = "STRUCTURE-01",
                PeriodFrom = new DateTime(2026, 8, 1),
                PeriodTo = new DateTime(2026, 8, 31),
                CertifiedAmount = 1_000m,
                Description = "CM-approved downstream structural works",
                CreatedByUserId = qsUserId,
                Lines = [new ConstructionQsBatchLine
                {
                    ItemCode = "STRUCTURE-CONCRETE",
                    Description = "Concrete works",
                    Unit = "m3",
                    Quantity = 1m,
                    UnitPrice = 1_000m,
                    Amount = 1_000m,
                }],
            };
            db.ConstructionQsBatches.Add(qs);
            await db.SaveChangesAsync();
            return qs.Id;
        });

    private sealed record FinanceFixture(int ProjectId, int ContractId, int VendorId, int AccountantId);
}
