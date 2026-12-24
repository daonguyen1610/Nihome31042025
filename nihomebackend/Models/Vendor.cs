namespace NihomeBackend.Models;

// translation-keys: proc.vendors.history.action.
public static class VendorAuditActions
{
    public const string Create = "vendor.create";
    public const string Update = "vendor.update";
    public const string Approve = "vendor.approve";
    public const string Revoke = "vendor.revoke";
}

public class Vendor : IConcurrencyTracked
{
    public int Id { get; set; }
    public string VendorCode { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public VendorType VendorType { get; set; }
    public string? TaxCode { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? ContactPerson { get; set; }
    public string? LicenseNo { get; set; }
    public string? TradeCategory { get; set; }
    public string? CapabilityFileUrl { get; set; }
    public string? DriveFolder { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>Set while the supplier is on the approved list; null when never approved or revoked.</summary>
    public DateTime? ApprovedAt { get; set; }
    /// <summary>Only a usable supplier may be asked for a price or be given a new contract.</summary>
    public bool IsUsable => IsActive && ApprovedAt is not null;
    public int CreatedByUserId { get; set; }
    public ApplicationUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? UpdatedByUserId { get; set; }
    public ApplicationUser? UpdatedBy { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
}

public enum VendorType
{
    Supplier = 0,
    SubContractor = 1,
    Both = 2,
}

/// <summary>One approve or revoke decision on the approved supplier list.</summary>
public sealed class VendorApprovalEvent
{
    /// <summary>History line for a sample supplier that is seeded as already approved.</summary>
    public static VendorApprovalEvent ForSample(Vendor vendor) => new()
    {
        VendorId = vendor.Id,
        Approved = true,
        At = vendor.ApprovedAt!.Value,
        Note = "Dữ liệu mẫu: đã duyệt sẵn.",
    };

    public long Id { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    public bool Approved { get; set; }
    public int? ActorUserId { get; set; }
    public ApplicationUser? Actor { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public string Note { get; set; } = string.Empty;
}

public sealed class VendorDocumentUpload
{
    public Guid Token { get; set; } = Guid.NewGuid();
    public string Path { get; set; } = string.Empty;
    public int? VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ClaimedAt { get; set; }
}