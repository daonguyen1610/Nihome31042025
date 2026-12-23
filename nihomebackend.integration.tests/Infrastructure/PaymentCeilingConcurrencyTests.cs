using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>
/// #743: the ceiling check holds when two requests are validated at once, under the serializable transaction
/// the payment flow uses. SQL Server only: the in-memory provider takes no locks.
/// </summary>
public sealed class PaymentCeilingConcurrencyTests
{
    [SqlEvidenceFact]
    public async Task TwoValidationsAtOnce_CannotTogetherPassTheContract()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        { InitialCatalog = "NiconCeiling_" + Guid.NewGuid().ToString("N"), Pooling = false }.ConnectionString;
        AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options);
        await using var setup = Context();
        await setup.Database.EnsureCreatedAsync();
        try
        {
            var user = new ApplicationUser { PhoneNumber = "0911000007", FullName = "Kế toán", PasswordHash = "x" };
            setup.Add(user);
            await setup.SaveChangesAsync();
            var vendor = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = "NCC-1", CompanyName = "Nhà cung cấp", CreatedByUserId = user.Id };
            setup.Add(vendor);
            await setup.SaveChangesAsync();
            var customer = new Customer { Name = "Chủ đầu tư" };
            setup.Add(customer);
            await setup.SaveChangesAsync();
            var contract = new Contract
            {
                CustomerId = customer.Id,
                ContractNumber = "HD-1",
                Direction = ContractDirection.Downstream,
                Value = 1000m,
                Currency = "VND",
                VendorId = vendor.Id,
                OwnerUserId = user.Id,
                CreatedByUserId = user.Id,
            };
            setup.Add(contract);
            await setup.SaveChangesAsync();
            var requests = Enumerable.Range(1, 2).Select(number => new PaymentRequest
            {
                Code = $"PAY-{number}",
                ContractId = contract.Id,
                VendorId = vendor.Id,
                SupplierInvoiceNumber = $"INV-{number}",
                InvoiceAmount = 600m,
                Currency = "VND",
                Status = PaymentRequestStatus.UnderValidation,
                AssignedAccountantUserId = user.Id,
                CreatedByUserId = user.Id,
            }).ToList();
            setup.AddRange(requests);
            await setup.SaveChangesAsync();

            // Both checks read before either writes; serializable locks then let at most one commit.
            var checkedCount = 0;
            var bothChecked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task<bool> ValidateAsync(int id)
            {
                await using var db = Context();
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                try
                {
                    var request = await db.PaymentRequests.SingleAsync(x => x.Id == id);
                    await PaymentCeilings.EnsureAsync(db, request, PaymentCeilings.CountedAtValidation, default);
                    if (Interlocked.Increment(ref checkedCount) == 2) bothChecked.SetResult();
                    await Task.WhenAny(bothChecked.Task, Task.Delay(TimeSpan.FromSeconds(5)));
                    request.Status = PaymentRequestStatus.ReadyForApproval;
                    await db.SaveChangesAsync();
                    await transaction.CommitAsync();
                    return true;
                }
                catch (Exception error) when (error is FinanceOperationException or DbUpdateException
                    or SqlException or InvalidOperationException)
                {
                    return false;
                }
            }

            var results = await Task.WhenAll(requests.Select(x => ValidateAsync(x.Id)));

            Assert.Single(results, passed => passed);
            Assert.Equal(1, await setup.PaymentRequests.AsNoTracking()
                .CountAsync(x => x.Status == PaymentRequestStatus.ReadyForApproval));
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync();
        }
    }
}
