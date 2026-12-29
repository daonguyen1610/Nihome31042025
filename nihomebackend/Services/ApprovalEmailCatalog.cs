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
    private static readonly string[] WorkTaskTokens = ["recipientName", "senderName", "taskTitle", "packageName", "link"];
    private static readonly string[] BoqTokens = ["recipientName", "senderName", "revisionNumber", "projectName", "link"];
    private static readonly string[] MaterialRequestTokens = ["recipientName", "senderName", "requestCode", "projectName", "link"];
    private static readonly string[] PermitTokens = ["recipientName", "senderName", "permitType", "projectName", "link"];
    private static readonly string[] VariationOrderTokens = ["recipientName", "senderName", "voTitle", "projectName", "link"];
    private static readonly string[] QuoteTokens = ["recipientName", "senderName", "quoteCode", "quoteVersion", "grandTotal", "currency", "validUntil", "link"];
    private static readonly string[] QuoteResultTokens = [.. QuoteTokens, "approverName", "decisionLabel", "decisionNote"];
    private static readonly string[] WorkPackageTokens = ["recipientName", "senderName", "workPackageCode", "workPackageName", "recordType", "recordReference", "link"];
    private static readonly string[] ClosureTokens = ["recipientName", "senderName", "gateName", "projectCode", "projectName", "detail", "link"];
    private static readonly string[] QuantityPlanTokens = ["recipientName", "senderName", "projectCode", "projectName", "version", "link"];
    private static readonly string[] PreparationTokens = [.. QuantityPlanTokens, "changeReason"];
    private static readonly string[] ScheduleTokens = ["recipientName", "senderName", "eventName", "projectCode", "projectName", "version", "changeReason", "changeSummary", "link"];
    private static readonly string[] PaymentBatchTokens = ["recipientName", "senderName", "batchCode", "payDate", "detail", "link"];

    private const string ContractFooter = "NICON · Thông báo xem xét hợp đồng";
    private const string AppendixFooter = "NICON · Thông báo duyệt phụ lục hợp đồng";
    private const string Gate1Footer = "NICON · Thông báo duyệt Cổng 1";
    private const string TenderFooter = "NICON · Thông báo duyệt bước gói thầu";
    private const string DesignTaskFooter = "NICON · Thông báo duyệt đầu việc thiết kế";
    private const string ReviewFooter = "NICON · Thông báo hồ sơ thiết kế cần góp ý";
    private const string IfcFooter = "NICON · Thông báo duyệt phát hành IFC";
    private const string WorkTaskFooter = "NICON · Thông báo xác nhận đầu việc";
    private const string BoqFooter = "NICON · Thông báo duyệt BOQ dự án";
    private const string MaterialRequestFooter = "NICON · Thông báo duyệt yêu cầu vật tư";
    private const string PermitFooter = "NICON · Thông báo duyệt miễn giấy phép";
    private const string VariationOrderFooter = "NICON · Thông báo duyệt phát sinh (VO)";
    private const string QuoteFooter = "NICON · Thông báo duyệt báo giá";
    private const string WorkPackageFooter = "NICON · Thông báo duyệt nhóm công việc";
    private const string QuantityPlanFooter = "NICON · Kế hoạch khối lượng";
    private const string CmScheduleFooter = "NICON · Thông báo kế hoạch CM";
    private const string ProjectScheduleFooter = "NICON · Thông báo tiến độ tổng thể";
    private const string ProjectClosureFooter = "NICON · Thông báo duyệt cổng dự án";
    private const string PaymentBatchFooter = "NICON · Thông báo đợt chi tuần";

    private static string Body(string heading, string intro, string action, string footer = ContractFooter) => EmailTemplateBaseline.Wrap(heading,
        """
        <p style="margin:0 0 16px;font-size:15px;line-height:24px">Kính gửi <strong>{{recipientName}}</strong>,</p>
        <p style="margin:0 0 18px;font-size:14px;line-height:22px">[[intro]]</p>
        <p style="margin:16px 0 0;font-size:14px;line-height:22px"><a href="{{link}}">[[action]]</a></p>
        <p style="margin:16px 0 0;font-size:13px;line-height:20px;color:#64748b">Email này chỉ thông báo; quyết định được thực hiện trong hệ thống.</p>
        <p style="margin:22px 0 0;font-size:14px;line-height:22px">Trân trọng,<br /><strong>NICON</strong></p>
        """.Replace("[[intro]]", intro).Replace("[[action]]", action),
        footer);

    private static string PreparationBody(string heading, string action, string note = "") => Body(heading,
        "<strong>{{senderName}}</strong> " + action + " hồ sơ chuẩn bị thi công của dự án " +
        "{{projectCode}} · {{projectName}} (bản đề xuất v{{version}}).<br />Lý do đề nghị: {{changeReason}}" + note,
        "Mở hồ sơ chuẩn bị", "NICON · Hồ sơ chuẩn bị thi công");

    /// <summary>A schedule email: the intro, then the reason and the items of the plan, then the link.</summary>
    private static string ScheduleBody(string heading, string intro, string action, string footer) => Body(heading,
        intro + """
        </p>
        <div style="margin:0 0 18px;padding:16px;background:#f8fafc;border:1px solid #e5e7eb">
          <p style="margin:0;font-size:16px;font-weight:700;line-height:24px">{{projectCode}} · phiên bản {{version}}</p>
          <p style="margin:4px 0 0;font-size:14px;line-height:22px">{{projectName}}</p>
          <p style="margin:16px 0 0;font-size:13px;line-height:20px;color:#64748b">Lý do lập hoặc điều chỉnh</p>
          <p style="margin:4px 0 0;font-size:14px;line-height:22px;white-space:pre-line">{{changeReason}}</p>
          <p style="margin:16px 0 0;font-size:13px;line-height:20px;color:#64748b">Hạng mục</p>
          <p style="margin:4px 0 0;font-size:14px;line-height:22px;white-space:pre-line">{{changeSummary}}</p>
        </div>
        <p style="margin:0;font-size:14px;line-height:22px">Mở hệ thống để xem chi tiết.
        """, action, footer);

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
    private static readonly Dictionary<string, string> WorkTaskSample = new()
    {
        ["taskTitle"] = "Lập hồ sơ pháp lý xin phép xây dựng",
        ["packageName"] = "WP-2026-021 · Nhà xưởng Tân Uyên giai đoạn 2",
    };
    private static readonly Dictionary<string, string> BoqSample = new()
    {
        ["revisionNumber"] = "3",
        ["projectName"] = "PJ-2026-0007 · Nhà xưởng Tân Uyên giai đoạn 2",
    };
    private static readonly Dictionary<string, string> MaterialRequestSample = new()
    {
        ["requestCode"] = "MR-2026-0042",
        ["projectName"] = "PJ-2026-0007 · Nhà xưởng Tân Uyên giai đoạn 2",
    };
    private static readonly Dictionary<string, string> PermitSample = new()
    {
        ["permitType"] = "Giấy phép xây dựng",
        ["projectName"] = "DA-026 · Nhà xưởng Hưng Phát",
        ["link"] = "https://nihome.example/admin/permits?permitId=14",
    };
    private static readonly Dictionary<string, string> VariationOrderSample = new()
    {
        ["voTitle"] = "VO-02 – Bổ sung mái che khu xuất hàng",
        ["projectName"] = "PJ-2026-0007 · Nhà xưởng Tân Uyên giai đoạn 2",
    };
    private static readonly Dictionary<string, string> QuoteSample = new()
    {
        ["quoteCode"] = "BG-2026-0031",
        ["quoteVersion"] = "2",
        ["grandTotal"] = "1,250,000,000",
        ["currency"] = "VND",
        ["validUntil"] = "31/12/2026",
        ["link"] = "https://nihome.example/admin/quotes/31",
    };
    private static readonly Dictionary<string, string> QuoteResultSample = new(QuoteSample)
    {
        ["approverName"] = "Trần Thị Bình",
        ["decisionLabel"] = "Đã phê duyệt",
        ["decisionNote"] = "Đồng ý mức chiết khấu 3%.",
    };
    private static readonly Dictionary<string, string> WorkPackageSample = new()
    {
        ["workPackageCode"] = "WP-2026-021",
        ["workPackageName"] = "Nhà xưởng Tân Uyên giai đoạn 2",
        ["recordType"] = "Báo giá đầu vào",
        ["recordReference"] = "Thép Hòa Phát · báo giá 12/2026",
        ["link"] = "https://nihome.example/admin/work-packages/21",
    };
    private static readonly Dictionary<string, string> QuantityPlanSample = new()
    {
        ["projectCode"] = "PJ-2026-0007",
        ["projectName"] = "Nhà xưởng Tân Uyên giai đoạn 2",
        ["version"] = "2",
        ["link"] = "https://nihome.example" + QuantityPlanService.Link(7, 0),
    };
    private static readonly Dictionary<string, string> PreparationSample = new(QuantityPlanSample)
    {
        ["changeReason"] = "Thay sơ đồ tổ chức ban chỉ huy công trường.",
        ["link"] = "https://nihome.example" + ConstructionPreparationChangeNotifier.LinkPath(7)
    };
    private static readonly Dictionary<string, string> ScheduleSample = new()
    {
        ["eventName"] = "Yêu cầu duyệt tiến độ",
        ["projectCode"] = "PJ-2026-0007",
        ["projectName"] = "Nhà xưởng Tân Uyên giai đoạn 2",
        ["version"] = "2",
        ["changeReason"] = "Điều chỉnh tiến độ thi công theo mốc bàn giao mặt bằng.",
        ["changeSummary"] = "1.1 · Móng và hạ tầng: 01/03/2026 – 15/04/2026\n1.2 · Kết cấu thép: 16/04/2026 – 30/06/2026",
        ["link"] = "https://nihome.example/admin/operational-projects/7?tab=schedule",
    };
    private static readonly Dictionary<string, string> PaymentBatchSample = new()
    {
        ["batchCode"] = "DC-20261218",
        ["payDate"] = "22/12/2026",
        ["detail"] = "Tổng: 1,250,000,000 VND.",
    };

    private static readonly Dictionary<string, string> ClosureSample = new()
    {
        ["gateName"] = "Cổng 7: đóng dự án",
        ["projectCode"] = "PJ-2026-0007",
        ["projectName"] = "Nhà xưởng Tân Uyên giai đoạn 2",
        ["detail"] = "Bài học kinh nghiệm: Bê tông móng cần thử mẫu sớm hơn.",
        ["link"] = "https://nihome.example/admin/operational-projects/7?tab=closure",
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
        new("work-task.confirm-requested", ApprovalEmailKinds.Request, PendingApprovalSources.TaskConfirmation,
            "approvalEmail.workTask.requested", WorkTaskTokens, Sample(extra: WorkTaskSample),
            "NICON – Xác nhận đầu việc {{taskTitle}}",
            Body("YÊU CẦU XÁC NHẬN ĐẦU VIỆC · {{packageName}}",
                "<strong>{{senderName}}</strong> đã báo xong đầu việc <strong>{{taskTitle}}</strong> của gói <strong>{{packageName}}</strong> và chờ anh/chị xác nhận.",
                "Mở đầu việc để xác nhận", WorkTaskFooter)),
        new("work-task.confirmed", ApprovalEmailKinds.Result, PendingApprovalSources.TaskConfirmation,
            "approvalEmail.workTask.confirmed", WorkTaskTokens, Sample(extra: WorkTaskSample),
            "NICON – Đầu việc {{taskTitle}} đã được xác nhận",
            Body("ĐẦU VIỆC ĐÃ ĐƯỢC XÁC NHẬN · {{packageName}}",
                "<strong>{{senderName}}</strong> đã xác nhận đầu việc <strong>{{taskTitle}}</strong> của gói <strong>{{packageName}}</strong>.",
                "Mở đầu việc", WorkTaskFooter)),
        new("work-task.confirm-returned", ApprovalEmailKinds.Result, PendingApprovalSources.TaskConfirmation,
            "approvalEmail.workTask.returned", [.. WorkTaskTokens, "reason"],
            Sample(reason: "Thiếu biên bản nghiệm thu nội bộ", extra: WorkTaskSample),
            "NICON – Đầu việc {{taskTitle}} bị trả lại",
            Body("ĐẦU VIỆC BỊ TRẢ LẠI · {{packageName}}",
                "<strong>{{senderName}}</strong> trả lại đầu việc <strong>{{taskTitle}}</strong> của gói <strong>{{packageName}}</strong>. Lý do: {{reason}}",
                "Mở đầu việc để làm tiếp", WorkTaskFooter)),
        new("work-task.confirm-withdrawn", ApprovalEmailKinds.Result, PendingApprovalSources.TaskConfirmation,
            "approvalEmail.workTask.withdrawn", WorkTaskTokens, Sample(extra: WorkTaskSample),
            "NICON – Đầu việc {{taskTitle}} không còn chờ xác nhận",
            Body("ĐẦU VIỆC KHÔNG CÒN CHỜ XÁC NHẬN · {{packageName}}",
                "<strong>{{senderName}}</strong> đã mở lại, hủy hoặc tạm dừng đầu việc <strong>{{taskTitle}}</strong> của gói <strong>{{packageName}}</strong>. Anh/chị không cần xác nhận đầu việc này nữa.",
                "Mở đầu việc", WorkTaskFooter)),
        new("boq-revision.requested", ApprovalEmailKinds.Request, PendingApprovalSources.BoqRevision,
            "approvalEmail.boqRevision.requested", BoqTokens, Sample(extra: BoqSample),
            "NICON – Duyệt BOQ lần {{revisionNumber}} của dự án {{projectName}}",
            Body("YÊU CẦU DUYỆT BOQ · {{projectName}}",
                "<strong>{{senderName}}</strong> đã gửi BOQ lần <strong>{{revisionNumber}}</strong> của dự án <strong>{{projectName}}</strong> để anh/chị duyệt.",
                "Mở BOQ để duyệt", BoqFooter)),
        new("boq-revision.approved", ApprovalEmailKinds.Result, PendingApprovalSources.BoqRevision,
            "approvalEmail.boqRevision.approved", BoqTokens, Sample(extra: BoqSample),
            "NICON – BOQ lần {{revisionNumber}} của dự án {{projectName}} đã được duyệt",
            Body("BOQ ĐÃ ĐƯỢC DUYỆT · {{projectName}}",
                "<strong>{{senderName}}</strong> đã duyệt BOQ lần <strong>{{revisionNumber}}</strong> của dự án <strong>{{projectName}}</strong>.",
                "Mở BOQ", BoqFooter)),
        new("boq-revision.rejected", ApprovalEmailKinds.Result, PendingApprovalSources.BoqRevision,
            "approvalEmail.boqRevision.rejected", [.. BoqTokens, "reason"],
            Sample(reason: "Đơn giá thép chưa cập nhật theo báo giá tháng 11", extra: BoqSample),
            "NICON – BOQ lần {{revisionNumber}} của dự án {{projectName}} bị từ chối",
            Body("BOQ BỊ TỪ CHỐI · {{projectName}}",
                "<strong>{{senderName}}</strong> từ chối BOQ lần <strong>{{revisionNumber}}</strong> của dự án <strong>{{projectName}}</strong>. Lý do: {{reason}}",
                "Mở BOQ để sửa", BoqFooter)),
        new("material-request.site-check-requested", ApprovalEmailKinds.Request, PendingApprovalSources.MaterialRequestSiteCheck,
            "approvalEmail.materialRequest.siteCheckRequested", MaterialRequestTokens, Sample(extra: MaterialRequestSample),
            "NICON – Kiểm tra yêu cầu vật tư {{requestCode}} của dự án {{projectName}}",
            Body("KIỂM TRA YÊU CẦU VẬT TƯ · {{requestCode}}",
                "<strong>{{senderName}}</strong> đã gửi yêu cầu vật tư <strong>{{requestCode}}</strong> của dự án <strong>{{projectName}}</strong> để anh/chị kiểm tra.",
                "Mở yêu cầu để kiểm tra", MaterialRequestFooter)),
        new("material-request.requested", ApprovalEmailKinds.Request, PendingApprovalSources.MaterialRequest,
            "approvalEmail.materialRequest.requested", MaterialRequestTokens, Sample(extra: MaterialRequestSample),
            "NICON – Duyệt yêu cầu vật tư {{requestCode}} của dự án {{projectName}}",
            Body("YÊU CẦU DUYỆT VẬT TƯ · {{requestCode}}",
                "<strong>{{senderName}}</strong> đã gửi yêu cầu vật tư <strong>{{requestCode}}</strong> của dự án <strong>{{projectName}}</strong> để anh/chị duyệt.",
                "Mở yêu cầu để duyệt", MaterialRequestFooter)),
        new("material-request.approved", ApprovalEmailKinds.Result, PendingApprovalSources.MaterialRequest,
            "approvalEmail.materialRequest.approved", MaterialRequestTokens, Sample(extra: MaterialRequestSample),
            "NICON – Yêu cầu vật tư {{requestCode}} đã được duyệt",
            Body("YÊU CẦU VẬT TƯ ĐÃ ĐƯỢC DUYỆT · {{requestCode}}",
                "<strong>{{senderName}}</strong> đã duyệt yêu cầu vật tư <strong>{{requestCode}}</strong> của dự án <strong>{{projectName}}</strong>.",
                "Mở yêu cầu", MaterialRequestFooter)),
        new("material-request.rejected", ApprovalEmailKinds.Result, PendingApprovalSources.MaterialRequest,
            "approvalEmail.materialRequest.rejected", [.. MaterialRequestTokens, "reason"],
            Sample(reason: "Khối lượng vượt BOQ đã duyệt", extra: MaterialRequestSample),
            "NICON – Yêu cầu vật tư {{requestCode}} bị từ chối",
            Body("YÊU CẦU VẬT TƯ BỊ TỪ CHỐI · {{requestCode}}",
                "<strong>{{senderName}}</strong> từ chối yêu cầu vật tư <strong>{{requestCode}}</strong> của dự án <strong>{{projectName}}</strong>. Lý do: {{reason}}",
                "Mở yêu cầu để sửa", MaterialRequestFooter)),
        new("material-request.cancelled", ApprovalEmailKinds.Result, PendingApprovalSources.MaterialRequest,
            "approvalEmail.materialRequest.cancelled", [.. MaterialRequestTokens, "reason"],
            Sample(reason: "Đổi sang dùng vật tư còn tồn kho", extra: MaterialRequestSample),
            "NICON – Yêu cầu vật tư {{requestCode}} đã bị hủy",
            Body("YÊU CẦU VẬT TƯ ĐÃ BỊ HỦY · {{requestCode}}",
                "<strong>{{senderName}}</strong> đã hủy yêu cầu vật tư <strong>{{requestCode}}</strong> của dự án <strong>{{projectName}}</strong>. Lý do: {{reason}}",
                "Mở yêu cầu", MaterialRequestFooter)),
        new(PermitExemptionEmails.Requested, ApprovalEmailKinds.Request, PendingApprovalSources.PermitExemption,
            "approvalEmail.permitExemption.requested", [.. PermitTokens, "reason"],
            Sample(reason: "Công trình thuộc diện miễn giấy phép.", extra: PermitSample),
            "NICON · Đề nghị duyệt miễn {{permitType}} · {{projectName}}",
            Body("ĐỀ NGHỊ DUYỆT MIỄN GIẤY PHÉP",
                "<strong>{{senderName}}</strong> đề nghị miễn <strong>{{permitType}}</strong> khi khởi công dự án {{projectName}}. {{reason}}",
                "Mở giấy phép để duyệt", PermitFooter)),
        new(PermitExemptionEmails.Approved, ApprovalEmailKinds.Result, PendingApprovalSources.PermitExemption,
            "approvalEmail.permitExemption.approved", PermitTokens, Sample(extra: PermitSample),
            "NICON · Đã duyệt miễn {{permitType}} · {{projectName}}",
            Body("ĐÃ DUYỆT MIỄN GIẤY PHÉP",
                "<strong>{{senderName}}</strong> đã duyệt miễn <strong>{{permitType}}</strong> khi khởi công dự án {{projectName}}.",
                "Mở giấy phép", PermitFooter)),
        new(PermitExemptionEmails.Rejected, ApprovalEmailKinds.Result, PendingApprovalSources.PermitExemption,
            "approvalEmail.permitExemption.rejected", [.. PermitTokens, "reason"],
            Sample(reason: "Hồ sơ chưa nêu căn cứ miễn.", extra: PermitSample),
            "NICON · Đã từ chối miễn {{permitType}} · {{projectName}}",
            Body("ĐÃ TỪ CHỐI MIỄN GIẤY PHÉP",
                "<strong>{{senderName}}</strong> đã từ chối yêu cầu miễn <strong>{{permitType}}</strong> của dự án {{projectName}}. {{reason}}",
                "Mở giấy phép", PermitFooter)),
        new(PermitExemptionEmails.Closed, ApprovalEmailKinds.Result, PendingApprovalSources.PermitExemption,
            "approvalEmail.permitExemption.closed", [.. PermitTokens, "action", "reason"],
            Sample(reason: "Phạm vi thi công đã thay đổi.", extra: new(PermitSample) { ["action"] = "thu hồi miễn" }),
            "NICON · Đã {{action}} {{permitType}} · {{projectName}}",
            Body("ĐÃ ĐÓNG YÊU CẦU MIỄN GIẤY PHÉP",
                "<strong>{{senderName}}</strong> đã {{action}} <strong>{{permitType}}</strong> của dự án {{projectName}}. {{reason}}",
                "Mở giấy phép", PermitFooter)),
        new("variation-order.check-requested", ApprovalEmailKinds.Request, PendingApprovalSources.VariationOrderCheck,
            "approvalEmail.variationOrder.checkRequested", VariationOrderTokens, Sample(extra: VariationOrderSample),
            "NICON – Kiểm tra phát sinh {{voTitle}} của dự án {{projectName}}",
            Body("YÊU CẦU KIỂM TRA PHÁT SINH · {{projectName}}",
                "<strong>{{senderName}}</strong> đã gửi phát sinh <strong>{{voTitle}}</strong> của dự án <strong>{{projectName}}</strong> để Phòng CM kiểm tra.",
                "Mở phát sinh để kiểm tra", VariationOrderFooter)),
        new("variation-order.checked", ApprovalEmailKinds.Result, PendingApprovalSources.VariationOrderCheck,
            "approvalEmail.variationOrder.checked", VariationOrderTokens, Sample(extra: VariationOrderSample),
            "NICON – Phát sinh {{voTitle}} đã qua kiểm tra CM",
            Body("PHÁT SINH ĐÃ QUA KIỂM TRA CM · {{projectName}}",
                "<strong>{{senderName}}</strong> đã kiểm tra đạt phát sinh <strong>{{voTitle}}</strong> của dự án <strong>{{projectName}}</strong>. Phát sinh đang chờ duyệt.",
                "Mở phát sinh", VariationOrderFooter)),
        new("variation-order.check-returned", ApprovalEmailKinds.Result, PendingApprovalSources.VariationOrderCheck,
            "approvalEmail.variationOrder.checkReturned", [.. VariationOrderTokens, "reason"],
            Sample(reason: "Thiếu bản vẽ chi tiết mái che", extra: VariationOrderSample),
            "NICON – Phát sinh {{voTitle}} bị Phòng CM trả lại",
            Body("PHÁT SINH BỊ TRẢ LẠI KHI KIỂM TRA · {{projectName}}",
                "<strong>{{senderName}}</strong> trả lại phát sinh <strong>{{voTitle}}</strong> của dự án <strong>{{projectName}}</strong>. Lý do: {{reason}}",
                "Mở phát sinh để sửa", VariationOrderFooter)),
        new("variation-order.decision-requested", ApprovalEmailKinds.Request, PendingApprovalSources.VariationOrder,
            "approvalEmail.variationOrder.decisionRequested", VariationOrderTokens, Sample(extra: VariationOrderSample),
            "NICON – Duyệt phát sinh {{voTitle}} của dự án {{projectName}}",
            Body("YÊU CẦU DUYỆT PHÁT SINH · {{projectName}}",
                "Phát sinh <strong>{{voTitle}}</strong> của dự án <strong>{{projectName}}</strong> đã được <strong>{{senderName}}</strong> kiểm tra đạt và chờ anh/chị duyệt.",
                "Mở phát sinh để duyệt", VariationOrderFooter)),
        new("variation-order.approved", ApprovalEmailKinds.Result, PendingApprovalSources.VariationOrder,
            "approvalEmail.variationOrder.approved", VariationOrderTokens, Sample(extra: VariationOrderSample),
            "NICON – Phát sinh {{voTitle}} đã được duyệt",
            Body("PHÁT SINH ĐÃ ĐƯỢC DUYỆT · {{projectName}}",
                "<strong>{{senderName}}</strong> đã duyệt phát sinh <strong>{{voTitle}}</strong> của dự án <strong>{{projectName}}</strong>.",
                "Mở phát sinh", VariationOrderFooter)),
        new("variation-order.returned", ApprovalEmailKinds.Result, PendingApprovalSources.VariationOrder,
            "approvalEmail.variationOrder.returned", [.. VariationOrderTokens, "reason"],
            Sample(reason: "Đơn giá vượt hạn mức đã thống nhất với chủ đầu tư", extra: VariationOrderSample),
            "NICON – Phát sinh {{voTitle}} bị trả lại",
            Body("PHÁT SINH BỊ TRẢ LẠI · {{projectName}}",
                "<strong>{{senderName}}</strong> trả lại phát sinh <strong>{{voTitle}}</strong> của dự án <strong>{{projectName}}</strong>. Lý do: {{reason}}",
                "Mở phát sinh để sửa", VariationOrderFooter)),
        new("quote.approval-requested", ApprovalEmailKinds.Request, PendingApprovalSources.Quote,
            "approvalEmail.quote.requested", QuoteTokens, Sample(extra: QuoteSample),
            "NICON – Duyệt báo giá {{quoteCode}} phiên bản {{quoteVersion}}",
            Body("YÊU CẦU DUYỆT BÁO GIÁ · {{quoteCode}}",
                "<strong>{{senderName}}</strong> đã gửi báo giá <strong>{{quoteCode}}</strong> phiên bản {{quoteVersion}}, tổng giá trị <strong>{{grandTotal}} {{currency}}</strong>, hiệu lực đến {{validUntil}}, để anh/chị duyệt.",
                "Mở báo giá để duyệt", QuoteFooter)),
        new("quote.approved", ApprovalEmailKinds.Result, PendingApprovalSources.Quote,
            "approvalEmail.quote.approved", QuoteResultTokens, Sample(extra: QuoteResultSample),
            "NICON – Báo giá {{quoteCode}} phiên bản {{quoteVersion}}: {{decisionLabel}}",
            Body("BÁO GIÁ ĐÃ ĐƯỢC DUYỆT · {{quoteCode}}",
                "<strong>{{approverName}}</strong> đã duyệt báo giá <strong>{{quoteCode}}</strong> phiên bản {{quoteVersion}}, tổng giá trị {{grandTotal}} {{currency}}. Ghi chú: {{decisionNote}}",
                "Mở báo giá", QuoteFooter)),
        new("quote.rejected", ApprovalEmailKinds.Result, PendingApprovalSources.Quote,
            "approvalEmail.quote.rejected", QuoteResultTokens,
            Sample(extra: new(QuoteResultSample) { ["decisionLabel"] = "Từ chối", ["decisionNote"] = "Chiết khấu vượt mức cho phép." }),
            "NICON – Báo giá {{quoteCode}} phiên bản {{quoteVersion}}: {{decisionLabel}}",
            Body("BÁO GIÁ BỊ TỪ CHỐI · {{quoteCode}}",
                "<strong>{{approverName}}</strong> từ chối báo giá <strong>{{quoteCode}}</strong> phiên bản {{quoteVersion}}. Lý do: {{decisionNote}}",
                "Mở báo giá để sửa", QuoteFooter)),
        new("input-price-offer.requested", ApprovalEmailKinds.Request, PendingApprovalSources.InputPriceOffer,
            "approvalEmail.inputPriceOffer.requested", WorkPackageTokens, Sample(extra: WorkPackageSample),
            "NICON – Duyệt báo giá đầu vào {{recordReference}} của nhóm {{workPackageCode}}",
            Body("YÊU CẦU DUYỆT BÁO GIÁ ĐẦU VÀO · {{workPackageCode}}",
                "<strong>{{senderName}}</strong> đã gửi {{recordType}} <strong>{{recordReference}}</strong> của nhóm công việc <strong>{{workPackageCode}} · {{workPackageName}}</strong> để anh/chị duyệt.",
                "Mở nhóm công việc để duyệt", WorkPackageFooter)),
        new("input-price-offer.approved", ApprovalEmailKinds.Result, PendingApprovalSources.InputPriceOffer,
            "approvalEmail.inputPriceOffer.approved", WorkPackageTokens, Sample(extra: WorkPackageSample),
            "NICON – Báo giá đầu vào {{recordReference}} đã được duyệt",
            Body("BÁO GIÁ ĐẦU VÀO ĐÃ ĐƯỢC DUYỆT · {{workPackageCode}}",
                "<strong>{{senderName}}</strong> đã duyệt {{recordType}} <strong>{{recordReference}}</strong> của nhóm công việc <strong>{{workPackageCode}} · {{workPackageName}}</strong>.",
                "Mở nhóm công việc", WorkPackageFooter)),
        new("input-price-offer.rejected", ApprovalEmailKinds.Result, PendingApprovalSources.InputPriceOffer,
            "approvalEmail.inputPriceOffer.rejected", [.. WorkPackageTokens, "reason"],
            Sample(reason: "Đơn giá chưa so sánh đủ ba nhà cung cấp", extra: WorkPackageSample),
            "NICON – Báo giá đầu vào {{recordReference}} bị trả lại",
            Body("BÁO GIÁ ĐẦU VÀO BỊ TRẢ LẠI · {{workPackageCode}}",
                "<strong>{{senderName}}</strong> trả lại {{recordType}} <strong>{{recordReference}}</strong> của nhóm công việc <strong>{{workPackageCode}} · {{workPackageName}}</strong>. Lý do: {{reason}}",
                "Mở nhóm công việc để sửa", WorkPackageFooter)),
        new("finance-review.requested", ApprovalEmailKinds.Request, PendingApprovalSources.FinanceReview,
            "approvalEmail.financeReview.requested", WorkPackageTokens, Sample(extra: WorkPackageSample),
            "NICON – Duyệt hồ sơ rà soát tài chính {{recordReference}} của nhóm {{workPackageCode}}",
            Body("YÊU CẦU DUYỆT HỒ SƠ RÀ SOÁT TÀI CHÍNH · {{workPackageCode}}",
                "<strong>{{senderName}}</strong> đã gửi {{recordType}} <strong>{{recordReference}}</strong> của nhóm công việc <strong>{{workPackageCode}} · {{workPackageName}}</strong> để anh/chị duyệt.",
                "Mở nhóm công việc để duyệt", WorkPackageFooter)),
        new("finance-review.approved", ApprovalEmailKinds.Result, PendingApprovalSources.FinanceReview,
            "approvalEmail.financeReview.approved", WorkPackageTokens, Sample(extra: WorkPackageSample),
            "NICON – Hồ sơ rà soát tài chính {{recordReference}} đã được duyệt",
            Body("HỒ SƠ RÀ SOÁT TÀI CHÍNH ĐÃ ĐƯỢC DUYỆT · {{workPackageCode}}",
                "<strong>{{senderName}}</strong> đã duyệt {{recordType}} <strong>{{recordReference}}</strong> của nhóm công việc <strong>{{workPackageCode}} · {{workPackageName}}</strong>.",
                "Mở nhóm công việc", WorkPackageFooter)),
        new("finance-review.rejected", ApprovalEmailKinds.Result, PendingApprovalSources.FinanceReview,
            "approvalEmail.financeReview.rejected", [.. WorkPackageTokens, "reason"],
            Sample(reason: "Đơn giá chưa so sánh đủ ba nhà cung cấp", extra: WorkPackageSample),
            "NICON – Hồ sơ rà soát tài chính {{recordReference}} bị trả lại",
            Body("HỒ SƠ RÀ SOÁT TÀI CHÍNH BỊ TRẢ LẠI · {{workPackageCode}}",
                "<strong>{{senderName}}</strong> trả lại {{recordType}} <strong>{{recordReference}}</strong> của nhóm công việc <strong>{{workPackageCode}} · {{workPackageName}}</strong>. Lý do: {{reason}}",
                "Mở nhóm công việc để sửa", WorkPackageFooter)),
        new("work-package-boq.requested", ApprovalEmailKinds.Request, PendingApprovalSources.WorkPackageBoq,
            "approvalEmail.workPackageBoq.requested", WorkPackageTokens, Sample(extra: WorkPackageSample),
            "NICON – Duyệt BOQ báo giá đầu vào {{recordReference}} của nhóm {{workPackageCode}}",
            Body("YÊU CẦU DUYỆT BOQ BÁO GIÁ ĐẦU VÀO · {{workPackageCode}}",
                "<strong>{{senderName}}</strong> đã gửi {{recordType}} <strong>{{recordReference}}</strong> của nhóm công việc <strong>{{workPackageCode}} · {{workPackageName}}</strong> để anh/chị duyệt.",
                "Mở nhóm công việc để duyệt", WorkPackageFooter)),
        new("work-package-boq.approved", ApprovalEmailKinds.Result, PendingApprovalSources.WorkPackageBoq,
            "approvalEmail.workPackageBoq.approved", WorkPackageTokens, Sample(extra: WorkPackageSample),
            "NICON – BOQ báo giá đầu vào {{recordReference}} đã được duyệt",
            Body("BOQ BÁO GIÁ ĐẦU VÀO ĐÃ ĐƯỢC DUYỆT · {{workPackageCode}}",
                "<strong>{{senderName}}</strong> đã duyệt {{recordType}} <strong>{{recordReference}}</strong> của nhóm công việc <strong>{{workPackageCode}} · {{workPackageName}}</strong>.",
                "Mở nhóm công việc", WorkPackageFooter)),
        new("work-package-boq.rejected", ApprovalEmailKinds.Result, PendingApprovalSources.WorkPackageBoq,
            "approvalEmail.workPackageBoq.rejected", [.. WorkPackageTokens, "reason"],
            Sample(reason: "Đơn giá chưa so sánh đủ ba nhà cung cấp", extra: WorkPackageSample),
            "NICON – BOQ báo giá đầu vào {{recordReference}} bị trả lại",
            Body("BOQ BÁO GIÁ ĐẦU VÀO BỊ TRẢ LẠI · {{workPackageCode}}",
                "<strong>{{senderName}}</strong> trả lại {{recordType}} <strong>{{recordReference}}</strong> của nhóm công việc <strong>{{workPackageCode}} · {{workPackageName}}</strong>. Lý do: {{reason}}",
                "Mở nhóm công việc để sửa", WorkPackageFooter)),
        new(QuantityPlanNotifier.Requested, ApprovalEmailKinds.Request, PendingApprovalSources.QuantityPlan,
            "approvalEmail.quantityPlan.requested", QuantityPlanTokens, Sample(extra: QuantityPlanSample),
            "NICON · Duyệt kế hoạch khối lượng {{projectCode}} v{{version}}",
            Body("KẾ HOẠCH KHỐI LƯỢNG",
                "<strong>{{senderName}}</strong> đề nghị anh/chị duyệt kế hoạch khối lượng v{{version}} của dự án {{projectCode}} · {{projectName}}.",
                "Mở kế hoạch để duyệt", QuantityPlanFooter)),
        new(QuantityPlanNotifier.Approved, ApprovalEmailKinds.Result, PendingApprovalSources.QuantityPlan,
            "approvalEmail.quantityPlan.approved", QuantityPlanTokens, Sample(extra: QuantityPlanSample),
            "NICON · Đã duyệt kế hoạch khối lượng {{projectCode}} v{{version}}",
            Body("ĐÃ DUYỆT KẾ HOẠCH KHỐI LƯỢNG",
                "<strong>{{senderName}}</strong> đã duyệt kế hoạch khối lượng v{{version}} của dự án {{projectCode}} · {{projectName}}.",
                "Xem kế hoạch đã công bố", QuantityPlanFooter)),
        new(QuantityPlanNotifier.Rejected, ApprovalEmailKinds.Result, PendingApprovalSources.QuantityPlan,
            "approvalEmail.quantityPlan.rejected", [.. QuantityPlanTokens, "reason"],
            Sample(reason: "Cần bổ sung khối lượng móng", extra: QuantityPlanSample),
            "NICON · Trả lại kế hoạch khối lượng {{projectCode}} v{{version}}",
            Body("TRẢ LẠI KẾ HOẠCH KHỐI LƯỢNG",
                "<strong>{{senderName}}</strong> trả lại kế hoạch khối lượng v{{version}} của dự án {{projectCode}} · {{projectName}}. Lý do: {{reason}}",
                "Mở kế hoạch để sửa", QuantityPlanFooter)),
        new(QuantityPlanNotifier.Withdrawn, ApprovalEmailKinds.Result, PendingApprovalSources.QuantityPlan,
            "approvalEmail.quantityPlan.withdrawn", QuantityPlanTokens, Sample(extra: QuantityPlanSample),
            "NICON · Đã rút kế hoạch khối lượng {{projectCode}} v{{version}}",
            Body("ĐÃ RÚT KẾ HOẠCH KHỐI LƯỢNG",
                "<strong>{{senderName}}</strong> đã rút kế hoạch khối lượng v{{version}} của dự án {{projectCode}} · {{projectName}}. Anh/chị không cần duyệt bản này nữa.",
                "Mở kế hoạch", QuantityPlanFooter)),
        new(ConstructionPreparationChangeNotifier.Requested, ApprovalEmailKinds.Request,
            PendingApprovalSources.CmPreparationChange, "approvalEmail.cmPreparation.requested",
            PreparationTokens, Sample(extra: PreparationSample),
            "NICON · Đề nghị đổi hồ sơ chuẩn bị {{projectCode}} v{{version}}",
            PreparationBody("ĐỀ NGHỊ ĐỔI HỒ SƠ CHUẨN BỊ", "đề nghị anh/chị duyệt thay đổi")),
        new(ConstructionPreparationChangeNotifier.Approved, ApprovalEmailKinds.Result,
            PendingApprovalSources.CmPreparationChange, "approvalEmail.cmPreparation.approved",
            PreparationTokens, Sample(extra: PreparationSample),
            "NICON · Đã duyệt hồ sơ chuẩn bị {{projectCode}} v{{version}}",
            PreparationBody("ĐÃ DUYỆT", "đã duyệt thay đổi")),
        new(ConstructionPreparationChangeNotifier.Rejected, ApprovalEmailKinds.Result,
            PendingApprovalSources.CmPreparationChange, "approvalEmail.cmPreparation.rejected",
            [.. PreparationTokens, "reason"], Sample(reason: "Thiếu bản vẽ mới", extra: PreparationSample),
            "NICON · Từ chối đổi hồ sơ chuẩn bị {{projectCode}} v{{version}}",
            PreparationBody("TỪ CHỐI", "từ chối thay đổi", "<br />Lý do từ chối: {{reason}}")),
        new(ConstructionPreparationChangeNotifier.Withdrawn, ApprovalEmailKinds.Result,
            PendingApprovalSources.CmPreparationChange, "approvalEmail.cmPreparation.withdrawn",
            PreparationTokens, Sample(extra: PreparationSample),
            "NICON · Đã rút đề nghị đổi hồ sơ chuẩn bị {{projectCode}} v{{version}}",
            PreparationBody("ĐÃ RÚT ĐỀ NGHỊ", "đã rút đề nghị thay đổi")),
        new("cm-schedule.approval-requested", ApprovalEmailKinds.Request, PendingApprovalSources.CmSchedule,
            "approvalEmail.cmSchedule.requested", ScheduleTokens, Sample(extra: ScheduleSample),
            "NICON · {{eventName}} · {{projectCode}} · CM v{{version}}",
            ScheduleBody("KẾ HOẠCH CM · {{eventName}}",
                "<strong>{{senderName}}</strong> đã gửi kế hoạch CM của dự án dưới đây để anh/chị xem xét và duyệt.",
                "Mở kế hoạch CM để duyệt", CmScheduleFooter)),
        new("cm-schedule.approved", ApprovalEmailKinds.Result, PendingApprovalSources.CmSchedule,
            "approvalEmail.cmSchedule.approved", ScheduleTokens, Sample(extra: ScheduleSample),
            "NICON – Kế hoạch CM {{projectCode}} v{{version}} đã được duyệt",
            ScheduleBody("KẾ HOẠCH CM ĐÃ ĐƯỢC DUYỆT · {{projectCode}}",
                "<strong>{{senderName}}</strong> đã duyệt kế hoạch CM của dự án dưới đây.",
                "Mở kế hoạch CM", CmScheduleFooter)),
        new("cm-schedule.rejected", ApprovalEmailKinds.Result, PendingApprovalSources.CmSchedule,
            "approvalEmail.cmSchedule.rejected", [.. ScheduleTokens, "reason"],
            Sample(reason: "Thời gian lắp dựng kết cấu thép chưa khớp mốc bàn giao", extra: ScheduleSample),
            "NICON – Kế hoạch CM {{projectCode}} v{{version}} bị trả lại",
            ScheduleBody("KẾ HOẠCH CM BỊ TRẢ LẠI · {{projectCode}}",
                "<strong>{{senderName}}</strong> trả lại kế hoạch CM của dự án dưới đây. Lý do: {{reason}}",
                "Mở kế hoạch CM để sửa", CmScheduleFooter)),
        new("cm-schedule.withdrawn", ApprovalEmailKinds.Result, PendingApprovalSources.CmSchedule,
            "approvalEmail.cmSchedule.withdrawn", ScheduleTokens, Sample(extra: ScheduleSample),
            "NICON – Kế hoạch CM {{projectCode}} v{{version}} đã được rút",
            ScheduleBody("KẾ HOẠCH CM ĐÃ ĐƯỢC RÚT · {{projectCode}}",
                "<strong>{{senderName}}</strong> đã rút kế hoạch CM của dự án dưới đây. Anh/chị không cần duyệt kế hoạch này nữa.",
                "Mở kế hoạch CM", CmScheduleFooter)),
        new("project-schedule.approval-requested", ApprovalEmailKinds.Request, PendingApprovalSources.ProjectSchedule,
            "approvalEmail.projectSchedule.requested", ScheduleTokens, Sample(extra: ScheduleSample),
            "NICON · {{eventName}} · {{projectCode}} · v{{version}}",
            ScheduleBody("TIẾN ĐỘ TỔNG THỂ · {{eventName}}",
                "<strong>{{senderName}}</strong> đã gửi tiến độ tổng thể của dự án dưới đây để anh/chị duyệt.",
                "Mở tiến độ để duyệt", ProjectScheduleFooter)),
        new("project-schedule.rejected", ApprovalEmailKinds.Result, PendingApprovalSources.ProjectSchedule,
            "approvalEmail.projectSchedule.rejected", [.. ScheduleTokens, "reason"],
            Sample(reason: "Mốc hoàn thành kết cấu chưa theo yêu cầu mới của chủ đầu tư", extra: ScheduleSample),
            "NICON – Tiến độ {{projectCode}} v{{version}} bị trả lại",
            ScheduleBody("TIẾN ĐỘ TỔNG THỂ BỊ TRẢ LẠI · {{projectCode}}",
                "<strong>{{senderName}}</strong> trả lại tiến độ tổng thể của dự án dưới đây. Lý do: {{reason}}",
                "Mở tiến độ để sửa", ProjectScheduleFooter)),
        new("project-schedule.reassigned", ApprovalEmailKinds.Result, PendingApprovalSources.ProjectSchedule,
            "approvalEmail.projectSchedule.reassigned", ScheduleTokens, Sample(extra: ScheduleSample),
            "NICON – Tiến độ {{projectCode}} v{{version}} đã chuyển người duyệt khác",
            ScheduleBody("TIẾN ĐỘ ĐÃ CHUYỂN NGƯỜI DUYỆT KHÁC · {{projectCode}}",
                "<strong>{{senderName}}</strong> đã gửi tiến độ tổng thể của dự án dưới đây cho người duyệt khác. Anh/chị không cần duyệt bản này nữa.",
                "Mở tiến độ", ProjectScheduleFooter)),
        new("project-schedule.published", ApprovalEmailKinds.Result, PendingApprovalSources.ProjectSchedule,
            "approvalEmail.projectSchedule.published", ScheduleTokens,
            Sample(extra: new(ScheduleSample) { ["eventName"] = "Tiến độ tổng thể đã cập nhật" }),
            "NICON · {{eventName}} · {{projectCode}} · v{{version}}",
            ScheduleBody("TIẾN ĐỘ TỔNG THỂ · {{eventName}}",
                "Tiến độ tổng thể của dự án dưới đây đã được <strong>{{senderName}}</strong> phát hành. Các hạng mục liên quan đến anh/chị được liệt kê bên dưới.",
                "Mở tiến độ", ProjectScheduleFooter)),
        new("project-closure.approval-requested", ApprovalEmailKinds.Request, PendingApprovalSources.ProjectClosure,
            "approvalEmail.projectClosure.requested", ClosureTokens, Sample(extra: ClosureSample),
            "NICON – Đề nghị duyệt {{gateName}} · {{projectCode}}",
            Body("ĐỀ NGHỊ DUYỆT CỔNG DỰ ÁN · {{projectCode}}",
                "<strong>{{senderName}}</strong> đề nghị anh/chị duyệt <strong>{{gateName}}</strong> của dự án <strong>{{projectCode}} · {{projectName}}</strong>. {{detail}}",
                "Mở dự án để duyệt", ProjectClosureFooter)),
        new("project-closure.approved", ApprovalEmailKinds.Result, PendingApprovalSources.ProjectClosure,
            "approvalEmail.projectClosure.approved", ClosureTokens, Sample(extra: ClosureSample),
            "NICON – {{gateName}} của {{projectCode}} đã được duyệt",
            Body("CỔNG DỰ ÁN ĐÃ ĐƯỢC DUYỆT · {{projectCode}}",
                "<strong>{{senderName}}</strong> đã duyệt <strong>{{gateName}}</strong> của dự án <strong>{{projectCode}} · {{projectName}}</strong>. {{detail}}",
                "Mở dự án", ProjectClosureFooter)),
        new("project-closure.returned", ApprovalEmailKinds.Result, PendingApprovalSources.ProjectClosure,
            "approvalEmail.projectClosure.returned", [.. ClosureTokens, "reason"],
            Sample(reason: "Còn một biên bản bàn giao chưa ký", extra: ClosureSample),
            "NICON – {{gateName}} của {{projectCode}} bị trả lại",
            Body("CỔNG DỰ ÁN BỊ TRẢ LẠI · {{projectCode}}",
                "<strong>{{senderName}}</strong> trả lại <strong>{{gateName}}</strong> của dự án <strong>{{projectCode}} · {{projectName}}</strong>. Lý do: {{reason}}",
                "Mở dự án để sửa", ProjectClosureFooter)),
        new("payment-batch.approval-requested", ApprovalEmailKinds.Request, PendingApprovalSources.PaymentBatch,
            "approvalEmail.paymentBatch.requested", PaymentBatchTokens, Sample(extra: PaymentBatchSample),
            "NICON – Đề nghị duyệt đợt chi {{batchCode}}",
            Body("ĐỀ NGHỊ DUYỆT ĐỢT CHI · {{batchCode}}",
                "<strong>{{senderName}}</strong> đề nghị anh/chị duyệt từng khoản của đợt chi <strong>{{batchCode}}</strong>, chi từ ngày {{payDate}}. {{detail}}",
                "Mở đợt chi để duyệt", PaymentBatchFooter)),
        new("payment-batch.decided", ApprovalEmailKinds.Result, PendingApprovalSources.PaymentBatch,
            "approvalEmail.paymentBatch.decided", PaymentBatchTokens,
            Sample(extra: new(PaymentBatchSample) { ["detail"] = "Đã duyệt 4 khoản, trả lại 1 khoản." }),
            "NICON – Đợt chi {{batchCode}} đã được duyệt xong",
            Body("ĐỢT CHI ĐÃ DUYỆT XONG · {{batchCode}}",
                "<strong>{{senderName}}</strong> đã quyết định mọi khoản của đợt chi <strong>{{batchCode}}</strong>, chi từ ngày {{payDate}}. {{detail}}",
                "Mở đợt chi", PaymentBatchFooter)),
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
    /// <summary>The schedule change summary lists every WBS line, so it gets a larger cap than other values.</summary>
    public const int MaxSummaryLength = 4000;
    private const string SummaryKey = "changeSummary";
    private static readonly Regex TokenPattern = new(@"\{\{(\w+)\}\}", RegexOptions.Compiled);

    /// <summary>Checks one template text against its catalog entry; throws with a message that names the rule.</summary>
    public static string Validate(ApprovalEmailDefinition definition, string value, bool body)
    {
        var text = (value ?? "").Trim();
        var names = TokenPattern.Matches(text).Select(m => m.Groups[1].Value).ToList();
        var rest = TokenPattern.Replace(text, "");
        var message = body
            ? "Nội dung cần 1–8,000 ký tự HTML an toàn, có liên kết <a href=\"{{link}}\"> và chỉ dùng biến: " + string.Join(", ", definition.Tokens) + "."
            : "Tiêu đề cần 1–200 ký tự trên một dòng, không dùng biến reason và chỉ dùng biến: " + string.Join(", ", definition.Tokens.Where(t => t != "reason")) + ".";
        if (text.Length < 1 || text.Length > (body ? 8000 : 200) ||
            !body && (text.Contains('\r') || text.Contains('\n') || names.Contains("reason", StringComparer.OrdinalIgnoreCase)) ||
            names.Any(n => !definition.Tokens.Contains(n, StringComparer.OrdinalIgnoreCase)) ||
            rest.Contains("{{") || rest.Contains("}}") ||
            body && (!text.Contains(LinkOpenTag, StringComparison.OrdinalIgnoreCase) || !IsSafeHtml(text)))
            throw new ArgumentException(message);
        return text;
    }

    private const string LinkOpenTag = "<a href=\"" + ApprovalEmailCatalog.Link + "\">";

    // Added at render time: a stored template may only hold the bare link.
    private const string ButtonOpenTag = "<a href=\"" + ApprovalEmailCatalog.Link +
        "\" style=\"display:inline-block;padding:12px 24px;background:#d91e36;color:#ffffff;font-weight:700;text-decoration:none\">";

    // The only link allowed is the one the server fills, so it is read as a plain span by the safe-HTML check.
    private static bool IsSafeHtml(string body) => EmailTemplateFormatter.IsSafeQuoteHtml(
        body.Replace(LinkOpenTag, "<span>", StringComparison.OrdinalIgnoreCase)
            .Replace("</a>", "</span>", StringComparison.OrdinalIgnoreCase));

    /// <summary>Fills the variables. Body values are HTML encoded; subject values are plain text with line breaks removed. Each value is cut to <see cref="MaxValueLength"/>, the change summary to <see cref="MaxSummaryLength"/>.</summary>
    public static ApprovalEmailText Render(ApprovalEmailText template, IReadOnlyDictionary<string, string> values)
    {
        static string Cut(string key, string v)
        {
            var max = key.Equals(SummaryKey, StringComparison.OrdinalIgnoreCase) ? MaxSummaryLength : MaxValueLength;
            return v.Length > max ? v[..max] : v;
        }
        var subjectValues = values.ToDictionary(p => p.Key,
            p => Cut(p.Key, p.Value).Replace("\r", " ").Replace("\n", " "), StringComparer.OrdinalIgnoreCase);
        var bodyValues = values.ToDictionary(p => p.Key,
            p => p.Key.Equals("link", StringComparison.OrdinalIgnoreCase) ? WebUtility.HtmlEncode(p.Value) : WebUtility.HtmlEncode(Cut(p.Key, p.Value)),
            StringComparer.OrdinalIgnoreCase);
        var subject = EmailTemplateFormatter.ReplaceTokens(template.Subject, subjectValues);
        // Apply moves a stored copy of an earlier layout into the current one.
        var body = EmailTemplateBaseline.Apply(template.Body, template.Subject, "NICON")
            .Replace(LinkOpenTag, ButtonOpenTag, StringComparison.OrdinalIgnoreCase);
        return new(subject.Length > 200 ? subject[..200] : subject,
            EmailTemplateFormatter.ReplaceTokens(body, bodyValues));
    }
}
