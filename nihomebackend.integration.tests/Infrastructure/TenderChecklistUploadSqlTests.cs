using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.IntegrationTests.Infrastructure;

public sealed class TenderChecklistUploadSqlTests
{
    [SqlEvidenceFact]
    public async Task UploadCommitsChecklistFileAndEvidence()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        {
            InitialCatalog = $"NiconTenderUpload_{Guid.NewGuid():N}",
            Pooling = false,
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options;
        await using var db = new AppDbContext(options);
        string? uploadedFile = null;
        try
        {
            await db.Database.EnsureCreatedAsync();
            TestDataSeeder.Seed(db);
            await using var factory = new NihomeWebApplicationFactory();
            await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<AppDbContext>();
                services.AddDbContext<AppDbContext>(option => option.UseSqlServer(connection));
            }));
            using var client = host.CreateClient();
            await AuthTestHelper.AuthenticateAsync(client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
            var tender = new Tender
            {
                Code = "TD-SQL-UPLOAD",
                Name = "Tender checklist upload",
                Customer = new Customer { Name = "SQL customer" },
            };
            var item = new TenderChecklistItem { Tender = tender, Title = "Technical drawing", SectionCode = "TECHNICAL" };
            db.TenderChecklistItems.Add(item);
            await db.SaveChangesAsync();

            using var request = new HttpRequestMessage(HttpMethod.Post,
                $"/api/tenders/{tender.Id}/checklist/{item.Id}/upload");
            request.Headers.IfMatch.ParseAdd($"\"{Convert.ToBase64String(tender.RowVersion)}\"");
            var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("%PDF-1.4")), "file", "drawing.pdf");
            request.Content = form;
            using var response = await client.SendAsync(request);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            var result = await response.Content.ReadFromJsonAsync<TenderResponse>();
            var fileName = Path.GetFileName(result!.ChecklistItems.Single(row => row.Id == item.Id).FilePath);
            var environment = host.Services.GetRequiredService<IWebHostEnvironment>();
            uploadedFile = Path.Combine(environment.ContentRootPath, "wwwroot", "files", "tenders", fileName!);

            await using var reread = new AppDbContext(options);
            var saved = await reread.TenderChecklistItems.Include(row => row.CurrentEvidence).SingleAsync(row => row.Id == item.Id);
            saved.OriginalFileName.Should().Be("drawing.pdf");
            saved.CurrentEvidence.Should().NotBeNull();
            saved.CurrentEvidence!.FilePath.Should().Be(saved.FilePath);
        }
        finally
        {
            if (uploadedFile is not null) File.Delete(uploadedFile);
            await db.Database.EnsureDeletedAsync();
        }
    }
}
