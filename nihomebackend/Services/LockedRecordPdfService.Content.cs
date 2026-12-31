using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

// What each record type prints. The PDF is the record's content in Vietnamese, as it stood when it was locked.
public sealed partial class LockedRecordPdfService
{
    private const string DefaultQaQcForm = "BB-07";

    private async Task<LockedRecordPdfFile> DiaryCopyAsync(SiteDiary diary, int userId, CancellationToken ct)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var names = await NamesAsync(ct, diary.SubmittedByUserId, diary.ConfirmedByUserId);
        var weather = await db.MasterDataOptions.AsNoTracking()
            .Where(item => item.Category == SiteDiaryService.WeatherCategory && item.Code == diary.WeatherCode)
            .Select(item => item.Name).FirstOrDefaultAsync(ct);
        // The id keeps the code unique: an archived diary and a new one can share a date.
        var code = $"NK-{diary.DiaryDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{diary.Id}";
        var document = new LockedRecordPdfDocument("Nhật ký công trường",
        [
            new("Mã hồ sơ", code),
            new("Ngày", Date(diary.DiaryDate)),
            new("Thời tiết", weather ?? diary.WeatherCode),
            new("Ghi chú thời tiết", diary.WeatherNote),
            new("Nhân công", Number(diary.HeadcountLabor)),
            new("Kỹ sư", Number(diary.HeadcountEngineers)),
            new("Giám sát", Number(diary.HeadcountSupervisors)),
            new("Thầu phụ", Number(diary.HeadcountSubcontractors)),
            new("Máy móc", diary.MachinesSummary),
            new("Vật tư nhận", diary.MaterialsReceived),
            new("Công việc đã làm", diary.WorkPerformed),
            new("Sự cố", diary.Incidents),
            new("Ghi chú", diary.Note),
            new("Người gửi", Name(names, diary.SubmittedByUserId)),
            new("Người xác nhận", Name(names, diary.ConfirmedByUserId)),
            new("Thời điểm xác nhận", Time(diary.ConfirmedAt, zone)),
        ], [], []);
        return await StoreAsync(new("BB-05", ProjectDocumentSourceModule.Construction,
            ProjectDocumentCategory.ConstructionDiary, nameof(SiteDiary),
            diary.Id, diary.OperationalProjectId, code), document, userId, ct);
    }

    private async Task<LockedRecordPdfFile> AcceptanceCopyAsync(AcceptanceRecord record, int userId, CancellationToken ct)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var names = await NamesAsync(ct, record.SubmittedByUserId, record.ApprovedByUserId);
        var task = await db.ConstructionTasks.AsNoTracking()
            .Where(item => item.Id == record.ConstructionTaskId).Select(item => item.Name).FirstOrDefaultAsync(ct);
        var document = new LockedRecordPdfDocument("Biên bản nghiệm thu",
        [
            new("Mã hồ sơ", record.AcceptanceCode),
            new("Tên", record.Title),
            new("Mô tả", record.Description),
            new("Ngày nghiệm thu", Date(record.AcceptanceDate)),
            new("Vị trí", record.Location),
            new("Thành phần tham gia", record.Participants),
            new("Nhận xét", record.Findings),
            new("Ghi chú xử lý", record.ResolutionNote),
            new("Công việc thi công", task),
            new("Người trình", Name(names, record.SubmittedByUserId)),
            new("Người duyệt", Name(names, record.ApprovedByUserId)),
            new("Thời điểm duyệt", Time(record.ApprovedAt, zone)),
        ], [], AttachmentNames(record.Documents));
        return await StoreAsync(new("BB-07", ProjectDocumentSourceModule.Construction,
            ProjectDocumentCategory.ConstructionAcceptance,
            nameof(AcceptanceRecord), record.Id, record.OperationalProjectId, record.AcceptanceCode),
            document, userId, ct);
    }

    private async Task<LockedRecordPdfFile> HandoverCopyAsync(HandoverRecord record, int userId, CancellationToken ct)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var names = await NamesAsync(ct, record.ResponsibleUserId, record.HandedOverByUserId);
        var checklist = JsonSerializer.Deserialize<List<Models.DTOs.Responses.HandoverChecklistItemResponse>>(
            record.ChecklistItems) ?? [];
        var signatories = JsonSerializer.Deserialize<List<string>>(record.Signatories) ?? [];
        var defects = await db.PunchItems.AsNoTracking()
            .Where(item => item.OperationalProjectId == record.OperationalProjectId && item.ArchivedAt == null)
            .OrderBy(item => item.PunchCode).ToListAsync(ct);
        var document = new LockedRecordPdfDocument("Biên bản bàn giao công trình",
        [
            new("Mã hồ sơ", record.HandoverCode),
            new("Tên", record.Title),
            new("Mô tả", record.Description),
            new("Ngày dự kiến", Date(record.PlannedHandoverDate)),
            new("Ngày bàn giao", Date(record.ActualHandoverDate)),
            new("Vị trí", record.Location),
            new("Người phụ trách", Name(names, record.ResponsibleUserId)),
            new("Chạy thử", record.CommissioningCompleted ? "Có" : "Không"),
            new("Ghi chú chạy thử", record.CommissioningNotes),
            new("Ghi chú xử lý", record.ResolutionNote),
            new("Người hoàn tất", Name(names, record.HandedOverByUserId)),
            new("Thời điểm hoàn tất", Time(record.HandedOverAt, zone)),
        ],
        [
            .. checklist.Select(item => Line($"{item.Name}: {(item.IsCompleted ? "Đạt" : "Chưa đạt")}", item.Note)),
            .. signatories.Select(name => $"Người ký (ghi tên): {name}"),
            .. defects.Select(item => Line(
                $"Khiếm khuyết {item.PunchCode} {item.Title}: {DefectName(item.Status)}", item.ResolutionNote)),
        ], AttachmentNames(record.Documents));
        return await StoreAsync(new("BB-12", ProjectDocumentSourceModule.Construction, ProjectDocumentCategory.Handover,
            nameof(HandoverRecord), record.Id, record.OperationalProjectId,
            record.HandoverCode), document, userId, ct);
    }

    private async Task<LockedRecordPdfFile> QaQcCopyAsync(QaQcDossier dossier, int userId, CancellationToken ct)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var names = await NamesAsync(ct, [.. dossier.Reviews.Select(item => (int?)item.ActorUserId),
            dossier.CreatedByUserId, dossier.CmReviewedByUserId, userId]);
        var templateCode = await db.QaQcTemplates.AsNoTracking()
            .Where(item => item.Id == dossier.QaQcTemplateId).Select(item => item.Code).SingleAsync(ct);
        var formCode = Regex.Match(templateCode, @"^BB-?(\d{2})") is { Success: true } match
            ? $"BB-{match.Groups[1].Value}"
            : DefaultQaQcForm;
        // The signed scan of this very step is not saved yet, so go by the loaded evidence, not by a query.
        var evidence = dossier.Evidence.Select(item => item.ProjectDocumentId).ToList();
        var files = await db.ProjectDocuments.AsNoTracking().Where(item => evidence.Contains(item.Id))
            .OrderBy(item => item.Id).Select(item => item.OriginalFileName).ToListAsync(ct);
        var accepted = dossier.Reviews.LastOrDefault(item => item.Action == QaQcReviewAction.OwnerAccepted);
        var document = new LockedRecordPdfDocument("Hồ sơ QA/QC",
        [
            new("Mã hồ sơ", dossier.Code),
            new("Tiêu đề", dossier.Title),
            new("WBS", dossier.WbsCode),
            new("Mẫu kiểm tra", $"{templateCode} (phiên bản {dossier.TemplateVersion})"),
            new("Người lập", Name(names, dossier.CreatedByUserId)),
            new("Ngày mời chủ đầu tư", Date(dossier.OwnerInvitedDate)),
            new("Phòng CM duyệt", Name(names, dossier.CmReviewedByUserId)),
            new("Thời điểm Phòng CM duyệt", Time(dossier.CmReviewedAt, zone)),
            new("Ý kiến", dossier.CmDecisionReason),
            new("Ngày chủ đầu tư chấp nhận", Date(accepted?.EventDate)),
            new("Ý kiến chủ đầu tư", accepted?.Comment),
            new("Người ghi nhận chủ đầu tư chấp nhận", Name(names, userId)),
            new("Thời điểm ghi nhận", Time(DateTime.UtcNow, zone)),
        ],
        [
            .. ChecklistRows(dossier.TemplateSnapshotJson, dossier.ChecklistResultsJson),
            .. dossier.Reviews.OrderBy(item => item.At).Select(item => Line(
                $"{Time(item.At, zone)} {Name(names, item.ActorUserId)}: {ReviewName(item.Action)}", item.Comment)),
        ], files);
        return await StoreAsync(new(formCode, ProjectDocumentSourceModule.Construction,
            ProjectDocumentCategory.ConstructionAcceptance, nameof(QaQcDossier),
            dossier.Id, dossier.OperationalProjectId, dossier.Code), document, userId, ct);
    }

    private async Task<LockedRecordPdfFile> HseCopyAsync(HseViolation violation, int userId, CancellationToken ct)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var saved = await db.Set<HseViolationEvent>().AsNoTracking()
            .Where(item => item.HseViolationId == violation.Id).ToListAsync(ct);
        // The event of this very close or correction is not saved yet.
        var added = db.ChangeTracker.Entries<HseViolationEvent>()
            .Where(entry => entry.State == EntityState.Added && entry.Entity.HseViolationId == violation.Id)
            .Select(entry => entry.Entity);
        var events = saved.Concat(added).OrderBy(item => item.CreatedAt).ToList();
        var names = await NamesAsync(ct, [.. events.Select(item => (int?)item.CreatedByUserId),
            violation.ResponsibleSiteUserId, violation.RemediationOwnerUserId, violation.ClosedByUserId]);
        var incident = violation.RecordType == HseRecordType.Incident;
        var document = new LockedRecordPdfDocument(incident ? "Biên bản sự cố an toàn lao động" : "Biên bản vi phạm an toàn lao động",
        [
            new("Mã hồ sơ", violation.Code),
            new("Loại sự cố nghiêm trọng", violation.IsSerious ? IncidentKindNames(violation.IncidentKinds) : null),
            new("Số người bị thương nặng", violation.SeriouslyInjuredCount?.ToString()),
            new("Nguyên nhân sự cố", violation.IncidentCause),
            new("Thời điểm xảy ra", Time(violation.OccurredAt, zone)),
            new("Vị trí", violation.Location),
            new("Loại", violation.Category),
            new("Mức độ", SeverityName(violation.Severity)),
            new("Mô tả", violation.Description),
            new("Quy định", violation.RegulatoryReference),
            new("Người phụ trách hiện trường", Name(names, violation.ResponsibleSiteUserId)),
            new("Người khắc phục", Name(names, violation.RemediationOwnerUserId)),
            new("Hạn khắc phục", Time(violation.RemediationDeadline, zone)),
            new("Ghi chú khắc phục", violation.RemediationNote),
            // No penalty: the API hides it from a plain construction.hse.view reader, and Drive copies have no permissions.
            new("Lý do", violation.DecisionReason),
            new("Người đóng", Name(names, violation.ClosedByUserId)),
            new("Thời điểm đóng", Time(violation.ClosedAt, zone)),
        ],
        [.. events.Select(item => Line(
            $"{Time(item.CreatedAt, zone)} {Name(names, item.CreatedByUserId)}: " +
                (item.Type == HseViolationEventType.Correction ? "Đính chính"
                    : item.Type == HseViolationEventType.Declaration ? "Khai báo" : StatusName(item.ToStatus)),
            item.Type == HseViolationEventType.Declaration ? DutyText(item.Reason) : item.Reason))],
        [.. AttachmentNames(violation.EvidenceDocumentsJson), .. await db.HseViolationEvidences.AsNoTracking()
            .Where(item => item.HseViolationId == violation.Id && item.Kind != HseEvidenceKind.FineDocument).OrderBy(item => item.Id)
            .Select(item => item.ProjectDocument.OriginalFileName).ToListAsync(ct)]);
        return await StoreAsync(new("BB-08", ProjectDocumentSourceModule.Construction, ProjectDocumentCategory.Hse,
            nameof(HseViolation), violation.Id, violation.OperationalProjectId,
            violation.Code), document, userId, ct);
    }

    private static string IncidentKindNames(HseIncidentKinds kinds) => string.Join(", ",
        new (HseIncidentKinds Kind, string Name)[]
        {
            (HseIncidentKinds.Fatality, "Có người chết"),
            (HseIncidentKinds.SeriousInjury, "Có người bị thương nặng"),
            (HseIncidentKinds.MachineryIncident, "Sự cố máy, thiết bị thi công"),
            (HseIncidentKinds.StructureIncident, "Sự cố công trình"),
            (HseIncidentKinds.FireExplosion, "Cháy, nổ"),
        }.Where(item => kinds.HasFlag(item.Kind)).Select(item => item.Name));

    /// <summary>A declaration history line starts with the duty's code.</summary>
    private static string? DutyText(string? reason) => reason?
        .Replace(nameof(HseIncidentDuty.LabourDeclaration), "Khai báo tai nạn lao động")
        .Replace(nameof(HseIncidentDuty.MachineryDeclaration), "Báo sự cố máy, thiết bị")
        .Replace(nameof(HseIncidentDuty.StructureDeclaration), "Báo sự cố công trình")
        .Replace(nameof(HseIncidentDuty.StructureWrittenReport), "Báo cáo sự cố bằng văn bản")
        .Replace(nameof(HseIncidentDuty.InvestigationMinutes), "Biên bản điều tra");

    private async Task<LockedRecordPdfFile> QsCopyAsync(ConstructionQsBatch batch, int userId, CancellationToken ct)
    {
        var zone = await DisplaySettings.ZoneAsync(db, ct);
        var pm = ResourceApprovalChain.History(batch.ApprovalHistoryJson).LastOrDefault(x => x.State == "QsPmApproved");
        var names = await NamesAsync(ct, batch.CmReviewedByUserId, pm?.UserId);
        var contract = await db.Contracts.AsNoTracking()
            .Where(item => item.Id == batch.ContractId).Select(item => item.ContractNumber).FirstOrDefaultAsync(ct);
        var lines = await db.Set<ConstructionQsBatchLine>().AsNoTracking()
            .Where(item => item.ConstructionQsBatchId == batch.Id).OrderBy(item => item.SortOrder).ToListAsync(ct);
        var files = await db.Set<ConstructionQsBatchEvidence>().AsNoTracking()
            .Where(item => item.ConstructionQsBatchId == batch.Id).OrderBy(item => item.ProjectDocumentId)
            .Select(item => item.ProjectDocument.OriginalFileName).ToListAsync(ct);
        var correctedId = batch.SupersedesBatchId ?? batch.ReversesBatchId;
        var corrected = await db.ConstructionQsBatches.AsNoTracking()
            .Where(item => item.Id == correctedId).Select(item => item.Code).FirstOrDefaultAsync(ct);
        var cumulative = await CumulativeAsync(batch, lines, ct);
        var document = new LockedRecordPdfDocument("Đợt khối lượng",
        [
            new("Mã hồ sơ", batch.Code),
            new("Chiều", batch.Direction == ConstructionQsDirection.Upstream ? "Chủ đầu tư" : "Thầu phụ"),
            new("Hợp đồng", contract),
            new("WBS", batch.WbsCode),
            new("Từ ngày", Date(batch.PeriodFrom)),
            new("Đến ngày", Date(batch.PeriodTo)),
            new("Loại đợt", AdjustmentName(batch.AdjustmentKind)),
            new("Đợt được điều chỉnh", corrected),
            new("Diễn giải", batch.Description),
            new("Trạng thái", pm is null ? "Đã duyệt theo luồng cũ" : "PM đã duyệt"),
            new("Giá trị xác nhận", Number(batch.CertifiedAmount)),
            new("Phòng CM kiểm tra", Name(names, batch.CmReviewedByUserId)),
            new("Thời điểm Phòng CM kiểm tra", Time(batch.CmReviewedAt, zone)),
            new("Ghi chú Phòng CM", batch.CmDecisionReason),
            new("Người duyệt cuối", Name(names, pm?.UserId)),
            new("Thời điểm duyệt cuối", Time(pm?.At, zone)),
            new("Ghi chú duyệt cuối", pm?.Reason),
        ],
        [.. lines.Select(line =>
            $"{line.ItemCode} {line.Description}: {Number(line.Quantity)} {line.Unit} × {Number(line.UnitPrice)} = {Number(line.Amount)}" +
            (line.PendingVoQuantity > 0
                ? $"; đo được {Number(line.Quantity + line.PendingVoQuantity)}, chờ VO {Number(line.PendingVoQuantity)}"
                : string.Empty) +
            $"; lũy kế được duyệt {Number(cumulative[QsBoqAllowance.Key(line.ItemCode)])} {line.Unit}")],
        files);
        return await StoreAsync(new("BB-11", ProjectDocumentSourceModule.Construction,
            ProjectDocumentCategory.QuantitySurvey, nameof(ConstructionQsBatch),
            batch.Id, batch.OperationalProjectId, batch.Code), document, userId, ct);
    }

    // Certified to date per item code on this contract, this batch included. A correction replaces or takes back
    // its predecessor, which is still marked active until the approval is saved.
    private async Task<IReadOnlyDictionary<string, decimal>> CumulativeAsync(
        ConstructionQsBatch batch, IReadOnlyCollection<ConstructionQsBatchLine> lines, CancellationToken ct)
    {
        var earlier = await db.ConstructionQsBatchLines.AsNoTracking()
            .Where(item => item.ConstructionQsBatch.ArchivedAt == null &&
                item.ConstructionQsBatch.ContractId == batch.ContractId &&
                item.ConstructionQsBatch.Direction == batch.Direction &&
                item.ConstructionQsBatch.Status == ConstructionReviewStatus.CmApproved &&
                item.ConstructionQsBatch.RecordState == ConstructionQsRecordState.Active &&
                item.ConstructionQsBatch.AdjustmentKind != ConstructionQsAdjustmentKind.Reversal &&
                item.ConstructionQsBatchId != batch.Id &&
                item.ConstructionQsBatchId != batch.SupersedesBatchId &&
                item.ConstructionQsBatchId != batch.ReversesBatchId)
            .Select(item => new { item.ItemCode, item.Quantity }).ToListAsync(ct);
        var own = batch.AdjustmentKind == ConstructionQsAdjustmentKind.Reversal
            ? []
            : lines.Select(item => new { item.ItemCode, item.Quantity });
        var totals = earlier.Concat(own).GroupBy(item => QsBoqAllowance.Key(item.ItemCode))
            .ToDictionary(item => item.Key, item => item.Sum(line => line.Quantity));
        foreach (var line in lines) totals.TryAdd(QsBoqAllowance.Key(line.ItemCode), 0);
        return totals;
    }

    private static IReadOnlyList<string> ChecklistRows(string templateJson, string resultsJson)
    {
        using var template = JsonDocument.Parse(templateJson);
        using var results = JsonDocument.Parse(resultsJson);
        var byCode = results.RootElement.EnumerateArray().ToDictionary(
            item => item.GetProperty("code").GetString()!.Trim(), StringComparer.OrdinalIgnoreCase);
        if (!template.RootElement.TryGetProperty("items", out var items)) return [];
        return [.. items.EnumerateArray().Select(item =>
        {
            var code = item.GetProperty("code").GetString()!.Trim();
            var found = byCode.TryGetValue(code, out var result);
            var note = found ? Text(result, "note") : null;
            var outcome = (found ? result.GetProperty("result").GetString() : null) switch
            {
                "Pass" => "Đạt",
                "Fail" => "Không đạt",
                "NotApplicable" => "Không áp dụng",
                _ => "Chờ",
            };
            var title = item.GetProperty("title").GetString();
            if (Text(item, "acceptanceCriteria") is { Length: > 0 } criteria) title += $" (tiêu chí đạt: {criteria})";
            return Line($"{code}. {title}: {outcome}", note);
        })];
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private async Task<IReadOnlyDictionary<int, string>> NamesAsync(CancellationToken ct, params int?[] userIds)
    {
        var ids = userIds.OfType<int>().Distinct().ToList();
        return await db.Users.AsNoTracking().Where(user => ids.Contains(user.Id) && user.FullName != null)
            .ToDictionaryAsync(user => user.Id, user => user.FullName!, ct);
    }

    // The record's own list, so an outside link or an old file without a document row is not left out.
    private static IReadOnlyList<string> AttachmentNames(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return [.. (JsonSerializer.Deserialize<List<string>>(json) ?? [])
                .Select(path => path.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? path : Path.GetFileName(path))];
        }
        catch (JsonException)
        {
            return []; // The record screen shows an unreadable list as empty too.
        }
    }

    private static string? Name(IReadOnlyDictionary<int, string> names, int? userId) =>
        userId is { } id && names.TryGetValue(id, out var name) ? name : null;

    private static string Line(string text, string? note) =>
        string.IsNullOrWhiteSpace(note) ? text : $"{text} ({note.Trim()})";

    private static string Number(decimal value) => value.ToString("#,##0.######", CultureInfo.InvariantCulture);

    private static string? Date(DateOnly? value) => value?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string? Date(DateTime? value) => value?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string? Time(DateTime? utc, TimeZoneInfo zone) => utc is { } value
        ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(value, DateTimeKind.Utc), zone)
            .ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
        : null;

    private static string SeverityName(HseViolationSeverity severity) => severity switch
    {
        HseViolationSeverity.Low => "Thấp",
        HseViolationSeverity.Medium => "Trung bình",
        HseViolationSeverity.High => "Cao",
        _ => "Nghiêm trọng",
    };

    private static string ReviewName(QaQcReviewAction action) => action switch
    {
        QaQcReviewAction.Submitted => "Trình kiểm tra",
        QaQcReviewAction.SiteChecked => "Kiểm tra tại công trường đạt",
        QaQcReviewAction.SiteReturned => "Công trường trả lại",
        QaQcReviewAction.CmApproved => "Phòng CM duyệt",
        QaQcReviewAction.CmReturned => "Phòng CM trả lại",
        QaQcReviewAction.OwnerInvited => "Mời chủ đầu tư",
        QaQcReviewAction.OwnerAccepted => "Chủ đầu tư chấp nhận",
        _ => "Chủ đầu tư từ chối",
    };

    private static string DefectName(PunchStatus status) => status switch
    {
        PunchStatus.Verified => "Đã xử lý và xác minh",
        PunchStatus.Cancelled => "Đã hủy",
        PunchStatus.Fixed => "Đã sửa, chờ xác minh",
        PunchStatus.InProgress => "Đang sửa",
        _ => "Chưa xử lý",
    };

    private static string StatusName(HseViolationStatus status) => status switch
    {
        HseViolationStatus.Draft => "Nháp",
        HseViolationStatus.Reported => "Đã báo cáo",
        HseViolationStatus.Confirmed => "Đã xác nhận",
        HseViolationStatus.Remediated => "Đã khắc phục",
        HseViolationStatus.Closed => "Đã đóng",
        HseViolationStatus.Rejected => "Từ chối",
        _ => "Đã hủy",
    };

    private static string AdjustmentName(ConstructionQsAdjustmentKind kind) => kind switch
    {
        ConstructionQsAdjustmentKind.SupersedingCorrection => "Thay thế đợt trước",
        ConstructionQsAdjustmentKind.Reversal => "Đảo đợt trước",
        _ => "Đợt gốc",
    };
}
