namespace NihomeBackend.Models.DTOs.Responses;

public class ConstructionTaskDrawingsResponse
{
    public Guid Version { get; set; }
    public List<ConstructionDrawingResponse> Linked { get; set; } = [];
    public List<ConstructionDrawingResponse> Available { get; set; } = [];
}

public class ConstructionDrawingResponse
{
    public int IfcReleaseItemId { get; set; }
    public int IfcReleaseId { get; set; }
    public string ReleaseNumber { get; set; } = string.Empty;
    public DateTime? ReleaseDate { get; set; }
    public int ShopDrawingId { get; set; }
    public string DrawingCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string ConstructionItem { get; set; } = string.Empty;
    public int RevisionNumber { get; set; }
    public string? FileName { get; set; }
    public string? ContentType { get; set; }
    public bool HasFile { get; set; }
    /// <summary>A newer Rev has been released: the drawing is no longer in force on site, but stays on the task.</summary>
    public bool Expired { get; set; }
    public DateTime? SupersededAt { get; set; }
    /// <summary>The newest released Rev of the same drawing, to switch the task to.</summary>
    public int? ReplacementIfcReleaseItemId { get; set; }
    /// <summary>False when the task is finished or cancelled, so its drawings are left as they were.</summary>
    public bool CanSwitch { get; set; }
}
