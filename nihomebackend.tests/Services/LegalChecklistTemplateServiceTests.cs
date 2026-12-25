using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Services;

public sealed class LegalChecklistTemplateServiceTests
{
    [Fact]
    public async Task IndependentReview_FreezesPublishedVersion_AndKeepsRetiredContents()
    {
        using var db = DbContextFactory.Create();
        db.MasterDataOptions.Add(new MasterDataOption { Category = "permit_type", Code = "gpxd", Name = "GPXD", IsActive = true });
        await db.SaveChangesAsync();
        var service = new LegalChecklistTemplateService(db);
        var input = Request(); input.Items[0].PermitTypeCode = "GPXD";
        var draft = (await service.SaveAsync(null, input, 11, default))!;
        Assert.Equal("gpxd", draft.Items[0].PermitTypeCode);
        var entity = await db.LegalChecklistTemplates.SingleAsync();
        entity.RowVersion = new byte[8];
        await db.SaveChangesAsync();
        var decision = new LegalChecklistTemplateDecisionRequest { RowVersion = Convert.ToBase64String(new byte[8]) };
        var self = await Assert.ThrowsAsync<LegalActivationException>(() => service.DecideAsync(draft.Id, decision, 11, false, default));
        Assert.Equal("LEGAL_TEMPLATE_SELF_APPROVAL", self.Code);
        var published = (await service.DecideAsync(draft.Id, decision, 22, false, default))!;
        Assert.Equal("Published", published.Status);
        Assert.Equal(22, published.PublishedByUserId);
        Assert.Null(published.ApprovalReference);
        var edit = Request(); edit.RowVersion = decision.RowVersion;
        var immutable = await Assert.ThrowsAsync<LegalActivationException>(() => service.SaveAsync(draft.Id, edit, 11, default));
        Assert.Equal("LEGAL_TEMPLATE_IMMUTABLE", immutable.Code);
        var revision = (await service.NewVersionAsync(draft.Id, decision.RowVersion, 11, default))!;
        Assert.Equal(2, revision.Version);
        Assert.Equal("Draft", revision.Status);
        Assert.Equal(published.Items[0].PermitTypeCode, revision.Items[0].PermitTypeCode);
        var retired = (await service.DecideAsync(draft.Id, decision, 22, true, default))!;
        Assert.Equal("Retired", retired.Status);
        Assert.Equal(published.Items[0].IsRequired, retired.Items[0].IsRequired);
        Assert.Empty(await service.ListAsync(true, default));
        Assert.Equal(4, await db.AuditLogs.CountAsync());
    }

    [Theory]
    [InlineData(LegalChecklistTemplateStatus.Published, 2)]
    [InlineData(LegalChecklistTemplateStatus.Draft, 1)]
    [InlineData(LegalChecklistTemplateStatus.Retired, 0)]
    public async Task OnlyTheLatestIssuedVersionIsOfferedForNewDossiers(LegalChecklistTemplateStatus second, int offered)
    {
        using var db = DbContextFactory.Create();
        db.LegalChecklistTemplates.AddRange(
            new LegalChecklistTemplate { Code = "NICON-LEGAL", Version = 1, Status = LegalChecklistTemplateStatus.Published },
            new LegalChecklistTemplate { Code = "NICON-LEGAL", Version = 2, Status = second });
        await db.SaveChangesAsync();

        var versions = (await new LegalChecklistTemplateService(db).ListAsync(true, default)).Select(x => x.Version);

        Assert.Equal(offered == 0 ? [] : [offered], versions);
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("unknown")]
    [InlineData("optional-only")]
    [InlineData("missing-scope")]
    public async Task InvalidDraftHasNoPersistenceOrAudit(string scenario)
    {
        using var db = DbContextFactory.Create();
        db.MasterDataOptions.Add(new MasterDataOption { Category = "permit_type", Code = "gpxd", Name = "GPXD", IsActive = true });
        await db.SaveChangesAsync();
        var request = Request();
        if (scenario == "duplicate") request.Items.Add(new() { PermitTypeCode = "GPXD", IsRequired = true });
        if (scenario == "unknown") request.Items[0].PermitTypeCode = "missing";
        if (scenario == "optional-only") request.Items[0].IsRequired = false;
        if (scenario == "missing-scope") request.ScopeVi = " ";
        await Assert.ThrowsAsync<LegalActivationException>(() => new LegalChecklistTemplateService(db).SaveAsync(null, request, 11, default));
        Assert.Empty(db.LegalChecklistTemplates);
        Assert.Empty(db.AuditLogs);
    }

    [Fact]
    public async Task EditingSomeoneElsesDraftDoesNotPermitSelfPublication()
    {
        using var db = DbContextFactory.Create();
        db.MasterDataOptions.Add(new MasterDataOption { Category = "permit_type", Code = "gpxd", Name = "GPXD", IsActive = true });
        await db.SaveChangesAsync();
        var service = new LegalChecklistTemplateService(db);
        var draft = (await service.SaveAsync(null, Request(), 11, default))!;
        (await db.LegalChecklistTemplates.SingleAsync()).RowVersion = new byte[8];
        await db.SaveChangesAsync();
        var request = Request(); request.RowVersion = Convert.ToBase64String(new byte[8]);
        await service.SaveAsync(draft.Id, request, 22, default);
        var exception = await Assert.ThrowsAsync<LegalActivationException>(() => service.DecideAsync(draft.Id,
            new() { RowVersion = request.RowVersion, ApprovalReference = "CM test" }, 22, false, default));
        Assert.Equal("LEGAL_TEMPLATE_SELF_APPROVAL", exception.Code);
    }

    [Fact]
    public async Task EarlierEditorCannotPublishAfterAuditRetention()
    {
        using var db = DbContextFactory.Create();
        db.MasterDataOptions.Add(new MasterDataOption { Category = "permit_type", Code = "gpxd", Name = "GPXD", IsActive = true });
        await db.SaveChangesAsync();
        var service = new LegalChecklistTemplateService(db);
        var draft = (await service.SaveAsync(null, Request(), 11, default))!;
        (await db.LegalChecklistTemplates.SingleAsync()).RowVersion = new byte[8];
        await db.SaveChangesAsync();
        var request = Request(); request.RowVersion = Convert.ToBase64String(new byte[8]);
        await service.SaveAsync(draft.Id, request, 22, default);
        await service.SaveAsync(draft.Id, request, 33, default);
        db.AuditLogs.RemoveRange(db.AuditLogs);
        await db.SaveChangesAsync();
        var error = await Assert.ThrowsAsync<LegalActivationException>(() => service.DecideAsync(draft.Id,
            new() { RowVersion = request.RowVersion, ApprovalReference = "Independent CM test" }, 22, false, default));
        Assert.Equal("LEGAL_TEMPLATE_SELF_APPROVAL", error.Code);
    }

    [Fact]
    public async Task EditingVietnamese_MovesUntranslatedLanguagesAndKeepsSavedTranslations()
    {
        using var db = DbContextFactory.Create();
        db.MasterDataOptions.Add(new MasterDataOption { Category = "permit_type", Code = "gpxd", Name = "GPXD", IsActive = true });
        await db.SaveChangesAsync();
        var service = new LegalChecklistTemplateService(db);
        var draft = (await service.SaveAsync(null, Request(), 11, default))!;
        Assert.Equal(draft.NameVi, draft.Name);
        Assert.Equal(draft.ScopeVi, draft.ScopeJa);

        var entity = await db.LegalChecklistTemplates.SingleAsync();
        entity.RowVersion = new byte[8];
        entity.Name = "Factory permits";
        // Saved in Dịch nội dung, although it reads the same as the Vietnamese text.
        db.EntityTranslations.Add(new EntityTranslation
        {
            EntityType = "LegalChecklistTemplate",
            EntityId = entity.Id,
            FieldName = "Scope",
            LanguageCode = "zh",
            Value = entity.ScopeZh,
        });
        await db.SaveChangesAsync();

        var edit = Request();
        edit.NameVi = "Pháp lý kho xưởng";
        edit.ScopeVi = "Kho và xưởng";
        edit.RowVersion = Convert.ToBase64String(new byte[8]);
        var saved = (await service.SaveAsync(draft.Id, edit, 11, default))!;

        Assert.Equal("Factory permits", saved.Name);
        Assert.Equal("Pháp lý kho xưởng", saved.NameJa);
        Assert.Equal("Mẫu kiểm thử", saved.ScopeZh);
        Assert.Equal("Kho và xưởng", saved.Scope);
    }

    [Fact]
    public async Task NewVersion_KeepsATranslationSavedWithTheSameTextAsVietnamese()
    {
        using var db = DbContextFactory.Create();
        db.MasterDataOptions.Add(new MasterDataOption { Category = "permit_type", Code = "gpxd", Name = "GPXD", IsActive = true });
        await db.SaveChangesAsync();
        var service = new LegalChecklistTemplateService(db);
        var draft = (await service.SaveAsync(null, Request(), 11, default))!;
        var published = await db.LegalChecklistTemplates.SingleAsync();
        published.Status = LegalChecklistTemplateStatus.Published;
        published.RowVersion = new byte[8];
        db.EntityTranslations.Add(new EntityTranslation
        {
            EntityType = "LegalChecklistTemplate",
            EntityId = published.Id,
            FieldName = "Name",
            LanguageCode = "en",
            Value = published.NameVi,
        });
        await db.SaveChangesAsync();
        var token = Convert.ToBase64String(new byte[8]);
        var next = (await service.NewVersionAsync(draft.Id, token, 11, default))!;
        (await db.LegalChecklistTemplates.SingleAsync(x => x.Id == next.Id)).RowVersion = new byte[8];
        await db.SaveChangesAsync();

        var edit = Request();
        edit.NameVi = "Pháp lý kho xưởng";
        edit.RowVersion = token;
        var saved = (await service.SaveAsync(next.Id, edit, 11, default))!;

        Assert.Equal(published.NameVi, saved.Name);
        Assert.Equal("Pháp lý kho xưởng", saved.NameJa);
    }

    [Theory]
    [InlineData(null, "small", 0)]
    [InlineData("missing", null, 0)]
    [InlineData("housing", "missing", 0)]
    [InlineData("small", "housing", 0)]
    [InlineData(null, null, -1)]
    [InlineData(null, null, 1000)]
    public async Task InvalidMatchingCriteriaAreRejected(string? type, string? band, int priority)
    {
        using var db = DbContextFactory.Create();
        MasterDataSeeder.Seed(db);
        var request = Request();
        request.ProjectTypeCode = type;
        request.ScaleBandCode = band;
        request.Priority = priority;
        await Assert.ThrowsAsync<LegalActivationException>(() =>
            new LegalChecklistTemplateService(db).SaveAsync(null, request, 11, default));
        Assert.Empty(db.LegalChecklistTemplates);
        Assert.Empty(db.AuditLogs);
    }

    [Theory]
    [InlineData("legal_scale_band", "small")]
    [InlineData("legal_project_type", "housing")]
    public async Task PublishingRechecksActiveCriteriaAndVersionsKeepThem(string category, string code)
    {
        using var db = DbContextFactory.Create();
        MasterDataSeeder.Seed(db);
        var service = new LegalChecklistTemplateService(db);
        var request = Request();
        request.ProjectTypeCode = "HOUSING";
        request.ScaleBandCode = "small";
        request.Priority = 999;
        var draft = (await service.SaveAsync(null, request, 11, default))!;
        var option = await db.MasterDataOptions.SingleAsync(x => x.Category == category && x.Code == code);
        option.IsActive = false;
        (await db.LegalChecklistTemplates.SingleAsync()).RowVersion = new byte[8];
        await db.SaveChangesAsync();
        var decision = new LegalChecklistTemplateDecisionRequest
        {
            RowVersion = Convert.ToBase64String(new byte[8]),
            ApprovalReference = "CM-746",
        };
        var error = await Assert.ThrowsAsync<LegalActivationException>(() =>
            service.DecideAsync(draft.Id, decision, 22, false, default));
        Assert.Equal("LEGAL_TEMPLATE_MATCH_INVALID", error.Code);
        request.RowVersion = decision.RowVersion;
        await Assert.ThrowsAsync<LegalActivationException>(() => service.SaveAsync(draft.Id, request, 11, default));
        option.IsActive = true;
        await db.SaveChangesAsync();
        await service.DecideAsync(draft.Id, decision, 22, false, default);
        var next = (await service.NewVersionAsync(draft.Id, decision.RowVersion, 11, default))!;
        Assert.Equal("housing", next.ProjectTypeCode);
        Assert.Equal("small", next.ScaleBandCode);
        Assert.Equal(999, next.Priority);
        Assert.All(db.AuditLogs, log => Assert.Contains("housing", log.NewValueJson));
    }

    [Fact]
    public async Task CatalogueValidatesDocumentsAndDaysAndPreservesTranslations()
    {
        using var db = DbContextFactory.Create();
        MasterDataSeeder.Seed(db);
        var service = new LegalChecklistTemplateService(db);
        var option = await db.MasterDataOptions.SingleAsync(x => x.Category == "permit_type" && x.Code == "gpxd");
        db.EntityTranslations.Add(new EntityTranslation
        {
            EntityType = "PermitType",
            EntityId = option.Id,
            FieldName = "RequiredDocuments",
            LanguageCode = "en",
            Value = "Drawings",
        });
        await db.SaveChangesAsync();
        var initial = (await service.OptionsAsync("vi", default)).PermitTypes.Single(x => x.Code == "gpxd");
        var request = new UpdatePermitTypeRequest
        {
            EditVersion = initial.EditVersion,
            RequiredDocuments = "  Bản vẽ  ",
            ProcessingDays = 3650,
        };
        Assert.Null(await service.UpdatePermitTypeAsync("housing", request, 11, "vi", default));
        var saved = (await service.UpdatePermitTypeAsync("gpxd", request, 11, "vi", default))!;
        Assert.Equal("Bản vẽ", saved.RequiredDocuments);
        Assert.Equal("Drawings", saved.RequiredDocumentsEn);
        Assert.Equal(3650, saved.ProcessingDays);
        Assert.NotEqual(initial.EditVersion, saved.EditVersion);
        request.EditVersion = saved.EditVersion;
        await service.UpdatePermitTypeAsync("gpxd", request, 11, "vi", default);
        foreach (var days in new[] { 0, 3651 })
        {
            request.ProcessingDays = days;
            await Assert.ThrowsAsync<LegalActivationException>(() =>
                service.UpdatePermitTypeAsync("gpxd", request, 11, "vi", default));
        }
        request.ProcessingDays = null;
        request.RequiredDocuments = new string('x', 2001);
        await Assert.ThrowsAsync<LegalActivationException>(() =>
            service.UpdatePermitTypeAsync("gpxd", request, 11, "vi", default));
        Assert.Single(db.AuditLogs);
        request.RequiredDocuments = " ";
        var cleared = (await service.UpdatePermitTypeAsync("gpxd", request, 11, "vi", default))!;
        Assert.Null(cleared.RequiredDocuments);
        Assert.Null(cleared.ProcessingDays);
        Assert.Null(cleared.RequiredDocumentsEn);
    }

    [Fact]
    public async Task CatalogueWrite_RejectsAnUpdateAfterItsTrackedSnapshotChangesInTheDatabase()
    {
        using var db = DbContextFactory.CreateRelational();
        db.MasterDataOptions.Add(new MasterDataOption { Category = "permit_type", Code = "gpxd", Name = "GPXD" });
        await db.SaveChangesAsync();
        var service = new LegalChecklistTemplateService(db);
        var original = Assert.Single((await service.OptionsAsync("vi", default)).PermitTypes);
        var updatedAt = DateTime.UtcNow;
        await db.MasterDataOptions.ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.RequiredDocuments, "Bản vẽ mới")
            .SetProperty(x => x.UpdatedAt, (DateTime?)updatedAt));

        await Assert.ThrowsAsync<CrmConcurrencyException>(() =>
            service.UpdatePermitTypeAsync("gpxd", new UpdatePermitTypeRequest
            {
                EditVersion = original.EditVersion,
                ProcessingDays = 15,
            }, 11, "vi", default));

        var saved = Assert.Single((await service.OptionsAsync("vi", default)).PermitTypes);
        Assert.Equal("Bản vẽ mới", saved.RequiredDocuments);
        Assert.Null(saved.ProcessingDays);
        Assert.Empty(await db.AuditLogs.ToListAsync());
    }

    private static SaveLegalChecklistTemplateRequest Request() => new()
    {
        Code = "LEGAL-FACTORY",
        NameVi = "Pháp lý nhà máy",
        ScopeVi = "Mẫu kiểm thử",
        Items = [new() { PermitTypeCode = "gpxd", IsRequired = true }],
    };
}
