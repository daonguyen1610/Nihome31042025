using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class DesignRecordCancellationServiceTests : IDisposable
{
    private readonly AppDbContext db = DbContextFactory.Create();
    private readonly DesignRecordCancellationService service;
    private readonly int projectId;
    private readonly int authorId;
    private readonly int managerId;
    private readonly int strangerId;

    public DesignRecordCancellationServiceTests()
    {
        authorId = AddUser("Kiến trúc sư lập hồ sơ");
        managerId = AddUser("Chủ nhiệm thiết kế");
        strangerId = AddUser("Kiến trúc sư khác");
        var customer = new Customer { Name = "NICON design cancel customer", Type = CustomerType.Company };
        db.Add(customer);
        db.SaveChanges();
        var operationalProject = new OperationalProject
        {
            Code = "NICON-CAN-01",
            Name = "NICON design cancel project",
            CustomerId = customer.Id,
        };
        db.Add(operationalProject);
        db.SaveChanges();
        var project = new DesignProject
        {
            OperationalProjectId = operationalProject.Id,
            ProjectCode = "DP-NICON-CAN-01",
            Name = "Design cancel test",
            CustomerId = customer.Id,
            CurrentStage = DesignProjectStage.ShopDrawing,
            ProjectManagerUserId = managerId,
        };
        db.Add(project);
        db.SaveChanges();
        projectId = project.Id;
        service = new DesignRecordCancellationService(db);
    }

    public void Dispose() => db.Dispose();

    private int AddUser(string name)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var user = new ApplicationUser
        {
            PhoneNumber = $"0900{suffix[..6]}",
            FullName = name,
            Email = $"{suffix}@example.test",
            Role = UserRole.USER,
            IsActive = true,
            PasswordHash = "x",
        };
        db.Add(user);
        db.SaveChanges();
        return user.Id;
    }

    private BasicDesignDoc AddBasic(BasicDesignDocStatus status = BasicDesignDocStatus.InProgress) =>
        Save(new BasicDesignDoc
        {
            DesignProjectId = projectId,
            DisciplineCode = "ARCH",
            DocumentCode = $"BD-{Guid.NewGuid():N}"[..12],
            Title = "Mặt bằng tầng 1",
            Status = status,
            CreatedByUserId = authorId,
        });

    private ConceptOption AddConcept(ConceptOptionStatus status = ConceptOptionStatus.Drafting) =>
        Save(new ConceptOption { DesignProjectId = projectId, Name = "Phương án A", Status = status, CreatedByUserId = authorId });

    private ShopDrawing AddShop(ShopDrawingStatus status = ShopDrawingStatus.Drafting) =>
        Save(new ShopDrawing
        {
            DesignProjectId = projectId,
            DisciplineCode = "ARCH",
            ConstructionItem = "Tường",
            DrawingCode = $"SD-{Guid.NewGuid():N}"[..12],
            Title = "Chi tiết tường",
            Status = status,
            CreatedByUserId = authorId,
        });

    private IfcRelease AddRelease(IfcReleaseStatus status = IfcReleaseStatus.Draft) =>
        Save(new IfcRelease
        {
            DesignProjectId = projectId,
            ReleaseNumber = $"IFC-{Guid.NewGuid():N}"[..12],
            Title = "Đợt IFC 1",
            Status = status,
            CreatedByUserId = authorId,
        });

    private T Save<T>(T entity) where T : class
    {
        db.Add(entity);
        db.SaveChanges();
        return entity;
    }

    private void SetStage(DesignProjectStage stage)
    {
        db.DesignProjects.Single(project => project.Id == projectId).CurrentStage = stage;
        db.SaveChanges();
    }

    private static async Task<string> CodeOf(Func<Task> act) =>
        (await Assert.ThrowsAsync<DesignRecordCancellationException>(act)).Code;

    [Fact]
    public async Task Cancel_ByTheAuthor_KeepsTheRecordWithTheReason_ForEveryRecordType()
    {
        var basic = AddBasic();
        var concept = AddConcept();
        var shop = AddShop();
        var release = AddRelease();

        foreach (var (type, id, stage) in new[]
        {
            (DesignProjectResourceType.BasicDesignDoc, basic.Id, DesignProjectStage.BasicDesign),
            (DesignProjectResourceType.ConceptOption, concept.Id, DesignProjectStage.Concept),
            (DesignProjectResourceType.ShopDrawing, shop.Id, DesignProjectStage.ShopDrawing),
            (DesignProjectResourceType.IfcRelease, release.Id, DesignProjectStage.Completed),
        })
        {
            SetStage(stage);
            Assert.True(await service.CancelAsync(type, id, "  Lập nhầm hạng mục  ", authorId));
        }

        db.ChangeTracker.Clear();
        Assert.Equal((BasicDesignDocStatus.Cancelled, "Lập nhầm hạng mục"),
            (db.BasicDesignDocs.Single(x => x.Id == basic.Id).Status, db.BasicDesignDocs.Single(x => x.Id == basic.Id).CancelReason));
        Assert.Equal(ConceptOptionStatus.Discarded, db.ConceptOptions.Single(x => x.Id == concept.Id).Status);
        Assert.Equal(ShopDrawingStatus.Cancelled, db.ShopDrawings.Single(x => x.Id == shop.Id).Status);
        var cancelled = db.IfcReleases.Single(x => x.Id == release.Id);
        Assert.Equal((IfcReleaseStatus.Cancelled, "Lập nhầm hạng mục"), (cancelled.Status, cancelled.CancelReason));
        Assert.Equal(authorId, cancelled.UpdatedByUserId);
    }

    [Fact]
    public async Task Cancel_ByTheDesignManager_Works_ButAnotherArchitectIsRefusedAndNothingChanges()
    {
        var shop = AddShop();

        Assert.Equal(DesignRecordCancellation.NotAllowed, await CodeOf(() =>
            service.CancelAsync(DesignProjectResourceType.ShopDrawing, shop.Id, "Trùng bản vẽ", strangerId)));
        Assert.Equal(ShopDrawingStatus.Drafting, db.ShopDrawings.Single(x => x.Id == shop.Id).Status);

        Assert.True(await service.CancelAsync(DesignProjectResourceType.ShopDrawing, shop.Id, "Trùng bản vẽ", managerId));
        Assert.Equal(ShopDrawingStatus.Cancelled, db.ShopDrawings.Single(x => x.Id == shop.Id).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Cancel_WithoutAReason_IsRefused(string? reason)
    {
        var basic = AddBasic();

        Assert.Equal(DesignRecordCancellation.ReasonRequired, await CodeOf(() =>
            service.CancelAsync(DesignProjectResourceType.BasicDesignDoc, basic.Id, reason, authorId)));
        Assert.Equal(BasicDesignDocStatus.InProgress, db.BasicDesignDocs.Single(x => x.Id == basic.Id).Status);
    }

    [Fact]
    public async Task Cancel_WithAReasonOverTheLimit_IsRefused()
    {
        var basic = AddBasic();

        Assert.Equal(DesignRecordCancellation.ReasonTooLong, await CodeOf(() =>
            service.CancelAsync(DesignProjectResourceType.BasicDesignDoc, basic.Id,
                new string('a', DesignRecordCancellation.MaxReasonLength + 1), authorId)));
    }

    [Fact]
    public async Task Cancel_AfterTheRecordReachedTheCustomerOrWasReleased_IsRefused()
    {
        var sent = new (DesignProjectResourceType Type, int Id)[]
        {
            (DesignProjectResourceType.BasicDesignDoc, AddBasic(BasicDesignDocStatus.SubmittedForPermit).Id),
            (DesignProjectResourceType.BasicDesignDoc, AddBasic(BasicDesignDocStatus.PermitApproved).Id),
            (DesignProjectResourceType.ConceptOption, AddConcept(ConceptOptionStatus.PresentedToClient).Id),
            (DesignProjectResourceType.ConceptOption, AddConcept(ConceptOptionStatus.ClientRequestedChanges).Id),
            (DesignProjectResourceType.ConceptOption, AddConcept(ConceptOptionStatus.Finalized).Id),
            (DesignProjectResourceType.ShopDrawing, AddShop(ShopDrawingStatus.PendingIfc).Id),
            (DesignProjectResourceType.ShopDrawing, AddShop(ShopDrawingStatus.Released).Id),
            (DesignProjectResourceType.IfcRelease, AddRelease(IfcReleaseStatus.Released).Id),
            (DesignProjectResourceType.IfcRelease, AddRelease(IfcReleaseStatus.PendingCheck).Id),
            (DesignProjectResourceType.IfcRelease, AddRelease(IfcReleaseStatus.PendingApproval).Id),
        };

        foreach (var (type, id) in sent)
        {
            Assert.Equal(DesignRecordCancellation.AlreadySent, await CodeOf(() =>
                service.CancelAsync(type, id, "Không còn cần", authorId)));
        }
    }

    [Fact]
    public async Task Cancel_OnceTheDossierMovedToAnotherStage_IsRefusedAndTheRecordStaysUnchanged()
    {
        var basic = AddBasic();
        var shop = AddShop();

        SetStage(DesignProjectStage.ShopDrawing);
        Assert.Equal(DesignRecordCancellation.StageLocked, await CodeOf(() =>
            service.CancelAsync(DesignProjectResourceType.BasicDesignDoc, basic.Id, "Muộn", authorId)));
        SetStage(DesignProjectStage.BasicDesign);
        Assert.Equal(DesignRecordCancellation.StageLocked, await CodeOf(() =>
            service.CancelAsync(DesignProjectResourceType.ShopDrawing, shop.Id, "Sớm", managerId)));

        Assert.Equal(BasicDesignDocStatus.InProgress, db.BasicDesignDocs.Single(x => x.Id == basic.Id).Status);
        Assert.Equal(ShopDrawingStatus.Drafting, db.ShopDrawings.Single(x => x.Id == shop.Id).Status);
    }

    [Fact]
    public async Task Cancel_ARecordThatIsAlreadyCancelled_SaysSoInsteadOfBlamingTheCustomer()
    {
        var already = new (DesignProjectResourceType Type, int Id, DesignProjectStage Stage)[]
        {
            (DesignProjectResourceType.BasicDesignDoc, AddBasic(BasicDesignDocStatus.Cancelled).Id, DesignProjectStage.BasicDesign),
            (DesignProjectResourceType.ConceptOption, AddConcept(ConceptOptionStatus.Discarded).Id, DesignProjectStage.Concept),
            (DesignProjectResourceType.ShopDrawing, AddShop(ShopDrawingStatus.Cancelled).Id, DesignProjectStage.ShopDrawing),
            (DesignProjectResourceType.IfcRelease, AddRelease(IfcReleaseStatus.Cancelled).Id, DesignProjectStage.Completed),
        };

        foreach (var (type, id, stage) in already)
        {
            SetStage(stage);
            Assert.Equal(DesignRecordCancellation.AlreadyCancelled, await CodeOf(() =>
                service.CancelAsync(type, id, "Hủy lần hai", authorId)));
        }
    }

    [Fact]
    public async Task Cancel_AShopDrawingInALiveIfcRelease_IsRefused_ButOnceTheReleaseIsCancelledItIsAllowed()
    {
        var shop = AddShop();
        var release = AddRelease();
        Save(new IfcReleaseItem { IfcReleaseId = release.Id, ShopDrawingId = shop.Id });

        Assert.Equal(DesignRecordCancellation.InIfcRelease, await CodeOf(() =>
            service.CancelAsync(DesignProjectResourceType.ShopDrawing, shop.Id, "Sai kích thước", authorId)));

        Assert.True(await service.CancelAsync(DesignProjectResourceType.IfcRelease, release.Id, "Gộp đợt khác", authorId));
        Assert.True(await service.CancelAsync(DesignProjectResourceType.ShopDrawing, shop.Id, "Sai kích thước", authorId));
    }

    [Fact]
    public async Task Cancel_ARecordInAReviewAlreadySentToTheCustomer_IsRefusedEvenWhileStillADraft()
    {
        SetStage(DesignProjectStage.BasicDesign);
        var basic = AddBasic();
        var review = Save(new DesignReview
        {
            DesignProjectId = projectId,
            Stage = DesignReviewStage.BasicDesign,
            RevisionNumber = 1,
            Title = "Basic Design client review",
            Status = DesignReviewStatus.ClientApproved,
            ClientSubmittedAt = DateTime.UtcNow,
            DesignManagerUserId = managerId,
            CreatedByUserId = managerId,
            UpdatedByUserId = managerId,
        });
        Save(new DesignReviewDocument
        {
            DesignReviewId = review.Id,
            ProjectDocumentId = 1,
            SourceEntityTypeSnapshot = nameof(BasicDesignDoc),
            SourceRecordIdSnapshot = basic.Id,
        });

        Assert.Equal(DesignRecordCancellation.AlreadySent, await CodeOf(() =>
            service.CancelAsync(DesignProjectResourceType.BasicDesignDoc, basic.Id, "Lập nhầm", authorId)));
        Assert.Equal(BasicDesignDocStatus.InProgress, db.BasicDesignDocs.Single(d => d.Id == basic.Id).Status);
    }

    [Fact]
    public async Task Cancel_AfterTheRecordWasSubmittedInternally_IsRefusedAndTheRecordStaysUnchanged()
    {
        var submitted = new (DesignProjectResourceType Type, int Id, DesignProjectStage Stage)[]
        {
            (DesignProjectResourceType.BasicDesignDoc, AddBasic(BasicDesignDocStatus.SubmittedForReview).Id, DesignProjectStage.BasicDesign),
            (DesignProjectResourceType.BasicDesignDoc, AddBasic(BasicDesignDocStatus.InternallyApproved).Id, DesignProjectStage.BasicDesign),
            (DesignProjectResourceType.ConceptOption, AddConcept(ConceptOptionStatus.PendingInternalReview).Id, DesignProjectStage.Concept),
            (DesignProjectResourceType.ShopDrawing, AddShop(ShopDrawingStatus.InReview).Id, DesignProjectStage.ShopDrawing),
            (DesignProjectResourceType.ShopDrawing, AddShop(ShopDrawingStatus.Approved).Id, DesignProjectStage.ShopDrawing),
        };

        foreach (var (type, id, stage) in submitted)
        {
            SetStage(stage);
            Assert.Equal(DesignRecordCancellation.SubmittedInternally, await CodeOf(() =>
                service.CancelAsync(type, id, "Không còn cần", authorId)));
        }

        Assert.DoesNotContain(db.BasicDesignDocs, doc => doc.Status == BasicDesignDocStatus.Cancelled);
        Assert.DoesNotContain(db.ConceptOptions, option => option.Status == ConceptOptionStatus.Discarded);
        Assert.DoesNotContain(db.ShopDrawings, drawing => drawing.Status == ShopDrawingStatus.Cancelled);
    }

    [Fact]
    public async Task Cancel_ByAStranger_IsRefusedAsNotAllowed_NotWithDetailsAboutTheRecord()
    {
        var shop = AddShop(ShopDrawingStatus.Approved);
        var release = AddRelease();
        Save(new IfcReleaseItem { IfcReleaseId = release.Id, ShopDrawingId = shop.Id });

        Assert.Equal(DesignRecordCancellation.NotAllowed, await CodeOf(() =>
            service.CancelAsync(DesignProjectResourceType.ShopDrawing, shop.Id, "Muốn hủy", strangerId)));
    }

    [Fact]
    public async Task Cancel_AnUnknownRecord_ReturnsFalse() =>
        Assert.False(await service.CancelAsync(DesignProjectResourceType.ConceptOption, 999_999, "Lập nhầm", authorId));
}
