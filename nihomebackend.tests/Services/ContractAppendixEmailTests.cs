using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

/// <summary>Approval emails of a contract appendix: everyone who may approve is told, the sender hears the result (issue #571, phase 2).</summary>
public class ContractAppendixEmailTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();
    private readonly ContractAppendixService _sut;
    private readonly HashSet<int> _approvers = [];
    private int _contractId, _sender, _firstApprover, _secondApprover;

    public ContractAppendixEmailTests()
    {
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(p => p.FilterByRolePermissionAsync(It.IsAny<IReadOnlyCollection<int>>(), "crm.contracts.view.all",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<int> ids, string _, CancellationToken _) => ids.Where(_approvers.Contains).ToHashSet());
        var http = new DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("nihome.test");
        _db.ApprovalEmailTemplates.AddRange(ApprovalEmailCatalog.All.Select(d => new ApprovalEmailTemplate
        {
            Code = d.Code,
            SubjectVi = d.DefaultSubject,
            BodyVi = d.DefaultBody,
        }));
        var role = new Role { Code = "SALE", Name = "Sales" };
        ApplicationUser User(string name, string? email) => new()
        {
            FullName = name,
            Email = email!,
            PhoneNumber = "0900000000",
            PasswordHash = "x",
            RoleEntity = role,
        };
        var sender = User("Nguyen Soan", "soan@nicon.vn");
        var first = User("Tran Duyet", "duyet@nicon.vn");
        var second = User("Le Phe Duyet", "pheduyet@nicon.vn");
        var customer = new Customer { Name = "Công ty Minh Long", Type = CustomerType.Company };
        _db.AddRange(role, sender, first, second, customer);
        _db.SaveChanges();
        (_sender, _firstApprover, _secondApprover) = (sender.Id, first.Id, second.Id);
        _approvers.UnionWith([_sender, _firstApprover, _secondApprover]);
        var contract = new Contract { ContractNumber = "HD-2026-0901", CustomerId = customer.Id, OwnerUserId = _sender, Value = 1_000_000m };
        _db.Contracts.Add(contract);
        _db.SaveChanges();
        _contractId = contract.Id;
        var emails = new ContractAppendixEmails(_db,
            new ApprovalEmailService(_db, Mock.Of<IEmailService>(), Mock.Of<INotificationService>(),
                NullLogger<ApprovalEmailService>.Instance),
            permissions.Object, Mock.Of<IHttpContextAccessor>(a => a.HttpContext == http),
            NullLogger<ContractAppendixEmails>.Instance);
        _sut = new ContractAppendixService(_db, NullLogger<ContractAppendixService>.Instance,
            Mock.Of<IProjectDocumentStagingService>(), emails);
    }

    public void Dispose() => _db.Dispose();

    private async Task<int> DraftAsync()
    {
        var created = await _sut.CreateAsync(_contractId,
            new UpsertContractAppendixRequest { Title = "Thay vật liệu sàn", Reason = "Khách đổi", ValueDelta = 50_000m },
            _sender, canSeeAll: true);
        return created!.Id;
    }

    [Fact]
    public async Task Submit_IsOneEmailToAnApprover_CopyingTheOtherAndTheSender()
    {
        var voId = await DraftAsync();

        await _sut.SubmitAsync(_contractId, voId, _sender, canSeeAll: true);

        var rows = await _db.ApprovalEmails.AsNoTracking().Where(e => e.TemplateCode == ContractAppendixEmails.Requested).ToListAsync();
        var row = Assert.Single(rows);
        Assert.NotEqual(_sender, row.ToUserId);
        var copied = JsonSerializer.Deserialize<string[]>(row.CcEmailsJson)!;
        Assert.Equal(["duyet@nicon.vn", "pheduyet@nicon.vn"], new[] { row.ToEmail, copied[0] }.Order());
        Assert.Equal((await _db.Users.FindAsync(_sender))!.Email, copied[^1]);
        Assert.Equal("ContractAppendix", row.RefEntityType);
        Assert.Equal(voId, row.RefEntityId);
        Assert.Contains("Tran Duyet, Le Phe Duyet", row.Body);
        Assert.Contains("VO1 – Thay vật liệu sàn", row.Subject);
        Assert.Contains($"https://nihome.test/admin/contracts/{_contractId}", row.Body);
    }

    [Fact]
    public async Task ArchiveBeforeDispatch_CancelsQueuedReviewRequest()
    {
        var voId = await DraftAsync();
        await _sut.SubmitAsync(_contractId, voId, _sender, canSeeAll: true);
        Assert.Equal(ApprovalEmail.Pending, (await _db.ApprovalEmails.SingleAsync()).Status);
        await _sut.ArchiveAsync(_contractId, voId, "Pause review", _firstApprover, canSeeAll: true);
        var mailer = new Mock<IEmailService>();
        var emails = new ApprovalEmailService(_db, mailer.Object, Mock.Of<INotificationService>(),
            NullLogger<ApprovalEmailService>.Instance);

        await emails.SendDueAsync(CancellationToken.None);

        Assert.Equal(ApprovalEmail.Cancelled, (await _db.ApprovalEmails.SingleAsync()).Status);
        mailer.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ResubmitBeforeDispatch_CancelsTheEarlierReviewRequest()
    {
        var voId = await DraftAsync();
        await _sut.SubmitAsync(_contractId, voId, _sender, canSeeAll: true);
        await _sut.RejectAsync(_contractId, voId, "Bổ sung báo giá", _firstApprover, canSeeAll: true);
        await _sut.UpdateAsync(_contractId, voId,
            new UpsertContractAppendixRequest { Title = "Thay vật liệu sàn", Reason = "Khách đổi", ValueDelta = 60_000m },
            _sender, canSeeAll: true);
        await _sut.SubmitAsync(_contractId, voId, _sender, canSeeAll: true);
        var emails = new ApprovalEmailService(_db, Mock.Of<IEmailService>(), Mock.Of<INotificationService>(),
            NullLogger<ApprovalEmailService>.Instance);

        await emails.SendDueAsync(CancellationToken.None);

        var requests = await _db.ApprovalEmails.AsNoTracking()
            .Where(e => e.TemplateCode == ContractAppendixEmails.Requested).OrderBy(e => e.Id).ToListAsync();
        Assert.Equal(2, requests.Count);
        Assert.Equal(ApprovalEmail.Cancelled, requests[0].Status);
        Assert.NotEqual(ApprovalEmail.Cancelled, requests[1].Status);
    }

    [Fact]
    public async Task Submit_IsBlockedWithTheNameWhenAnApproverHasNoEmail()
    {
        var voId = await DraftAsync();
        (await _db.Users.FindAsync(_secondApprover))!.Email = "";
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ApprovalEmailMissingException>(() =>
            _sut.SubmitAsync(_contractId, voId, _sender, canSeeAll: true));

        Assert.Equal("APPROVAL_EMAIL_MISSING", ex.Code);
        Assert.Contains("Le Phe Duyet", ex.Message);
        Assert.Equal(ContractAppendixStatus.Draft, (await _db.ContractAppendices.AsNoTracking().SingleAsync()).Status);
        Assert.Empty(_db.ApprovalEmails);
    }

    [Fact]
    public async Task Approve_TellsTheSenderAndCopiesTheApprover()
    {
        var voId = await DraftAsync();
        await _sut.SubmitAsync(_contractId, voId, _sender, canSeeAll: true);

        await _sut.ApproveAsync(_contractId, voId, null, _firstApprover, canSeeAll: true);

        var row = await _db.ApprovalEmails.AsNoTracking().SingleAsync(e => e.TemplateCode == ContractAppendixEmails.Approved);
        Assert.Equal(_sender, row.ToUserId);
        Assert.Contains("duyet@nicon.vn", row.CcEmailsJson);
    }

    [Fact]
    public async Task Reject_CarriesTheReasonToTheSender()
    {
        var voId = await DraftAsync();
        await _sut.SubmitAsync(_contractId, voId, _sender, canSeeAll: true);

        await _sut.RejectAsync(_contractId, voId, "Chưa đủ căn cứ", _firstApprover, canSeeAll: true);

        var row = await _db.ApprovalEmails.AsNoTracking().SingleAsync(e => e.TemplateCode == ContractAppendixEmails.Rejected);
        Assert.Equal(_sender, row.ToUserId);
        Assert.Contains("Chưa đủ căn cứ", row.Body);
    }

    [Fact]
    public async Task Approve_ByADelegate_CopiesBothTheApproverAndTheDelegate()
    {
        var voId = await DraftAsync();
        await _sut.SubmitAsync(_contractId, voId, _sender, canSeeAll: true);

        await _sut.ApproveAsync(_contractId, voId, null, _firstApprover, canSeeAll: true, actedByUserId: _secondApprover);

        var row = await _db.ApprovalEmails.AsNoTracking().SingleAsync(e => e.TemplateCode == ContractAppendixEmails.Approved);
        Assert.Contains("duyet@nicon.vn", row.CcEmailsJson);
        Assert.Contains("pheduyet@nicon.vn", row.CcEmailsJson);
    }
}
