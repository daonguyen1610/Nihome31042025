using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed class CmScheduleMailService(AppDbContext db, IDataProtectionProvider protection)
{
    public const string DefaultSubject = "NICON · {{eventName}} · {{projectCode}} · CM v{{version}}";
    public const string LegacyDefaultBody = """
        <div style="font-family:Arial,sans-serif;max-width:640px;margin:auto;padding:24px;color:#17233b">
        <div style="font-size:20px;font-weight:700">NICON · KẾ HOẠCH CM · {{eventName}}</div>
        <p>Kính gửi {{recipientName}},</p>
        <p>Kế hoạch CM dự án <strong>{{projectCode}} · {{projectName}}</strong>, phiên bản {{version}} cần được duyệt.</p>
        <p><strong>Lý do:</strong> {{changeReason}}</p>
        <p style="white-space:pre-line">{{changeSummary}}</p>
        <p>Đăng nhập NICON, mở Tiến độ CRM – CM – BCH của dự án để kiểm tra và duyệt. Email chỉ thông báo, không thay thế phê duyệt trên hệ thống.</p>
        <p>Trân trọng,<br />NICON</p>
        </div>
        """;
    private const string Heading = "KẾ HOẠCH CM · {{eventName}}";
    private const string Footer = "NICON · Thông báo kế hoạch CM";
    public static string DefaultBody => EmailTemplateBaseline.Wrap(Heading,
        """
        <p style="margin:0 0 16px;font-size:15px;line-height:24px">Kính gửi <strong>{{recipientName}}</strong>,</p>
        <p style="margin:0 0 18px;font-size:14px;line-height:22px">Kế hoạch CM của dự án dưới đây đang chờ anh/chị xem xét và duyệt trong NICON.</p>
        <div style="padding:16px;background:#f8fafc;border:1px solid #e5e7eb">
          <div style="font-size:12px;font-weight:700;color:#64748b">DỰ ÁN · KẾ HOẠCH CM v{{version}}</div>
          <p style="margin:8px 0 0;font-size:16px;font-weight:700;line-height:24px">{{projectCode}}</p>
          <p style="margin:4px 0 0;font-size:14px;line-height:22px">{{projectName}}</p>
          <p style="margin:16px 0 0;font-size:13px;line-height:20px;color:#64748b">Lý do lập hoặc điều chỉnh</p>
          <p style="margin:4px 0 0;font-size:14px;line-height:22px;white-space:pre-line">{{changeReason}}</p>
        </div>
        <div style="margin:18px 0 0;padding:16px;background:#eff6ff;border:1px solid #bfdbfe">
          <div style="font-size:12px;font-weight:700;color:#1d4ed8">HẠNG MỤC TRONG KẾ HOẠCH</div>
          <p style="margin:8px 0 0;font-size:14px;line-height:22px;white-space:pre-line">{{changeSummary}}</p>
        </div>
        <p style="margin:18px 0 0;font-size:14px;line-height:22px"><strong>Việc cần làm:</strong> đăng nhập NICON, mở Tiến độ CRM – CM – BCH của dự án, kiểm tra kế hoạch rồi ra quyết định.</p>
        <p style="margin:12px 0 0;font-size:13px;line-height:20px;color:#64748b">Email này chỉ thông báo; việc phê duyệt được thực hiện trong hệ thống.</p>
        <p style="margin:22px 0 0;font-size:14px;line-height:22px">Trân trọng,<br /><strong>NICON</strong></p>
        """, Footer);
    private readonly IDataProtector protector = protection.CreateProtector("CmSchedule.EmailPreview.v1");
    private sealed record Claim(int BaselineId, int Actor, string RowVersion, string Hash, DateTime ExpiresAt);

    /// <summary>The saved template. A missing one or the previous built-in body becomes the current default, so the screens never fail on a database seeded before this wording.</summary>
    public static ProjectScheduleEmailTemplate Template(SiteSettings? settings)
    {
        var body = settings?.CmScheduleEmailBodyTemplate;
        var builtIn = body is null || LineBreaks(body) == LineBreaks(LegacyDefaultBody);
        return ProjectScheduleEmailTemplates.Validate(settings?.CmScheduleEmailSubjectTemplate ?? DefaultSubject,
            builtIn ? DefaultBody : body!);
    }

    private static string LineBreaks(string text) => text.Replace("\r\n", "\n");

    public static ProjectScheduleEmailTemplate Preview(ProjectScheduleEmailTemplate template) =>
        ProjectScheduleEmailTemplates.Render(template, new Dictionary<string, string>
        {
            ["eventName"] = "Yêu cầu duyệt kế hoạch CM",
            ["recipientName"] = "Nguyễn Văn An",
            ["projectCode"] = "PJ-2026-001",
            ["projectName"] = "Trung tâm dịch vụ NICON",
            ["version"] = "2",
            ["changeReason"] = "Điều chỉnh tiến độ thi công theo mốc bàn giao mặt bằng.",
            ["changeSummary"] = "1.1 · Móng và hạ tầng: 01/03/2026 – 15/04/2026 · tỷ trọng 20\n1.2 · Kết cấu thép: 16/04/2026 – 30/06/2026 · tỷ trọng 45",
        });

    private async Task<ProjectScheduleEmailPreview> RenderAsync(CmScheduleBaseline baseline, CancellationToken ct)
    {
        var recipient = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == baseline.ApproverUserId && x.IsActive, ct);
        if (!ContactValidation.IsValidEmail(recipient?.Email)) throw new CmScheduleException("emailRequired");
        var project = await db.OperationalProjects.AsNoTracking().SingleAsync(x => x.Id == baseline.OperationalProjectId, ct);
        var lines = JsonSerializer.Deserialize<List<CmScheduleLine>>(baseline.ItemsJson)!;
        var summary = string.Join("\n", lines.Select(x =>
            $"{x.Wbs} · {x.Name}: {Day(x.PlannedStart)} – {Day(x.PlannedEnd)} · tỷ trọng {x.Weight.ToString("0.##", CultureInfo.InvariantCulture)}"));
        var template = Template(await db.SiteSettings.AsNoTracking().FirstOrDefaultAsync(ct));
        var rendered = ProjectScheduleEmailTemplates.Render(template, new Dictionary<string, string>
        {
            ["eventName"] = "Yêu cầu duyệt kế hoạch CM",
            ["recipientName"] = recipient!.FullName ?? "",
            ["projectCode"] = project.Code,
            ["projectName"] = project.Name,
            ["version"] = baseline.Version.ToString(CultureInfo.InvariantCulture),
            ["changeReason"] = baseline.ChangeReason,
            ["changeSummary"] = summary,
        });
        return new(baseline.ApproverUserId, recipient.Email!.Trim(), rendered.Subject, rendered.Body);
    }
    public async Task<ProjectScheduleEmailPreviewResponse> PreviewAsync(CmScheduleBaseline baseline, int actor, CancellationToken ct)
    {
        var email = await RenderAsync(baseline, ct);
        var claim = new Claim(baseline.Id, actor, CrmConcurrency.Encode(baseline.RowVersion), Hash(email), DateTime.UtcNow.AddMinutes(15));
        return new(protector.Protect(JsonSerializer.Serialize(claim)), [email]);
    }
    public async Task QueueAsync(CmScheduleBaseline baseline, int actor, string previewToken, CancellationToken ct)
    {
        var email = await RenderAsync(baseline, ct);
        Claim? claim;
        try { claim = JsonSerializer.Deserialize<Claim>(protector.Unprotect(previewToken)); }
        catch (Exception ex) when (ex is CryptographicException or JsonException or ArgumentException)
        { throw new CmScheduleException("emailPreviewRequired"); }
        if (claim is null || claim.BaselineId != baseline.Id || claim.Actor != actor || claim.RowVersion != CrmConcurrency.Encode(baseline.RowVersion) || claim.Hash != Hash(email) || claim.ExpiresAt < DateTime.UtcNow)
            throw new CmScheduleException("emailPreviewRequired");
        db.ProjectScheduleEmails.Add(new ProjectScheduleEmail
        {
            OperationalProjectId = baseline.OperationalProjectId,
            RevisionId = baseline.CrmRevisionId,
            CmScheduleBaselineId = baseline.Id,
            RecipientUserId = email.RecipientUserId,
            ToEmail = email.ToEmail,
            Subject = email.Subject,
            Body = email.Body
        });
    }
    private static string Day(DateOnly day) => day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static string Hash(ProjectScheduleEmailPreview email) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(email))));
}
