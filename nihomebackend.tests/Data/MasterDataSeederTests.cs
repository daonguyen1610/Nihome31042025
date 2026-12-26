using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

/// <summary>
/// Verifies MasterDataSeeder is idempotent and loads the shipped
/// <c>Data/Seeds/master-data/defaults.json</c> catalogue correctly.
/// </summary>
public class MasterDataSeederTests : IDisposable
{
    private readonly AppDbContext _db;

    public MasterDataSeederTests()
    {
        _db = DbContextFactory.Create();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public void Seed_LoadsAllRequiredCategoriesForGd2()
    {
        MasterDataSeeder.Seed(_db);

        var categories = _db.MasterDataOptions
            .Select(o => o.Category)
            .Distinct()
            .ToList();

        foreach (var expected in new[]
        {
            "customer_type", "customer_source", "customer_status",
            "lead_status",
            "opportunity_stage", "opportunity_lost_reason",
            "quote_status", "tender_status", "contract_status",
            "design_discipline",
            "permit_type", "permit_status", "legal_project_type", "legal_scale_band",
        })
        {
            Assert.Contains(expected, categories);
        }
    }

    [Fact]
    public void LegalDraftsCoverEveryActivePermitOnceAndKeepEdits()
    {
        MasterDataSeeder.Seed(_db);
        _db.MasterDataOptions.Single(x => x.Category == "permit_type" && x.Code == "pccc").IsActive = false;
        _db.SaveChanges();
        LegalChecklistTemplateSeeder.Seed(_db);
        var edited = _db.LegalChecklistTemplates.First();
        edited.NameVi = "Tên đã sửa";
        _db.SaveChanges();
        LegalChecklistTemplateSeeder.Seed(_db);

        var drafts = _db.LegalChecklistTemplates.OrderBy(x => x.ProjectTypeCode).ToList();
        Assert.Equal(new[] { "housing", "industrial-park-factory", "public-building", "standalone-factory" },
            drafts.Select(x => x.ProjectTypeCode));
        Assert.Equal("Tên đã sửa", _db.LegalChecklistTemplates.Single(x => x.Id == edited.Id).NameVi);
        var codes = _db.MasterDataOptions.Where(x => x.Category == "permit_type" && x.IsActive)
            .OrderBy(x => x.SortOrder).Select(x => x.Code).ToList();
        Assert.All(drafts, draft =>
        {
            Assert.Equal(LegalChecklistTemplateStatus.Draft, draft.Status);
            Assert.Null(draft.ScaleBandCode);
            Assert.Equal(0, draft.Priority);
            Assert.Equal(0, draft.CreatedByUserId);
            Assert.Equal(0, draft.UpdatedByUserId);
            var items = LegalChecklistTemplateService.Items(draft.ItemsJson);
            Assert.Equal(codes, items.Select(x => x.PermitTypeCode));
            Assert.All(items, item => Assert.False(item.IsRequired));
            foreach (var field in LegalChecklistTemplate.TranslatedFields)
                foreach (var language in LegalChecklistTemplate.TranslationLanguages)
                    Assert.NotEmpty(draft.Translation(field, language));
        });
    }

    [Fact]
    public void Seed_PopulatesLabelKeyByConvention()
    {
        MasterDataSeeder.Seed(_db);

        var pccc = _db.MasterDataOptions
            .Single(o => o.Category == "permit_type" && o.Code == "pccc");

        Assert.Equal("masterData.permit_type.pccc.label", pccc.LabelKey);
    }

    [Fact]
    public void Seed_KnownEssentialEntriesArePresent()
    {
        MasterDataSeeder.Seed(_db);

        var pairs = _db.MasterDataOptions
            .Select(o => o.Category + "|" + o.Code)
            .ToHashSet();

        foreach (var pair in new[]
        {
            // Core CRM entries that quotes / contracts rely on.
            "customer_type|individual",
            "customer_type|company",
            "opportunity_stage|prospecting",
            "opportunity_stage|won",
            "opportunity_stage|lost",
            "opportunity_lost_reason|price",
            "quote_status|approved",
            "contract_status|in-progress",
            "tender_status|won",
            "permit_type|gpxd",
            "permit_status|issued",
            "design_discipline|architecture",
            "design_discipline|mep",
        })
        {
            Assert.Contains(pair, pairs);
        }
    }

    [Fact]
    public void Seed_IsIdempotent_ExistingRowsAreNotDuplicated()
    {
        MasterDataSeeder.Seed(_db);
        var afterFirst = _db.MasterDataOptions.Count();

        MasterDataSeeder.Seed(_db);
        var afterSecond = _db.MasterDataOptions.Count();

        Assert.Equal(afterFirst, afterSecond);
    }

    [Fact]
    public void Seed_KeepsAMovedAndDisabledHoliday()
    {
        MasterDataSeeder.Seed(_db);
        var row = _db.MasterDataOptions.Single(o =>
            o.Category == MasterDataOption.VietnamHolidayCategory && o.Code == "2027-09-03");
        row.Code = "2027-09-01";
        row.IsActive = false;
        _db.SaveChanges();

        MasterDataSeeder.Seed(_db);

        Assert.Equal("2027-09-01", row.Code);
        Assert.False(row.IsActive);
        Assert.DoesNotContain(_db.MasterDataOptions,
            o => o.Category == MasterDataOption.VietnamHolidayCategory && o.Code == "2027-09-03");
    }

    [Fact]
    public void Seed_DoesNotOverwriteAdminEditedName()
    {
        MasterDataSeeder.Seed(_db);
        var row = _db.MasterDataOptions.Single(o => o.Category == "customer_type" && o.Code == "individual");
        row.Name = "Cá nhân (đã sửa)";
        row.IsActive = false;
        _db.SaveChanges();

        // Second run should not re-seed this pair — it already exists.
        MasterDataSeeder.Seed(_db);

        var stillEdited = _db.MasterDataOptions
            .Single(o => o.Category == "customer_type" && o.Code == "individual");
        Assert.Equal("Cá nhân (đã sửa)", stillEdited.Name);
        Assert.False(stillEdited.IsActive);
    }

    [Fact]
    public void Seed_RepairsMissingLabelKeyWithoutChangingAdminValues()
    {
        _db.MasterDataOptions.Add(new MasterDataOption
        {
            Category = "customer_type",
            Code = "individual",
            Name = "Admin individual",
            LabelKey = null,
            IsActive = false,
            SortOrder = 99,
        });
        _db.SaveChanges();

        MasterDataSeeder.Seed(_db);

        var item = _db.MasterDataOptions.Single(option =>
            option.Category == "customer_type" && option.Code == "individual");
        Assert.Equal("Admin individual", item.Name);
        Assert.False(item.IsActive);
        Assert.Equal(99, item.SortOrder);
        Assert.Equal("masterData.customer_type.individual.label", item.LabelKey);
    }

    [Fact]
    public void Seed_RejectsDuplicateDefinitionsBeforeInsertion()
    {
        const string json = """
            { "categories": [
              { "category": "status", "options": [
                { "code": "open", "name": "Open" },
                { "code": "OPEN", "name": "Duplicate" }
              ] }
            ] }
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));

        var error = Assert.Throws<InvalidDataException>(() => MasterDataSeeder.Seed(_db, stream));

        Assert.Contains("status|open", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_db.MasterDataOptions);
    }

    [Fact]
    public void Seed_AllOptionsAreActiveAndNamesPopulated()
    {
        MasterDataSeeder.Seed(_db);

        foreach (var opt in _db.MasterDataOptions)
        {
            Assert.False(string.IsNullOrWhiteSpace(opt.Category), $"missing category on id {opt.Id}");
            Assert.False(string.IsNullOrWhiteSpace(opt.Code), $"missing code on id {opt.Id}");
            Assert.False(string.IsNullOrWhiteSpace(opt.Name), $"missing name on {opt.Category}/{opt.Code}");
            Assert.True(opt.IsActive, $"expected active by default for {opt.Category}/{opt.Code}");
        }
    }
}
