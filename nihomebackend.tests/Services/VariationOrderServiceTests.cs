using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>NICON PH-05 / M-10: CHT/QS lập → Phòng CM kiểm tra → PM ≤ B, BGĐ > B; approval updates BOQ and contract.</summary>
public sealed class VariationOrderServiceTests : IDisposable
{
    private const int Qs = 1, Cm = 2, Pm = 3, Board = 4, OtherPm = 5;
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly VariationOrderService _sut;
    private int _projectId, _contractId, _concreteLineId, _steelLineId;

    public VariationOrderServiceTests()
    {
        _permissions.Setup(x => x.HasAsync(Board, "construction.variation-orders.approve-over-limit", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _sut = new VariationOrderService(_db, _permissions.Object, NullLogger<VariationOrderService>.Instance);
        Seed();
    }

    public void Dispose() => _db.Dispose();

    // BMA lines keep the file's Thành tiền, which can differ from quantity x price, and the extra columns (#643).
    [Fact]
    public async Task ApprovalCopy_KeepsTheAmountAndDetailOfALineTheVoDoesNotTouch_AndRecomputesTheOneItChanges()
    {
        await SetLimitAsync(100_000_000m);
        var steel = await _db.ProjectBoqLines.SingleAsync(x => x.Id == _steelLineId);
        steel.Amount = 39_999_000m;
        steel.ApplyDetail(new BoqLineDetail("DM-7", "Hòa Phát", null, null, true, null, null, null, null, null, null, null));
        await _db.SaveChangesAsync();
        var vo = await _sut.CreateAsync(_projectId, Draft(new VariationOrderLineRequest { ProjectBoqLineId = _concreteLineId, QuantityDelta = 5m }), Qs, default);
        vo = (await _sut.SubmitAsync(_projectId, vo.Id, vo.RowVersion, Qs, default))!;
        vo = (await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default))!;
        vo = (await _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Pm, default))!;

        var revision = await _db.ProjectBoqRevisions.Include(x => x.Lines).SingleAsync(x => x.Id == vo.ResultBoqRevisionId);

        var copiedSteel = revision.Lines.Single(x => x.ItemCode == "STEEL");
        Assert.Equal(39_999_000m, copiedSteel.Amount);
        Assert.Equal("Hòa Phát", copiedSteel.Detail!.Brand);
        Assert.Equal(15m * 1_000_000m, revision.Lines.Single(x => x.ItemCode == "CONCRETE").Amount);
    }

    [Fact]
    public async Task WithinLimitB_PmApproves_AndApprovalWritesAppendixAndNewBoq()
    {
        await SetLimitAsync(100_000_000m);
        var vo = await _sut.CreateAsync(_projectId, Draft(
            new VariationOrderLineRequest { ProjectBoqLineId = _concreteLineId, QuantityDelta = 5m },
            new VariationOrderLineRequest { ItemCode = "drain-01", Description = "Rãnh thoát nước", Unit = "m", QuantityDelta = 20m, UnitPrice = 300_000m }), Qs, default);
        Assert.Equal("VO-01", vo.Code);
        Assert.Equal(5m * 1_000_000m + 20m * 300_000m, vo.TotalAmount);

        vo = (await _sut.SubmitAsync(_projectId, vo.Id, vo.RowVersion, Qs, default))!;
        vo = (await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default))!;
        Assert.Equal("Checked", vo.Status);
        Assert.False(vo.RequiresBoardApproval);
        vo = (await _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Pm, default))!;

        Assert.Equal("Approved", vo.Status);
        var appendix = await _db.ContractAppendices.SingleAsync(x => x.Id == vo.ContractAppendixId);
        Assert.Equal(ContractAppendixStatus.Submitted, appendix.Status);
        Assert.Equal(vo.TotalAmount, appendix.ValueDelta);
        var revision = await _db.ProjectBoqRevisions.Include(x => x.Lines).SingleAsync(x => x.Id == vo.ResultBoqRevisionId);
        Assert.Equal(ProjectBoqRevisionStatus.Approved, revision.Status);
        Assert.Equal(2, revision.RevisionNumber);
        Assert.Equal(appendix.Id, revision.SourceContractAppendixId);
        Assert.Equal(15m, revision.Lines.Single(x => x.ItemCode == "CONCRETE").ApprovedQuantity);
        Assert.Equal(20m, revision.Lines.Single(x => x.ItemCode == "DRAIN-01").ApprovedQuantity);
        // The new revision is what material requests are now checked against.
        var references = await _sut.GetReferencesAsync(_projectId, default);
        Assert.Equal(revision.Id, references.BoqRevisionId);
    }

    [Fact]
    public async Task WithinLimitB_OnlyThePmOfTheProjectOrTheBoardApproves()
    {
        await SetLimitAsync(100_000_000m);
        var vo = await SubmittedAsync();
        vo = (await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default))!;

        var other = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), OtherPm, default));
        Assert.Contains("PM của dự án", other.Message);
        vo = (await _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Board, default))!;
        Assert.Equal("Approved", vo.Status);
        Assert.Equal(Pm, (await _sut.GetReferencesAsync(_projectId, default)).ProjectManagerUserId);
    }

    [Fact]
    public async Task InternalVo_UpdatesTheBoq_WithoutAContractAppendix()
    {
        // QT-05 step 10: a design or tender BOQ error is a cost to NICON, not a price change for the client.
        await SetLimitAsync(100_000_000m);
        var request = Draft(new VariationOrderLineRequest { ProjectBoqLineId = _concreteLineId, QuantityDelta = 3m });
        request.ChangesContractPrice = false;
        var vo = await _sut.CreateAsync(_projectId, request, Qs, default);
        vo = (await _sut.SubmitAsync(_projectId, vo.Id, vo.RowVersion, Qs, default))!;
        vo = (await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default))!;
        vo = (await _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Pm, default))!;

        Assert.Equal("Approved", vo.Status);
        Assert.False(vo.ChangesContractPrice);
        Assert.Null(vo.ContractAppendixId);
        Assert.Empty(await _db.ContractAppendices.ToListAsync());
        var revision = await _db.ProjectBoqRevisions.Include(x => x.Lines).SingleAsync(x => x.Id == vo.ResultBoqRevisionId);
        Assert.Null(revision.SourceContractAppendixId);
        Assert.Equal(13m, revision.Lines.Single(x => x.ItemCode == "CONCRETE").ApprovedQuantity);
    }

    [Fact]
    public async Task NoLimitConfigured_OnlyTheBoardApproves()
    {
        var vo = await SubmittedAsync();
        vo = (await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default))!;
        Assert.True(vo.RequiresBoardApproval);

        var pm = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Pm, default));
        Assert.Equal("BOARD_APPROVAL_LIMIT_UNSET", pm.Code);
        vo = (await _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Board, default))!;
        Assert.Equal("Approved", vo.Status);
    }

    [Fact]
    public async Task AboveLimitB_GoesToTheBoard()
    {
        await SetLimitAsync(1_000_000m);
        var vo = await SubmittedAsync();
        vo = (await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default))!;
        Assert.True(vo.RequiresBoardApproval);
        Assert.Equal(1_000_000m, vo.ApprovalLimit);
    }

    // 007 FR-017: B is compared with the sum of absolute line amounts; BOQ and appendix keep the sign.
    [Fact]
    public async Task OppositeLines_AddUpForLimitB_WhileTheBoqAndAppendixKeepTheSign()
    {
        await SetLimitAsync(1_000_000_000m);
        var vo = await CheckedAsync(PricedDraft(reduction: 500_000_000m, increase: 600_000_000m));

        Assert.True(vo.RequiresBoardApproval);
        Assert.Equal((1_100_000_000m, 100_000_000m), (vo.GrossAbsoluteAmount, vo.TotalAmount));
        var pm = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Pm, default));
        Assert.Equal("BOARD_APPROVAL_LIMIT_EXCEEDED", pm.Code);
        vo = (await _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Board, default))!;

        Assert.Equal(100_000_000m, (await _db.ContractAppendices.SingleAsync(x => x.Id == vo.ContractAppendixId)).ValueDelta);
        var revision = await _db.ProjectBoqRevisions.Include(x => x.Lines).SingleAsync(x => x.Id == vo.ResultBoqRevisionId);
        Assert.Equal(9m, revision.Lines.Single(x => x.ItemCode == "CONCRETE").ApprovedQuantity);
        Assert.Equal(3m, revision.Lines.Single(x => x.ItemCode == "STEEL").ApprovedQuantity);
    }

    // Amounts in million VND; a null limit is a blank B.
    [Theory]
    [InlineData(1000, 400, 600, false)]
    [InlineData(1000, 500, 500, false)]
    [InlineData(999, 500, 500, true)]
    [InlineData(1000, 981, 20, true)]
    [InlineData(null, 500, 500, true)]
    [InlineData(null, 1, 20, true)]
    public async Task LimitB_IsComparedWithTheGrossAbsoluteAmount(int? limit, int reduction, int increase, bool board)
    {
        if (limit is { } value) await SetLimitAsync(value * 1_000_000m);

        var vo = await CheckedAsync(PricedDraft(reduction * 1_000_000m, increase * 1_000_000m));

        Assert.Equal(board, vo.RequiresBoardApproval);
        Assert.Equal((reduction + increase) * 1_000_000m, vo.GrossAbsoluteAmount);
        Assert.Equal((increase - reduction) * 1_000_000m, vo.TotalAmount);
    }

    // 007 FR-054: the BOQ takes its own price, so a lower client price cannot pull the VO under B.
    [Theory]
    [InlineData(0, 40_000_000)]
    [InlineData(1, 40_000_000)]
    [InlineData(20_000_000, 40_000_000)]
    [InlineData(25_000_000, 50_000_000)]
    public async Task LimitB_UsesTheLargerOfTheClientValueAndTheBoqValue(int clientPrice, int compared)
    {
        await SetLimitAsync(30_000_000m);

        var vo = await CheckedAsync(Draft(new VariationOrderLineRequest
        {
            ProjectBoqLineId = _steelLineId,
            QuantityDelta = 2m,
            UnitPrice = clientPrice,
        }));

        Assert.True(vo.RequiresBoardApproval);
        Assert.Equal((decimal)compared, vo.GrossAbsoluteAmount);
        Assert.Equal(2m * clientPrice, vo.TotalAmount);
        Assert.Equal(40_000_000m, vo.Lines.Single().BoqAmount);
        vo = (await _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Board, default))!;
        var revision = await _db.ProjectBoqRevisions.Include(x => x.Lines).SingleAsync(x => x.Id == vo.ResultBoqRevisionId);
        Assert.Equal(80_000_000m, revision.Lines.Single(x => x.ItemCode == "STEEL").Amount);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(20_000_000, true)]
    [InlineData(0, false)]
    [InlineData(25_000_000, false)]
    public async Task InternalVo_KeepsTheBoqPrice(int? price, bool accepted)
    {
        var request = Draft(new VariationOrderLineRequest
        {
            ProjectBoqLineId = _steelLineId,
            QuantityDelta = 1m,
            UnitPrice = price,
        });
        request.ChangesContractPrice = false;
        Task<NihomeBackend.Models.DTOs.Responses.VariationOrderResponse> Create() =>
            _sut.CreateAsync(_projectId, request, Qs, default);

        if (accepted)
        {
            Assert.Equal(20_000_000m, (await Create()).Lines.Single().UnitPrice);
            return;
        }
        var error = await Assert.ThrowsAsync<ConstructionOperationException>(Create);
        AssertPriceError("VO_BOQ_PRICE_LOCKED", "STEEL", error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnItemWithoutABoqPrice_NeedsAPriceAboveZero(bool changesContractPrice)
    {
        var steel = await _db.ProjectBoqLines.SingleAsync(x => x.Id == _steelLineId);
        steel.BudgetUnitPrice = 0m;
        steel.Amount = 0m;
        steel.PriceMissing = true;
        await _db.SaveChangesAsync();
        VariationOrderUpsertRequest Request(decimal? price)
        {
            var request = Draft(new VariationOrderLineRequest
            {
                ProjectBoqLineId = _steelLineId,
                QuantityDelta = 1m,
                UnitPrice = price,
            });
            request.ChangesContractPrice = changesContractPrice;
            return request;
        }

        foreach (var price in new decimal?[] { null, 0m, 0.00001m })
        {
            var error = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
                _sut.CreateAsync(_projectId, Request(price), Qs, default));
            AssertPriceError("VO_BOQ_PRICE_MISSING", "STEEL", error);
        }
        var vo = await _sut.CreateAsync(_projectId, Request(19_000_000m), Qs, default);
        Assert.Equal(19_000_000m, vo.GrossAbsoluteAmount);
    }

    // The column keeps four decimals, so 0.00001 would be stored as 0.
    [Fact]
    public async Task NewItem_NeedsAPriceThatIsStoredAboveZero()
    {
        foreach (var price in new decimal?[] { null, 0m, 0.00001m })
        {
            var error = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
                _sut.CreateAsync(_projectId, Draft(Gate(price)), Qs, default));
            AssertPriceError("VO_NEW_ITEM_PRICE_REQUIRED", "GATE", error);
        }
        var vo = await _sut.CreateAsync(_projectId, Draft(Gate(0.00005m)), Qs, default);
        Assert.Equal(0.0001m, vo.Lines.Single().UnitPrice);
    }

    [Fact]
    public async Task LimitB_LegacyNewItem_UsesTheIncreaseWrittenToTheBoq()
    {
        await SetLimitAsync(1_000_001m);
        var gate = Gate(50.0001m);
        gate.QuantityDelta = 20_000m;
        var vo = await _sut.CreateAsync(_projectId, Draft(gate), Qs, default);
        // The old VO used 50.00005 before the database rounded the price to 50.0001.
        var stored = await _db.VariationOrders.Include(x => x.Lines).SingleAsync(x => x.Id == vo.Id);
        stored.TotalAmount = stored.Lines.Single().Amount = 1_000_001m;
        await _db.SaveChangesAsync();

        vo = (await _sut.SubmitAsync(_projectId, vo.Id, vo.RowVersion, Qs, default))!;
        vo = (await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default))!;

        Assert.True(vo.RequiresBoardApproval);
        Assert.Equal(1_000_001m, vo.TotalAmount);
        Assert.Equal(1_000_002m, vo.GrossAbsoluteAmount);
        Assert.Equal(1_000_002m, vo.Lines.Single().BoqAmount);
        vo = (await _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Board, default))!;
        var added = await _db.ProjectBoqLines.SingleAsync(x => x.ProjectBoqRevisionId == vo.ResultBoqRevisionId && x.ItemCode == "GATE");
        Assert.Equal(1_000_002m, added.Amount);
    }

    [Fact]
    public async Task Submit_RejectsANegativeStoredClientPriceEvenOnAPricedBoqItem()
    {
        var vo = await _sut.CreateAsync(_projectId, Draft(new VariationOrderLineRequest
        {
            ProjectBoqLineId = _steelLineId,
            QuantityDelta = 1m,
        }), Qs, default);
        var stored = await _db.VariationOrders.Include(x => x.Lines).SingleAsync(x => x.Id == vo.Id);
        stored.Lines.Single().UnitPrice = -1m;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.SubmitAsync(_projectId, vo.Id, vo.RowVersion, Qs, default));
        AssertPriceError("VO_NEGATIVE_PRICE", "STEEL", error);
    }

    // 007 FR-054: a VO saved before the price rule cannot pass a later step, and sending it back stays open.
    [Theory]
    [InlineData(VariationOrderStatus.Draft, 0)]
    [InlineData(VariationOrderStatus.Submitted, 0)]
    [InlineData(VariationOrderStatus.Checked, 0)]
    [InlineData(VariationOrderStatus.Checked, -1)]
    public async Task ANonPositivePriceStoredBeforeTheRule_StopsTheNextStep(VariationOrderStatus status, int price)
    {
        await SetLimitAsync(100_000_000m);
        var vo = await _sut.CreateAsync(_projectId, Draft(Gate(5_000_000m)), Qs, default);
        if (status != VariationOrderStatus.Draft)
            vo = (await _sut.SubmitAsync(_projectId, vo.Id, vo.RowVersion, Qs, default))!;
        if (status == VariationOrderStatus.Checked)
            vo = (await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default))!;
        var stored = await _db.VariationOrders.Include(x => x.Lines).SingleAsync(x => x.Id == vo.Id);
        stored.Lines.Single().UnitPrice = price;
        stored.Lines.Single().Amount = 0m;
        stored.TotalAmount = 0m;
        await _db.SaveChangesAsync();
        Task<NihomeBackend.Models.DTOs.Responses.VariationOrderResponse?> Next(VariationOrderDecisionRequest decision) => status switch
        {
            VariationOrderStatus.Draft => _sut.SubmitAsync(_projectId, vo.Id, vo.RowVersion, Qs, default),
            VariationOrderStatus.Submitted => _sut.CheckAsync(_projectId, vo.Id, decision, Cm, default),
            _ => _sut.DecideAsync(_projectId, vo.Id, decision, Pm, default),
        };

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(() => Next(Decision(true, vo.RowVersion)));

        Assert.Equal("VO_NEW_ITEM_PRICE_REQUIRED", error.Code);
        Assert.Equal(status, (await _db.VariationOrders.AsNoTracking().SingleAsync(x => x.Id == vo.Id)).Status);
        if (status == VariationOrderStatus.Draft) return;
        var returned = await Next(new() { Approved = false, Reason = "Thiếu đơn giá", RowVersion = vo.RowVersion });
        Assert.Equal("Returned", returned!.Status);
    }

    // #909: approval recomputes the whole changed line, so a file amount below quantity × price adds to what B sees.
    [Theory]
    [InlineData(10_000_000, 5_000_000, false)]
    [InlineData(4_000_000, 11_000_000, true)]
    public async Task LimitB_UsesTheAmountTheNewBoqRevisionReallyAdds(int fileAmount, int boqAmount, bool board)
    {
        await SetLimitAsync(10_000_000m);
        var concrete = await _db.ProjectBoqLines.SingleAsync(x => x.Id == _concreteLineId);
        concrete.Amount = fileAmount;
        await _db.SaveChangesAsync();

        var vo = await CheckedAsync(Draft(new VariationOrderLineRequest { ProjectBoqLineId = _concreteLineId, QuantityDelta = 5m }));

        Assert.Equal(board, vo.RequiresBoardApproval);
        Assert.Equal((decimal)boqAmount, vo.GrossAbsoluteAmount);
        Assert.Equal((decimal)boqAmount, vo.Lines.Single().BoqAmount);
        Assert.Equal(5_000_000m, vo.TotalAmount);
        vo = (await _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Board, default))!;
        var added = await _db.ProjectBoqLines.SingleAsync(x => x.ProjectBoqRevisionId == vo.ResultBoqRevisionId && x.ItemCode == "CONCRETE");
        Assert.Equal((decimal)boqAmount, added.Amount - fileAmount);
    }

    [Fact]
    public async Task AVoConfirmedUnderTheNetRule_KeepsItsStoredBranch()
    {
        await SetLimitAsync(1_000_000_000m);
        var vo = await CheckedAsync(PricedDraft(reduction: 500_000_000m, increase: 600_000_000m));
        // What the old rule stored: the net of 100 million is within B.
        var stored = await _db.VariationOrders.SingleAsync(x => x.Id == vo.Id);
        stored.RequiresBoardApproval = false;
        await _db.SaveChangesAsync();

        var approved = await _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Pm, default);

        Assert.Equal("Approved", approved!.Status);
    }

    [Fact]
    public async Task NobodyChecksOrApprovesTheirOwnStep()
    {
        await SetLimitAsync(100_000_000m);
        var vo = await SubmittedAsync();
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Qs, default));
        vo = (await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default))!;
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default));
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Qs, default));
    }

    [Fact]
    public async Task Return_NeedsAReason_AndThePreparerResubmits()
    {
        var vo = await SubmittedAsync();
        await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.CheckAsync(_projectId, vo.Id, Decision(false, vo.RowVersion), Cm, default));
        var returned = await _sut.CheckAsync(_projectId, vo.Id,
            new VariationOrderDecisionRequest { Approved = false, Reason = "Thiếu biên bản hiện trường", RowVersion = vo.RowVersion }, Cm, default);
        Assert.Equal("Returned", returned!.Status);
        Assert.Equal("Thiếu biên bản hiện trường", returned.ReturnReason);

        var request = Draft(new VariationOrderLineRequest { ProjectBoqLineId = _steelLineId, QuantityDelta = 1m });
        request.RowVersion = returned.RowVersion;
        var updated = await _sut.UpdateAsync(_projectId, vo.Id, request, Qs, default);
        var resubmitted = await _sut.SubmitAsync(_projectId, vo.Id, updated!.RowVersion, Qs, default);
        Assert.Equal("Submitted", resubmitted!.Status);
        Assert.Equal("STEEL", resubmitted.Lines.Single().ItemCode);
    }

    [Fact]
    public async Task Reduction_CannotGoBelowWhatMaterialRequestsTook_EvenOnAnEarlierRevision()
    {
        await AddMaterialRequestAsync(_concreteLineId, 8m);
        // Raise the BOQ through a first VO so the MR sits on the previous revision.
        await SetLimitAsync(100_000_000m);
        var first = await ApprovedAsync(new VariationOrderLineRequest { ProjectBoqLineId = _concreteLineId, QuantityDelta = 2m });
        var currentConcrete = await _db.ProjectBoqLines
            .SingleAsync(x => x.ProjectBoqRevisionId == first.ResultBoqRevisionId && x.ItemCode == "CONCRETE");
        Assert.Equal(12m, currentConcrete.ApprovedQuantity);

        var references = await _sut.GetReferencesAsync(_projectId, default);
        Assert.Equal(8m, references.BoqLines.Single(x => x.ItemCode == "CONCRETE").CommittedQuantity);
        var error = await Assert.ThrowsAsync<ConstructionOperationException>(() => _sut.CreateAsync(_projectId,
            Draft(new VariationOrderLineRequest { ProjectBoqLineId = currentConcrete.Id, QuantityDelta = -5m }), Qs, default));
        Assert.Contains("CONCRETE", error.Message);
    }

    [Fact]
    public async Task ALineWithNoQuantity_CannotBeChangedByAVo_WithAMessageThatSaysSo()
    {
        var discount = await _db.ProjectBoqLines.SingleAsync(x => x.Id == _concreteLineId);
        discount.ApprovedQuantity = -1m;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(() => _sut.CreateAsync(_projectId,
            Draft(new VariationOrderLineRequest { ProjectBoqLineId = _concreteLineId, QuantityDelta = 0.5m }), Qs, default));

        Assert.Contains("không có khối lượng", error.Message);
    }

    [Fact]
    public async Task Approval_KeepsWorkbookSheets_AndNeverMakesDuplicateSheets()
    {
        await SetLimitAsync(100_000_000m);
        var plain = await ApprovedAsync(new VariationOrderLineRequest { ItemCode = "GATE", Description = "Cổng", Unit = "bộ", QuantityDelta = 1m, UnitPrice = 1m });
        Assert.Empty(await _db.ProjectBoqSheets.Where(x => x.ProjectBoqRevisionId == plain.ResultBoqRevisionId).ToListAsync());

        // A BOQ imported from a workbook keeps its sheets and gets one more for the VO items.
        var current = await _db.ProjectBoqRevisions.Include(x => x.Lines).SingleAsync(x => x.Id == plain.ResultBoqRevisionId);
        foreach (var line in current.Lines) line.SheetName = "Kết cấu";
        _db.ProjectBoqSheets.Add(new ProjectBoqSheet { ProjectBoqRevisionId = current.Id, Name = "Kết cấu", ItemCount = current.Lines.Count, SortOrder = 0 });
        await _db.SaveChangesAsync();
        var second = await ApprovedAsync(new VariationOrderLineRequest { ItemCode = "FENCE", Description = "Hàng rào", Unit = "m", QuantityDelta = 5m, UnitPrice = 1m });
        var sheets = await _db.ProjectBoqSheets.Where(x => x.ProjectBoqRevisionId == second.ResultBoqRevisionId)
            .OrderBy(x => x.SortOrder).Select(x => new { x.Name, x.ItemCount }).ToListAsync();
        Assert.Equal([("Kết cấu", 3), ("VO-02", 1)], sheets.Select(x => (x.Name, x.ItemCount)));
    }

    // Spec 006 FR-004b: a kept-file BOQ has no lines, so its typed total and its file carry into the VO revision.
    [Fact]
    public async Task Approval_OnAKeptFileBoq_KeepsItsTotalAndFile()
    {
        await SetLimitAsync(100_000_000m);
        _db.ProjectBoqRevisions.Add(new ProjectBoqRevision
        {
            OperationalProjectId = _projectId,
            RevisionNumber = 2,
            Status = ProjectBoqRevisionStatus.Approved,
            PreparedByUserId = Qs,
            ApprovedAt = DateTime.UtcNow,
            TemplateCode = ProjectBoqTemplateCatalog.OtherCode,
            CostTotal = 3_000_000_000m,
            SourceFileName = "BOQ-C-hawk.xlsx",
            SourceWorkbookPath = "/files/boq/c-hawk.xlsx",
        });
        await _db.SaveChangesAsync();

        var vo = await ApprovedAsync(new VariationOrderLineRequest { ItemCode = "GATE", Description = "Cổng", Unit = "bộ", QuantityDelta = 2m, UnitPrice = 5_000_000m });

        var result = await _db.ProjectBoqRevisions.SingleAsync(x => x.Id == vo.ResultBoqRevisionId);
        Assert.Equal((3_010_000_000m, "/files/boq/c-hawk.xlsx", ProjectBoqTemplateCatalog.OtherCode),
            (result.CostTotal, result.SourceWorkbookPath, result.TemplateCode));
        // A second VO starts from a kept-file BOQ that now has the first VO's line; the typed total still carries.
        var second = await ApprovedAsync(new VariationOrderLineRequest { ItemCode = "FENCE", Description = "Hàng rào", Unit = "m", QuantityDelta = 10m, UnitPrice = 300_000m });
        Assert.Equal(3_013_000_000m, (await _db.ProjectBoqRevisions.SingleAsync(x => x.Id == second.ResultBoqRevisionId)).CostTotal);
    }

    [Fact]
    public async Task Reduction_IsCheckedAgainAtApproval()
    {
        await SetLimitAsync(100_000_000m);
        var vo = await _sut.CreateAsync(_projectId, Draft(new VariationOrderLineRequest { ProjectBoqLineId = _concreteLineId, QuantityDelta = -4m }), Qs, default);
        vo = (await _sut.SubmitAsync(_projectId, vo.Id, vo.RowVersion, Qs, default))!;
        vo = (await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default))!;
        // Site takes 8 of 10 m3 while the VO waits: removing 4 would leave less than requested.
        await AddMaterialRequestAsync(_concreteLineId, 8m);

        var error = await Assert.ThrowsAsync<ConstructionOperationException>(() =>
            _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Pm, default));
        Assert.Contains("CONCRETE", error.Message);
        Assert.Empty(await _db.ContractAppendices.ToListAsync());
    }

    [Fact]
    public async Task NewItem_CannotReuseAnExistingBoqCode()
    {
        await Assert.ThrowsAsync<ConstructionOperationException>(() => _sut.CreateAsync(_projectId,
            Draft(new VariationOrderLineRequest { ItemCode = "steel", Description = "Thép", Unit = "tấn", QuantityDelta = 1m, UnitPrice = 1m }), Qs, default));
    }

    [Fact]
    public async Task LimitB_MustBeAWholeNonNegativeAmount()
    {
        await Assert.ThrowsAsync<ConstructionOperationException>(() => _sut.SetApprovalLimitAsync(-1m, default));
        await Assert.ThrowsAsync<ConstructionOperationException>(() => _sut.SetApprovalLimitAsync(10.5m, default));
        Assert.Null(await _sut.SetApprovalLimitAsync(null, default));
        Assert.Equal(50_000_000m, await _sut.SetApprovalLimitAsync(50_000_000m, default));
    }

    private async Task<NihomeBackend.Models.DTOs.Responses.VariationOrderResponse> SubmittedAsync()
    {
        var vo = await _sut.CreateAsync(_projectId, Draft(new VariationOrderLineRequest { ProjectBoqLineId = _concreteLineId, QuantityDelta = 5m }), Qs, default);
        return (await _sut.SubmitAsync(_projectId, vo.Id, vo.RowVersion, Qs, default))!;
    }

    private async Task<NihomeBackend.Models.DTOs.Responses.VariationOrderResponse> CheckedAsync(VariationOrderUpsertRequest draft)
    {
        var vo = await _sut.CreateAsync(_projectId, draft, Qs, default);
        vo = (await _sut.SubmitAsync(_projectId, vo.Id, vo.RowVersion, Qs, default))!;
        return (await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default))!;
    }

    /// <summary>One unit off the concrete line and one unit onto the steel line, each priced at its whole amount.</summary>
    private VariationOrderUpsertRequest PricedDraft(decimal reduction, decimal increase) => Draft(
        new VariationOrderLineRequest { ProjectBoqLineId = _concreteLineId, QuantityDelta = -1m, UnitPrice = reduction },
        new VariationOrderLineRequest { ProjectBoqLineId = _steelLineId, QuantityDelta = 1m, UnitPrice = increase });

    private async Task<NihomeBackend.Models.DTOs.Responses.VariationOrderResponse> ApprovedAsync(VariationOrderLineRequest line)
    {
        var vo = await _sut.CreateAsync(_projectId, Draft(line), Qs, default);
        vo = (await _sut.SubmitAsync(_projectId, vo.Id, vo.RowVersion, Qs, default))!;
        vo = (await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default))!;
        return (await _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Pm, default))!;
    }

    private VariationOrderUpsertRequest Draft(params VariationOrderLineRequest[] lines) => new()
    {
        ContractId = _contractId,
        Title = "Bổ sung bê tông móng",
        Reason = "CĐT yêu cầu mở rộng móng M3",
        Lines = lines.ToList(),
    };

    private static VariationOrderLineRequest Gate(decimal? price) =>
        new() { ItemCode = "GATE", Description = "Cổng", Unit = "bộ", QuantityDelta = 1m, UnitPrice = price };

    private static void AssertPriceError(string code, string itemCode, ConstructionOperationException error)
    {
        Assert.Equal(code, error.Code);
        Assert.Equal(itemCode, error.Values!["itemCode"].ToString());
    }

    private static VariationOrderDecisionRequest Decision(bool approved, string rowVersion) =>
        new() { Approved = approved, Reason = approved ? null : "", RowVersion = rowVersion };

    private async Task SetLimitAsync(decimal limit) => await _sut.SetApprovalLimitAsync(limit, default);

    private async Task AddMaterialRequestAsync(int lineId, decimal quantity)
    {
        _db.MaterialRequests.Add(new MaterialRequest
        {
            OperationalProjectId = _projectId,
            Code = "MR-01",
            Status = MaterialRequestStatus.Approved,
            SiteRequesterUserId = Qs,
            ResponsibleSiteUserId = Qs,
            AssignedProcurementUserId = Qs,
            RequiredAt = DateTime.UtcNow.AddDays(7),
            Lines = [new() { ProjectBoqLineId = lineId, RequestedQuantity = quantity }],
        });
        await _db.SaveChangesAsync();
    }

    private void Seed()
    {
        _db.SiteSettings.Add(new SiteSettings());
        foreach (var id in new[] { Qs, Cm, Pm, Board, OtherPm })
            _db.Users.Add(new ApplicationUser { Id = id, PhoneNumber = $"090000000{id}", FullName = $"User {id}" });
        var customer = new Customer { Name = "Cơ khí Hòa Bình", Type = CustomerType.Company, SourceCode = "referral" };
        var project = new OperationalProject { Code = "PJ-VO", Name = "Nhà xưởng", Customer = customer, ProjectManagerUserId = Pm };
        _db.OperationalProjects.Add(project);
        _db.SaveChanges();
        var contract = new Contract
        {
            ContractNumber = "HD-VO-01",
            CustomerId = customer.Id,
            OperationalProjectId = project.Id,
            Direction = ContractDirection.Upstream,
            Status = ContractStatus.InProgress,
            SignedDate = DateTime.UtcNow.AddDays(-30),
            Value = 1_000_000_000m,
        };
        _db.Contracts.Add(contract);
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = project.Id,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
            PreparedByUserId = Qs,
            ApprovedAt = DateTime.UtcNow.AddDays(-10),
            Lines =
            [
                new() { ItemCode = "CONCRETE", Description = "Bê tông", Unit = "m3", ApprovedQuantity = 10m, BudgetUnitPrice = 1_000_000m, Amount = 10_000_000m, SortOrder = 0 },
                new() { ItemCode = "STEEL", Description = "Thép", Unit = "tấn", ApprovedQuantity = 2m, BudgetUnitPrice = 20_000_000m, Amount = 40_000_000m, SortOrder = 1 },
            ],
        };
        _db.ProjectBoqRevisions.Add(revision);
        _db.SaveChanges();
        _projectId = project.Id;
        _contractId = contract.Id;
        _concreteLineId = revision.Lines[0].Id;
        _steelLineId = revision.Lines[1].Id;
    }
}
