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

    private const string ContractFooter = "NICON · Thông báo xem xét hợp đồng";
    private const string AppendixFooter = "NICON · Thông báo duyệt phụ lục hợp đồng";

    private static string Body(string heading, string intro, string action, string footer = ContractFooter) => EmailTemplateBaseline.Wrap(heading,
        """
        <p style="margin:0 0 16px;font-size:15px;line-height:24px">Kính gửi <strong>{{recipientName}}</strong>,</p>
        <p style="margin:0 0 18px;font-size:14px;line-height:22px">[[intro]]</p>
        <p style="margin:16px 0 0;font-size:14px;line-height:22px"><a href="{{link}}">[[action]]</a></p>
        <p style="margin:16px 0 0;font-size:13px;line-height:20px;color:#64748b">Email này chỉ thông báo; quyết định được thực hiện trong hệ thống.</p>
        <p style="margin:22px 0 0;font-size:14px;line-height:22px">Trân trọng,<br /><strong>NICON</strong></p>
        """.Replace("[[intro]]", intro).Replace("[[action]]", action),
        footer);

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
            Sample(appendixTitle: "VO1 – Thay đổi vật liệu sàn"),
            "NICON – Duyệt phụ lục {{appendixTitle}} của hợp đồng {{contractNumber}}",
            Body("YÊU CẦU DUYỆT PHỤ LỤC · {{contractNumber}}",
                "<strong>{{senderName}}</strong> đã gửi phụ lục <strong>{{appendixTitle}}</strong> của hợp đồng <strong>{{contractNumber}}</strong> để anh/chị duyệt.",
                "Mở hợp đồng để duyệt phụ lục", AppendixFooter)),
        new("appendix.review-approved", ApprovalEmailKinds.Result, PendingApprovalSources.ContractAppendix,
            "approvalEmail.appendix.approved", AppendixTokens,
            Sample(appendixTitle: "VO1 – Thay đổi vật liệu sàn"),
            "NICON – Phụ lục {{appendixTitle}} của hợp đồng {{contractNumber}} đã được duyệt",
            Body("PHỤ LỤC ĐÃ ĐƯỢC DUYỆT · {{contractNumber}}",
                "Phụ lục <strong>{{appendixTitle}}</strong> của hợp đồng <strong>{{contractNumber}}</strong> đã được duyệt.",
                "Mở hợp đồng", AppendixFooter)),
        new("appendix.review-rejected", ApprovalEmailKinds.Result, PendingApprovalSources.ContractAppendix,
            "approvalEmail.appendix.rejected", [.. AppendixTokens, "reason"],
            Sample(reason: "Chưa đủ căn cứ", appendixTitle: "VO1 – Thay đổi vật liệu sàn"),
            "NICON – Phụ lục {{appendixTitle}} của hợp đồng {{contractNumber}} bị từ chối",
            Body("PHỤ LỤC BỊ TỪ CHỐI · {{contractNumber}}",
                "<strong>{{senderName}}</strong> từ chối phụ lục <strong>{{appendixTitle}}</strong> của hợp đồng <strong>{{contractNumber}}</strong>. Lý do: {{reason}}",
                "Mở hợp đồng để sửa", AppendixFooter)),
    ];

    public static ApprovalEmailDefinition? Find(string code) => All.FirstOrDefault(d => d.Code == code);

    public static bool IsManaged(string code) => Find(code) is not null;

    private static Dictionary<string, string> Sample(string? reason = null, string? appendixTitle = null)
    {
        var data = new Dictionary<string, string>
        {
            ["recipientName"] = "Nguyễn Văn An",
            ["senderName"] = "Trần Thị Bình",
            ["contractNumber"] = "HD-2026-014",
            ["link"] = "https://nihome.example/admin/contracts/14",
        };
        if (reason is not null) data["reason"] = reason;
        if (appendixTitle is not null) data["appendixTitle"] = appendixTitle;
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
