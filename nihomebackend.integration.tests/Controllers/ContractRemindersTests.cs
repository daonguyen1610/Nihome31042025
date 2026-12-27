using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class ContractRemindersTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task InFlightEmailLocksDirectionBeforeHistoryExists()
    {
        var held = new HeldReminderEmail();
        using var app = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailService>();
            services.AddSingleton<IEmailService>(held);
        }));
        using var client = app.CreateClient();
        await AuthTestHelper.AuthenticateAsync(client, AuthTestHelper.LoginAsSuperAdminAsync);
        int contractId, vendorId;
        using (var seedScope = app.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var owner = await db.Users.SingleAsync(item => item.PhoneNumber == TestDataSeeder.SuperAdminPhone);
            var customer = new Customer
            {
                Name = "An Phú held SMTP owner",
                SourceCode = "marketing",
                OwnerUserId = owner.Id,
                Contacts = [new() { FullName = "Mai Anh", Email = "held@example.test", IsPrimary = true }]
            };
            var project = new OperationalProject { Code = $"HELD-{Guid.NewGuid():N}", Name = "An Phú held SMTP review", Customer = customer, CreatedByUserId = owner.Id };
            var vendor = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = $"HELD-{Guid.NewGuid():N}"[..30], CompanyName = "An Phú electrical supplier", VendorType = VendorType.Supplier, Email = "supplier@example.test", CreatedByUserId = owner.Id };
            var contract = new Contract
            {
                ContractNumber = $"HELD-{Guid.NewGuid():N}",
                Customer = customer,
                OperationalProject = project,
                OwnerUserId = owner.Id,
                Direction = ContractDirection.Upstream,
                Type = ContractType.DesignAndBuild,
                Status = ContractStatus.Signed,
                SignedDate = DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).AddDays(-30),
                EndDate = DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).AddDays(30)
            };
            db.AddRange(contract, vendor); await db.SaveChangesAsync(); contractId = contract.Id; vendorId = vendor.Id;
        }
        var preview = await client.PostAsJsonAsync($"/api/contracts/{contractId}/reminders/preview", new { kind = "Renewal", reminderDate = DateOnly.FromDateTime(DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone)).ToString("yyyy-MM-dd") });
        preview.EnsureSuccessStatusCode();
        var token = (await ReadJsonAsync(preview)).GetProperty("previewToken").GetString();
        (await client.PostAsJsonAsync($"/api/contracts/{contractId}/reminders", new { previewToken = token })).EnsureSuccessStatusCode();
        using var workerScope = app.Services.CreateScope();
        var send = workerScope.ServiceProvider.GetRequiredService<ContractReminderService>().SendDueAsync();
        try
        {
            await held.Entered.Task.WaitAsync(TimeSpan.FromSeconds(20));
            using (var inspectScope = app.Services.CreateScope())
            {
                var db = inspectScope.ServiceProvider.GetRequiredService<AppDbContext>();
                (await db.ContractCareActivities.CountAsync(item => item.ContractId == contractId)).Should().Be(0);
                (await db.ContractReminders.SingleAsync(item => item.ContractId == contractId)).Status.Should().Be("Sending");
            }
            var before = await ReadJsonAsync(await client.GetAsync($"/api/contracts/{contractId}"));
            var payload = JsonNode.Parse(before.GetRawText())!.AsObject();
            payload["direction"] = "Downstream"; payload["type"] = "Supply"; payload["vendorId"] = vendorId;
            var update = await client.PutAsJsonAsync($"/api/contracts/{contractId}", payload);
            update.StatusCode.Should().Be(HttpStatusCode.BadRequest, await update.Content.ReadAsStringAsync());
            (await ReadJsonAsync(update)).GetProperty("code").GetString().Should().Be("CONTRACT_REMINDER_DIRECTION_LOCKED");
            var after = await ReadJsonAsync(await client.GetAsync($"/api/contracts/{contractId}"));
            foreach (var field in new[] { "direction", "type", "vendorId", "rowVersion" }) after.GetProperty(field).GetRawText().Should().Be(before.GetProperty(field).GetRawText());
        }
        finally { held.Release.TrySetResult(); await send; }
        var history = await client.GetAsync($"/api/contracts/{contractId}/care-activities");
        history.EnsureSuccessStatusCode();
        (await ReadJsonAsync(history)).GetProperty("total").GetInt32().Should().Be(1);
        held.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData("Sending", true, true)]
    [InlineData("Sent", true, true)]
    [InlineData("NeedsReview", true, true)]
    [InlineData("NeedsReview", false, false)]
    [InlineData("Scheduled", false, false)]
    [InlineData("Cancelled", false, false)]
    public async Task DirectionLockDependsOnDeliveryAttempt_NotCurrentStatus(string status, bool attempted, bool locked)
    {
        var id = await SeedAsync(); await LoginAsync("SUPER_ADMIN");
        var vendorId = await WithDbAsync(async db =>
        {
            var contract = await db.Contracts.SingleAsync(item => item.Id == id);
            var project = new OperationalProject { Code = $"REM-{Guid.NewGuid():N}", Name = "An Phú direction test", CustomerId = contract.CustomerId, CreatedByUserId = contract.OwnerUserId!.Value };
            var vendor = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = $"REM-{Guid.NewGuid():N}"[..30], CompanyName = "An Phú equipment", VendorType = VendorType.Supplier, Email = "supplier@example.test", CreatedByUserId = contract.OwnerUserId.Value };
            db.AddRange(project, vendor); await db.SaveChangesAsync(); contract.OperationalProjectId = project.Id;
            // A contract with construction keeps its direction for gate 6, whatever its reminders say.
            contract.Type = ContractType.Design;
            db.ContractReminders.Add(new ContractReminder
            {
                ContractId = id,
                Status = status,
                AttemptedAt = attempted ? DateTime.UtcNow : null,
                CreatedByUserId = contract.OwnerUserId.Value,
                PreviewHash = Guid.NewGuid().ToString("N"),
                ToEmail = "test@example.test",
                Subject = "Test",
                Body = "<p>Test</p>"
            });
            await db.SaveChangesAsync(); return vendor.Id;
        });
        var before = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{id}"));
        var payload = JsonNode.Parse(before.GetRawText())!.AsObject(); payload["direction"] = "Downstream"; payload["type"] = "Supply"; payload["vendorId"] = vendorId;
        var update = await Client.PutAsJsonAsync($"/api/contracts/{id}", payload);
        update.StatusCode.Should().Be(locked ? HttpStatusCode.BadRequest : HttpStatusCode.OK, await update.Content.ReadAsStringAsync());
        if (locked) (await ReadJsonAsync(update)).GetProperty("code").GetString().Should().Be("CONTRACT_REMINDER_DIRECTION_LOCKED");
    }

    private sealed class HeldReminderEmail : IEmailService
    {
        public readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Calls;
        public async Task SendEmailAsync(string to, string subject, string body)
        { Interlocked.Increment(ref Calls); Entered.TrySetResult(); await Release.Task; }
        public Task SendEmailWithAttachmentAsync(string to, string subject, string body, EmailAttachment attachment, CancellationToken ct = default) => throw new NotSupportedException();
    }
    private Task<int> SeedAsync(string role = "SALE", ContractStatus status = ContractStatus.Signed,
        ContractDirection direction = ContractDirection.Upstream) => WithDbAsync(async db =>
    {
        var phone = TestDataSeeder.BusinessRolePhonesByCode[role];
        var owner = await db.Users.SingleAsync(item => item.PhoneNumber == phone);
        var contract = new Contract
        {
            ContractNumber = $"REM-{Guid.NewGuid():N}",
            OwnerUserId = owner.Id,
            Customer = new Customer
            {
                Name = "Nhà máy An Phú",
                SourceCode = "marketing",
                OwnerUserId = owner.Id,
                Contacts = [new() { FullName = "Mai Anh", Email = "mai.anh@example.test", IsPrimary = true }]
            },
            Direction = direction,
            Type = ContractType.DesignAndBuild,
            Status = status,
            EndDate = DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).AddDays(30),
            SignedDate = DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).AddDays(-30),
        };
        db.Contracts.Add(contract); await db.SaveChangesAsync(); return contract.Id;
    });

    private async Task LoginAsync(string role = "SALE") =>
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));

    private Task<HttpResponseMessage> PreviewAsync(int id, string kind = "Renewal", int days = 1) =>
        Client.PostAsJsonAsync($"/api/contracts/{id}/reminders/preview", new
        { kind, reminderDate = DateOnly.FromDateTime(DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone).AddDays(days)).ToString("yyyy-MM-dd") });

    private async Task<string> TokenAsync(int id, string kind = "Renewal", int days = 1)
    {
        var response = await PreviewAsync(id, kind, days);
        response.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(response)).GetProperty("previewToken").GetString()!;
    }

    [Theory]
    [InlineData("Renewal")]
    [InlineData("End")]
    public async Task Owner_PreviewsSchedulesAndCancels_WithReplayProtection(string kind)
    {
        var id = await SeedAsync(); await LoginAsync();
        var token = await TokenAsync(id, kind);
        var first = await Client.PostAsJsonAsync($"/api/contracts/{id}/reminders", new { previewToken = token });
        first.EnsureSuccessStatusCode();
        var reminder = await ReadJsonAsync(first);
        var repeated = await Client.PostAsJsonAsync($"/api/contracts/{id}/reminders", new { previewToken = token });
        repeated.EnsureSuccessStatusCode();
        (await ReadJsonAsync(repeated)).GetProperty("id").GetInt32().Should().Be(reminder.GetProperty("id").GetInt32());
        var secondToken = await TokenAsync(id, kind);
        (await Client.PostAsJsonAsync($"/api/contracts/{id}/reminders", new { previewToken = secondToken })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var list = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{id}/reminders"));
        list.GetArrayLength().Should().Be(1);
        (await Client.PostAsync($"/api/contracts/{id}/reminders/{reminder.GetProperty("id").GetInt32()}/cancel", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await TokenAsync(id, kind)).Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task UnauthenticatedAndReadOnlyRoles_CannotSchedule()
    {
        var id = await SeedAsync();
        (await PreviewAsync(id)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await LoginAsync("ACCOUNTANT");
        (await PreviewAsync(id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.PostAsJsonAsync($"/api/contracts/{id}/reminders", new { previewToken = "forged" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task NonOwnerCannotAccessScheduleOrUseAnotherOwnersPreview()
    {
        var id = await SeedAsync("DEPT_HEAD:CRM"); await LoginAsync("DEPT_HEAD:CRM");
        var token = await TokenAsync(id);
        await LoginAsync();
        (await Client.GetAsync($"/api/contracts/{id}/reminders")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await PreviewAsync(id)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.PostAsJsonAsync($"/api/contracts/{id}/reminders", new { previewToken = token })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(ContractStatus.Draft, ContractDirection.Upstream)]
    [InlineData(ContractStatus.Cancelled, ContractDirection.Upstream)]
    [InlineData(ContractStatus.Settled, ContractDirection.Upstream)]
    [InlineData(ContractStatus.Liquidated, ContractDirection.Upstream)]
    [InlineData(ContractStatus.Signed, ContractDirection.Downstream)]
    public async Task IneligibleContractsCannotPreview(ContractStatus status, ContractDirection direction)
    {
        var id = await SeedAsync(status: status, direction: direction); await LoginAsync();
        (await PreviewAsync(id)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("Unknown", 1)]
    [InlineData("Renewal", -1)]
    public async Task InvalidKindOrPastDateRejected(string kind, int days)
    {
        var id = await SeedAsync(); await LoginAsync();
        (await PreviewAsync(id, kind, days)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangedContractOrTemplateInvalidatesPreview()
    {
        var id = await SeedAsync(); await LoginAsync();
        var token = await TokenAsync(id);
        await WithDbAsync(async db => { var contract = await db.Contracts.FindAsync(id); contract!.EndDate = contract.EndDate!.Value.AddDays(1); await db.SaveChangesAsync(); });
        (await Client.PostAsJsonAsync($"/api/contracts/{id}/reminders", new { previewToken = token })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var missing = await Client.PostAsJsonAsync($"/api/contracts/{id}/reminders", new { previewToken = "forged" });
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{id}/reminders"))).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task DueWorkerPersistsDeliveryAndHistory_AndDeleteDisclosesSchedules()
    {
        var id = await SeedAsync(); await LoginAsync();
        var token = await TokenAsync(id, days: 0);
        (await Client.PostAsJsonAsync($"/api/contracts/{id}/reminders", new { previewToken = token })).EnsureSuccessStatusCode();
        using (var scope = Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<ContractReminderService>().SendDueAsync();
        var list = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{id}/reminders"));
        list[0].GetProperty("status").GetString().Should().Be("Sent");
        await WithDbAsync(async db => (await db.ContractCareActivities.CountAsync(item => item.ContractId == id)).Should().Be(1));
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{id}/deletion-impact"));
        impact.ToString().Should().Contain("contract.reminders");
        await LoginAsync("SUPER_ADMIN");
        var contract = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{id}"));
        var deleted = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/contracts/{id}")
        {
            Content = JsonContent.Create(new
            {
                confirmation = impact.GetProperty("requiredConfirmation").GetString(),
                planToken = impact.GetProperty("planToken").GetString(),
                rowVersion = contract.GetProperty("rowVersion").GetString()
            })
        });
        deleted.IsSuccessStatusCode.Should().BeTrue(await deleted.Content.ReadAsStringAsync());
        await WithDbAsync(async db => (await db.ContractReminders.CountAsync(item => item.ContractId == id)).Should().Be(0));
    }

    [Fact]
    public async Task AdminTemplatesValidateAndPreserveOtherEmailTypes()
    {
        await LoginAsync();
        (await Client.GetAsync("/api/site-settings/contract-reminder-templates")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await LoginAsync("SUPER_ADMIN");
        var original = await Client.GetStringAsync("/api/site-settings/email-templates");
        var data = new
        {
            renewalSubject = "Gia hạn {{contractNumber}}",
            renewalBody = "<p>{{customerName}} {{contractNumber}} {{endDate}}</p>",
            endSubject = "Kết thúc {{contractNumber}}",
            endBody = "<p>{{contractNumber}} {{endDate}}</p>"
        };
        (await Client.PutAsJsonAsync("/api/site-settings/contract-reminder-templates", data)).EnsureSuccessStatusCode();
        (await Client.GetStringAsync("/api/site-settings/email-templates")).Should().Be(original);
        (await Client.PutAsJsonAsync("/api/site-settings/contract-reminder-templates", new { data.renewalSubject, data.renewalBody, data.endSubject, endBody = "<script>{{contractNumber}}{{endDate}}</script>" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AlternateContactIsSelected_AndForeignOrInvalidContactsAreRejected()
    {
        var id = await SeedAsync(); var otherId = await SeedAsync(); await LoginAsync();
        var contacts = await WithDbAsync(async db =>
        {
            var customerId = await db.Contracts.Where(item => item.Id == id).Select(item => item.CustomerId).SingleAsync();
            var contact = new CustomerContact { CustomerId = customerId, FullName = "Đại diện tài chính An Phú", Email = "finance.anphu@example.test" };
            db.CustomerContacts.Add(contact); await db.SaveChangesAsync();
            var foreign = await db.CustomerContacts.Where(item => item.CustomerId == db.Contracts.Where(c => c.Id == otherId).Select(c => c.CustomerId).First()).Select(item => item.Id).FirstAsync();
            return (contact.Id, Foreign: foreign);
        });
        foreach (var contactId in new[] { contacts.Id, contacts.Foreign, 0 })
        {
            var response = await Client.PostAsJsonAsync($"/api/contracts/{id}/reminders/preview", new
            { kind = "End", reminderDate = DateOnly.FromDateTime(DisplaySettings.TodayIn(DisplaySettings.VietnamTimeZone)).ToString("yyyy-MM-dd"), contactId });
            response.StatusCode.Should().Be(contactId == contacts.Id ? HttpStatusCode.OK : HttpStatusCode.BadRequest);
            if (response.IsSuccessStatusCode) (await ReadJsonAsync(response)).GetProperty("toEmail").GetString().Should().Be("finance.anphu@example.test");
        }
    }

    [Fact]
    public async Task SendingBlocksDeletionAndCancellation_AndScheduleInvalidatesDeletionPlan()
    {
        var id = await SeedAsync(); await LoginAsync("SUPER_ADMIN");
        var oldPlan = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{id}/deletion-impact"));
        var token = await TokenAsync(id);
        var scheduled = await ReadJsonAsync(await Client.PostAsJsonAsync($"/api/contracts/{id}/reminders", new { previewToken = token }));
        var reminderId = scheduled.GetProperty("id").GetInt32();
        var contract = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{id}"));
        var deleted = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/contracts/{id}")
        {
            Content = JsonContent.Create(new
            {
                confirmation = oldPlan.GetProperty("requiredConfirmation").GetString(),
                planToken = oldPlan.GetProperty("planToken").GetString(),
                rowVersion = contract.GetProperty("rowVersion").GetString()
            })
        });
        deleted.StatusCode.Should().Be(HttpStatusCode.Conflict);
        await WithDbAsync(async db => { var reminder = await db.ContractReminders.FindAsync(reminderId); reminder!.Status = "Sending"; await db.SaveChangesAsync(); });
        (await Client.PostAsync($"/api/contracts/{id}/reminders/{reminderId}/cancel", null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/contracts/{id}/deletion-impact"));
        var group = impact.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("key").GetString() == "contract.remindersSending");
        impact.GetProperty("canDelete").GetBoolean().Should().BeFalse();
        group.GetProperty("action").GetString().Should().Be("Block");
        group.GetProperty("count").GetInt32().Should().Be(1);
        var blocked = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/contracts/{id}")
        {
            Content = JsonContent.Create(new
            {
                confirmation = impact.GetProperty("requiredConfirmation").GetString(),
                planToken = impact.GetProperty("planToken").GetString(),
                rowVersion = contract.GetProperty("rowVersion").GetString()
            })
        });
        blocked.IsSuccessStatusCode.Should().BeFalse();
        (await Client.GetAsync($"/api/contracts/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        await WithDbAsync(async db => (await db.ContractReminders.SingleAsync(item => item.Id == reminderId)).Status.Should().Be("Sending"));
    }
}
