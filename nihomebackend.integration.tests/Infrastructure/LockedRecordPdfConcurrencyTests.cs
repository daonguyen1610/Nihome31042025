using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.GoogleDrive;

namespace NihomeBackend.IntegrationTests.Infrastructure;

// SQL Server owns the row version that decides which of two locks wins; InMemory proves neither.
public sealed class LockedRecordPdfConcurrencyTests
{
    [SqlEvidenceFact]
    public async Task ConfirmingADiaryTwiceAtOnce_LeavesOnePdfRowAndOneFile()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        {
            InitialCatalog = "NiconLockedPdf_" + Guid.NewGuid().ToString("N"),
            Pooling = false,
        }.ConnectionString;
        AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options);

        var root = Directory.CreateTempSubdirectory("nicon-locked-pdf-");
        var environment = new ContentRoot { ContentRootPath = root.FullName };
        var settings = new OfflineDrive();
        SiteDiaryService Service(AppDbContext context) => new(context, NullLogger<SiteDiaryService>.Instance,
            new LockedRecordPdfService(context, new BusinessDocumentStorageService(environment),
                new ProjectDocumentService(context, new ProjectDocumentStorageService(environment),
                    Unused<IGoogleDriveAdapter>(), Unused<IProjectDriveFolderService>(), settings),
                NullLogger<LockedRecordPdfService>.Instance));

        await using var db = Context();
        try
        {
            await db.Database.EnsureCreatedAsync();
            ApplicationUser User(string phone, string name) =>
                new() { PhoneNumber = phone, Email = $"{phone}@nicon.test", FullName = name, IsActive = true };
            var author = User("0911000043", "Chỉ huy trưởng NICON");
            var confirmer = User("0911000044", "Phòng CM NICON");
            var project = new OperationalProject
            {
                Code = "PJ-SQL-DIARY",
                Name = "Nhà xưởng Tân Uyên",
                Customer = new Customer { Name = "Công ty Gỗ Tân Uyên" },
            };
            var design = new DesignProject
            {
                ProjectCode = "DP-SQL-DIARY",
                Name = project.Name,
                Customer = project.Customer,
                OperationalProject = project,
            };
            db.AddRange(author, confirmer, design);
            await db.SaveChangesAsync();
            var diary = new SiteDiary
            {
                DesignProjectId = design.Id,
                OperationalProjectId = project.Id,
                DiaryDate = new DateOnly(2026, 12, 20),
                Status = SiteDiaryStatus.Submitted,
                CreatedByUserId = author.Id,
                SubmittedByUserId = author.Id,
            };
            db.Add(diary);
            await db.SaveChangesAsync();

            await using var second = Context();
            // The second request has read the diary before the first one saves.
            await second.SiteDiaries.Include(item => item.DesignProject).SingleAsync(item => item.Id == diary.Id);
            await using var first = Context();
            await Service(first).ConfirmAsync(diary.Id, confirmer.Id);

            await Service(second).Invoking(service => service.ConfirmAsync(diary.Id, confirmer.Id))
                .Should().ThrowAsync<Exception>();

            var row = await db.ProjectDocuments.AsNoTracking().SingleAsync();
            Directory.GetFiles(root.FullName, "*", SearchOption.AllDirectories).Select(Path.GetFileName)
                .Should().Equal(Path.GetFileName(row.LocalPath));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
            root.Delete(recursive: true);
        }
    }

    private static T Unused<T>() where T : class =>
        DispatchProxy.Create<T, ApprovalDelegationConcurrencyTests.UnusedProxy>();

    private sealed class ContentRoot : IWebHostEnvironment
    {
        public string ContentRootPath { get; set; } = "";
        public string WebRootPath { get; set; } = "";
        public string ApplicationName { get; set; } = "";
        public string EnvironmentName { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class OfflineDrive : IGoogleDriveSettingsStore
    {
        public Task<GoogleDriveOptions> GetRuntimeAsync(CancellationToken ct = default) =>
            Task.FromResult(new GoogleDriveOptions());

        public Task<GoogleDriveAdminConfigurationResponse> GetAdminAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<GoogleDriveAdminConfigurationResponse> UpdateAsync(
            UpdateGoogleDriveConfigurationRequest request, int updatedByUserId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task ClearRefreshTokenAsync(int updatedByUserId, string expectedConfigurationVersion,
            CancellationToken ct = default) => throw new NotSupportedException();

        public Task SaveRefreshTokenAsync(string refreshToken, string? accountEmail, int connectedByUserId,
            string expectedConfigurationVersion, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
