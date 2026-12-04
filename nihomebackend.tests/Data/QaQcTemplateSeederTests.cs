using System.Text.Json;
using NihomeBackend.Data;
using NihomeBackend.Models;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

public class QaQcTemplateSeederTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();

    public void Dispose() => _db.Dispose();

    private static List<JsonElement> Items(QaQcTemplate template) =>
        JsonDocument.Parse(template.SchemaJson).RootElement.GetProperty("items").EnumerateArray().ToList();

    [Fact]
    public void Seed_AddsNineteenReleasedBb07TemplatesCopiedFromTheIsoForms()
    {
        QaQcTemplateSeeder.Seed(_db);

        var templates = _db.QaQcTemplates.OrderBy(item => item.Code).ToList();
        Assert.Equal(
            Enumerable.Range(1, 19).Select(number => $"BB07-I010-{number:00}"),
            templates.Select(item => item.Code));
        Assert.All(templates, item =>
        {
            Assert.True(item.IsPublished);
            Assert.NotNull(item.PublishedAt);
            Assert.Equal(1, item.Version);
            var items = Items(item);
            Assert.Equal(items.Count, items.Select(entry => entry.GetProperty("code").GetString()).Distinct().Count());
            Assert.All(items, entry => Assert.False(entry.TryGetProperty("acceptanceCriteria", out _)));
        });
        Assert.Equal(229, templates.Sum(item => Items(item).Count));
    }

    [Fact]
    public void Seed_ConcretePourKeepsBothSectionsOfTheForm()
    {
        QaQcTemplateSeeder.Seed(_db);

        var codes = Items(_db.QaQcTemplates.Single(item => item.Code == "BB07-I010-05"))
            .Select(entry => entry.GetProperty("code").GetString()).ToList();
        Assert.Equal(15, codes.Count);
        Assert.Equal("I.1", codes.First());
        Assert.Contains("I.10", codes);
        Assert.Equal("II.1", codes[10]);
        Assert.Equal("II.5", codes.Last());
    }

    [Fact]
    public void Seed_ConvertsVniFontToUnicodeAndKeepsTheSourceText()
    {
        QaQcTemplateSeeder.Seed(_db);

        var first = Items(_db.QaQcTemplates.Single(item => item.Code == "BB07-I010-01"))[0];
        Assert.Equal("Bản vẽ dùng cho thi công, Bản vẽ triển khai thi công", first.GetProperty("title").GetString());
    }

    [Fact]
    public void Seed_FillsFourDistinctNamesForEveryTemplate()
    {
        QaQcTemplateSeeder.Seed(_db);

        Assert.All(_db.QaQcTemplates, item =>
        {
            var names = new[] { item.NameVi, item.Name, item.NameZh, item.NameJa };
            Assert.All(names, name =>
            {
                Assert.False(string.IsNullOrWhiteSpace(name));
                Assert.True(name.Length <= 200);
            });
            Assert.Equal(4, names.Distinct().Count());
            Assert.StartsWith("Biên bản nghiệm thu", item.NameVi);
        });
    }

    [Fact]
    public void Seed_RunTwiceKeepsNineteenTemplates()
    {
        QaQcTemplateSeeder.Seed(_db);
        QaQcTemplateSeeder.Seed(_db);

        Assert.Equal(19, _db.QaQcTemplates.Count());
    }

    [Fact]
    public void Seed_KeepsAVersionPhongCmCreatedAndAddsNoDuplicate()
    {
        _db.QaQcTemplates.Add(new QaQcTemplate
        {
            Code = "BB07-I010-03",
            Version = 2,
            NameVi = "Nghiệm thu cốp pha (CM)",
            Name = "Formwork (CM)",
            NameZh = "模板（CM）",
            NameJa = "型枠（CM）",
            SchemaJson = """{"schemaVersion":1,"items":[{"code":"X1","title":"Do CM sửa","acceptanceCriteria":"Đạt"}]}""",
            IsPublished = false,
            CreatedByUserId = 7,
        });
        _db.SaveChanges();

        QaQcTemplateSeeder.Seed(_db);

        var formwork = _db.QaQcTemplates.Where(item => item.Code == "BB07-I010-03").ToList();
        var edited = Assert.Single(formwork);
        Assert.Equal(2, edited.Version);
        Assert.False(edited.IsPublished);
        Assert.Equal("Nghiệm thu cốp pha (CM)", edited.NameVi);
        Assert.Contains("Do CM sửa", edited.SchemaJson);
        Assert.Equal(19, _db.QaQcTemplates.Select(item => item.Code).Distinct().Count());
    }

    [Fact]
    public void Seed_DoesNotOverwriteARenamedTemplate()
    {
        QaQcTemplateSeeder.Seed(_db);
        var template = _db.QaQcTemplates.Single(item => item.Code == "BB07-I010-01");
        template.NameVi = "Tên do CM đặt";
        template.SchemaJson = """{"schemaVersion":1,"items":[{"code":"A","title":"Chỉ một mục"}]}""";
        _db.SaveChanges();

        QaQcTemplateSeeder.Seed(_db);

        var stored = _db.QaQcTemplates.Single(item => item.Code == "BB07-I010-01");
        Assert.Equal("Tên do CM đặt", stored.NameVi);
        Assert.Single(Items(stored));
    }
}
