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
            UPDATE translations SET Value = N'Hệ thống chốt hạn mức A khi gửi. Tổng theo BOQ trước VAT bằng hoặc dưới A đi luồng Quản lý dự án. Vượt A hoặc để trống thì cần Ban giám đốc duyệt.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'vi'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Ma trận phê duyệt NICON: yêu cầu vật tư có giá trị theo BOQ (trước VAT) đến hạn mức này do PM dự án duyệt, vượt thì BGĐ duyệt. Để trống thì PM duyệt mọi yêu cầu. Hạn mức được ghi vào yêu cầu lúc gửi duyệt.'
              AND DATALENGTH(Value) = DATALENGTH(N'Ma trận phê duyệt NICON: yêu cầu vật tư có giá trị theo BOQ (trước VAT) đến hạn mức này do PM dự án duyệt, vượt thì BGĐ duyệt. Để trống thì PM duyệt mọi yêu cầu. Hạn mức được ghi vào yêu cầu lúc gửi duyệt.');
            UPDATE translations SET Value = N'Limit A is recorded at submission. A pre-VAT BOQ total at or below A follows the project manager workflow. Board approval is required when A is blank or exceeded.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'en'
              AND Value COLLATE Latin1_General_100_BIN2 = N'NICON approval matrix: a material request worth up to this amount at BOQ prices (before VAT) is approved by the project''s PM, above it by the Board. Leave empty to let the PM approve every request. The limit is recorded on a request when it is sent.'
              AND DATALENGTH(Value) = DATALENGTH(N'NICON approval matrix: a material request worth up to this amount at BOQ prices (before VAT) is approved by the project''s PM, above it by the Board. Leave empty to let the PM approve every request. The limit is recorded on a request when it is sent.');
            UPDATE translations SET Value = N'提交时记录限额 A。BOQ 未税总额不超过 A 时由项目经理审批。限额留空或超限时，须由董事会审批。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'zh'
              AND Value COLLATE Latin1_General_100_BIN2 = N'NICON审批矩阵：按BOQ单价计算（税前）不超过此金额的材料申请由项目经理批准，超过由董事会批准。留空则全部由项目经理批准。申请提交时记录当时的限额。'
              AND DATALENGTH(Value) = DATALENGTH(N'NICON审批矩阵：按BOQ单价计算（税前）不超过此金额的材料申请由项目经理批准，超过由董事会批准。留空则全部由项目经理批准。申请提交时记录当时的限额。');
            UPDATE translations SET Value = N'提出時に限度額 A を記録します。BOQ の税抜合計が A 以下ならプロジェクトマネージャーの承認フローに進みます。空欄または超過の場合は取締役会の承認が必要です。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'ja'
              AND Value COLLATE Latin1_General_100_BIN2 = N'NICON承認マトリクス：BOQ単価で計算した金額（税抜）がこの限度額以下の資材申請はプロジェクトのPM、超えるものは取締役会が承認します。空欄ならすべてPMが承認します。限度額は申請の提出時に記録されます。'
              AND DATALENGTH(Value) = DATALENGTH(N'NICON承認マトリクス：BOQ単価で計算した金額（税抜）がこの限度額以下の資材申請はプロジェクトのPM、超えるものは取締役会が承認します。空欄ならすべてPMが承認します。限度額は申請の提出時に記録されます。');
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
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
            UPDATE translations SET Value = N'Ma trận phê duyệt NICON: yêu cầu vật tư có giá trị theo BOQ (trước VAT) đến hạn mức này do PM dự án duyệt, vượt thì BGĐ duyệt. Để trống thì PM duyệt mọi yêu cầu. Hạn mức được ghi vào yêu cầu lúc gửi duyệt.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'vi'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Hệ thống chốt hạn mức A khi gửi. Tổng theo BOQ trước VAT bằng hoặc dưới A đi luồng Quản lý dự án. Vượt A hoặc để trống thì cần Ban giám đốc duyệt.'
              AND DATALENGTH(Value) = DATALENGTH(N'Hệ thống chốt hạn mức A khi gửi. Tổng theo BOQ trước VAT bằng hoặc dưới A đi luồng Quản lý dự án. Vượt A hoặc để trống thì cần Ban giám đốc duyệt.');
            UPDATE translations SET Value = N'NICON approval matrix: a material request worth up to this amount at BOQ prices (before VAT) is approved by the project''s PM, above it by the Board. Leave empty to let the PM approve every request. The limit is recorded on a request when it is sent.', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'en'
              AND Value COLLATE Latin1_General_100_BIN2 = N'Limit A is recorded at submission. A pre-VAT BOQ total at or below A follows the project manager workflow. Board approval is required when A is blank or exceeded.'
              AND DATALENGTH(Value) = DATALENGTH(N'Limit A is recorded at submission. A pre-VAT BOQ total at or below A follows the project manager workflow. Board approval is required when A is blank or exceeded.');
            UPDATE translations SET Value = N'NICON审批矩阵：按BOQ单价计算（税前）不超过此金额的材料申请由项目经理批准，超过由董事会批准。留空则全部由项目经理批准。申请提交时记录当时的限额。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'zh'
              AND Value COLLATE Latin1_General_100_BIN2 = N'提交时记录限额 A。BOQ 未税总额不超过 A 时由项目经理审批。限额留空或超限时，须由董事会审批。'
              AND DATALENGTH(Value) = DATALENGTH(N'提交时记录限额 A。BOQ 未税总额不超过 A 时由项目经理审批。限额留空或超限时，须由董事会审批。');
            UPDATE translations SET Value = N'NICON承認マトリクス：BOQ単価で計算した金額（税抜）がこの限度額以下の資材申請はプロジェクトのPM、超えるものは取締役会が承認します。空欄ならすべてPMが承認します。限度額は申請の提出時に記録されます。', UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = N'procurement.limit.hint' AND LanguageCode = N'ja'
              AND Value COLLATE Latin1_General_100_BIN2 = N'提出時に限度額 A を記録します。BOQ の税抜合計が A 以下ならプロジェクトマネージャーの承認フローに進みます。空欄または超過の場合は取締役会の承認が必要です。'
              AND DATALENGTH(Value) = DATALENGTH(N'提出時に限度額 A を記録します。BOQ の税抜合計が A 以下ならプロジェクトマネージャーの承認フローに進みます。空欄または超過の場合は取締役会の承認が必要です。');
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
            """);

            migrationBuilder.DropColumn(
                name: "RequiresBoardApproval",
                table: "construction_resource_requests");
        }
    }
}
