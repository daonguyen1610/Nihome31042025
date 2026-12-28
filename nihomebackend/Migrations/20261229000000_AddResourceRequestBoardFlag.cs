using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// #867: the Board requirement of a resource request gets its own column, filled for requests sent above
    /// limit A, and the built-in wording about a blank limit is updated where ADMIN never changed it.
    /// </summary>
    public partial class AddResourceRequestBoardFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RequiresBoardApproval",
                table: "construction_resource_requests",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("""
            UPDATE construction_resource_requests SET RequiresBoardApproval = 1
            WHERE SubmittedAmount IS NOT NULL AND ApprovalLimit IS NOT NULL AND SubmittedAmount > ApprovalLimit;
            UPDATE translations SET Value = N'PM dự án duyệt đến hết hạn mức A. Ban giám đốc duyệt khi vượt A hoặc khi A để trống, áp dụng cho yêu cầu vật tư, đề xuất nguồn lực, hợp đồng mua vào và chọn nhà cung cấp. Yêu cầu vật tư và đề xuất nguồn lực tính theo giá BOQ trước VAT. Hệ thống ghi hạn mức lúc trình.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'vi'
              AND ((Value COLLATE Latin1_General_100_BIN2 = N'Ma trận phê duyệt NICON: yêu cầu vật tư có giá trị theo BOQ (trước VAT) đến hạn mức này do PM dự án duyệt, vượt thì BGĐ duyệt. Để trống thì PM duyệt mọi yêu cầu. Hạn mức được ghi vào yêu cầu lúc gửi duyệt.'
                AND DATALENGTH(Value) = DATALENGTH(N'Ma trận phê duyệt NICON: yêu cầu vật tư có giá trị theo BOQ (trước VAT) đến hạn mức này do PM dự án duyệt, vượt thì BGĐ duyệt. Để trống thì PM duyệt mọi yêu cầu. Hạn mức được ghi vào yêu cầu lúc gửi duyệt.')) OR (Value COLLATE Latin1_General_100_BIN2 = N'PM dự án duyệt đến hết hạn mức A. Ban giám đốc duyệt khi vượt A. Nếu để trống, PM duyệt yêu cầu vật tư và Ban giám đốc duyệt chọn nhà cung cấp. Giá trị so với hạn mức tính trước VAT, yêu cầu vật tư theo giá BOQ. Hệ thống ghi hạn mức lúc trình.'
                AND DATALENGTH(Value) = DATALENGTH(N'PM dự án duyệt đến hết hạn mức A. Ban giám đốc duyệt khi vượt A. Nếu để trống, PM duyệt yêu cầu vật tư và Ban giám đốc duyệt chọn nhà cung cấp. Giá trị so với hạn mức tính trước VAT, yêu cầu vật tư theo giá BOQ. Hệ thống ghi hạn mức lúc trình.')));
            UPDATE translations SET Value = N'The project manager approves up to limit A. The board approves above it, or when A is unset, for material requests, resource requests, purchase contracts and supplier selections. Material and resource requests use BOQ prices before VAT. The system records the limit at submission.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'en'
              AND ((Value COLLATE Latin1_General_100_BIN2 = N'NICON approval matrix: a material request worth up to this amount at BOQ prices (before VAT) is approved by the project''s PM, above it by the Board. Leave empty to let the PM approve every request. The limit is recorded on a request when it is sent.'
                AND DATALENGTH(Value) = DATALENGTH(N'NICON approval matrix: a material request worth up to this amount at BOQ prices (before VAT) is approved by the project''s PM, above it by the Board. Leave empty to let the PM approve every request. The limit is recorded on a request when it is sent.')) OR (Value COLLATE Latin1_General_100_BIN2 = N'The project manager approves up to limit A. The board approves above it. If A is unset, the project manager approves material requests and the board approves supplier selections. Amounts are compared before VAT; material requests use BOQ prices. The system records the limit at submission.'
                AND DATALENGTH(Value) = DATALENGTH(N'The project manager approves up to limit A. The board approves above it. If A is unset, the project manager approves material requests and the board approves supplier selections. Amounts are compared before VAT; material requests use BOQ prices. The system records the limit at submission.')));
            UPDATE translations SET Value = N'金额不超过限额 A 时由项目经理审批。超过限额或限额留空时，由董事会审批，适用于材料申请、资源申请、采购合同和供应商选择。材料申请和资源申请按工程量清单税前单价计算。提交时记录限额。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'zh'
              AND ((Value COLLATE Latin1_General_100_BIN2 = N'NICON审批矩阵：按BOQ单价计算（税前）不超过此金额的材料申请由项目经理批准，超过由董事会批准。留空则全部由项目经理批准。申请提交时记录当时的限额。'
                AND DATALENGTH(Value) = DATALENGTH(N'NICON审批矩阵：按BOQ单价计算（税前）不超过此金额的材料申请由项目经理批准，超过由董事会批准。留空则全部由项目经理批准。申请提交时记录当时的限额。')) OR (Value COLLATE Latin1_General_100_BIN2 = N'金额不超过限额 A 时由项目经理审批，超过时由董事会审批。若留空，材料申请由项目经理审批，供应商选择由董事会审批。与限额比较的金额均为税前金额，材料申请按工程量清单单价计算。提交时记录限额。'
                AND DATALENGTH(Value) = DATALENGTH(N'金额不超过限额 A 时由项目经理审批，超过时由董事会审批。若留空，材料申请由项目经理审批，供应商选择由董事会审批。与限额比较的金额均为税前金额，材料申请按工程量清单单价计算。提交时记录限额。')));
            UPDATE translations SET Value = N'上限 A 以下はプロジェクトマネージャーが承認します。上限を超える場合、または A が未設定の場合は取締役会が承認し、資材申請、リソース申請、購買契約、仕入先選定に適用します。資材申請とリソース申請は内訳書の税抜単価で計算します。提出時の限度額を記録します。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'ja'
              AND ((Value COLLATE Latin1_General_100_BIN2 = N'NICON承認マトリクス：BOQ単価で計算した金額（税抜）がこの限度額以下の資材申請はプロジェクトのPM、超えるものは取締役会が承認します。空欄ならすべてPMが承認します。限度額は申請の提出時に記録されます。'
                AND DATALENGTH(Value) = DATALENGTH(N'NICON承認マトリクス：BOQ単価で計算した金額（税抜）がこの限度額以下の資材申請はプロジェクトのPM、超えるものは取締役会が承認します。空欄ならすべてPMが承認します。限度額は申請の提出時に記録されます。')) OR (Value COLLATE Latin1_General_100_BIN2 = N'上限 A 以下はプロジェクトマネージャーが承認し、超える場合は取締役会が承認します。未設定時は資材申請をプロジェクトマネージャーが、仕入先選定を取締役会が承認します。比較する金額は税抜で、資材申請は内訳書単価で計算します。提出時の限度額を記録します。'
                AND DATALENGTH(Value) = DATALENGTH(N'上限 A 以下はプロジェクトマネージャーが承認し、超える場合は取締役会が承認します。未設定時は資材申請をプロジェクトマネージャーが、仕入先選定を取締役会が承認します。比較する金額は税抜で、資材申請は内訳書単価で計算します。提出時の限度額を記録します。')));
            UPDATE translations SET Value = N'Bước {{stepName}} cần người đủ điều kiện. Kiểm tra phân công Chỉ huy trưởng hoặc Quản lý dự án theo bước và cấu hình Luồng duyệt.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.request.noApprover' AND LanguageCode = N'vi'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Bước này chưa có người phù hợp. Kiểm tra phân công dự án và luồng duyệt.'
              AND DATALENGTH(Value) = DATALENGTH(N'Bước này chưa có người phù hợp. Kiểm tra phân công dự án và luồng duyệt.');
            UPDATE translations SET Value = N'Step {{stepName}} needs an eligible person. Check the site manager or project manager assignment for this step and the approval workflow.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.request.noApprover' AND LanguageCode = N'en'
              AND Value COLLATE Latin1_General_100_BIN2 = N'No eligible person for this step. Check project assignments and the approval workflow.'
              AND DATALENGTH(Value) = DATALENGTH(N'No eligible person for this step. Check project assignments and the approval workflow.');
            UPDATE translations SET Value = N'步骤 {{stepName}} 需要符合条件的人员。请检查本步骤的现场负责人或项目经理分工及审批流程配置。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.request.noApprover' AND LanguageCode = N'zh'
              AND Value COLLATE Latin1_General_100_BIN2 = N'此步骤没有符合条件的人员。请检查项目分工和审批流程。'
              AND DATALENGTH(Value) = DATALENGTH(N'此步骤没有符合条件的人员。请检查项目分工和审批流程。');
            UPDATE translations SET Value = N'ステップ {{stepName}} を担当できる人が必要です。該当する現場責任者またはプロジェクトマネージャーの割り当てと承認フローを確認してください。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.request.noApprover' AND LanguageCode = N'ja'
              AND Value COLLATE Latin1_General_100_BIN2 = N'このステップに適任者がいません。プロジェクトの割り当てと承認フローを確認してください。'
              AND DATALENGTH(Value) = DATALENGTH(N'このステップに適任者がいません。プロジェクトの割り当てと承認フローを確認してください。');
            UPDATE translations SET Value = N'Bước {{stepName}} cần người đủ điều kiện. Kiểm tra phân công Chỉ huy trưởng hoặc Quản lý dự án theo bước và cấu hình Luồng duyệt.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceCandidateRequired' AND LanguageCode = N'vi'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Chọn người đủ điều kiện cho bước {{stepName}}.'
              AND DATALENGTH(Value) = DATALENGTH(N'Chọn người đủ điều kiện cho bước {{stepName}}.');
            UPDATE translations SET Value = N'Step {{stepName}} needs an eligible person. Check the site manager or project manager assignment for this step and the approval workflow.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceCandidateRequired' AND LanguageCode = N'en'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Choose an eligible person for {{stepName}}.'
              AND DATALENGTH(Value) = DATALENGTH(N'Choose an eligible person for {{stepName}}.');
            UPDATE translations SET Value = N'步骤 {{stepName}} 需要符合条件的人员。请检查本步骤的现场负责人或项目经理分工及审批流程配置。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceCandidateRequired' AND LanguageCode = N'zh'
              AND Value COLLATE Latin1_General_100_BIN2 = N'请为 {{stepName}} 选择符合条件的人员。'
              AND DATALENGTH(Value) = DATALENGTH(N'请为 {{stepName}} 选择符合条件的人员。');
            UPDATE translations SET Value = N'ステップ {{stepName}} を担当できる人が必要です。該当する現場責任者またはプロジェクトマネージャーの割り当てと承認フローを確認してください。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceCandidateRequired' AND LanguageCode = N'ja'
              AND Value COLLATE Latin1_General_100_BIN2 = N'{{stepName}} の適任者を選択してください。'
              AND DATALENGTH(Value) = DATALENGTH(N'{{stepName}} の適任者を選択してください。');
            UPDATE translations SET Value = N'Chưa có người đủ điều kiện cho bước {{role}}. Nhờ quản trị viên kiểm tra quyền xem hợp đồng và cấu hình bước trong Luồng duyệt.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.noCandidates' AND LanguageCode = N'vi'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Chưa có {role} nào đủ điều kiện: cần tài khoản đang hoạt động, khác bạn và người phụ trách, có quyền xem hợp đồng. Nhờ quản trị kiểm tra Phân quyền hoặc Cấu hình → Luồng duyệt.'
              AND DATALENGTH(Value) = DATALENGTH(N'Chưa có {role} nào đủ điều kiện: cần tài khoản đang hoạt động, khác bạn và người phụ trách, có quyền xem hợp đồng. Nhờ quản trị kiểm tra Phân quyền hoặc Cấu hình → Luồng duyệt.');
            UPDATE translations SET Value = N'No one is eligible for {{role}}. Ask an administrator to check contract view permissions and the step''s approval workflow settings.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.noCandidates' AND LanguageCode = N'en'
              AND Value COLLATE Latin1_General_100_BIN2 = N'No eligible {role}: they need an active account other than yours and the owner''s, with permission to view contracts. Ask an administrator to check Permissions or Settings → Approval workflows.'
              AND DATALENGTH(Value) = DATALENGTH(N'No eligible {role}: they need an active account other than yours and the owner''s, with permission to view contracts. Ask an administrator to check Permissions or Settings → Approval workflows.');
            UPDATE translations SET Value = N'{{role}} 暂无符合条件的候选人。请管理员检查合同查看权限及该步骤的审批流程配置。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.noCandidates' AND LanguageCode = N'zh'
              AND Value COLLATE Latin1_General_100_BIN2 = N'没有符合条件的{role}：需要有效账户（不能是您或负责人），并有查看合同的权限。请管理员检查权限或“配置 → 审批流程”。'
              AND DATALENGTH(Value) = DATALENGTH(N'没有符合条件的{role}：需要有效账户（不能是您或负责人），并有查看合同的权限。请管理员检查权限或“配置 → 审批流程”。');
            UPDATE translations SET Value = N'ステップ {{role}} の候補者がいません。管理者に契約の閲覧権限と承認フローのステップ設定の確認を依頼してください。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.noCandidates' AND LanguageCode = N'ja'
              AND Value COLLATE Latin1_General_100_BIN2 = N'対象の{role}がいません。あなたと担当者以外の有効なアカウントで、契約の閲覧権限が必要です。管理者に権限設定または「設定 → 承認フロー」を確認してもらってください。'
              AND DATALENGTH(Value) = DATALENGTH(N'対象の{role}がいません。あなたと担当者以外の有効なアカウントで、契約の閲覧権限が必要です。管理者に権限設定または「設定 → 承認フロー」を確認してもらってください。');
            UPDATE translations SET Value = N'Chọn một người đủ điều kiện cho từng bước. Nếu danh sách trống, nhờ quản trị viên kiểm tra quyền xem hợp đồng và cấu hình bước trong Luồng duyệt.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.error.stepUnchosen' AND LanguageCode = N'vi'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Mỗi bước của luồng Ký hợp đồng cần một người duyệt hợp lệ. Chọn người cho từng bước, hoặc nhờ quản trị kiểm tra Luồng duyệt.'
              AND DATALENGTH(Value) = DATALENGTH(N'Mỗi bước của luồng Ký hợp đồng cần một người duyệt hợp lệ. Chọn người cho từng bước, hoặc nhờ quản trị kiểm tra Luồng duyệt.');
            UPDATE translations SET Value = N'Choose an eligible person for each step. If the list is empty, ask an administrator to check contract view permissions and the step''s approval workflow settings.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.error.stepUnchosen' AND LanguageCode = N'en'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Each step of the contract signing workflow needs a valid approver. Choose someone for every step, or ask an administrator to check the approval workflow.'
              AND DATALENGTH(Value) = DATALENGTH(N'Each step of the contract signing workflow needs a valid approver. Choose someone for every step, or ask an administrator to check the approval workflow.');
            UPDATE translations SET Value = N'请为每个步骤选择符合条件的人员。若列表为空，请管理员检查合同查看权限及该步骤的审批流程配置。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.error.stepUnchosen' AND LanguageCode = N'zh'
              AND Value COLLATE Latin1_General_100_BIN2 = N'合同签署流程的每一步都需要有效审批人。请为每一步选择人员，或请管理员检查审批流程。'
              AND DATALENGTH(Value) = DATALENGTH(N'合同签署流程的每一步都需要有效审批人。请为每一步选择人员，或请管理员检查审批流程。');
            UPDATE translations SET Value = N'各ステップで条件を満たす担当者を選択してください。候補がいない場合は、管理者に契約の閲覧権限と承認フローのステップ設定の確認を依頼してください。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.error.stepUnchosen' AND LanguageCode = N'ja'
              AND Value COLLATE Latin1_General_100_BIN2 = N'契約署名フローの各ステップに有効な承認者が必要です。各ステップで選ぶか、管理者に承認フローを確認してもらってください。'
              AND DATALENGTH(Value) = DATALENGTH(N'契約署名フローの各ステップに有効な承認者が必要です。各ステップで選ぶか、管理者に承認フローを確認してもらってください。');
            UPDATE translations SET Value = N'Các đề nghị không được đưa vào đợt thanh toán: {codes}. Nếu QS liên kết không còn hiệu lực, hãy tạo bản sửa đổi và kiểm tra lại. Nếu dự án đã bị hủy, hãy từ chối đề nghị.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'finance.batch.open.blocked' AND LanguageCode = N'vi'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Không vào đợt vì QS liên kết không còn hiệu lực: {codes}. Tạo revision rồi kiểm tra lại.'
              AND DATALENGTH(Value) = DATALENGTH(N'Không vào đợt vì QS liên kết không còn hiệu lực: {codes}. Tạo revision rồi kiểm tra lại.');
            UPDATE translations SET Value = N'Requests left out of the payment batch: {codes}. If the linked QS is no longer valid, create a revision and check it again. If the project was cancelled, reject the request.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'finance.batch.open.blocked' AND LanguageCode = N'en'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Left out because the linked QS is no longer valid: {codes}. Create a revision and check it again.'
              AND DATALENGTH(Value) = DATALENGTH(N'Left out because the linked QS is no longer valid: {codes}. Create a revision and check it again.');
            UPDATE translations SET Value = N'以下申请未纳入付款批次：{codes}。若关联的 QS 已失效，请创建修订版并重新审核。若项目已取消，请驳回申请。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'finance.batch.open.blocked' AND LanguageCode = N'zh'
              AND Value COLLATE Latin1_General_100_BIN2 = N'因关联的 QS 已失效而未纳入：{codes}。请创建修订版并重新审核。'
              AND DATALENGTH(Value) = DATALENGTH(N'因关联的 QS 已失效而未纳入：{codes}。请创建修订版并重新审核。');
            UPDATE translations SET Value = N'支払バッチから除外された申請：{codes}。紐づく QS が無効な場合は、改訂版を作成して再確認してください。プロジェクトが中止された場合は、申請を却下してください。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'finance.batch.open.blocked' AND LanguageCode = N'ja'
              AND Value COLLATE Latin1_General_100_BIN2 = N'紐づく QS が無効のため対象外：{codes}。改訂を作成して再確認してください。'
              AND DATALENGTH(Value) = DATALENGTH(N'紐づく QS が無効のため対象外：{codes}。改訂を作成して再確認してください。');
            UPDATE translations SET Value = N'Chỉ người được chọn hoặc người được ủy quyền hợp lệ mới có thể duyệt phiếu. Nếu người được chọn không còn đủ điều kiện duyệt, hãy nhờ ADMIN khôi phục quyền của họ trong luồng duyệt hoặc hủy phiếu và tạo lại.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceWrongDecider' AND LanguageCode = N'vi'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Chỉ người được chọn hoặc người được ủy quyền hợp lệ mới có thể duyệt phiếu.'
              AND DATALENGTH(Value) = DATALENGTH(N'Chỉ người được chọn hoặc người được ủy quyền hợp lệ mới có thể duyệt phiếu.');
            UPDATE translations SET Value = N'Only the selected approver or an authorized delegate can decide. If the selected approver is no longer eligible, ask an ADMIN to restore their permissions in the approval workflow or cancel the request and create it again.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceWrongDecider' AND LanguageCode = N'en'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Only the selected approver or an authorized delegate can decide.'
              AND DATALENGTH(Value) = DATALENGTH(N'Only the selected approver or an authorized delegate can decide.');
            UPDATE translations SET Value = N'只有选定的审批人或获授权的代理人可以审批。若选定的审批人已失去审批资格，请联系 ADMIN 恢复其在审批流程中的权限，或取消申请后重新创建。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceWrongDecider' AND LanguageCode = N'zh'
              AND Value COLLATE Latin1_General_100_BIN2 = N'只有选定的审批人或获授权的代理人可以审批。'
              AND DATALENGTH(Value) = DATALENGTH(N'只有选定的审批人或获授权的代理人可以审批。');
            UPDATE translations SET Value = N'選択された承認者または正規の代理人のみが承認できます。選択された承認者が承認資格を失った場合は、ADMIN に承認フローでの権限の復元を依頼するか、申請を取り消して再作成してください。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceWrongDecider' AND LanguageCode = N'ja'
              AND Value COLLATE Latin1_General_100_BIN2 = N'選択された承認者または正規の代理人のみが承認できます。'
              AND DATALENGTH(Value) = DATALENGTH(N'選択された承認者または正規の代理人のみが承認できます。');
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A request sent while limit A was blank keeps the Board only in this column.
            migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM construction_resource_requests WHERE RequiresBoardApproval = 1 AND ApprovalLimit IS NULL)
                THROW 50000, 'Resource requests sent to the Board with no limit A exist. Downgrading would lose that decision.', 1;
            """);
            migrationBuilder.Sql("""
            UPDATE translations SET Value = N'PM dự án duyệt đến hết hạn mức A. Ban giám đốc duyệt khi vượt A. Nếu để trống, PM duyệt yêu cầu vật tư và Ban giám đốc duyệt chọn nhà cung cấp. Giá trị so với hạn mức tính trước VAT, yêu cầu vật tư theo giá BOQ. Hệ thống ghi hạn mức lúc trình.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'vi'
              AND ((Value COLLATE Latin1_General_100_BIN2 = N'PM dự án duyệt đến hết hạn mức A. Ban giám đốc duyệt khi vượt A hoặc khi A để trống, áp dụng cho yêu cầu vật tư, đề xuất nguồn lực, hợp đồng mua vào và chọn nhà cung cấp. Yêu cầu vật tư và đề xuất nguồn lực tính theo giá BOQ trước VAT. Hệ thống ghi hạn mức lúc trình.'
                AND DATALENGTH(Value) = DATALENGTH(N'PM dự án duyệt đến hết hạn mức A. Ban giám đốc duyệt khi vượt A hoặc khi A để trống, áp dụng cho yêu cầu vật tư, đề xuất nguồn lực, hợp đồng mua vào và chọn nhà cung cấp. Yêu cầu vật tư và đề xuất nguồn lực tính theo giá BOQ trước VAT. Hệ thống ghi hạn mức lúc trình.')));
            UPDATE translations SET Value = N'The project manager approves up to limit A. The board approves above it. If A is unset, the project manager approves material requests and the board approves supplier selections. Amounts are compared before VAT; material requests use BOQ prices. The system records the limit at submission.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'en'
              AND ((Value COLLATE Latin1_General_100_BIN2 = N'The project manager approves up to limit A. The board approves above it, or when A is unset, for material requests, resource requests, purchase contracts and supplier selections. Material and resource requests use BOQ prices before VAT. The system records the limit at submission.'
                AND DATALENGTH(Value) = DATALENGTH(N'The project manager approves up to limit A. The board approves above it, or when A is unset, for material requests, resource requests, purchase contracts and supplier selections. Material and resource requests use BOQ prices before VAT. The system records the limit at submission.')));
            UPDATE translations SET Value = N'金额不超过限额 A 时由项目经理审批，超过时由董事会审批。若留空，材料申请由项目经理审批，供应商选择由董事会审批。与限额比较的金额均为税前金额，材料申请按工程量清单单价计算。提交时记录限额。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'zh'
              AND ((Value COLLATE Latin1_General_100_BIN2 = N'金额不超过限额 A 时由项目经理审批。超过限额或限额留空时，由董事会审批，适用于材料申请、资源申请、采购合同和供应商选择。材料申请和资源申请按工程量清单税前单价计算。提交时记录限额。'
                AND DATALENGTH(Value) = DATALENGTH(N'金额不超过限额 A 时由项目经理审批。超过限额或限额留空时，由董事会审批，适用于材料申请、资源申请、采购合同和供应商选择。材料申请和资源申请按工程量清单税前单价计算。提交时记录限额。')));
            UPDATE translations SET Value = N'上限 A 以下はプロジェクトマネージャーが承認し、超える場合は取締役会が承認します。未設定時は資材申請をプロジェクトマネージャーが、仕入先選定を取締役会が承認します。比較する金額は税抜で、資材申請は内訳書単価で計算します。提出時の限度額を記録します。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'ja'
              AND ((Value COLLATE Latin1_General_100_BIN2 = N'上限 A 以下はプロジェクトマネージャーが承認します。上限を超える場合、または A が未設定の場合は取締役会が承認し、資材申請、リソース申請、購買契約、仕入先選定に適用します。資材申請とリソース申請は内訳書の税抜単価で計算します。提出時の限度額を記録します。'
                AND DATALENGTH(Value) = DATALENGTH(N'上限 A 以下はプロジェクトマネージャーが承認します。上限を超える場合、または A が未設定の場合は取締役会が承認し、資材申請、リソース申請、購買契約、仕入先選定に適用します。資材申請とリソース申請は内訳書の税抜単価で計算します。提出時の限度額を記録します。')));
            UPDATE translations SET Value = N'Bước này chưa có người phù hợp. Kiểm tra phân công dự án và luồng duyệt.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.request.noApprover' AND LanguageCode = N'vi'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Bước {{stepName}} cần người đủ điều kiện. Kiểm tra phân công Chỉ huy trưởng hoặc Quản lý dự án theo bước và cấu hình Luồng duyệt.'
              AND DATALENGTH(Value) = DATALENGTH(N'Bước {{stepName}} cần người đủ điều kiện. Kiểm tra phân công Chỉ huy trưởng hoặc Quản lý dự án theo bước và cấu hình Luồng duyệt.');
            UPDATE translations SET Value = N'No eligible person for this step. Check project assignments and the approval workflow.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.request.noApprover' AND LanguageCode = N'en'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Step {{stepName}} needs an eligible person. Check the site manager or project manager assignment for this step and the approval workflow.'
              AND DATALENGTH(Value) = DATALENGTH(N'Step {{stepName}} needs an eligible person. Check the site manager or project manager assignment for this step and the approval workflow.');
            UPDATE translations SET Value = N'此步骤没有符合条件的人员。请检查项目分工和审批流程。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.request.noApprover' AND LanguageCode = N'zh'
              AND Value COLLATE Latin1_General_100_BIN2 = N'步骤 {{stepName}} 需要符合条件的人员。请检查本步骤的现场负责人或项目经理分工及审批流程配置。'
              AND DATALENGTH(Value) = DATALENGTH(N'步骤 {{stepName}} 需要符合条件的人员。请检查本步骤的现场负责人或项目经理分工及审批流程配置。');
            UPDATE translations SET Value = N'このステップに適任者がいません。プロジェクトの割り当てと承認フローを確認してください。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.request.noApprover' AND LanguageCode = N'ja'
              AND Value COLLATE Latin1_General_100_BIN2 = N'ステップ {{stepName}} を担当できる人が必要です。該当する現場責任者またはプロジェクトマネージャーの割り当てと承認フローを確認してください。'
              AND DATALENGTH(Value) = DATALENGTH(N'ステップ {{stepName}} を担当できる人が必要です。該当する現場責任者またはプロジェクトマネージャーの割り当てと承認フローを確認してください。');
            UPDATE translations SET Value = N'Chọn người đủ điều kiện cho bước {{stepName}}.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceCandidateRequired' AND LanguageCode = N'vi'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Bước {{stepName}} cần người đủ điều kiện. Kiểm tra phân công Chỉ huy trưởng hoặc Quản lý dự án theo bước và cấu hình Luồng duyệt.'
              AND DATALENGTH(Value) = DATALENGTH(N'Bước {{stepName}} cần người đủ điều kiện. Kiểm tra phân công Chỉ huy trưởng hoặc Quản lý dự án theo bước và cấu hình Luồng duyệt.');
            UPDATE translations SET Value = N'Choose an eligible person for {{stepName}}.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceCandidateRequired' AND LanguageCode = N'en'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Step {{stepName}} needs an eligible person. Check the site manager or project manager assignment for this step and the approval workflow.'
              AND DATALENGTH(Value) = DATALENGTH(N'Step {{stepName}} needs an eligible person. Check the site manager or project manager assignment for this step and the approval workflow.');
            UPDATE translations SET Value = N'请为 {{stepName}} 选择符合条件的人员。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceCandidateRequired' AND LanguageCode = N'zh'
              AND Value COLLATE Latin1_General_100_BIN2 = N'步骤 {{stepName}} 需要符合条件的人员。请检查本步骤的现场负责人或项目经理分工及审批流程配置。'
              AND DATALENGTH(Value) = DATALENGTH(N'步骤 {{stepName}} 需要符合条件的人员。请检查本步骤的现场负责人或项目经理分工及审批流程配置。');
            UPDATE translations SET Value = N'{{stepName}} の適任者を選択してください。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceCandidateRequired' AND LanguageCode = N'ja'
              AND Value COLLATE Latin1_General_100_BIN2 = N'ステップ {{stepName}} を担当できる人が必要です。該当する現場責任者またはプロジェクトマネージャーの割り当てと承認フローを確認してください。'
              AND DATALENGTH(Value) = DATALENGTH(N'ステップ {{stepName}} を担当できる人が必要です。該当する現場責任者またはプロジェクトマネージャーの割り当てと承認フローを確認してください。');
            UPDATE translations SET Value = N'Chưa có {role} nào đủ điều kiện: cần tài khoản đang hoạt động, khác bạn và người phụ trách, có quyền xem hợp đồng. Nhờ quản trị kiểm tra Phân quyền hoặc Cấu hình → Luồng duyệt.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.noCandidates' AND LanguageCode = N'vi'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Chưa có người đủ điều kiện cho bước {{role}}. Nhờ quản trị viên kiểm tra quyền xem hợp đồng và cấu hình bước trong Luồng duyệt.'
              AND DATALENGTH(Value) = DATALENGTH(N'Chưa có người đủ điều kiện cho bước {{role}}. Nhờ quản trị viên kiểm tra quyền xem hợp đồng và cấu hình bước trong Luồng duyệt.');
            UPDATE translations SET Value = N'No eligible {role}: they need an active account other than yours and the owner''s, with permission to view contracts. Ask an administrator to check Permissions or Settings → Approval workflows.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.noCandidates' AND LanguageCode = N'en'
              AND Value COLLATE Latin1_General_100_BIN2 = N'No one is eligible for {{role}}. Ask an administrator to check contract view permissions and the step''s approval workflow settings.'
              AND DATALENGTH(Value) = DATALENGTH(N'No one is eligible for {{role}}. Ask an administrator to check contract view permissions and the step''s approval workflow settings.');
            UPDATE translations SET Value = N'没有符合条件的{role}：需要有效账户（不能是您或负责人），并有查看合同的权限。请管理员检查权限或“配置 → 审批流程”。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.noCandidates' AND LanguageCode = N'zh'
              AND Value COLLATE Latin1_General_100_BIN2 = N'{{role}} 暂无符合条件的候选人。请管理员检查合同查看权限及该步骤的审批流程配置。'
              AND DATALENGTH(Value) = DATALENGTH(N'{{role}} 暂无符合条件的候选人。请管理员检查合同查看权限及该步骤的审批流程配置。');
            UPDATE translations SET Value = N'対象の{role}がいません。あなたと担当者以外の有効なアカウントで、契約の閲覧権限が必要です。管理者に権限設定または「設定 → 承認フロー」を確認してもらってください。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.noCandidates' AND LanguageCode = N'ja'
              AND Value COLLATE Latin1_General_100_BIN2 = N'ステップ {{role}} の候補者がいません。管理者に契約の閲覧権限と承認フローのステップ設定の確認を依頼してください。'
              AND DATALENGTH(Value) = DATALENGTH(N'ステップ {{role}} の候補者がいません。管理者に契約の閲覧権限と承認フローのステップ設定の確認を依頼してください。');
            UPDATE translations SET Value = N'Mỗi bước của luồng Ký hợp đồng cần một người duyệt hợp lệ. Chọn người cho từng bước, hoặc nhờ quản trị kiểm tra Luồng duyệt.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.error.stepUnchosen' AND LanguageCode = N'vi'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Chọn một người đủ điều kiện cho từng bước. Nếu danh sách trống, nhờ quản trị viên kiểm tra quyền xem hợp đồng và cấu hình bước trong Luồng duyệt.'
              AND DATALENGTH(Value) = DATALENGTH(N'Chọn một người đủ điều kiện cho từng bước. Nếu danh sách trống, nhờ quản trị viên kiểm tra quyền xem hợp đồng và cấu hình bước trong Luồng duyệt.');
            UPDATE translations SET Value = N'Each step of the contract signing workflow needs a valid approver. Choose someone for every step, or ask an administrator to check the approval workflow.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.error.stepUnchosen' AND LanguageCode = N'en'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Choose an eligible person for each step. If the list is empty, ask an administrator to check contract view permissions and the step''s approval workflow settings.'
              AND DATALENGTH(Value) = DATALENGTH(N'Choose an eligible person for each step. If the list is empty, ask an administrator to check contract view permissions and the step''s approval workflow settings.');
            UPDATE translations SET Value = N'合同签署流程的每一步都需要有效审批人。请为每一步选择人员，或请管理员检查审批流程。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.error.stepUnchosen' AND LanguageCode = N'zh'
              AND Value COLLATE Latin1_General_100_BIN2 = N'请为每个步骤选择符合条件的人员。若列表为空，请管理员检查合同查看权限及该步骤的审批流程配置。'
              AND DATALENGTH(Value) = DATALENGTH(N'请为每个步骤选择符合条件的人员。若列表为空，请管理员检查合同查看权限及该步骤的审批流程配置。');
            UPDATE translations SET Value = N'契約署名フローの各ステップに有効な承認者が必要です。各ステップで選ぶか、管理者に承認フローを確認してもらってください。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'contracts.review.error.stepUnchosen' AND LanguageCode = N'ja'
              AND Value COLLATE Latin1_General_100_BIN2 = N'各ステップで条件を満たす担当者を選択してください。候補がいない場合は、管理者に契約の閲覧権限と承認フローのステップ設定の確認を依頼してください。'
              AND DATALENGTH(Value) = DATALENGTH(N'各ステップで条件を満たす担当者を選択してください。候補がいない場合は、管理者に契約の閲覧権限と承認フローのステップ設定の確認を依頼してください。');
            UPDATE translations SET Value = N'Không vào đợt vì QS liên kết không còn hiệu lực: {codes}. Tạo revision rồi kiểm tra lại.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'finance.batch.open.blocked' AND LanguageCode = N'vi'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Các đề nghị không được đưa vào đợt thanh toán: {codes}. Nếu QS liên kết không còn hiệu lực, hãy tạo bản sửa đổi và kiểm tra lại. Nếu dự án đã bị hủy, hãy từ chối đề nghị.'
              AND DATALENGTH(Value) = DATALENGTH(N'Các đề nghị không được đưa vào đợt thanh toán: {codes}. Nếu QS liên kết không còn hiệu lực, hãy tạo bản sửa đổi và kiểm tra lại. Nếu dự án đã bị hủy, hãy từ chối đề nghị.');
            UPDATE translations SET Value = N'Left out because the linked QS is no longer valid: {codes}. Create a revision and check it again.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'finance.batch.open.blocked' AND LanguageCode = N'en'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Requests left out of the payment batch: {codes}. If the linked QS is no longer valid, create a revision and check it again. If the project was cancelled, reject the request.'
              AND DATALENGTH(Value) = DATALENGTH(N'Requests left out of the payment batch: {codes}. If the linked QS is no longer valid, create a revision and check it again. If the project was cancelled, reject the request.');
            UPDATE translations SET Value = N'因关联的 QS 已失效而未纳入：{codes}。请创建修订版并重新审核。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'finance.batch.open.blocked' AND LanguageCode = N'zh'
              AND Value COLLATE Latin1_General_100_BIN2 = N'以下申请未纳入付款批次：{codes}。若关联的 QS 已失效，请创建修订版并重新审核。若项目已取消，请驳回申请。'
              AND DATALENGTH(Value) = DATALENGTH(N'以下申请未纳入付款批次：{codes}。若关联的 QS 已失效，请创建修订版并重新审核。若项目已取消，请驳回申请。');
            UPDATE translations SET Value = N'紐づく QS が無効のため対象外：{codes}。改訂を作成して再確認してください。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'finance.batch.open.blocked' AND LanguageCode = N'ja'
              AND Value COLLATE Latin1_General_100_BIN2 = N'支払バッチから除外された申請：{codes}。紐づく QS が無効な場合は、改訂版を作成して再確認してください。プロジェクトが中止された場合は、申請を却下してください。'
              AND DATALENGTH(Value) = DATALENGTH(N'支払バッチから除外された申請：{codes}。紐づく QS が無効な場合は、改訂版を作成して再確認してください。プロジェクトが中止された場合は、申請を却下してください。');
            UPDATE translations SET Value = N'Chỉ người được chọn hoặc người được ủy quyền hợp lệ mới có thể duyệt phiếu.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceWrongDecider' AND LanguageCode = N'vi'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Chỉ người được chọn hoặc người được ủy quyền hợp lệ mới có thể duyệt phiếu. Nếu người được chọn không còn đủ điều kiện duyệt, hãy nhờ ADMIN khôi phục quyền của họ trong luồng duyệt hoặc hủy phiếu và tạo lại.'
              AND DATALENGTH(Value) = DATALENGTH(N'Chỉ người được chọn hoặc người được ủy quyền hợp lệ mới có thể duyệt phiếu. Nếu người được chọn không còn đủ điều kiện duyệt, hãy nhờ ADMIN khôi phục quyền của họ trong luồng duyệt hoặc hủy phiếu và tạo lại.');
            UPDATE translations SET Value = N'Only the selected approver or an authorized delegate can decide.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceWrongDecider' AND LanguageCode = N'en'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Only the selected approver or an authorized delegate can decide. If the selected approver is no longer eligible, ask an ADMIN to restore their permissions in the approval workflow or cancel the request and create it again.'
              AND DATALENGTH(Value) = DATALENGTH(N'Only the selected approver or an authorized delegate can decide. If the selected approver is no longer eligible, ask an ADMIN to restore their permissions in the approval workflow or cancel the request and create it again.');
            UPDATE translations SET Value = N'只有选定的审批人或获授权的代理人可以审批。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceWrongDecider' AND LanguageCode = N'zh'
              AND Value COLLATE Latin1_General_100_BIN2 = N'只有选定的审批人或获授权的代理人可以审批。若选定的审批人已失去审批资格，请联系 ADMIN 恢复其在审批流程中的权限，或取消申请后重新创建。'
              AND DATALENGTH(Value) = DATALENGTH(N'只有选定的审批人或获授权的代理人可以审批。若选定的审批人已失去审批资格，请联系 ADMIN 恢复其在审批流程中的权限，或取消申请后重新创建。');
            UPDATE translations SET Value = N'選択された承認者または正規の代理人のみが承認できます。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.error.resourceWrongDecider' AND LanguageCode = N'ja'
              AND Value COLLATE Latin1_General_100_BIN2 = N'選択された承認者または正規の代理人のみが承認できます。選択された承認者が承認資格を失った場合は、ADMIN に承認フローでの権限の復元を依頼するか、申請を取り消して再作成してください。'
              AND DATALENGTH(Value) = DATALENGTH(N'選択された承認者または正規の代理人のみが承認できます。選択された承認者が承認資格を失った場合は、ADMIN に承認フローでの権限の復元を依頼するか、申請を取り消して再作成してください。');
            """);

            migrationBuilder.DropColumn(
                name: "RequiresBoardApproval",
                table: "construction_resource_requests");
        }
    }
}
