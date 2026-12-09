namespace NihomeBackend.Models.DTOs.Requests;

public sealed class RollingPlanLineRequest
{
    public int TaskId { get; set; }
    public int? ResponsibleUserId { get; set; }
    public decimal? ExpectedWeek1Percent { get; set; }
    public decimal? ExpectedWeek2Percent { get; set; }
    public string? Obstacle { get; set; }
    public string? LateCause { get; set; }
}

public sealed class RollingPlanCreateRequest
{
    public DateOnly WeekStart { get; set; }
    public List<RollingPlanLineRequest> Lines { get; set; } = [];
}

public sealed class RollingPlanUpdateRequest
{
    public string? RowVersion { get; set; }
    public List<RollingPlanLineRequest> Lines { get; set; } = [];
}

public sealed class RollingPlanLateCauseRequest
{
    public string? RowVersion { get; set; }
    public string? LateCause { get; set; }
}
