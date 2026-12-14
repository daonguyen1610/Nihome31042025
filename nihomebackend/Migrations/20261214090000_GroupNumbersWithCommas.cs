using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

// Seeds only insert missing keys, so stored texts need the new number format here.
[DbContext(typeof(AppDbContext))]
[Migration("20261214090000_GroupNumbersWithCommas")]
public partial class GroupNumbersWithCommas : Migration
{
    private sealed record Rename(string Key, string Language, string PreviousValue, string Value);
    private static readonly Rename[] Renames =
    [
        new("a11yUi.highlightValueHint", "vi", "Giá trị (ví dụ: 250.000 m²)", "Giá trị (ví dụ: 250,000 m²)"),
        new("boqConfigured.error.number", "en", "Use nonnegative numbers up to 999999999999 with the configured decimal places. Excel cells must be numeric, not text.", "Use nonnegative numbers up to 999,999,999,999 with the configured decimal places. Excel cells must be numeric, not text."),
        new("boqConfigured.error.number", "ja", "非負・999999999999以下・設定小数桁以内で入力してください。Excelでは文字列ではなく数値セルを使用してください。", "非負・999,999,999,999以下・設定小数桁以内で入力してください。Excelでは文字列ではなく数値セルを使用してください。"),
        new("boqConfigured.error.number", "vi", "Số phải không âm, tối đa 999999999999 và đúng số lẻ cấu hình. Trong Excel phải nhập ô dạng số, không phải text.", "Số phải không âm, tối đa 999,999,999,999 và đúng số lẻ cấu hình. Trong Excel phải nhập ô dạng số, không phải text."),
        new("boqConfigured.error.number", "zh", "数值须非负、不超过999999999999并符合小数位设置。Excel须使用数值单元格而非文本。", "数值须非负、不超过999,999,999,999并符合小数位设置。Excel须使用数值单元格而非文本。"),
        new("boqConfigured.error.rowLimit", "vi", "Tối đa 10.000 dòng cho một phiên bản.", "Tối đa 10,000 dòng cho một phiên bản."),
        new("boqWorkbook.error.manualTotal", "vi", "Tổng giá trị BOQ phải là số lớn hơn 0, ví dụ 1.250.000.000. Bỏ trống nếu chưa có.", "Tổng giá trị BOQ phải là số lớn hơn 0, ví dụ 1,250,000,000. Bỏ trống nếu chưa có."),
        new("boqWorkbook.manualTotalHint", "vi", "Nhập tổng giá trị trong file, ví dụ 1.250.000.000. Có thể bỏ trống và nhập sau bằng một lần upload mới.", "Nhập tổng giá trị trong file, ví dụ 1,250,000,000. Có thể bỏ trống và nhập sau bằng một lần upload mới."),
        new("cli.testi.q3", "vi", "Tổ hợp 250.000m² là một thử thách lớn, nhưng NICON đã chứng minh được năng lực quản lý dự án quy mô siêu lớn. Khuyến nghị mạnh mẽ.", "Tổ hợp 250,000m² là một thử thách lớn, nhưng NICON đã chứng minh được năng lực quản lý dự án quy mô siêu lớn. Khuyến nghị mạnh mẽ."),
        new("cmSchedule.error.emailTemplateInvalid", "vi", "Mẫu email phải có tiêu đề một dòng tối đa 200 ký tự và nội dung HTML an toàn tối đa 8.000 ký tự, đủ bảy biến được liệt kê.", "Mẫu email phải có tiêu đề một dòng tối đa 200 ký tự và nội dung HTML an toàn tối đa 8,000 ký tự, đủ bảy biến được liệt kê."),
        new("cmSchedule.error.periodTooWide", "vi", "Khoảng ngày vượt giới hạn kỹ thuật 3.660 điểm. Chọn kỳ tháng hoặc năm.", "Khoảng ngày vượt giới hạn kỹ thuật 3,660 điểm. Chọn kỳ tháng hoặc năm."),
        new("cmSchedule.error.reasonRequired", "vi", "Nhập lý do từ 3 đến 2.000 ký tự, ví dụ: Điều chỉnh mốc bàn giao kết cấu.", "Nhập lý do từ 3 đến 2,000 ký tự, ví dụ: Điều chỉnh mốc bàn giao kết cấu."),
        new("cmSchedule.error.taskSetInvalid", "vi", "Danh sách công việc đã thay đổi, bị trùng hoặc vượt giới hạn 2.000 công việc mỗi bản. Tải lại dữ liệu trước khi lập kế hoạch.", "Danh sách công việc đã thay đổi, bị trùng hoặc vượt giới hạn 2,000 công việc mỗi bản. Tải lại dữ liệu trước khi lập kế hoạch."),
        new("cmSchedule.error.thresholdInvalid", "vi", "Ngưỡng chậm phải từ 0 đến 100, tối đa 4 chữ số thập phân. Ví dụ: 5 hoặc 5,5.", "Ngưỡng chậm phải từ 0 đến 100, tối đa 4 chữ số thập phân. Ví dụ: 5 hoặc 5.5."),
        new("cmSchedule.error.weightBasisInvalid", "vi", "Nhập căn cứ phân bổ tỷ trọng từ 3 đến 1.000 ký tự.", "Nhập căn cứ phân bổ tỷ trọng từ 3 đến 1,000 ký tự."),
        new("cmSchedule.error.weightInvalid", "vi", "Trọng số phải lớn hơn 0 và không quá 1.000.000.000. Ví dụ: 10 ngày hoặc 25 điểm.", "Trọng số phải lớn hơn 0 và không quá 1,000,000,000. Ví dụ: 10 ngày hoặc 25 điểm."),
        new("cmSchedule.explanation", "vi", "Nguyên nhân chậm (3–2.000 ký tự)", "Nguyên nhân chậm (3–2,000 ký tự)"),
        new("cmSchedule.plan", "vi", "Phương án phục hồi (3–4.000 ký tự)", "Phương án phục hồi (3–4,000 ký tự)"),
        new("cmSchedule.reason", "vi", "Lý do / ghi chú (3–2.000 ký tự)", "Lý do / ghi chú (3–2,000 ký tự)"),
        new("construction.handoff.draftValidation", "vi", "Chọn nhà cung cấp và loại hợp đồng; nhập giá trị hợp lệ không âm, ví dụ 100.000.", "Chọn nhà cung cấp và loại hợp đồng; nhập giá trị hợp lệ không âm, ví dụ 100,000."),
        new("continuation.reason", "vi", "Lý do / Mục tiêu hợp tác (1–2.000 ký tự)", "Lý do / Mục tiêu hợp tác (1–2,000 ký tự)"),
        new("continuation.validation", "vi", "Chọn mục đích và nhập lý do từ 1 đến 2.000 ký tự; tải lại nếu hợp đồng nguồn đã thay đổi.", "Chọn mục đích và nhập lý do từ 1 đến 2,000 ký tự; tải lại nếu hợp đồng nguồn đã thay đổi."),
        new("contractReminder.body", "vi", "Nội dung HTML (1–8.000 ký tự)", "Nội dung HTML (1–8,000 ký tự)"),
        new("contracts.care.contentRule", "vi", "Nội dung cần từ 1 đến 4.000 ký tự sau khi bỏ khoảng trắng đầu/cuối. Ví dụ: Đã gọi Chủ đầu tư để xác nhận lịch họp tiến độ.", "Nội dung cần từ 1 đến 4,000 ký tự sau khi bỏ khoảng trắng đầu/cuối. Ví dụ: Đã gọi Chủ đầu tư để xác nhận lịch họp tiến độ."),
        new("contracts.close.Settled.valueHint", "en", "As in the minutes, e.g. 1.520.000.000. Defaults to the current value incl. approved VOs.", "As in the minutes, e.g. 1,520,000,000. Defaults to the current value incl. approved VOs."),
        new("contracts.close.Settled.valueHint", "ja", "議事録どおり。例: 1.520.000.000。既定値は承認済み変更を含む現在の金額です。", "議事録どおり。例: 1,520,000,000。既定値は承認済み変更を含む現在の金額です。"),
        new("contracts.close.Settled.valueHint", "vi", "Theo biên bản quyết toán, ví dụ 1.520.000.000. Mặc định là giá trị hiện hành (gồm VO đã duyệt).", "Theo biên bản quyết toán, ví dụ 1,520,000,000. Mặc định là giá trị hiện hành (gồm VO đã duyệt)."),
        new("contracts.close.Settled.valueHint", "zh", "按结算记录填写，例如 1.520.000.000。默认为当前金额（含已批准的变更）。", "按结算记录填写，例如 1,520,000,000。默认为当前金额（含已批准的变更）。"),
        new("designProjects.team.validation.noteLength", "vi", "Ghi chú không được vượt quá 2.000 ký tự.", "Ghi chú không được vượt quá 2,000 ký tự."),
        new("home.act.bma.desc", "vi", "NICON tự hào chính thức khởi công dự án nhà máy 15.000 m² tại Tây Ninh.", "NICON tự hào chính thức khởi công dự án nhà máy 15,000 m² tại Tây Ninh."),
        new("kpi.error.capInvalid", "ja", "上限点は 100〜1000 です（例: 120）。", "上限点は 100〜1,000 です（例: 120）。"),
        new("kpi.error.capInvalid", "zh", "最高分须在 100 到 1000 之间，例如 120。", "最高分须在 100 到 1,000 之间，例如 120。"),
        new("materialRates.validation.description", "vi", "Mô tả danh mục không được vượt quá 1000 ký tự.", "Mô tả danh mục không được vượt quá 1,000 ký tự."),
        new("materialRates.validation.description", "zh", "目录说明不能超过 1000 个字符。", "目录说明不能超过 1,000 个字符。"),
        new("materialRates.validation.note", "vi", "Ghi chú không được vượt quá 1000 ký tự.", "Ghi chú không được vượt quá 1,000 ký tự."),
        new("materialRates.validation.note", "zh", "备注不能超过 1000 个字符。", "备注不能超过 1,000 个字符。"),
        new("operationalProjects.validation.note", "vi", "Ghi chú không được vượt quá 4.000 ký tự.", "Ghi chú không được vượt quá 4,000 ký tự."),
        new("opportunities.designProject.noteRule", "vi", "Ghi chú hồ sơ thiết kế tối đa 4.000 ký tự.", "Ghi chú hồ sơ thiết kế tối đa 4,000 ký tự."),
        new("procurement.alerts.acknowledge.validation", "vi", "Ghi chú xử lý phải từ 3 đến 2.000 ký tự.", "Ghi chú xử lý phải từ 3 đến 2,000 ký tự."),
        new("procurement.limit.invalid", "en", "Limit A must be a non-negative whole VND amount. Example: 100000000.", "Limit A must be a non-negative whole VND amount. Example: 100,000,000."),
        new("procurement.limit.invalid", "ja", "限度額Aは0以上の整数のVND金額で入力してください。例：100000000。", "限度額Aは0以上の整数のVND金額で入力してください。例：100,000,000。"),
        new("procurement.limit.invalid", "vi", "Hạn mức A phải là số tiền VND không âm, không có phần lẻ. Ví dụ: 100000000.", "Hạn mức A phải là số tiền VND không âm, không có phần lẻ. Ví dụ: 100,000,000."),
        new("procurement.limit.invalid", "zh", "限额A必须是非负的整数越南盾金额。例如：100000000。", "限额A必须是非负的整数越南盾金额。例如：100,000,000。"),
        new("quotes.error.boqManualSubtotalRequired", "vi", "BOQ dự án R{revision} là Mẫu BOQ khác: chỉ có file, không có dòng hạng mục. Nhập tổng giá trị báo giá (trước chiết khấu và VAT) theo file BOQ, ví dụ 1.250.000.000.", "BOQ dự án R{revision} là Mẫu BOQ khác: chỉ có file, không có dòng hạng mục. Nhập tổng giá trị báo giá (trước chiết khấu và VAT) theo file BOQ, ví dụ 1,250,000,000."),
        new("quotes.projectBoq.manualSubtotalHint", "vi", "BOQ này là Mẫu BOQ khác: hệ thống chỉ lưu file, không có dòng hạng mục. Mở file BOQ, nhập tổng giá trị báo giá, ví dụ 1.250.000.000. Chiết khấu và VAT tính trên số này.", "BOQ này là Mẫu BOQ khác: hệ thống chỉ lưu file, không có dòng hạng mục. Mở file BOQ, nhập tổng giá trị báo giá, ví dụ 1,250,000,000. Chiết khấu và VAT tính trên số này."),
        new("quotes.validation.boqPrecision", "en", "BOQ quantity allows up to 4 decimal places and unit price up to 2, for example 1.2345 and 1500000.25.", "BOQ quantity allows up to 4 decimal places and unit price up to 2, for example 1.2345 and 1,500,000.25."),
        new("quotes.validation.boqPrecision", "ja", "BOQ数量は小数点以下4桁、単価は2桁までです。例：1.2345、1500000.25。", "BOQ数量は小数点以下4桁、単価は2桁までです。例：1.2345、1,500,000.25。"),
        new("quotes.validation.boqPrecision", "vi", "Khối lượng BOQ tối đa 4 số lẻ và đơn giá tối đa 2 số lẻ, ví dụ: 1,2345 và 1.500.000,25.", "Khối lượng BOQ tối đa 4 số lẻ và đơn giá tối đa 2 số lẻ, ví dụ: 1.2345 và 1,500,000.25."),
        new("quotes.validation.boqPrecision", "zh", "BOQ 数量最多保留 4 位小数，单价最多保留 2 位小数，例如 1.2345 和 1500000.25。", "BOQ 数量最多保留 4 位小数，单价最多保留 2 位小数，例如 1.2345 和 1,500,000.25。"),
        new("rollingPlans.error.lineInvalid", "en", "A plan line is not valid. Check the task, the expected % from 0 to 100 and keep notes within 1000 characters.", "A plan line is not valid. Check the task, the expected % from 0 to 100 and keep notes within 1,000 characters."),
        new("rollingPlans.error.lineInvalid", "ja", "無効な計画行があります。作業、0〜100の予定％、1000文字以内のメモを確認してください。", "無効な計画行があります。作業、0〜100の予定％、1,000文字以内のメモを確認してください。"),
        new("rollingPlans.error.lineInvalid", "vi", "Có dòng kế hoạch chưa hợp lệ. Kiểm tra công việc, % dự kiến từ 0 đến 100 và độ dài ghi chú tối đa 1000 ký tự.", "Có dòng kế hoạch chưa hợp lệ. Kiểm tra công việc, % dự kiến từ 0 đến 100 và độ dài ghi chú tối đa 1,000 ký tự."),
        new("rollingPlans.error.lineInvalid", "zh", "有计划行无效。请检查任务、0 到 100 的预计百分比，备注不超过 1000 个字符。", "有计划行无效。请检查任务、0 到 100 的预计百分比，备注不超过 1,000 个字符。"),
        new("settings.display.exchangeRateHint", "vi", "Dùng để quy đổi số tiền đã ghi nhận sang tiền tệ đang chọn và làm tròn đến đơn vị. Ví dụ: 2.500.000 ₫ = 100 $ khi 1 USD = 25.000 ₫.", "Dùng để quy đổi số tiền đã ghi nhận sang tiền tệ đang chọn và làm tròn đến đơn vị. Ví dụ: 2,500,000 ₫ = 100 $ khi 1 USD = 25,000 ₫."),
        new("tenders.estimate.notePlaceholder", "vi", "Ghi chú quyết định (tối đa 2.000 ký tự)", "Ghi chú quyết định (tối đa 2,000 ký tự)"),
        new("workPackages.validation.description", "vi", "Mô tả: nhập tối đa 4.000 ký tự.", "Mô tả: nhập tối đa 4,000 ký tự."),
        new("workPackages.validation.editPackage", "vi", "Tên nhóm việc phải có 2–300 ký tự, mô tả tối đa 4.000 ký tự và ngày kết thúc không được trước ngày bắt đầu. Kế hoạch đấu thầu cần đủ hai ngày.", "Tên nhóm việc phải có 2–300 ký tự, mô tả tối đa 4,000 ký tự và ngày kết thúc không được trước ngày bắt đầu. Kế hoạch đấu thầu cần đủ hai ngày."),
        new("kpi.error.capInvalid", "vi", "Điểm trần phải từ 100 đến 1000, ví dụ 120.", "Điểm trần phải từ 100 đến 1,000, ví dụ 120."),
        new("kpi.error.capInvalid", "en", "The score cap must be 100 to 1000, for example 120.", "The score cap must be 100 to 1,000, for example 120."),
        new("materialRates.investmentLine.validation.rateRequired", "vi", "Vui lòng nhập đơn giá, ví dụ: 15000.25.", "Vui lòng nhập đơn giá, ví dụ: 15,000.25."),
        new("materialRates.investmentLine.validation.rateRequired", "en", "Unit rate is required, for example: 15000.25.", "Unit rate is required, for example: 15,000.25."),
        new("materialRates.investmentLine.validation.rateRequired", "zh", "请输入单价，例如：15000.25。", "请输入单价，例如：15,000.25。"),
        new("materialRates.investmentLine.validation.rateRequired", "ja", "単価を入力してください。例: 15000.25。", "単価を入力してください。例: 15,000.25。"),
        new("materialRates.investmentLine.validation.rateNonNegative", "vi", "Đơn giá không được nhỏ hơn 0, ví dụ: 15000.25.", "Đơn giá không được nhỏ hơn 0, ví dụ: 15,000.25."),
        new("materialRates.investmentLine.validation.rateNonNegative", "en", "Unit rate cannot be negative, for example: 15000.25.", "Unit rate cannot be negative, for example: 15,000.25."),
        new("materialRates.investmentLine.validation.rateNonNegative", "zh", "单价不得为负数，例如：15000.25。", "单价不得为负数，例如：15,000.25。"),
        new("materialRates.investmentLine.validation.rateNonNegative", "ja", "単価は0以上で入力してください。例: 15000.25。", "単価は0以上で入力してください。例: 15,000.25。"),
        new("materialRates.line.validation.priceNonNegative", "vi", "Đơn giá không được nhỏ hơn 0, ví dụ: 1500000.25.", "Đơn giá không được nhỏ hơn 0, ví dụ: 1,500,000.25."),
        new("materialRates.line.validation.priceNonNegative", "en", "Unit price cannot be negative, for example: 1500000.25.", "Unit price cannot be negative, for example: 1,500,000.25."),
        new("materialRates.line.validation.priceNonNegative", "zh", "单价不得为负数，例如：1500000.25。", "单价不得为负数，例如：1,500,000.25。"),
        new("materialRates.line.validation.priceNonNegative", "ja", "単価は0以上で入力してください。例: 1500000.25。", "単価は0以上で入力してください。例: 1,500,000.25。"),
        new("materialRates.line.validation.priceScale", "vi", "Đơn giá chỉ được có tối đa 2 chữ số thập phân, ví dụ: 1500000.25.", "Đơn giá chỉ được có tối đa 2 chữ số thập phân, ví dụ: 1,500,000.25."),
        new("materialRates.line.validation.priceScale", "en", "Unit price may have up to 2 decimal places, for example: 1500000.25.", "Unit price may have up to 2 decimal places, for example: 1,500,000.25."),
        new("materialRates.line.validation.priceScale", "zh", "单价最多可有 2 位小数，例如：1500000.25。", "单价最多可有 2 位小数，例如：1,500,000.25。"),
        new("materialRates.line.validation.priceScale", "ja", "単価は小数第2位まで入力できます。例: 1500000.25。", "単価は小数第2位まで入力できます。例: 1,500,000.25。"),
        new("rfq.validation.price", "en", "Unit price must be non-negative and use at most 4 decimal places, e.g. 125000.5000 VND.", "Unit price must be non-negative and use at most 4 decimal places, e.g. 125,000.5000 VND."),
        new("rfq.validation.price", "vi", "Đơn giá không âm, tối đa 4 chữ số thập phân, ví dụ 125000.5000 VND.", "Đơn giá không âm, tối đa 4 chữ số thập phân, ví dụ 125,000.5000 VND."),
        new("rfq.validation.price", "ja", "単価は0以上、小数4桁以内にしてください（例：125000.5000 VND）。", "単価は0以上、小数4桁以内にしてください（例：125,000.5000 VND）。"),
        new("materialRates.investmentLine.rateHint", "vi", "Không âm, tối đa 4 số lẻ; không dùng dấu phân cách hàng nghìn.", "Không âm, tối đa 4 số lẻ. Dấu phẩy hàng nghìn tự thêm; dùng dấu chấm cho phần thập phân."),
        new("materialRates.investmentLine.rateHint", "en", "Non-negative, up to 4 decimal places; do not use thousands separators.", "Non-negative, up to 4 decimal places. Thousands commas are added for you; use a period for decimals."),
        new("materialRates.investmentLine.rateHint", "zh", "不得为负数，最多 4 位小数；请勿使用千位分隔符。", "不得为负数，最多 4 位小数。千位逗号会自动添加；小数请用句点。"),
        new("materialRates.investmentLine.rateHint", "ja", "0以上、小数第4位まで。桁区切り記号は使用しないでください。", "0以上、小数4桁まで。桁区切りのカンマは自動で入ります。小数点はピリオドを使ってください。"),
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var rename in Renames)
            migrationBuilder.Sql($"""
                UPDATE translations
                SET Value = {Literal(rename.Value)}, UpdatedAt = SYSUTCDATETIME()
                WHERE [Key] = {Literal(rename.Key)}
                  AND LanguageCode = {Literal(rename.Language)}
                  AND Value COLLATE Latin1_General_100_BIN2 = {Literal(rename.PreviousValue)};
                """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var rename in Renames)
            migrationBuilder.Sql($"""
                UPDATE translations
                SET Value = {Literal(rename.PreviousValue)}, UpdatedAt = SYSUTCDATETIME()
                WHERE [Key] = {Literal(rename.Key)}
                  AND LanguageCode = {Literal(rename.Language)}
                  AND Value COLLATE Latin1_General_100_BIN2 = {Literal(rename.Value)};
                """);
    }

    private static string Literal(string value) => "N'" + value.Replace("'", "''") + "'";
}
