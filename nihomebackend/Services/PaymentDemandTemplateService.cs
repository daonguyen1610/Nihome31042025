using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed record PaymentDemandTemplateFile(PaymentDemandKind Kind, string FileName, byte[] Content, DateTime? UpdatedAt);

public interface IPaymentDemandTemplateService
{
    Task<PaymentDemandTemplateFile> GetAsync(PaymentDemandKind kind, CancellationToken ct);
    Task UploadAsync(PaymentDemandKind kind, string fileName, byte[] content, int userId, CancellationToken ct);
    Task ResetAsync(PaymentDemandKind kind, CancellationToken ct);
}

public sealed class PaymentDemandTemplateService(AppDbContext db) : IPaymentDemandTemplateService
{
    public const int MaxBytes = 5 * 1024 * 1024;
    private const int MaxFileNameLength = 200;

    public async Task<PaymentDemandTemplateFile> GetAsync(PaymentDemandKind kind, CancellationToken ct)
    {
        var custom = await db.PaymentDemandTemplates.AsNoTracking().SingleOrDefaultAsync(item => item.Kind == kind, ct);
        return custom is null
            ? Default(kind)
            : new(kind, custom.FileName, custom.Content, custom.UpdatedAt);
    }

    public async Task UploadAsync(PaymentDemandKind kind, string fileName, byte[] content, int userId, CancellationToken ct)
    {
        var name = Path.GetFileName(fileName);
        if (!name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) || name.Length > MaxFileNameLength ||
            content.Length > MaxBytes || !PaymentDemandRenderer.IsUsableTemplate(content))
            throw new PaymentDemandException("PAYMENT_DEMAND_TEMPLATE_INVALID", "file",
                "Mẫu phải là tệp Word .docx không chứa macro, tối đa 5 MB.");

        var row = await db.PaymentDemandTemplates.SingleOrDefaultAsync(item => item.Kind == kind, ct);
        if (row is null) db.PaymentDemandTemplates.Add(row = new PaymentDemandTemplate { Kind = kind });
        row.FileName = name;
        row.Content = content;
        row.UpdatedAt = DateTime.UtcNow;
        row.UpdatedByUserId = userId;
        await db.SaveChangesAsync(ct);
    }

    public async Task ResetAsync(PaymentDemandKind kind, CancellationToken ct)
    {
        var row = await db.PaymentDemandTemplates.SingleOrDefaultAsync(item => item.Kind == kind, ct);
        if (row is null) return;
        db.PaymentDemandTemplates.Remove(row);
        await db.SaveChangesAsync(ct);
    }

    private static PaymentDemandTemplateFile Default(PaymentDemandKind kind)
    {
        var fileName = kind == PaymentDemandKind.Notice ? "payment-notice.docx" : "payment-letter.docx";
        using var resource = typeof(PaymentDemandTemplateService).Assembly
            .GetManifestResourceStream($"nihomebackend.Data.Seeds.documents.payment-demands.{fileName}")
            ?? throw new InvalidOperationException($"Missing embedded template {fileName}.");
        using var buffer = new MemoryStream();
        resource.CopyTo(buffer);
        return new(kind, fileName, buffer.ToArray(), null);
    }
}

/// <summary>A rejected payment demand request; the controller returns it as a coded 400.</summary>
public sealed class PaymentDemandException(string code, string field, string message) : InvalidOperationException(message)
{
    public object ToResponse() => new { code, field, message = Message };
}
