using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public abstract class OperationalProjectFieldsRequest
{
    [Required]
    [StringLength(300, MinimumLength = 1)]
    public string Name { get; set; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int CustomerId { get; set; }

    public int? ProjectManagerUserId { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }

    [StringLength(4000)]
    public string? Note { get; set; }

    [StringLength(500)]
    public string? SiteAddress { get; set; }

    [EnumDataType(typeof(ProjectConstructionKind))]
    public ProjectConstructionKind? ConstructionKind { get; set; }

    [StringLength(60)]
    public string? BusinessSectorCode { get; set; }

    [Range(typeof(decimal), "0.01", "100000000")]
    public decimal? SiteAreaM2 { get; set; }
}

public class CreateOperationalProjectRequest : OperationalProjectFieldsRequest
{
    /// <summary>
    /// Optional project code chosen during creation. When omitted, the server
    /// allocates the next PJ-{year}-{sequence} code.
    /// </summary>
    [StringLength(40, MinimumLength = 2)]
    public string? Code { get; set; }
}

public class UpdateOperationalProjectRequest : OperationalProjectFieldsRequest, IConcurrencyRequest
{
    [Required]
    public OperationalProjectStatus Status { get; set; }

    public string? RowVersion { get; set; }

    /// <summary>Required (at least 3 characters) only when the edit cancels the project.</summary>
    [StringLength(1000)]
    public string? Reason { get; set; }
}

public class ReopenOperationalProjectRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }

    [Required]
    [StringLength(1000, MinimumLength = 3)]
    public string Reason { get; set; } = string.Empty;
}

public sealed class RenameOperationalProjectRequest : IConcurrencyRequest
{
    [Required]
    [StringLength(40, MinimumLength = 2)]
    public string NewCode { get; set; } = string.Empty;

    [Required]
    [StringLength(1000, MinimumLength = 3)]
    public string Reason { get; set; } = string.Empty;

    [Required]
    public string? RowVersion { get; set; }
}

public class OperationalProjectListParams
{
    public int? ProjectId { get; set; }
    public int? CustomerId { get; set; }
    public int? ProjectManagerUserId { get; set; }
    public OperationalProjectStatus? Status { get; set; }
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}
