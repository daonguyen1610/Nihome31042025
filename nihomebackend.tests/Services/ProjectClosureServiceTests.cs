using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>Gate 6 (#529): the project manager submits, one chosen approver decides, the warranty deadline follows.</summary>
public sealed class ProjectClosureServiceTests : IDisposable
{
    private const int Creator = 1, Bgd = 2, Pm = 3, OtherBgd = 4;
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly Mock<IProjectAccessService> _access = new();
    private readonly HashSet<(int User, string Code)> _grants =
    [
        (Pm, ProjectClosureService.SubmitPermission),
        (Creator, ProjectClosureService.ApprovePermission), (Bgd, ProjectClosureService.ApprovePermission),
        (OtherBgd, ProjectClosureService.ApprovePermission), (Pm, ProjectClosureService.ApprovePermission),
        (Pm, "crm.contracts.view"), (Bgd, "crm.contracts.view"),
    ];
    private readonly Mock<IOperationalProjectService> _projects = new();
    private readonly ProjectClosureService _sut;
    private int _projectId;

    public ProjectClosureServiceTests()
    {
        _permissions.Setup(x => x.HasAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int user, string code, CancellationToken _) => _grants.Contains((user, code)));
        _permissions.Setup(x => x.FilterByRolePermissionAsync(
                It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string code, CancellationToken _) =>
                (IReadOnlySet<int>)ids.Where(id => _grants.Contains((id, code))).ToHashSet());
        _access.Setup(x => x.CanViewOperationalProjectAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _sut = new ProjectClosureService(_db, _permissions.Object, _access.Object, _projects.Object,
            ProjectClosureEmailsFactory.Create(_db), HandoverRecordServiceFactory.Create(_db),
            Mock.Of<IProjectComplaintService>());
        Seed();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Approvers_exclude_the_submitter_and_the_author_of_the_project()
    {
        var approvers = await _sut.ListApproversAsync(_projectId, Pm, default);

        Assert.Equal([Bgd, OtherBgd], approvers!.Select(x => x.UserId).Order());
    }

    [Fact]
    public async Task Approvers_carry_role_and_department_so_the_submitter_can_tell_people_apart()
    {
        // A user's department follows the group of the role, so the role carries the group.
        var role = new Role
        {
            Code = "BGD",
            Name = "Ban Giám đốc",
            LabelKey = "rbac.role.bgd",
            RoleGroup = _db.RoleGroups.Single(),
        };
        _db.Users.Single(x => x.Id == Bgd).RoleEntity = role;
        await _db.SaveChangesAsync();

        var approvers = (await _sut.ListApproversAsync(_projectId, Pm, default))!.ToDictionary(x => x.UserId);

        Assert.Equal("rbac.role.bgd", approvers[Bgd].RoleLabelKey);
        Assert.Equal("Ban Giám đốc", approvers[Bgd].RoleName);
        Assert.Equal("rbac.group.test", approvers[Bgd].DepartmentLabelKey);
        Assert.NotNull(approvers[Bgd].DepartmentId);
        Assert.Null(approvers[OtherBgd].RoleName);
    }

    [Fact]
    public async Task Submit_is_refused_while_conditions_are_missing()
    {
        _db.HandoverRecords.RemoveRange(_db.HandoverRecords);
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => SubmitAsync(Bgd));

        Assert.Equal("CLOSURE_CONDITIONS_NOT_MET", error.Code);
        Assert.Contains(error.Missing, item => item.LinkUrl is not null);
        Assert.Empty(_db.ProjectClosureGates);
    }

    [Fact]
    public async Task Paid_instalments_do_not_stand_in_for_settling_the_contract()
    {
        var contract = _db.Contracts.Single();
        contract.Status = ContractStatus.InProgress;
        _db.ContractPaymentMilestones.Add(new ContractPaymentMilestone
        {
            ContractId = contract.Id,
            Order = 1,
            Name = "Đợt 1",
            PercentValue = 100m,
            ActualPaymentDate = DateTime.UtcNow,
            Status = PaymentMilestoneStatus.Paid,
        });
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => SubmitAsync(Bgd));

        var item = Assert.Single(error.Missing);
        Assert.Equal(ProjectClosureConditions.ContractNotSettled, item.Code);
        Assert.Equal($"/admin/contracts/{contract.Id}", item.LinkUrl);
    }

    [Theory]
    [InlineData(Pm)]
    [InlineData(Creator)]
    [InlineData(999)]
    public async Task Submit_refuses_a_submitter_a_creator_or_a_stranger_as_approver(int approver)
    {
        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => SubmitAsync(approver));

        Assert.Equal("CLOSURE_APPROVER_INVALID", error.Code);
    }

    [Fact]
    public async Task Submit_with_nobody_holding_the_permission_names_the_missing_grant()
    {
        _grants.RemoveWhere(x => x.Code == ProjectClosureService.ApprovePermission);

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => SubmitAsync(Bgd));

        Assert.Equal("CLOSURE_NO_APPROVER", error.Code);
        Assert.Contains("Duyệt cổng dự án (bàn giao, đóng dự án, mở lại)", error.Message);
    }

    [Fact]
    public async Task Submit_notifies_the_chosen_approver_and_blocks_a_second_request()
    {
        var response = await SubmitAsync(Bgd);

        Assert.Equal(Bgd, response!.Pending!.ApproverUserId);
        Assert.Contains(_db.Notifications, x => x.UserId == Bgd && x.Title == "projectClosure.notice.approval");
        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => SubmitAsync(OtherBgd));
        Assert.Equal("CLOSURE_GATE_ALREADY_OPEN", error.Code);
    }

    [Fact]
    public async Task Only_the_chosen_approver_decides()
    {
        var pending = (await SubmitAsync(Bgd))!.Pending!;

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => DecideAsync(pending, OtherBgd, approve: true));

        Assert.Equal("CLOSURE_NOT_APPROVER", error.Code);
        Assert.Equal(ProjectClosureGateStatus.Pending, _db.ProjectClosureGates.Single().Status);
    }

    [Fact]
    public async Task Approve_sets_the_warranty_deadline_from_the_largest_contract_months()
    {
        _db.Contracts.Add(NewContract("HD-02", months: 24));
        await _db.SaveChangesAsync();
        var pending = (await SubmitAsync(Bgd))!.Pending!;

        var response = await DecideAsync(pending, Bgd, approve: true);

        var today = await DisplaySettings.TodayAsync(_db, default);
        Assert.Equal(today.AddMonths(24), response!.WarrantyEndsOn);
        Assert.False(response.CanSubmit);
        Assert.Contains(_db.Notifications, x => x.UserId == Pm && x.Title == "projectClosure.notice.approved");
    }

    [Fact]
    public async Task A_warranty_of_zero_months_ends_on_the_approval_day_and_is_never_reminded()
    {
        foreach (var contract in _db.Contracts) contract.WarrantyMonths = 0;
        await _db.SaveChangesAsync();
        var pending = (await SubmitAsync(Bgd))!.Pending!;

        await DecideAsync(pending, Bgd, approve: true);

        var gate = _db.ProjectClosureGates.Single();
        Assert.Equal(await DisplaySettings.TodayAsync(_db, default), gate.WarrantyEndsOn);
        Assert.NotNull(gate.WarrantyReminderSentAt);
    }

    [Fact]
    public async Task Submit_queues_one_request_email_to_the_approver_with_the_submitter_in_cc()
    {
        EnableEmails();

        await SubmitAsync(Bgd);

        var row = Assert.Single(_db.ApprovalEmails);
        Assert.Equal(ProjectClosureEmails.Requested, row.TemplateCode);
        Assert.Equal(Bgd, row.ToUserId);
        Assert.Contains($"user{Pm}@nicon.vn", row.CcEmailsJson);
        Assert.Contains("PJ-KN", row.Subject);
        Assert.Contains("Cổng 6", row.Body);
        Assert.Contains($"https://nihome.test/admin/operational-projects/{_projectId}?tab=closure", row.Body);
        Assert.Equal(ApprovalEmail.Pending, row.Status);
    }

    [Fact]
    public async Task Submit_is_refused_when_the_chosen_approver_has_no_email_and_stores_nothing()
    {
        EnableEmails();
        _db.Users.Single(x => x.Id == Bgd).Email = null!;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ApprovalEmailMissingException>(() => SubmitAsync(Bgd));

        Assert.Equal("APPROVAL_EMAIL_MISSING", error.Code);
        Assert.Equal([Bgd], error.People.Select(x => x.UserId));
        Assert.Empty(_db.ProjectClosureGates);
        Assert.Empty(_db.ApprovalEmails);
    }

    [Fact]
    public async Task A_switched_off_request_email_neither_blocks_nor_queues()
    {
        EnableEmails();
        _db.ApprovalEmailTemplates.Single(x => x.Code == ProjectClosureEmails.Requested).Enabled = false;
        _db.Users.Single(x => x.Id == Bgd).Email = null!;
        await _db.SaveChangesAsync();

        Assert.NotNull(await SubmitAsync(Bgd));

        Assert.Empty(_db.ApprovalEmails);
    }

    [Fact]
    public async Task Approving_emails_the_submitter_with_the_approver_and_the_delegate_who_pressed_in_cc()
    {
        EnableEmails();
        var pending = (await SubmitAsync(Bgd))!.Pending!;
        _db.ApprovalEmails.RemoveRange(_db.ApprovalEmails);
        await _db.SaveChangesAsync();

        await _sut.DecideAsync(_projectId, pending.Id,
            new ClosureDecisionRequest { Approve = true, RowVersion = pending.RowVersion }, Bgd, default, actedByUserId: OtherBgd);

        var row = Assert.Single(_db.ApprovalEmails);
        Assert.Equal(ProjectClosureEmails.Approved, row.TemplateCode);
        Assert.Equal(Pm, row.ToUserId);
        Assert.Contains($"user{Bgd}@nicon.vn", row.CcEmailsJson);
        Assert.Contains($"user{OtherBgd}@nicon.vn", row.CcEmailsJson);
        Assert.Contains("Hạn bảo hành đến", WebUtility.HtmlDecode(row.Body));
    }

    [Fact]
    public async Task Returning_emails_the_submitter_the_reason()
    {
        EnableEmails();
        var pending = (await SubmitAsync(Bgd))!.Pending!;
        _db.ApprovalEmails.RemoveRange(_db.ApprovalEmails);
        await _db.SaveChangesAsync();

        await DecideAsync(pending, Bgd, approve: false, note: "Còn một biên bản chưa ký");

        var row = Assert.Single(_db.ApprovalEmails);
        Assert.Equal(ProjectClosureEmails.Returned, row.TemplateCode);
        Assert.Equal(Pm, row.ToUserId);
        Assert.Contains("Còn một biên bản chưa ký", WebUtility.HtmlDecode(row.Body));
    }

    private void EnableEmails()
    {
        _db.ApprovalEmailTemplates.AddRange(ApprovalEmailCatalog.All.Select(d => new ApprovalEmailTemplate
        {
            Code = d.Code,
            SubjectVi = d.DefaultSubject,
            BodyVi = d.DefaultBody,
        }));
        _db.SaveChanges();
    }

    [Fact]
    public async Task Return_needs_a_reason_then_the_manager_submits_again()
    {
        var pending = (await SubmitAsync(Bgd))!.Pending!;

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => DecideAsync(pending, Bgd, approve: false, note: "ok"));
        Assert.Equal("CLOSURE_REASON_REQUIRED", error.Code);
        var returned = await DecideAsync(pending, Bgd, approve: false, note: "Thiếu biên bản khu B");

        Assert.Null(returned!.Pending);
        Assert.True((await _sut.GetAsync(_projectId, ProjectClosureGateKind.HandoverSettlement, Pm, default))!.CanSubmit);
        Assert.Single(returned.History, x => x.Status == "Rejected" && x.DecisionNote == "Thiếu biên bản khu B");
        Assert.NotNull(await SubmitAsync(OtherBgd));
        Assert.Equal(2, _db.ProjectClosureGates.Count());
    }

    [Fact]
    public async Task Approve_is_refused_when_a_condition_broke_after_submitting()
    {
        var pending = (await SubmitAsync(Bgd))!.Pending!;
        _db.HandoverRecords.Single().Status = HandoverStatus.Reopened;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => DecideAsync(pending, Bgd, approve: true));

        Assert.Equal("CLOSURE_CONDITIONS_NOT_MET", error.Code);
    }

    [Fact]
    public async Task A_purchase_contract_opened_after_submitting_blocks_the_approval()
    {
        var pending = (await SubmitAsync(Bgd))!.Pending!;
        await AddPurchaseContractAsync("HDM-01", ContractStatus.InProgress);

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => DecideAsync(pending, Bgd, approve: true));

        Assert.Equal("CLOSURE_CONDITIONS_NOT_MET", error.Code);
        Assert.Equal(ProjectClosureGateStatus.Pending, _db.ProjectClosureGates.Single().Status);
        var state = await _sut.GetAsync(_projectId, ProjectClosureGateKind.HandoverSettlement, Bgd, default);
        Assert.Equal("HDM-01", Assert.Single(state!.Missing).Reference);
    }

    [Fact]
    public async Task A_viewer_without_contract_rights_sees_every_blocker_but_no_contract_number()
    {
        await AddPurchaseContractAsync("HDM-01", ContractStatus.InProgress);
        _projects.Setup(x => x.CompletionBlockersAsync(_projectId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var missing = (await _sut.GetAsync(_projectId, ProjectClosureGateKind.ProjectClose, OtherBgd, default))!.Missing;
        var full = (await _sut.GetAsync(_projectId, ProjectClosureGateKind.ProjectClose, Bgd, default))!.Missing;

        Assert.Equal(full.Select(x => x.Code), missing.Select(x => x.Code));
        Assert.Contains(full, x => x.Reference == "HDM-01");
        Assert.All(missing.Where(x => x.Code == ProjectClosureConditions.ContractNotLiquidated), x =>
        {
            Assert.Null(x.Reference);
            Assert.Null(x.LinkUrl);
        });
    }

    [Fact]
    public async Task Approving_keeps_the_submit_snapshot_and_stores_what_was_checked_at_approval()
    {
        var pending = (await SubmitAsync(Bgd))!.Pending!;
        await AddPurchaseContractAsync("HDM-01", ContractStatus.Settled);

        await DecideAsync(pending, Bgd, approve: true);

        var evidence = JsonNode.Parse(_db.ProjectClosureGates.Single().EvidenceJson)!;
        Assert.Equal(["HD-01"], ContractNumbers(evidence));
        Assert.Equal(["HD-01", "HDM-01"], ContractNumbers(evidence["approval"]!).Order());
        Assert.Contains(ProjectClosureConditions.PurchaseContractNotSettled,
            evidence["approval"]!["checkedItems"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal(1, evidence["readiness"]!["RequiredAsBuiltGroups"]!.GetValue<int>());
        Assert.Equal(1, evidence["approval"]!["readiness"]!["ApprovedAsBuiltGroups"]!.GetValue<int>());
    }

    [Fact]
    public async Task A_returned_request_keeps_only_the_submit_snapshot()
    {
        var pending = (await SubmitAsync(Bgd))!.Pending!;
        var submitted = _db.ProjectClosureGates.Single().EvidenceJson;

        await DecideAsync(pending, Bgd, approve: false, note: "Thiếu biên bản khu B");

        Assert.Equal(submitted, _db.ProjectClosureGates.Single().EvidenceJson);
        Assert.Null(JsonNode.Parse(submitted)!["approval"]);
    }

    [Fact]
    public async Task An_approved_gate_6_stays_passed_when_a_purchase_contract_opens_later()
    {
        var approved = await DecideAsync((await SubmitAsync(Bgd))!.Pending!, Bgd, approve: true);
        await AddPurchaseContractAsync("HDM-01", ContractStatus.InProgress);

        var state = await _sut.GetAsync(_projectId, ProjectClosureGateKind.HandoverSettlement, Pm, default);

        Assert.False(state!.CanSubmit);
        Assert.Equal(approved!.WarrantyEndsOn, state.WarrantyEndsOn);
        Assert.Single(state.History, x => x.Status == "Approved");
        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => SubmitAsync(Bgd));
        Assert.Equal("CLOSURE_GATE_ALREADY_OPEN", error.Code);
    }

    [Fact]
    public async Task A_required_as_built_group_without_an_approved_document_blocks_a_handed_over_project_until_approved()
    {
        // The group was added after this project was handed over.
        var category = new AsBuiltDocumentCategory { Code = AsBuiltCategoryCodes.OperationManual, Name = "Vận hành", IsRequired = true, IsActive = true };
        _db.AsBuiltDocumentCategories.Add(category);
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => SubmitAsync(Bgd));
        Assert.Equal("CLOSURE_CONDITIONS_NOT_MET", error.Code);
        var missing = (await _sut.GetAsync(_projectId, ProjectClosureGateKind.HandoverSettlement, Pm, default))!.Missing;
        Assert.Equal("1/2", Assert.Single(missing).Reference);

        AddApprovedAsBuilt("AB-01", category.Id);
        Assert.NotNull((await SubmitAsync(Bgd))!.Pending);
    }

    [Fact]
    public async Task Archived_handover_and_as_built_records_do_not_meet_gate_6()
    {
        _db.HandoverRecords.Single().ArchivedAt = DateTime.UtcNow;
        _db.AsBuiltDocuments.Single().RemovedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var missing = (await _sut.GetAsync(_projectId, ProjectClosureGateKind.HandoverSettlement, Pm, default))!.Missing;

        Assert.Contains(missing, x => x.Code == ProjectClosureConditions.HandoverMissing);
        Assert.Contains(missing, x => x.Reference == "0/1");
    }

    [Fact]
    public async Task An_archived_approved_acceptance_still_proves_site_work()
    {
        // No construction scope is sold and the handover is archived: only the acceptance is left as proof.
        _db.Contracts.Single().Type = ContractType.Design;
        _db.HandoverRecords.Single().ArchivedAt = DateTime.UtcNow;
        _db.HandoverRecords.Single().Status = HandoverStatus.Cancelled;
        _db.AcceptanceRecords.Add(new AcceptanceRecord
        {
            OperationalProjectId = _projectId,
            AcceptanceCode = "A-001",
            Title = "Móng",
            Status = AcceptanceStatus.Approved,
            ArchivedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();

        var missing = (await _sut.GetAsync(_projectId, ProjectClosureGateKind.HandoverSettlement, Pm, default))!.Missing;

        Assert.DoesNotContain(missing, x => x.Code == ProjectClosureConditions.GateSixNotApplicable);
    }

    [Fact]
    public async Task A_punch_item_opened_after_handover_blocks_the_approval()
    {
        var pending = (await SubmitAsync(Bgd))!.Pending!;
        _db.PunchItems.Add(new PunchItem { OperationalProjectId = _projectId, Status = PunchStatus.Open });
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => DecideAsync(pending, Bgd, approve: true));

        Assert.Equal("CLOSURE_CONDITIONS_NOT_MET", error.Code);
    }

    [Fact]
    public async Task The_evidence_keeps_the_settlement_value_and_the_paid_requests_of_each_contract()
    {
        await AddPurchaseContractAsync("HDM-01", ContractStatus.Settled);
        var contract = _db.Contracts.Single(x => x.ContractNumber == "HDM-01");
        contract.SettlementValue = 1_000;
        _db.PaymentRequests.AddRange(
            new PaymentRequest { Code = "DNTT-01", ContractId = contract.Id, InvoiceAmount = 400, Status = PaymentRequestStatus.Paid },
            new PaymentRequest { Code = "DNTT-02", ContractId = contract.Id, InvoiceAmount = 900, Status = PaymentRequestStatus.Rejected });
        await _db.SaveChangesAsync();

        await SubmitAsync(Bgd);

        var contracts = JsonNode.Parse(_db.ProjectClosureGates.Single().EvidenceJson)!["contracts"]!.AsArray()
            .ToDictionary(x => x!["Number"]!.GetValue<string>(), x => x!.AsObject());
        Assert.Equal(1_000, contracts["HDM-01"]["SettlementValue"]!.GetValue<decimal>());
        Assert.Equal(400, contracts["HDM-01"]["paidRequestTotal"]!.GetValue<decimal>());
        // A sale contract has no payment requests, so it carries no total.
        Assert.False(contracts["HD-01"].ContainsKey("paidRequestTotal"));
    }

    [Fact]
    public async Task A_project_without_construction_cannot_submit_gate_6()
    {
        _db.Contracts.Single().Type = ContractType.Design;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => SubmitAsync(Bgd));

        Assert.Equal("CLOSURE_CONDITIONS_NOT_MET", error.Code);
        Assert.Empty(_db.ProjectClosureGates);
    }

    [Fact]
    public async Task A_pending_request_that_stops_applying_cannot_be_approved_but_can_be_returned()
    {
        var pending = (await SubmitAsync(Bgd))!.Pending!;
        _db.Contracts.Single().Type = ContractType.Design;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ProjectClosureException>(() => DecideAsync(pending, Bgd, approve: true));
        Assert.Equal("CLOSURE_CONDITIONS_NOT_MET", error.Code);
        await DecideAsync(pending, Bgd, approve: false, note: "Dự án không có thi công");

        Assert.Equal(ProjectClosureGateStatus.Rejected, _db.ProjectClosureGates.Single().Status);
    }

    [Fact]
    public async Task Closed_punch_items_and_switched_off_groups_do_not_block()
    {
        _db.PunchItems.AddRange(
            new PunchItem { OperationalProjectId = _projectId, PunchCode = "P-1", Status = PunchStatus.Verified },
            new PunchItem { OperationalProjectId = _projectId, PunchCode = "P-2", Status = PunchStatus.Cancelled });
        _db.AsBuiltDocumentCategories.Add(new AsBuiltDocumentCategory
        {
            Code = AsBuiltCategoryCodes.LegalCompletion,
            Name = "Pháp lý",
            IsRequired = true,
            IsActive = false,
        });
        await _db.SaveChangesAsync();

        Assert.NotNull((await SubmitAsync(Bgd))!.Pending);
    }

    [Fact]
    public async Task Gate_6_is_blocked_when_no_as_built_group_is_required()
    {
        _db.AsBuiltDocumentCategories.Single().IsRequired = false;
        await _db.SaveChangesAsync();

        var missing = (await _sut.GetAsync(_projectId, ProjectClosureGateKind.HandoverSettlement, Pm, default))!.Missing;

        Assert.Equal(ProjectClosureConditions.AsBuiltNotConfigured, Assert.Single(missing).Code);
    }

    private void AddApprovedAsBuilt(string code, int categoryId)
    {
        _db.AsBuiltDocuments.Add(new AsBuiltDocument
        {
            OperationalProjectId = _projectId,
            DocumentCode = code,
            Title = code,
            CategoryId = categoryId,
            Status = AsBuiltStatus.Approved,
        });
        _db.SaveChanges();
    }

    private static IEnumerable<string> ContractNumbers(JsonNode evidence) =>
        evidence["contracts"]!.AsArray().Select(x => x!["Number"]!.GetValue<string>());

    private async Task AddPurchaseContractAsync(string number, ContractStatus status)
    {
        var contract = NewContract(number, months: 0);
        contract.Direction = ContractDirection.Downstream;
        contract.Type = ContractType.Supply;
        contract.Status = status;
        contract.WarrantyMonths = null;
        _db.Contracts.Add(contract);
        await _db.SaveChangesAsync();
    }

    private Task<NihomeBackend.Models.DTOs.Responses.ProjectClosureResponse?> SubmitAsync(int approver) =>
        _sut.SubmitAsync(_projectId, new ClosureSubmitRequest { ApproverUserId = approver }, Pm, default);

    private Task<NihomeBackend.Models.DTOs.Responses.ProjectClosureResponse?> DecideAsync(
        NihomeBackend.Models.DTOs.Responses.ClosureGateRequestResponse pending, int actor, bool approve, string? note = null) =>
        _sut.DecideAsync(_projectId, pending.Id,
            new ClosureDecisionRequest { Approve = approve, Note = note, RowVersion = pending.RowVersion }, actor, default);

    private Contract NewContract(string number, int months) => new()
    {
        ContractNumber = number,
        Direction = ContractDirection.Upstream,
        Type = ContractType.Construction,
        Status = ContractStatus.Settled,
        WarrantyMonths = months,
        OperationalProjectId = _projectId,
        CustomerId = _db.Customers.Select(x => x.Id).First(),
    };

    private void Seed()
    {
        var group = new RoleGroup { Code = "TEST", LabelKey = "rbac.group.test" };
        _db.RoleGroups.Add(group);
        _db.SaveChanges();
        foreach (var id in new[] { Creator, Bgd, Pm, OtherBgd })
            _db.Users.Add(new ApplicationUser
            {
                Id = id,
                PhoneNumber = $"090000000{id}",
                FullName = $"User {id}",
                IsActive = true,
                DepartmentRoleGroupId = group.Id,
                Email = $"user{id}@nicon.vn",
            });
        var customer = new Customer { Name = "Cơ khí Hòa Bình", Type = CustomerType.Company, SourceCode = "referral" };
        var project = new OperationalProject
        {
            Code = "PJ-KN",
            Name = "Nhà xưởng",
            Customer = customer,
            ProjectManagerUserId = Pm,
            CreatedByUserId = Creator,
            Status = OperationalProjectStatus.Active,
        };
        _db.OperationalProjects.Add(project);
        _db.SaveChanges();
        _projectId = project.Id;
        _db.Contracts.Add(NewContract("HD-01", months: 12));
        _db.HandoverRecords.Add(new HandoverRecord
        {
            OperationalProjectId = project.Id,
            HandoverCode = "BG-01",
            Status = HandoverStatus.HandedOver,
        });
        var drawings = new AsBuiltDocumentCategory { Code = AsBuiltCategoryCodes.Drawing, Name = "Bản vẽ", IsRequired = true, IsActive = true };
        _db.AsBuiltDocumentCategories.Add(drawings);
        _db.SaveChanges();
        AddApprovedAsBuilt("AB-00", drawings.Id);
    }
}
