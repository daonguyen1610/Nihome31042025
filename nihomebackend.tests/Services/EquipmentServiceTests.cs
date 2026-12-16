using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>Machines, transfers (BB-09) and repair or calibration requests (PH-13) of issue #524.</summary>
public sealed class EquipmentServiceTests : IDisposable
{
    private const int Keeper = 1, SiteCommander = 2, Buyer = 3, Gone = 4, Website = 5;
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly HashSet<(int User, string Code)> _grants =
    [
        (Keeper, EquipmentRules.ManagePermission), (Keeper, EquipmentRules.TransferPermission),
        (Keeper, EquipmentRules.ConfirmPermission), (Keeper, EquipmentRules.RequestPermission),
        (Keeper, EquipmentRules.ViewPermission), (SiteCommander, EquipmentRules.ViewPermission),
        (SiteCommander, EquipmentRules.ConfirmPermission), (SiteCommander, EquipmentRules.RequestPermission),
        (Buyer, EquipmentRules.ManagePermission), (Buyer, EquipmentRules.HandlePermission),
    ];
    private readonly EquipmentService _equipment;
    private readonly EquipmentTransferService _transfers;
    private readonly EquipmentRequestService _requests;
    private int _siteId;
    private DateOnly _today;

    public EquipmentServiceTests()
    {
        _permissions.Setup(x => x.HasAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int user, string code, CancellationToken _) => _grants.Contains((user, code)));
        _permissions.Setup(x => x.FilterByRolePermissionAsync(
                It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string code, CancellationToken _) =>
                (IReadOnlySet<int>)ids.Where(id => _grants.Contains((id, code))).ToHashSet());
        _equipment = new EquipmentService(_db, _permissions.Object);
        _transfers = new EquipmentTransferService(_db, _permissions.Object, _equipment);
        _requests = new EquipmentRequestService(_db, _permissions.Object, _equipment);
        Seed();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_code_already_used_in_another_letter_case_is_refused()
    {
        await Register("MTC-01");

        var error = await Assert.ThrowsAsync<EquipmentException>(() => Register("mtc-01"));

        Assert.Equal("EQUIPMENT_CODE_DUPLICATE", error.Code);
    }

    [Theory]
    [InlineData(6, false)]
    [InlineData(null, true)]
    public async Task The_cycle_and_the_next_due_day_come_together_or_not_at_all(int? months, bool withDue)
    {
        var error = await Assert.ThrowsAsync<EquipmentException>(() =>
            Register("MTC-02", months, withDue ? _today.AddDays(5) : null));

        Assert.Equal("EQUIPMENT_CYCLE_INCOMPLETE", error.Code);
    }

    [Fact]
    public async Task A_holder_who_is_not_active_or_a_finished_project_is_refused()
    {
        var holder = await Assert.ThrowsAsync<EquipmentException>(() => Register("MTC-03", holder: Gone));
        Assert.Equal("EQUIPMENT_HOLDER_INVALID", holder.Code);

        _db.OperationalProjects.Single().Status = OperationalProjectStatus.Completed;
        await _db.SaveChangesAsync();
        var place = await Assert.ThrowsAsync<EquipmentException>(() => Register("MTC-04", projectId: _siteId));
        Assert.Equal("EQUIPMENT_PLACE_INVALID", place.Code);
    }

    [Fact]
    public async Task A_public_website_account_cannot_hold_a_machine_or_appear_in_the_picker()
    {
        var error = await Assert.ThrowsAsync<EquipmentException>(() => Register("MTC-19", holder: Website));
        Assert.Equal("EQUIPMENT_HOLDER_INVALID", error.Code);

        var people = await _equipment.ListHoldersAsync(default);
        Assert.DoesNotContain(people, x => x.UserId is Website or Gone);
        Assert.Contains(people, x => x.UserId == Keeper);
    }

    [Fact]
    public async Task A_date_before_2000_or_a_missing_done_day_is_refused()
    {
        var date = await Assert.ThrowsAsync<EquipmentException>(() => Register("MTC-20", months: 6, due: new DateOnly(1, 1, 1)));
        Assert.Equal("EQUIPMENT_DATE_INVALID", date.Code);

        var id = await Register("MTC-21", months: 6, due: _today.AddDays(30));
        var rowVersion = CrmConcurrency.Encode(_db.Equipment.Single().RowVersion);
        var done = await Assert.ThrowsAsync<EquipmentException>(() =>
            _equipment.RecordServiceAsync(id, new EquipmentServiceLogRequest { RowVersion = rowVersion }, Keeper, default));
        Assert.Equal("EQUIPMENT_DATE_INVALID", done.Code);
    }

    [Fact]
    public async Task A_transfer_moves_nothing_until_the_chosen_receiver_confirms()
    {
        var id = await Register("MTC-05");

        var detail = (await _transfers.CreateAsync(id, new EquipmentTransferCreateRequest { ToProjectId = _siteId, ConfirmerUserId = SiteCommander }, Keeper, default))!;

        Assert.Null(_db.Equipment.Single().CurrentProjectId);
        Assert.Equal(Keeper, _db.Equipment.Single().HolderUserId);
        Assert.True(detail.Item.HasPendingTransfer);
        Assert.Contains(_db.Notifications, x => x.UserId == SiteCommander && x.Title == "equipment.notice.transferRequested");

        var confirmed = (await _transfers.ConfirmAsync(detail.Transfers.Single().Id,
            new EquipmentTransferConfirmRequest { ConditionOnReceipt = "Chạy tốt", RowVersion = detail.Transfers.Single().RowVersion }, SiteCommander, default))!;

        Assert.Equal(_siteId, _db.Equipment.Single().CurrentProjectId);
        Assert.Equal(SiteCommander, _db.Equipment.Single().HolderUserId);
        Assert.Equal("Chạy tốt", _db.Equipment.Single().Condition);
        Assert.False(confirmed.Item.HasPendingTransfer);
        Assert.Contains(_db.Notifications, x => x.UserId == Keeper && x.Title == "equipment.notice.transferConfirmed");
    }

    [Fact]
    public async Task Only_the_chosen_receiver_confirms_and_never_the_sender()
    {
        var id = await Register("MTC-06");
        var transfer = (await _transfers.CreateAsync(id, new EquipmentTransferCreateRequest { ToProjectId = _siteId, ConfirmerUserId = SiteCommander }, Keeper, default))!.Transfers.Single();
        var body = new EquipmentTransferConfirmRequest { ConditionOnReceipt = "Tốt", RowVersion = transfer.RowVersion };

        foreach (var user in new[] { Keeper, Buyer })
            Assert.Equal("EQUIPMENT_NOT_CONFIRMER", (await Assert.ThrowsAsync<EquipmentException>(() => _transfers.ConfirmAsync(transfer.Id, body, user, default))).Code);
        Assert.Null(_db.Equipment.Single().CurrentProjectId);

        var sender = await Assert.ThrowsAsync<EquipmentException>(() =>
            _transfers.CreateAsync(id, new EquipmentTransferCreateRequest { ToProjectId = _siteId, ConfirmerUserId = Keeper }, Keeper, default));
        Assert.Equal("EQUIPMENT_TRANSFER_PENDING", sender.Code);
    }

    [Fact]
    public async Task The_sender_cannot_name_himself_and_the_receiver_needs_the_confirm_right()
    {
        var id = await Register("MTC-07");

        foreach (var confirmer in new[] { Keeper, Buyer, Gone })
        {
            var error = await Assert.ThrowsAsync<EquipmentException>(() =>
                _transfers.CreateAsync(id, new EquipmentTransferCreateRequest { ToProjectId = _siteId, ConfirmerUserId = confirmer }, Keeper, default));
            Assert.Equal("EQUIPMENT_CONFIRMER_INVALID", error.Code);
        }
    }

    [Fact]
    public async Task A_cancelled_transfer_leaves_the_machine_where_it_was_and_frees_it_for_another_move()
    {
        var id = await Register("MTC-08");
        var transfer = (await _transfers.CreateAsync(id, new EquipmentTransferCreateRequest { ToProjectId = _siteId, ConfirmerUserId = SiteCommander }, Keeper, default))!.Transfers.Single();

        await Assert.ThrowsAsync<EquipmentException>(() => _transfers.CancelAsync(transfer.Id, new EquipmentVersionRequest { RowVersion = transfer.RowVersion }, SiteCommander, default));
        await _transfers.CancelAsync(transfer.Id, new EquipmentVersionRequest { RowVersion = transfer.RowVersion }, Keeper, default);

        Assert.Null(_db.Equipment.Single().CurrentProjectId);
        Assert.NotNull(await _transfers.CreateAsync(id, new EquipmentTransferCreateRequest { ToProjectId = _siteId, ConfirmerUserId = SiteCommander }, Keeper, default));
    }

    [Fact]
    public async Task Calibration_is_only_for_surveying_instruments()
    {
        var machine = await Register("MTC-09");
        var instrument = await Register("TD-01", kind: EquipmentKind.Surveying);

        var error = await Assert.ThrowsAsync<EquipmentException>(() =>
            _requests.CreateAsync(machine, new EquipmentRequestCreateRequest { Kind = EquipmentRequestKind.Calibration, Description = "Hiệu chuẩn" }, SiteCommander, default));
        Assert.Equal("EQUIPMENT_CALIBRATION_NOT_SURVEYING", error.Code);
        Assert.NotNull(await _requests.CreateAsync(instrument, new EquipmentRequestCreateRequest { Kind = EquipmentRequestKind.Calibration, Description = "Hiệu chuẩn" }, SiteCommander, default));
    }

    [Fact]
    public async Task A_repair_runs_from_raised_to_taken_on_to_confirmed_by_the_one_who_raised_it()
    {
        var id = await Register("MTC-10");
        var raised = (await _requests.CreateAsync(id, new EquipmentRequestCreateRequest { Kind = EquipmentRequestKind.Repair, Description = "Không khởi động" }, SiteCommander, default))!;
        Assert.Contains(_db.Notifications, x => x.UserId == Buyer && x.Title == "equipment.notice.requestCreated");
        var request = raised.Requests.Single();

        Assert.Equal("EQUIPMENT_HANDLER_IS_REQUESTER", (await Assert.ThrowsAsync<EquipmentException>(() =>
            _requests.AcceptAsync(request.Id, new EquipmentVersionRequest { RowVersion = request.RowVersion }, SiteCommander, default))).Code);
        var accepted = (await _requests.AcceptAsync(request.Id, new EquipmentVersionRequest { RowVersion = request.RowVersion }, Buyer, default))!;
        Assert.Equal(EquipmentStatus.InService, _db.Equipment.Single().Status);

        var moveWhileRepaired = await Assert.ThrowsAsync<EquipmentException>(() =>
            _transfers.CreateAsync(id, new EquipmentTransferCreateRequest { ToProjectId = _siteId, ConfirmerUserId = SiteCommander }, Keeper, default));
        Assert.Equal("EQUIPMENT_IN_SERVICE", moveWhileRepaired.Code);

        var done = new EquipmentRequestCompleteRequest { ConditionAfter = "Đã thay bugi", RowVersion = accepted.Requests.Single().RowVersion };
        Assert.Equal("EQUIPMENT_NOT_REQUESTER", (await Assert.ThrowsAsync<EquipmentException>(() => _requests.CompleteAsync(request.Id, done, Buyer, default))).Code);
        await _requests.CompleteAsync(request.Id, done, SiteCommander, default);

        Assert.Equal(EquipmentStatus.Active, _db.Equipment.Single().Status);
        Assert.Equal("Đã thay bugi", _db.Equipment.Single().Condition);
        Assert.Contains(_db.Notifications, x => x.UserId == Buyer && x.Title == "equipment.notice.requestDone");
    }

    [Fact]
    public async Task A_finished_calibration_is_logged_and_the_next_due_day_follows_the_cycle()
    {
        var id = await Register("TD-02", months: 12, due: _today.AddDays(-3), kind: EquipmentKind.Surveying);
        var request = (await _requests.CreateAsync(id, new EquipmentRequestCreateRequest { Kind = EquipmentRequestKind.Calibration, Description = "Hiệu chuẩn máy toàn đạc" }, SiteCommander, default))!.Requests.Single();
        var accepted = (await _requests.AcceptAsync(request.Id, new EquipmentVersionRequest { RowVersion = request.RowVersion }, Buyer, default))!.Requests.Single();

        await _requests.CompleteAsync(request.Id, new EquipmentRequestCompleteRequest { ConditionAfter = "Đạt", RowVersion = accepted.RowVersion }, SiteCommander, default);

        Assert.Equal(_today.AddMonths(12), _db.Equipment.Single().NextServiceDueOn);
        var log = _db.EquipmentServiceLogs.Single();
        Assert.Equal((EquipmentServiceKind.Calibration, _today, request.Id), (log.Kind, log.DoneOn, log.RequestId));
    }

    [Fact]
    public async Task Cancelling_a_request_in_progress_puts_the_machine_back_in_use()
    {
        var id = await Register("MTC-11");
        var request = (await _requests.CreateAsync(id, new EquipmentRequestCreateRequest { Kind = EquipmentRequestKind.Repair, Description = "Rò dầu" }, SiteCommander, default))!.Requests.Single();
        var accepted = (await _requests.AcceptAsync(request.Id, new EquipmentVersionRequest { RowVersion = request.RowVersion }, Buyer, default))!.Requests.Single();

        await _requests.CancelAsync(request.Id, new EquipmentVersionRequest { RowVersion = accepted.RowVersion }, SiteCommander, default);

        Assert.Equal(EquipmentStatus.Active, _db.Equipment.Single().Status);
        Assert.Contains(_db.Notifications, x => x.UserId == Buyer && x.Title == "equipment.notice.requestCancelled");
    }

    [Fact]
    public async Task A_machine_with_a_waiting_transfer_or_an_open_request_takes_no_second_paper()
    {
        var id = await Register("MTC-12");
        await _requests.CreateAsync(id, new EquipmentRequestCreateRequest { Kind = EquipmentRequestKind.Repair, Description = "Hỏng" }, SiteCommander, default);

        Assert.Equal("EQUIPMENT_REQUEST_OPEN", (await Assert.ThrowsAsync<EquipmentException>(() =>
            _transfers.CreateAsync(id, new EquipmentTransferCreateRequest { ToProjectId = _siteId, ConfirmerUserId = SiteCommander }, Keeper, default))).Code);
        Assert.Equal("EQUIPMENT_REQUEST_OPEN", (await Assert.ThrowsAsync<EquipmentException>(() =>
            _requests.CreateAsync(id, new EquipmentRequestCreateRequest { Kind = EquipmentRequestKind.Repair, Description = "Lại hỏng" }, SiteCommander, default))).Code);
    }

    [Fact]
    public async Task Finished_maintenance_sets_the_next_due_day_and_a_future_day_is_refused()
    {
        var id = await Register("MTC-13", months: 6, due: _today.AddDays(2));
        var rowVersion = CrmConcurrency.Encode(_db.Equipment.Single().RowVersion);

        var detail = (await _equipment.RecordServiceAsync(id, new EquipmentServiceLogRequest { DoneOn = _today.AddDays(-1), RowVersion = rowVersion }, Keeper, default))!;

        Assert.Equal(_today.AddDays(-1).AddMonths(6), detail.Item.NextServiceDueOn);
        Assert.Single(detail.ServiceLogs);
        var future = await Assert.ThrowsAsync<EquipmentException>(() =>
            _equipment.RecordServiceAsync(id, new EquipmentServiceLogRequest { DoneOn = _today.AddDays(1), RowVersion = detail.Item.RowVersion }, Keeper, default));
        Assert.Equal("EQUIPMENT_DATE_INVALID", future.Code);
    }

    [Fact]
    public async Task Stopping_use_waits_for_open_papers_and_the_machine_is_never_deleted()
    {
        var id = await Register("MTC-14");
        await _transfers.CreateAsync(id, new EquipmentTransferCreateRequest { ToProjectId = _siteId, ConfirmerUserId = SiteCommander }, Keeper, default);
        var version = new EquipmentVersionRequest { RowVersion = CrmConcurrency.Encode(_db.Equipment.Single().RowVersion) };

        Assert.Equal("EQUIPMENT_HAS_OPEN_DOCUMENT", (await Assert.ThrowsAsync<EquipmentException>(() => _equipment.RetireAsync(id, version, Keeper, default))).Code);

        _db.EquipmentTransfers.Single().Status = EquipmentTransferStatus.Cancelled;
        await _db.SaveChangesAsync();
        var retired = (await _equipment.RetireAsync(id, version, Keeper, default))!;
        Assert.Equal("Retired", retired.Item.Status);
        Assert.Equal("EQUIPMENT_RETIRED", (await Assert.ThrowsAsync<EquipmentException>(() =>
            _transfers.CreateAsync(id, new EquipmentTransferCreateRequest { ToProjectId = _siteId, ConfirmerUserId = SiteCommander }, Keeper, default))).Code);

        var back = (await _equipment.ReactivateAsync(id, new EquipmentVersionRequest { RowVersion = retired.Item.RowVersion }, Keeper, default))!;
        Assert.Equal("Active", back.Item.Status);
    }

    [Fact]
    public async Task The_list_filters_by_place_and_by_overdue_and_counts_overdue_calibration()
    {
        await Register("MTC-15");
        await Register("TD-03", due: _today.AddDays(-1), months: 6, kind: EquipmentKind.Surveying, projectId: _siteId);
        await Register("MTC-16", due: _today.AddDays(30), months: 6);

        var atCompany = await _equipment.ListAsync(new EquipmentListParams { AtCompany = true }, default);
        var overdue = await _equipment.ListAsync(new EquipmentListParams { Overdue = true }, default);
        var onSite = await _equipment.ListAsync(new EquipmentListParams { ProjectId = _siteId }, default);

        Assert.Equal(["MTC-15", "MTC-16"], atCompany.Items.Select(x => x.Code));
        Assert.Equal(["TD-03"], overdue.Items.Select(x => x.Code));
        Assert.Equal(["TD-03"], onSite.Items.Select(x => x.Code));
        Assert.Equal((1, 1), (overdue.OverdueCount, overdue.OverdueCalibrationCount));
    }

    [Fact]
    public async Task A_receiver_cannot_confirm_a_move_into_a_project_that_finished_while_it_waited()
    {
        var id = await Register("MTC-17");
        var transfer = (await _transfers.CreateAsync(id, new EquipmentTransferCreateRequest { ToProjectId = _siteId, ConfirmerUserId = SiteCommander }, Keeper, default))!.Transfers.Single();
        _db.OperationalProjects.Single().Status = OperationalProjectStatus.Completed;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<EquipmentException>(() => _transfers.ConfirmAsync(transfer.Id,
            new EquipmentTransferConfirmRequest { ConditionOnReceipt = "Tốt", RowVersion = transfer.RowVersion }, SiteCommander, default));

        Assert.Equal("EQUIPMENT_TRANSFER_PLACE_CLOSED", error.Code);
        Assert.Null(_db.Equipment.Single().CurrentProjectId);
    }

    [Fact]
    public async Task A_machine_can_be_sent_back_to_the_company_warehouse()
    {
        var id = await Register("MTC-21", projectId: _siteId);
        var transfer = (await _transfers.CreateAsync(id, new EquipmentTransferCreateRequest { ConfirmerUserId = SiteCommander }, Keeper, default))!.Transfers.Single();

        await _transfers.ConfirmAsync(transfer.Id, new EquipmentTransferConfirmRequest { ConditionOnReceipt = "Tốt", RowVersion = transfer.RowVersion }, SiteCommander, default);

        Assert.Null(_db.Equipment.Single().CurrentProjectId);
        Assert.Equal(SiteCommander, _db.Equipment.Single().HolderUserId);
    }

    [Fact]
    public async Task A_receiver_who_lost_the_confirm_right_cannot_confirm()
    {
        var id = await Register("MTC-22");
        var transfer = (await _transfers.CreateAsync(id, new EquipmentTransferCreateRequest { ToProjectId = _siteId, ConfirmerUserId = SiteCommander }, Keeper, default))!.Transfers.Single();
        _grants.Remove((SiteCommander, EquipmentRules.ConfirmPermission));

        var error = await Assert.ThrowsAsync<EquipmentException>(() => _transfers.ConfirmAsync(transfer.Id,
            new EquipmentTransferConfirmRequest { ConditionOnReceipt = "Tốt", RowVersion = transfer.RowVersion }, SiteCommander, default));

        Assert.Equal("EQUIPMENT_NOT_CONFIRMER", error.Code);
    }

    [Fact]
    public async Task A_back_dated_entry_is_kept_in_the_history_but_does_not_pull_the_due_day_back()
    {
        var id = await Register("MTC-18", months: 6, due: _today.AddDays(2));
        var first = (await _equipment.RecordServiceAsync(id, new EquipmentServiceLogRequest { DoneOn = _today, RowVersion = CrmConcurrency.Encode(_db.Equipment.Single().RowVersion) }, Keeper, default))!;

        var second = (await _equipment.RecordServiceAsync(id, new EquipmentServiceLogRequest { DoneOn = _today.AddMonths(-3), RowVersion = first.Item.RowVersion }, Keeper, default))!;

        Assert.Equal(_today.AddMonths(6), second.Item.NextServiceDueOn);
        Assert.Equal(2, second.ServiceLogs.Count);
    }

    [Fact]
    public async Task With_no_earlier_entry_an_old_service_does_not_bring_the_typed_due_day_forward()
    {
        var typed = _today.AddMonths(6);
        var id = await Register("MTC-19", months: 12, due: typed);

        var detail = (await _equipment.RecordServiceAsync(id, new EquipmentServiceLogRequest { DoneOn = _today.AddMonths(-20), RowVersion = CrmConcurrency.Encode(_db.Equipment.Single().RowVersion) }, Keeper, default))!;

        Assert.Equal(typed, detail.Item.NextServiceDueOn);
        Assert.Single(detail.ServiceLogs);
    }

    [Fact]
    public async Task A_person_who_cannot_open_the_page_cannot_be_picked_to_confirm()
    {
        _grants.Remove((SiteCommander, EquipmentRules.ViewPermission));
        var id = await Register("MTC-20");

        Assert.DoesNotContain(await _equipment.ListConfirmersAsync(Buyer, default), x => x.UserId == SiteCommander);
        var error = await Assert.ThrowsAsync<EquipmentException>(() =>
            _transfers.CreateAsync(id, new EquipmentTransferCreateRequest { ToProjectId = _siteId, ConfirmerUserId = SiteCommander }, Keeper, default));
        Assert.Equal("EQUIPMENT_CONFIRMER_INVALID", error.Code);
    }

    [Fact]
    public async Task The_kind_cannot_change_while_a_request_is_open()
    {
        var id = await Register("TD-04", kind: EquipmentKind.Surveying);
        await _requests.CreateAsync(id, new EquipmentRequestCreateRequest { Kind = EquipmentRequestKind.Calibration, Description = "Hiệu chuẩn" }, SiteCommander, default);

        var error = await Assert.ThrowsAsync<EquipmentException>(() => _equipment.UpdateAsync(id, new EquipmentUpdateRequest
        {
            Code = "TD-04",
            Name = "Thiết bị TD-04",
            Kind = EquipmentKind.Machinery,
            HolderUserId = Keeper,
            RowVersion = CrmConcurrency.Encode(_db.Equipment.Single().RowVersion),
        }, Keeper, default));

        Assert.Equal("EQUIPMENT_REQUEST_OPEN", error.Code);
    }

    [Fact]
    public async Task The_calibration_log_keeps_the_condition_written_at_the_end_so_a_long_description_never_overflows_it()
    {
        var id = await Register("TD-05", months: 12, due: _today.AddDays(-1), kind: EquipmentKind.Surveying);
        var request = (await _requests.CreateAsync(id, new EquipmentRequestCreateRequest { Kind = EquipmentRequestKind.Calibration, Description = new string('a', 1000) }, SiteCommander, default))!.Requests.Single();
        var accepted = (await _requests.AcceptAsync(request.Id, new EquipmentVersionRequest { RowVersion = request.RowVersion }, Buyer, default))!.Requests.Single();

        await _requests.CompleteAsync(request.Id, new EquipmentRequestCompleteRequest { ConditionAfter = "Đạt", RowVersion = accepted.RowVersion }, SiteCommander, default);

        Assert.Equal("Đạt", _db.EquipmentServiceLogs.Single().Note);
    }

    [Fact]
    public async Task A_code_that_is_too_short_after_trimming_is_refused()
    {
        var error = await Assert.ThrowsAsync<EquipmentException>(() => Register(" A "));

        Assert.Equal("EQUIPMENT_CODE_INVALID", error.Code);
    }

    [Fact]
    public async Task A_request_cannot_be_taken_on_while_a_transfer_waits_and_a_move_cannot_be_confirmed_while_a_request_is_open()
    {
        var id = await Register("MTC-22");
        var request = (await _requests.CreateAsync(id, new EquipmentRequestCreateRequest { Kind = EquipmentRequestKind.Repair, Description = "Hỏng" }, SiteCommander, default))!.Requests.Single();
        _db.EquipmentTransfers.Add(new EquipmentTransfer { EquipmentId = id, ToProjectId = _siteId, ConfirmerUserId = SiteCommander, CreatedByUserId = Keeper });
        await _db.SaveChangesAsync();

        var accept = await Assert.ThrowsAsync<EquipmentException>(() =>
            _requests.AcceptAsync(request.Id, new EquipmentVersionRequest { RowVersion = request.RowVersion }, Buyer, default));
        Assert.Equal("EQUIPMENT_STATE_INVALID", accept.Code);

        var transfer = _db.EquipmentTransfers.Single();
        var confirm = await Assert.ThrowsAsync<EquipmentException>(() => _transfers.ConfirmAsync(transfer.Id,
            new EquipmentTransferConfirmRequest { ConditionOnReceipt = "Tốt", RowVersion = CrmConcurrency.Encode(transfer.RowVersion) }, SiteCommander, default));
        Assert.Equal("EQUIPMENT_REQUEST_OPEN", confirm.Code);
    }

    private async Task<int> Register(
        string code, int? months = null, DateOnly? due = null, EquipmentKind kind = EquipmentKind.Machinery, int holder = Keeper, int? projectId = null)
    {
        var detail = await _equipment.CreateAsync(new EquipmentCreateRequest
        {
            Code = code,
            Name = $"Thiết bị {code}",
            Kind = kind,
            HolderUserId = holder,
            ProjectId = projectId,
            ServiceCycleMonths = months,
            NextServiceDueOn = due,
        }, Keeper, default);
        return detail.Item.Id;
    }

    private void Seed()
    {
        if (!_db.SiteSettings.Any()) _db.SiteSettings.Add(new SiteSettings());
        foreach (var id in new[] { Keeper, SiteCommander, Buyer, Gone, Website })
            _db.Users.Add(new ApplicationUser
            {
                Id = id,
                Role = id == Website ? UserRole.USER : UserRole.ADMIN,
                PhoneNumber = $"090000000{id}",
                FullName = $"User {id}",
                IsActive = id != Gone,
                Email = $"user{id}@nicon.vn",
            });
        var project = new OperationalProject
        {
            Code = "PJ-TB",
            Name = "Nhà máy",
            Customer = new Customer { Name = "Cơ khí Hòa Bình", Type = CustomerType.Company, SourceCode = "referral" },
            Status = OperationalProjectStatus.Active,
        };
        _db.OperationalProjects.Add(project);
        _db.SaveChanges();
        _siteId = project.Id;
        _today = DisplaySettings.TodayAsync(_db, default).GetAwaiter().GetResult();
    }
}
