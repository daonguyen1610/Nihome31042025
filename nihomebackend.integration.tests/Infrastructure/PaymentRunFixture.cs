using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>
/// A locked weekly run holding one checked request, written straight to the database, for tests of what follows the
/// lock. Its cut-off is in the past, so the run can be paid, and unique, because a cut-off has one run.
/// </summary>
public static class PaymentRunFixture
{
    public static async Task<(int BatchId, int ItemId)> LockAsync(AppDbContext db, int paymentRequestId,
        int approverUserId)
    {
        var request = await db.PaymentRequests.AsNoTracking()
            .Include(x => x.Vendor).Include(x => x.Contract).ThenInclude(x => x.OperationalProject)
            .SingleAsync(x => x.Id == paymentRequestId);
        var cutoff = new DateOnly(2000, 1, 7).AddDays(7 * await db.PaymentBatches.CountAsync());
        var batch = new PaymentBatch
        {
            Code = $"DC-{cutoff:yyyyMMdd}",
            CutoffDate = cutoff,
            PayDate = cutoff.AddDays(4),
            SubmittedByUserId = request.AssignedAccountantUserId,
            SubmittedAt = DateTime.UtcNow,
            ApproverUserId = approverUserId,
            Items =
            [
                new PaymentBatchItem
                {
                    PaymentRequestId = request.Id,
                    RevisionNumber = request.RevisionNumber,
                    OperationalProjectId = request.Contract.OperationalProjectId!.Value,
                    ProjectCode = request.Contract.OperationalProject!.Code,
                    ProjectName = request.Contract.OperationalProject.Name,
                    VendorName = request.Vendor.CompanyName,
                    ContractNumber = request.Contract.ContractNumber,
                    SupplierInvoiceNumber = request.SupplierInvoiceNumber,
                    Amount = request.InvoiceAmount - request.FineDeduction,
                    Currency = request.Currency,
                },
            ],
        };
        db.PaymentBatches.Add(batch);
        await db.SaveChangesAsync();
        return (batch.Id, batch.Items.Single().Id);
    }
}
