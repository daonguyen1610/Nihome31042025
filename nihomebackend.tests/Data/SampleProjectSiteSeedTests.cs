using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

/// <summary>NICON feedback row 27: every project keeps address, type of works, sector and area.</summary>
public sealed class SampleProjectSiteSeedTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();

    public void Dispose() => _db.Dispose();

    private OperationalProject AddProject(string code)
    {
        var customer = new Customer { Name = $"Khách hàng {code}", Type = CustomerType.Company };
        var project = new OperationalProject { Code = code, Name = $"Dự án {code}", Customer = customer };
        _db.OperationalProjects.Add(project);
        _db.SaveChanges();
        return project;
    }

    [Fact]
    public void EmptySampleProjects_GetTheirSiteDetails_AndEnteredDetailsStay()
    {
        var empty = AddProject("PJ-SAMPLE-003");
        var edited = AddProject("PJ-SAMPLE-004");
        edited.SiteAreaM2 = 520m;
        var customerProject = AddProject("PJ-2026-0007");
        _db.SaveChanges();

        SampleCrmDataSeeder.FillSampleProjectSites(_db);

        Assert.Equal("Lô C2, KCN Quế Võ, Bắc Ninh", empty.SiteAddress);
        Assert.Equal(ProjectConstructionKind.NewBuild, empty.ConstructionKind);
        Assert.Equal("textile-garment", empty.BusinessSectorCode);
        Assert.Equal(12500m, empty.SiteAreaM2);
        Assert.Null(edited.SiteAddress);
        Assert.Equal(520m, edited.SiteAreaM2);
        Assert.Null(customerProject.SiteAddress);
    }

    [Fact]
    public void EverySampleSector_IsInNiconsSectorList()
    {
        MasterDataSeeder.Seed(_db);
        var sectors = _db.MasterDataOptions.Where(option => option.Category == BusinessSectors.Category)
            .Select(option => option.Code).ToHashSet();

        foreach (var (code, site) in SampleCrmDataSeeder.SampleProjectSites)
        {
            Assert.Contains(site.Sector, sectors);
            Assert.True(site.AreaM2 > 0, code);
            Assert.False(string.IsNullOrWhiteSpace(site.Address), code);
        }
    }
}
