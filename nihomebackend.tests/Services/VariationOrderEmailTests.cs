using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>
/// Approval emails of a VO (issue #571, phase 3): CHT/QS lập → Phòng CM kiểm tra → PM ≤ B / BGĐ > B.
/// Each step runs as its own actor; the preparer hears every result.
/// </summary>
public sealed class VariationOrderEmailTests : IDisposable
{
    private const int Qs = 1, Cm = 2, Pm = 3, Board = 4, OtherPm = 5, Deputy = 6;
    private const string CheckRight = "construction.variation-orders.cm-review";
    private const string ApproveRight = "construction.variation-orders.approve";
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly Dictionary<string, HashSet<int>> _holders = new()
    {
        [CheckRight] = [Cm, Qs],
        [ApproveRight] = [Pm, Board, OtherPm],
        [VariationOrderService.OverLimitPermission] = [Board],
        ["construction.variation-orders.view"] = [Qs, Cm, Pm, Board, OtherPm, Deputy],
    };
    private readonly VariationOrderService _sut;
    private int _projectId, _contractId, _lineId;

    public VariationOrderEmailTests()
    {
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(p => p.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string right, CancellationToken _) =>
                ids.Where(id => _holders.TryGetValue(right, out var set) && set.Contains(id)).ToHashSet());
        permissions.Setup(p => p.HasAsync(It.IsAny<int>(), VariationOrderService.OverLimitPermission, It.IsAny<CancellationToken>()))
            .ReturnsAsync((int id, string _, CancellationToken _) => _holders[VariationOrderService.OverLimitPermission].Contains(id));
        var http = new DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("nihome.test");
        var accessor = Mock.Of<IHttpContextAccessor>(a => a.HttpContext == http);
        var queue = new ApprovalEmailService(_db, Mock.Of<IEmailService>(), Mock.Of<INotificationService>(),
            NullLogger<ApprovalEmailService>.Instance);
        var emails = new VariationOrderEmails(_db, queue, permissions.Object, accessor, NullLogger<VariationOrderEmails>.Instance);
        _sut = new VariationOrderService(_db, permissions.Object, NullLogger<VariationOrderService>.Instance, emails);
        Seed();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Submit_IsOneEmailToTheCmChecker_CopyingThePreparer()
    {
        var vo = await SubmittedAsync();

        var rows = await RowsAsync(VariationOrderEmails.CheckRequested);
        var row = Assert.Single(rows);
        Assert.Equal("cm@nicon.vn", row.ToEmail);
        Assert.Equal([(await _db.Users.FindAsync(Qs))!.Email!], JsonSerializer.Deserialize<string[]>(row.CcEmailsJson)!);
        Assert.Equal(VariationOrderEmails.RefType, row.RefEntityType);
        Assert.Equal(vo.Id, row.RefEntityId);
        Assert.Contains($"voId={vo.Id}", row.Body);
    }

    private static string[] Recipients(NihomeBackend.Models.ApprovalEmail row) =>
        [row.ToEmail, .. JsonSerializer.Deserialize<string[]>(row.CcEmailsJson)!];

    [Fact]
    public async Task CheckPass_TellsThePreparerAndCopiesOnlyThePmOfTheProjectAndTheBoard()
    {
        await SetLimitAsync(100_000_000m);
        var vo = await SubmittedAsync();

        await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default);

        Assert.Equal(Qs, Assert.Single(await RowsAsync(VariationOrderEmails.Checked)).ToUserId);
        // OtherPm holds the right but is not the PM of this project, so the server would refuse them.
        var request = Assert.Single(await RowsAsync(VariationOrderEmails.DecisionRequested));
        // The preparer already has the check result, so the request reaches only the two deciders.
        Assert.Equal(["bgd@nicon.vn", "pm@nicon.vn"], Recipients(request).Order());
    }

    [Fact]
    public async Task CheckPass_OppositeLinesAboveLimitB_AskOnlyTheBoard()
    {
        // Net 2 million is within B, the 10 million the lines add up to is not.
        await SetLimitAsync(5_000_000m);
        var draft = Draft();
        draft.Lines =
        [
            new VariationOrderLineRequest { ProjectBoqLineId = _lineId, QuantityDelta = -4m },
            new VariationOrderLineRequest { ItemCode = "DRAIN", Description = "Rãnh thoát nước", Unit = "m", QuantityDelta = 6m, UnitPrice = 1_000_000m },
        ];
        var vo = await _sut.CreateAsync(_projectId, draft, Qs, default);
        vo = (await _sut.SubmitAsync(_projectId, vo.Id, vo.RowVersion, Qs, default))!;

        await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default);

        var request = Assert.Single(await RowsAsync(VariationOrderEmails.DecisionRequested));
        Assert.Equal(["bgd@nicon.vn"], Recipients(request));
    }

    [Fact]
    public async Task DecisionRequest_CopiesTheActiveDelegateOfADecider()
    {
        // FR-038: a delegate gets the request alongside the person who delegated, who still gets it.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        _db.ApprovalDelegations.Add(new ApprovalDelegation
        {
            DelegatorUserId = Board,
            DelegateUserId = Deputy,
            StartDate = today.AddDays(-1),
            EndDate = today.AddDays(1),
            Reason = "Công tác nước ngoài",
            CreatedByUserId = Board,
        });
        await _db.SaveChangesAsync();
        var vo = await SubmittedAsync();

        await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default);

        var request = Assert.Single(await RowsAsync(VariationOrderEmails.DecisionRequested));
        Assert.Contains("bgd@nicon.vn", Recipients(request));
        Assert.Contains("deputy@nicon.vn", Recipients(request));
    }

    [Fact]
    public async Task CheckReturn_TellsThePreparerWithTheReason()
    {
        var vo = await SubmittedAsync();

        await _sut.CheckAsync(_projectId, vo.Id,
            new VariationOrderDecisionRequest { Approved = false, Reason = "Thiếu bản vẽ hiện trạng", RowVersion = vo.RowVersion }, Cm, default);

        var row = Assert.Single(await RowsAsync(VariationOrderEmails.CheckReturned));
        Assert.Equal(Qs, row.ToUserId);
        Assert.Contains("Thiếu bản vẽ hiện trạng", System.Net.WebUtility.HtmlDecode(row.Body));
        Assert.Empty(await RowsAsync(VariationOrderEmails.DecisionRequested));
    }

    [Fact]
    public async Task Approval_TellsThePreparerAndCopiesTheChecker()
    {
        await SetLimitAsync(100_000_000m);
        var vo = await SubmittedAsync();
        vo = (await _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default))!;

        await _sut.DecideAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Pm, default);

        var row = Assert.Single(await RowsAsync(VariationOrderEmails.Approved));
        Assert.Equal(Qs, row.ToUserId);
        Assert.Contains("cm@nicon.vn", row.CcEmailsJson);
    }

    [Fact]
    public async Task CheckPass_WithNobodyToDecide_IsBlockedAndKeepsTheVoSubmitted()
    {
        // No limit B is set, so only BGĐ decides; nobody holds the over-limit right.
        _holders[VariationOrderService.OverLimitPermission].Clear();
        var vo = await SubmittedAsync();

        var error = await Assert.ThrowsAsync<ApprovalNoDeciderException>(() =>
            _sut.CheckAsync(_projectId, vo.Id, Decision(true, vo.RowVersion), Cm, default));

        Assert.Equal("APPROVAL_NO_DECIDER", error.Code);
        Assert.Equal(VariationOrderStatus.Submitted, (await _db.VariationOrders.AsNoTracking().SingleAsync(x => x.Id == vo.Id)).Status);
        Assert.Empty(await RowsAsync(VariationOrderEmails.Checked));
    }

    [Fact]
    public async Task Submit_WhenACheckerHasNoEmail_IsBlockedAndKeepsTheDraft()
    {
        var checker = await _db.Users.SingleAsync(u => u.Id == Cm);
        checker.Email = "";
        await _db.SaveChangesAsync();
        var vo = await _sut.CreateAsync(_projectId, Draft(), Qs, default);

        await Assert.ThrowsAsync<ApprovalEmailMissingException>(() =>
            _sut.SubmitAsync(_projectId, vo.Id, vo.RowVersion, Qs, default));

        Assert.Equal(VariationOrderStatus.Draft, (await _db.VariationOrders.AsNoTracking().SingleAsync(x => x.Id == vo.Id)).Status);
        Assert.Empty(await _db.ApprovalEmails.ToListAsync());
    }

    private Task<List<ApprovalEmail>> RowsAsync(string code) =>
        _db.ApprovalEmails.AsNoTracking().Where(e => e.TemplateCode == code).ToListAsync();

    private async Task<NihomeBackend.Models.DTOs.Responses.VariationOrderResponse> SubmittedAsync()
    {
        var vo = await _sut.CreateAsync(_projectId, Draft(), Qs, default);
        return (await _sut.SubmitAsync(_projectId, vo.Id, vo.RowVersion, Qs, default))!;
    }

    private VariationOrderUpsertRequest Draft() => new()
    {
        ContractId = _contractId,
        Title = "Bổ sung bê tông móng",
        Reason = "CĐT yêu cầu mở rộng móng M3",
        Lines = [new VariationOrderLineRequest { ProjectBoqLineId = _lineId, QuantityDelta = 5m }],
    };

    private static VariationOrderDecisionRequest Decision(bool approved, string rowVersion) =>
        new() { Approved = approved, RowVersion = rowVersion };

    private async Task SetLimitAsync(decimal limit) => await _sut.SetApprovalLimitAsync(limit, default);

    private void Seed()
    {
        _db.SiteSettings.Add(new SiteSettings());
        _db.ApprovalEmailTemplates.AddRange(ApprovalEmailCatalog.All.Select(d => new ApprovalEmailTemplate
        {
            Code = d.Code,
            SubjectVi = d.DefaultSubject,
            BodyVi = d.DefaultBody,
        }));
        foreach (var (id, name) in new[] { (Qs, "qs"), (Cm, "cm"), (Pm, "pm"), (Board, "bgd"), (OtherPm, "pm2"), (Deputy, "deputy") })
            _db.Users.Add(new ApplicationUser { Id = id, PhoneNumber = $"090000000{id}", FullName = $"User {name}", Email = $"{name}@nicon.vn" });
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
            Lines = [new() { ItemCode = "CONCRETE", Description = "Bê tông", Unit = "m3", ApprovedQuantity = 10m, BudgetUnitPrice = 1_000_000m, Amount = 10_000_000m }],
        };
        _db.ProjectBoqRevisions.Add(revision);
        _db.SaveChanges();
        (_projectId, _contractId, _lineId) = (project.Id, contract.Id, revision.Lines[0].Id);
    }
}
