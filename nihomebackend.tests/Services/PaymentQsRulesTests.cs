using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.Tests.Services;

public sealed class PaymentQsRulesTests
{
    [Fact]
    public void NoQsReason_SurvivesAValidationWithoutOne_AndIsForgottenAfterAReturnToDraft()
    {
        var request = Request(ContractType.Subcontract,
            (PaymentRequestStatus.UnderValidation, "Tạm ứng đợt 1"), (PaymentRequestStatus.ReadyForApproval, null));
        Assert.Equal("Tạm ứng đợt 1", PaymentQsRules.NoQsReason(request));

        // A note the accountant adds while validating does not replace the sender's reason.
        request.Events.Add(Event(3, PaymentRequestStatus.ReadyForApproval, "Đã kiểm"));
        Assert.Equal("Tạm ứng đợt 1", PaymentQsRules.NoQsReason(request));

        request.Events.Add(Event(4, PaymentRequestStatus.Draft, "Sửa số tiền"));
        Assert.Null(PaymentQsRules.NoQsReason(request));
    }

    [Fact]
    public void NoQsReason_IsNullForASupplyContractOrALinkedBatch()
    {
        var supply = Request(ContractType.Supply, (PaymentRequestStatus.UnderValidation, "Ghi chú"));
        var linked = Request(ContractType.Subcontract, (PaymentRequestStatus.UnderValidation, "Ghi chú"));
        linked.ConstructionQsBatchId = 1;

        Assert.Null(PaymentQsRules.NoQsReason(supply));
        Assert.Null(PaymentQsRules.NoQsReason(linked));
    }

    private static PaymentRequest Request(ContractType type, params (PaymentRequestStatus To, string? Reason)[] steps) => new()
    {
        Contract = new Contract { Type = type },
        Events = steps.Select((step, index) => Event(index + 1, step.To, step.Reason)).ToList(),
    };

    private static PaymentRequestEvent Event(int order, PaymentRequestStatus to, string? reason) => new()
    {
        Id = order,
        ToStatus = to,
        Reason = reason,
        ChangedAt = new DateTime(2026, 8, 1).AddMinutes(order),
    };
}
