using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// Yêu cầu cung cấp thông tin (RFI, NICON PH-08, register TC-M16). BCH raises an RFI and names
/// the project member who answers; the requester closes it or asks again. Each step notifies
/// the other side.
/// </summary>
public interface IRfiService
{
    Task<IReadOnlyList<RfiResponse>> ListAsync(int projectId, CancellationToken ct);
    Task<RfiResponse?> GetAsync(int projectId, int id, CancellationToken ct);
    Task<IReadOnlyList<RfiResponderOption>> GetRespondersAsync(int projectId, CancellationToken ct);
    Task<RfiResponse> CreateAsync(int projectId, RfiCreateRequest request, int userId, CancellationToken ct);
    Task<RfiResponse?> AnswerAsync(int projectId, int id, RfiMessageRequest request, int userId, CancellationToken ct);
    Task<RfiResponse?> FollowUpAsync(int projectId, int id, RfiMessageRequest request, int userId, CancellationToken ct);
    Task<RfiResponse?> CloseAsync(int projectId, int id, RfiMessageRequest request, int userId, CancellationToken ct);
}

public sealed class RfiService(
    AppDbContext db,
    INotificationService notifications,
    ILogger<RfiService> logger) : IRfiService
{
    public const string AssignedTemplate = "construction.rfi.assigned";
    public const string AnsweredTemplate = "construction.rfi.answered";

    public async Task<IReadOnlyList<RfiResponse>> ListAsync(int projectId, CancellationToken ct)
    {
        var items = await Query().AsNoTracking().Where(x => x.OperationalProjectId == projectId)
            .OrderByDescending(x => x.Number).ToListAsync(ct);
        var today = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));
        return items.Select(x => Map(x, today)).ToList();
    }

    public async Task<RfiResponse?> GetAsync(int projectId, int id, CancellationToken ct)
    {
        var entity = await Query().AsNoTracking().SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is null) return null;
        return Map(entity, DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct)));
    }

    /// <summary>Who may answer: the active members of the project and its PM.</summary>
    public async Task<IReadOnlyList<RfiResponderOption>> GetRespondersAsync(int projectId, CancellationToken ct)
    {
        var members = await db.OperationalProjectMembers.AsNoTracking()
            .Where(x => x.OperationalProjectId == projectId && x.EndedAt == null && x.User.IsActive)
            .Select(x => new RfiResponderOption(x.UserId, x.User.FullName ?? x.User.PhoneNumber ?? "", x.Position))
            .ToListAsync(ct);
        var pm = await db.OperationalProjects.AsNoTracking()
            .Where(x => x.Id == projectId && x.ProjectManager != null && x.ProjectManager.IsActive)
            .Select(x => new RfiResponderOption(x.ProjectManager!.Id, x.ProjectManager.FullName ?? x.ProjectManager.PhoneNumber ?? "", "PM"))
            .FirstOrDefaultAsync(ct);
        if (pm is not null) members.Add(pm);
        return members.GroupBy(x => x.UserId).Select(group => group.First()).OrderBy(x => x.Name).ToList();
    }

    public async Task<RfiResponse> CreateAsync(int projectId, RfiCreateRequest request, int userId, CancellationToken ct)
    {
        await EnsureOpenProjectAsync(projectId, ct);
        if (string.IsNullOrWhiteSpace(request.IssuingUnit) || string.IsNullOrWhiteSpace(request.WorkItem) ||
            string.IsNullOrWhiteSpace(request.Subject) || string.IsNullOrWhiteSpace(request.Question))
            throw Error("Nhập đơn vị phát hành, hạng mục, tiêu đề và nội dung cần làm rõ.");
        if (request.AssignedToUserId == userId) throw Error("Chọn người khác để trả lời RFI.");
        if (!(await GetRespondersAsync(projectId, ct)).Any(x => x.UserId == request.AssignedToUserId))
            throw Error("Người thực hiện phải là thành viên đang tham gia dự án.");
        var today = DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, ct));
        var requiredBy = DateTime.SpecifyKind(request.RequiredBy.Date, DateTimeKind.Utc);
        if (requiredBy < today) throw Error("Ngày cần thông tin không được trước hôm nay.");
        var number = (await db.Rfis.Where(x => x.OperationalProjectId == projectId).MaxAsync(x => (int?)x.Number, ct) ?? 0) + 1;
        var entity = new Rfi
        {
            OperationalProjectId = projectId,
            Number = number,
            IssuingUnit = request.IssuingUnit.Trim(),
            IssuerReference = string.IsNullOrWhiteSpace(request.IssuerReference) ? null : request.IssuerReference.Trim(),
            WorkItem = request.WorkItem.Trim(),
            Subject = request.Subject.Trim(),
            RequiredBy = requiredBy,
            RequestedByUserId = userId,
            AssignedToUserId = request.AssignedToUserId,
            Entries = [new() { Kind = RfiEntryKind.Question, Text = request.Question.Trim(), UserId = userId }],
        };
        db.Rfis.Add(entity);
        await db.SaveChangesAsync(ct);
        await NotifyAsync(entity, AssignedTemplate, entity.AssignedToUserId, ct);
        return (await GetAsync(projectId, entity.Id, ct))!;
    }

    public async Task<RfiResponse?> AnswerAsync(int projectId, int id, RfiMessageRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        if (entity.AssignedToUserId != userId) throw Error("Chỉ người thực hiện được trả lời RFI này.");
        if (entity.Status != RfiStatus.Open) throw Error("RFI không ở trạng thái chờ trả lời.");
        var now = DateTime.UtcNow;
        entity.Entries.Add(new() { Kind = RfiEntryKind.Answer, Text = RequireText(request.Text), UserId = userId, CreatedAt = now });
        entity.Status = RfiStatus.Answered;
        entity.AnsweredAt = now;
        entity.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await NotifyAsync(entity, AnsweredTemplate, entity.RequestedByUserId, ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<RfiResponse?> FollowUpAsync(int projectId, int id, RfiMessageRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        if (entity.RequestedByUserId != userId) throw Error("Chỉ người lập được hỏi lại.");
        if (entity.Status != RfiStatus.Answered) throw Error("Chỉ hỏi lại được RFI đã có trả lời.");
        var now = DateTime.UtcNow;
        entity.Entries.Add(new() { Kind = RfiEntryKind.FollowUp, Text = RequireText(request.Text), UserId = userId, CreatedAt = now });
        entity.Status = RfiStatus.Open;
        entity.UpdatedAt = now;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        await NotifyAsync(entity, AssignedTemplate, entity.AssignedToUserId, ct);
        return await GetAsync(projectId, id, ct);
    }

    public async Task<RfiResponse?> CloseAsync(int projectId, int id, RfiMessageRequest request, int userId, CancellationToken ct)
    {
        var entity = await LoadAsync(projectId, id, request.RowVersion, ct);
        if (entity is null) return null;
        if (entity.Status == RfiStatus.Closed) return await GetAsync(projectId, id, ct);
        if (entity.RequestedByUserId != userId) throw Error("Chỉ người lập được đóng RFI.");
        if (entity.Status != RfiStatus.Answered) throw Error("Chỉ đóng được RFI đã có trả lời.");
        entity.Status = RfiStatus.Closed;
        entity.ClosedAt = DateTime.UtcNow;
        entity.UpdatedAt = entity.ClosedAt.Value;
        await CrmConcurrency.SaveChangesAsync(db, ct);
        return await GetAsync(projectId, id, ct);
    }

    private async Task<Rfi?> LoadAsync(int projectId, int id, string? rowVersion, CancellationToken ct)
    {
        await EnsureOpenProjectAsync(projectId, ct);
        var entity = await db.Rfis.Include(x => x.Entries).Include(x => x.OperationalProject)
            .SingleOrDefaultAsync(x => x.OperationalProjectId == projectId && x.Id == id, ct);
        if (entity is not null) CrmConcurrency.Apply(db, entity, rowVersion);
        return entity;
    }

    private async Task NotifyAsync(Rfi entity, string template, int recipientId, CancellationToken ct)
    {
        try
        {
            var project = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == entity.OperationalProjectId)
                .Select(x => x.Code).SingleAsync(ct);
            await notifications.NotifyFromTemplateAsync(recipientId, template, new Dictionary<string, string>
            {
                ["rfiCode"] = Code(entity.Number),
                ["subject"] = entity.Subject,
                ["projectCode"] = project,
                ["requiredBy"] = entity.RequiredBy.ToString("dd/MM/yyyy"),
            }, nameof(Rfi), entity.Id, $"/admin/construction/rfis?projectId={entity.OperationalProjectId}&rfiId={entity.Id}");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The RFI is saved; a failed notification must not undo it.
            logger.LogWarning(exception, "RFI {RfiId} notification {Template} failed.", entity.Id, template);
        }
    }

    private async Task EnsureOpenProjectAsync(int projectId, CancellationToken ct)
    {
        var status = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => (OperationalProjectStatus?)x.Status).SingleOrDefaultAsync(ct);
        if (status is null or OperationalProjectStatus.Completed or OperationalProjectStatus.Cancelled)
            throw Error("Dự án đã đóng, không lập hay trả lời RFI được.");
    }

    private IQueryable<Rfi> Query() => db.Rfis
        .Include(x => x.RequestedBy).Include(x => x.AssignedTo)
        .Include(x => x.Entries).ThenInclude(x => x.User);

    private static RfiResponse Map(Rfi x, DateTime today) => new(x.Id, x.OperationalProjectId, Code(x.Number),
        x.IssuingUnit, x.IssuerReference, x.WorkItem, x.Subject, DateTime.SpecifyKind(x.RequiredBy, DateTimeKind.Utc),
        x.Status.ToString(), x.Status == RfiStatus.Open && x.RequiredBy < today, x.RequestedByUserId,
        Name(x.RequestedBy), x.AssignedToUserId, Name(x.AssignedTo), Utc(x.CreatedAt), UtcOrNull(x.AnsweredAt),
        UtcOrNull(x.ClosedAt), CrmConcurrency.Encode(x.RowVersion),
        x.Entries.OrderBy(e => e.CreatedAt).ThenBy(e => e.Id)
            .Select(e => new RfiEntryResponse(e.Id, e.Kind.ToString(), e.Text, e.UserId, Name(e.User), Utc(e.CreatedAt))).ToList());

    private static string RequireText(string? text) =>
        string.IsNullOrWhiteSpace(text) ? throw Error("Nhập nội dung.") : text.Trim();

    private static string Name(ApplicationUser user) => user.FullName ?? user.PhoneNumber ?? "";
    private static string Code(int number) => $"RFI-{number:00}";
    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
    private static DateTime? UtcOrNull(DateTime? value) => value.HasValue ? Utc(value.Value) : null;
    private static ConstructionOperationException Error(string message) => new(message);
}
