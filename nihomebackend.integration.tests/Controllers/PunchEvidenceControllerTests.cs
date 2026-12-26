using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>Issue #750: photos, videos and drawing pins of punch items.</summary>
public class PunchEvidenceControllerTests : IntegrationTestBase
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] OtherJpeg = [0xFF, 0xD8, 0xFF, 0xE0, 9, 9, 9, 9];
    private static readonly byte[] PlanBytes = "%PDF-1.4 NICON foundation plan"u8.ToArray();

    public PunchEvidenceControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Upload_RetriedSameBytes_KeepsOneFile_AndServesIt()
    {
        var punch = await CreatePunchAsPmAsync();

        (await UploadAsync(punch.Id, Jpeg, "crack.jpg")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await UploadAsync(punch.Id, Jpeg, "crack.jpg")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var file = (await EvidenceAsync(punch.Id)).GetProperty("files").EnumerateArray().Should().ContainSingle().Subject;
        var content = await Client.GetAsync($"/api/punch-items/{punch.Id}/evidence/{file.GetProperty("id").GetInt32()}/content");
        content.StatusCode.Should().Be(HttpStatusCode.OK);
        (await content.Content.ReadAsByteArrayAsync()).Should().Equal(Jpeg);
        var documents = await WithDbAsync(db => db.ProjectDocuments
            .Where(x => x.SourceModule == ProjectDocumentSourceModule.Construction && x.SourceRecordId == punch.Id &&
                x.OperationalProjectId == punch.ProjectId)
            .ToListAsync());
        documents.Should().ContainSingle().Which.Category.Should().Be(ProjectDocumentCategory.ConstructionAcceptance);
    }

    [Theory]
    [InlineData("fake.jpg", "not an image")]
    [InlineData("report.pdf", "%PDF-1.4")]
    [InlineData("empty.png", "")]
    public async Task Upload_InvalidMedia_IsRefused_AndStoresNothing(string name, string text)
    {
        var punch = await CreatePunchAsPmAsync();

        var response = await UploadAsync(punch.Id, System.Text.Encoding.UTF8.GetBytes(text), name);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("PUNCH_EVIDENCE_INVALID");
        (await WithDbAsync(db => db.ProjectDocuments.CountAsync(x => x.OperationalProjectId == punch.ProjectId))).Should().Be(0);
    }

    [Fact]
    public async Task Reopen_KeepsEarlierEvidenceAndPins_AndVerifiedIsReadOnly()
    {
        var punch = await CreatePunchAsPmAsync();
        var plan = await CreateReleasedDrawingAsync(punch.ProjectId);
        (await UploadAsync(punch.Id, Jpeg, "before.jpg")).EnsureSuccessStatusCode();
        (await PinAsync(punch.Id, plan, 0.25m)).EnsureSuccessStatusCode();
        await VerifyAsync(punch.Id);

        var locked = await UploadAsync(punch.Id, OtherJpeg, "late.jpg");
        (await ReadJsonAsync(locked)).GetProperty("code").GetString().Should().Be("PUNCH_LOCKED");
        (await PinAsync(punch.Id, plan, 0.5m)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await Client.PostAsJsonAsync($"/api/punch-items/{punch.Id}/status", new { status = "Open" })).EnsureSuccessStatusCode();
        // The same photo in a new cycle is new evidence.
        // The screen opened before the reopen still shows the first cycle.
        var stale = await UploadAsync(punch.Id, OtherJpeg, "stale.jpg");
        (await ReadJsonAsync(stale)).GetProperty("code").GetString().Should().Be("PUNCH_CYCLE_CHANGED");
        (await PinAsync(punch.Id, plan, 0.6m)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await UploadAsync(punch.Id, Jpeg, "before.jpg", cycle: 1)).EnsureSuccessStatusCode();
        (await PinAsync(punch.Id, plan, 0.5m, cycle: 1)).EnsureSuccessStatusCode();
        (await PinAsync(punch.Id, plan, 0.5m, cycle: 1)).EnsureSuccessStatusCode();

        var evidence = await EvidenceAsync(punch.Id);
        evidence.GetProperty("files").EnumerateArray().Select(x => x.GetProperty("reopenCycle").GetInt32())
            .Should().Equal(1, 0);
        evidence.GetProperty("pins").EnumerateArray()
            .Select(x => (x.GetProperty("reopenCycle").GetInt32(), x.GetProperty("x").GetDecimal()))
            .Should().Equal((1, 0.5m), (0, 0.25m));
    }

    [Fact]
    public async Task Pin_AcceptsOnlyReleasedDrawingsOfTheSameProject_AndServesTheReleasedBytes()
    {
        var punch = await CreatePunchAsPmAsync();
        var other = await CreatePunchAsPmAsync();
        var foreignPlan = await CreateReleasedDrawingAsync(other.ProjectId);
        var draftPlan = await CreateReleasedDrawingAsync(punch.ProjectId, IfcReleaseStatus.Draft);
        var plan = await CreateReleasedDrawingAsync(punch.ProjectId);

        foreach (var refused in new[] { foreignPlan, draftPlan })
        {
            var response = await PinAsync(punch.Id, refused, 0.1m);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be("PUNCH_PIN_INVALID");
        }
        (await PinAsync(punch.Id, plan, 1.5m)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.GetAsync($"/api/punch-items/{punch.Id}/plans/{foreignPlan}/content")).StatusCode
            .Should().Be(HttpStatusCode.NotFound);

        var content = await Client.GetAsync($"/api/punch-items/{punch.Id}/plans/{plan}/content");
        content.StatusCode.Should().Be(HttpStatusCode.OK);
        (await content.Content.ReadAsByteArrayAsync()).Should().Equal(PlanBytes);

        await WithDbAsync(async db =>
        {
            var item = await db.IfcReleaseItems.SingleAsync(x => x.Id == plan);
            item.ReleasedFileSha256 = new string('0', 64);
            return await db.SaveChangesAsync();
        });
        (await Client.GetAsync($"/api/punch-items/{punch.Id}/plans/{plan}/content")).StatusCode
            .Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Pin_OnAReplacedVersion_StaysReadable_ButTakesNoNewPin()
    {
        var punch = await CreatePunchAsPmAsync();
        var plan = await CreateReleasedDrawingAsync(punch.ProjectId);
        (await PinAsync(punch.Id, plan, 0.25m)).EnsureSuccessStatusCode();
        await WithDbAsync(async db =>
        {
            var item = await db.IfcReleaseItems.Include(x => x.ShopDrawing).SingleAsync(x => x.Id == plan);
            item.ShopDrawing.SupersededAt = DateTime.UtcNow;
            return await db.SaveChangesAsync();
        });

        (await PinAsync(punch.Id, plan, 0.5m)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var evidence = await EvidenceAsync(punch.Id);
        evidence.GetProperty("drawings").GetArrayLength().Should().Be(0);
        evidence.GetProperty("pins")[0].GetProperty("drawing").GetProperty("ifcReleaseItemId").GetInt32().Should().Be(plan);
        (await Client.GetAsync($"/api/punch-items/{punch.Id}/plans/{plan}/content")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Access_IsRefusedAcrossProjects_AndWithoutPermission()
    {
        var mine = await CreatePunchAsPmAsync();
        (await UploadAsync(mine.Id, Jpeg, "mine.jpg")).EnsureSuccessStatusCode();
        var evidenceId = (await EvidenceAsync(mine.Id)).GetProperty("files")[0].GetProperty("id").GetInt32();
        var foreign = await CreatePunchAsync(assignToPm: false);
        var plan = await CreateReleasedDrawingAsync(foreign.ProjectId);

        await LoginAsync("PM");
        (await Client.GetAsync($"/api/punch-items/{foreign.Id}/evidence")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await UploadAsync(foreign.Id, Jpeg, "x.jpg")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await PinAsync(foreign.Id, plan, 0.1m)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync($"/api/punch-items/{foreign.Id}/plans/{plan}/content")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync($"/api/punch-items/{foreign.Id}/evidence/{evidenceId}/content")).StatusCode
            .Should().Be(HttpStatusCode.NotFound);

        await LoginAsync("BGD");
        (await UploadAsync(mine.Id, OtherJpeg, "x.jpg")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PinAsync(mine.Id, plan, 0.1m)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        Client.DefaultRequestHeaders.Authorization = null;
        (await Client.GetAsync($"/api/punch-items/{mine.Id}/evidence")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Client.GetAsync($"/api/punch-items/{mine.Id}/evidence/{evidenceId}/content")).StatusCode
            .Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ArchivedPunchWithEvidence_CannotBePurged_AndItsDocumentStays()
    {
        var punch = await CreatePunchAsPmAsync();
        (await UploadAsync(punch.Id, Jpeg, "keep.jpg")).EnsureSuccessStatusCode();
        (await PinAsync(punch.Id, await CreateReleasedDrawingAsync(punch.ProjectId), 0.2m)).EnsureSuccessStatusCode();
        var documentId = await WithDbAsync(db => db.PunchEvidence.Where(x => x.PunchItemId == punch.Id)
            .Select(x => x.ProjectDocumentId).SingleAsync());
        var documentPath = $"/api/operational-projects/{punch.ProjectId}/documents/{documentId}";

        await LoginAsync("SUPER_ADMIN");
        (await Client.DeleteAsync(documentPath)).IsSuccessStatusCode.Should().BeFalse();
        (await ArchiveAsync(Client, $"/api/punch-items/{punch.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        var refused = await PurgeAsync(Client, $"/api/punch-items/{punch.Id}");
        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await WithDbAsync(db => db.PunchEvidence.CountAsync(x => x.PunchItemId == punch.Id))).Should().Be(1);
        (await WithDbAsync(db => db.PunchPins.CountAsync(x => x.PunchItemId == punch.Id))).Should().Be(1);
        (await WithDbAsync(db => db.ProjectDocuments.SingleAsync(x => x.Id == documentId))).DeletedAt.Should().BeNull();
        (await Client.DeleteAsync(documentPath)).IsSuccessStatusCode.Should().BeFalse();
    }

    private Task LoginAsync(string role) =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));

    [Fact]
    public async Task List_FiltersByDueRange_AndCountsFixedApartFromVerified()
    {
        var punch = await CreatePunchAsync(assignToPm: true);
        await WithDbAsync(async db =>
        {
            var first = await db.PunchItems.SingleAsync(x => x.Id == punch.Id);
            first.Deadline = new DateOnly(2027, 1, 10);
            first.Status = PunchStatus.Fixed;
            db.PunchItems.Add(new PunchItem
            {
                OperationalProjectId = punch.ProjectId,
                PunchCode = "P-0002",
                Title = "Thấm mái trục B",
                Deadline = new DateOnly(2027, 1, 20),
                Status = PunchStatus.Verified,
            });
            await db.SaveChangesAsync();
            return true;
        });
        await LoginAsync("PM");

        async Task<JsonElement> List(string query) => await ReadJsonAsync(
            await Client.GetAsync($"/api/punch-items?operationalProjectId={punch.ProjectId}{query}"));

        var all = await List("");
        all.GetProperty("statusCounts").GetProperty("Fixed").GetInt32().Should().Be(1);
        all.GetProperty("statusCounts").GetProperty("Verified").GetInt32().Should().Be(1);
        (await List("&dueFrom=2027-01-11")).GetProperty("total").GetInt32().Should().Be(1);
        (await List("&dueTo=2027-01-10")).GetProperty("items")[0].GetProperty("punchCode").GetString().Should().Be("P-0001");
        (await List("&dueFrom=2027-01-10&dueTo=2027-01-20")).GetProperty("total").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task Pin_OnAnImageDrawing_TakesOnlyTheFirstPage()
    {
        var punch = await CreatePunchAsPmAsync();
        var itemId = await CreateReleasedDrawingAsync(punch.ProjectId);
        (await PinAsync(punch.Id, itemId, 0.2m, page: 2)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await WithDbAsync(async db =>
        {
            var item = await db.IfcReleaseItems.Include(x => x.ShopDrawing).SingleAsync(x => x.Id == itemId);
            item.ShopDrawing.OriginalFileName = "mat-bang.png";
            await db.SaveChangesAsync();
            return true;
        });

        (await PinAsync(punch.Id, itemId, 0.3m, page: 2)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await PinAsync(punch.Id, itemId, 0.3m)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Pin_RetriedWithMoreDecimalsThanAreKept_IsSavedOnce()
    {
        var punch = await CreatePunchAsPmAsync();
        var itemId = await CreateReleasedDrawingAsync(punch.ProjectId);

        (await PinAsync(punch.Id, itemId, 0.1234567m)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await PinAsync(punch.Id, itemId, 0.123457m)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await WithDbAsync(db => db.PunchPins.CountAsync(x => x.PunchItemId == punch.Id))).Should().Be(1);
    }

    [Fact]
    public async Task Pin_ResentAfterAnotherPin_IsNotSavedAgain()
    {
        var punch = await CreatePunchAsPmAsync();
        var itemId = await CreateReleasedDrawingAsync(punch.ProjectId);

        foreach (var x in new[] { 0.2m, 0.3m, 0.2m })
            (await PinAsync(punch.Id, itemId, x)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await WithDbAsync(db => db.PunchPins.CountAsync(pin => pin.PunchItemId == punch.Id))).Should().Be(2);

        // The screen now shows both pins, so choosing the first spot again is deliberate.
        var newest = await WithDbAsync(db => db.PunchPins.Where(pin => pin.PunchItemId == punch.Id).MaxAsync(pin => pin.Id));
        (await PinAsync(punch.Id, itemId, 0.2m, lastPinId: newest)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await WithDbAsync(db => db.PunchPins.CountAsync(pin => pin.PunchItemId == punch.Id))).Should().Be(3);
    }

    [Fact]
    public async Task Upload_DeclaredAsAWebPage_IsServedAsTheImageItIs()
    {
        var punch = await CreatePunchAsPmAsync();
        (await UploadAsync(punch.Id, Jpeg, "crack.jpg", declaredType: "text/html")).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        var evidenceId = (await EvidenceAsync(punch.Id)).GetProperty("files")[0].GetProperty("id").GetInt32();

        var served = await Client.GetAsync($"/api/punch-items/{punch.Id}/evidence/{evidenceId}/content");

        served.Content.Headers.ContentType!.MediaType.Should().Be("image/jpeg");
    }

    [Fact]
    public async Task Pin_RefusesADwg_AndARequestWithoutCoordinates()
    {
        var punch = await CreatePunchAsPmAsync();
        var itemId = await CreateReleasedDrawingAsync(punch.ProjectId);

        (await Client.PostAsJsonAsync($"/api/punch-items/{punch.Id}/pins", new { ifcReleaseItemId = itemId, reopenCycle = 0, page = 1 }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await WithDbAsync(async db =>
        {
            var item = await db.IfcReleaseItems.Include(x => x.ShopDrawing).SingleAsync(x => x.Id == itemId);
            item.ShopDrawing.OriginalFileName = "mong.dwg";
            await db.SaveChangesAsync();
            return true;
        });
        (await PinAsync(punch.Id, itemId, 0.2m)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await EvidenceAsync(punch.Id)).GetProperty("drawings").GetArrayLength().Should().Be(0);
    }

    private async Task<(int Id, int ProjectId)> CreatePunchAsPmAsync()
    {
        var punch = await CreatePunchAsync(assignToPm: true);
        await LoginAsync("PM");
        return punch;
    }

    private async Task<(int Id, int ProjectId)> CreatePunchAsync(bool assignToPm) => await WithDbAsync(async db =>
    {
        var pmId = await db.Users.Where(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
            .Select(x => x.Id).SingleAsync();
        var customer = new Customer
        {
            Name = "Công ty TNHH Nhà xưởng Long Hậu",
            SourceCode = "referral",
            RelationshipStatus = CustomerRelationshipStatus.InProgress,
            Type = CustomerType.Company,
        };
        var project = new OperationalProject
        {
            Code = $"PJ-EVD-{Guid.NewGuid():N}"[..30],
            Name = "Nhà xưởng Long Hậu",
            Customer = customer,
            ProjectManagerUserId = assignToPm ? pmId : null,
        };
        var punch = new PunchItem
        {
            OperationalProject = project,
            PunchCode = "P-0001",
            Title = "Nứt chân cột trục A",
            Status = PunchStatus.Open,
        };
        db.PunchItems.Add(punch);
        await db.SaveChangesAsync();
        return (punch.Id, project.Id);
    });

    private async Task<int> CreateReleasedDrawingAsync(int projectId, IfcReleaseStatus status = IfcReleaseStatus.Released)
    {
        var fileName = $"{Guid.NewGuid():N}.pdf";
        var root = Factory.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
        var directory = Path.Combine(root, "wwwroot", "files", "design", "shop");
        Directory.CreateDirectory(directory);
        await File.WriteAllBytesAsync(Path.Combine(directory, fileName), PlanBytes);
        return await WithDbAsync(async db =>
        {
            var design = new DesignProject
            {
                OperationalProjectId = projectId,
                ProjectCode = $"DA-{Guid.NewGuid():N}"[..20],
                Name = "Hồ sơ kết cấu",
                CustomerId = await db.OperationalProjects.Where(x => x.Id == projectId).Select(x => x.CustomerId).SingleAsync(),
            };
            var item = new IfcReleaseItem
            {
                IfcRelease = new IfcRelease
                {
                    DesignProject = design,
                    ReleaseNumber = $"IFC-{Guid.NewGuid():N}",
                    Title = "Phát hành móng",
                    Status = status,
                    ReleaseDate = status == IfcReleaseStatus.Released ? new DateTime(2026, 6, 1) : null,
                },
                ShopDrawing = new ShopDrawing
                {
                    DesignProject = design,
                    DrawingCode = $"KC-{Guid.NewGuid():N}"[..20],
                    Title = "Mặt bằng móng",
                    DisciplineCode = "structure",
                    Status = ShopDrawingStatus.Released,
                    FilePath = $"/files/design/shop/{fileName}",
                    OriginalFileName = "mat-bang-mong.pdf",
                    ContentType = "application/pdf",
                },
                ReleasedFileSha256 = Convert.ToHexString(SHA256.HashData(PlanBytes)),
            };
            db.IfcReleaseItems.Add(item);
            await db.SaveChangesAsync();
            return item.Id;
        });
    }

    private Task<HttpResponseMessage> UploadAsync(int punchId, byte[] bytes, string name, int cycle = 0,
        string declaredType = "image/jpeg")
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(declaredType);
        return Client.PostAsync($"/api/punch-items/{punchId}/evidence", new MultipartFormDataContent
            { { file, "file", name }, { new StringContent(cycle.ToString()), "reopenCycle" } });
    }

    private Task<HttpResponseMessage> PinAsync(
        int punchId, int itemId, decimal x, int cycle = 0, int page = 1, int? lastPinId = null) =>
        Client.PostAsJsonAsync($"/api/punch-items/{punchId}/pins",
            new { ifcReleaseItemId = itemId, reopenCycle = cycle, lastPinId, page, x, y = 0.4m });

    private async Task<JsonElement> EvidenceAsync(int punchId)
    {
        var response = await Client.GetAsync($"/api/punch-items/{punchId}/evidence");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await ReadJsonAsync(response);
    }

    private async Task VerifyAsync(int punchId)
    {
        (await Client.PostAsJsonAsync($"/api/punch-items/{punchId}/status", new { status = "InProgress" })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/punch-items/{punchId}/status", new { status = "Fixed" })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync($"/api/punch-items/{punchId}/verify", new { rootCause = "Construction" })).EnsureSuccessStatusCode();
    }
}
