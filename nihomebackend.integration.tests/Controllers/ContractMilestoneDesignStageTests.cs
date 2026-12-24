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
}
