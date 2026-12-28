using System.Text.Json;

namespace NihomeBackend.IntegrationTests.Controllers;

public class JobPositionsControllerTests : IntegrationTestBase
{
    public JobPositionsControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task GetAll_IsPublic()
    {
        (await Client.GetAsync("/api/job-positions")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("/api/job-positions")]
    [InlineData("/api/job-positions?includeInactive=true")]
    [InlineData("/api/job-positions/1")]
    public async Task RejectedToken_Returns401_InsteadOfTheVisitorView(string url)
    {
        Client.DefaultRequestHeaders.Authorization = new("Bearer", "expired");

        (await Client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("PROCUREMENT", false)]
    [InlineData("HR", true)]
    public async Task ApplicationCount_IsReturnedOnlyWithApplicationsView(string? role, bool visible)
    {
        var id = await CreatePositionAsync();
        Client.DefaultRequestHeaders.Authorization = null;
        if (role != null)
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));

        var one = await ReadJsonAsync(await Client.GetAsync($"/api/job-positions/{id}"));
        var list = await ReadJsonAsync(await Client.GetAsync("/api/job-positions"));
        var listed = list.EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == id);

        HasCount(one).Should().Be(visible);
        HasCount(listed).Should().Be(visible);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("PROCUREMENT", false)]
    [InlineData("SALE", true)]
    [InlineData("HR", true)]
    public async Task InactivePosition_IsVisibleOnlyToRecruitmentStaff(string? role, bool visible)
    {
        var id = await CreatePositionAsync(isActive: false);
        Client.DefaultRequestHeaders.Authorization = null;
        if (role != null)
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));

        var one = await Client.GetAsync($"/api/job-positions/{id}");
        var list = await ReadJsonAsync(await Client.GetAsync("/api/job-positions?includeInactive=true"));

        one.StatusCode.Should().Be(visible ? HttpStatusCode.OK : HttpStatusCode.NotFound);
        list.EnumerateArray().Any(p => p.GetProperty("id").GetInt32() == id).Should().Be(visible);
    }

    [Fact]
    public async Task PositionsViewAlone_SeesInactivePositionWithoutCount()
    {
        var id = await CreatePositionAsync(isActive: false);
        var revoked = await WithDbAsync(db => PermissionGrantTestHelper.RevokeAsync(db, "recruitment.applications", "view"));
        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "HR"));
            var one = await ReadJsonAsync(await Client.GetAsync($"/api/job-positions/{id}"));
            HasCount(one).Should().BeFalse();
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                await PermissionGrantTestHelper.RestoreAsync(db, revoked);
                return 0;
            });
        }
    }

    // A hidden count is an explicit null, never a missing field or another type.
    private static bool HasCount(JsonElement position)
    {
        var kind = position.GetProperty("applicationCount").ValueKind;
        kind.Should().BeOneOf(JsonValueKind.Number, JsonValueKind.Null);
        return kind == JsonValueKind.Number;
    }

    private async Task<int> CreatePositionAsync(bool isActive = true)
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var etCode = "ft-" + Guid.NewGuid().ToString("N")[..6];
        var et = await Client.PostAsJsonAsync("/api/employment-types", new { code = etCode, name = etCode, isActive = true, sortOrder = 0 });
        et.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await Client.PostAsJsonAsync("/api/job-positions", new
        {
            title = "Count " + etCode,
            department = "Tech",
            location = "HCM",
            employmentType = etCode,
            experienceLevel = "mid",
            description = "x",
            requirements = new[] { "csharp" },
            isActive,
            sortOrder = 0,
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await ReadJsonAsync(created)).GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task GetById_Unknown_ReturnsNotFound()
    {
        (await Client.GetAsync("/api/job-positions/999999")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_WithoutAuth_ReturnsUnauthorized()
    {
        var res = await Client.PostAsJsonAsync("/api/job-positions", new
        {
            title = "Dev",
            department = "Tech",
            location = "HCM",
            employmentType = "full-time",
            experienceLevel = "mid",
            description = "x",
            requirements = new[] { "csharp" },
            isActive = true,
            sortOrder = 0,
        });
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task FullRoundTrip_AsAdmin_Create_Update_Delete()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        // Seed an EmploymentType the JobPosition can reference.
        var etCode = "ft-" + Guid.NewGuid().ToString("N")[..6];
        var et = await Client.PostAsJsonAsync("/api/employment-types", new { code = etCode, name = etCode, isActive = true, sortOrder = 0 });
        et.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await Client.PostAsJsonAsync("/api/job-positions", new
        {
            title = $"Dev {Guid.NewGuid():N}".Substring(0, 16),
            department = "Tech",
            location = "HCM",
            employmentType = etCode,
            experienceLevel = "mid",
            description = "x",
            requirements = new[] { "csharp" },
            isActive = true,
            sortOrder = 0,
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();

        var updated = await Client.PutAsJsonAsync($"/api/job-positions/{id}", new
        {
            title = "Dev v2",
            department = "Tech",
            location = "HCM",
            employmentType = etCode,
            experienceLevel = "senior",
            description = "x2",
            requirements = new[] { "csharp", "dotnet" },
            isActive = false,
            sortOrder = 1,
        });
        updated.StatusCode.Should().Be(HttpStatusCode.OK);

        (await Client.DeleteAsync($"/api/job-positions/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
}
