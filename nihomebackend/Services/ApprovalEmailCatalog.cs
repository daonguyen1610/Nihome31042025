using System.Net;
using System.Text.RegularExpressions;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed record ApprovalEmailDefinition(string Code, string Kind, string Source, string NameKey,
    string[] Tokens, Dictionary<string, string> Sample, string DefaultSubject, string DefaultBody);

public sealed record ApprovalEmailText(string Subject, string Body);

/// <summary>Every approval email the queue can send, with its variables and Vietnamese default text. Later phases add flows here.</summary>
public static class ApprovalEmailCatalog
{
    public const string Link = "{{link}}";
    private static readonly string[] BaseTokens = ["recipientName", "senderName", "contractNumber", "link"];
    private static readonly string[] AppendixTokens = [.. BaseTokens, "appendixTitle"];
    private static readonly string[] TenderTokens = ["recipientName", "senderName", "tenderName", "stage", "link"];
    private static readonly string[] OpportunityTokens = ["recipientName", "senderName", "opportunityName", "customerName", "link"];
    private static readonly string[] ReviewTokens = ["recipientName", "senderName", "reviewTitle", "designStage", "projectName", "link"];
    private static readonly string[] IfcTokens = ["recipientName", "senderName", "releaseNumber", "releaseTitle", "projectCode", "stepName", "link"];
    private static readonly string[] DesignTaskTokens = ["recipientName", "senderName", "taskCode", "taskTitle", "projectName", "link"];

    private const string ContractFooter = "NICON · Thông báo xem xét hợp đồng";
    private const string AppendixFooter = "NICON · Thông báo duyệt phụ lục hợp đồng";
    private const string Gate1Footer = "NICON · Thông báo duyệt Cổng 1";
    private const string TenderFooter = "NICON · Thông báo duyệt bước gói thầu";
    private const string DesignTaskFooter = "NICON · Thông báo duyệt đầu việc thiết kế";
    private const string ReviewFooter = "NICON · Thông báo hồ sơ thiết kế cần góp ý";
    private const string IfcFooter = "NICON · Thông báo duyệt phát hành IFC";

    private static string Body(string heading, string intro, string action, string footer = ContractFooter) => EmailTemplateBaseline.Wrap(heading,
        """
        <p style="margin:0 0 16px;font-size:15px;line-height:24px">Kính gửi <strong>{{recipientName}}</strong>,</p>
        <p style="margin:0 0 18px;font-size:14px;line-height:22px">[[intro]]</p>
        <p style="margin:16px 0 0;font-size:14px;line-height:22px"><a href="{{link}}">[[action]]</a></p>
        <p style="margin:16px 0 0;font-size:13px;line-height:20px;color:#64748b">Email này chỉ thông báo; quyết định được thực hiện trong hệ thống.</p>
        <p style="margin:22px 0 0;font-size:14px;line-height:22px">Trân trọng,<br /><strong>NICON</strong></p>
        """.Replace("[[intro]]", intro).Replace("[[action]]", action),
        footer);

    // Declared before All: static fields start in file order, and All reads them while it is built.
    private static readonly Dictionary<string, string> AppendixSample = new() { ["appendixTitle"] = "VO1 – Thay đổi vật liệu sàn" };
    private static readonly Dictionary<string, string> TenderSample = new()
    {
        ["tenderName"] = "TD-2026-014 · Nhà xưởng Tân Uyên giai đoạn 2",
        ["stage"] = "Lập kế hoạch thầu",
    };
    private static readonly Dictionary<string, string> ReviewSample = new()
    {
        ["reviewTitle"] = "Hồ sơ Concept nhà xưởng Tân Uyên",
        ["designStage"] = "Thiết kế ý tưởng",
        ["projectName"] = "DP-2026-0007 · Nhà xưởng Tân Uyên giai đoạn 2",
    };
    private static readonly Dictionary<string, string> IfcSample = new()
    {
        ["releaseNumber"] = "IFC-2026-003",
        ["releaseTitle"] = "Kết cấu móng và tầng hầm",
        ["projectCode"] = "DP-2026-0007",
        ["stepName"] = "Chủ nhiệm đồ án",
    };
    private static readonly Dictionary<string, string> DesignTaskSample = new()
    {
        ["taskCode"] = "TK-014",
        ["taskTitle"] = "Bản vẽ kết cấu móng",
        ["projectName"] = "DP-2026-0007 · Nhà xưởng Tân Uyên giai đoạn 2",
    };
    private static readonly Dictionary<string, string> OpportunitySample = new()
    {
        ["opportunityName"] = "Nhà xưởng Tân Uyên giai đoạn 2",
        ["customerName"] = "Công ty Minh Long",
    };

    public static readonly IReadOnlyList<ApprovalEmailDefinition> All =
    [
        new("contract.review-requested", ApprovalEmailKinds.Request, PendingApprovalSources.ContractReview,
            "approvalEmail.contract.requested", BaseTokens,
            Sample(), "NICON – Xem xét hợp đồng {{contractNumber}}",
            Body("YÊU CẦU XEM XÉT HỢP ĐỒNG · {{contractNumber}}",
                "<strong>{{senderName}}</strong> đã gửi hợp đồng <strong>{{contractNumber}}</strong> để anh/chị xem xét.",
                "Mở hợp đồng để xem xét")),
        new("contract.review-approved", ApprovalEmailKinds.Result, PendingApprovalSources.ContractReview,
            "approvalEmail.contract.approved", BaseTokens,
            Sample(), "NICON – Hợp đồng {{contractNumber}} đã được duyệt",
            Body("HỢP ĐỒNG ĐÃ ĐƯỢC DUYỆT · {{contractNumber}}",
                "Hợp đồng <strong>{{contractNumber}}</strong> đã qua mọi bước xem xét.", "Mở hợp đồng")),
        new("contract.review-rejected", ApprovalEmailKinds.Result, PendingApprovalSources.ContractReview,
            "approvalEmail.contract.rejected", [.. BaseTokens, "reason"],
            Sample(reason: "Thiếu điều khoản thanh toán"),
            "NICON – Hợp đồng {{contractNumber}} bị trả lại",
            Body("HỢP ĐỒNG BỊ TRẢ LẠI · {{contractNumber}}",
                "<strong>{{senderName}}</strong> trả lại hợp đồng <strong>{{contractNumber}}</strong>. Lý do: {{reason}}",
                "Mở hợp đồng để sửa")),
        new("appendix.review-requested", ApprovalEmailKinds.Request, PendingApprovalSources.ContractAppendix,
            "approvalEmail.appendix.requested", AppendixTokens,
            Sample(extra: AppendixSample),
            "NICON – Duyệt phụ lục {{appendixTitle}} của hợp đồng {{contractNumber}}",
            Body("YÊU CẦU DUYỆT PHỤ LỤC · {{contractNumber}}",
                "<strong>{{senderName}}</strong> đã gửi phụ lục <strong>{{appendixTitle}}</strong> của hợp đồng <strong>{{contractNumber}}</strong> để anh/chị duyệt.",
                "Mở hợp đồng để duyệt phụ lục", AppendixFooter)),
        new("appendix.review-approved", ApprovalEmailKinds.Result, PendingApprovalSources.ContractAppendix,
            "approvalEmail.appendix.approved", AppendixTokens,
            Sample(extra: AppendixSample),
            "NICON – Phụ lục {{appendixTitle}} của hợp đồng {{contractNumber}} đã được duyệt",
            Body("PHỤ LỤC ĐÃ ĐƯỢC DUYỆT · {{contractNumber}}",
                "Phụ lục <strong>{{appendixTitle}}</strong> của hợp đồng <strong>{{contractNumber}}</strong> đã được duyệt.",
                "Mở hợp đồng", AppendixFooter)),
        new("appendix.review-rejected", ApprovalEmailKinds.Result, PendingApprovalSources.ContractAppendix,
            "approvalEmail.appendix.rejected", [.. AppendixTokens, "reason"],
            Sample(reason: "Chưa đủ căn cứ", extra: AppendixSample),
            "NICON – Phụ lục {{appendixTitle}} của hợp đồng {{contractNumber}} bị từ chối",
            Body("PHỤ LỤC BỊ TỪ CHỐI · {{contractNumber}}",
                "<strong>{{senderName}}</strong> từ chối phụ lục <strong>{{appendixTitle}}</strong> của hợp đồng <strong>{{contractNumber}}</strong>. Lý do: {{reason}}",
                "Mở hợp đồng để sửa", AppendixFooter)),
        new("tender.stage-requested", ApprovalEmailKinds.Request, PendingApprovalSources.TenderStage,
            "approvalEmail.tenderStage.requested", TenderTokens, Sample(extra: TenderSample),
            "NICON – Duyệt bước {{stage}} của gói thầu {{tenderName}}",
            Body("YÊU CẦU DUYỆT BƯỚC GÓI THẦU · {{tenderName}}",
                "<strong>{{senderName}}</strong> đề nghị anh/chị duyệt bước <strong>{{stage}}</strong> của gói thầu <strong>{{tenderName}}</strong>.",
                "Mở gói thầu để duyệt", TenderFooter)),
        new("tender.stage-approved", ApprovalEmailKinds.Result, PendingApprovalSources.TenderStage,
            "approvalEmail.tenderStage.approved", TenderTokens, Sample(extra: TenderSample),
            "NICON – Gói thầu {{tenderName}} đã qua bước {{stage}}",
            Body("BƯỚC GÓI THẦU ĐÃ ĐƯỢC DUYỆT · {{tenderName}}",
                "<strong>{{senderName}}</strong> đã duyệt. Gói thầu <strong>{{tenderName}}</strong> đang ở bước <strong>{{stage}}</strong>.",
                "Mở gói thầu", TenderFooter)),
        new("tender.stage-returned", ApprovalEmailKinds.Result, PendingApprovalSources.TenderStage,
            "approvalEmail.tenderStage.returned", [.. TenderTokens, "reason"],
            Sample(reason: "Kế hoạch chưa phân công phòng Thiết kế", extra: TenderSample),
            "NICON – Bước {{stage}} của gói thầu {{tenderName}} bị trả lại",
            Body("BƯỚC GÓI THẦU BỊ TRẢ LẠI · {{tenderName}}",
                "<strong>{{senderName}}</strong> trả lại bước <strong>{{stage}}</strong> của gói thầu <strong>{{tenderName}}</strong>. Lý do: {{reason}}",
                "Mở gói thầu để sửa", TenderFooter)),
        new("opportunity.assessment-requested", ApprovalEmailKinds.Request, PendingApprovalSources.OpportunityAssessment,
            "approvalEmail.gate1.requested", OpportunityTokens, Sample(extra: OpportunitySample),
            "NICON – Duyệt Cổng 1 cho cơ hội {{opportunityName}}",
            Body("YÊU CẦU DUYỆT CỔNG 1 · {{opportunityName}}",
                "<strong>{{senderName}}</strong> đã gửi phiếu đánh giá cơ hội <strong>{{opportunityName}}</strong> (khách hàng {{customerName}}) để anh/chị duyệt.",
                "Mở cơ hội để duyệt", Gate1Footer)),
        new("opportunity.assessment-approved", ApprovalEmailKinds.Result, PendingApprovalSources.OpportunityAssessment,
            "approvalEmail.gate1.approved", OpportunityTokens, Sample(extra: OpportunitySample),
            "NICON – Cơ hội {{opportunityName}} đã qua Cổng 1",
            Body("CƠ HỘI ĐÃ QUA CỔNG 1 · {{opportunityName}}",
                "Cơ hội <strong>{{opportunityName}}</strong> đã qua mọi bước duyệt Cổng 1. Có thể lập báo giá hoặc hồ sơ thầu.",
                "Mở cơ hội", Gate1Footer)),
        new("opportunity.assessment-returned", ApprovalEmailKinds.Result, PendingApprovalSources.OpportunityAssessment,
            "approvalEmail.gate1.returned", [.. OpportunityTokens, "reason"],
            Sample(reason: "Thiếu ảnh khảo sát", extra: OpportunitySample),
            "NICON – Phiếu Cổng 1 của cơ hội {{opportunityName}} bị trả lại",
            Body("PHIẾU CỔNG 1 BỊ TRẢ LẠI · {{opportunityName}}",
                "<strong>{{senderName}}</strong> trả lại phiếu đánh giá cơ hội <strong>{{opportunityName}}</strong>. Lý do: {{reason}}",
                "Mở cơ hội để sửa phiếu", Gate1Footer)),
        new("opportunity.assessment-stopped", ApprovalEmailKinds.Result, PendingApprovalSources.OpportunityAssessment,
            "approvalEmail.gate1.stopped", [.. OpportunityTokens, "reason"],
            Sample(reason: "Rủi ro kỹ thuật cao, năng lực chưa đáp ứng", extra: OpportunitySample),
            "NICON – Cơ hội {{opportunityName}} bị dừng ở Cổng 1",
            Body("CƠ HỘI BỊ DỪNG Ở CỔNG 1 · {{opportunityName}}",
                "<strong>{{senderName}}</strong> dừng cơ hội <strong>{{opportunityName}}</strong> ở Cổng 1; cơ hội chuyển sang Thua. Ghi chú: {{reason}}",
                "Mở cơ hội", Gate1Footer)),
        new("design-task.review-requested", ApprovalEmailKinds.Request, PendingApprovalSources.DesignTask,
            "approvalEmail.designTask.requested", DesignTaskTokens, Sample(extra: DesignTaskSample),
            "NICON – Duyệt đầu việc thiết kế {{taskCode}} của dự án {{projectName}}",
            Body("YÊU CẦU DUYỆT ĐẦU VIỆC THIẾT KẾ · {{taskCode}}",
                "<strong>{{senderName}}</strong> đã hoàn thành đầu việc <strong>{{taskCode}} · {{taskTitle}}</strong> của dự án <strong>{{projectName}}</strong> và gửi anh/chị duyệt.",
                "Mở đầu việc để duyệt", DesignTaskFooter)),
        new("design-task.review-approved", ApprovalEmailKinds.Result, PendingApprovalSources.DesignTask,
            "approvalEmail.designTask.approved", DesignTaskTokens, Sample(extra: DesignTaskSample),
            "NICON – Đầu việc thiết kế {{taskCode}} đã được duyệt",
            Body("ĐẦU VIỆC THIẾT KẾ ĐÃ ĐƯỢC DUYỆT · {{taskCode}}",
                "<strong>{{senderName}}</strong> đã duyệt đầu việc <strong>{{taskCode}} · {{taskTitle}}</strong> của dự án <strong>{{projectName}}</strong>.",
                "Mở đầu việc", DesignTaskFooter)),
        new("design-task.review-rejected", ApprovalEmailKinds.Result, PendingApprovalSources.DesignTask,
            "approvalEmail.designTask.rejected", [.. DesignTaskTokens, "reason"],
            Sample(reason: "Cập nhật lại kích thước trục A-3", extra: DesignTaskSample),
            "NICON – Đầu việc thiết kế {{taskCode}} bị từ chối",
            Body("ĐẦU VIỆC THIẾT KẾ BỊ TỪ CHỐI · {{taskCode}}",
                "<strong>{{senderName}}</strong> từ chối đầu việc <strong>{{taskCode}} · {{taskTitle}}</strong> của dự án <strong>{{projectName}}</strong>. Lý do: {{reason}}",
                "Mở đầu việc để sửa", DesignTaskFooter)),
        new("ifc-release.approval-requested", ApprovalEmailKinds.Request, PendingApprovalSources.IfcRelease,
            "approvalEmail.ifc.requested", IfcTokens, Sample(extra: IfcSample),
            "NICON – Duyệt bước {{stepName}} của gói IFC {{releaseNumber}}",
            Body("YÊU CẦU DUYỆT PHÁT HÀNH IFC · {{releaseNumber}}",
                "<strong>{{senderName}}</strong> đề nghị anh/chị duyệt bước <strong>{{stepName}}</strong> của gói IFC <strong>{{releaseNumber}} · {{releaseTitle}}</strong> (dự án {{projectCode}}).",
                "Mở gói IFC để duyệt", IfcFooter)),
        new("ifc-release.approval-overdue", ApprovalEmailKinds.Request, PendingApprovalSources.IfcRelease,
            "approvalEmail.ifc.overdue", [.. IfcTokens, "dueAt"],
            Sample(extra: IfcSample.Concat(new Dictionary<string, string> { ["dueAt"] = "05/12/2026 09:00" }).ToDictionary()),
            "NICON – Quá hạn duyệt bước {{stepName}} của gói IFC {{releaseNumber}}",
            Body("QUÁ HẠN DUYỆT GÓI IFC · {{releaseNumber}}",
                "Bước <strong>{{stepName}}</strong> của gói IFC <strong>{{releaseNumber}} · {{releaseTitle}}</strong> (dự án {{projectCode}}, do <strong>{{senderName}}</strong> gửi duyệt) đã quá hạn từ <strong>{{dueAt}}</strong> và đang chờ anh/chị.",
                "Mở gói IFC để duyệt", IfcFooter)),
        new("ifc-release.released", ApprovalEmailKinds.Result, PendingApprovalSources.IfcRelease,
            "approvalEmail.ifc.released", IfcTokens, Sample(extra: IfcSample),
            "NICON – Gói IFC {{releaseNumber}} đã được phát hành",
            Body("GÓI IFC ĐÃ ĐƯỢC PHÁT HÀNH · {{releaseNumber}}",
                "<strong>{{senderName}}</strong> đã duyệt bước cuối. Gói IFC <strong>{{releaseNumber}} · {{releaseTitle}}</strong> (dự án {{projectCode}}) đã phát hành.",
                "Mở gói IFC", IfcFooter)),
        new("ifc-release.returned", ApprovalEmailKinds.Result, PendingApprovalSources.IfcRelease,
            "approvalEmail.ifc.returned", [.. IfcTokens, "reason"],
            Sample(reason: "Thiếu bản vẽ mặt bằng tầng 2", extra: IfcSample),
            "NICON – Gói IFC {{releaseNumber}} bị trả lại",
            Body("GÓI IFC BỊ TRẢ LẠI · {{releaseNumber}}",
                "<strong>{{senderName}}</strong> trả lại gói IFC <strong>{{releaseNumber}} · {{releaseTitle}}</strong> ở bước <strong>{{stepName}}</strong>. Lý do: {{reason}}",
                "Mở gói IFC để sửa", IfcFooter)),
        new("ifc-release.withdrawn", ApprovalEmailKinds.Result, PendingApprovalSources.IfcRelease,
            "approvalEmail.ifc.withdrawn", IfcTokens, Sample(extra: IfcSample),
            "NICON – Gói IFC {{releaseNumber}} đã được rút lại",
            Body("GÓI IFC ĐÃ ĐƯỢC RÚT LẠI · {{releaseNumber}}",
                "<strong>{{senderName}}</strong> đã rút gói IFC <strong>{{releaseNumber}} · {{releaseTitle}}</strong> đang chờ duyệt ở bước <strong>{{stepName}}</strong>. Gói trở về Nháp và không cần ai duyệt nữa.",
                "Mở gói IFC", IfcFooter)),
        new("design-review.internal-requested", ApprovalEmailKinds.Request, PendingApprovalSources.DesignReview,
            "approvalEmail.designReview.requested", ReviewTokens, Sample(extra: ReviewSample),
            "NICON – Góp ý hồ sơ thiết kế {{reviewTitle}} của dự án {{projectName}}",
            Body("YÊU CẦU GÓP Ý HỒ SƠ THIẾT KẾ · {{reviewTitle}}",
                "<strong>{{senderName}}</strong> đã trình nội bộ hồ sơ <strong>{{reviewTitle}}</strong> (giai đoạn {{designStage}}) của dự án <strong>{{projectName}}</strong> để anh/chị góp ý.",
                "Mở hồ sơ để góp ý", ReviewFooter)),
        new("design-review.internal-returned", ApprovalEmailKinds.Result, PendingApprovalSources.DesignReview,
            "approvalEmail.designReview.returned", [.. ReviewTokens, "reason"],
            Sample(reason: "Chưa cập nhật phương án mặt đứng", extra: ReviewSample),
            "NICON – Hồ sơ thiết kế {{reviewTitle}} bị trả lại",
            Body("HỒ SƠ THIẾT KẾ BỊ TRẢ LẠI · {{reviewTitle}}",
                "<strong>{{senderName}}</strong> trả lại hồ sơ <strong>{{reviewTitle}}</strong> (giai đoạn {{designStage}}) của dự án <strong>{{projectName}}</strong> trước khi gửi khách hàng. Lý do: {{reason}}",
                "Mở hồ sơ", ReviewFooter)),
    ];

    public static ApprovalEmailDefinition? Find(string code) => All.FirstOrDefault(d => d.Code == code);

    public static bool IsManaged(string code) => Find(code) is not null;

    private static Dictionary<string, string> Sample(string? reason = null, Dictionary<string, string>? extra = null)
    {
        var data = new Dictionary<string, string>
        {
            ["recipientName"] = "Nguyễn Văn An",
            ["senderName"] = "Trần Thị Bình",
            ["contractNumber"] = "HD-2026-014",
            ["link"] = "https://nihome.example/admin/contracts/14",
        };
        if (reason is not null) data["reason"] = reason;
        foreach (var (key, value) in extra ?? []) data[key] = value;
        return data;
    }
}

public static class ApprovalEmailKinds
{
    public const string Request = "Request";
    public const string Result = "Result";
}

public static class ApprovalEmailTemplates
{
    public const int MaxValueLength = 500;
    private static readonly Regex TokenPattern = new(@"\{\{(\w+)\}\}", RegexOptions.Compiled);

    /// <summary>Checks one template text against its catalog entry; throws with a message that names the rule.</summary>
    public static string Validate(ApprovalEmailDefinition definition, string value, bool body)
    {
        var text = (value ?? "").Trim();
        var names = TokenPattern.Matches(text).Select(m => m.Groups[1].Value).ToList();
        var rest = TokenPattern.Replace(text, "");
        var message = body
            ? "Nội dung cần 1–8.000 ký tự HTML an toàn, có liên kết <a href=\"{{link}}\"> và chỉ dùng biến: " + string.Join(", ", definition.Tokens) + "."
            : "Tiêu đề cần 1–200 ký tự trên một dòng, không dùng biến reason và chỉ dùng biến: " + string.Join(", ", definition.Tokens.Where(t => t != "reason")) + ".";
        if (text.Length < 1 || text.Length > (body ? 8000 : 200) ||
            !body && (text.Contains('\r') || text.Contains('\n') || names.Contains("reason", StringComparer.OrdinalIgnoreCase)) ||
            names.Any(n => !definition.Tokens.Contains(n, StringComparer.OrdinalIgnoreCase)) ||
            rest.Contains("{{") || rest.Contains("}}") ||
            body && (!text.Contains("<a href=\"" + ApprovalEmailCatalog.Link + "\">", StringComparison.OrdinalIgnoreCase) ||
                !WorkPackageApprovalEmailTemplates.IsSafeApprovalHtml(text.Replace(ApprovalEmailCatalog.Link, "{{workPackageUrl}}"))))
            throw new ArgumentException(message);
        return text;
    }

    /// <summary>Fills the variables. Body values are HTML encoded; subject values are plain text with line breaks removed. Each value is cut to <see cref="MaxValueLength"/>.</summary>
    public static ApprovalEmailText Render(ApprovalEmailText template, IReadOnlyDictionary<string, string> values)
    {
        string Cut(string v) => v.Length > MaxValueLength ? v[..MaxValueLength] : v;
        var subjectValues = values.ToDictionary(p => p.Key,
            p => Cut(p.Value).Replace("\r", " ").Replace("\n", " "), StringComparer.OrdinalIgnoreCase);
        var bodyValues = values.ToDictionary(p => p.Key,
            p => p.Key.Equals("link", StringComparison.OrdinalIgnoreCase) ? WebUtility.HtmlEncode(p.Value) : WebUtility.HtmlEncode(Cut(p.Value)),
            StringComparer.OrdinalIgnoreCase);
        var subject = EmailTemplateFormatter.ReplaceTokens(template.Subject, subjectValues);
        return new(subject.Length > 200 ? subject[..200] : subject,
            EmailTemplateFormatter.ReplaceTokens(template.Body, bodyValues));
    }
}
