using Moq;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public class FinanceServiceTests
{
    private const int RecorderId = 1;
    private const int SubmitterId = 2;
    private const int AccountantId = 3;

    [Theory]
    [InlineData(RecorderId)]
    [InlineData(SubmitterId)]
    [InlineData(AccountantId)]
    public async Task DecideCorrection_ByAnyoneWhoPreparedIt_IsRefused(int userId)
    {
        await using var db = DbContextFactory.Create();
        var correction = new AccountingCorrection
        {
            Code = "DC-1",
            SourceEntityType = nameof(Contract),
            ReasonCode = "AMOUNT_ERROR",
            Status = AccountingCorrectionStatus.Submitted,
            RecordedByUserId = RecorderId,
            SubmittedByUserId = SubmitterId,
            ResponsibleAccountantUserId = AccountantId,
        };
        db.AccountingCorrections.Add(correction);
        await db.SaveChangesAsync();
        var service = new FinanceService(db, Mock.Of<IProjectAccessService>(), new PermissionService(db));

        await Assert.ThrowsAsync<FinanceOperationException>(() =>
            service.DecideCorrectionAsync(correction.Id, new FinanceDecisionRequest { Approved = true }, userId));

        Assert.Equal(AccountingCorrectionStatus.Submitted, correction.Status);
    }
}
